using UnityEngine;

// 추적자(Pursuer) 추격: 감지 거리 없이 처음부터 플레이어를 쫓는다(FlyingAbility의 도착·흔들림·장애물 회피 조향, 이동은 Velocity → RaycastMotor2D).
// 최고 속도 = 플레이어 이동 속도 × 비율(평상 playerSpeedRatio / 광폭 berserkSpeedRatio + 샘플 1개당 berserkSpeedPerExtraSample).
// 다리는 거미 리그(SpiderRig)가 표면을 짚어 그리므로, 추격은 몸이 표면 가까이 다니게 한다.
// - 목표: 플레이어 조준점에서 surfaceSearch 안의 가장 가까운 표면 위 몸 높이 자리(SpiderSurface.Anchor)를 잡고,
//   거기서 holdDistance만큼 떨어진 자리로 조향한다(몸으로 플레이어를 덮지 않는다 — 잡기는 돌진이 맡는다).
// - 표면 붙기: 몸에서 몸 높이 + .5칸 안에 표면이 없으면 가장 가까운 표면 쪽 속도를 surfaceAdhesion 비율만큼 더한다
//   (분리처럼 매 프레임 더하는 성분이라 비행 길찾기의 목표·경로는 바꾸지 않는다). 질의는 surfaceCheckInterval 간격으로 하고 결과를 캐시한다.
// - 진행 방향: rig.WantDir = 경로 다음 점 방향(리그의 표면 Up 추정 가중치).
// - 방향: 플레이어가 facePlayerDistance 안이면 플레이어 쪽(문턱 facePlayerThreshold), 아니면 경로 다음 점 쪽(문턱 facePathThreshold)으로
//   리그가 돌아선다(rig.TurnToward — 방향을 직접 바꾸지 않는다. 리그가 없으면 즉시 반전).
// lungeCheckInterval마다(등장 뒤 공격 잠금·돌아서는 중·경직이면 건너뜀) 공격을 잡기 돌진 → 톱날 찌르기 → 천장 낙하 순서로 확인하고,
// 처음 시작 조건을 채운 패턴을 쿨타임을 무시하는 예약(ForceNextAbility)으로 넘긴 뒤 끝난다. 쿨타임(평상·광폭)은 각 패턴이 직접 본다.
// 출입구에서 나온 직후(OnEmerge) emergeSeconds 동안은 방 안쪽으로 곧게 나와 문틀에 걸리지 않는다(톱날은 공격 회전).
public sealed class PursuerHuntAbility : FlyingAbility
{
    // 표면 붙기 판정 = 몸에서 몸 높이 + 이 값(칸) 안에 표면이 있는가.
    private const float AttachMargin = .5f;
    private const float DefaultRide = 1.25f;
    // 경로 다음 점이 이보다 가까우면(칸) 진행 방향·돌아서기에 쓰지 않는다.
    private const float MinPathStep = .05f;

    [Header("Pursuer")]
    [SerializeField] private PursuerLungeAbility lunge;
    [SerializeField] private PursuerUnit unit;
    [SerializeField] private PursuerSawStabAbility sawStab;
    [SerializeField] private PursuerCeilingDropAbility ceilingDrop;
    [Tooltip("거미 리그(진행 방향·돌아서기). 비어 있으면 같은 루트에서 찾습니다.")]
    [SerializeField] private SpiderRig rig;

    private PursuerHuntDataSO settings;
    private float nextAttackCheck;
    private float nextSurfaceCheck;
    private bool anchorValid;
    private Vector2 anchorOffset;
    private Vector2 adhesionDir;

    public PursuerHuntDataSO Settings => settings != null ? settings : data as PursuerHuntDataSO;
    /// <summary>이번 추격이 예약한 다음 패턴(없으면 null). 예약하면 추격이 끝난다.</summary>
    public AiAbility Reserved { get; private set; }
    public bool LungeReserved => Reserved != null && Reserved == lunge;
    public float CurrentSpeed { get; private set; }
    /// <summary>등장 뒤 공격 잠금의 남은 시간(초). 출입구로 등장하지 않았으면 0.</summary>
    public float AttackLockLeft
    {
        get
        {
            var s = Settings;
            if (s == null || unit == null || s.emergeAttackLockSeconds <= 0f) return 0f;
            float lockSeconds = s.emergeAttackLockSeconds;
            if (!unit.IsEmerging(lockSeconds, out _)) return 0f;
            // 등장 시각은 PursuerUnit 안에 있으므로 IsEmerging(경과 < 기간)의 경계를 이분 탐색해 경과 시간을 구한다.
            float lo = 0f, hi = lockSeconds;
            for (int i = 0; i < 16; i++)
            {
                float mid = (lo + hi) * .5f;
                if (unit.IsEmerging(mid, out _)) hi = mid;
                else lo = mid;
            }
            return Mathf.Max(0f, lockSeconds - hi);
        }
    }
    // 검증용: 표면 붙기 속도를 더하는 중인가(몸 가까이에 표면이 없고 가까운 표면을 찾았다), 마지막 추격 목표(hold 자리).
    public bool Adhering => adhesionDir != Vector2.zero;
    public Vector2 HuntGoal { get; private set; }

    private bool AttackLocked => settings != null && unit != null && settings.emergeAttackLockSeconds > 0f
        && unit.IsEmerging(settings.emergeAttackLockSeconds, out _);
    private float Ride => rig != null && rig.Layout != null ? rig.Layout.ride : DefaultRide;

    protected override void Awake()
    {
        base.Awake();
        settings = data as PursuerHuntDataSO;
        if (lunge == null) lunge = GetComponent<PursuerLungeAbility>();
        if (unit == null) unit = GetComponent<PursuerUnit>();
        if (sawStab == null) sawStab = GetComponent<PursuerSawStabAbility>();
        if (ceilingDrop == null) ceilingDrop = GetComponent<PursuerCeilingDropAbility>();
        if (rig == null) rig = GetComponent<SpiderRig>();
        if (rig == null) rig = GetComponentInChildren<SpiderRig>(true);
    }

    /// <summary>광폭 단계(0 = 평상)의 최고 속도 비율(플레이어 이동 속도 × 비율).</summary>
    public float SpeedRatio(int level)
    {
        var s = Settings;
        if (s == null) return 1f;
        return level <= 0 ? s.playerSpeedRatio : s.berserkSpeedRatio + (level - 1) * s.berserkSpeedPerExtraSample;
    }

    // MaxSpeed(플레이어 속도 × 평상 비율, 읽을 수 없으면 기본 속도)를 현재 단계의 비율로 바꾼다.
    private float ChaseSpeed()
    {
        int level = unit != null ? unit.BerserkLevel : 0;
        float normal = settings.playerSpeedRatio;
        return normal > .0001f ? MaxSpeed / normal * SpeedRatio(level) : MaxSpeed;
    }

    protected override void OnWindupStart()
    {
        AcquireTarget();
        BeginFlight();
        SetFlockRole(EnemyFlockRole.Chase);
        Reserved = null;
        nextAttackCheck = 0f;
        nextSurfaceCheck = 0f;
        anchorValid = false;
        anchorOffset = Vector2.zero;
        adhesionDir = Vector2.zero;
        if (unit != null) unit.SetPose(PursuerUnit.Pose.Hunt);
        if (rig != null) rig.ResetRequests();
    }

    protected override bool CanFinishWindup(float elapsed) => true;
    protected override void OnExecute(float t) => Chase();
    protected override bool CanFinishExecute(float elapsed) => Reserved != null;
    protected override bool CanFinishRecover(float elapsed) => true;

    protected override void OnStop()
    {
        SetFlockRole(EnemyFlockRole.None);
        if (rig != null) rig.ResetRequests();
    }

    private void Chase()
    {
        if (settings == null) { Hover(); return; }
        AcquireTarget();
        float speed = ChaseSpeed();
        CurrentSpeed = speed;
        Vector2 self = transform.position;
        if (unit != null && unit.IsEmerging(settings.emergeSeconds, out Vector2 inward))
        {
            if (rig != null)
            {
                rig.Saw = SpiderRig.SawMode.Attack;
                rig.RequestedStance = SpiderRig.Stance.Walk;
                rig.WantDir = inward;
            }
            SteerTowards(self + inward * 3f, Mathf.Max(speed, settings.emergeSpeed));
            return;
        }
        if (rig != null) rig.Saw = SpiderRig.SawMode.Chase;
        if (target == null || !target.gameObject.activeInHierarchy)
        {
            if (rig != null) rig.WantDir = Vector2.zero;
            Hover();
            return;
        }

        Vector2 aim = (Vector2)target.position + Vector2.up * settings.aimHeight;
        UpdateSurface(self, aim);
        Vector2 goal = anchorValid ? aim + anchorOffset : aim;
        Vector2 away = self - goal;
        Vector2 hold = away.sqrMagnitude > 1e-4f ? goal + away.normalized * settings.holdDistance : goal;
        HuntGoal = hold;
        SteerTowards(hold + UpdateWander(), speed);
        ApplyAdhesion(speed);

        Vector2 next = LastSteerAim - self;
        bool hasNext = next.sqrMagnitude > MinPathStep * MinPathStep;
        if (rig != null) rig.WantDir = hasNext ? next : Vector2.zero;
        Vector2 player = target.position;
        if (Vector2.Distance(self, player) <= settings.facePlayerDistance)
            PursuerPounce.FaceToward(controller, rig, player, settings.facePlayerThreshold);
        else if (hasNext)
            PursuerPounce.FaceToward(controller, rig, self + next, settings.facePathThreshold);
        TryReserveAttack();
    }

    // surfaceCheckInterval마다 표면 질의(모터 광선): 조준점 근처 표면 자리(조준점 기준 상대 위치로 캐시 — 질의 사이에도 플레이어를 따라간다)와
    // 몸 가까이 표면이 없을 때 가장 가까운 표면 자리 쪽 방향.
    private void UpdateSurface(Vector2 self, Vector2 aim)
    {
        if (Time.time < nextSurfaceCheck) return;
        nextSurfaceCheck = Time.time + settings.surfaceCheckInterval;
        float ride = Ride;
        anchorValid = SpiderSurface.Anchor(controller, aim, ride, settings.surfaceSearch, out var anchored);
        anchorOffset = anchorValid ? anchored - aim : Vector2.zero;

        adhesionDir = Vector2.zero;
        if (settings.surfaceAdhesion <= 0f) return;
        float attach = ride + AttachMargin;
        if (!SpiderSurface.Nearest(controller, self, Mathf.Max(settings.surfaceSearch, attach), out var point, out var normal)) return;
        if (Vector2.Distance(self, point) <= attach) return;
        Vector2 toSurface = point + normal * ride - self;
        if (toSurface.sqrMagnitude > 1e-4f) adhesionDir = toSurface.normalized;
    }

    // 조향 결과에 표면 쪽 속도(최고 속도 × surfaceAdhesion)를 더한다. 합이 최고 속도(또는 지금 속도)를 넘으면 그 크기로 자른다.
    private void ApplyAdhesion(float speed)
    {
        if (adhesionDir == Vector2.zero) return;
        Vector2 velocity = controller.Velocity;
        Vector2 blended = velocity + adhesionDir * (speed * settings.surfaceAdhesion);
        float cap = Mathf.Max(speed, velocity.magnitude);
        if (blended.sqrMagnitude > cap * cap) blended = blended.normalized * cap;
        controller.Velocity = blended;
    }

    private void TryReserveAttack()
    {
        if (Reserved != null || brain == null || brain.IsPaused || Time.time < nextAttackCheck) return;
        nextAttackCheck = Time.time + settings.lungeCheckInterval;
        if (AttackLocked || (rig != null && rig.IsTurning) || (unit != null && unit.IsStaggered)) return;
        if (target == null || !target.gameObject.activeInHierarchy) return;
        Vector2 self = transform.position;
        AiAbility next = null;
        if (lunge != null && lunge.CanBeginFrom(self, target)) next = lunge;
        else if (sawStab != null && sawStab.CanBeginFrom(self, target)) next = sawStab;
        else if (ceilingDrop != null && ceilingDrop.CanBeginFrom(self, target, out _)) next = ceilingDrop;
        if (next == null) return;
        brain.ForceNextAbility(next, true);
        Reserved = next;
    }
}
