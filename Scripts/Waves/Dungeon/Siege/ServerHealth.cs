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
    /// <summary>
    /// 환경 함정(가시·톱날·피스톤·증기·낙석·분쇄 구덩이·환경 레이저)이 주는 피해 배율(2026-12-08 광차 P2 3단계).
    /// 0이면 함정 피해를 받지 않는다(서버 코어 — 기존 그대로). 폐광 광차가 세울 때 넣는다(WaveTrapDamage.TargetOf가 0보다 큰 것만 대상으로 본다).
    /// </summary>
    public float TrapDamageScale { get; set; }

    public override void TakeDamage(DamageInfo damageInfo, Vector3 hitPosition)
    {
        if (IsInvincible || Sink == null || !float.IsFinite(damageInfo.damage) || damageInfo.damage <= 0f) return;
        Hits++;
        Sink.ApplyServerDamage(damageInfo.damage, hitPosition);
    }

    /// <summary>몸통·근접 접촉·함정 피해(같은 source는 ContactInterval마다 한 번). 실제로 피해를 넘겼으면 true.</summary>
    public bool TakeContactDamage(Object source, DamageInfo damageInfo, Vector3 hitPosition)
    {
        int key = source != null ? source.GetInstanceID() : 0;
        float now = Time.time;
        if (contactTimes.TryGetValue(key, out float last) && now - last < ContactInterval) return false;
        contactTimes[key] = now;
        int before = Hits;
        TakeDamage(damageInfo, hitPosition);
        return Hits != before;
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

/// <summary>적 공격이 피해를 줄 수 있는 대상(Player 또는 ServerHealth — 서버 코어·폐광 광차). 탄·레이저·접촉·패턴 판정이 같이 쓴다.</summary>
public static class EnemyAttackTargets
{
    public static bool Accepts(HealthBase health) => health is PlayerHealth || health is ServerHealth;

    /// <summary>공격 질의에 걸린 Collider의 피해 대상(받지 않는 대상이면 null). 펜서 3종의 칼날·바람·충격파 판정이 쓴다.</summary>
    public static HealthBase Of(Collider2D hit)
    {
        var health = hit != null ? hit.GetComponentInParent<HealthBase>() : null;
        return health != null && Accepts(health) ? health : null;
    }

    /// <summary>
    /// 패턴 공격 피해를 요청한다. Player는 기존 접촉 피해 경로(무적·반격 규칙 그대로),
    /// ServerHealth(서버 코어·광차)는 같은 적 기준 ServerHealth.ContactInterval마다 한 번 받는다.
    /// </summary>
    public static void Strike(EnemyController controller, HealthBase health, float damage)
    {
        if (controller == null) return;
        if (health is PlayerHealth player) controller.RequestTouchDamage(player, damage, false);
        else if (health is ServerHealth server) controller.RequestTouchDamage(server, damage, false);
    }
}
