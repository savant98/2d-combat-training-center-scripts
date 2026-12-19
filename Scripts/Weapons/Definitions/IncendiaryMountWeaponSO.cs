using System;
using System.Collections;
using UnityEngine;

public sealed class IncendiaryMountWeaponSO : WeaponBaseSO
{
    [SerializeField] private IncendiaryRifleWeaponSO incendiaryRifle;
    [SerializeField, Min(0.1f)] private float duration = 8f;

    [Tooltip("급탄 띠, 탈착식 탄창, 총열과 배기 연기를 그리는 공용 시트")]
    public Texture2D gearParts;
    public SoundOptions magazineAir = new();

    public override void OnWindupStarted(CharacterController2D controller)
    {
        // 저장 기술로 바로 장전해도 같은 시점에 시작한다.
        var attack = WeaponTraitEffects.Attack(controller);
        if (attack != null && attack.GearVisual != null) attack.GearVisual.BeginRifleReload(this);
    }

    public override string PresentationWeaponName => "StarShot";

    public override IEnumerator WeaponUseSequence(CharacterController2D controller, Action forceRecover = null)
    {
        var attack = WeaponTraitEffects.Attack(controller);
        if (attack == null || incendiaryRifle == null) yield break;
        int slot = attack.ExecutingSetIndex;
        if (attack.GetWeaponSet(slot)?.gearStage2 != this)
        {
            slot = -1;
            for (int i = 0; i < attack.WeaponSetCount; i++)
                if (attack.GetWeaponSet(i)?.gearStage2 == this) { slot = i; break; }
        }
        if (slot < 0) yield break;
        attack.Traits.LoadIncendiary();
        if (attack.GearVisual != null) attack.GearVisual.SeatRifleMagazine(this);
        attack.BeginPrimaryOverride(incendiaryRifle, duration, slot);
    }
}
