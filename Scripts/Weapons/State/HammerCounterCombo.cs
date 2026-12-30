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

        motion ??= new HammerFollowMotion(Instantiate(prefab.HammerRig, transform, false), player);
        Elapsed = 0f;
        motion.Begin(shield);
        motion.Draw(0f);
    }

    internal void Swing(MeleeHitbox hitbox)
    {
        if (SoundManager.Instance != null) SoundManager.Instance.PlaySFX(prefab.ReleaseSound, player.transform.position);
        // 반격 본체의 반경 4 판정과 풀을 구분하고, 전방 판정의 뒤끝을 플레이어 중심에 맞춘다.
        float reach = hitbox.GetComponent<CircleCollider2D>().radius;
        counter.SpawnCounterHitbox(player, hitbox, player.transform.position + Vector3.right * (player.Facing * reach));
    }

    internal void Slam()
    {
        enabled = false;
        if (!attack.TryContinueGearSkill(follow, slam, 0f)) return;
        var fx = HammerGroundSlamWeaponSO.GetActiveEffect(player);
        if (fx != null) fx.ContinueFromChargedPose();
    }

    void OnDisable()
    {
        queued = false;
        motion?.End();
        shield = null;
    }
}
