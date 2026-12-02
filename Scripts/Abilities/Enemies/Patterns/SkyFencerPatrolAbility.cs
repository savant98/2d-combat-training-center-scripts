using UnityEngine;

// SkyFencer(스카이 펜서) 비행 순찰. Drone처럼 FlyingAbility의 도착(Arrival)·흔들림·분리·장애물 회피로 난다.
// 생성 자리(EnemyFlockMember.SpawnPosition) 둘레의 순찰 영역에서 pointInterval마다 점을 새로 고르고(회피기의 FitHoldPoint로 지형에 맞춤),
// 그 점까지 날아가 맴돈다. 좌우로 움직일 때 진행 방향을 바라보고, 큰 검은 기본 자세(칼끝을 아래로 늘어뜨림)로 둔다.
// 스스로 끝나지 않는다. 실행 중 감지 규칙(FencerEngagementRuleSO — 무리 감지)에 자리를 넘겨(CanYieldToPattern) 플레이어를 감지하면 간 보기로 바뀐다.
public sealed class SkyFencerPatrolAbility : FlyingAbility
{
    [SerializeField] private FencerRig rig;

    private SkyFencerPatrolDataSO patrol;
    private Vector2 home, point;
    private float nextPointTime;

    /// <summary>순찰 영역의 중심(생성 자리)과 지금 순찰 점.</summary>
    public Vector2 Home => home;
    public Vector2 PatrolPoint => point;
    /// <summary>검증용: 순찰 점을 고른 횟수.</summary>
    public int PointsPicked { get; private set; }
    public override bool IsBodyAttackActive => false;
    public override bool CanYieldToPattern => State == AbilityState.Execute;
    // 확인 간격(초). Prefab 원본에서도 읽히도록 연결된 SO를 직접 읽는다.
    public override float YieldCheckInterval => data is SkyFencerPatrolDataSO data2 ? data2.yieldCheckInterval : 0f;

    protected override void Awake()
    {
        base.Awake();
        patrol = (SkyFencerPatrolDataSO)data;
        if (rig == null) rig = GetComponent<FencerRig>();
    }

    protected override void OnWindupStart()
    {
        AcquireTarget();
        BeginFlight();
        if (flockMember != null) flockMember.RememberSpawnPosition();
        home = flockMember != null ? flockMember.SpawnPosition : (Vector2)transform.position;
        SetFlockRole(EnemyFlockRole.LocalPatrol);
        if (rig != null) rig.ResetPose();
        point = transform.position;
        nextPointTime = 0f;
    }

    protected override void OnWindup(float t) => Fly();
    protected override void OnExecute(float t) => Fly();

    // 스스로 끝나지 않는다(감지 규칙이 간 보기로 바꾼다).
    protected override bool CanFinishExecute(float elapsed) => false;

    private void Fly()
    {
        if (Time.time >= nextPointTime) PickPoint();
        SteerTowards(point + UpdateWander(), MaxSpeed);
        float vx = controller.Velocity.x;
        if (Mathf.Abs(vx) > patrol.faceSpeed) controller.FacingUpdate(vx > 0f ? 1 : -1);
    }

    private void PickPoint()
    {
        Vector2 unit = Random.insideUnitCircle;
        Vector2 candidate = home + new Vector2(unit.x * patrol.patrolRadius.x, unit.y * patrol.patrolRadius.y);
        point = navigator != null ? navigator.FitHoldPoint(home, candidate, flightData.avoidance) : candidate;
        point = KeepOffFloor(point);
        nextPointTime = Time.time + Random.Range(patrol.pointInterval.x, Mathf.Max(patrol.pointInterval.x, patrol.pointInterval.y));
        PointsPicked++;
    }

    // 늘어뜨린 큰 검이 바닥에 끌리지 않게 바닥 가까운 점을 minFloorHeight까지 띄운다.
    // 아래 지형은 모터 광선, 띄울 수 있는 높이는 몸 쓸기(위 지형 앞 여유)로 잰다.
    private Vector2 KeepOffFloor(Vector2 at)
    {
        var motor = controller.Motor;
        if (motor == null || patrol.minFloorHeight <= 0f) return at;
        var floor = motor.RaycastEnvironment(at, Vector2.down, patrol.minFloorHeight);
        if (floor.collider == null) return at;
        float lift = patrol.minFloorHeight - floor.distance;
        if (lift <= 0f) return at;
        float margin = Mathf.Max(0f, flightData.avoidance.clearance);
        return at + Vector2.up * SkyFencerFlight.ClearBody(controller, at, Vector2.up, lift, margin, out _);
    }

    protected override void OnStop()
    {
        if (brain != null && brain.IsPaused) controller.Velocity = Vector2.zero;
    }
}
