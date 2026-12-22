using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 해머 기어 4단계 [지면 폭발]. 정점에서 거의 멈추지 않고 내리꽂은 뒤, 착탄점에서 솟는 빛기둥이 나눠 타격한다.
/// 3단계 지면 평탄화와 해머 동작만 공유하고 비용·재사용 대기·해금은 따로다. 저장할 수 없고 게이지를 모두 써서 바로 발동한다.
/// </summary>
[CreateAssetMenu(menuName = "Weapon/HammerGroundExplosion")]
public sealed class HammerGroundExplosionWeaponSO : HammerGroundSlamWeaponSO
{
    [Header("Stage 4 Profile (지면 폭발과 빛기둥)")]
    [SerializeField] private StageProfile stage4Profile = new StageProfile
    {
        spinDuration = 0.42f,
        spinForwardDistance = 0.45f,
        leapDuration = 0.25f,
        leapForwardDistance = 1.75f,
        leapJumpHeight = 2.85f,
        apexDuration = HammerGroundFlatteningColumn.ApexDuration,
        apexForwardDrift = 0.12f,
        slamStartFallSpeed = 30f,
        slamMaxFallSpeed = 72f,
        slamForwardSpeed = 6.21f,
        slamMaxDuration = 1.40f,
        hitStopDuration = 0f,
        impactHoldDuration = HammerGroundFlatteningColumn.Duration,
        impactForwardReach = 3.10f,
        blastRadius = 6.10f,
        blastDamage = 950f
    };

    [SerializeField] private HammerGroundFlatteningColumn columnPrefab;

    public override StageProfile Profile => stage4Profile;
    internal override HammerGroundFlatteningColumn ColumnPrefab => columnPrefab;
    protected override int GearStage => 4;
    protected override bool HoldsWhilePaused => true;
    protected override float SlamSwingDelay => 0f;
    protected override bool StartedFromGearCharge(PlayerController player) => true;

    protected override void OnLeaping(HammerGroundFlatteningEffect fx, float remaining) => fx.Column?.DarkenAir(remaining);

    protected override void OnApexStarted(HammerGroundFlatteningEffect fx, in StageProfile profile) =>
        fx.Column?.DarkenAir(-profile.apexDuration);

    // 정점이 한 프레임뿐이라 프레임 길이와 무관하게 정해진 거리만 나아가도록 구간 평균으로 계산한다.
    protected override float ApexDriftSpeed(in StageProfile profile, float previousU, float u, float dt) =>
        profile.apexForwardDrift * (u - previousU) * (1f - .5f * (u + previousU)) / dt;

    // 보통 높이는 4프레임, 높은 곳에서 사용하면 모터의 실제 착지까지 최대 속도로 더 내려간다.
    protected override float SlamDuration(in StageProfile profile, float floorDistance) =>
        Mathf.Max(HammerGroundFlatteningColumn.DescentDuration, 1.22f * floorDistance / profile.slamMaxFallSpeed);

    protected override float SlamFallSpeed(in StageProfile profile, float elapsed, float duration, float floorDistance)
    {
        float down = Mathf.Clamp01(elapsed / duration);
        if (down >= 1f) return profile.slamMaxFallSpeed;
        float speed = floorDistance / duration * 1.22f * Mathf.Pow(down, .22f);
        return Mathf.Clamp(speed, profile.slamStartFallSpeed, profile.slamMaxFallSpeed);
    }

    protected override IEnumerator ImpactSequence(PlayerController player, PlayerWeaponAbility attack,
        HammerGroundFlatteningEffect fx, Vector3 point, int facing, bool landed)
    {
        // 낙하 한도 안에 발판을 찾지 못하면 공중에 지면 폭발을 만들지 않는다.
        if (!landed) yield break;

        const int hits = HammerGroundFlatteningColumn.Hits;
        const float delay = HammerGroundFlatteningColumn.Delay;
        const float height = HammerGroundFlatteningColumn.Height;
        StageProfile profile = stage4Profile;
        Vector2 center = (Vector2)point + Vector2.up * (height * .5f);
        Vector2 size = new Vector2(profile.blastRadius * 2f, height);
        LayerMask targetLayers = ResolveEnemyLayerMask();
        var results = new Collider2D[32];
        var hit = new HashSet<EnemyHealth>();
        var rewarded = new HashSet<EnemyHealth>();
        int tick = 0;
        float age = 0f;
        if (fx != null) fx.EnterColumnImpact(point, profile.impactHoldDuration);
        while (IsExecuting(attack))
        {
            player.Velocity = Vector2.zero;
            if (Time.timeScale <= 0f) { yield return null; continue; }
            if (fx != null) fx.UpdateColumn(age);
            // 프레임이 길어도 예정된 타격 수는 유지한다. 같은 적의 여러 콜라이더는 한 번만 센다.
            while (tick < hits && age + .0001f >= delay + tick * HammerGroundFlatteningColumn.Interval)
            {
                if (fx != null) fx.PulseColumn(tick);
                bool final = ++tick == hits;
                int count;
                while ((count = player.Motor.OverlapAttackBox(center, size, 0f, results, targetLayers)) == results.Length)
                    Array.Resize(ref results, results.Length * 2);
                hit.Clear();
                for (int i = 0; i < count; i++)
                {
                    var enemy = ResolveEnemyHealth(results[i]);
                    if (enemy == null || !hit.Add(enemy)) continue;
                    var info = BuildBlastDamage(player, profile.blastDamage / hits, player.transform.position, final ? facing : 0);
                    if (!final) info.staggerStrength = StaggerStrength.Light;
                    info.hitRewardScale = 1f / hits;
                    Vector2 pos = results[i].bounds.center;
                    if (WeaponTraitEffects.ApplyEnemyHit(enemy, info, pos) && rewarded.Add(enemy))
                        OnHitEnemy?.Invoke(player, pos);
                }
            }
            if (age >= delay + profile.impactHoldDuration) break;
            yield return null;
            if (Time.timeScale > 0f) age += Time.unscaledDeltaTime;
        }
    }
}
