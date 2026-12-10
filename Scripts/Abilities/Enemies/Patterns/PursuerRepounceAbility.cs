using UnityEngine;

// 추적자(Pursuer) 광폭 재덮치기(예약 전용). 광폭에서 잡기 돌진(PursuerLungeAbility)이 빗나가면, 잡기 돌진의 OnStop이 Arm 후 ForceNextAbility로 1회 예약한다.
// - 예약 없이(Arm 없이) 시작되었거나 광폭이 아니면(requireBerserk) 아무것도 하지 않고 바로 끝난다(무해).
// - 준비(Settings.windupTime 0.35초): 잡기 돌진과 같은 예고(톱날 Attack·불꽃·배 가시 .45·몸 위험 발광·마지막 .15초 코어 깜빡임·예고선).
//   준비 시계는 이 패턴이 갖고, 돌아서는 동안 0으로 되돌린 뒤 예고선 수명을 다시 지정한다.
// - 실행·회수: PursuerPounce·PursuerCatch로 잡기 돌진과 같은 덮치기(잡기 돌진 SO의 조준·돌진·잡기 피해 비율·밀어냄·물러남 — 공용).
//   잡으면 잡기 자세 → 돌아서서 물러남, 빗나가면 recoverTime(0.45초) 멈춤. 다시 재덮치기를 예약하지 않는다.
// - 끝나면(OnStop) 잡기 돌진의 쿨타임을 처음부터 다시 센다(lunge.RestartCooldown).
public sealed class PursuerRepounceAbility : AiAbility
{
    private const float AimFaceThreshold = .15f;
    private const float WindupTimeoutScale = 4f;

    [Header("Pursuer")]
    [SerializeField] private PursuerUnit unit;
    [Tooltip("거미 리그(자세·톱날·돌아서기). 비어 있으면 같은 루트에서 찾습니다.")]
    [SerializeField] private SpiderRig rig;
    [Tooltip("수치를 함께 쓰는 잡기 돌진입니다. 조준·돌진·잡기 피해·밀어냄·물러남은 잡기 돌진(Pursuer_Lunge_Data) 값을 씁니다(공용). 비어 있으면 같은 루트에서 찾습니다.")]
    [SerializeField] private PursuerLungeAbility lunge;

    private PursuerRepounceDataSO settings;
    private PursuerCatch catcher;
    private PursuerPounce pounce;
    private bool armed;
    private bool aborted;
    private bool berserkAtStart;
    private float windupDuration;
    private float windupClock;
    private bool turnedDuringWindup;
    private Transform aimTarget;

    public PursuerRepounceDataSO Settings => settings != null ? settings : data as PursuerRepounceDataSO;
    public bool Caught => catcher != null && catcher.Caught;
    /// <summary>이번 생성에서 실제로 시작한(예약을 받아 덮친) 횟수.</summary>
    public int Uses { get; private set; }
    public override bool IsBodyAttackActive => false;

    // 검증용
    public bool Armed => armed;
    public bool Aborted => aborted;
    public Vector2 Direction => pounce != null ? pounce.Direction : Vector2.right;
    public bool PreviewVisible => pounce != null && pounce.PreviewVisible;
    public float WindupClock => windupClock;

    private int Level => unit != null ? unit.BerserkLevel : 0;
    private bool RequireBerserk => Settings == null || Settings.requireBerserk;
    private PursuerLungeDataSO LungeSettings => lunge != null ? lunge.Settings : null;

    /// <summary>잡기 돌진이 끝날 때 예약을 받을 수 있는가(꺼져 있거나 실행 중이거나, 광폭 조건이 맞지 않으면 false).</summary>
    public bool CanArm => isActiveAndEnabled && data != null && !IsRunning && LungeSettings != null && (!RequireBerserk || Level > 0);

    /// <summary>잡기 돌진이 예약 직전에 부른다. 예약 없이 시작된 재덮치기는 바로 끝난다.</summary>
    public void Arm() => armed = true;

    private void Awake()
    {
        settings = data as PursuerRepounceDataSO;
        if (unit == null) unit = GetComponent<PursuerUnit>();
        if (rig == null) rig = GetComponent<SpiderRig>();
        if (lunge == null) lunge = GetComponent<PursuerLungeAbility>();
    }

    private void OnEnable()
    {
        armed = false;
        Uses = 0;
    }

    private void OnDisable()
    {
        armed = false;
        if (pounce != null) pounce.Cleanup();
        else if (controller != null) controller.IgnoreExternalForces = false;
    }

    private void EnsureHelpers()
    {
        if (catcher != null || controller == null) return;
        catcher = new PursuerCatch(controller, unit);
        pounce = new PursuerPounce(controller, catcher, transform);
    }

    // ===== 준비 =====
    protected override void OnWindupStart()
    {
        EnsureHelpers();
        bool wasArmed = armed;
        armed = false;
        berserkAtStart = Level > 0;
        windupClock = 0f;
        turnedDuringWindup = false;
        aborted = !wasArmed || pounce == null || LungeSettings == null || (RequireBerserk && !berserkAtStart);
        if (aborted) return;
        Uses++;
        windupDuration = Mathf.Max(0f, data.windupTime);
        aimTarget = EnemyTargeting.TargetOf(controller);
        if (unit != null) unit.SetPose(PursuerUnit.Pose.Windup);
        pounce.BeginAim(LungeSettings, aimTarget, berserkAtStart, windupDuration);
        FaceAim();
        PursuerPounce.ApplyWindupRig(rig, 0f, windupDuration);
    }

    protected override bool CanFinishWindup(float elapsed)
    {
        if (aborted) return true;
        // 시간 상한(잡기 돌진과 같은 규칙): 돌아서는 중이면 끝날 때까지 기다리고, 1초를 더 넘기면 넘어간다(남은 돌아서기는 OnExecuteStart가 멈춘다).
        float timeout = windupDuration * WindupTimeoutScale + 1f;
        if (elapsed >= timeout && (rig == null || !rig.IsTurning || elapsed >= timeout + 1f)) return true;
        return windupClock >= windupDuration && (rig == null || !rig.IsTurning);
    }

    protected override void OnWindup(float t)
    {
        float dt = Time.deltaTime;
        controller.Velocity = Vector2.MoveTowards(controller.Velocity, Vector2.zero, 30f * dt);
        if (aborted) return;
        pounce.AdvanceWindup(rig, ref windupClock, ref turnedDuringWindup, windupDuration, dt);
        pounce.UpdateAim(windupDuration > 0f ? windupClock / windupDuration : 1f);
        if (!pounce.Locked) FaceAim();
        PursuerPounce.ApplyWindupRig(rig, windupClock, windupDuration);
    }

    private void FaceAim() => PursuerPounce.FaceToward(controller, rig, (Vector2)transform.position + pounce.Direction, AimFaceThreshold);

    // ===== 실행 =====
    protected override void OnExecuteStart()
    {
        // 돌진 중 90° 반전 방지: 남은 돌아서기를 멈춘다.
        if (rig != null && rig.IsTurning) rig.AbortTurn();
        if (aborted) return;
        if (unit != null) unit.SetPose(PursuerUnit.Pose.Dash);
        PursuerPounce.ApplyDashRig(rig, pounce.Direction);
        pounce.BeginDash();
    }

    protected override void OnExecute(float t)
    {
        if (aborted)
        {
            controller.Velocity = Vector2.zero;
            return;
        }
        pounce.UpdateDash(Time.deltaTime);
    }

    protected override bool CanFinishExecute(float elapsed) => aborted || pounce.Stopped || Caught || elapsed >= data.executeTime;

    // ===== 회수 =====
    protected override void OnRecoverStart()
    {
        if (aborted) return;
        if (rig != null)
        {
            rig.LockFacing = false;
            rig.CoreBlink = false;
            rig.Heat = 0f;
            rig.TrapExtend = float.NaN;
            rig.Danger = false;
            rig.Sparks = false;
            rig.WantDir = Vector2.zero;
            rig.RequestedStance = SpiderRig.Stance.Walk;
            rig.Saw = SpiderRig.SawMode.Chase;
            if (!Caught) rig.ExtraCrouch = .15f;
        }
        if (unit != null) unit.SetPose(Caught ? PursuerUnit.Pose.Retreat : PursuerUnit.Pose.Hunt);
    }

    protected override void OnRecover(float t)
    {
        if (aborted) return;
        if (Caught)
        {
            catcher.UpdateRecover(LungeSettings, t, rig, aimTarget, pounce.Direction);
            return;
        }
        controller.Velocity = Vector2.MoveTowards(controller.Velocity, Vector2.zero, 40f * Time.deltaTime);
    }

    protected override bool CanFinishRecover(float elapsed)
        => aborted || elapsed >= (Caught ? PursuerCatch.RecoverSeconds(LungeSettings) : data.recoverTime);

    protected override void OnStop()
    {
        bool paused = brain != null && brain.IsPaused;
        armed = false;
        if (pounce != null) pounce.Cleanup();
        else if (controller != null) controller.IgnoreExternalForces = false;
        if (rig != null) rig.ResetRequests();
        if (paused && controller != null) controller.Velocity = Vector2.zero;
        if (unit != null) unit.SetPose(PursuerUnit.Pose.Hunt);
        // 재덮치기를 실제로 했으면 잡기 돌진 쿨타임을 지금부터 다시 센다(예약 없이 끝난 경우는 건드리지 않는다).
        if (!aborted && lunge != null) lunge.RestartCooldown();
        aborted = false;
    }
}
