using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>엘리트 속성 4종의 뽑기 가중치(자가치유·쉴드·폭발·과전하).</summary>
[Serializable]
public struct EliteAffixWeights
{
    [Min(0f)] public float heal;
    [Min(0f)] public float shield;
    [Min(0f)] public float explode;
    [Min(0f)] public float overcharge;

    public EliteAffixWeights(float heal, float shield, float explode, float overcharge)
    {
        this.heal = heal;
        this.shield = shield;
        this.explode = explode;
        this.overcharge = overcharge;
    }

    public float Of(EliteAffixFlags affix) => affix switch
    {
        EliteAffixFlags.Heal => Mathf.Max(0f, heal),
        EliteAffixFlags.Shield => Mathf.Max(0f, shield),
        EliteAffixFlags.Explode => Mathf.Max(0f, explode),
        EliteAffixFlags.Overcharge => Mathf.Max(0f, overcharge),
        _ => 0f,
    };
}

/// <summary>
/// 동적 구성의 엘리트 출현 규칙(2026-12-15). DungeonEncounterRulesSO.elite로 훈련(규칙 SO)마다 따로 둔다 — 전투 훈련만 켜져 있다.
/// 방 구성이 끝난 뒤 <see cref="Apply"/>가 그 구성의 적 일부를 엘리트로 바꾼다(구성 시드에서 만든 별도 난수 — 종류·자리·파도는 그대로).
///   수 = 전체 적 수 × 단계 비율(소수점은 확률로 올림 — 기대값이 정확히 비율). 기본 쉴드 적을 빼면 그만큼 다른 적에서 채운다(전체 적 대비 비율 유지).
///   속성 = 단계 가중치로 minAffixes~maxAffixes개(서로 다름). 쉴드 속성을 못 받는 적은 쉴드를 빼고 뽑는다.
/// 기본값은 꺼짐(모든 단계 0%)이라 규칙을 켜지 않은 훈련은 지금과 같다.
/// </summary>
[Serializable]
public sealed class DungeonEliteRule
{
    [Tooltip("단계별 엘리트 비율(입문·하급·중급·상급·특급, 0~1): 그 방 구성의 전체 적 수 대비. 0이면 그 단계에는 엘리트가 나오지 않습니다.")]
    public float[] ratios = { 0f, 0f, 0f, 0f, 0f };
    [Tooltip("단계별 속성 가중치(입문·하급·중급·상급·특급 순 5개). 엘리트마다 이 가중치로 속성을 뽑습니다.")]
    public EliteAffixWeights[] affixWeights = DefaultWeights();
    [Tooltip("엘리트 하나에 붙는 속성 수 최소(서로 다른 속성).")]
    [Range(1, 4)] public int minAffixes = 1;
    [Tooltip("엘리트 하나에 붙는 속성 수 최대. 2 이상이면 여러 속성이 겹친 엘리트가 나옵니다.")]
    [Range(1, 4)] public int maxAffixes = 1;
    [Tooltip("켜면 기본 쉴드를 가진 적(Bulwark·Aegis·Stomper·HeavyFencer 등)은 엘리트로 만들지 않습니다. 그만큼 다른 적에서 채웁니다.")]
    public bool excludeInnateShield = true;
    [Tooltip("켜면 재입장 순찰 적에도 같은 비율로 엘리트가 나옵니다.")]
    public bool includePatrol = true;

    /// <summary>어느 단계라도 비율이 0보다 크면 켜진 규칙.</summary>
    public bool Enabled
    {
        get
        {
            if (ratios == null) return false;
            foreach (float ratio in ratios) if (ratio > 0f) return true;
            return false;
        }
    }

    /// <summary>단계 비율(0~1, 배열이 짧으면 마지막 값).</summary>
    public float Ratio(DungeonThreatLevel level)
    {
        if (ratios == null || ratios.Length == 0) return 0f;
        return Mathf.Clamp01(ratios[Mathf.Min(DungeonEncounterRulesSO.LevelIndex(level), ratios.Length - 1)]);
    }

    /// <summary>단계 속성 가중치(배열이 짧으면 마지막 값, 없으면 모두 1).</summary>
    public EliteAffixWeights WeightsAt(DungeonThreatLevel level)
    {
        if (affixWeights == null || affixWeights.Length == 0) return new EliteAffixWeights(1f, 1f, 1f, 1f);
        return affixWeights[Mathf.Min(DungeonEncounterRulesSO.LevelIndex(level), affixWeights.Length - 1)];
    }

    /// <summary>기본 속성 가중치: 모든 단계에서 4종(자가치유·쉴드·폭발·과전하)이 같은 확률로 나온다(2026-12-15 사용자 결정 — 하급부터 모든 종류 무작위).</summary>
    public static EliteAffixWeights[] DefaultWeights() => new[]
    {
        new EliteAffixWeights(1f, 1f, 1f, 1f),
        new EliteAffixWeights(1f, 1f, 1f, 1f),
        new EliteAffixWeights(1f, 1f, 1f, 1f),
        new EliteAffixWeights(1f, 1f, 1f, 1f),
        new EliteAffixWeights(1f, 1f, 1f, 1f),
    };

    /// <summary>엘리트 배정 난수 시드(구성 시드에서 만든다 — 구성 난수와 따로).</summary>
    public static int SeedFor(int encounterSeed)
    {
        unchecked
        {
            uint h = (uint)encounterSeed * 0x27D4EB2Fu ^ 0xE11E7A5Fu;
            h ^= h >> 15; h *= 0x2C1B3C6Du; h ^= h >> 12; h *= 0x297A2D39u; h ^= h >> 15;
            return (int)h;
        }
    }

    /// <summary>이 적 Prefab이 엘리트 후보인지(보스 아님·기본 쉴드 제외 규칙·뽑을 수 있는 속성이 하나 이상).</summary>
    public bool Eligible(WaveSpawnInfo info, EliteAffixWeights weights)
    {
        if (info == null || info.prefab == null || info.isBossEnemy) return false;
        var enemy = info.prefab.GetComponent<EnemyController>();
        if (enemy == null) return false;
        if (excludeInnateShield && EnemyEliteAffix.HasInnateShield(enemy)) return false;
        bool shieldOk = EnemyEliteAffix.CanTakeShieldAffix(enemy);
        foreach (var affix in EliteAffixFlagsUtility.Ordered)
            if (weights.Of(affix) > 0f && (affix != EliteAffixFlags.Shield || shieldOk)) return true;
        return false;
    }

    /// <summary>
    /// 구성 결과의 일부를 엘리트로 바꾼다(info.eliteAffixes). 같은 목록·단계·시드면 같은 결과다. 바꾼 수를 돌려준다.
    /// notes가 null이 아니면 비율·대상·속성별 수를 적는다.
    /// </summary>
    public int Apply(IList<WaveSpawnInfo> items, DungeonThreatLevel level, bool patrol, int encounterSeed, List<string> notes)
    {
        if (items == null || items.Count == 0) return 0;
        float ratio = Ratio(level);
        if (ratio <= 0f || (patrol && !includePatrol)) return 0;
        var weights = WeightsAt(level);
        int total = 0;
        var candidates = new List<int>(items.Count);
        for (int i = 0; i < items.Count; i++)
        {
            var info = items[i];
            if (info == null || info.prefab == null || info.isBossEnemy) continue;
            total++;
            if (Eligible(info, weights)) candidates.Add(i);
        }
        if (total == 0) return 0;
        var rng = new System.Random(SeedFor(encounterSeed));
        double target = total * (double)ratio;
        int count = (int)Math.Floor(target);
        if (rng.NextDouble() < target - count) count++;
        count = Mathf.Min(count, candidates.Count);
        for (int k = 0; k < count; k++)
        {
            int j = k + rng.Next(candidates.Count - k);
            (candidates[k], candidates[j]) = (candidates[j], candidates[k]);
        }
        int heal = 0, shield = 0, explode = 0, overcharge = 0, made = 0;
        for (int k = 0; k < count; k++)
        {
            var info = items[candidates[k]];
            var flags = Pick(rng, weights, EnemyEliteAffix.CanTakeShieldAffix(info.prefab.GetComponent<EnemyController>()));
            if (flags == EliteAffixFlags.None) continue;
            info.eliteAffixes = flags;
            made++;
            if (flags.Has(EliteAffixFlags.Heal)) heal++;
            if (flags.Has(EliteAffixFlags.Shield)) shield++;
            if (flags.Has(EliteAffixFlags.Explode)) explode++;
            if (flags.Has(EliteAffixFlags.Overcharge)) overcharge++;
        }
        notes?.Add($"엘리트: 단계 {DungeonThreatText.Label(level)} {ratio * 100f:0.#}% · 전체 {total}마리 중 {made}마리(후보 {candidates.Count}"
            + (excludeInnateShield ? " · 기본 쉴드 적 제외" : "") + $") · 자가치유 {heal} · 쉴드 {shield} · 폭발 {explode} · 과전하 {overcharge}");
        return made;
    }

    // 속성 minAffixes~maxAffixes개를 가중치로 뽑는다(서로 다름, 쉴드를 못 받는 적은 쉴드 제외).
    private EliteAffixFlags Pick(System.Random rng, EliteAffixWeights weights, bool shieldOk)
    {
        int low = Mathf.Clamp(minAffixes, 1, 4), high = Mathf.Clamp(Mathf.Max(minAffixes, maxAffixes), 1, 4);
        int wanted = low == high ? low : rng.Next(low, high + 1);
        var flags = EliteAffixFlags.None;
        for (int n = 0; n < wanted; n++)
        {
            float sum = 0f;
            foreach (var affix in EliteAffixFlagsUtility.Ordered)
                if (!flags.Has(affix) && (affix != EliteAffixFlags.Shield || shieldOk)) sum += weights.Of(affix);
            if (sum <= 0f) break;
            double roll = rng.NextDouble() * sum;
            var chosen = EliteAffixFlags.None;
            foreach (var affix in EliteAffixFlagsUtility.Ordered)
            {
                if (flags.Has(affix) || (affix == EliteAffixFlags.Shield && !shieldOk)) continue;
                float w = weights.Of(affix);
                if (w <= 0f) continue;
                chosen = affix;
                if (roll < w) break;
                roll -= w;
            }
            flags |= chosen;
        }
        return flags;
    }
}
