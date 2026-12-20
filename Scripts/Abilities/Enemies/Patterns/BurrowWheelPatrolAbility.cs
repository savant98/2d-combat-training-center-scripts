using UnityEngine;

// 굴착 휠 순찰·간 보기(2026-12-19 광산 새 적 — Roller 자리 일반 적).
// - Player를 모르면 바라보는 쪽으로 굴러가다 벽·발판 끝에서 돌아선다(발판 끝 확인은 순찰만 — 공격 패턴은 낭떠러지와 무관).
//   탐조등은 앞 아래를 천천히 훑는다.
// - Player를 알면 탐조등으로 Player를 비추며 keepDistance 사이를 유지한다(벽·발판 끝 앞에서는 멈춘다). Player가 뒤에 turnDelay초 있으면 돌아선다.
//   Player가 더 높은 발판에 서 있으면 elevatedKeepDistance를 유지한다(발판 밑에 붙으면 도약 강습 포물선이 발판 옆면에 막힌다).
//   높은 발판 판정은 Player가 땅에 섰을 때만 바꾼다(같은 바닥에서 점프만 해서는 물러나지 않는다).
// - 유지 시간이 지나면 candidateCheckInterval마다, 준비되고 지금 시작할 수 있는 공격(도약 강습·땅파기·칼날 돌진) 중 가장 오래 쉰 것을 예약한다.
//   이어지지 않은 다른 높이 발판의 Player에게는 도약 강습이 먼 발판까지 건너가며 벤다(3차 검수: 발판 도약을 도약 강습으로 통합).
public sealed class BurrowWheelPatrolAbility : AiAbility
{
    [SerializeField] private BurrowWheelRig rig;
    [Tooltip("고를 공격. 이력이 같으면 앞의 것이 먼저다.")]
    [SerializeField] private BurrowWheelAbility[] attacks = new BurrowWheelAbility[0];

    private BurrowWheelPatrolDataSO settings;
    private AiAbility selected;
    private float hold, behindTime, nextCheck;
    private bool elevated;   // 마지막 높은 발판 판정(Player가 공중이면 유지)

    public int CandidateChecks { get; private set; }
    public AiAbility Selected => selected;
    public bool Engaged { get; private set; }
    /// <summary>Player를 더 높은 발판의 대상으로 보고 있는지(높은 발판 거리 유지)</summary>
    public bool TargetElevated => elevated;
    public override bool IsBodyAttackActive => false;

    private void Awake()
    {
        settings = (BurrowWheelPatrolDataSO)data;
        if (rig == null) rig = GetComponent<BurrowWheelRig>();
    }

    protected override void OnWindupStart()
    {
        selected = null;
        behindTime = 0f;
        nextCheck = 0f;
        CandidateChecks = 0;
        hold = Random.Range(settings.holdDuration.x, settings.holdDuration.y);
    }

    protected override void OnWindup(float t) => Drive();
    protected override void OnExecute(float t) => Drive();

    private void Drive()
    {
        var target = EnemyTargeting.TargetOf(controller);
        int facing = controller.Facing >= 0 ? 1 : -1;
        float desired;
        Engaged = target != null && target.gameObject.activeInHierarchy
            && Mathf.Abs(target.position.x - transform.position.x) <= settings.detectRange.x
            && Mathf.Abs(target.position.y - transform.position.y) <= settings.detectRange.y;
        if (Engaged)
        {
            Collider2D targetBody = target.TryGetComponent(out Collider2D found) && found.enabled ? found : null;
            Vector2 keep = TargetAbove(target, targetBody) ? settings.elevatedKeepDistance : settings.keepDistance;
            float dx = target.position.x - transform.position.x;
            int side = dx >= 0f ? 1 : -1;
            if (side != facing && Mathf.Abs(dx) > .3f)
            {
                behindTime += Time.deltaTime;
                if (behindTime >= settings.turnDelay)
                {
                    Turn(side);
                    facing = side;
                    behindTime = 0f;
                }
            }
            else behindTime = 0f;
            float distance = Mathf.Abs(dx);
            desired = 0f;
            if (side == facing)
            {
                if (distance > keep.y) desired = facing * settings.rollSpeed;
                else if (distance < keep.x) desired = -facing * settings.rollSpeed * .7f;
            }
            // 탐조등은 Player 몸 가운데를 비춘다(발밑 기준점이 아니라).
            if (rig != null) rig.Aim(targetBody != null ? (Vector2)targetBody.bounds.center : (Vector2)target.position + Vector2.up * .9f);
        }
        else
        {
            behindTime = 0f;
            desired = facing * settings.rollSpeed * settings.wanderRatio;
        }

        if (Mathf.Abs(desired) > .01f && controller.IsGrounded && controller.Motor != null)
        {
            int direction = desired > 0f ? 1 : -1;
            bool blocked = !controller.Motor.HasFloorAhead(direction, settings.ledgeLookAhead, settings.ledgeCheckDepth) || WallAhead(direction);
            if (blocked)
            {
                desired = 0f;
                if (!Engaged) Turn(-facing);
            }
        }
        controller.Velocity.x = Mathf.MoveTowards(controller.Velocity.x, desired, settings.acceleration * Time.deltaTime);
    }

    // Player 발이 바퀴 발보다 elevatedHeight 이상 높은지(더 높은 발판). Player가 땅에 서 있을 때만 다시 판정하고,
    // 점프·낙하로 공중에 있는 동안은 마지막 판정을 유지한다(같은 바닥에서 제자리 점프만 해도 물러나지 않게).
    private bool TargetAbove(Transform target, Collider2D targetBody)
    {
        if (targetBody == null || controller.Motor == null) return elevated = false;
        if (target.TryGetComponent(out CharacterController2D character) && !character.IsGrounded) return elevated;
        var col = controller.Motor.GetComponent<Collider2D>();
        float feet = col != null ? col.bounds.min.y : transform.position.y;
        return elevated = targetBody.bounds.min.y - feet >= settings.elevatedHeight;
    }

    // 몸 가운데 높이에서 가려는 쪽 몸 끝 바로 앞에 지형이 있는지
    private bool WallAhead(int direction)
    {
        var col = controller.Motor.GetComponent<Collider2D>();
        Bounds bounds = col != null ? col.bounds : new Bounds(transform.position, new Vector3(1.8f, 1.9f, 0f));
        return controller.Motor.RaycastEnvironment(bounds.center, Vector2.right * direction, bounds.extents.x + .15f).collider != null;
    }

    private void Turn(int direction)
    {
        if ((controller.Facing >= 0 ? 1 : -1) == direction) return;
        controller.FacingUpdate(direction);
        controller.Velocity.x = 0f;
        if (settings.turnFeedback != null && feedbackPlayer != null && rig != null)
            feedbackPlayer.PlayExact(settings.turnFeedback, rig.SurfacePoint(Vector2.up), Quaternion.identity, controller);
    }

    // 순찰은 시간으로 끝나지 않는다. 유지 시간이 지나면 준비된 공격 중 시작할 수 있고 가장 오래 쉰 것을 고른다.
    protected override bool CanFinishExecute(float elapsed)
    {
        if (elapsed < hold || Time.time < nextCheck || !controller.IsGrounded) return false;
        nextCheck = Time.time + settings.candidateCheckInterval;
        CandidateChecks++;
        selected = null;
        BurrowWheelAbility best = null;
        foreach (var attack in attacks)
        {
            if (attack == null || !attack.IsReady() || !attack.CanBegin()) continue;
            if (best == null || attack.LastSelectionOrder < best.LastSelectionOrder) best = attack;
        }
        selected = best;
        return selected != null;
    }

    protected override bool CanFinishRecover(float elapsed) => true;

    protected override void OnStop()
    {
        if (selected != null && brain != null && !brain.IsPaused) brain.ForceNextAbility(selected);
        selected = null;
    }
}
