using System.Collections.Generic;
using UnityEngine;

// 굴착 휠 공격 패턴 공통(2026-12-19 광산 새 적): 순찰(BurrowWheelPatrolAbility)이 CanBegin으로 고르고 예약한다.
// 대상·자세(BurrowWheelRig)·칼날 판정(모터 공격 원 질의, 한 번 쓸 때 대상마다 한 번)·끝나면 다음 패턴(순찰) 예약을 묶는다.
public abstract class BurrowWheelAbility : AiAbility
{
    [SerializeField] protected BurrowWheelRig rig;
    [SerializeField] protected AiAbility nextAbility;

    protected Transform target;
    private readonly List<Collider2D> hits = new(12);
    private readonly HashSet<HealthBase> struck = new();
    private ContactFilter2D playerFilter;
    private bool filterReady;

    public int HitCount { get; private set; }
    public override bool IsBodyAttackActive => false;

    protected virtual void Awake()
    {
        if (rig == null) rig = GetComponent<BurrowWheelRig>();
    }

    /// <summary>지금 시작할 수 있는지(순찰이 후보를 고를 때 묻는다).</summary>
    public abstract bool CanBegin();

    protected bool AcquireTarget()
    {
        target = EnemyTargeting.TargetOf(controller);
        return target != null && target.gameObject.activeInHierarchy;
    }

    /// <summary>대상 몸 가운데(몸 Collider가 있으면 그 중심, 없으면 위치)</summary>
    protected Vector2 TargetCenter
        => target == null ? (Vector2)transform.position
            : target.TryGetComponent(out Collider2D col) && col.enabled ? (Vector2)col.bounds.center : (Vector2)target.position;

    protected int FacingSign => controller.Facing >= 0 ? 1 : -1;

    protected void FaceTarget()
    {
        if (target == null) return;
        float dx = target.position.x - transform.position.x;
        if (Mathf.Abs(dx) > .05f) controller.FacingUpdate(dx > 0f ? 1 : -1);
    }

    protected void BeginStrike()
    {
        struck.Clear();
        HitCount = 0;
    }

    /// <summary>월드 원(가운데·반지름) 안의 적 공격 대상(Player·서버)을 한 번씩 맞힌다.</summary>
    protected int Strike(Vector2 center, float radius, WeaponBaseSO.DamageInfo info, FeedbackDataSO feedback)
    {
        if (controller.Motor == null || !controller.CanDealContactDamage) return 0;
        if (!filterReady)
        {
            playerFilter = new ContactFilter2D { useTriggers = true };
            playerFilter.SetLayerMask(1 << LayerMask.NameToLayer("Player"));
            filterReady = true;
        }
        RaycastMotor2D.InvalidateAttackQuerySync();
        int count = controller.Motor.OverlapAttackCircle(center, radius, playerFilter, hits);
        int landed = 0;
        for (int i = 0; i < count; i++)
        {
            var health = EnemyAttackTargets.Of(hits[i]);
            if (health == null || health.IsInvincible || !struck.Add(health)) continue;
            var damage = EnemyEliteAffix.Scaled(controller, info);
            if (health is PlayerHealth p) p.TakeDamage(damage, center);
            else if (health is ServerHealth server) server.TakeDamage(damage, center);
            HitCount++;
            landed++;
            Play(feedback, hits[i].ClosestPoint(center), Quaternion.identity);
        }
        return landed;
    }

    protected void Play(FeedbackDataSO feedback, Vector2 position, Quaternion rotation)
    {
        if (feedback == null || feedbackPlayer == null) return;
        feedbackPlayer.PlayExact(feedback, position, rotation, controller);
    }

    /// <summary>표면 법선이 위가 되도록 돌린 회전(효과를 표면에 맞춰 놓을 때)</summary>
    protected static Quaternion SurfaceRotation(Vector2 normal) => Quaternion.Euler(0f, 0f, Mathf.Atan2(-normal.x, normal.y) * Mathf.Rad2Deg);

    protected Quaternion FacingRotation => controller.Facing >= 0 ? Quaternion.identity : Quaternion.Euler(0f, 180f, 0f);

    protected override void OnStop()
    {
        controller.Velocity.x = 0f;
        if (nextAbility != null && brain != null && !brain.IsPaused) brain.ForceNextAbility(nextAbility);
    }

    protected static float Smooth(float x)
    {
        x = Mathf.Clamp01(x);
        return x * x * (3f - 2f * x);
    }
}
