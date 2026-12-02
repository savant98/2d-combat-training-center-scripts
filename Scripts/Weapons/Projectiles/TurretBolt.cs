using UnityEngine;

/// <summary>
/// 연구소 포탑 탄(2026-11-30). 소유자 없는 적 진영 탄(WorldEntityBase.Initialize(owner null) → Faction.Enemy)으로 Player 레이어만 맞히고,
/// 지형·방어판(EnemyShield 레이어 — 발사할 때 넘기는 collideLayer)에 닿으면 사라진다. 이동·충돌은 기존 탄과 같은 RaycastMotor2D 경로다.
/// </summary>
public sealed class TurretBolt : ProjectileBase
{
    [SerializeField, Min(.1f), Tooltip("최대 비행 시간(초)")] private float lifeTime = 2.4f;
    [SerializeField, Tooltip("벽·방어판에 닿았을 때 효과")] private FeedbackDataSO impactFeedback;

    private float bornAt;

    /// <summary>방향·속도·피해로 쏜다(풀에서 꺼낸 직후 부른다).</summary>
    public void Launch(Vector2 direction, float speed, float damage, LayerMask collide)
    {
        var info = new WeaponBaseSO.DamageInfo { damage = damage, damageType = DamageType.Normal };
        Initialize(null, info, speed, 0, collide);
        var dir = direction.sqrMagnitude > .0001f ? direction.normalized : Vector2.right;
        velocity = dir * speed;
        transform.rotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg);
        bornAt = Time.time;
    }

    protected override void FixedUpdate()
    {
        if (!isReturning && Time.time - bornAt > lifeTime)
        {
            ReturnToPool();
            return;
        }
        base.FixedUpdate();
    }

    protected override void OnHitSomething()
    {
        if (isReturning) return;
        if (impactFeedback != null && FeedbackPlayer.Instance != null) FeedbackPlayer.Instance.Play(impactFeedback, transform.position);
        ProjectileImpactEvents.ReportEnemyStop(transform.position);
        ReturnToPool();
    }
}
