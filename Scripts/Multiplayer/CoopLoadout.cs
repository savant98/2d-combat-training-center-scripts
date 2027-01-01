using System;
using System.IO;

/// <summary>참가자가 실제 장착한 무장만 전달한다. 수치와 동작은 호스트의 카탈로그에서 결정한다.</summary>
public sealed class CoopLoadout
{
    public readonly PlayerArmamentSO[] Arms;
    public readonly WeaponBaseSO[] Secondary;
    public readonly byte[] Gear;
    public int Selected { get; private set; }

    CoopLoadout(int count)
    {
        Arms = new PlayerArmamentSO[count];
        Secondary = new WeaponBaseSO[count];
        Gear = new byte[count];
    }

    public static void Write(BinaryWriter w, PlayerWeaponAbility source)
    {
        w.Write((byte)source.WeaponSetCount);
        w.Write((byte)source.CurrentSetIndex);
        for (int i = 0; i < source.WeaponSetCount; i++)
        {
            var set = source.GetWeaponSet(i);
            w.Write(source.GetEquippedArmament(i)?.armamentId ?? "");
            w.Write(set.secondary != null ? set.secondary.weaponName : "");
            int mask = 0;
            for (int j = 1; j <= PlayerWeaponAbility.MaxGearStage; j++)
                if (set.GetGearWeapon(j) != null) mask |= 1 << j;
            w.Write((byte)mask);
        }
    }

    public static CoopLoadout Read(BinaryReader r, PlayerWeaponAbility catalog)
    {
        int count = r.ReadByte(), selected = r.ReadByte();
        if (count != catalog.WeaponSetCount || selected >= count) throw new InvalidDataException();
        var result = new CoopLoadout(count) { Selected = selected };
        for (int i = 0; i < count; i++)
        {
            string arm = r.ReadString(), secondary = r.ReadString();
            var set = catalog.GetWeaponSet(i);
            foreach (var candidate in catalog.Armaments)
                if (candidate != null && candidate.armamentId == arm && candidate.category == set.armamentCategory && candidate.normal != null)
                    result.Arms[i] = candidate;
            if (set.defaultArmament != null && arm == set.defaultArmament.armamentId) result.Arms[i] = set.defaultArmament;
            if (result.Arms[i] == null && (arm.Length > 0 || set.defaultArmament != null)) throw new InvalidDataException();
            foreach (var candidate in catalog.SecondaryWeapons)
                if (candidate != null && candidate.weaponName == secondary) result.Secondary[i] = candidate;
            if (secondary.Length > 0 && result.Secondary[i] == null) throw new InvalidDataException();
            result.Gear[i] = r.ReadByte();
        }
        return result;
    }
}
