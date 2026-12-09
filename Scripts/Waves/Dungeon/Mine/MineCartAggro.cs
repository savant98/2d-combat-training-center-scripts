using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 폐광 습격 적의 대상 고르기(2026-12-08 광차 P2 3단계, 설계 2.5절 — 사용자 결정 '습격대가 광차와 Player를 함께 노린다').
/// 지금 방의 전투 적마다 Interval초 간격으로 Player와 이 방의 쓸 수 있는 광차 중 하나를 고른다.
/// - 가까운 쪽을 고르되 광차를 조금 더 노린다(광차 거리 × CartBias와 Player 거리를 비교).
/// - 한 번 고르면 HoldTime초 동안 유지한다(대상이 부서지거나 사라지면 바로 다시 고른다) — 대상이 매 순간 바뀌어 적이 우왕좌왕하지 않게.
/// - 광차 = EnemyController.TargetOverride = 광차 조준점, Player = null(EnemyTargeting.TargetOf 기본값).
/// - 다른 장치(연구소 서버 방어 등)가 정한 대상은 건드리지 않는다. 이 방에 쓸 수 있는 광차가 없으면 자기가 정한 대상만 풀고 아무것도 바꾸지 않는다.
/// 거리는 Transform 위치로만 잰다(물리 질의 없음). MineCartFleet가 소유하고 Tick·Clear를 부른다.
/// </summary>
public sealed class MineCartAggro
{
    /// <summary>대상을 다시 고르는 간격(초).</summary>
    public const float Interval = .5f;
    /// <summary>고른 대상을 유지하는 시간(초).</summary>
    public const float HoldTime = 3f;
    /// <summary>광차 거리 가중치(작을수록 광차를 더 노린다).</summary>
    public const float CartBias = .8f;

    private sealed class Entry
    {
        public EnemyController enemy;
        public MineCart target;
        public float hold;
    }

    private readonly List<Entry> entries = new List<Entry>();
    private readonly List<MineCart> carts = new List<MineCart>();
    private float clock;

    /// <summary>등록된 적 수(검사용).</summary>
    public int Count => entries.Count;
    /// <summary>적이 광차를 노리도록 바꾼 횟수(검사용).</summary>
    public int CartTargetings { get; private set; }

    internal MineCartAggro() { }

    /// <summary>방 전투 적을 등록한다(이미 있으면 무시). 다음 Tick부터 대상을 고른다.</summary>
    public void Register(EnemyController enemy)
    {
        if (enemy == null) return;
        foreach (var e in entries) if (e.enemy == enemy) return;
        entries.Add(new Entry { enemy = enemy });
        clock = 0f;
    }

    /// <summary>방을 떠날 때·던전 끝: 자기가 정한 대상을 풀고 목록을 비운다.</summary>
    public void Clear()
    {
        foreach (var e in entries) Release(e);
        entries.Clear();
        carts.Clear();
        clock = 0f;
    }

    public void Tick(float dt)
    {
        if (entries.Count == 0) return;
        clock -= dt;
        if (clock > 0f) return;
        clock = Interval;
        carts.Clear();
        foreach (var cart in MineCart.Active)
            if (cart != null && cart.Usable && cart.AimPoint != null && cart.AimPoint.gameObject.activeInHierarchy) carts.Add(cart);
        var player = GameManager.Instance != null ? GameManager.Instance.Player : null;
        bool playerOk = player != null && player.isActiveAndEnabled;
        for (int i = entries.Count - 1; i >= 0; i--)
        {
            var e = entries[i];
            var enemy = e.enemy;
            if (enemy == null || !enemy.isActiveAndEnabled)
            {
                entries.RemoveAt(i);
                continue;
            }
            // 다른 장치가 정한 대상(서버 조준점 등)은 건드리지 않는다.
            if (enemy.TargetOverride != null && (e.target == null || enemy.TargetOverride != e.target.AimPoint)) continue;
            if (carts.Count == 0)
            {
                Release(e);
                continue;
            }
            e.hold -= Interval;
            bool valid = e.target == null ? playerOk : carts.Contains(e.target);
            if (!valid || e.hold <= 0f)
            {
                var pick = Pick(enemy, player, playerOk);
                if (pick != e.target || !valid) e.hold = HoldTime;
                e.target = pick;
            }
            Apply(e);
        }
    }

    // 가까운 쪽(광차는 CartBias 가중). Player가 없으면 가장 가까운 광차.
    private MineCart Pick(EnemyController enemy, PlayerController player, bool playerOk)
    {
        Vector2 at = enemy.transform.position;
        float playerDistance = playerOk ? ((Vector2)player.transform.position - at).magnitude : float.PositiveInfinity;
        MineCart best = null;
        float bestDistance = float.PositiveInfinity;
        foreach (var cart in carts)
        {
            float d = ((Vector2)cart.AimPoint.position - at).magnitude * CartBias;
            if (d >= bestDistance) continue;
            bestDistance = d;
            best = cart;
        }
        return bestDistance < playerDistance ? best : null;
    }

    private void Apply(Entry e)
    {
        var aim = e.target != null ? e.target.AimPoint : null;
        if (e.enemy.TargetOverride == aim) return;
        e.enemy.TargetOverride = aim;
        if (aim != null) CartTargetings++;
    }

    // 자기가 정한 광차 대상만 푼다(Player로 돌아간다).
    private static void Release(Entry e)
    {
        if (e.enemy != null && e.target != null && e.enemy.TargetOverride == e.target.AimPoint) e.enemy.TargetOverride = null;
        e.target = null;
        e.hold = 0f;
    }
}
