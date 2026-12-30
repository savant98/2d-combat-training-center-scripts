using System;
using System.Collections;
using UnityEngine;

/// <summary>해머 반격의 추가 두 타격. 무장 슬롯과 재사용 대기는 최초 반격의 것을 유지한다.</summary>
public sealed class HammerFollowThroughSO : WeaponBaseSO
{
    [SerializeField] private MeleeHitbox forwardHitbox;
    public override bool ControlsSkillMovement => true;
    public override string PresentationWeaponName => "Hammer";

    internal void Watch(PlayerController player, CounterWeaponSO counter, CounterShield shield, CounterShield prefab)
    {
        var attack = player.AbilityManager.AttackAbility;
        var hammer = attack.GetEquippedArmament(attack.ExecutingSetIndex);
        // 최초 반격 비용이 빠진 뒤, 반사탄이나 적중으로 게이지를 얻기 전에 판정한다.
        if (!attack.IsPerformingGearSkill || !attack.IsHammerEquipped || attack.SkillGaugeValue < skillGauge
            || hammer == null || hammer.gearStage1 != counter || forwardHitbox == null
            || hammer.gearStage3 is not HammerGroundFlatteningWeaponSO slam) return;

        if (!player.TryGetComponent<HammerCounterCombo>(out var combo))
            combo = player.gameObject.AddComponent<HammerCounterCombo>();
        combo.Watch(player, counter, shield, prefab, this, slam);
    }

    public override IEnumerator WeaponUseSequence(CharacterController2D owner, Action forceRecover = null)
    {
        if (!owner.TryGetComponent<HammerCounterCombo>(out var combo) || !combo.isActiveAndEnabled)
        {
            forceRecover?.Invoke();
            yield break;
        }

        int facing = owner.Facing;
        int hits = 0;
        while (combo.IsSwinging && combo.Elapsed < HammerFollowMotion.EndTime)
        {
            float dt = Time.deltaTime;
            if (dt > 0f)
            {
                float before = HammerFollowMotion.Travel(combo.Elapsed);
                combo.Elapsed = Mathf.Min(HammerFollowMotion.EndTime, combo.Elapsed + dt);
                float advance = HammerFollowMotion.Travel(combo.Elapsed) - before;
                owner.Velocity = new Vector2(facing * advance / dt, 0f);
                // 해머가 전방을 지나는 시점에 판정과 소리를 한 번씩 낸다.
                if (hits == 0 && combo.Elapsed >= HammerFollowMotion.FirstHit)
                {
                    combo.Swing(forwardHitbox);
                    hits++;
                }
                if (hits == 1 && combo.Elapsed >= HammerFollowMotion.SecondHit)
                {
                    combo.Swing(forwardHitbox);
                    hits++;
                }
            }
            yield return null;
        }
        if (combo.IsSwinging) combo.Slam();
    }
}
