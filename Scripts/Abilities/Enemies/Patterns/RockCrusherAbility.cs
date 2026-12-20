using System.Collections.Generic;
using UnityEngine;

// 쇄석 크러셔 공격 패턴 공통(2026-12-19 광산 새 적): 순찰(RockCrusherPatrolAbility)이 CanBegin으로 고르고 예약한다.
// 대상·자세(RockCrusherRig)·판정(모터 공격 상자 질의, 한 번 쓸 때 대상마다 한 번)·끝나면 다음 패턴(순찰) 예약을 묶는다.
public abstract class RockCrusherAbility : AiAbility
{
    [SerializeField] protected RockCrusherRig rig;
    [SerializeField] protected AiAbility nextAbility;

    protected Transform target;
    private readonly Collider2D[] hits = new Collider2D[12];
    private readonly HashSet<HealthBase> struck = new();
    private static int playerMask = -1;

    public int HitCount { get; private set; }
    public override bool IsBodyAttackActive => false;
    /// <summary>뒤에 있는 대상을 돌아서지 않고 치는 공격(후진 돌진). 순찰이 뒤 Player에 선회보다 먼저 고른다.</summary>
    public virtual bool RearAttack => false;

    protected virtual void Awake()
    {
        if (rig == null) rig = GetComponent<RockCrusherRig>();
    }

    /// <summary>지금 시작할 수 있는지(순찰이 후보를 고를 때 묻는다).</summary>
    public abstract bool CanBegin();

    protected bool AcquireTarget()
    {
        target = EnemyTargeting.TargetOf(controller);
        return target != null && target.gameObject.activeInHierarchy;
    }

    protected int FacingSign => controller.Facing >= 0 ? 1 : -1;

    /// <summary>대상 가운데의 차체 기준 자리(x = 바라보는 쪽 +, y = 바닥에서 높이).</summary>
    protected Vector2 TargetLocal => rig.WorldToBody(target.position);

    // 착암·배토판은 CanBegin이 앞쪽 대상만 허용하므로 실제로 뒤집지 않는다(뒤 대상은 순찰의 상부 선회·후진 돌진이 맡는다).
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

    /// <summary>월드 상자(가운데·크기·각도) 안의 적 공격 대상(Player·서버)을 한 번씩 맞힌다. knockFrom = 밀어낼 기준점.</summary>
    protected int Strike(Vector2 center, Vector2 size, float angle, WeaponBaseSO.DamageInfo info, Vector2 knockFrom, FeedbackDataSO feedback)
    {
        if (controller.Motor == null || !controller.CanDealContactDamage) return 0;
        if (playerMask < 0) playerMask = 1 << LayerMask.NameToLayer("Player");
        RaycastMotor2D.InvalidateAttackQuerySync();
        int count = controller.Motor.OverlapAttackBox(center, size, angle, hits, playerMask);
        int landed = 0;
        for (int i = 0; i < count; i++)
        {
            var health = EnemyAttackTargets.Of(hits[i]);
            if (health == null || health.IsInvincible || !struck.Add(health)) continue;
            var damage = EnemyEliteAffix.Scaled(controller, info);
            if (health is PlayerHealth p) p.TakeDamage(damage, knockFrom);
            else if (health is ServerHealth server) server.TakeDamage(damage, knockFrom);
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

    protected static float EaseOut(float x)
    {
        x = 1f - Mathf.Clamp01(x);
        return 1f - x * x * x;
    }
}
