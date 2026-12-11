using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 잔해가 막은 연결 하나(폐광 3차 G5a). 두 방의 출입구(방 번호, 템플릿 출입구 번호 socket)를 정규화해 둔다 —
/// 방 번호가 작은 쪽이 A다(같은 방끼리면 socket이 작은 쪽). 소켓 번호는 IDungeonDetailSource.DoorState(roomId, socket)와 같다.
/// </summary>
public readonly struct MineRubbleLink : IEquatable<MineRubbleLink>
{
    public readonly int roomA, socketA, roomB, socketB;

    /// <summary>두 출입구를 받아 정규화한다(어느 쪽을 먼저 넘겨도 같은 값).</summary>
    public MineRubbleLink(int room1, int socket1, int room2, int socket2)
    {
        bool swap = room2 < room1 || (room2 == room1 && socket2 < socket1);
        roomA = swap ? room2 : room1;
        socketA = swap ? socket2 : socket1;
        roomB = swap ? room1 : room2;
        socketB = swap ? socket1 : socket2;
    }

    /// <summary>이 연결이 roomId 방에 닿는지.</summary>
    public bool Touches(int roomId) => roomA == roomId || roomB == roomId;

    /// <summary>roomId 방 쪽 출입구 번호(닿지 않으면 −1).</summary>
    public int SocketIn(int roomId) => roomA == roomId ? socketA : roomB == roomId ? socketB : -1;

    /// <summary>roomId 방의 건너편 방(닿지 않으면 −1).</summary>
    public int OtherRoom(int roomId) => roomA == roomId ? roomB : roomB == roomId ? roomA : -1;

    public bool Equals(MineRubbleLink other) => roomA == other.roomA && socketA == other.socketA && roomB == other.roomB && socketB == other.socketB;
    public override bool Equals(object obj) => obj is MineRubbleLink other && Equals(other);
    public override int GetHashCode()
    {
        unchecked
        {
            int h = roomA;
            h = h * 397 ^ socketA;
            h = h * 397 ^ roomB;
            h = h * 397 ^ socketB;
            return h;
        }
    }
    public override string ToString() => $"{roomA}:{socketA}-{roomB}:{socketB}";
}

/// <summary>
/// 폐광 루프 층의 출입구 잔해 장부(폐광 3차 G5a, 6차 D16·D66 — 체력제). 잔해 체력의 원본은 이 장부뿐이다.
/// - 링크마다 남은 체력(float)을 둔다. 방을 나갔다 와도, 반대편 방에서 봐도 같은 값이다(잔해 실물은 방을 떠날 때 풀로 돌아가므로).
/// - 층 시작(DungeonManager.BeginLoop)에 새로 만든다 — 재도전(층 재시작)하면 다시 처음 체력이다. 루프가 아닌 층은 비운 채 둔다.
/// - 금 단계 0~3 = 남은 체력 4등분(남은 비율 &gt; 75%·&gt; 50%·&gt; 25%·그 아래). 치운(남은 체력 0) 잔해도 단계 3이다.
/// - Changed는 금 단계가 바뀌거나 치워질 때만 나간다(피해마다 내지 않는다).
/// 순수 C#이다(MonoBehaviour 아님). 물리 질의·Unity 개체 참조가 없다.
/// </summary>
public sealed class MineRubbleBook
{
    /// <summary>금 단계 수(0~3).</summary>
    public const int CrackStages = 4;

    private readonly List<MineRubbleLink> links = new List<MineRubbleLink>();
    private readonly Dictionary<MineRubbleLink, float> health = new Dictionary<MineRubbleLink, float>();
    private readonly Dictionary<long, MineRubbleLink> sockets = new Dictionary<long, MineRubbleLink>();
    private int cleared;

    /// <summary>잔해 하나의 최대 체력(층 시작 때 목표 SO rubbleHealth). 비운 장부는 0.</summary>
    public float HealthMax { get; private set; }
    /// <summary>이 층의 잔해 수(치운 것 포함).</summary>
    public int Total => links.Count;
    /// <summary>치운 잔해 수.</summary>
    public int Cleared => cleared;
    /// <summary>남은 잔해 수.</summary>
    public int Remaining => links.Count - cleared;
    /// <summary>넣은 순서의 링크 목록(치운 것 포함).</summary>
    public IReadOnlyList<MineRubbleLink> Links => links;

    /// <summary>금 단계가 바뀌었거나 치워졌다(그 링크).</summary>
    public event Action<MineRubbleLink> Changed;

    /// <summary>장부를 비우고 최대 체력을 정한다(0 이하·유한하지 않으면 0 — 이후 Add가 거절한다).</summary>
    public void Reset(float healthMax)
    {
        links.Clear();
        health.Clear();
        sockets.Clear();
        cleared = 0;
        HealthMax = healthMax > 0f && !float.IsInfinity(healthMax) && !float.IsNaN(healthMax) ? healthMax : 0f;
    }

    /// <summary>잔해 하나를 최대 체력으로 넣는다. 이미 있거나 두 출입구 중 하나가 다른 잔해에 쓰였거나 최대 체력이 0이면 false.</summary>
    public bool Add(MineRubbleLink link)
    {
        if (HealthMax <= 0f || health.ContainsKey(link)) return false;
        long a = Key(link.roomA, link.socketA), b = Key(link.roomB, link.socketB);
        if (sockets.ContainsKey(a) || sockets.ContainsKey(b)) return false;
        links.Add(link);
        health[link] = HealthMax;
        sockets[a] = link;
        sockets[b] = link;
        return true;
    }

    /// <summary>이 링크가 장부에 있는지(치운 것 포함).</summary>
    public bool Contains(MineRubbleLink link) => health.ContainsKey(link);

    /// <summary>roomId 방 socket번 출입구의 잔해 링크(치운 것 포함). 없으면 false.</summary>
    public bool TryGetLink(int roomId, int socket, out MineRubbleLink link) => sockets.TryGetValue(Key(roomId, socket), out link);

    /// <summary>roomId 방 socket번 출입구에 남은(치우지 않은) 잔해가 있는지.</summary>
    public bool Blocks(int roomId, int socket) => sockets.TryGetValue(Key(roomId, socket), out var link) && health[link] > 0f;

    /// <summary>남은 체력(장부에 없으면 0, 치웠으면 0).</summary>
    public float Health(MineRubbleLink link) => health.TryGetValue(link, out float h) ? h : 0f;

    /// <summary>치웠는지(장부에 없으면 false).</summary>
    public bool IsCleared(MineRubbleLink link) => health.TryGetValue(link, out float h) && h <= 0f;

    /// <summary>링크의 금 단계 0~3(장부에 없으면 0).</summary>
    public int Stage(MineRubbleLink link) => health.TryGetValue(link, out float h) ? StageFor(h, HealthMax) : 0;

    /// <summary>금 단계 = 남은 체력 4등분: 남은 비율 &gt; .75 → 0, &gt; .5 → 1, &gt; .25 → 2, 그 아래(0 포함) → 3.</summary>
    public static int StageFor(float health, float healthMax)
    {
        if (!(healthMax > 0f) || !(health > 0f)) return CrackStages - 1;
        float ratio = health / healthMax;
        if (ratio > .75f) return 0;
        if (ratio > .5f) return 1;
        if (ratio > .25f) return 2;
        return 3;
    }

    /// <summary>
    /// 링크의 남은 체력에서 amount를 뺀다(0 아래로 내려가지 않는다). 받아들이면 true — 장부에 없거나 이미 치웠거나 amount가 0 이하·무한이면 false.
    /// justCleared = 이 피해로 남은 체력이 0이 되었는지. 금 단계가 바뀌거나 치워지면 Changed를 낸다.
    /// </summary>
    public bool TryDamage(MineRubbleLink link, float amount, out bool justCleared)
    {
        justCleared = false;
        if (!(amount > 0f) || float.IsInfinity(amount)) return false;
        if (!health.TryGetValue(link, out float before) || before <= 0f) return false;
        float after = Math.Max(0f, before - amount);
        health[link] = after;
        if (after <= 0f)
        {
            cleared++;
            justCleared = true;
        }
        if (justCleared || StageFor(after, HealthMax) != StageFor(before, HealthMax)) RaiseChanged(link);
        return true;
    }

    /// <summary>roomId 방에 닿는 잔해가 모두 치워졌는지(닿는 잔해가 없으면 true).</summary>
    public bool RoomClear(int roomId) => RemainingIn(roomId) == 0;

    /// <summary>roomId 방에 닿는 남은 잔해 수.</summary>
    public int RemainingIn(int roomId)
    {
        int count = 0;
        foreach (var link in links)
            if (link.Touches(roomId) && health[link] > 0f) count++;
        return count;
    }

    private void RaiseChanged(MineRubbleLink link)
    {
        var handler = Changed;
        if (handler == null) return;
        // 구독자 하나의 예외가 무기 피해 처리(잔해 TakeDamage)를 끊지 않게 구독자마다 잡는다.
        foreach (Action<MineRubbleLink> each in handler.GetInvocationList())
        {
            try { each(link); }
            catch (Exception e) { Debug.LogException(e); }
        }
    }

    private static long Key(int roomId, int socket) => ((long)roomId << 32) | (uint)socket;
}
