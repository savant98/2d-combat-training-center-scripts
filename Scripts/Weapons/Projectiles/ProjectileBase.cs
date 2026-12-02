using System;
using System.Collections.Generic;
using UnityEngine;

// 캐릭터의 기본 FixedUpdate 이동을 마친 뒤 공격 대상을 한 번 동기화한다.
[DefaultExecutionOrder(100)]
public abstract class ProjectileBase : MovingEntityBase
{
    public Action<CharacterController2D, Vector2> OnHitEnemy;

    [Header("HitFeedback")]
    [SerializeField] protected FeedbackDataSO hitFeedbackData;

    protected TrailRenderer trail;
    protected Transform target;

    private static int playerHitLayer;
    private static int enemyHitLayer;
    private readonly List<RaycastHit2D> pathHits = new List<RaycastHit2D>(8);
    private readonly List<Collider2D> overlapHits = new List<Collider2D>(8);
    private ContactFilter2D hitFilter;
    private Transform castOrigin;
    private Vector2 movementStart;
    private Vector2 castStart;
    private float castAngle;
    private bool movementChecked;
    private bool initializedForHits;
    private bool trailEmitsOnFlight;

    protected virtual bool UsesPathHitDetection => true;

    /// <summary>Hammer 반격으로 소멸·반사할 수 있는 적 투사체인지.</summary>
    public virtual bool CanBeCounterReflected => ownerFaction == Faction.Enemy && !isReturning && gameObject.activeInHierarchy;

    protected override void Awake()
    {
        base.Awake();
        trail = GetComponentInChildren<TrailRenderer>(true);
        if (trail != null) trailEmitsOnFlight = trail.emitting;
        var body = col.attachedRigidbody;
        castOrigin = body != null ? body.transform : transform;
    }

    public override void OnSpawnedFromPool()
    {
        base.OnSpawnedFromPool();
        initializedForHits = false;
        if (trail != null)
        {
            trail.emitting = false;
            trail.gameObject.SetActive(false);
            trail.transform.SetParent(transform, false);
            trail.transform.localPosition = Vector3.zero;
            trail.Clear();
        }
        OnHitEnemy = null;
    }

    public override void Initialize(CharacterController2D owner, WeaponBaseSO.DamageInfo damageInfo,
        float speed, int count, LayerMask collideLayer)
    {
        base.Initialize(owner, damageInfo, speed, count, collideLayer);
        if (playerHitLayer == 0)
        {
            playerHitLayer = 1 << LayerMask.NameToLayer("Player");
            enemyHitLayer = 1 << LayerMask.NameToLayer("Enemy");
        }
        hitFilter = new ContactFilter2D();
        hitFilter.SetLayerMask(ownerFaction == Faction.Player ? enemyHitLayer : playerHitLayer);
        hitFilter.useTriggers = true;
        initializedForHits = true;
        RaycastMotor2D.InvalidateAttackQuerySync();

        if (trail != null)
        {
            trail.Clear();
            trail.gameObject.SetActive(true);
            trail.emitting = trailEmitsOnFlight;
        }
    }

    protected override void FixedUpdate()
    {
        if (!UsesPathHitDetection)
        {
            Vector2 before = transform.position;
            base.FixedUpdate();
            StopAtBarrier(before);
            return;
        }

        RaycastMotor2D.PrepareAttackQueries();
        movementStart = transform.position;
        castStart = castOrigin.position;
        castAngle = castOrigin.eulerAngles.z;
        movementChecked = false;
        base.FixedUpdate();
        // 적 공격 막(연구소 방어 필드 — 3차)으로 들어간 적 탄은 경로 판정 전에 막는다(막 안의 대상이 맞지 않게).
        if (StopAtBarrier(movementStart)) return;
        if (!isReturning && !movementChecked)
            CheckMovementHits();
    }

    // 적 탄이 이번 이동에서 적 공격 막(EnemyAttackBarriers) 밖에서 안으로 들어가면 경계에서 막는다.
    private bool StopAtBarrier(Vector2 from)
    {
        if (ownerFaction != Faction.Enemy || isReturning || !EnemyAttackBarriers.Any) return false;
        if (!EnemyAttackBarriers.TryBlockSegment(from, transform.position, out var point, out var barrier)) return false;
        barrier.OnBarrierBlocked(point);
        OnBlockedByBarrier(point);
        return true;
    }

    /// <summary>적 공격 막에 막혔다(기본: 막은 자리에 맞은 효과 → 반환). 폭발형은 막 밖에서만 피해를 주도록 고쳐 쓴다.</summary>
    protected virtual void OnBlockedByBarrier(Vector2 point)
    {
        if (FeedbackPlayer.Instance != null) FeedbackPlayer.Instance.Play(hitFeedbackData, point);
        ReturnToPool();
    }

    protected void CheckMovementHits()
    {
        if (!UsesPathHitDetection || movementChecked) return;
        movementChecked = true;
        Vector2 move = (Vector2)transform.position - movementStart;
        if (move.sqrMagnitude > 0.000001f)
        {
            motor.CastAttackPath(castStart, castAngle, move, hitFilter, pathHits);
            foreach (var hit in pathHits)
            {
                // 시작부터 겹친 캐스트에는 새 접점이 없으므로 대상의 현재 표면을 사용한다.
                var targetCollider = hit.collider;
                if (targetCollider == null) continue;
                Vector2 contact = hit.distance > 0f ? hit.point : targetCollider.ClosestPoint(castStart);
                TryHit(targetCollider, contact);
                if (isReturning) break;
            }
        }
        else
        {
            motor.OverlapAttackCollider(castStart, castAngle, hitFilter, overlapHits);
            foreach (var hit in overlapHits)
            {
                TryHit(hit);
                if (isReturning) break;
            }
        }
    }

    public void SetTarget(Transform target)
    {
        this.target = target;
    }

    protected override void ReturnToPool()
    {
        if (trail != null)
        {
            trail.emitting = false;
            trail.transform.SetParent(null, true);
        }
        base.ReturnToPool();
    }

    protected override void OnHitSomething()
    {
        // 벽에 반환되기 전 실제로 이동한 구간의 대상을 먼저 처리한다.
        CheckMovementHits();
        if (isReturning) return;
        FeedbackPlayer.Instance.Play(hitFeedbackData, transform.position);
        // 연구소 방어 필드 파문(2026-12-01): 적 탄이 막힌 자리를 알린다(구독자가 없으면 아무 일도 없다).
        if (ownerFaction == Faction.Enemy) ProjectileImpactEvents.ReportEnemyStop(transform.position);
        ReturnToPool();
    }

    protected virtual void OnTriggerEnter2D(Collider2D collision)
    {
        if (!UsesPathHitDetection || !initializedForHits || isReturning || collision == null) return;

        // 지연된 트리거가 재사용된 탄에 도착해도 현재 배치에서 겹치는 대상만 처리한다.
        RaycastMotor2D.PrepareAttackQueries();
        motor.OverlapAttackCollider(castOrigin.position, castOrigin.eulerAngles.z, hitFilter, overlapHits);
        if (overlapHits.Contains(collision))
            TryHit(collision);
    }

    private void TryHit(Collider2D collision, Vector2? hitPoint = null)
    {
        if (!initializedForHits || isReturning || collision == null) return;
        if ((hitFilter.layerMask & (1 << collision.gameObject.layer)) == 0) return;
        HealthBase health = collision.GetComponentInParent<HealthBase>();
        if (health == null || health.IsInvincible) return;

        if (ownerFaction == Faction.Player && health is EnemyHealth enemy)
        {
            if (enemy.enemyShieldSystem != null && enemy.enemyShieldSystem.IsSpawnLocked) return;
        }
        else if (!(ownerFaction == Faction.Enemy && EnemyAttackTargets.Accepts(health)))
            return;

        PlayerCounterState.PushImpactProjectile(this);
        try
        {
            HitTarget(health, hitPoint ?? collision.ClosestPoint(transform.position));
        }
        finally
        {
            PlayerCounterState.PopImpactProjectile(this);
        }
    }

    protected virtual void HitTarget(HealthBase health, Vector2 hitPoint)
    {
        ApplyHitDamage(health, hitPoint);
        ReturnToPool();
    }

    protected void ApplyHitDamage(HealthBase health, Vector2 hitPoint)
    {
        if (health is EnemyHealth enemy)
        {
            var impact = damageInfo;
            if (impact.sourceWeapon is MachineGunWeaponSO)
            {
                int stacks = enemy.TryGetComponent<EnemyBurn>(out var burn) ? burn.Stacks : 0;
                impact.damage *= 1f + stacks * 0.12f;
                if (!WeaponTraitEffects.ApplyEnemyHit(enemy, impact, hitPoint)) return;
                if (stacks > 0) WeaponTraitFeedbackSO.Play(WeaponTraitCue.MachineGunBurn, hitPoint, -velocity);
                if (WeaponTraitEffects.Attack(owner)?.Traits.RecordMachineGunHit() == true)
                    EnemyBurn.Apply(enemy);
            }
            else if (enemy.enemyShieldSystem == null) enemy.TakeDamage(impact, hitPoint);
            else enemy.enemyShieldSystem.TakeDamage(impact, hitPoint);
            OnHitEnemy?.Invoke(owner, hitPoint);
        }
        else if (health is PlayerHealth player)
            player.TakeDamage(damageInfo, hitPoint);
        else if (health is ServerHealth server)
            server.TakeDamage(damageInfo, hitPoint);

        if (!isReturning && hitFeedbackData != null)
            FeedbackPlayer.Instance.Play(hitFeedbackData, hitPoint);
    }
}
