using System;
using System.Collections.Generic;
using UnityEngine;

public enum TrainingReviveState
{
    Unavailable,
    Ready,
    Spent
}

internal enum TrainingChecklistAttackKind
{
    None,
    Normal,
    Gear
}

/// <summary>훈련 시작 시 선택한 점검표를 읽고 이번 훈련에만 적용한다.</summary>
internal sealed class TrainingChecklistEffects
{
    internal const string ForwardUnsupported = "ForwardUnsupported";
    internal const string CrewServedFire = "CrewServedFire";
    internal const string ZeroingCheck = "ZeroingCheck";
    internal const string CommandInspection = "CommandInspection";
    internal const string PersonalGearCheck = "PersonalGearCheck";
    internal const string CombatRationReady = "CombatRationReady";
    internal const string StealthDiscipline = "StealthDiscipline";
    internal const string ReevaluationRevive = "ReevaluationRevive";
    internal const string CanteenFullCheck = "CanteenFullCheck";
    internal const string FieldForaging = "FieldForaging";
    internal const string FullPackMarch = "FullPackMarch";
    internal const string SpecialWarriorReward = "SpecialWarriorReward";

    internal const int WarriorDamageThreshold = 3000;
    private const int WarriorTimePerReward = 10;
    internal static readonly string WarriorDescription =
        $"피해를 입지 않고 피해량 {WarriorDamageThreshold}을 누적할 때마다 피격 한도 1회와 제한 시간 {WarriorTimePerReward}초 증가";

    private const float ForagingChance = .5f;
    private const int ForagingHealthPercent = 15;
    private const int ForagingGaugePercent = 25;
    internal const string ForagingDescription =
        "물체 파괴 시 50% 확률로 체력 15% 또는 스킬 게이지 25% 즉시 회복";
    internal const string ReviveDescription =
        "훈련 중 체력이 전부 닳으면 1회 부활하여 체력을 모두 회복";

    private static readonly Color32 WarriorRewardColor = new(255, 215, 113, 255);
    private readonly PlayerController player;
    private readonly PlayerHealth health;
    private readonly PlayerWeaponAbility weapons;
    private readonly HashSet<string> checkedItems;
    private DungeonManager dungeon;
    private int room = -1;
    private bool attackedInRoom;
    private float uninterruptedDamage;

    public TrainingReviveState ReviveState { get; private set; }
    internal int HitLimitBonus { get; private set; }
    internal float TimeLimitBonus => HitLimitBonus * (float)WarriorTimePerReward;
    internal int WarriorDamageProgress => Mathf.FloorToInt(uninterruptedDamage);

    internal TrainingChecklistEffects(PlayerController player, IReadOnlyList<string> ids)
    {
        this.player = player;
        health = player.Health;
        weapons = player.AbilityManager.AttackAbility;
        checkedItems = new HashSet<string>(ids, StringComparer.Ordinal);
        ReviveState = Has(ReevaluationRevive) ? TrainingReviveState.Ready : TrainingReviveState.Unavailable;
    }

    internal bool Has(string id) => checkedItems.Contains(id);

    internal static TrainingChecklistEffects For(PlayerController owner)
    {
        if (owner == null) return null;
        var tracker = TrainingRunTracker.Instance;
        var effects = tracker != null ? tracker.ActiveChecklist : null;
        return effects != null && effects.player == owner ? effects : null;
    }

    internal void Begin(WaveManager waves)
    {
        if (Has(PersonalGearCheck)) health.SetChecklistMaxHealthBonus(30f);
        if (Has(CommandInspection)) weapons.StoreTrainingStartGearSkills();
        if (Has(CanteenFullCheck)) weapons.RestoreChecklistSkillGauge(1f, silent: true);

        if (Has(StealthDiscipline) && waves != null && waves.TryGetComponent(out dungeon))
        {
            if (dungeon.HasFloor) room = dungeon.CurrentRoom;
            dungeon.RoomEntered += OnRoomEntered;
            dungeon.FloorEnded += ResetRoom;
        }
    }

    internal void End()
    {
        if (health != null && Has(PersonalGearCheck)) health.SetChecklistMaxHealthBonus(0f);
        if (dungeon != null)
        {
            dungeon.RoomEntered -= OnRoomEntered;
            dungeon.FloorEnded -= ResetRoom;
        }
    }

    internal bool TrySpendRevive()
    {
        if (ReviveState != TrainingReviveState.Ready) return false;
        ReviveState = TrainingReviveState.Spent;
        return true;
    }

    internal void MarkAttack() => attackedInRoom = true;

    private void OnRoomEntered(int nextRoom)
    {
        if (nextRoom == room) return;
        bool passedWithoutAttacking = room >= 0 && !attackedInRoom;
        room = nextRoom;
        attackedInRoom = false;
        if (passedWithoutAttacking && !health.IsDead && health.currentHP > 0f)
            RestoreHealth(health.maxHP);
    }

    private void ResetRoom()
    {
        room = -1;
        attackedInRoom = false;
    }

    internal void RecordPlayerDamage(float applied)
    {
        if (applied > 0f) uninterruptedDamage = 0f;
    }

    internal int RecordEnemyDamage(WeaponBaseSO.DamageInfo info, float applied)
    {
        if (info.sourceOwner != player || !Has(SpecialWarriorReward) || applied <= 0f) return 0;
        uninterruptedDamage += applied;
        int rewards = Mathf.FloorToInt(uninterruptedDamage / WarriorDamageThreshold);
        uninterruptedDamage -= rewards * WarriorDamageThreshold;
        HitLimitBonus += rewards;
        return rewards;
    }

    internal void PlayWarriorReward(int rewards)
    {
        Vector3 position = health.transform.position;
        FeedbackPlayer.Instance?.Play(PreTrainingChecklistCatalogSO.Load()?.WarriorRewardFeedback, position);
        Vector3 popupPosition = position + Vector3.up * .5f;
        var popups = FloatingTextManager.Instance;
        popups?.ShowStatus($"+{rewards * WarriorTimePerReward}s", popupPosition, WarriorRewardColor);
        popups?.ShowStatus($"피격 한도 +{rewards}회", popupPosition, WarriorRewardColor);
    }

    internal static void AdjustOutgoingDamage(ref WeaponBaseSO.DamageInfo info, bool againstShield = false)
    {
        var effects = For(info.sourceOwner as PlayerController);
        if (effects == null || info.damage <= 0f) return;
        effects.MarkAttack();
        if (info.checklistAttackKind == TrainingChecklistAttackKind.Normal && effects.Has(ForwardUnsupported))
            info.damage *= 1.1f;
        else if (info.checklistAttackKind == TrainingChecklistAttackKind.Gear && effects.Has(CrewServedFire))
            info.damage *= 1.1f;
        if (againstShield && effects.Has(ZeroingCheck)) info.damage *= 1.15f;
    }

    internal float HealingAbilityMultiplier => Has(CombatRationReady) ? 1.25f : 1f;
    internal float DashCooldownMultiplier => Has(FullPackMarch) ? .85f : 1f;

    internal void OnPlayerBrokeProp(Vector3 origin)
    {
        if (!Has(FieldForaging) || health.IsDead || health.currentHP <= 0f) return;
        bool canHeal = health.currentHP < health.maxHP;
        bool canCharge = weapons.SkillGaugeValue < weapons.SkillGaugeCapacity;
        if ((!canHeal && !canCharge) || UnityEngine.Random.value >= ForagingChance) return;

        bool heal = canHeal && (!canCharge || UnityEngine.Random.value < .5f);
        float gained;
        if (heal)
        {
            gained = RestoreHealth(health.maxHP * (ForagingHealthPercent / 100f), showPopup: false);
        }
        else
        {
            float before = weapons.SkillGaugeValue;
            weapons.RestoreChecklistSkillGauge(ForagingGaugePercent / 100f);
            gained = (weapons.SkillGaugeValue - before) * 100f / weapons.SkillGaugeCapacity;
        }
        if (gained > 0f) ChecklistForagingEffect.Play(player, origin, heal, gained);
    }

    private float RestoreHealth(float amount, bool showPopup = true)
    {
        float before = health.currentHP;
        float requested = Mathf.Min(amount, health.maxHP - before);
        if (requested <= 0f) return 0f;
        health.Heal(new WeaponBaseSO.DamageInfo { damage = requested }, showPopup);
        return health.currentHP - before;
    }
}
