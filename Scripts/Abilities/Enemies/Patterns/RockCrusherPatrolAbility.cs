using UnityEngine;

// 쇄석 크러셔 무한궤도 순찰·거리 유지(2026-12-19 광산 새 적 — Bulwark 자리 강적).
// - Player를 모르면 바라보는 쪽으로 천천히 기어가다 벽·발판 끝에서 돌아선다(발판 끝 확인은 순찰만 — 공격 패턴은 낭떠러지와 무관).
// - Player를 알면 keepDistance 안으로 다가가고 너무 가까우면 물러난다(벽·발판 끝 앞에서는 멈춘다).
// - Player가 뒤에 있을 때(3차 검수): 뒤 공격(후진 돌진, RearAttack)이 준비되고 지금 시작할 수 있으면 돌아서지 않고
//   유지 시간을 기다리지 않은 채 바로 그것을 고른다. 아니면 turnDelay초 뒤 상부를 선회한다
//   (RockCrusherRig.TurnTo — 무한궤도는 그대로 두고 팔 접기 → 상부 회전 → 펴기, 그동안 멈춰 기다리고 공격을 고르지 않는다).
// - 유지 시간이 지나면 candidateCheckInterval마다, 준비되고 지금 시작할 수 있는 공격 중 가장 오래 쉰 것을 예약하고 끝난다.
public sealed class RockCrusherPatrolAbility : AiAbility
{
    [SerializeField] private RockCrusherRig rig;
    [Tooltip("고를 공격(후진 돌진·착암 분출·배토판 밀어붙이기). 이력이 같으면 앞의 것이 먼저다.")]
    [SerializeField] private RockCrusherAbility[] attacks = new RockCrusherAbility[0];

    private RockCrusherPatrolDataSO settings;
    private RockCrusherAbility selected, rearReady;
    private float hold, behindTime, nextCheck;

    public int CandidateChecks { get; private set; }
    public RockCrusherAbility Selected => selected;
    public bool Engaged { get; private set; }
    /// <summary>뒤 Player에 돌아서지 않고 쓸 수 있는 뒤 공격(이번 프레임, 없으면 null)</summary>
    public RockCrusherAbility RearReady => rearReady;
    /// <summary>Player가 뒤에 있었던 시간(초) — turnDelay가 되면 선회한다</summary>
    public float BehindTime => behindTime;
    public override bool IsBodyAttackActive => false;

    private void Awake()
    {
        settings = (RockCrusherPatrolDataSO)data;
        if (rig == null) rig = GetComponent<RockCrusherRig>();
    }

    protected override void OnWindupStart()
    {
        selected = null;
        rearReady = null;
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
        float desired = 0f;
        rearReady = null;
        Engaged = target != null && target.gameObject.activeInHierarchy
            && Mathf.Abs(target.position.x - transform.position.x) <= settings.detectRange.x
            && Mathf.Abs(target.position.y - transform.position.y) <= settings.detectRange.y;
        // 상부 선회 중에는 제자리에서 기다린다(이동·돌아서기·공격 고르기 없음).
        if (rig != null && rig.IsTurning)
        {
            behindTime = 0f;
            controller.Velocity.x = 0f;
            return;
        }
        if (Engaged)
        {
            float dx = target.position.x - transform.position.x;
            int side = dx >= 0f ? 1 : -1;
            if (side != facing && Mathf.Abs(dx) > .4f)
            {
                // 뒤 공격이 준비되면 돌아서지 않는다(CanFinishExecute가 바로 고른다).
                rearReady = ReadyRearAttack();
                if (rearReady != null) behindTime = 0f;
                else
                {
                    behindTime += Time.deltaTime;
                    if (behindTime >= settings.turnDelay)
                    {
                        behindTime = 0f;
                        if (Turn(side) && rig != null && rig.IsTurning) return;
                        facing = controller.Facing >= 0 ? 1 : -1;
                    }
                }
            }
            else behindTime = 0f;
            float distance = Mathf.Abs(dx);
            if (side == facing)
            {
                if (distance > settings.keepDistance.y) desired = facing * settings.crawlSpeed;
                else if (distance < settings.keepDistance.x) desired = -facing * settings.reverseSpeed;
            }
        }
        else
        {
            behindTime = 0f;
            desired = facing * settings.crawlSpeed * .7f;
        }

        if (Mathf.Abs(desired) > .01f && controller.IsGrounded && controller.Motor != null)
        {
            int direction = desired > 0f ? 1 : -1;
            bool blocked = !controller.Motor.HasFloorAhead(direction, settings.ledgeLookAhead, settings.ledgeCheckDepth) || WallAhead(direction);
            if (blocked)
            {
                desired = 0f;
                if (!Engaged && Turn(-facing) && rig != null && rig.IsTurning) return;
            }
        }
        controller.Velocity.x = Mathf.MoveTowards(controller.Velocity.x, desired, settings.acceleration * Time.deltaTime);
        if (rig != null) rig.Boost(Mathf.Clamp01(Mathf.Abs(controller.Velocity.x) / Mathf.Max(.1f, settings.crawlSpeed)) * .3f);
    }

    // 몸 가운데 높이에서 가려는 쪽 몸 끝 바로 앞에 지형이 있는지
    private bool WallAhead(int direction)
    {
        var col = controller.Motor.GetComponent<Collider2D>();
        Bounds bounds = col != null ? col.bounds : new Bounds(transform.position, new Vector3(5f, 2.7f, 0f));
        var origin = new Vector2(bounds.center.x, bounds.center.y);
        return controller.Motor.RaycastEnvironment(origin, Vector2.right * direction, bounds.extents.x + .3f).collider != null;
    }

    // 준비되고 지금 시작할 수 있는 뒤 공격(여럿이면 가장 오래 쉰 것)
    private RockCrusherAbility ReadyRearAttack()
    {
        RockCrusherAbility best = null;
        foreach (var attack in attacks)
        {
            if (attack == null || !attack.RearAttack || !attack.IsReady() || !attack.CanBegin()) continue;
            if (best == null || attack.LastSelectionOrder < best.LastSelectionOrder) best = attack;
        }
        return best;
    }

    // 상부 선회를 시작한다(접기·회전·펴기 시간과 끝 소리는 순찰 SO). Rig가 없으면 바로 돌아선다.
    private bool Turn(int direction)
    {
        if ((controller.Facing >= 0 ? 1 : -1) == direction) return false;
        controller.Velocity.x = 0f;
        bool started;
        if (rig != null) started = rig.TurnTo(direction, settings.turnStowTime, settings.turnYawTime, settings.turnUnstowTime, settings.turnLockFeedback);
        else { controller.FacingUpdate(direction); started = true; }
        if (started && settings.turnFeedback != null && feedbackPlayer != null && rig != null)
            feedbackPlayer.PlayExact(settings.turnFeedback, rig.FloorWorld, Quaternion.identity, controller);
        return started;
    }

    // 순찰은 시간으로 끝나지 않는다. 유지 시간이 지나면 준비된 공격 중 시작할 수 있고 가장 오래 쉰 것을 고른다.
    // 뒤 Player에 쓸 뒤 공격이 준비됐으면 유지 시간을 기다리지 않고 바로 고른다(선회 중에는 고르지 않는다).
    protected override bool CanFinishExecute(float elapsed)
    {
        if (!controller.IsGrounded || rig != null && rig.IsTurning) return false;
        if (rearReady != null && rearReady.IsReady() && rearReady.CanBegin())
        {
            selected = rearReady;
            return true;
        }
        if (elapsed < hold || Time.time < nextCheck) return false;
        nextCheck = Time.time + settings.candidateCheckInterval;
        CandidateChecks++;
        selected = null;
        foreach (var attack in attacks)
        {
            if (attack == null || !attack.IsReady() || !attack.CanBegin()) continue;
            if (selected == null || attack.LastSelectionOrder < selected.LastSelectionOrder) selected = attack;
        }
        return selected != null;
    }

    protected override bool CanFinishRecover(float elapsed) => true;

    protected override void OnStop()
    {
        if (selected != null && brain != null && !brain.IsPaused) brain.ForceNextAbility(selected);
        selected = null;
    }
}
