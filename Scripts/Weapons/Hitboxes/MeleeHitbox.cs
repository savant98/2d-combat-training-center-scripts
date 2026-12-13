using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class MeleeHitbox : WorldEntityBase
{
    [Header("Lifetime")]
    [SerializeField] private bool autoReturnToPool = false;
    [SerializeField] private float lifeTime = 1.5f;

    private FeedbackDataSO hitFeedbackData;
    private Action<CharacterController2D, Vector2> OnHitEnemy;
    private Action<EnemyHealth, Vector2> OnHitEnemyTarget;

    private readonly HashSet<HealthBase> hitSet = new();
    private Coroutine lifeRoutine;

    public override void OnSpawnedFromPool()
    {
        base.OnSpawnedFromPool();

        hitSet.Clear();
        OnHitEnemy = null;
        OnHitEnemyTarget = null;

        StopLifeRoutine();
    }
    /// <summary>
    /// 공격 시작 시마다 주입
    /// </summary>
    public override void Initialize(CharacterController2D owner, WeaponBaseSO.DamageInfo damageInfo, int count = 0)
    {
        base.Initialize(owner, damageInfo, count);

        if (autoReturnToPool)
            StartLifeRoutine();
    }

    public void SetHitFeedback(FeedbackDataSO hitFeedbackData, Action<CharacterController2D, Vector2> OnHitEnemy = null)
    {
        this.hitFeedbackData = hitFeedbackData;
        this.OnHitEnemy = OnHitEnemy;
    }
    public void SetEnemyHitTargetCallback(Action<EnemyHealth, Vector2> callback)
    {
        OnHitEnemyTarget = callback;
    }
    // Animation Event
    public void EnableHitbox()
    {
        hitSet.Clear();

        if (col == null)
            return;

        col.enabled = true;
    }

    // Animation Event
    public void DisableHitbox()
    {
        if (col == null)
            return;

        col.enabled = false;
    }
    private void StartLifeRoutine()
    {
        StopLifeRoutine();
        lifeRoutine = StartCoroutine(CoReturnAfterLifeTime());
    }

    private void StopLifeRoutine()
    {
        if (lifeRoutine != null)
        {
            StopCoroutine(lifeRoutine);
            lifeRoutine = null;
        }
    }

    private IEnumerator CoReturnAfterLifeTime()
    {
        yield return new WaitForSeconds(lifeTime);
        ForceReturnToPool();
        lifeRoutine = null;
    }
    public override void ForceReturnToPool()
    {
        StopLifeRoutine();
        base.ForceReturnToPool();
    }
    private void OnTriggerStay2D(Collider2D collision) => OnTriggerEnter2D(collision);

    private void OnTriggerEnter2D(Collider2D collision)
    {
        if (!col.enabled)
            return;

        HealthBase health = collision.GetComponentInParent<HealthBase>();
        if (health == null)
            return;

        if (!hitSet.Add(health))
            return;

        // 맞은 지점
        Vector2 hitPoint = collision.ClosestPoint(col.bounds.center);
        
        if (ownerFaction == Faction.Player && health is EnemyHealth enemy)
        {
            enemy.ReceiveWeaponHit(damageInfo, hitPoint);
            OnHitEnemyTarget?.Invoke(enemy, hitPoint);

            OnHitEnemy?.Invoke(owner, hitPoint);
            FeedbackPlayer.Instance.Play(hitFeedbackData, hitPoint);
        }
        else if (ownerFaction == Faction.Enemy && health is PlayerHealth player)
        {
            player.TakeDamage(damageInfo, transform.position);
            FeedbackPlayer.Instance.Play(hitFeedbackData, hitPoint);
        }
        // 2026-12-04 연구소 서버 방어: 습격 Aegis의 내려찍기(RedCube) 같은 적 근접 판정이 서버 코어 돔(ServerHealth)도 맞힌다. 판정 하나당 한 번(hitSet).
        else if (ownerFaction == Faction.Enemy && health is ServerHealth server)
        {
            server.TakeDamage(damageInfo, hitPoint);
            FeedbackPlayer.Instance.Play(hitFeedbackData, hitPoint);
        }
    }
}

