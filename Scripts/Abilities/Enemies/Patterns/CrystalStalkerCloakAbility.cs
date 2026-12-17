using System;
using UnityEngine;

// 결정 잠행기(CrystalStalker) 광학 위장 이동(2026-12-17 광학병기훈련 새 적 — Driller 땅파기 자리, 사용자 확정 "흐려짐 → 일렁이는 윤곽만 보이며
// 이동(그동안 맞지 않음) → 나타남", 2026-12-18 변경 "가까이 붙는 게 아니라 결정 창을 사용 가능한 위치로 가는 것").
// 준비: 멈춰 몸이 흐려진다(Clip). hideTime에 피격 상자를 끄고 무적을 임대한다(Driller 땅파기와 같은 숨김).
// 실행: 결정 창을 쓸 자리(플레이어에서 preferredDistance 떨어진 곳)로 미끄러진다. 지금 있는 쪽 자리를 먼저 보고,
//   벽·발판 끝에 막혀 창 사거리 밖에서 멈추게 되면 반대쪽 자리를 고른다(모터 질의 FencerMotion.ClearDistance — 실행 전에 한 번).
//   자리는 플레이어를 따라 매 프레임 다시 잡되 고른 쪽은 바꾸지 않는다. 순찰과 같은 규칙으로 벽·발판 끝 쪽으로는 움직이지 않는다(FencerMotion.WalkTowards).
//   자리와 arriveTolerance 안이 되거나, 막혀 서 있거나, maxTravelTime이 지나면 멈춘다. 몸통 공격은 없다(닿아도 피해 없음).
// 회수: 나타난다(Clip). revealHittableDelay에 다시 맞게 된다. 끝까지 나타나면 플레이어가 창 사거리·높이 안일 때 결정 창 발사를 바로 잇는다.
// 이동은 controller.Velocity만 바꾸고 지형 질의는 모터(RaycastMotor2D)를 쓴다.
public sealed class CrystalStalkerCloakAbility : AiAbility
{
    [SerializeField] private CrystalStalkerRig rig;
    [Tooltip("나타난 뒤 이어 쓸 패턴(결정 창 발사)입니다. 쿨타임과 관계없이 잇습니다.")]
    [SerializeField] private AiAbility followupAbility;

    private CrystalStalkerCloakDataSO settings;
    private IDisposable invulnerability;
    private bool hidden, arrived, completed;
    private float blockedTime;

    public bool Hidden => hidden;
    /// <summary>검증용: 이번 위장이 멈춘 이유(도착·막힘·시간).</summary>
    public string StopReason { get; private set; }
    public bool FollowupQueued { get; private set; }
    /// <summary>고른 쪽(플레이어 기준 +1 오른쪽, -1 왼쪽)과 지금 가려는 x.</summary>
    public int Side { get; private set; }
    public float DestinationX { get; private set; }
    public override bool IsBodyAttackActive => false;

    private void Awake()
    {
        settings = (CrystalStalkerCloakDataSO)data;
        if (rig == null) rig = GetComponentInChildren<CrystalStalkerRig>(true);
    }

    private void OnDisable()
    {
        SetHidden(false);
        if (controller != null) controller.IgnoreExternalForces = false;
    }

    protected override void OnWindupStart()
    {
        FaceTargetOnce(EnemyTargeting.TargetOf(controller));
        controller.IgnoreExternalForces = true;
        arrived = completed = false;
        blockedTime = 0f;
        StopReason = null;
        FollowupQueued = false;
        Side = 0;
    }

    protected override void OnWindup(float t)
    {
        controller.Velocity.x = Mathf.MoveTowards(controller.Velocity.x, 0f, 40f * Time.deltaTime);
        if (!hidden && t >= settings.hideTime) SetHidden(true);
    }

    protected override void OnExecuteStart()
    {
        if (!hidden) SetHidden(true);
        var target = EnemyTargeting.TargetOf(controller);
        if (target != null) Side = ChooseSide(target.position.x);
        DestinationX = transform.position.x;
    }

    // 지금 있는 쪽 자리로 갔을 때 막혀 멈출 곳이 창 사거리 안이면 그쪽, 아니면 두 쪽 중 멈출 곳이 원하는 거리에 더 가까운 쪽.
    private int ChooseSide(float playerX)
    {
        float x = transform.position.x;
        int own = x >= playerX ? 1 : -1;
        float ownDistance = ReachableDistance(playerX, own);
        if (InLanceRange(ownDistance)) return own;
        float otherDistance = ReachableDistance(playerX, -own);
        return Mathf.Abs(otherDistance - settings.preferredDistance) < Mathf.Abs(ownDistance - settings.preferredDistance) ? -own : own;
    }

    // side 쪽 자리로 걸어가면 막혀 멈출 곳에서 플레이어까지의 수평 거리.
    private float ReachableDistance(float playerX, int side)
    {
        float x = transform.position.x;
        float move = playerX + side * settings.preferredDistance - x;
        if (Mathf.Abs(move) <= settings.arriveTolerance) return Mathf.Abs(x + move - playerX);
        int direction = move > 0f ? 1 : -1;
        var box = GetComponent<BoxCollider2D>();
        float halfWidth = box != null ? box.size.x * .5f * Mathf.Abs(transform.lossyScale.x) : .5f;
        float clear = FencerMotion.ClearDistance(controller, direction, Mathf.Abs(move), transform.position, halfWidth,
            settings.wallCheckDistance, settings.floorProbeStep, settings.ledgeCheckDepth, out _, out _);
        return Mathf.Abs(x + direction * clear - playerX);
    }

    private bool InLanceRange(float distance)
        => distance >= settings.followupMinDistanceX && distance <= settings.followupMaxDistanceX;

    protected override void OnExecute(float t)
    {
        if (arrived) return;
        var target = EnemyTargeting.TargetOf(controller);
        if (target == null || Side == 0)
        {
            Arrive("대상 없음");
            return;
        }
        DestinationX = target.position.x + Side * settings.preferredDistance;
        float dx = DestinationX - transform.position.x;
        if (Mathf.Abs(dx) <= settings.arriveTolerance)
        {
            Arrive("도착");
            return;
        }
        int direction = dx > 0f ? 1 : -1;
        controller.FacingUpdate(direction);
        float wanted = FencerMotion.WalkTowards(controller, direction * settings.approachSpeed, settings.approachAcceleration,
            settings.ledgeLookAhead, settings.ledgeCheckDepth, settings.wallCheckDistance);
        blockedTime = Mathf.Approximately(wanted, 0f) && Mathf.Abs(controller.Velocity.x) < .05f ? blockedTime + Time.deltaTime : 0f;
        if (blockedTime >= settings.blockedRevealTime) Arrive("막힘");
        else if (t >= settings.maxTravelTime) Arrive("시간");
    }

    private void Arrive(string reason)
    {
        arrived = true;
        StopReason = reason;
    }

    protected override bool CanFinishExecute(float elapsed) => arrived || elapsed >= settings.maxTravelTime;

    protected override void OnRecoverStart()
    {
        if (StopReason == null) StopReason = "시간";
        FaceTargetOnce(EnemyTargeting.TargetOf(controller));
    }

    protected override void OnRecover(float t)
    {
        controller.Velocity.x = Mathf.MoveTowards(controller.Velocity.x, 0f, 30f * Time.deltaTime);
        if (hidden && t >= settings.revealHittableDelay) SetHidden(false);
    }

    protected override bool CanFinishRecover(float elapsed)
    {
        bool done = elapsed >= data.recoverTime;
        if (done) completed = true;
        return done;
    }

    protected override void OnStop()
    {
        bool paused = brain != null && brain.IsPaused;
        SetHidden(false);
        controller.IgnoreExternalForces = false;
        if (paused)
        {
            controller.Velocity = Vector2.zero;
            return;
        }
        controller.Velocity.x = 0f;
        if (completed && followupAbility != null && brain != null && FollowupInRange())
        {
            brain.ForceNextAbility(followupAbility, true);
            FollowupQueued = true;
        }
    }

    private bool FollowupInRange()
    {
        var target = EnemyTargeting.TargetOf(controller);
        if (target == null || !controller.IsGrounded) return false;
        Vector2 delta = target.position - transform.position;
        return InLanceRange(Mathf.Abs(delta.x)) && delta.y >= settings.followupDeltaY.x && delta.y <= settings.followupDeltaY.y;
    }

    private void SetHidden(bool value)
    {
        if (hidden == value && (value ? invulnerability != null : invulnerability == null)) return;
        hidden = value;
        if (rig != null) rig.SetHittable(!value);
        if (value)
        {
            var health = controller != null ? controller.Health : null;
            if (invulnerability == null && health != null) invulnerability = health.AcquireInvulnerability(this);
        }
        else
        {
            invulnerability?.Dispose();
            invulnerability = null;
        }
    }
}
