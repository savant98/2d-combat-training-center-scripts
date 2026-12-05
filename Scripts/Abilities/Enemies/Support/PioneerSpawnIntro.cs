using System.Collections;
using Unity.Cinemachine;
using UnityEngine;

/// <summary>
/// Pioneer(파이오니어) 전용 등장 연출(Nightmare처럼 기본 Mask·레이저 대신 전용 연출 수행).
/// 3단 돌진(PioneerBreachDiveAbility)의 땅 파고듦·솟구침(PioneerRig BurrowDepth/BurrowBack + PioneerSandContact + 피드백)을 재활용해
/// 땅속에서 드릴이 진동하며 삐죽 나온 뒤 비스듬히 땅을 뚫고 솟아올라 아레나 바닥에 안착한다.
/// </summary>
[DisallowMultipleComponent]
public sealed class PioneerSpawnIntro : MonoBehaviour, IEnemyCustomSpawn
{
    [SerializeField] private EnemyController controller;
    [SerializeField] private PioneerRig rig;
    [SerializeField] private PioneerSandContact sand;
    [SerializeField] private PioneerBreachDiveDataSO breachData;

    [Header("등장 연출 수치")]
    [SerializeField, Range(8f, 30f)] private float emergeAngle = 24f;
    [SerializeField, Min(0.1f)] private float warningTime = 1.50f;
    [SerializeField, Min(0.1f)] private float emergeTime = 1.50f;
    [SerializeField, Min(0.05f)] private float settleTime = 0.80f;
    [SerializeField, Min(0f)] private float peekHeight = 0.50f;
    [SerializeField, Min(0f)] private float emergeLift = 0.45f;

    private SoundHandle loopHandle;
    private float loopVolume;
    private CinemachineImpulseManager.ImpulseEvent rumble;
    private float rumbleLevel;
    private FeedbackPlayer feedbackPlayer;

    public bool IsPlaying { get; private set; }
    public bool HasPlayedIntro { get; private set; }
    public int IntroPlayCount { get; private set; }

    private void Awake()
    {
        ResolveReferences();
    }

    private void ResolveReferences()
    {
        if (controller == null) controller = GetComponent<EnemyController>();
        if (rig == null) rig = GetComponent<PioneerRig>();
        if (sand == null) sand = GetComponentInChildren<PioneerSandContact>(true);
        if (feedbackPlayer == null) feedbackPlayer = FeedbackPlayer.Instance;
        if (breachData == null)
        {
            var breach = GetComponent<PioneerBreachDiveAbility>();
            if (breach != null && breach.Data is PioneerBreachDiveDataSO data) breachData = data;
        }
    }

    private void OnDisable()
    {
        ResetCustomSpawn();
    }

    public void ResetCustomSpawn()
    {
        IsPlaying = false;
        StopLoop();
        StopRumble();
        if (sand != null) sand.End();
        if (rig != null)
        {
            rig.EndBurrowMask();
            rig.ResetMechanism();
            rig.ApplyPose();
        }
    }

    public void CompleteCustomSpawnInstantly()
    {
        ResolveReferences();
        ResetCustomSpawn();
    }

    public IEnumerator PlayCustomSpawn()
    {
        ResolveReferences();
        if (rig == null)
        {
            yield return new WaitForSeconds(0.5f);
            yield break;
        }

        IsPlaying = true;
        IntroPlayCount++;

        float groundY = ResolveGroundY();
        float angle = Mathf.Clamp(emergeAngle, 8f, 30f);
        float rad = angle * Mathf.Deg2Rad;
        float sin = Mathf.Max(0.1f, Mathf.Sin(rad));
        float cos = Mathf.Cos(rad);

        // 1) 시작 자세: 3단 돌진 예고와 같이 비스듬한 경로 아래 땅속에 완전히 숨기고 바닥선 Mask 활성화
        rig.ResetMechanism();
        rig.GroundSnap = false;
        rig.Pivot = PioneerRig.PosePivot.Center;
        rig.Pitch = angle;
        rig.DrillAngle = 0f;
        rig.BurrowDepth = 0f;
        rig.BurrowBack = 0f;
        rig.ApplyPose();

        float tipAbove = rig.DrillTipWorld.y - groundY;
        float emergePeek = Mathf.Max(0f, (tipAbove - peekHeight) / sin);
        float emergeStart = Mathf.Max(emergePeek + 1.2f, (tipAbove + 0.6f) / sin) + 0.6f;

        void SetPathOffset(float distance, float extraLift = 0f)
        {
            rig.BurrowDepth = Mathf.Max(0f, distance * sin - extraLift);
            rig.BurrowBack = distance * cos;
        }

        rig.BeginBurrowMask(groundY);
        SetPathOffset(emergePeek);
        rig.ApplyPose();
        float peekTipX = rig.DrillTipWorld.x;

        SetPathOffset(emergeStart);
        rig.ApplyPose();

        float digSpin = breachData != null ? breachData.digSpin : 18f;
        float airSpin = breachData != null ? breachData.airSpin : 16f;
        float warningSand = breachData != null ? breachData.sandWarning : 0.7f;
        float emergeSand = breachData != null ? breachData.sandEmerge : 1.4f;
        float warnRumble = breachData != null ? breachData.warningRumble : 0.28f;
        float shakeDeg = breachData != null ? breachData.warningDrillShake : 3f;
        float sprayInterval = breachData != null ? Mathf.Max(0.03f, breachData.warningSprayInterval) : 0.07f;

        rig.DrillSpinTarget = digSpin * 0.65f;
        if (sand != null) sand.Begin(groundY, warningSand);
        StartLoop();
        PlayAt(breachData != null ? breachData.warningFeedback : null, new Vector2(peekTipX, groundY));

        try
        {
            // 2) 땅속 울림 & 드릴 끝이 바닥을 비집고 묵직하게 삐죽 올라오며 떨리는 예고 구간
            float nextSpray = Time.time;
            int sprayIndex = 0;
            int facing = controller != null && controller.Facing < 0 ? -1 : 1;

            for (float t = 0f; t < warningTime; t += Time.deltaTime)
            {
                float k = Mathf.Clamp01(t / Mathf.Max(0.05f, warningTime));
                float rise = 1f - (1f - Mathf.Clamp01(k / 0.72f)) * (1f - Mathf.Clamp01(k / 0.72f));
                SetPathOffset(Mathf.Lerp(emergeStart, emergePeek, rise));
                rig.Pitch = angle;
                rig.DrillAngle = shakeDeg * k * Mathf.Sin(t * 78f);
                rig.DrillSpinTarget = Mathf.Lerp(digSpin * 0.55f, digSpin * 0.95f, k);
                rig.HoldMaskAt(groundY);
                rig.ApplyPose();
                UpdateRumble(warnRumble * 1.2f * Mathf.Lerp(0.45f, 1.1f, k));

                if (Time.time >= nextSpray)
                {
                    nextSpray = Time.time + sprayInterval;
                    float sx = rig.DrillTipWorld.x + facing * ((sprayIndex % 3) - 1) * 0.9f;
                    sprayIndex++;
                    PlayAt(breachData != null ? breachData.warningSprayFeedback : null, new Vector2(sx, groundY));
                }
                if (sand != null) { sand.GroundY = groundY; sand.Strength = warningSand; }
                yield return null;
            }

            // 3) 땅을 뚫고 비스듬히 솟구쳐 올라와 바닥 위로 완전히 드러남
            StopLoop();
            StopRumble();
            Vector2 breachPoint = new Vector2(rig.DrillTipWorld.x, groundY);
            PlayAt(breachData != null ? breachData.breachBurstFeedback : null, breachPoint);
            PlayAt(breachData != null ? breachData.breachFeedback : null, breachPoint);
            PlayAt(breachData != null ? breachData.breachGrindFeedback : null, breachPoint);

            rig.DrillSpinTarget = airSpin;
            rig.Thrust = 0.85f;
            rig.SmokeBoost = 1f;
            if (sand != null) { sand.GroundY = groundY; sand.Strength = emergeSand; }

            for (float t = 0f; t < emergeTime; t += Time.deltaTime)
            {
                float k = Mathf.Clamp01(t / Mathf.Max(0.05f, emergeTime));
                float easeOut = 1f - (1f - k) * (1f - k);
                float remain = Mathf.Lerp(emergePeek, 0f, easeOut);
                float lift = emergeLift * Mathf.Sin(k * Mathf.PI);
                SetPathOffset(remain, lift);

                float levelK = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.35f, 1f, k));
                rig.Pitch = Mathf.Lerp(angle, 0f, levelK);
                rig.DrillAngle = Mathf.Lerp(3f, 0f, levelK);
                rig.Thrust = Mathf.Lerp(0.85f, 0f, levelK);
                rig.HoldMaskAt(groundY);
                rig.ApplyPose();
                if (sand != null) { sand.GroundY = groundY; sand.Strength = emergeSand * (1f - 0.5f * levelK); }
                yield return null;
            }

            // 4) 바닥 안착 & 서스펜션 반동
            rig.BurrowDepth = 0f;
            rig.BurrowBack = 0f;
            rig.Pitch = 0f;
            rig.DrillAngle = 0f;
            rig.GroundSnap = true;
            rig.Thrust = 0f;
            rig.SmokeBoost = 0.35f;
            rig.DrillSpinTarget = -1f;
            rig.EndBurrowMask();
            if (sand != null) sand.End();
            rig.Kick(breachData != null ? breachData.settleDegrees : 2.6f);
            rig.ApplyPose();
            PlayAt(breachData != null ? breachData.resurfaceFeedback : null, new Vector2(transform.position.x, groundY));

            for (float t = 0f; t < settleTime; t += Time.deltaTime)
            {
                rig.SmokeBoost = 0.35f * (1f - Mathf.Clamp01(t / Mathf.Max(0.05f, settleTime)));
                yield return null;
            }

            rig.SmokeBoost = 0f;
            HasPlayedIntro = true;
        }
        finally
        {
            IsPlaying = false;
            StopLoop();
            StopRumble();
            if (sand != null) sand.End();
            if (rig != null)
            {
                rig.EndBurrowMask();
                rig.GroundSnap = true;
                rig.BurrowDepth = 0f;
                rig.BurrowBack = 0f;
                rig.Pitch = 0f;
                rig.DrillAngle = 0f;
                rig.Thrust = 0f;
                rig.DrillSpinTarget = -1f;
                rig.ApplyPose();
            }
        }
    }

    private float ResolveGroundY()
    {
        float fallback = rig != null ? rig.FeetWorldY : transform.position.y - 1.725f;
        if (controller == null || controller.Motor == null) return fallback;
        var hit = controller.Motor.RaycastFloorBelow(new Vector2(transform.position.x, fallback), 0.5f, 6f);
        return hit.collider != null ? hit.point.y : fallback;
    }

    private void StartLoop()
    {
        StopLoop();
        var sound = breachData != null ? breachData.tunnelLoop : null;
        if (sound == null || sound.clip == null || SoundManager.Instance == null) return;
        loopHandle = SoundManager.Instance.PlayLoop(sound, transform.position, transform);
        if (loopHandle == null || !loopHandle.IsValid) { loopHandle = null; return; }
        loopVolume = loopHandle.GetSource().volume;
    }

    private void StopLoop()
    {
        if (loopHandle != null && loopHandle.IsValid) loopHandle.Stop();
        loopHandle = null;
    }

    private void UpdateRumble(float level)
    {
        if (level < 0.01f) { StopRumble(); return; }
        if (rumble != null && Mathf.Abs(level - rumbleLevel) < 0.03f) return;
        StopRumble();
        if (FeedbackPlayer.Instance == null) return;
        rumble = FeedbackPlayer.Instance.BeginHeldShake(level, transform.position);
        rumbleLevel = level;
    }

    private void StopRumble()
    {
        if (rumble == null) return;
        if (FeedbackPlayer.Instance != null) FeedbackPlayer.Instance.EndHeldShake(rumble);
        else if (CinemachineImpulseManager.Instance != null) rumble.Cancel(CinemachineImpulseManager.Instance.CurrentTime, false);
        rumble = null;
        rumbleLevel = 0f;
    }

    private void PlayAt(FeedbackDataSO feedback, Vector2 position)
    {
        if (feedback == null) return;
        if (feedbackPlayer == null) feedbackPlayer = FeedbackPlayer.Instance;
        if (feedbackPlayer == null) return;
        var rotation = controller != null && controller.Facing < 0 ? Quaternion.Euler(0f, 180f, 0f) : Quaternion.identity;
        feedbackPlayer.PlayExact(feedback, position, rotation, controller);
    }
}
