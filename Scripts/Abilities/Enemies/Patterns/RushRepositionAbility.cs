using UnityEngine;

/// <summary>
/// 고속 이동으로 공격 거리를 맞추는 패턴(Supervisor 접근·후퇴, 2026-12-21 적 검수 SV-fight — "Fencer처럼 거리를 잰다").
/// - 일반 가중치 선택에 참가하지 않는다(allowRandomSelection 끔). 공격 거리 규칙(AttackRangeRuleSO)이 거리대 밖 공격을 고르면 먼저 실행되고,
///   규칙이 맡긴 공격(FollowUp)은 정상으로 끝날 때 쿨타임 무시로 예약한다. 정지·사망이면 버린다.
/// - 이동은 EnemyTeleporter.TeleportSequence — 그 적의 순간이동 연출(Supervisor = 고속 이동: 채도 빠짐·0.2초 이동·Trail·무적)을 그대로 쓴다.
/// - 목표: 같은 높이에서 플레이어와 desiredDistanceX만큼 떨어진 자리. 접근은 플레이어 쪽으로만, 후퇴는 반대쪽으로만 움직인다.
///   벽 앞에서는 몸 중심과 벽 사이에 wallMargin을 남기고(Aegis 재배치와 같은 관례 — 칼날 같은 바깥 부품까지 한 값으로 잡는다),
///   이동 거리가 minTravelX보다 짧거나 그 자리에 몸(모터 몸통)이 끼면 이동하지 않는다.
/// - 준비 → 실행(이동, 도착하면 끝) → 회수. Clip은 대기 자세에서 시작해 대기 자세로 끝난다(다음 패턴의 Override 교체 때 튀지 않게).
///   Supervisor는 준비·회수 0초에 세 단계 모두 대기 Clip이다 — 따로 자세를 잡지 않고 고속 순간이동만 보인다(2026-12-22 검수 2차 "따로 있는 게 더 어색").
/// </summary>
public class RushRepositionAbility : AiAbility
{
    private RushRepositionDataSO moveData;
    private EnemyTeleporter teleporter;
    private Transform playerTr;
    private AiAbility followUp;
    private bool moving, arrived, skipped;

    public RushRepositionDataSO MoveData => moveData;
    /// <summary>규칙이 맡긴 다음 공격(정상 종료 때 예약).</summary>
    public AiAbility FollowUp => followUp;
    /// <summary>이번 실행의 목표 자리(검증용).</summary>
    public Vector2 Destination { get; private set; }
    /// <summary>이번 실행에서 실제로 이동을 시작했는지(검증용).</summary>
    public bool Moved { get; private set; }
    public override bool IsBodyAttackActive => false;

    private void Awake()
    {
        moveData = data as RushRepositionDataSO;
        teleporter = GetComponent<EnemyTeleporter>();
    }

    private void OnDisable()
    {
        followUp = null;
    }

    /// <summary>이 이동이 끝나면 이어서 쓸 공격을 맡긴다(규칙이 이 패턴을 고를 때 부른다).</summary>
    public void SetFollowUp(AiAbility ability) => followUp = ability;

    /// <summary>지금 자리에서 움직일 목표가 있는지 본다(상태를 바꾸지 않는다 — 규칙이 고르기 전에 묻는다).</summary>
    public bool TryGetDestination(Transform player, out Vector2 destination)
    {
        destination = transform.position;
        if (moveData == null || player == null || controller == null || controller.Motor == null) return false;
        Vector2 self = transform.position;
        float dx = player.position.x - self.x;
        int toward = Mathf.Abs(dx) > .05f ? (dx > 0f ? 1 : -1) : controller.Facing;
        int direction = moveData.direction == RushRepositionDataSO.Direction.Advance ? toward : -toward;
        // 진행 방향으로 움직일 거리. 접근은 (거리 - 원하는 거리), 후퇴는 (원하는 거리 - 거리).
        float wantedX = player.position.x - toward * moveData.desiredDistanceX;
        float along = Mathf.Min((wantedX - self.x) * direction, moveData.maxTravelX);
        if (along < moveData.minTravelX) return false;
        var hit = controller.Motor.RaycastEnvironment(self + Vector2.up * moveData.probeOffsetY, Vector2.right * direction,
            along + moveData.wallMargin);
        if (hit.collider != null) along = Mathf.Min(along, hit.distance - moveData.wallMargin);
        if (along < moveData.minTravelX) return false;
        Vector2 point = self + Vector2.right * (direction * along);
        if (controller.Motor.IsBodyBlockedAt(point - self)) return false;
        destination = point;
        return true;
    }

    protected override void OnWindupStart()
    {
        playerTr = GameManager.Instance != null && GameManager.Instance.Player != null ? GameManager.Instance.Player.transform : null;
        moving = arrived = skipped = false;
        Moved = false;
        Destination = transform.position;
        controller.Velocity = Vector2.zero;
        FaceTargetOnce(playerTr);
    }

    protected override void OnWindup(float t) => controller.Velocity = Vector2.zero;

    protected override void OnExecuteStart()
    {
        controller.Velocity = Vector2.zero;
        // 준비 동안 플레이어가 움직였을 수 있어 출발 순간에 목표를 다시 잡는다. 움직일 자리가 없으면 바로 회수로 넘어간다.
        if (teleporter == null || !TryGetDestination(playerTr, out Vector2 point))
        {
            skipped = true;
            return;
        }
        FaceTargetOnce(playerTr);
        Destination = point;
        moving = true;
        Moved = true;
        teleporter.TeleportSequence(point, feedbackPlayer, null, null, moveData.departPause, moveData.arrivePause, () =>
        {
            arrived = true;
            moving = false;
        });
    }

    // 이동은 순간이동 연출이 물리 단계마다 정한다. 여기서 Velocity를 덮어쓰지 않는다.
    protected override void OnExecute(float t) { }

    protected override bool CanFinishExecute(float elapsed)
        => skipped || arrived || elapsed >= moveData.executeTimeout;

    protected override void OnRecoverStart()
    {
        controller.Velocity = Vector2.zero;
        FaceTargetOnce(playerTr);
    }

    protected override void OnRecover(float t) => controller.Velocity = Vector2.zero;

    protected override void OnStop()
    {
        bool interrupted = brain != null && brain.IsPaused;
        var next = followUp;
        followUp = null;
        // 도착 전에 끊기면(정지·시간 초과) 이동과 연출을 바로 되돌린다. 도착 뒤 색이 돌아오는 연출은 그대로 둔다.
        if (moving && !arrived && teleporter != null) teleporter.Cancel();
        moving = false;
        controller.Velocity = Vector2.zero;
        if (!interrupted && next != null && next.isActiveAndEnabled && brain != null) brain.ForceNextAbility(next, true);
    }
}
