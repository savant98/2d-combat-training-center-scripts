using System;
using UnityEngine;

/// <summary>
/// 엘리트 적 속성(2026-12-14). 하나라도 켜면 그 적은 엘리트(슈퍼아머 + 가장 높은 티어의 체력·공격 배율)가 된다.
/// 티어 순서: 자가치유(1) → 쉴드(2) → 폭발(3) → 과전하(4). 기본 쉴드가 있는 적에는 쉴드 속성이 붙지 않는다.
/// </summary>
[Flags]
public enum EliteAffixFlags
{
    None = 0,
    [InspectorName("자가치유")] Heal = 1 << 0,
    [InspectorName("쉴드")] Shield = 1 << 1,
    [InspectorName("폭발")] Explode = 1 << 2,
    [InspectorName("과전하")] Overcharge = 1 << 3,
}

public static class EliteAffixFlagsUtility
{
    public const EliteAffixFlags All = EliteAffixFlags.Heal | EliteAffixFlags.Shield | EliteAffixFlags.Explode | EliteAffixFlags.Overcharge;

    /// <summary>티어 순서(낮은 것부터). 표시·편집기 목록이 같은 순서를 쓴다.</summary>
    public static readonly EliteAffixFlags[] Ordered = { EliteAffixFlags.Heal, EliteAffixFlags.Shield, EliteAffixFlags.Explode, EliteAffixFlags.Overcharge };

    public static bool Has(this EliteAffixFlags flags, EliteAffixFlags affix) => (flags & affix) != 0;

    /// <summary>켜진 속성 중 가장 높은 티어(1~4). 없으면 0.</summary>
    public static int TopTier(this EliteAffixFlags flags)
    {
        if (flags.Has(EliteAffixFlags.Overcharge)) return 4;
        if (flags.Has(EliteAffixFlags.Explode)) return 3;
        if (flags.Has(EliteAffixFlags.Shield)) return 2;
        if (flags.Has(EliteAffixFlags.Heal)) return 1;
        return 0;
    }

    public static string Label(EliteAffixFlags affix) => affix switch
    {
        EliteAffixFlags.Heal => "자가치유",
        EliteAffixFlags.Shield => "쉴드",
        EliteAffixFlags.Explode => "폭발",
        EliteAffixFlags.Overcharge => "과전하",
        _ => affix.ToString(),
    };

    /// <summary>"자가치유·폭발"처럼 티어 순서로 이어 쓴다. 없으면 빈 문자열.</summary>
    public static string Describe(this EliteAffixFlags flags)
    {
        var text = string.Empty;
        foreach (var affix in Ordered)
            if (flags.Has(affix)) text += (text.Length > 0 ? "·" : string.Empty) + Label(affix);
        return text;
    }
}
