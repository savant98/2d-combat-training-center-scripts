using UnityEngine;

// SkyFencer(스카이 펜서) 비행 순찰. Drone처럼 FlyingAbility의 도착(Arrival)·흔들림·분리·장애물 회피로 난다.
// - 생성 자리 둘레 순찰: 생성 자리(EnemyFlockMember.SpawnPosition) 둘레의 순찰 영역에서 pointInterval마다 점을 새로 고르고(회피기의 FitHoldPoint로 지형에 맞춤),
//   그 점까지 날아가 맴돈다. 좌우로 움직일 때 진행 방향을 바라보고, 큰 검은 기본 자세(칼끝을 아래로 늘어뜨림)로 둔다.
// - 거리 유지(2026-12-03 사용자 요청 — 감지한 플레이어와 Drone처럼 거리를 둔다): 전투 규칙(FencerEngagementRuleSO)이 조합을 마친 뒤 켜면(SetHoldPlayer)
//   플레이어 옆 위의 유지 자리(holdOffset — 지금 쪽 옆으로 x칸·위로 y칸, 천장 아래로 줄임, 몸에 맞춤, 지금 쪽이 좁으면 반대쪽)로 날아가 맴돌며
//   플레이어를 바라본다. 유지 시간(holdDuration)이 지나면 규칙이 거리에 맞는 조합을 고른다 — 빠르게 근접은 이 대각선 위 자리에서
//   플레이어 높이까지 대각선으로 내려와 붙는다(SkyFencerDashInAbility).
// 스스로 끝나지 않는다. 실행 중 감지 규칙에 자리를 넘겨(CanYieldToPattern) 플레이어를 감지하면 간 보기로, 거리 유지 중이면 조합으로 바뀐다.
public sealed class SkyFencerPatrolAbility : FlyingAbility, IFencerPatrol
{
    [SerializeField] private FencerRig rig;

    private SkyFencerPatrolDataSO patrol;
    private Vector2 home, point, holdPoint;
    private float nextPointTime, nextHoldFit, holdStartTime, holdTime;
    private bool holdingPlayer;

    /// <summary>순찰 영역의 중심(생성 자리)과 지금 순찰 점.</summary>
    public Vector2 Home => home;
    public Vector2 PatrolPoint => point;
    /// <summary>거리 유지 자리(플레이어 옆 위 — 거리 유지 중에만 갱신).</summary>
    public Vector2 HoldPoint => holdPoint;
    /// <summary>검증용: 순찰 점을 고른 횟수.</summary>
    public int PointsPicked { get; private set; }
    public bool HoldingPlayer => holdingPlayer;
    public bool HoldElapsed => holdingPlayer && Time.time - holdStartTime >= holdTime;
    /// <summary>검증용: 이번 거리 유지 시간(초).</summary>
    public float HoldTime => holdTime;
    /// <summary>거리 유지 중 최고 비행 속도(칸/초): 순찰 비율(playerSpeedRatio) 대신 holdPlayerSpeedRatio를 쓴다.</summary>
    public float HoldSpeed => MaxSpeed / Mathf.Max(.01f, flightData.playerSpeedRatio) * patrol.holdPlayerSpeedRatio;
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

    public void SetHoldPlayer(bool hold)
    {
        if (hold == holdingPlayer) return;
        holdingPlayer = hold;
        if (hold) BeginHold();
        if (!IsRunning) return;
        // 실행 중에 바뀌면 다음 프레임에 새 자리를 고른다.
        SetFlockRole(hold ? EnemyFlockRole.Formation : EnemyFlockRole.LocalPatrol);
        nextHoldFit = 0f;
        nextPointTime = 0f;
    }

    private void BeginHold()
    {
        Vector2 range = patrol != null ? patrol.holdDuration : new Vector2(1f, 1.8f);
        holdTime = Random.Range(Mathf.Min(range.x, range.y), Mathf.Max(range.x, range.y));
        holdStartTime = Time.time;
    }

    protected override void OnWindupStart()
    {
        AcquireTarget();
        BeginFlight();
        if (flockMember != null) flockMember.RememberSpawnPosition();
        home = flockMember != null ? flockMember.SpawnPosition : (Vector2)transform.position;
        // 거리 유지는 Drone의 거리 유지 대형과 같은 역할이다(생성 자리 둘레 순찰은 대형·동시 추적 수에 들지 않는다).
        SetFlockRole(holdingPlayer ? EnemyFlockRole.Formation : EnemyFlockRole.LocalPatrol);
        if (rig != null) rig.ResetPose();
        point = transform.position;
        nextPointTime = 0f;
        holdPoint = transform.position;
        nextHoldFit = 0f;
        // 거리 유지로 시작하면(조합을 마친 뒤) 유지 시간을 새로 고른다.
        if (holdingPlayer) BeginHold();
    }

    protected override void OnWindup(float t) => Fly();
    protected override void OnExecute(float t) => Fly();

    // 스스로 끝나지 않는다(감지 규칙이 간 보기·조합으로 바꾼다).
    protected override bool CanFinishExecute(float elapsed) => false;

    private void Fly()
    {
        if (holdingPlayer && SkyFencerFlight.TryGetPlayer(controller, out Vector2 player))
        {
            Hold(player);
            return;
        }
        if (Time.time >= nextPointTime) PickPoint();
        SteerTowards(point + UpdateWander(), MaxSpeed);
        float vx = controller.Velocity.x;
        if (Mathf.Abs(vx) > patrol.faceSpeed) controller.FacingUpdate(vx > 0f ? 1 : -1);
    }

    // 거리 유지: 플레이어를 바라보며 옆 위의 유지 자리로 날아가 맴돈다(자리는 refitInterval마다 지형에 맞춰 다시 정한다).
    private void Hold(Vector2 player)
    {
        FencerMotion.FacePlayer(controller);
        if (Time.time >= nextHoldFit)
        {
            holdPoint = FitHold(player);
            nextHoldFit = Time.time + patrol.refitInterval;
        }
        SteerTowards(holdPoint + UpdateWander(), HoldSpeed);
    }

    // 유지 자리: 플레이어 위 holdOffset.y(천장 아래로 줄임)에서 지금 쪽으로 holdOffset.x 뻗은 자리를 몸에 맞춘다(Drone 거리 유지와 같은 기준).
    // 지금 쪽이 minSideSpace보다 좁으면 반대쪽이 넓을 때 그쪽을 쓴다. 늘어뜨린 큰 검이 바닥에 끌리지 않게 바닥 위 minFloorHeight까지 띄운다.
    private Vector2 FitHold(Vector2 player)
    {
        Vector2 basePoint = player + Vector2.up * AvailableHeight(player, patrol.holdOffset.y);
        int side = transform.position.x >= player.x ? 1 : -1;
        Vector2 fitted = Fit(basePoint, basePoint + Vector2.right * (side * patrol.holdOffset.x));
        float space = Mathf.Abs(fitted.x - player.x);
        if (space < patrol.minSideSpace)
        {
            Vector2 other = Fit(basePoint, basePoint + Vector2.right * (-side * patrol.holdOffset.x));
            if (Mathf.Abs(other.x - player.x) > space + .5f) fitted = other;
        }
        return KeepOffFloor(fitted);
    }

    // 플레이어 위로 wanted칸까지 천장 아래 여유를 남기고 올라갈 수 있는 높이(모터 광선).
    private float AvailableHeight(Vector2 player, float wanted)
    {
        wanted = Mathf.Max(0f, wanted);
        var motor = controller.Motor;
        if (motor == null || wanted <= 0f) return wanted;
        var hit = motor.RaycastEnvironment(player, Vector2.up, wanted + patrol.ceilingMargin);
        return hit.collider != null ? Mathf.Max(0f, hit.distance - patrol.ceilingMargin) : wanted;
    }

    private Vector2 Fit(Vector2 basePoint, Vector2 at)
        => navigator != null ? navigator.FitHoldPoint(basePoint, at, flightData.avoidance) : at;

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
        if (brain == null || !brain.IsPaused) return;
        controller.Velocity = Vector2.zero;
        // 정지(등장·사망·Freeze)면 거리 유지를 풀어, 다시 움직일 때 규칙이 처음부터 판단하게 한다.
        holdingPlayer = false;
    }

    // Pool 반환·비활성화: 다음 등장은 생성 자리 둘레 순찰부터다.
    private void OnDisable() => holdingPlayer = false;
}
