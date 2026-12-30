using System.Collections.Generic;
using UnityEngine;

/// <summary>자율훈련장의 순번이 왔을 때만 시작하는 원형 방전. 더미의 몸통은 공격 판정에 쓰지 않는다.</summary>
public sealed class TrainingDummyShockAbility : AiAbility
{
    [SerializeField] private TrainingDummyShockVisual visual;
    private readonly List<Collider2D> contacts = new(4);
    private SelfTrainingController room;
    private TrainingDummyShockDataSO Settings => (TrainingDummyShockDataSO)data;
    private bool pulsed;

    public override bool IsBodyAttackActive => false;

    internal void Request(SelfTrainingController owner)
    {
        if (brain == null || brain.IsPaused || !IsReady() || visual == null) return;
        room = owner;
        brain.ForceNextAbility(this);
    }

    internal void Cancel()
    {
        room = null;
        StopAbility();
    }

    private bool CanContinue()
    {
        if (room != null && room.CanAttack) return true;
        Cancel();
        return false;
    }

    protected override void OnWindupStart()
    {
        if (!CanContinue()) return;
        pulsed = false;
        visual.Warn(room.ShockRadius, 0f);
        Play(Settings.charge);
    }

    protected override void OnWindup(float t)
    {
        if (!CanContinue()) return;
        visual.Warn(room.ShockRadius, Mathf.Clamp01(t / room.WarningSeconds));
        if (!pulsed && t >= room.WarningSeconds - .24f)
        {
            pulsed = true;
            Play(Settings.imminent);
        }
    }

    protected override bool CanFinishWindup(float elapsed) => elapsed >= room.WarningSeconds;

    protected override void OnExecuteStart()
    {
        if (!CanContinue()) return;
        float radius = room.ShockRadius;
        Vector2 center = visual.transform.position;
        visual.Discharge(radius, 0f);

        var player = GameManager.Instance.Player;
        if (player.AbilityManager.DashAbility.IsActive) return;
        var filter = new ContactFilter2D { useTriggers = true };
        filter.SetLayerMask(1 << LayerMask.NameToLayer("Player"));
        RaycastMotor2D.InvalidateAttackQuerySync();
        controller.Motor.OverlapAttackCircle(center, radius, filter, contacts);
        foreach (var contact in contacts)
        {
            if (contact == null || contact.GetComponentInParent<PlayerHealth>() != player.Health) continue;
            var damage = new WeaponBaseSO.DamageInfo
            {
                damage = controller.ResolveContactDamage(Settings.contactDamage),
                damageType = DamageType.Normal,
                sourceOwner = controller
            };
            player.Health.TakeTrainingShock(EnemyEliteAffix.Scaled(controller, damage), center);
            break;
        }
    }

    protected override void OnExecute(float t)
    {
        if (CanContinue()) visual.Discharge(room.ShockRadius, Mathf.Clamp01(t / data.executeTime));
    }

    protected override void OnRecoverStart() => visual.Hide();

    protected override void OnStop()
    {
        visual.Hide();
        contacts.Clear();
        room = null;
    }

    private void Play(SoundOptions sound)
    {
        if (sound?.clip != null && SoundManager.Instance != null)
            SoundManager.Instance.PlaySFX(sound, visual.transform.position);
    }
}
