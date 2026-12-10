using UnityEngine;

// 추적자(Pursuer) 잡기 돌진(덮치기). 추격(PursuerHuntAbility)이 시작 조건을 확인하고 예약한다(가중치 선택에는 참여하지 않는다).
// 준비: 제자리에 멈춰 플레이어를 겨누고 붉은 예고선을 그린다(톱날 1080°/s·불꽃·배 가시 .45·몸 위험 발광, 마지막 .15초 코어 깜빡임).
//       준비 시간의 aimLockRatio까지는 따라 겨누고, 그 뒤에는 방향·거리를 고정한다. 준비 시계는 이 패턴이 갖고,
//       돌아서는 동안 0으로 되돌린 뒤(돌아선 뒤 예고 전체를 다시 보여 준다) 예고선 수명을 다시 지정한다.
// 실행: 방향을 잠그고(rig.LockFacing) 고정한 방향으로 직선 돌진한다(PursuerPounce — Velocity → RaycastMotor2D, 판정 PursuerCatch.Sweep).
// 잡기: Player 최대 체력 비율 피해(PursuerCatch.RatioDamage). 잡으면 잡기 자세(catchPoseSeconds) → 돌아서서 머리부터 retreatSeconds 동안 물러난다.
// 빗나감: recoverTime 동안 멈춘다. 광폭이면 이 동안 톱날·불꽃을 유지하고, 끝나면 광폭 재덮치기(PursuerRepounceAbility)를 1회 예약한다.
// 광폭(PursuerUnit.BerserkLevel > 0, 준비 시작 때 정함)이면 준비 시간·쿨타임이 짧고 잡기 피해 비율이 크다. 쿨타임은 이 패턴이 끝난 때부터 직접 센다.
// 방향 전환은 모두 리그(SpiderRig)를 거친다. 리그가 없으면 1차 동작(즉시 반전)으로 대신한다.
public sealed class PursuerLungeAbility : AiAbility
{
    // 겨눈 방향 쪽으로 돌아서는 문턱. 리그의 머리 우선 규칙(dot(진행, Forward) > −.2)보다 작아야 돌진이 머리부터 나간다.
    private const float AimFaceThreshold = .15f;
    // 빗나간 뒤 멈춰 있는 동안 플레이어 쪽으로 돌아서는 문턱(추격의 플레이어 문턱과 같은 값).
    private const float MissFaceThreshold = .3f;
    // 플레이어가 계속 등 뒤로 돌아 준비가 끝나지 않는 일을 막는 상한(준비 시간 × 이 배수 + 1초).
    private const float WindupTimeoutScale = 4f;

    [Header("Pursuer")]
    [SerializeField] private PursuerUnit unit;
    [Tooltip("광폭에서 빗나가면 1회 예약하는 재덮치기입니다. 비어 있으면 같은 루트에서 찾습니다.")]
    [SerializeField] private PursuerRepounceAbility repounce;
    [Tooltip("거미 리그(자세·톱날·돌아서기). 비어 있으면 같은 루트에서 찾습니다.")]
    [SerializeField] private SpiderRig rig;

    private PursuerLungeDataSO settings;
    private PursuerCatch catcher;
    private PursuerPounce pounce;
    private float lastEndTime = float.NegativeInfinity;

    private Transform aimTarget;
    private bool berserkAtStart;
    private float windupDuration;
    private float windupClock;
    private bool turnedDuringWindup;
    private bool dashStarted;
    private bool repounceSignal;

    public PursuerLungeDataSO Settings => settings != null ? settings : data as PursuerLungeDataSO;
    public Vector2 Direction => pounce != null ? pounce.Direction : Vector2.right;
    public float Reach => pounce != null ? pounce.Reach : 0f;
    public float Traveled => pounce != null ? pounce.Traveled : 0f;
    public bool Locked => pounce != null && pounce.Locked;
    public bool Stopped => pounce != null && pounce.Stopped;
    public bool Caught => catcher != null && catcher.Caught;
    public bool BerserkAtStart => berserkAtStart;
    public float WindupDuration => windupDuration;
    public int CatchCount => catcher != null ? catcher.CatchCount : 0;
    public bool PreviewVisible => pounce != null && pounce.PreviewVisible;
    public Vector2 RetreatGoal => catcher != null ? catcher.LastRetreatGoal : Vector2.zero;
    /// <summary>돌진을 시작하는 최소 거리(칸). 이보다 가까우면 톱날 찌르기가 맡는다.</summary>
    public float MinRange => Settings != null ? Settings.minRange : 0f;
    public override bool IsBodyAttackActive => false;

    // 검증용
    public float WindupClock => windupClock;
    public bool RepounceSignal => repounceSignal;
    public PursuerRepounceAbility Repounce => repounce;

    private int Level => unit != null ? unit.BerserkLevel : 0;

    /// <summary>광폭 여부에 따른 준비 시간(초).</summary>
    public float WindupTime(bool berserk) => berserk ? Settings.berserkWindupTime : Settings.windupTime;
    /// <summary>광폭 여부에 따른 쿨타임(초, 패턴이 끝난 때부터).</summary>
    public float CooldownTime(bool berserk) => berserk ? Settings.berserkCooldown : Settings.cooldown;
    public float CooldownLeft => Settings == null ? 0f : Mathf.Max(0f, lastEndTime + CooldownTime(Level > 0) - Time.time);

    /// <summary>쿨타임을 지금부터 다시 센다(광폭 재덮치기가 끝날 때 부른다).</summary>
    public void RestartCooldown() => lastEndTime = Time.time;

    private void Awake()
    {
        settings = data as PursuerLungeDataSO;
        if (unit == null) unit = GetComponent<PursuerUnit>();
        if (repounce == null) repounce = GetComponent<PursuerRepounceAbility>();
        if (rig == null) rig = GetComponent<SpiderRig>();
    }

    private void OnEnable() => lastEndTime = float.NegativeInfinity;

    private void OnDisable()
    {
        if (pounce != null) pounce.Cleanup();
        else if (controller != null) controller.IgnoreExternalForces = false;
        dashStarted = false;
        repounceSignal = false;
    }

    // controller는 AiBrain.Start → Initialize에서야 들어오므로 첫 준비 때 만든다.
    private void EnsureHelpers()
    {
        if (catcher != null || controller == null) return;
        catcher = new PursuerCatch(controller, unit);
        pounce = new PursuerPounce(controller, catcher, transform);
    }

    /// <summary>
    /// position(몸 중심)에서 target을 향해 지금 돌진을 시작할 수 있는가: 실행 중이 아니고, 자기 쿨타임이 지났고, 겨눔점이 minRange ~ range 안이며,
    /// 몸(이동 상자)이 겨눔점 근처(1칸 앞)까지 지형에 막히지 않는다(벽 너머의 플레이어에게는 돌진하지 않는다). 좁은 통로라는 이유로는 막지 않는다.
    /// </summary>
    public bool CanBeginFrom(Vector2 position, Transform target)
    {
        var s = Settings;
        if (s == null || IsRunning || !isActiveAndEnabled || controller == null || controller.Motor == null) return false;
        if (repounce != null && repounce.IsRunning) return false;
        if (target == null || !target.gameObject.activeInHierarchy || CooldownLeft > 0f) return false;
        return pounce != null
            ? pounce.CanBeginFrom(s, position, target, out _)
            : PursuerPounce.Evaluate(controller, s, position, target, out _);
    }

    // ===== 준비 =====
    protected override void OnWindupStart()
    {
        EnsureHelpers();
        var s = Settings;
        berserkAtStart = Level > 0;
        windupDuration = s != null ? WindupTime(berserkAtStart) : 0f;
        windupClock = 0f;
        turnedDuringWindup = false;
        dashStarted = false;
        repounceSignal = false;
        aimTarget = EnemyTargeting.TargetOf(controller);
        if (unit != null) unit.SetPose(PursuerUnit.Pose.Windup);
        if (pounce == null) return;
        pounce.BeginAim(s, aimTarget, berserkAtStart, windupDuration);
        FaceAim();
        PursuerPounce.ApplyWindupRig(rig, 0f, windupDuration);
    }

    protected override bool CanFinishWindup(float elapsed)
    {
        if (pounce == null) return true;
        // 시간 상한에 닿아도 돌아서는 중이면 그 돌아서기가 끝날 때까지 기다린다(돌진 중 90° 반전·등부터 돌진 방지).
        // 넘나듦이 이어져 1초를 더 넘기면 넘어가고, 남은 돌아서기는 OnExecuteStart가 멈춘다.
        float timeout = windupDuration * WindupTimeoutScale + 1f;
        if (elapsed >= timeout && (rig == null || !rig.IsTurning || elapsed >= timeout + 1f)) return true;
        return windupClock >= windupDuration && (rig == null || !rig.IsTurning);
    }

    protected override void OnWindup(float t)
    {
        float dt = Time.deltaTime;
        controller.Velocity = Vector2.MoveTowards(controller.Velocity, Vector2.zero, 30f * dt);
        if (pounce == null) return;
        pounce.AdvanceWindup(rig, ref windupClock, ref turnedDuringWindup, windupDuration, dt);
        pounce.UpdateAim(windupDuration > 0f ? windupClock / windupDuration : 1f);
        if (!pounce.Locked) FaceAim();
        PursuerPounce.ApplyWindupRig(rig, windupClock, windupDuration);
    }

    private void FaceAim()
    {
        if (pounce == null) return;
        PursuerPounce.FaceToward(controller, rig, (Vector2)transform.position + pounce.Direction, AimFaceThreshold);
    }

    // ===== 실행 =====
    protected override void OnExecuteStart()
    {
        // 돌진 중에는 방향을 잠근다. 남은 돌아서기가 돌진 도중 90°를 지나 Facing·다리·팔을 뒤집지 않게 여기서 멈춘다.
        if (rig != null && rig.IsTurning) rig.AbortTurn();
        if (pounce == null) return;
        dashStarted = true;
        if (unit != null) unit.SetPose(PursuerUnit.Pose.Dash);
        PursuerPounce.ApplyDashRig(rig, pounce.Direction);
        pounce.BeginDash();
    }

    protected override void OnExecute(float t)
    {
        if (pounce == null)
        {
            controller.Velocity = Vector2.zero;
            return;
        }
        pounce.UpdateDash(Time.deltaTime);
    }

    protected override bool CanFinishExecute(float elapsed)
        => pounce == null || pounce.Stopped || Caught || elapsed >= data.executeTime;

    // ===== 회수 =====
    protected override void OnRecoverStart()
    {
        if (rig != null)
        {
            rig.LockFacing = false;
            rig.CoreBlink = false;
            rig.Heat = 0f;
            rig.TrapExtend = float.NaN;
            rig.Danger = false;
            rig.WantDir = Vector2.zero;
            rig.RequestedStance = SpiderRig.Stance.Walk;
        }
        if (Caught)
        {
            if (unit != null) unit.SetPose(PursuerUnit.Pose.Retreat);
            return;
        }
        if (unit != null) unit.SetPose(PursuerUnit.Pose.Hunt);
        // 광폭이라 끝나면 재덮치기가 예약될 조건이면, 멈춰 있는 동안 톱날·불꽃을 유지해 '아직 끝나지 않았다'를 알린다.
        repounceSignal = WillRepounce();
        if (rig != null)
        {
            rig.Saw = repounceSignal ? SpiderRig.SawMode.Attack : SpiderRig.SawMode.Chase;
            rig.Sparks = repounceSignal;
            rig.ExtraCrouch = .15f;
        }
    }

    protected override void OnRecover(float t)
    {
        if (Caught)
        {
            catcher.UpdateRecover(Settings, t, rig, aimTarget, Direction);
            return;
        }
        controller.Velocity = Vector2.MoveTowards(controller.Velocity, Vector2.zero, 40f * Time.deltaTime);
        if (aimTarget != null && aimTarget.gameObject.activeInHierarchy)
            PursuerPounce.FaceToward(controller, rig, aimTarget.position, MissFaceThreshold);
    }

    protected override bool CanFinishRecover(float elapsed)
        => elapsed >= (Caught ? PursuerCatch.RecoverSeconds(Settings) : data.recoverTime);

    protected override void OnStop()
    {
        lastEndTime = Time.time;
        bool paused = brain != null && brain.IsPaused;
        bool reserve = !paused && WillRepounce();
        if (pounce != null) pounce.Cleanup();
        else if (controller != null) controller.IgnoreExternalForces = false;
        if (rig != null) rig.ResetRequests();
        if (paused && controller != null) controller.Velocity = Vector2.zero;
        if (unit != null) unit.SetPose(PursuerUnit.Pose.Hunt);
        dashStarted = false;
        repounceSignal = false;
        // 광폭 빗나감이면 재덮치기를 1회 예약한다(경직으로 멈춘 경우는 Stage가 PauseBrain보다 먼저 정해지므로 건너뛴다).
        if (!reserve) return;
        repounce.Arm();
        brain.ForceNextAbility(repounce, true);
    }

    // 돌진을 했고 잡지 못했으며, 준비 시작 때 광폭이었고 경직 중이 아니며, 재덮치기가 받을 수 있는 상태다.
    private bool WillRepounce()
        => dashStarted && !Caught && berserkAtStart && brain != null && repounce != null && repounce.CanArm
            && (unit == null || !unit.IsStaggered);
}
