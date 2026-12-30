using UnityEngine;

/// <summary>한 플레이어의 반격 후속 입력과 해머 자세를 관리한다. 반격 방패와 평탄화가 갱신된 뒤에만 그린다.</summary>
[DefaultExecutionOrder(200)]
public sealed class HammerCounterCombo : MonoBehaviour
{
    PlayerController player;
    PlayerWeaponAbility attack;
    CounterWeaponSO counter;
    CounterShield shield, prefab;
    HammerFollowThroughSO follow;
    HammerGroundFlatteningWeaponSO slam;
    HammerFollowMotion motion;
    bool queued;
    bool linked;

    // 공격을 이미 예약했거나 다른 반격의 잔광이 남아 있을 때는 추가 입력을 안내하지 않는다.
    internal bool CanPrompt(CounterShield source) => isActiveAndEnabled && shield == source && !queued
        && player.CanReceiveInput && player.IsPerformingAttack && attack.IsPerformingGearSkill
        && attack.SelectedWeaponView == counter && attack.AttackPhase == AbilityState.Recover
        && player.PlayerCounterState.IsProtected && (shield.IsParrying || shield.IsAfterglow)
        && attack.SkillGaugeValue >= follow.skillGauge;

    internal float Elapsed { get; set; }
    internal bool IsSwinging => isActiveAndEnabled && attack.SelectedWeaponView == follow
        && attack.AttackPhase == AbilityState.Execute && player.IsPerformingAttack;

    internal void Watch(PlayerController owner, CounterWeaponSO source, CounterShield activeShield,
        CounterShield template, HammerFollowThroughSO swings, HammerGroundFlatteningWeaponSO finisher)
    {
        player = owner;
        attack = owner.AbilityManager.AttackAbility;
        counter = source;
        shield = activeShield;
        prefab = template;
        follow = swings;
        slam = finisher;
        queued = false;
        enabled = true;
    }

    void LateUpdate()
    {
        if (!player.IsPerformingAttack)
        {
            enabled = false;
            return;
        }
        if (attack.SelectedWeaponView == follow && (attack.AttackPhase == AbilityState.Windup || IsSwinging))
        {
            motion.Draw(Elapsed);
            return;
        }
        if (linked && attack.SelectedWeaponView == slam) return;
        if (attack.SelectedWeaponView != counter || shield == null || !shield.IsRunning)
        {
            enabled = false;
            return;
        }

        // 방어 중 새로 누른 공격도 보관하되, 반격이 실제로 성공하고 방출이 끝날 무렵에만 이어진다.
        if (!player.CanReceiveInput) return;
        queued |= attack.HasBufferedPrimary;
        if (!queued || attack.AttackPhase != AbilityState.Recover || !player.PlayerCounterState.IsProtected
            || !shield.IsAfterglow || shield.ReleaseAge < .145f) return;
        if (!attack.TryContinueGearSkill(counter, follow, follow.skillGauge)) return;

        linked = true;
        player.PlayerCounterState.HoldFollowThrough(true);
        attack.StartLinkedCooldown(counter, follow.cooldown);
        motion ??= new HammerFollowMotion(Instantiate(prefab.HammerRig, transform, false), player);
        Elapsed = 0f;
        motion.Begin(shield);
        motion.Draw(0f);
    }

    internal void Swing(MeleeHitbox hitbox)
    {
        if (SoundManager.Instance != null) SoundManager.Instance.PlaySFX(prefab.ReleaseSound, player.transform.position);
        // 풀은 분리하되 최초 반격의 원형 판정과 현재 플레이어 중심을 그대로 쓴다.
        counter.SpawnCounterHitbox(player, hitbox);
    }

    internal void Slam()
    {
        motion.End();
        if (!attack.TryContinueGearSkill(follow, slam, 0f))
        {
            enabled = false;
            return;
        }
        var fx = HammerGroundSlamWeaponSO.GetActiveEffect(player);
        if (fx != null) fx.ContinueFromChargedPose();
    }

    void OnDisable()
    {
        if (linked && player != null && player.PlayerCounterState != null)
            player.PlayerCounterState.HoldFollowThrough(false);
        linked = false;
        queued = false;
        motion?.End();
        shield = null;
    }
}
