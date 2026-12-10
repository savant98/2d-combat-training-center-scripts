using UnityEngine;

// 추적자(Pursuer) 천장 낙하 덮치기. 추격(PursuerHuntAbility)이 잡기 돌진·톱날 찌르기 다음 순서로 예약한다(가중치 선택 없음).
// 준비 = 찾아가기(Seek) + 예고(Tele)
// - Seek(직접 시작이면 건너뜀): ForcedUp 없이 천장점 아래 몸 높이 자리로 길찾기(추격 속도 × seekSpeedScale)로 간다. 표면 붙기·Up 추정(리그)으로
//   벽을 타고 머리부터 천장에 오른다. 천장이 몸 높이 + ceilingSoftUpReach 안일 때만 rig.SetForcedUp((0,−1), soft)로 반쯤 돕는다.
//   도착 = 자리까지 arriveDistance 안 && rig.IsOnCeiling(디딘 발 기준 — 강제 Up만으로는 도착하지 않음). seekTimeout을 넘기면 Aborted(무해, 쿨타임 seekFailCooldown).
// - Tele: 머리를 플레이어 쪽으로 돌린 뒤 방향을 잠그고, 몸을 teleDescend만큼 내리며(Velocity) 천장 케이블·아래 예고선·톱날 불꽃 비를 보인다.
//   돌아서는 동안 예고 시계를 0으로 되돌리고, 돌아서기가 끝나면 예고선 수명을 다시 지정한다.
// 실행 = 낙하(Fall): 시작 때 ForcedUp을 (0,1)로 바꿔 낙하 시간 안에 몸을 180° 뒤집는다(중간에 머리가 아래). 양팔 톱날을 아래로 겨누고
//   (0, −min(fallSpeed, 남은 거리/프레임))으로 떨어지며 매 프레임 몸 중심 상자(catchWidth × catchHeight)로 잡는다(PursuerCatch — 잡기 돌진 SO 값, 공용).
//   남은 거리 < landPoseDistance면 몸을 세워 배 가시 함정을 편다. 착지 = 바닥까지 ≤ 몸 높이 + .6 또는 모터 아래 충돌·정체. 착지하면 ForcedUp을 푼다.
// 회수: 잡았으면 잡기 돌진과 같은 물러남(잡기 자세 → 돌아서서 머리부터), 빗나갔으면 landStunSeconds 착지 경직(WallHit).
// 물리 질의는 SpiderSurface(모터 RaycastEnvironment)와 모터 OverlapAttackBox만 쓰고, 방향 전환은 리그를 거친다(리그가 없으면 즉시 반전).
public sealed class PursuerCeilingDropAbility : FlyingAbility
{
    public enum Phase { Seek, Tele, Fall, Land, Retreat, Aborted }

    // 표면 질의(천장 다시 찾기·천장 가까움) 간격(초).
    private const float CheckInterval = .1f;
    // 이보다 짧게 떨어지는 자리(낮은 천장·좁은 통로)에서는 낙하하지 않는다(판단값, 칸).
    private const float MinFallDistance = 1.5f;
    // 플레이어 아래 바닥을 찾는 거리(칸, 플레이어 중심에서).
    private const float PlayerFloorProbe = 3f;
    // 플레이어 아래 바닥을 찾지 못했을 때 플레이어 중심에서 발까지로 보는 높이(칸, Player 캡슐 1.5의 절반).
    private const float PlayerHalfHeight = .75f;
    // 낙하할 바닥을 찾는 여유 거리(칸).
    private const float FloorProbeMargin = 2f;
    // 착지 = 바닥까지 몸 높이 + 이 값 이하.
    private const float LandBand = .6f;
    // 추격이 예약한 결과를 그대로 쓰는 시간(초).
    private const float PendingLifetime = .5f;
    // 낙하 중 톱날 팔을 아래로 겨누는 목표 이동 속도(칸/초).
    private const float ArmAimRate = 30f;
    private const float DefaultPathThreshold = .7f;

    [Header("Pursuer")]
    [SerializeField] private PursuerUnit unit;
    [Tooltip("거미 리그(표면 Up·자세·케이블·돌아서기). 비어 있으면 같은 루트에서 찾습니다.")]
    [SerializeField] private SpiderRig rig;
    [Tooltip("잡기 피해·밀어냄·물러남은 이 잡기 돌진(Pursuer_Lunge_Data) 값을 씁니다(돌진·천장 낙하·재덮치기 공용). 비어 있으면 같은 루트에서 찾습니다.")]
    [SerializeField] private PursuerLungeAbility lunge;

    private PursuerCeilingDropDataSO settings;
    private PursuerHuntAbility hunt;
    private PursuerCatch catcher;
    private LayerMask playerLayer;
    private LaserPreviewLine preview;
    private float lastEndTime = float.NegativeInfinity;
    private bool lastAborted;

    private bool pendingValid;
    private float pendingTime;
    private bool pendingDirect;
    private Vector2 pendingCeiling;

    private bool berserkAtStart;
    private bool startedDirect;
    private float teleDuration;
    private float phaseClock;
    private bool turnedInTele;
    private float teleStartY;
    private Vector2 ceilingPoint;
    private float floorY;
    private bool floorOk;
    private float nextCheck;
    private bool nearCeiling;
    private bool landed;
    private float landY;
    private float lastY;
    private float stall;
    private float fallSide = 1f;

    public PursuerCeilingDropDataSO Settings => settings != null ? settings : data as PursuerCeilingDropDataSO;
    public Phase CurrentPhase { get; private set; } = Phase.Seek;
    public bool Caught => catcher != null && catcher.Caught;
    /// <summary>낙하할 천장점(월드).</summary>
    public Vector2 CeilingPoint => ceilingPoint;
    public float CooldownLeft
    {
        get
        {
            var s = Settings;
            if (s == null) return 0f;
            float cooldown = lastAborted ? s.seekFailCooldown : CooldownTime(Level > 0);
            return Mathf.Max(0f, lastEndTime + cooldown - Time.time);
        }
    }
    public override bool IsBodyAttackActive => false;

    // 검증용
    public bool StartedDirect => startedDirect;
    public bool BerserkAtStart => berserkAtStart;
    public bool Landed => landed;

    /// <summary>광폭 여부에 따른 예고 시간(초).</summary>
    public float WindupTime(bool berserk) => berserk ? Settings.berserkWindupTime : Settings.windupTime;
    /// <summary>광폭 여부에 따른 쿨타임(초, 패턴이 끝난 때부터).</summary>
    public float CooldownTime(bool berserk) => berserk ? Settings.berserkCooldown : Settings.cooldown;

    private int Level => unit != null ? unit.BerserkLevel : 0;
    private PursuerLungeDataSO LungeSettings => lunge != null ? lunge.Settings : null;
    private float Ride => rig != null && rig.Layout != null ? rig.Layout.ride : 1.25f;
    private Vector2 BodyCenter => rig != null ? (Vector2)rig.BodyWorld : (Vector2)transform.position;
    private float PathThreshold => hunt != null && hunt.Settings != null ? hunt.Settings.facePathThreshold : DefaultPathThreshold;

    protected override void Awake()
    {
        base.Awake();
        settings = data as PursuerCeilingDropDataSO;
        if (unit == null) unit = GetComponent<PursuerUnit>();
        if (rig == null) rig = GetComponent<SpiderRig>();
        if (lunge == null) lunge = GetComponent<PursuerLungeAbility>();
        hunt = GetComponent<PursuerHuntAbility>();
        playerLayer = LayerMask.GetMask("Player");
    }

    private void OnEnable()
    {
        lastEndTime = float.NegativeInfinity;
        lastAborted = false;
        pendingValid = false;
    }

    private void OnDisable()
    {
        ReturnPreview();
        pendingValid = false;
        if (controller != null) controller.IgnoreExternalForces = false;
    }

    // controller는 AiBrain.Start → Initialize에서야 들어오므로 첫 준비 때 만든다.
    private void EnsureCatcher()
    {
        if (catcher == null && controller != null) catcher = new PursuerCatch(controller, unit);
    }

    /// <summary>
    /// from(몸 중심)에서 지금 천장 낙하를 시작할 수 있는가. direct = 지금 천장에 붙어 있어 바로 예고하는가.
    /// 직접: rig.IsOnCeiling이고 플레이어가 |dx| < directMaxDx, 아래 maxDropHeight칸 안이며 사이에 발판이 없다.
    /// 찾아가기: 플레이어가 seekMinPlayerDistance보다 멀고, 플레이어 위 seekMaxCeilingHeight칸 안에 천장이 있다. 둘 다 쿨타임이 지나야 한다.
    /// </summary>
    public bool CanBeginFrom(Vector2 from, Transform target, out bool direct)
    {
        direct = false;
        if (Settings == null || IsRunning || !isActiveAndEnabled || controller == null || controller.Motor == null) return false;
        if (target == null || !target.gameObject.activeInHierarchy || CooldownLeft > 0f) return false;
        if (!Evaluate(from, target, out direct, out var ceiling)) return false;
        pendingValid = true;
        pendingTime = Time.time;
        pendingDirect = direct;
        pendingCeiling = ceiling;
        return true;
    }

    private bool Evaluate(Vector2 from, Transform target, out bool direct, out Vector2 ceiling)
    {
        direct = false;
        ceiling = from;
        var s = Settings;
        if (s == null || LungeSettings == null || controller == null || controller.Motor == null) return false;
        if (target == null || !target.gameObject.activeInHierarchy) return false;
        Vector2 player = target.position;
        float ride = Ride;
        if (rig != null && rig.IsOnCeiling && Mathf.Abs(player.x - from.x) < s.directMaxDx
            && player.y < from.y && from.y - player.y < s.maxDropHeight && DirectDropClear(from, player, ride))
        {
            ceiling = SpiderSurface.CeilingAbove(controller, from, ride + 1f, out var top) ? top : from + Vector2.up * ride;
            direct = true;
            return true;
        }
        if (!s.seekEnabled || Vector2.Distance(from, player) < s.seekMinPlayerDistance) return false;
        if (!SpiderSurface.CeilingAbove(controller, player, s.seekMaxCeilingHeight, out var above)) return false;
        if (!FallLongEnough(above.y - ride, player, ride)) return false;
        ceiling = above;
        return true;
    }

    // 지금 자리에서 바로 아래로 떨어지면 플레이어 쪽 바닥에 닿는가(사이에 발판이 없고 낙하 거리가 충분한가).
    private bool DirectDropClear(Vector2 from, Vector2 player, float ride)
    {
        var s = Settings;
        if (!SpiderSurface.FloorBelow(controller, from, s.maxDropHeight + ride + FloorProbeMargin, out var floor)) return false;
        if (floor.y > player.y + .1f) return false;
        return from.y - (floor.y + ride) >= MinFallDistance;
    }

    // 천장 아래 몸 높이 자리(hangY)에서 플레이어 쪽 바닥까지 떨어지는 거리가 충분한가.
    private bool FallLongEnough(float hangY, Vector2 player, float ride)
    {
        float floor = SpiderSurface.FloorBelow(controller, player, PlayerFloorProbe, out var point) ? point.y : player.y - PlayerHalfHeight;
        return hangY - (floor + ride) >= MinFallDistance;
    }

    // ===== 준비(찾아가기 + 예고) =====
    protected override void OnWindupStart()
    {
        var s = Settings;
        EnsureCatcher();
        AcquireTarget();
        BeginFlight();
        SetFlockRole(EnemyFlockRole.Chase);
        berserkAtStart = Level > 0;
        teleDuration = s != null ? Mathf.Max(0f, WindupTime(berserkAtStart)) : 0f;
        phaseClock = 0f;
        turnedInTele = false;
        nextCheck = 0f;
        nearCeiling = false;
        landed = false;
        stall = 0f;
        floorOk = false;
        startedDirect = false;
        if (unit != null) unit.SetPose(PursuerUnit.Pose.Hunt);
        if (catcher != null) catcher.Begin(berserkAtStart);

        bool direct = false;
        Vector2 ceiling = transform.position;
        bool ok;
        if (pendingValid && Time.time - pendingTime <= PendingLifetime)
        {
            ok = true;
            direct = pendingDirect;
            ceiling = pendingCeiling;
        }
        else ok = s != null && Evaluate(transform.position, target, out direct, out ceiling);
        pendingValid = false;
        if (!ok || catcher == null || LungeSettings == null)
        {
            Abort();
            return;
        }
        ceilingPoint = ceiling;
        startedDirect = direct;
        if (direct) BeginTele();
        else
        {
            CurrentPhase = Phase.Seek;
            if (rig == null) return;
            rig.Saw = SpiderRig.SawMode.Chase;
            rig.RequestedStance = SpiderRig.Stance.Walk;
        }
    }

    protected override void OnWindup(float t)
    {
        float dt = Time.deltaTime;
        switch (CurrentPhase)
        {
            case Phase.Seek: UpdateSeek(dt); break;
            case Phase.Tele: UpdateTele(dt); break;
            default: controller.Velocity = Vector2.MoveTowards(controller.Velocity, Vector2.zero, 30f * dt); break;
        }
    }

    protected override bool CanFinishWindup(float elapsed)
    {
        if (CurrentPhase == Phase.Aborted || Settings == null) return true;
        if (CurrentPhase != Phase.Tele) return false;
        return phaseClock >= teleDuration && (rig == null || !rig.IsTurning);
    }

    private void UpdateSeek(float dt)
    {
        var s = Settings;
        phaseClock += dt;
        AcquireTarget();
        if (target == null || !target.gameObject.activeInHierarchy || phaseClock >= s.seekTimeout)
        {
            Abort();
            return;
        }
        Vector2 self = transform.position;
        float ride = Ride;
        if (Time.time >= nextCheck)
        {
            nextCheck = Time.time + CheckInterval;
            // 플레이어가 움직이면 그 위 천장으로 목표를 옮긴다(찾지 못하면 이전 천장을 유지).
            Vector2 player = target.position;
            if (SpiderSurface.CeilingAbove(controller, player, s.seekMaxCeilingHeight, out var top) && FallLongEnough(top.y - ride, player, ride))
                ceilingPoint = top;
            nearCeiling = SpiderSurface.CeilingAbove(controller, self, ride + s.ceilingSoftUpReach, out _);
            if (rig != null)
            {
                if (nearCeiling) rig.SetForcedUp(Vector2.down, true);
                else rig.ClearForcedUp();
            }
        }
        Vector2 goal = new(ceilingPoint.x, ceilingPoint.y - ride);
        SteerTowards(goal, SeekSpeed());
        Vector2 next = LastSteerAim - self;
        if (rig != null) rig.WantDir = next;
        if (next.sqrMagnitude > .01f) PursuerPounce.FaceToward(controller, rig, self + next, PathThreshold);
        bool onCeiling = rig != null ? rig.IsOnCeiling : nearCeiling;
        if (Vector2.Distance(self, goal) < s.arriveDistance && onCeiling) BeginTele();
    }

    // 찾아가는 속도 = 추격 속도(플레이어 이동 속도 × 비율, 광폭이면 추격의 광폭 비율) × seekSpeedScale.
    private float SeekSpeed()
    {
        float scale = 1f;
        if (hunt != null)
        {
            float normal = hunt.SpeedRatio(0);
            if (normal > 1e-4f) scale = hunt.SpeedRatio(Level) / normal;
        }
        return MaxSpeed * scale * Settings.seekSpeedScale;
    }

    private void BeginTele()
    {
        var s = Settings;
        CurrentPhase = Phase.Tele;
        phaseClock = 0f;
        turnedInTele = false;
        Vector2 self = transform.position;
        teleStartY = self.y;
        FindFloor(self);
        controller.IgnoreExternalForces = true;
        if (rig != null)
        {
            rig.SetForcedUp(Vector2.down, true);
            rig.Saw = SpiderRig.SawMode.Attack;
            rig.Sparks = true;
            rig.Danger = true;
            rig.TrapExtend = 0f;
            rig.Heat = 0f;
            rig.RequestedStance = SpiderRig.Stance.Walk;
            rig.WantDir = Vector2.zero;
            rig.SetCable(true, ceilingPoint);
        }
        // 머리를 플레이어 쪽으로(천장에서는 가로가 거울로 뒤집히므로 표면 Up 기준으로 고른다) 돌린 뒤 방향을 잠근다.
        if (target != null && target.gameObject.activeInHierarchy)
            PursuerPounce.FaceTo(controller, rig, PursuerPounce.FacingToward(controller, rig, target.position));
        if (rig != null) rig.LockFacing = true;
        ShowPreview(teleDuration + PursuerPounce.PreviewLifeMargin);
        if (feedbackPlayer != null && s != null) feedbackPlayer.Play(s.teleFeedback, transform, controller);
    }

    private void UpdateTele(float dt)
    {
        var s = Settings;
        Vector2 self = transform.position;
        if (rig != null) rig.SetCable(true, ceilingPoint);
        if (rig != null && rig.IsTurning)
        {
            phaseClock = 0f;
            turnedInTele = true;
        }
        else
        {
            if (turnedInTele)
            {
                turnedInTele = false;
                RefreshPreview(teleDuration);
            }
            phaseClock += dt;
        }
        float descended = teleStartY - self.y;
        float speed = teleDuration > 0f ? s.teleDescend / teleDuration : 0f;
        controller.Velocity = descended < s.teleDescend ? Vector2.down * speed : Vector2.zero;
        if (rig != null) rig.Heat = teleDuration > 0f ? phaseClock / teleDuration : 1f;
        UpdatePreview(self);
    }

    private void Abort()
    {
        CurrentPhase = Phase.Aborted;
        ReturnPreview();
        if (rig == null) return;
        rig.ClearForcedUp();
        rig.SetCable(false, ceilingPoint);
    }

    // ===== 실행(낙하) =====
    protected override void OnExecuteStart()
    {
        if (CurrentPhase != Phase.Tele) return;
        var s = Settings;
        CurrentPhase = Phase.Fall;
        ReturnPreview();
        Vector2 self = transform.position;
        lastY = self.y;
        stall = 0f;
        landed = false;
        FindFloor(self);
        float fallDistance = floorOk ? Mathf.Max(0f, self.y - (floorY + Ride)) : s.maxDropHeight;
        float expected = Mathf.Max(.05f, fallDistance / Mathf.Max(1f, s.fallSpeed));
        fallSide = rig != null ? (rig.Forward.x >= 0f ? 1f : -1f) : (controller.Facing >= 0 ? 1f : -1f);
        if (rig != null)
        {
            rig.SetCable(false, ceilingPoint);
            rig.ClearForcedUp();
            // 낙하 시간 안에 180° 돌린다. 회전 방향은 리그가 머리가 아래를 지나도록 고정한다.
            rig.SetForcedUp(Vector2.up, false, Mathf.Max(14f, 3f / expected));
            rig.LockFacing = true;
            rig.RequestedStance = SpiderRig.Stance.Tuck;
            rig.Heat = 1f;
            rig.Danger = true;
            rig.Sparks = true;
            rig.Saw = SpiderRig.SawMode.Attack;
            rig.TrapExtend = 0f;
        }
        if (unit != null) unit.SetPose(PursuerUnit.Pose.Dash);
        if (feedbackPlayer != null) feedbackPlayer.Play(s.fallFeedback, transform, controller);
        AimArms();
        float frame = Mathf.Max(Time.deltaTime, Time.fixedDeltaTime);
        controller.Velocity = Vector2.down * Mathf.Min(s.fallSpeed, (floorOk ? Mathf.Max(0f, self.y - (floorY + Ride)) : s.fallSpeed * frame) / frame);
    }

    protected override void OnExecute(float t)
    {
        if (CurrentPhase != Phase.Fall || landed || Caught)
        {
            controller.Velocity = Vector2.zero;
            return;
        }
        var s = Settings;
        Vector2 self = transform.position;
        float advanced = Mathf.Max(0f, lastY - self.y);
        FindFloor(self);   // 매 프레임 광선 1개(움직이는 발판에도 맞춘다)
        float remaining = floorOk ? self.y - (floorY + Ride) : float.PositiveInfinity;
        // 몸 중심 상자에 이번 프레임 떨어진 만큼을 위로 더한다(빠르게 지나쳐도 빠뜨리지 않는다).
        Vector2 center = BodyCenter + Vector2.up * (advanced * .5f);
        if (catcher.Sweep(LungeSettings, center, new Vector2(s.catchWidth, s.catchHeight + advanced), fallSide >= 0f ? 0f : 180f, playerLayer))
        {
            controller.Velocity = Vector2.zero;
            if (rig != null) rig.ClearForcedUp();
            return;
        }
        AimArms();
        if (rig != null && remaining < s.landPoseDistance)
        {
            rig.TrapExtend = 1f;
            rig.RequestedStance = SpiderRig.Stance.Land;
        }
        bool motorDown = controller.Motor != null && controller.Motor.collisionInfo.down;
        bool stalled = SkyFencerFlight.IsStalled(ref stall, advanced, controller.Velocity.magnitude);
        if (remaining <= LandBand || motorDown || stalled)
        {
            Land(self, remaining <= LandBand);
            return;
        }
        float frame = Mathf.Max(Time.deltaTime, Time.fixedDeltaTime);
        controller.Velocity = Vector2.down * Mathf.Min(s.fallSpeed, Mathf.Max(0f, remaining) / frame);
        lastY = self.y;
    }

    protected override bool CanFinishExecute(float elapsed)
        => CurrentPhase != Phase.Fall || landed || Caught || elapsed >= data.executeTime;

    // 착지: ForcedUp을 풀고, 몸 높이까지 남은 만큼은 회수에서 내려온다(모터·정체로 멈췄으면 그 자리). 빗나감이므로 착지 효과를 낸다.
    private void Land(Vector2 self, bool reachedBand)
    {
        landed = true;
        controller.Velocity = Vector2.zero;
        landY = reachedBand && floorOk ? floorY + Ride : self.y;
        if (rig != null) rig.ClearForcedUp();
        var s = Settings;
        if (feedbackPlayer != null && s != null)
        {
            float y = floorOk ? floorY : self.y - Ride;
            feedbackPlayer.Play(s.landFeedback, new Vector3(self.x, y, transform.position.z), controller);
        }
    }

    // 양팔 톱날을 몸 아래로 겨눈다(머리 쪽으로 조금 기울여). 목표는 몸과 함께 움직이므로 매 프레임 다시 준다.
    private void AimArms()
    {
        if (rig == null) return;
        Vector2 body = BodyCenter;
        rig.SetArmTarget(SpiderRig.ArmNear, body + new Vector2(fallSide * .9f, -2.2f), ArmAimRate, true);
        rig.SetArmTarget(SpiderRig.ArmFar, body + new Vector2(fallSide * .5f, -2f), ArmAimRate, true);
    }

    private void FindFloor(Vector2 from)
    {
        var s = Settings;
        float probe = (s != null ? s.maxDropHeight : 7f) + Ride + FloorProbeMargin;
        floorOk = SpiderSurface.FloorBelow(controller, from, probe, out var point);
        floorY = floorOk ? point.y : from.y - probe;
    }

    // ===== 회수 =====
    protected override void OnRecoverStart()
    {
        ReturnPreview();
        if (rig != null)
        {
            rig.ClearForcedUp();
            rig.SetCable(false, ceilingPoint);
            rig.ClearArmTarget(SpiderRig.ArmNear);
            rig.ClearArmTarget(SpiderRig.ArmFar);
            rig.Danger = false;
            rig.Sparks = false;
            rig.Heat = 0f;
            rig.Saw = SpiderRig.SawMode.Chase;
        }
        if (CurrentPhase == Phase.Aborted) return;
        if (Caught)
        {
            CurrentPhase = Phase.Retreat;
            if (rig != null)
            {
                rig.LockFacing = false;
                rig.TrapExtend = float.NaN;
            }
            if (unit != null) unit.SetPose(PursuerUnit.Pose.Retreat);
            return;
        }
        CurrentPhase = Phase.Land;
        // 낙하 시간이 다 되도록 착지하지 못했으면 그 자리에서 멈춘다.
        if (!landed) landY = transform.position.y;
        if (unit != null) unit.SetPose(PursuerUnit.Pose.Hunt);
        if (rig == null) return;
        rig.LockFacing = true;
        rig.RequestedStance = SpiderRig.Stance.Land;
        rig.TrapExtend = 1f;
    }

    protected override void OnRecover(float t)
    {
        float dt = Time.deltaTime;
        switch (CurrentPhase)
        {
            case Phase.Retreat:
                catcher.UpdateRecover(LungeSettings, t, rig, target, rig != null ? rig.Forward : new Vector2(controller.Facing, 0f));
                return;
            case Phase.Land:
            {
                var s = Settings;
                float gap = transform.position.y - landY;
                float frame = Mathf.Max(dt, Time.fixedDeltaTime);
                controller.Velocity = gap > .02f ? Vector2.down * Mathf.Min(s.fallSpeed, gap / frame) : Vector2.zero;
                if (rig == null) return;
                float k = s.landStunSeconds > 0f ? Mathf.Clamp01(t / s.landStunSeconds) : 1f;
                rig.RequestedStance = k < .3f ? SpiderRig.Stance.Land : SpiderRig.Stance.Walk;
                rig.TrapExtend = 1f - k;
                rig.ExtraCrouch = .25f * (1f - k);
                return;
            }
            default:
                controller.Velocity = Vector2.MoveTowards(controller.Velocity, Vector2.zero, 40f * dt);
                return;
        }
    }

    protected override bool CanFinishRecover(float elapsed)
    {
        if (CurrentPhase == Phase.Aborted || Settings == null) return true;
        if (CurrentPhase == Phase.Retreat) return elapsed >= PursuerCatch.RecoverSeconds(LungeSettings);
        return elapsed >= Settings.landStunSeconds;
    }

    protected override void OnStop()
    {
        lastEndTime = Time.time;
        lastAborted = CurrentPhase == Phase.Aborted;
        bool paused = brain != null && brain.IsPaused;
        ReturnPreview();
        if (rig != null) rig.ResetRequests();
        if (controller != null)
        {
            controller.IgnoreExternalForces = false;
            if (paused) controller.Velocity = Vector2.zero;
        }
        SetFlockRole(EnemyFlockRole.None);
        if (unit != null) unit.SetPose(PursuerUnit.Pose.Hunt);
    }

    // ===== 예고선(기존 LaserPreviewLine, WorldEntityPool) — 몸 중심에서 아래 바닥까지 =====
    private float PreviewLength(Vector2 origin)
    {
        var s = Settings;
        return floorOk ? Mathf.Max(.5f, origin.y - floorY) : (s != null ? s.maxDropHeight : 7f) + Ride;
    }

    private void ShowPreview(float duration)
    {
        var s = Settings;
        if (s == null || s.previewLinePrefab == null || WorldEntityPool.Instance == null || preview != null) return;
        Vector2 origin = transform.position;
        preview = WorldEntityPool.Instance.Spawn(s.previewLinePrefab, origin, Quaternion.identity);
        if (preview == null) return;
        preview.Show(origin, Vector2.down, PreviewLength(origin), s.previewWidth, s.previewBlockMask, s.previewColor, duration);
    }

    // 돌아서느라 예고 시계를 되돌렸을 때 예고선 수명을 남은 예고 + .25초로 다시 지정한다(꺼졌으면 다시 띄운다).
    private void RefreshPreview(float remaining)
    {
        var s = Settings;
        if (s == null) return;
        if (preview != null && !preview.isActiveAndEnabled) preview = null;
        float life = Mathf.Max(0f, remaining) + PursuerPounce.PreviewLifeMargin;
        if (preview == null)
        {
            ShowPreview(life);
            return;
        }
        Vector2 origin = transform.position;
        preview.Show(origin, Vector2.down, PreviewLength(origin), s.previewWidth, s.previewBlockMask, s.previewColor, life);
    }

    private void UpdatePreview(Vector2 origin)
    {
        if (preview == null) return;
        if (!preview.isActiveAndEnabled)
        {
            preview = null;
            return;
        }
        preview.SetOrigin(origin);
        preview.SetDirection(Vector2.down);
        preview.SetLength(PreviewLength(origin));
        preview.UpdatePreviewVisual(Mathf.Max(0f, teleDuration - phaseClock), teleDuration);
    }

    private void ReturnPreview()
    {
        if (preview == null) return;
        if (preview.isActiveAndEnabled) preview.ForceReturnToPool();
        preview = null;
    }
}
