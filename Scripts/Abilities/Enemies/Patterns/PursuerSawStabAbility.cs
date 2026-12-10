using System.Collections.Generic;
using UnityEngine;

// 추적자(Pursuer) 톱날 팔 찌르기 연타. 추격(PursuerHuntAbility)이 가까운 플레이어(range 안)에게 예약한다(가중치 선택 없음).
// 준비: 멈춰서 먼저 플레이어 쪽으로 돌아서고(돌아서는 동안 준비 시계를 0으로), 톱날 팔을 들어 올린다(Stance Raise, 톱날 Attack, Heat 0→1).
// 실행: 방향을 잠그고 hitInterval마다 가까운 팔 → 먼 팔 → … 을 번갈아 내지른다. 끝점 = Lerp(쉬는 끝점, rig.ClampArmReach(팔, 조준점), 펼침)이고
//       리그가 SetThrust로 톱날 중심을 그 점에 두고 찌르기 궤적(StabTrail)을 그린다. 타마다 한 번, 끝까지 뻗은 끝점에서 원 판정(모터 OverlapAttackCircle)을 한다.
// 적중: Player 최대 체력 × hitMaxHealthRatio(PursuerCatch.RatioDamage) + 밀어내기(PursuerCatch.Push) + 톱날 적중 효과.
//       Player 피격 무적(0.5초) 때문에 한 연타의 실제 피해는 첫 적중 1회다. 판정 적중 수는 Hits, 실제로 피해가 들어간 수는 DamageHits로 센다.
// 회복: 자세·톱날을 추격 값으로 되돌리고 recoverTime 동안 멈춘다. 쿨타임(평상·광폭)은 이 패턴이 끝난 때부터 직접 센다.
// 물리 질의는 모터(OverlapAttackCircle·RaycastEnvironment)만 쓰고, 방향 전환은 리그를 거친다(리그가 없으면 즉시 반전).
public sealed class PursuerSawStabAbility : AiAbility
{
    // 플레이어 쪽으로 돌아서는 문턱(가까운 거리라 조금만 등 뒤여도 돌아선다).
    private const float FaceThreshold = .1f;
    // 한 타 안에서 이 비율을 지나면(거의 끝까지 뻗었을 때) 판정한다.
    private const float StrikePhase = .3f;
    // 한 타 안에서 뻗는 구간 비율(나머지는 거둔다).
    private const float ExtendPhase = .35f;
    private const float WindupTimeoutScale = 4f;

    [Header("Pursuer")]
    [SerializeField] private PursuerUnit unit;
    [Tooltip("거미 리그(자세·톱날 팔·찌르기 궤적·돌아서기). 비어 있으면 같은 루트에서 찾습니다.")]
    [SerializeField] private SpiderRig rig;

    private PursuerSawStabDataSO settings;
    private ContactFilter2D playerFilter;
    private readonly List<Collider2D> overlaps = new();
    private readonly HashSet<PlayerHealth> struck = new();
    private float lastEndTime = float.NegativeInfinity;
    private Transform aimTarget;
    private bool berserkAtStart;
    private float windupDuration;
    private float windupClock;
    private int struckThrough = -1;
    private bool landed;

    public PursuerSawStabDataSO Settings => settings != null ? settings : data as PursuerSawStabDataSO;
    /// <summary>지금 내지르는 타의 번호(0부터, 실행 전 −1).</summary>
    public int HitIndex { get; private set; } = -1;
    /// <summary>이번 연타에서 끝점 원 판정에 Player가 들어간 수(타마다 Player당 1).</summary>
    public int Hits { get; private set; }
    /// <summary>이번 연타에서 실제로 피해가 들어간 수(Player 피격 무적 때문에 보통 1).</summary>
    public int DamageHits { get; private set; }
    /// <summary>마지막으로 계산한 끝점(톱날 중심, 월드).</summary>
    public Vector2 TipWorld { get; private set; }
    public bool BerserkAtStart => berserkAtStart;
    public float WindupClock => windupClock;
    public override bool IsBodyAttackActive => false;

    private int Level => unit != null ? unit.BerserkLevel : 0;
    private int HitCount => Settings != null ? Mathf.Max(1, Settings.hitCount) : 1;
    private float HitInterval => Settings != null ? Mathf.Max(.02f, Settings.hitInterval) : .12f;

    /// <summary>광폭 여부에 따른 준비 시간(초).</summary>
    public float WindupTime(bool berserk) => berserk ? Settings.berserkWindupTime : Settings.windupTime;
    /// <summary>광폭 여부에 따른 쿨타임(초, 패턴이 끝난 때부터).</summary>
    public float CooldownTime(bool berserk) => berserk ? Settings.berserkCooldown : Settings.cooldown;
    public float CooldownLeft => Settings == null ? 0f : Mathf.Max(0f, lastEndTime + CooldownTime(Level > 0) - Time.time);

    private void Awake()
    {
        settings = data as PursuerSawStabDataSO;
        if (unit == null) unit = GetComponent<PursuerUnit>();
        if (rig == null) rig = GetComponent<SpiderRig>();
        playerFilter.SetLayerMask(LayerMask.GetMask("Player"));
        playerFilter.useTriggers = true;
    }

    private void OnEnable() => lastEndTime = float.NegativeInfinity;

    /// <summary>
    /// from(몸 중심)에서 target을 지금 찌를 수 있는가: 실행 중이 아니고, 자기 쿨타임이 지났고, 조준점이 range 안이며,
    /// 몸 중심 → 조준점 사이에 지형이 없다(모터 광선 — 벽 너머로 찌르지 않는다).
    /// </summary>
    public bool CanBeginFrom(Vector2 from, Transform target)
    {
        var s = Settings;
        if (s == null || IsRunning || !isActiveAndEnabled || controller == null || controller.Motor == null) return false;
        if (target == null || !target.gameObject.activeInHierarchy || CooldownLeft > 0f) return false;
        Vector2 offset = AimPoint(target) - from;
        float distance = offset.magnitude;
        if (distance >= s.range) return false;
        if (distance < .05f) return true;
        return controller.Motor.RaycastEnvironment(from, offset / distance, distance).collider == null;
    }

    private Vector2 AimPoint(Transform target) => (Vector2)target.position + Vector2.up * (Settings != null ? Settings.aimHeight : 0f);

    // ===== 준비 =====
    protected override void OnWindupStart()
    {
        berserkAtStart = Level > 0;
        windupDuration = Settings != null ? WindupTime(berserkAtStart) : 0f;
        windupClock = 0f;
        HitIndex = -1;
        Hits = DamageHits = 0;
        struckThrough = -1;
        aimTarget = EnemyTargeting.TargetOf(controller);
        TipWorld = RestTip(SpiderRig.ArmNear);
        if (rig != null)
        {
            rig.LockFacing = false;
            rig.RequestedStance = SpiderRig.Stance.Raise;
            rig.Saw = SpiderRig.SawMode.Attack;
            rig.Heat = 0f;
            rig.WantDir = Vector2.zero;
        }
        FaceAim();
    }

    protected override void OnWindup(float t)
    {
        float dt = Time.deltaTime;
        controller.Velocity = Vector2.MoveTowards(controller.Velocity, Vector2.zero, 30f * dt);
        FaceAim();
        if (rig != null && rig.IsTurning) windupClock = 0f;
        else windupClock += dt;
        if (rig != null) rig.Heat = windupDuration > 0f ? windupClock / windupDuration : 1f;
    }

    protected override bool CanFinishWindup(float elapsed)
    {
        if (Settings == null) return true;
        // 시간 상한: 돌아서는 중이면 끝날 때까지 기다린다(찌르기 중 90° 반전·팔 교환 방지). 1초를 더 넘기면 넘어가고, 남은 돌아서기는 OnExecuteStart가 멈춘다.
        float timeout = windupDuration * WindupTimeoutScale + 1f;
        if (elapsed >= timeout && (rig == null || !rig.IsTurning || elapsed >= timeout + 1f)) return true;
        return windupClock >= windupDuration && (rig == null || !rig.IsTurning);
    }

    private void FaceAim()
    {
        if (aimTarget == null || !aimTarget.gameObject.activeInHierarchy) return;
        PursuerPounce.FaceToward(controller, rig, AimPoint(aimTarget), FaceThreshold);
    }

    // ===== 실행 =====
    protected override void OnExecuteStart()
    {
        // 찌르기 중에는 방향을 잠근다. 남은 돌아서기가 도중에 90°를 지나 near/far 팔을 바꾸지 않게 여기서 멈춘다.
        if (rig != null && rig.IsTurning) rig.AbortTurn();
        HitIndex = -1;
        struckThrough = -1;
        controller.Velocity = Vector2.zero;
        if (rig == null) return;
        rig.LockFacing = true;
        rig.RequestedStance = SpiderRig.Stance.Thrust;
        rig.Saw = SpiderRig.SawMode.Attack;
        rig.Heat = 1f;
    }

    protected override void OnExecute(float t)
    {
        controller.Velocity = Vector2.MoveTowards(controller.Velocity, Vector2.zero, 60f * Time.deltaTime);
        if (Settings == null) return;
        float interval = HitInterval;
        int count = HitCount;
        int k = Mathf.FloorToInt(t / interval);
        float f = (t - k * interval) / interval;
        // 긴 프레임에 판정 순간을 건너뛰어도 빠진 타를 차례로 판정한다.
        while (struckThrough + 1 < count && (struckThrough + 1 < k || (struckThrough + 1 == k && f >= StrikePhase)))
        {
            int hit = ++struckThrough;
            int arm = ArmOf(hit);
            Strike(ReachPoint(arm, RestTip(arm)));
        }
        if (k >= count) return;
        HitIndex = k;
        int active = ArmOf(k);
        Vector2 rest = RestTip(active);
        float ext = Extension(f);
        Vector2 tip = Vector2.Lerp(rest, ReachPoint(active, rest), ext);
        TipWorld = tip;
        if (rig != null) rig.SetThrust(active, ext, tip);
    }

    protected override bool CanFinishExecute(float elapsed) => elapsed >= HitCount * HitInterval;

    private static int ArmOf(int hit) => hit % 2 == 0 ? SpiderRig.ArmNear : SpiderRig.ArmFar;

    // 한 타의 펼침: 앞 35%에 빠르게 뻗고(부드러운 가속), 나머지에 거둔다.
    private static float Extension(float f)
    {
        f = Mathf.Clamp01(f);
        return f < ExtendPhase ? Smooth(f / ExtendPhase) : 1f - Smooth((f - ExtendPhase) / (1f - ExtendPhase));
    }

    private static float Smooth(float t)
    {
        t = Mathf.Clamp01(t);
        return t * t * (3f - 2f * t);
    }

    // 쉬는 끝점(몸 기준 — x = 머리 쪽 Forward, y = 등 쪽 Up)의 월드 위치.
    private Vector2 RestTip(int arm)
    {
        var s = Settings;
        Vector2 local = s == null ? Vector2.zero : arm == SpiderRig.ArmNear ? s.tipRestNear : s.tipRestFar;
        if (rig != null) return (Vector2)rig.BodyWorld + rig.Forward * local.x + rig.Up * local.y;
        int face = controller != null && controller.Facing < 0 ? -1 : 1;
        return (Vector2)transform.position + new Vector2(face * local.x, local.y);
    }

    // 끝까지 뻗은 끝점: 조준점을 팔 길이 안으로 자른 점. 조준점이 없으면 쉬는 끝점에서 머리 쪽으로 extendDistance.
    private Vector2 ReachPoint(int arm, Vector2 rest)
    {
        var s = Settings;
        if (aimTarget == null || !aimTarget.gameObject.activeInHierarchy)
        {
            Vector2 forward = rig != null ? rig.Forward : new Vector2(controller != null && controller.Facing < 0 ? -1f : 1f, 0f);
            return rest + forward * (s != null ? s.extendDistance : 0f);
        }
        Vector2 aim = AimPoint(aimTarget);
        if (rig != null) return rig.ClampArmReach(arm, aim);
        return Vector2.MoveTowards(rest, aim, s != null ? s.extendDistance : 0f);
    }

    private void Strike(Vector2 point)
    {
        var s = Settings;
        if (s == null || controller == null || controller.Motor == null) return;
        RaycastMotor2D.InvalidateAttackQuerySync();
        controller.Motor.OverlapAttackCircle(point, s.hitRadius, playerFilter, overlaps);
        struck.Clear();
        bool any = false;
        foreach (var hit in overlaps)
        {
            var health = hit != null ? hit.GetComponentInParent<PlayerHealth>() : null;
            if (health == null || !struck.Add(health)) continue;
            any = true;
            Hits++;
            if (!controller.CanDealContactDamage) continue;
            var info = s.sawDamageInfo;
            info.damage = PursuerCatch.RatioDamage(health, s.hitMaxHealthRatio, info.damage, s.hitIgnoresDifficulty);
            if (!(info.damage > 0f)) continue;
            info.sourceOwner = controller;
            landed = false;
            health.OnDamaged += OnPlayerDamaged;
            try { health.TakeDamage(info, point); }
            finally { health.OnDamaged -= OnPlayerDamaged; }
            if (!landed) continue;   // 피격 무적·반격 등으로 막혔다(2·3타는 보통 여기).
            DamageHits++;
            Vector2 away = (Vector2)health.transform.position - (Vector2)transform.position;
            if (Mathf.Abs(away.x) <= .05f) away = rig != null ? rig.Forward : new Vector2(controller.Facing < 0 ? -1f : 1f, 0f);
            PursuerCatch.Push(health, away, s.pushForce, s.pushLift);
        }
        if (any && feedbackPlayer != null) feedbackPlayer.Play(s.hitFeedback, (Vector3)point, controller);
    }

    private void OnPlayerDamaged(WeaponBaseSO.DamageInfo info) => landed = true;

    // ===== 회복 =====
    protected override void OnRecoverStart()
    {
        if (rig == null) return;
        rig.LockFacing = false;
        rig.RequestedStance = SpiderRig.Stance.Walk;
        rig.Saw = SpiderRig.SawMode.Chase;
        rig.Heat = 0f;
    }

    protected override void OnRecover(float t)
    {
        controller.Velocity = Vector2.MoveTowards(controller.Velocity, Vector2.zero, 40f * Time.deltaTime);
    }

    protected override void OnStop()
    {
        lastEndTime = Time.time;
        bool paused = brain != null && brain.IsPaused;
        if (rig != null) rig.ResetRequests();
        if (paused && controller != null) controller.Velocity = Vector2.zero;
        HitIndex = -1;
    }
}
