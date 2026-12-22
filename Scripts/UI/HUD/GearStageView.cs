using UnityEngine;

/// <summary>장착 메뉴의 구매 칸과 구분해 실제 충전 단계에 대응하는 기술을 표시한다.</summary>
internal static class GearStageView
{
    // 해머 완전 충전은 3단계와 기술·재사용 시간을 공유한다. 검은 4단계 전용 기술을 쓴다.
    public static WeaponBaseSO Weapon(WeaponSet set, int stage)
    {
        if (set == null) return null;
        if (stage == PlayerWeaponAbility.MaxGearStage && set.gearStage4 == null && set.gearStage3 is IFullChargeGearSkill)
            return set.gearStage3;
        return set.GetGearWeapon(stage);
    }

    // 실행용 세트는 잠긴 기술이 비어 있다. 원본은 칸의 유무만 확인하고 실제 기술은 실행용 세트에서 읽는다.
    public static bool HasFourthStage(WeaponSet set, PlayerWeaponAbility ability)
    {
        if (set == null) return false;
        if (Weapon(set, 4) != null) return true;
        var source = ability != null ? ability.GetEquippedArmament(ability.CurrentSetIndex) : null;
        if (source == null || source.normal != set.normal) source = set.defaultArmament;
        return source != null && source.normal == set.normal
            && (source.gearStage4 != null || source.gearStage3 is IFullChargeGearSkill);
    }

    private static Sprite mobileStrike, pillar, pursuit;

    public static Sprite Icon(WeaponBaseSO weapon, int stage)
    {
        if (weapon == null) return null;
        if (weapon is HammerMobileStrikeWeaponSO) return Load(ref mobileStrike, "UI/HammerMobileStrike", weapon);
        if (stage == 4 && weapon is HammerGroundFlatteningWeaponSO) return Load(ref pillar, "UI/HammerFullCharge", weapon);
        if (weapon is SwordPursuitWeaponSO) return Load(ref pursuit, "UI/SwordPursuit", weapon);
        return weapon.weaponSprite;
    }

    private static Sprite Load(ref Sprite icon, string path, WeaponBaseSO weapon)
    {
        if (icon == null) icon = Resources.Load<Sprite>(path);
        return icon != null ? icon : weapon.weaponSprite;
    }
}
