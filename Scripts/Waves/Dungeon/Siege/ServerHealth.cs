using System.Collections.Generic;
using UnityEngine;
using static WeaponBaseSO;

/// <summary>서버 쉴드·본체 값을 실제로 가진 쪽(습격 진행). ServerHealth가 받은 피해를 넘긴다.</summary>
public interface IServerDamageSink
{
    /// <summary>적의 공격이 서버에 닿았다(amount는 원래 피해량, point는 맞은 자리 — 월드).</summary>
    void ApplyServerDamage(float amount, Vector3 point);
}

/// <summary>
/// 서버 코어의 피격 대상(연구소 서버 방어, 2026-11-30). Player 레이어 트리거 돔에 붙어 적의 탄·레이저·몸통 접촉이 PlayerHealth처럼 맞힌다
/// (ProjectileBase·LaserBeam·TouchDamage가 ServerHealth도 받는다). 실제 쉴드·본체는 Sink(습격 진행)가 가지므로 여기서는 값을 깎지 않는다.
/// Player 무기는 Enemy 레이어·EnemyHealth만 맞히므로 아군 피해는 없다. 몸통 접촉은 적 하나당 ContactInterval마다 한 번만 받는다
/// (Player처럼 무적 시간이 없어 매 물리 틱 피해가 쌓이지 않게).
/// </summary>
[DisallowMultipleComponent]
public sealed class ServerHealth : HealthBase
{
    /// <summary>같은 적의 몸통 접촉 피해 간격(초, 판단값).</summary>
    public const float ContactInterval = .45f;

    private readonly Dictionary<int, float> contactTimes = new Dictionary<int, float>();

    /// <summary>피해를 넘길 곳(PropServerCore가 세울 때 연결). 없으면 피해를 버린다.</summary>
    public IServerDamageSink Sink { get; set; }
    /// <summary>받은 피해 횟수(검사용).</summary>
    public int Hits { get; private set; }

    public override void TakeDamage(DamageInfo damageInfo, Vector3 hitPosition)
    {
        if (IsInvincible || Sink == null || !float.IsFinite(damageInfo.damage) || damageInfo.damage <= 0f) return;
        Hits++;
        Sink.ApplyServerDamage(damageInfo.damage, hitPosition);
    }

    /// <summary>몸통·근접 접촉 피해(같은 source는 ContactInterval마다 한 번).</summary>
    public void TakeContactDamage(Object source, DamageInfo damageInfo, Vector3 hitPosition)
    {
        int key = source != null ? source.GetInstanceID() : 0;
        float now = Time.time;
        if (contactTimes.TryGetValue(key, out float last) && now - last < ContactInterval) return;
        contactTimes[key] = now;
        TakeDamage(damageInfo, hitPosition);
    }

    /// <summary>세울 때·재사용 때 접촉 기록을 비운다.</summary>
    public void ResetContacts()
    {
        contactTimes.Clear();
        Hits = 0;
    }

    public override void Heal(DamageInfo damageInfo) { }
    protected override void Die() { }
}

/// <summary>적 공격이 피해를 줄 수 있는 대상(Player 또는 서버). 탄·레이저·접촉 판정이 같이 쓴다.</summary>
public static class EnemyAttackTargets
{
    public static bool Accepts(HealthBase health) => health is PlayerHealth || health is ServerHealth;
}
