using UnityEngine;

// Fencer(펜서) 순찰(2026-12-03 사용자 요청 — 감지한 플레이어와 Drone·Sniper처럼 거리를 유지한다).
// - 거리 유지가 꺼져 있으면 GroundPatrolAbility 그대로 생성 자리 둘레를 걷는다(벽·발판 끝에서 돌아섬).
// - 전투 규칙(FencerEngagementRuleSO)이 거리 유지를 켜면(SetHoldPlayer — 조합을 마친 뒤) 플레이어를 바라보며 수평 거리(x축만)를
//   holdMinDistance~holdMaxDistance 안에 둔다: 멀면 다가가고 가까우면 물러난다. 지상 적이라 높이는 보지 않는다.
//   움직일 쪽 몸 앞에 벽이 있거나(모터 광선) 발판 끝이면(HasFloorAhead) 그쪽으로 움직이지 않고, 그쪽으로 미끄러지던 중이면 바로 멈춘다
//   (FencerMotion.WalkTowards) — 물러나다 떨어지지 않는다.
//   유지 시간(holdDuration)이 지나면 규칙이 거리에 맞는 조합을 고르고, 너무 가까워지면 시간과 관계없이 가까운 조합을 고른다.
// - 스스로 끝나지 않는다. 실행 중 규칙에 자리를 넘긴다(GroundPatrolAbility와 같다).
// 이동은 controller.Velocity만 바꾸고, 지형 질의는 모터(RaycastMotor2D)를 쓴다.
public sealed class FencerPatrolAbility : GroundPatrolAbility, IFencerPatrol
{
    private bool holdingPlayer;
    private float holdStartTime, holdTime;

    public bool HoldingPlayer => holdingPlayer;
    public bool HoldElapsed => holdingPlayer && Time.time - holdStartTime >= holdTime;
    /// <summary>검증용: 이번 거리 유지 시간(초)과 거리 유지가 원한 수평 속도(칸/초, 벽·발판 끝에 막히면 0).</summary>
    public float HoldTime => holdTime;
    public float HoldDesiredSpeed { get; private set; }

    // Awake는 GroundPatrolAbility가 맡는다(여기서 선언하면 기본 클래스의 Awake가 불리지 않는다). 거리 유지 설정은 data를 바로 읽는다.
    private FencerPatrolDataSO Settings => data as FencerPatrolDataSO;

    public void SetHoldPlayer(bool hold)
    {
        if (hold == holdingPlayer) return;
        holdingPlayer = hold;
        if (hold)
        {
            BeginHold();
            return;
        }
        HoldDesiredSpeed = 0f;
        // 실행 중에 생성 자리 둘레 순찰로 돌아가면 걸어갈 쪽을 바라본다(플레이어를 보던 채 뒷걸음질하지 않게).
        if (IsRunning) controller.FacingUpdate(PatrolDirection);
    }

    private void BeginHold()
    {
        var settings = Settings;
        Vector2 range = settings != null ? settings.holdDuration : new Vector2(1f, 1.8f);
        holdTime = Random.Range(Mathf.Min(range.x, range.y), Mathf.Max(range.x, range.y));
        holdStartTime = Time.time;
    }

    protected override void OnWindupStart()
    {
        base.OnWindupStart();
        // 거리 유지로 시작하면(조합을 마친 뒤) 유지 시간을 새로 고르고 플레이어를 바라본다.
        if (!holdingPlayer) return;
        BeginHold();
        FencerMotion.FacePlayer(controller);
    }

    protected override void OnWindup(float t)
    {
        if (holdingPlayer) Hold();
        else base.OnWindup(t);
    }

    protected override void OnExecute(float t)
    {
        if (holdingPlayer) Hold();
        else base.OnExecute(t);
    }

    // 플레이어와 수평 거리를 유지 구간 안에 둔다. 벽·발판 끝 쪽으로는 움직이지 않는다.
    private void Hold()
    {
        var settings = Settings;
        if (settings == null) return;
        var player = GameManager.Instance != null ? GameManager.Instance.Player : null;
        float desired = 0f;
        if (player != null)
        {
            int face = FencerMotion.FacePlayer(controller);
            float distance = Mathf.Abs(player.transform.position.x - transform.position.x);
            float holdMin = Mathf.Min(settings.holdMinDistance, settings.holdMaxDistance);
            float holdMax = Mathf.Max(settings.holdMinDistance, settings.holdMaxDistance);
            if (distance > holdMax) desired = face * settings.holdApproachSpeed;
            else if (distance < holdMin) desired = -face * settings.holdRetreatSpeed;
        }
        HoldDesiredSpeed = FencerMotion.WalkTowards(controller, desired, settings.holdAcceleration,
            settings.ledgeLookAhead, settings.ledgeCheckDepth, settings.wallCheckDistance);
    }

    // 거리 유지 중에는 벽에 닿아도 순찰 방향을 뒤집지 않는다(플레이어를 계속 바라보고, 그쪽 이동만 멈춘다).
    protected override void HandleWallHit()
    {
        if (!holdingPlayer)
        {
            base.HandleWallHit();
            return;
        }
        if (State != AbilityState.None) controller.Velocity.x = 0f;
    }

    protected override void OnStop()
    {
        base.OnStop();
        HoldDesiredSpeed = 0f;
        // 정지(등장·사망·Freeze)면 거리 유지를 풀어, 다시 움직일 때 규칙이 처음부터 판단하게 한다.
        if (brain != null && brain.IsPaused) holdingPlayer = false;
    }

    // Pool 반환·비활성화: 다음 등장은 생성 자리 둘레 순찰부터다.
    private void OnDisable()
    {
        holdingPlayer = false;
        HoldDesiredSpeed = 0f;
    }
}
