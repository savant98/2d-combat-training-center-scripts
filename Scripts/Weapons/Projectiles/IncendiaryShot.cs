using System.Collections.Generic;
using UnityEngine;

// 관통 작열탄은 처음 맞은 적부터 직격할 때마다 폭발한다. 폭발이 겹쳐도 탄 하나가 같은 적에게
// 주는 직격과 폭발 피해는 각 1회다. 화상은 폭발로 피해를 줬을 때만 한 번 부여한다.
// 직격만 기술 게이지를 채우며 폭발은 경직·넉백을 준다. 직격으로 쓰러진 자리에도 폭발을 낸다.
public sealed class IncendiaryShot : StarShot
{
    private readonly HashSet<EnemyHealth> targets = new();                // 직격한 적
    private readonly HashSet<EnemyHealth> blasted = new();                // 이 탄의 폭발 피해를 처리한 적
    private readonly List<Collider2D> blastHits = new(16);
    private ContactFilter2D blastFilter;

    /// <summary>검증용: 지금까지 모든 작열탄이 낸 폭발 수.</summary>
    public static int TotalBlasts { get; private set; }
    /// <summary>검증용: 마지막 폭발의 중심·반경·피해가 들어간 적 수.</summary>
    public static Vector2 LastBlastCenter { get; private set; }
    public static float LastBlastRadius { get; private set; }
    public static int LastBlastDamaged { get; private set; }

    /// <summary>이 탄의 폭발 반경(무기 데이터가 없으면 별창 기본 반경).</summary>
    public float BlastRadius => damageInfo.sourceWeapon is IncendiaryRifleWeaponSO weapon ? weapon.blastRadius : IncendiaryRifleWeaponSO.DefaultBlastRadius;

    protected override void Awake()
    {
        base.Awake();
        blastFilter = new ContactFilter2D();
        blastFilter.SetLayerMask(1 << LayerMask.NameToLayer("Enemy"));
        blastFilter.useTriggers = true;
    }

    public override void OnSpawnedFromPool()
    {
        base.OnSpawnedFromPool();
        targets.Clear();
        blasted.Clear();
    }

    protected override void HitTarget(HealthBase health, Vector2 hitPoint)
    {
        if (health is not EnemyHealth enemy || !targets.Add(enemy)) return;
        var direct = damageInfo;
        direct.knockbackFacing = 0;
        bool directHit = WeaponTraitEffects.ApplyEnemyHit(enemy, direct, hitPoint);
        // 브레이크 가능 상태에서는 직격이 막혀도 폭발로 쉴드를 깰 수 있다.
        var shield = enemy.enemyShieldSystem;
        bool canBlast = directHit || (shield != null && shield.IsBreakable && !shield.IsSpawnLocked && !enemy.IsDamageBlocked);
        if (ownerFaction == Faction.Player && canBlast) Blast(enemy, hitPoint);
        if (!directHit) return;

        OnHitEnemy?.Invoke(owner, hitPoint);
        WeaponTraitFeedbackSO.Play(WeaponTraitCue.IncendiaryHit, hitPoint, velocity);
    }

    // center를 중심으로 반경 안의 적마다 폭발 피해 1회(직격 대상 먼저). 폭발 연출은 피해와 관계없이 낸다.
    private void Blast(EnemyHealth direct, Vector2 center)
    {
        var weapon = damageInfo.sourceWeapon as IncendiaryRifleWeaponSO;
        float radius = BlastRadius;
        var blast = damageInfo;
        blast.damage *= weapon != null ? weapon.blastDamageScale : 1f;
        blast.damageType = DamageType.Skill;
        blast.canStagger = true;
        blast.knockbackOrigin = center;

        int damaged = 0;
        if (BlastTarget(direct, blast, center)) damaged++;
        if (motor != null && radius > 0f && blast.damage > 0f)
        {
            RaycastMotor2D.InvalidateAttackQuerySync();
            motor.OverlapAttackCircle(center, radius, blastFilter, blastHits);
            foreach (var hit in blastHits)
            {
                if (hit == null) continue;
                var enemy = hit.GetComponentInParent<EnemyHealth>();
                if (enemy == null || blasted.Contains(enemy)) continue;
                if (BlastTarget(enemy, blast, hit.ClosestPoint(center))) damaged++;
            }
        }
        TotalBlasts++;
        LastBlastCenter = center;
        LastBlastRadius = radius;
        LastBlastDamaged = damaged;
        WeaponTraitFeedbackSO.Play(WeaponTraitCue.IncendiaryBlast, center);
    }

    // 이 탄에서 적마다 폭발 피해 1회. 피해가 들어가면 화상 1스택(이 탄에서 적마다 한 번).
    private bool BlastTarget(EnemyHealth enemy, WeaponBaseSO.DamageInfo blast, Vector2 point)
    {
        if (!blasted.Add(enemy)) return false;
        if (!WeaponTraitEffects.ApplyEnemyHit(enemy, blast, point)) return false;
        EnemyBurn.Apply(enemy);
        return true;
    }
}
