using Unity.Cinemachine;
using UnityEngine;

// 파이오니어 돌진(2026-11-29 다시 만듦: 전방·후방 돌진 모두 Stomper ForwardDash 방식으로 빠르게).
// 2026-12-01 사용자 요청: 왕복 돌진의 후진(연계된 후방 돌진)도 출발 전에 후진 경로 예고 띠를 relayWarningTime 동안 보인다(전에는 예고 없이 0.14초 만에 출발),
//   달리는 동안 속도만큼 화면이 이어서 떨린다(chargeRumble). 돌진 거리는 데이터에서 30% 줄였다(출발 속도 그대로).
// 준비: 전방 돌진은 플레이어가 뒤에 있으면 회전대로 먼저 돈다(PioneerRig.TurnTo). 후방 돌진은 돌지 않는다(꼬리 쪽 플레이어만 고른다 — PioneerPlayerSideRuleSO).
//       제자리에서 달릴 방향으로 바퀴를 헛돌리며 예열하고, 몸 높이 띠로 경로를 예고한다.
// 실행: 평균 속도(거리/시간) × 속도 곡선(진행률)으로 달린다. 출발이 가장 빠르다(전방 28칸/0.62초 → 출발 약 45칸/초).
//   전방: 드릴 끝으로 벽을 미리 보고(모터 질의), 닿으면 남은 틈 + 박힘 깊이만큼 램을 뻗어 드릴을 벽에 박고 갈아 댄다.
//         relayReverse면 잠깐 박혀 있다가 드릴을 빼고 그대로 후진해 반대쪽으로 달린다(왕복 돌진).
//   후방: 꼬리부터 후진한다. 모터가 꼬리 쪽 벽 충돌을 알리면 꼬리로 들이받고 앞으로 튕겨 잠깐 멈춘다.
// 회수: 드릴이 박혀 있으면 빼며 물러나고, 아니면 멈춰 식는다.
// 2026-11-30 사용자 요청:
//   전방: 달리는 동안 드릴 둘레로 바람을 가르는 효과(PioneerRig.DrillWind — 속도에 비례), 출발 순간 드릴 끝 충격파.
//   후방: 예고선 길이를 실제로 미끄러져 멈출 거리로 맞춘다. 거리 = dashDistance × Ease(시간 진행률)라 튀어 나간 뒤 속도가 급격히 줄고,
//         튀어 나가자마자 브레이크를 밟아 바퀴가 잠긴 채 미끄러지며 불꽃·떨림·관성 쏠림·'끼이이익' 소리를 낸다.
//   차체 흔들림(출발·정지·덜컹임)은 PioneerRig 서스펜션이 이동 명령의 변화로 만든다.
// 이동은 controller.Velocity만 바꾼다. 몸통 피해는 달리는 구간(Charging)에서만 유효하다(브레이크 끝의 느린 미끄러짐은 무피해).
public sealed class PioneerDrillChargeAbility : AiAbility
{
    public enum Phase { None, Charging, Stuck, Pulling, RearStun, Done }

    [SerializeField] private PioneerRig rig;

    private PioneerDrillChargeDataSO settings;
    private LaserPreviewLine preview;
    // 보조 고대비 경고 표시(상하 붉은 경계선 + 진행 방향 경고 쉐브론 >>>): 줌 아웃 상태·벽 근처에서도 돌진 방향과 범위를 확실히 알린다.
    private GameObject warningOverlayGo;
    private Mesh warningOverlayMesh;
    private MeshRenderer warningOverlayRenderer;
    private Material warningOverlayMaterial;
    private readonly System.Collections.Generic.List<Vector3> warnVerts = new(256);
    private readonly System.Collections.Generic.List<Color> warnColors = new(256);
    private readonly System.Collections.Generic.List<int> warnTris = new(384);
    private Phase phase;
    private float phaseStart;
    private int runDir = 1;
    private bool runReverse;
    private bool relayPending;
    // 왕복 돌진의 후진 경고 중(예고 띠를 꼬리 쪽 후진 방향으로 그린다, 2026-12-01)
    private bool warnReverse;
    private bool drillEmbedded;
    private float startX;
    private bool wallHit, wallSubscribed;
    private bool decelerating;
    private PioneerFallingScrapPlatform impactedScrap;
    private float nextGrind, nextSkid;
    private float impactExtension;
    // 준비 단계에서 회전대 회전에 쓴 시간(예열 시간표를 그만큼 미룬다)
    private float windupShift;
    private bool windupTurning;
    // 후방 돌진 브레이크(useBrakeProfile)
    private float launchSpeed;
    private bool brakeEngaged;
    private float nextBrakeSpark;
    private int brakeWheel;
    private SoundHandle brakeLoop;
    private float brakeLoopVolume, brakeLoopPitch;
    // 달리는 동안 이어지는 화면 떨림(2026-12-01)
    private CinemachineImpulseManager.ImpulseEvent rumble;
    private float rumbleLevel;
    public bool RumbleActive => rumble != null;

    public Phase CurrentPhase => phase;
    public bool RunningReverse => runReverse;
    public int ImpactCount { get; private set; }
    public int RearImpactCount { get; private set; }
    public int ChargeCount { get; private set; }
    public int ReverseRuns { get; private set; }
    public float PeakSpeed { get; private set; }
    public bool PreviewVisible => (preview != null && preview.isActiveAndEnabled)
        || (warningOverlayRenderer != null && warningOverlayRenderer.enabled);
    public float LastRenderedPreviewSpan { get; private set; }
    public Vector2 LastImpactPoint { get; private set; }
    public float LastImpactGap { get; private set; }
    // 검증용: 브레이크 상태·출발 속도·멈출 때까지 걸린 시간·예고선 길이
    public bool BrakeEngaged => brakeEngaged;
    public bool BrakeLoopPlaying => brakeLoop != null && brakeLoop.IsValid;
    public float LaunchSpeed => launchSpeed;
    public float LastRunTime { get; private set; }
    public float PreviewLength { get; private set; }
    public bool IsDecelerating => decelerating;
    public bool StoppedByScrap { get; private set; }
    public bool UsesBrakeProfile => settings != null && settings.useBrakeProfile && runReverse;
    private float BrakeBodyAttackCutoff => Mathf.Max(settings != null ? settings.bodyAttackMinSpeed : 22f, launchSpeed * 0.45f);
    public override bool IsBodyAttackActive => State == AbilityState.Execute && phase == Phase.Charging
        && !decelerating
        && (!UsesBrakeProfile || Mathf.Abs(controller.Velocity.x) >= BrakeBodyAttackCutoff);

    private void Awake()
    {
        settings = (PioneerDrillChargeDataSO)data;
        if (rig == null) rig = GetComponent<PioneerRig>();
    }

    private void OnDisable() => Cleanup();

    private void OnDestroy()
    {
        if (warningOverlayGo != null) Destroy(warningOverlayGo);
        if (warningOverlayMesh != null) Destroy(warningOverlayMesh);
        if (warningOverlayMaterial != null) Destroy(warningOverlayMaterial);
    }

    // ===================== 준비
    protected override void OnWindupStart()
    {
        if (rig == null)
        {
            StopAbility();
            return;
        }
        controller.IgnoreExternalForces = true;
        rig.ResetMechanism();
        runReverse = settings.reverse;
        relayPending = settings.relayReverse && !settings.reverse;
        rig.Pivot = runReverse ? PioneerRig.PosePivot.FrontWheel : PioneerRig.PosePivot.RearWheel;
        rig.DrillSpinTarget = settings.aimSpin;
        ImpactCount = RearImpactCount = ChargeCount = ReverseRuns = 0;
        PeakSpeed = 0f;
        drillEmbedded = false;
        decelerating = false;
        StoppedByScrap = false;
        impactedScrap = null;
        phase = Phase.None;
        windupShift = 0f;
        var target = GameManager.Instance != null ? GameManager.Instance.Player : null;
        if (!runReverse && TryResolveCornerEscapeDirection(out int centerDir))
            windupTurning = rig.TurnTo(centerDir);
        else
            windupTurning = !runReverse && target != null && rig.TurnToward(target.transform.position.x);
        if (!windupTurning) BeginRev();
    }

    // 넓은 결투장(50칸 이상)에서 보스가 좌·우 벽 끝(24칸 이내)에 몰렸을 때 벽 쪽으로 다시 박지 않고 중앙을 향해 돌진하도록 방향을 유도한다.
    // 바닥 위 +4.2칸(지상 약 5.9칸)에서 벽을 재어 2페이즈 착지 스크랩 플랫폼(높이 2.5칸)에 걸리지 않게 한다.
    private bool TryResolveCornerEscapeDirection(out int centerDir)
    {
        centerDir = 0;
        var motor = controller != null ? controller.Motor : null;
        if (motor == null) return false;
        var origin = (Vector2)transform.position + Vector2.up * 4.2f;
        var left = motor.RaycastEnvironment(origin, Vector2.left, 180f);
        var right = motor.RaycastEnvironment(origin, Vector2.right, 180f);
        if (left.collider == null || right.collider == null) return false;
        float totalWidth = left.distance + right.distance;
        if (totalWidth < 50f) return false;
        const float edgeMargin = 24f;
        if (left.distance < edgeMargin && right.distance > left.distance + 16f)
        {
            centerDir = 1;
            return true;
        }
        if (right.distance < edgeMargin && left.distance > right.distance + 16f)
        {
            centerDir = -1;
            return true;
        }
        return false;
    }

    private void BeginRev()
    {
        rig.MeasureSideRoom(9f, 0f, -1.2f, 1.2f);
        Play(settings.igniteFeedback, runReverse ? rig.WheelContactWorld(rig.WheelCount - 1) : rig.ThrusterPortWorld(0), FacingRotation());
        ShowPreview(0f);
    }

    protected override bool CanFinishWindup(float elapsed) => !windupTurning && elapsed >= data.windupTime + windupShift;

    protected override void OnWindup(float t)
    {
        controller.Velocity.x = Mathf.MoveTowards(controller.Velocity.x, 0f, 60f * Time.deltaTime);
        if (windupTurning)
        {
            if (rig.IsTurning) return;
            windupTurning = false;
            windupShift = t;
            BeginRev();
        }
        t -= windupShift;
        float heat = Mathf.Clamp01(t / Mathf.Max(.05f, data.windupTime));
        // 제자리 헛바퀴: 달릴 방향으로 바퀴가 돌고 차체는 떨린다. 후진은 노즐 대신 바퀴·굴뚝으로 버틴다.
        rig.WheelSpinOverride = (runReverse ? -1f : 1f) * settings.burnoutWheelSpin * (.35f + .65f * heat);
        rig.Thrust = runReverse ? 0f : settings.pilotThrust * (.4f + .6f * heat);
        rig.SmokeBoost = runReverse ? .4f + .6f * heat : .2f * heat;
        rig.Pitch = (runReverse ? settings.crouchDegrees : -settings.crouchDegrees) * heat + .55f * heat * Mathf.Sin(t * 47f);
        UpdatePreview(data.windupTime - t, data.windupTime);
    }

    // ===================== 실행
    protected override void OnExecuteStart() => BeginRun(runReverse);

    private void BeginRun(bool reverseRun)
    {
        ReturnPreview();
        warnReverse = false;
        runReverse = reverseRun;
        runDir = (reverseRun ? -1 : 1) * (controller.Facing >= 0 ? 1 : -1);
        phase = Phase.Charging;
        phaseStart = Time.time;
        startX = transform.position.x;
        wallHit = false;
        decelerating = false;
        impactedScrap = null;
        SetWallSubscription(true);
        ChargeCount++;
        if (reverseRun) ReverseRuns++;
        rig.Pitch = 0f;
        rig.Extension = 0f;
        rig.WheelSpinOverride = float.NaN;
        rig.Thrust = reverseRun ? 0f : 1f;
        rig.SmokeBoost = reverseRun ? 1f : .3f;
        rig.DrillSpinTarget = settings.chargeSpin;
        rig.Pivot = reverseRun ? PioneerRig.PosePivot.FrontWheel : PioneerRig.PosePivot.RearWheel;
        rig.ClearSideRoom();
        rig.Kick(reverseRun ? -settings.launchKickDegrees : settings.launchKickDegrees);
        nextSkid = Time.time;
        brakeEngaged = false;
        StopBrakeLoop();
        rig.BrakeShake = 0f;
        Play(settings.launchFeedback, reverseRun ? rig.WheelContactWorld(rig.WheelCount - 1) : rig.ThrusterPortWorld(0), MotionRotation());
        launchSpeed = UsesBrakeProfile ? settings.dashDistance / Mathf.Max(.1f, settings.brakeDuration) * EaseSlope(0f) : Speed(0f);
        controller.Velocity.x = runDir * launchSpeed;
        // 전방: 출발 순간 드릴 끝에서 공기가 찢기는 충격파, 달리는 동안 드릴 둘레 바람(속도에 비례)
        rig.DrillWind = reverseRun ? 0f : settings.drillWind;
        if (!reverseRun && settings.drillWind > 0f)
        {
            rig.ApplyPose();
            Play(settings.windCutFeedback, rig.DrillTipWorld, FacingRotation());
        }
    }

    // ===================== 후방 돌진 브레이크(Ease 곡선)
    // 거리 = dashDistance × Ease(시간 진행률). 속도 = 거리 ÷ 시간 × Ease 기울기 + 목표와의 차이 보정(모터 단계·벽 마찰로 생긴 오차를 메운다).
    private float Ease(float tau)
    {
        tau = Mathf.Clamp01(tau);
        return settings.brakeEase != null && settings.brakeEase.length > 1 ? Mathf.Clamp01(settings.brakeEase.Evaluate(tau)) : 1f - Mathf.Pow(1f - tau, 4f);
    }

    private float EaseSlope(float tau)
    {
        const float h = .004f;
        float a = Mathf.Clamp01(tau - h), b = Mathf.Clamp01(tau + h);
        return b - a < 1e-5f ? 0f : Mathf.Max(0f, (Ease(b) - Ease(a)) / (b - a));
    }

    private void UpdateBrakeRun(float traveled, float elapsed)
    {
        float duration = Mathf.Max(.1f, settings.brakeDuration);
        float tau = Mathf.Clamp01(elapsed / duration);
        float distance = settings.dashDistance;
        float speed = distance / duration * EaseSlope(tau) + (distance * Ease(tau) - traveled) * 8f;
        speed = Mathf.Clamp(speed, 0f, launchSpeed * 1.2f);
        controller.Velocity.x = runDir * speed;
        PeakSpeed = Mathf.Max(PeakSpeed, speed);
        // 브레이크 감속 구간(출발 속도의 45% 또는 최소 속도 미만)에 들어가면 몸통 피격 판정을 즉시 끈다.
        if (speed < BrakeBodyAttackCutoff) decelerating = true;
        float speedK = Mathf.Clamp01(speed / Mathf.Max(.1f, launchSpeed));
        if (tau >= settings.brakeStart)
        {
            if (!brakeEngaged)
            {
                brakeEngaged = true;
                nextBrakeSpark = Time.time;
                brakeWheel = 0;
                StartBrakeLoop();
            }
            // 바퀴가 잠겨 돌지 않고 미끄러진다. 빠를수록 세게 떨리고 관성으로 쏠린다(후진: 꼬리가 눌리고 드릴 쪽이 들림).
            rig.WheelSpinOverride = 0f;
            rig.BrakeShake = speedK > .03f ? .3f + .7f * speedK : 0f;
            rig.Pivot = runReverse ? PioneerRig.PosePivot.RearWheel : PioneerRig.PosePivot.FrontWheel;
            rig.Pitch = (runReverse ? 1f : -1f) * settings.brakePitchDegrees * speedK;
            rig.SmokeBoost = .4f + .6f * speedK;
            if (Time.time >= nextBrakeSpark && speedK > .04f && rig.WheelCount > 0)
            {
                nextBrakeSpark = Time.time + settings.brakeSparkInterval;
                // 여섯 바퀴를 앞뒤로 번갈아 두 개씩 튀긴다(정해진 순서 — 전역 난수를 쓰지 않는다).
                int count = rig.WheelCount;
                int a = brakeWheel % count, b = (brakeWheel + count / 2) % count;
                brakeWheel++;
                Play(settings.brakeSparkFeedback, rig.WheelContactWorld(a), MotionRotation());
                Play(settings.brakeSparkFeedback, rig.WheelContactWorld(b), MotionRotation());
            }
            UpdateBrakeLoop(speedK);
        }
        if (wallHit) { RearImpact(); return; }
        if (tau >= 1f || (tau > .5f && traveled >= distance - .02f) || elapsed >= duration * 2f) StopBrakeRun(elapsed);
    }

    private void StopBrakeRun(float elapsed)
    {
        SetWallSubscription(false);
        LastRunTime = elapsed;
        controller.Velocity.x = 0f;
        rig.WheelSpinOverride = float.NaN;
        rig.BrakeShake = 0f;
        rig.Pitch = 0f;
        StopBrakeLoop();
        // 멈추는 순간: 쏠렸던 차체가 되돌아오며 출렁이고, 제동 공기를 내뿜는다.
        rig.Kick(runReverse ? -1f : 1f);
        Play(settings.brakeStopFeedback, rig.WheelContactWorld(runReverse ? 0 : rig.WheelCount - 1), MotionRotation());
        phase = Phase.Done;
    }

    private void StartBrakeLoop()
    {
        StopBrakeLoop();
        var sound = settings.brakeSqueal;
        if (sound == null || sound.clip == null || SoundManager.Instance == null) return;
        brakeLoop = SoundManager.Instance.PlayLoop(sound, transform.position, transform);
        if (brakeLoop == null || !brakeLoop.IsValid) { brakeLoop = null; return; }
        brakeLoopVolume = brakeLoop.GetSource().volume;
        brakeLoopPitch = brakeLoop.GetSource().pitch;
    }

    // 미끄러지는 속도가 줄수록 소리도 작아지고 낮아진다(멈출 때 자연히 잦아든다).
    private void UpdateBrakeLoop(float speedK)
    {
        if (brakeLoop == null) return;
        if (!brakeLoop.IsValid) { brakeLoop = null; return; }
        var source = brakeLoop.GetSource();
        source.volume = brakeLoopVolume * Mathf.Sqrt(Mathf.Clamp01(speedK));
        source.pitch = brakeLoopPitch * Mathf.Lerp(.84f, 1.04f, speedK);
    }

    private void StopBrakeLoop()
    {
        if (brakeLoop != null && brakeLoop.IsValid) brakeLoop.Stop();
        brakeLoop = null;
    }

    // Stomper ForwardDash와 같은 속도: 평균 속도 × 곡선(진행률). 곡선 끝이 0이어도 끝까지 가도록 최소 배율을 둔다.
    private float Speed(float progress)
    {
        float baseSpeed = settings.dashDistance / Mathf.Max(.05f, settings.dashDuration);
        float factor = settings.speedCurve != null && settings.speedCurve.length > 0 ? settings.speedCurve.Evaluate(progress) : 1f - progress;
        return baseSpeed * Mathf.Max(settings.minimumSpeedFactor, factor);
    }

    protected override void OnExecute(float t)
    {
        float elapsed = Time.time - phaseStart;
        if (phase != Phase.Charging) StopRumble();
        switch (phase)
        {
            case Phase.Charging:
            {
                float traveled = Mathf.Abs(transform.position.x - startX);
                if (UsesBrakeProfile)
                {
                    UpdateBrakeRun(traveled, elapsed);
                    if (phase == Phase.Charging) UpdateRumble(settings.chargeRumble * Mathf.Clamp01(Mathf.Abs(controller.Velocity.x) / Mathf.Max(.1f, launchSpeed)));
                    break;
                }
                float progress = Mathf.Clamp01(traveled / Mathf.Max(.1f, settings.dashDistance));
                float speed = Speed(progress);
                PeakSpeed = Mathf.Max(PeakSpeed, Mathf.Abs(controller.Velocity.x));
                // 속도가 본격적으로 줄어드는 감속 타이밍(진행률 0.62 이상 또는 최고 속도의 86% 미만)부터 몸통 피격을 끈다.
                if (progress >= 0.62f || (PeakSpeed > 1f && speed < PeakSpeed * 0.86f))
                    decelerating = true;
                controller.Velocity.x = runDir * speed;
                // 큰 기관차가 달리는 동안 화면이 속도만큼 떨린다(2026-12-01).
                UpdateRumble(settings.chargeRumble * Mathf.Clamp01(speed / Mathf.Max(.1f, launchSpeed)));
                float curve = settings.speedCurve != null && settings.speedCurve.length > 0 ? settings.speedCurve.Evaluate(progress) : 1f - progress;
                rig.Thrust = runReverse ? 0f : Mathf.Clamp01(curve * 1.25f);
                // 드릴 바람은 지금 속도 ÷ 출발 속도에 비례한다(멈추며 잦아든다).
                rig.DrillWind = runReverse ? 0f : settings.drillWind * Mathf.Clamp01(speed / Mathf.Max(.1f, launchSpeed));
                if (Time.time >= nextSkid)
                {
                    nextSkid = Time.time + settings.skidInterval;
                    // 불꽃은 달리는 반대쪽으로 튄다: 앞서 가는 쪽 바퀴와 뒤따르는 쪽 바퀴 접지점 두 곳.
                    int lead = (runDir == (controller.Facing >= 0 ? 1 : -1)) ? rig.WheelCount - 1 : 0;
                    Play(settings.skidFeedback, rig.WheelContactWorld(lead), MotionRotation());
                    Play(settings.skidFeedback, rig.WheelContactWorld(rig.WheelCount - 1 - lead), MotionRotation());
                }
                if (!runReverse && (wallHit || DrillMeetsWall(out _))) Impact();
                else if (runReverse && wallHit) RearImpact();
                else if (progress >= 1f || elapsed >= settings.dashDuration * 3f) EndRun();
                break;
            }
            case Phase.Stuck:
                controller.Velocity.x = 0f;
                // 유압 램이 남은 틈 + 박힘 깊이만큼 뻗어 드릴을 벽에 박는다(부품 Scale은 그대로).
                rig.Extension = impactExtension * Mathf.Clamp01(elapsed / .08f);
                if (Time.time >= nextGrind)
                {
                    nextGrind = Time.time + settings.grindInterval;
                    rig.ApplyPose();
                    Play(settings.grindFeedback, rig.DrillTipWorld, FacingRotation());
                }
                if (elapsed >= (relayPending ? settings.relayStuckTime : settings.stuckTime))
                {
                    BreakImpactedScrap();
                    if (relayPending) BeginPull();
                    else phase = Phase.Done;
                }
                break;
            case Phase.Pulling:
            {
                controller.Velocity.x = 0f;
                // 드릴을 빼고(0.14초) 후진 경로 예고 띠가 relayWarningTime 동안 보인 뒤 후진으로 이어 간다(돌지 않는다).
                // 2026-12-01 사용자 요청: 연계된 후진에도 경고를 준다(전에는 0.14초 만에 예고 없이 출발했다).
                rig.Extension = Mathf.MoveTowards(rig.Extension, 0f, Time.deltaTime / .14f * Mathf.Max(.01f, impactExtension));
                float warn = Mathf.Max(.14f, settings.relayWarningTime);
                float heat = Mathf.Clamp01(elapsed / warn);
                rig.WheelSpinOverride = -settings.burnoutWheelSpin * (.35f + .65f * heat);
                rig.SmokeBoost = .4f + .6f * heat;
                rig.Pitch = settings.crouchDegrees * heat + .55f * heat * Mathf.Sin(elapsed * 47f);
                UpdatePreview(warn - elapsed, warn);
                if (rig.Extension <= .01f && elapsed >= warn)
                {
                    drillEmbedded = false;
                    relayPending = false;
                    BeginRun(true);
                }
                break;
            }
            case Phase.RearStun:
            {
                // 꼬리로 들이받은 반동으로 앞으로 조금 튕긴 뒤 멈춰 있다.
                float k = elapsed / Mathf.Max(.05f, settings.rearBounceTime);
                if (k < 1f)
                {
                    float peak = settings.rearBounceDistance / Mathf.Max(.05f, settings.rearBounceTime) * Mathf.PI * .5f;
                    controller.Velocity.x = -runDir * peak * Mathf.Sin(k * Mathf.PI);
                }
                else controller.Velocity.x = 0f;
                if (elapsed >= settings.rearStunTime) phase = Phase.Done;
                break;
            }
        }
    }

    // 드릴 축 높이에서 루트부터 드릴 끝 + 이번 프레임 이동량까지 벽 또는 착지한 2페이즈 압착 스크랩이 있는지(모터 질의).
    // 10차: 2페이즈 압착 스크랩 플랫폼은 탄막 없이 파이오니어의 돌진을 막고 멈추게 하는 장애물 역할을 한다.
    private bool DrillMeetsWall(out float gap, out PioneerFallingScrapPlatform hitScrap)
    {
        gap = 0f;
        hitScrap = null;
        if (controller.Motor == null) return false;
        float reach = rig.DrillReach;
        float ahead = Mathf.Abs(controller.Velocity.x) * Mathf.Max(Time.deltaTime, Time.fixedDeltaTime) + .05f;
        var origin = (Vector2)transform.position + Vector2.up * rig.DrillAxisHeight;
        var hit = controller.Motor.RaycastEnvironment(origin, Vector2.right * controller.Facing, reach + ahead);
        if (hit.collider == null) return false;
        hitScrap = hit.collider.GetComponentInParent<PioneerFallingScrapPlatform>();
        gap = Mathf.Max(0f, hit.distance - reach);
        return true;
    }

    private bool DrillMeetsWall(out float gap) => DrillMeetsWall(out gap, out _);

    private void BreakImpactedScrap()
    {
        if (impactedScrap == null) return;
        var scrap = impactedScrap;
        impactedScrap = null;
        if (scrap.IsAlive) scrap.BreakByBoss(controller);
    }

    private void Impact()
    {
        wallHit = false;
        SetWallSubscription(false);
        DrillMeetsWall(out float gap, out var hitScrap);
        if (hitScrap != null)
        {
            impactedScrap = hitScrap;
            StoppedByScrap = true;
        }
        LastImpactGap = gap;
        impactExtension = Mathf.Min(Mathf.Min(rig.MaxExtension, settings.maxImpactExtension), gap + settings.impactExtension);
        ImpactCount++;
        drillEmbedded = true;
        phase = Phase.Stuck;
        phaseStart = Time.time;
        nextGrind = Time.time + settings.grindInterval;
        controller.Velocity.x = 0f;
        rig.Thrust = .2f;
        rig.DrillWind = 0f;
        rig.Kick(settings.impactKickDegrees);
        rig.ApplyPose();
        // 충돌 지점 = 드릴 끝이 벽 표면에 닿는 자리(램이 뻗기 전 끝 + 틈)
        LastImpactPoint = rig.DrillTipWorld + Vector2.right * controller.Facing * gap;
        Play(settings.impactFeedback, LastImpactPoint, FacingRotation());
    }

    private void RearImpact()
    {
        wallHit = false;
        SetWallSubscription(false);
        RearImpactCount++;
        phase = Phase.RearStun;
        phaseStart = Time.time;
        controller.Velocity.x = 0f;
        rig.Thrust = 0f;
        // 브레이크 중에 꼬리가 벽(또는 2페이즈 압착 스크랩 플랫폼)에 닿으면 잠긴 바퀴·떨림·'끼익' 소리를 멈추고 들이받는다.
        StopBrakeLoop();
        rig.BrakeShake = 0f;
        rig.WheelSpinOverride = float.NaN;
        rig.Pitch = 0f;
        rig.Kick(settings.rearKickDegrees);
        rig.ApplyPose();
        LastImpactPoint = rig.RearEndWorld;
        // 후방 충돌 지점 바로 뒤에 2페이즈 압착 스크랩이 있으면 충돌 정지 후 탄막 없이 깔끔히 부순다.
        var rearBounds = new Bounds(new Vector3(LastImpactPoint.x + runDir * 1.1f, rig.FeetWorldY + 1.6f, 0f), new Vector3(2.8f, 3.4f, 2f));
        var rearScrap = PioneerFallingScrapPlatform.FindIntersecting(controller, rearBounds);
        if (rearScrap != null)
        {
            StoppedByScrap = true;
            rearScrap.BreakByBoss(controller);
        }
        Play(settings.rearImpactFeedback, LastImpactPoint, MotionRotation());
    }

    private void BeginPull()
    {
        phase = Phase.Pulling;
        phaseStart = Time.time;
        rig.Thrust = 0f;
        rig.ApplyPose();
        Play(settings.retractFeedback, rig.DrillTipWorld, FacingRotation());
        ShowRelayWarning();
    }

    // 왕복 돌진의 후진 예고: 꼬리 끝에서 후진 방향으로 후진 거리만큼 띠를 그린다(전방 준비의 예고와 같은 띠·색).
    private void ShowRelayWarning()
    {
        warnReverse = true;
        Play(settings.igniteFeedback, rig.WheelContactWorld(rig.WheelCount - 1), FacingRotation());
        ShowPreview(0f);
    }

    // 벽 없이 거리를 다 달렸다: 왕복이면 멈춘 채 후진 경로를 예고한 뒤 후진으로 이어 가고(드릴은 박혀 있지 않다), 아니면 끝낸다.
    private void EndRun()
    {
        SetWallSubscription(false);
        rig.DrillWind = 0f;
        Play(settings.brakeFeedback, rig.WheelContactWorld(runDir == (controller.Facing >= 0 ? 1 : -1) ? rig.WheelCount - 1 : 0), MotionRotation());
        if (relayPending && !runReverse)
        {
            controller.Velocity.x = 0f;
            rig.Thrust = 0f;
            phase = Phase.Pulling;
            phaseStart = Time.time;
            ShowRelayWarning();
            return;
        }
        phase = Phase.Done;
    }

    protected override bool CanFinishExecute(float elapsed) => phase == Phase.Done || elapsed >= 12f;

    // ===================== 회수
    protected override void OnRecoverStart()
    {
        SetWallSubscription(false);
        ReturnPreview();
        StopBrakeLoop();
        StopRumble();
        rig.Thrust = 0f;
        rig.DrillWind = 0f;
        rig.BrakeShake = 0f;
        rig.WheelSpinOverride = float.NaN;
        rig.SmokeBoost = .4f;
        rig.DrillSpinTarget = settings.aimSpin * .4f;
        if (drillEmbedded)
        {
            rig.ApplyPose();
            Play(settings.retractFeedback, rig.DrillTipWorld, FacingRotation());
        }
        phase = Phase.None;
    }

    protected override void OnRecover(float t)
    {
        rig.Extension = Mathf.MoveTowards(rig.Extension, 0f, Time.deltaTime / .25f * Mathf.Max(.01f, impactExtension));
        rig.SmokeBoost = .4f * (1f - Mathf.Clamp01(t / Mathf.Max(.05f, data.recoverTime)));
        if (drillEmbedded && t < settings.backOffTime)
        {
            float k = t / settings.backOffTime;
            float peak = settings.backOffDistance / Mathf.Max(.05f, settings.backOffTime) * Mathf.PI * .5f;
            controller.Velocity.x = -controller.Facing * peak * Mathf.Sin(k * Mathf.PI);
        }
        else controller.Velocity.x = Mathf.MoveTowards(controller.Velocity.x, 0f, 60f * Time.deltaTime);
    }

    protected override void OnStop()
    {
        bool paused = brain != null && brain.IsPaused;
        Cleanup();
        if (paused) controller.Velocity = Vector2.zero;
    }

    // 달리는 동안 이어지는 화면 떨림. 세기가 눈에 띄게 달라질 때만 다시 건다(땅속 습격·ChasingGrinder와 같은 방식).
    private void UpdateRumble(float level)
    {
        if (level < .02f) { StopRumble(); return; }
        if (rumble != null && Mathf.Abs(level - rumbleLevel) < .04f) return;
        StopRumble();
        if (FeedbackPlayer.Instance == null) return;
        rumble = FeedbackPlayer.Instance.BeginHeldShake(level, transform.position);
        rumbleLevel = level;
    }

    private void StopRumble()
    {
        if (rumble == null) return;
        // 계속 이어지는 떨림이라 끝내지 않으면 영원히 남는다. FeedbackPlayer가 먼저 사라졌어도 직접 끝낸다.
        if (FeedbackPlayer.Instance != null) FeedbackPlayer.Instance.EndHeldShake(rumble);
        else if (CinemachineImpulseManager.Instance != null) rumble.Cancel(CinemachineImpulseManager.Instance.CurrentTime, false);
        rumble = null;
        rumbleLevel = 0f;
    }

    private void Cleanup()
    {
        SetWallSubscription(false);
        ReturnPreview();
        StopBrakeLoop();
        StopRumble();
        brakeEngaged = false;
        if (rig != null)
        {
            rig.ResetMechanism();
            if (rig.IsTurning) rig.AbortTurn();
        }
        if (controller != null) controller.IgnoreExternalForces = false;
        phase = Phase.None;
        windupTurning = false;
        relayPending = false;
        warnReverse = false;
        drillEmbedded = false;
    }

    private void HandleWallHit()
    {
        if (State != AbilityState.Execute || phase != Phase.Charging) return;
        float push = controller.Velocity.x;
        if (Mathf.Abs(push) > .5f && (int)Mathf.Sign(push) == runDir) wallHit = true;
    }

    private void SetWallSubscription(bool value)
    {
        if (controller == null || wallSubscribed == value) return;
        if (value) controller.OnWallHit += HandleWallHit;
        else controller.OnWallHit -= HandleWallHit;
        wallSubscribed = value;
    }

    // ===================== 예고 띠: 전방은 드릴 끝 앞에서, 후방은 꼬리 끝 뒤에서 진행 방향으로 몸 높이를 덮는다.
    // 바닥 걸림(previewWidth * 0.5f > previewHeight)이나 벽 파묻힘 때문에 경고가 사라지는 버그를 막기 위해
    // 모터 RaycastEnvironment로 벽까지 실제 길이를 구하고, LaserPreviewLine에 얇은 캐스트 반경(0.15)과 고강도 발광을 적용하며,
    // 상하 붉은 경계선 + 진행 방향 경고 화살표(>>>) 오버레이를 함께 그려 돌진·후방돌진 경고를 확실히 알린다.
    private bool PreviewReverse => runReverse || warnReverse;
    private float PreviewLengthFor() => PreviewReverse ? settings.dashDistance : settings.previewLength;

    private Vector2 PreviewOrigin()
    {
        rig.ApplyPose();
        int dir = PreviewReverse ? -controller.Facing : controller.Facing;
        float x = PreviewReverse ? rig.RearEndWorld.x : rig.DrillTipWorld.x;
        float y = rig.FeetWorldY + Mathf.Max(0.8f, settings.previewHeight);
        // 드릴 끝이나 꼬리가 벽 표면에 바짝 붙어 시작할 때 시작점이 벽 속에 들어가 경고선이 0이 되는 현상을 막는다.
        if (controller.Motor != null)
        {
            float rootX = transform.position.x;
            float offset = (x - rootX) * dir;
            if (offset > 0.1f)
            {
                var hit = controller.Motor.RaycastEnvironment(new Vector2(rootX, y), Vector2.right * dir, offset + 0.12f);
                if (hit.collider != null)
                    x = hit.point.x - dir * 0.15f;
            }
        }
        return new Vector2(x, y);
    }

    private Vector2 PreviewDirection() => Vector2.right * (PreviewReverse ? -controller.Facing : controller.Facing);

    private float ResolvePreviewSpan(Vector2 origin, Vector2 direction, float maxLength)
    {
        if (controller.Motor == null || maxLength <= 0.05f) return Mathf.Max(0f, maxLength);
        // 10차: 2페이즈 압착 스크랩 플랫폼에서도 파이오니어 돌진이 멈추므로 예고선도 그 앞까지 정확히 끊어 보여 준다.
        var hit = controller.Motor.RaycastEnvironment(origin, direction, maxLength);
        return hit.collider != null ? Mathf.Max(0.4f, hit.distance) : maxLength;
    }

    private void ShowPreview(float duration)
    {
        ReturnPreview();
        Vector2 origin = PreviewOrigin();
        Vector2 dir = PreviewDirection();
        PreviewLength = PreviewLengthFor();
        LastRenderedPreviewSpan = ResolvePreviewSpan(origin, dir, PreviewLength);

        if (settings.previewLinePrefab != null && WorldEntityPool.Instance != null)
        {
            preview = WorldEntityPool.Instance.Spawn(settings.previewLinePrefab, origin, Quaternion.identity);
            if (preview != null)
            {
                // 얇은 반경(0.15)으로 바닥 충돌에 의한 경고 누락을 원천 차단하고, 즉각적·고대비 발광으로 표시한다.
                preview.SetCastRadiusOverride(0.15f);
                preview.SetEmissionOverride(3.0f, 5.8f, 0.07f);
                Color vivid = new Color(
                    Mathf.Max(0.95f, settings.previewColor.r),
                    Mathf.Min(0.18f, settings.previewColor.g),
                    Mathf.Min(0.05f, settings.previewColor.b),
                    1f);
                preview.Show(origin, dir, PreviewLength, settings.previewWidth,
                    settings.previewBlockMask, vivid, duration);
            }
        }

        UpdateWarningOverlay(origin, dir, LastRenderedPreviewSpan, 1f, 1f);
    }

    private void UpdatePreview(float remaining, float total)
    {
        // 도중에 풀 반환이나 타이밍 문제로 경고선이 꺼졌다면 즉시 다시 켜서 경고가 누락되지 않도록 보장한다.
        if (preview == null || !preview.isActiveAndEnabled)
        {
            if (settings.previewLinePrefab != null && WorldEntityPool.Instance != null)
            {
                ShowPreview(0f);
            }
        }

        Vector2 origin = PreviewOrigin();
        Vector2 dir = PreviewDirection();
        LastRenderedPreviewSpan = ResolvePreviewSpan(origin, dir, PreviewLength);

        if (preview != null && preview.isActiveAndEnabled)
        {
            preview.SetOrigin(origin);
            preview.SetDirection(dir);
            preview.SetLength(PreviewLength);
            preview.UpdatePreviewVisual(Mathf.Max(0f, remaining), Mathf.Max(.05f, total));
        }

        UpdateWarningOverlay(origin, dir, LastRenderedPreviewSpan, Mathf.Max(0f, remaining), Mathf.Max(.05f, total));
    }

    private void ReturnPreview()
    {
        if (preview != null)
        {
            if (preview.isActiveAndEnabled) preview.ForceReturnToPool();
            preview = null;
        }
        if (warningOverlayRenderer != null) warningOverlayRenderer.enabled = false;
    }

    private void EnsureWarningOverlay()
    {
        if (warningOverlayGo != null) return;
        warningOverlayGo = new GameObject(name + "_ChargeWarning");
        warningOverlayMesh = new Mesh { name = "PioneerChargeWarningMesh" };
        warningOverlayMesh.MarkDynamic();
        warningOverlayGo.AddComponent<MeshFilter>().sharedMesh = warningOverlayMesh;
        warningOverlayRenderer = warningOverlayGo.AddComponent<MeshRenderer>();
        var shader = Shader.Find("Sprites/Default") ?? Shader.Find("Universal Render Pipeline/2D/Sprite-Unlit-Default");
        warningOverlayMaterial = shader != null ? new Material(shader) : null;
        warningOverlayRenderer.sharedMaterial = warningOverlayMaterial;
        int particleLayer = SortingLayer.NameToID("Particle");
        warningOverlayRenderer.sortingLayerID = particleLayer != 0 ? particleLayer : SortingLayer.NameToID("Player");
        warningOverlayRenderer.sortingOrder = 6;
        warningOverlayRenderer.enabled = false;
    }

    private void UpdateWarningOverlay(Vector2 origin, Vector2 dir, float span, float remaining, float total)
    {
        if (span <= 0.1f)
        {
            if (warningOverlayRenderer != null) warningOverlayRenderer.enabled = false;
            return;
        }
        EnsureWarningOverlay();
        warningOverlayGo.transform.position = Vector3.zero;
        warningOverlayGo.transform.rotation = Quaternion.identity;

        float chargeT = 1f - Mathf.Clamp01(remaining / Mathf.Max(0.05f, total));
        bool flash = remaining <= 0.25f && (Mathf.FloorToInt(Time.time * 22f) % 2 == 0);
        float halfH = Mathf.Max(0.6f, settings.previewWidth * 0.48f);
        float borderThick = flash ? 0.16f : 0.11f;
        float sign = dir.x >= 0f ? 1f : -1f;

        Color bandFill = flash
            ? new Color(1f, 0.30f, 0.12f, 0.34f)
            : new Color(1f, 0.08f, 0.02f, Mathf.Lerp(0.14f, 0.26f, chargeT));
        Color borderCol = flash
            ? new Color(1f, 0.92f, 0.78f, 0.98f)
            : new Color(1f, 0.12f, 0.04f, 0.94f);
        Color chevronCol = flash
            ? new Color(1f, 0.96f, 0.86f, 0.96f)
            : new Color(1f, 0.26f, 0.06f, Mathf.Lerp(0.65f, 0.95f, chargeT));

        warnVerts.Clear();
        warnColors.Clear();
        warnTris.Clear();

        float x0 = origin.x;
        float x1 = origin.x + sign * span;
        float xMin = Mathf.Min(x0, x1), xMax = Mathf.Max(x0, x1);
        float yMid = origin.y;

        // 반투명 붉은 위험 구역 채움 + 위·아래 선명한 빨간 경계선 2줄 + 출발/도착 수직 끝선
        AddWarnQuad(xMin, yMid - halfH, xMax, yMid + halfH, bandFill);
        AddWarnQuad(xMin, yMid + halfH - borderThick, xMax, yMid + halfH + borderThick * 0.4f, borderCol);
        AddWarnQuad(xMin, yMid - halfH - borderThick * 0.4f, xMax, yMid - halfH + borderThick, borderCol);
        AddWarnQuad(x0 - 0.08f, yMid - halfH, x0 + 0.08f, yMid + halfH, borderCol);
        AddWarnQuad(x1 - 0.10f, yMid - halfH, x1 + 0.10f, yMid + halfH, borderCol);

        // 진행 방향을 향해 빠르게 흘러가는 경고 화살표(>>>) 쉐브론
        const float spacing = 2.6f;
        float scroll = Mathf.Repeat(Time.time * Mathf.Lerp(9f, 18f, chargeT), spacing);
        float arrowH = halfH * 0.62f;
        float arrowW = 0.85f;
        float stroke = 0.18f;
        for (float d = scroll; d < span - 0.6f; d += spacing)
        {
            float tipX = x0 + sign * (d + arrowW);
            float tailX = x0 + sign * d;
            if ((sign > 0f && tipX > xMax - 0.1f) || (sign < 0f && tipX < xMin + 0.1f)) continue;
            AddWarnChevron(tailX, tipX, yMid, arrowH, stroke, sign, chevronCol);
        }

        warningOverlayMesh.Clear();
        warningOverlayMesh.SetVertices(warnVerts);
        warningOverlayMesh.SetColors(warnColors);
        warningOverlayMesh.SetTriangles(warnTris, 0);
        warningOverlayMesh.RecalculateBounds();
        warningOverlayRenderer.enabled = true;
    }

    private void AddWarnQuad(float left, float bottom, float right, float top, Color color)
    {
        int i = warnVerts.Count;
        warnVerts.Add(new Vector3(left, bottom, 0f));
        warnVerts.Add(new Vector3(left, top, 0f));
        warnVerts.Add(new Vector3(right, top, 0f));
        warnVerts.Add(new Vector3(right, bottom, 0f));
        warnColors.Add(color); warnColors.Add(color); warnColors.Add(color); warnColors.Add(color);
        warnTris.Add(i); warnTris.Add(i + 1); warnTris.Add(i + 2);
        warnTris.Add(i); warnTris.Add(i + 2); warnTris.Add(i + 3);
    }

    private void AddWarnChevron(float tailX, float tipX, float yMid, float halfH, float stroke, float sign, Color color)
    {
        float innerTail = tailX + sign * stroke;
        float innerTip = tipX + sign * stroke;
        bool flip = sign < 0f;
        // 위쪽 팔
        int i = warnVerts.Count;
        warnVerts.Add(new Vector3(tailX, yMid + halfH, 0f));
        warnVerts.Add(new Vector3(innerTail, yMid + halfH, 0f));
        warnVerts.Add(new Vector3(innerTip, yMid, 0f));
        warnVerts.Add(new Vector3(tipX, yMid, 0f));
        warnColors.Add(color); warnColors.Add(color); warnColors.Add(color); warnColors.Add(color);
        if (!flip)
        {
            warnTris.Add(i); warnTris.Add(i + 1); warnTris.Add(i + 2);
            warnTris.Add(i); warnTris.Add(i + 2); warnTris.Add(i + 3);
        }
        else
        {
            warnTris.Add(i); warnTris.Add(i + 2); warnTris.Add(i + 1);
            warnTris.Add(i); warnTris.Add(i + 3); warnTris.Add(i + 2);
        }
        // 아래쪽 팔
        int j = warnVerts.Count;
        warnVerts.Add(new Vector3(tipX, yMid, 0f));
        warnVerts.Add(new Vector3(innerTip, yMid, 0f));
        warnVerts.Add(new Vector3(innerTail, yMid - halfH, 0f));
        warnVerts.Add(new Vector3(tailX, yMid - halfH, 0f));
        warnColors.Add(color); warnColors.Add(color); warnColors.Add(color); warnColors.Add(color);
        if (!flip)
        {
            warnTris.Add(j); warnTris.Add(j + 1); warnTris.Add(j + 2);
            warnTris.Add(j); warnTris.Add(j + 2); warnTris.Add(j + 3);
        }
        else
        {
            warnTris.Add(j); warnTris.Add(j + 2); warnTris.Add(j + 1);
            warnTris.Add(j); warnTris.Add(j + 3); warnTris.Add(j + 2);
        }
    }

    // 방향이 있는 효과는 오른쪽 기준으로 만들고, 왼쪽을 볼 때(또는 왼쪽으로 달릴 때) 뒤집어 재생한다.
    private Quaternion FacingRotation() => controller.Facing >= 0 ? Quaternion.identity : Quaternion.Euler(0f, 180f, 0f);
    private Quaternion MotionRotation() => runDir >= 0 ? Quaternion.identity : Quaternion.Euler(0f, 180f, 0f);

    private void Play(FeedbackDataSO feedback, Vector2 position, Quaternion rotation)
    {
        if (feedback == null || feedbackPlayer == null) return;
        feedbackPlayer.PlayExact(feedback, position, rotation, controller);
    }
}
