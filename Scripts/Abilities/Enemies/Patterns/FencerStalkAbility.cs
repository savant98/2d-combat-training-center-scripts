using UnityEngine;

// Fencer 간 보기(전투 대기).
// 준비: 플레이어를 바라보고 검을 겨눈다. 순찰에서 막 전투로 들어왔으면 태세 소리를 한 번 낸다.
// 실행: 유지 구간(holdMin~holdMax)보다 멀면 다가가고 가까우면 물러나며, 구간 안에서는 전진·후진 스텝을 번갈아 밟는다.
//       발판 끝 쪽으로는 움직이지 않는다. 정해진 시간이 지나면 끝나고 다음 선택은 FencerEngagementRuleSO가 정한다.
// 실행 중에는 자리를 넘길 수 있다(CanYieldToPattern) — 같은 규칙이 너무 가까우면 백스텝, 멀면 돌진 찌르기로 바꾼다.
public sealed class FencerStalkAbility : AiAbility
{
    [SerializeField] private FencerRig rig;

    private FencerStalkDataSO settings;
    private FencerComboRunner combo;
    private float duration, stepClock, wobblePhase;
    private int stepSign = 1;

    public float Duration => duration;
    public float DesiredSpeed { get; private set; }
    public bool EnteredCombat { get; private set; }
    public override bool IsBodyAttackActive => false;
    public override bool CanYieldToPattern => State == AbilityState.Execute;
    // 확인 간격(초). Prefab 원본에서도 읽히도록 연결된 SO를 직접 읽는다.
    public override float YieldCheckInterval => data is FencerStalkDataSO stalk ? stalk.yieldCheckInterval : 0f;

    private void Awake()
    {
        settings = (FencerStalkDataSO)data;
        if (rig == null) rig = GetComponent<FencerRig>();
        combo = GetComponent<FencerComboRunner>();
        wobblePhase = (GetInstanceID() & 1023) * .37f;
    }

    protected override void OnWindupStart()
    {
        if (rig == null)
        {
            StopAbility();
            return;
        }
        // 직전 프레임까지 순찰 중이었으면 전투에 막 들어온 것이다(Rig는 LateUpdate에서 현재 패턴으로 상태를 갱신한다).
        EnteredCombat = !rig.InCombat;
        // 간 보기는 조합의 단계가 아니다. 간 보기에 들어오면 진행 중인 조합은 없다(남은 기록을 지운다).
        // 반대로 간 보기가 조합의 첫 단계에 자리를 넘기며 끝날 때는 조합을 지우면 안 되므로 OnStop에서는 알리지 않는다.
        if (combo != null) combo.Clear();
        int face = FencerMotion.FacePlayer(controller);
        rig.ResetPose();
        rig.BladeTarget = settings.guardAngle;
        rig.OrbitSpeed = settings.combatOrbitSpeed;
        duration = Random.Range(settings.minDuration, Mathf.Max(settings.minDuration, settings.maxDuration));
        stepClock = 0f;
        stepSign = Random.value < .5f ? 1 : -1;
        DesiredSpeed = 0f;
        if (EnteredCombat) FencerMotion.Play(feedbackPlayer, settings.stanceFeedback, rig.CoreWorld, face, controller);
    }

    protected override void OnWindup(float t)
    {
        FencerMotion.FacePlayer(controller);
        controller.Velocity.x = Mathf.MoveTowards(controller.Velocity.x, 0f, settings.acceleration * Time.deltaTime);
        Guard();
    }

    protected override void OnExecute(float t)
    {
        Hold();
        Guard();
    }

    protected override bool CanFinishExecute(float elapsed) => elapsed >= duration;

    // 유지 구간 밖이면 구간으로 돌아오고, 안에서는 펜싱 스텝을 번갈아 밟는다.
    private void Hold()
    {
        var player = GameManager.Instance != null ? GameManager.Instance.Player : null;
        float desired = 0f;
        if (player != null)
        {
            int face = FencerMotion.FacePlayer(controller);
            float distance = Mathf.Abs(player.transform.position.x - transform.position.x);
            float holdMin = Mathf.Min(settings.holdMinDistance, settings.holdMaxDistance);
            float holdMax = Mathf.Max(settings.holdMinDistance, settings.holdMaxDistance);
            if (distance > holdMax) desired = face * settings.approachSpeed;
            else if (distance < holdMin) desired = -face * settings.retreatSpeed;
            else
            {
                stepClock += Time.deltaTime;
                if (stepClock >= settings.stepPeriod)
                {
                    stepClock -= settings.stepPeriod;
                    stepSign = -stepSign;
                }
                // 한 스텝으로 구간을 벗어나면 반대쪽으로 밟는다.
                float stride = settings.stepSpeed * settings.stepActiveTime;
                int step = stepSign;
                if (step > 0 && distance - stride < holdMin) step = -1;
                else if (step < 0 && distance + stride > holdMax) step = 1;
                if (stepClock < settings.stepActiveTime) desired = face * step * settings.stepSpeed;
            }
            if (desired != 0f && !FencerMotion.CanStep(controller, desired > 0f ? 1 : -1, settings.ledgeLookAhead, settings.ledgeCheckDepth))
                desired = 0f;
        }
        DesiredSpeed = desired;
        controller.Velocity.x = Mathf.MoveTowards(controller.Velocity.x, desired, settings.acceleration * Time.deltaTime);
    }

    // 겨눈 칼끝이 작게 원을 그리듯 흔들린다(빈틈을 엿보는 펜싱 자세).
    private void Guard()
    {
        float wobble = settings.guardWobbleDegrees * Mathf.Sin((Time.time + wobblePhase) * Mathf.PI * 2f / settings.guardWobblePeriod);
        rig.BladeTarget = settings.guardAngle + wobble;
    }

    // 어떤 이유로 끝나든 겨눔·전투 공전을 풀어 둔다(순찰로 넘어가도 칼이 겨눈 채 남지 않게). 다음 Fencer 패턴은 시작할 때 자세를 다시 정한다.
    protected override void OnStop()
    {
        DesiredSpeed = 0f;
        if (rig != null) rig.ResetPose();
        if (brain != null && brain.IsPaused) controller.Velocity.x = 0f;
    }
}
