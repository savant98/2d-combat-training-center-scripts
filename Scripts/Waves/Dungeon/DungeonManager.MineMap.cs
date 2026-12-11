using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 폐광 3차 G7c: 폐광 지도 원본(<see cref="IDungeonMineMapSource"/> — 선택 인터페이스, 큰 지도·미니맵이 'is'로 찾아 구독한다).
/// - 층 시작(BeginMineMap — BeginLoop 바로 뒤, objectives.Begin 전): 운송 목표 슬롯(소환·경유지)과 하역 단말기·호퍼 Prop으로 지점 표를 만든다
///   (<see cref="MineMapSites"/> — X8). 소환 번호 = 목표 진행 번호(= 광차 번호 = HUD 광차 줄), 경유지·하역장은 (방, Prop·슬롯) 순서로 0부터.
///   운송 목표의 revealSitesOnMap이 켜져 있으면 지점이 있는 방을 '알게 된 방'으로 둔다(층 목표 next.objective로 판정 — X23).
/// - BuildDetails가 지점 Prop·슬롯을 폐광 배지 점(MineSummon·MineWaypoint·MineUnload)으로 낸다(TryMineSitePoint — 일반 시설·목표 점으로 새지 않게).
/// - 버전(PollMineMap — TickMine 끝): 광차 기록의 지도 상태(MineCartFleet.PollMap)·하역 수가 바뀐 프레임에 한 번 MineMapChanged.
///   방 안 좌표는 버전에 넣지 않는다(미니맵이 프레임마다 TryGetMapCart로 읽는다). 읽기는 모두 할당 없음.
/// </summary>
public sealed partial class DungeonManager : IDungeonMineMapSource
{
    private struct MineMapSite
    {
        public DungeonDetailMarkerKind kind;
        public int number, room, prop, slot;
        public Vector2 local;
    }

    private readonly List<MineMapSite> mineSites = new List<MineMapSite>();
    private int mineMapFleetVersion, mineMapDone;

    /// <summary>지금 층에 폐광 지도 지점(소환·경유지·하역장)이 있는지.</summary>
    public bool HasMineMap => floor != null && mineSites.Count > 0;
    /// <summary>지도에 그릴 수 있는 광차 기록 수(TryGetMapCart 범위).</summary>
    public int MapCartCount => HasMineMap && mineFleet != null ? mineFleet.Records.Count : 0;
    public int MineMapVersion { get; private set; }
    public event Action MineMapChanged;

    /// <summary>검사용: 지점 표의 종류별 수.</summary>
    public int MineSiteCount(DungeonDetailMarkerKind kind)
    {
        int n = 0;
        foreach (var site in mineSites) if (site.kind == kind) n++;
        return n;
    }

    /// <summary>검사용: kind 종류 number번 지점의 방(없으면 −1).</summary>
    public int MineSiteRoom(DungeonDetailMarkerKind kind, int number)
    {
        foreach (var site in mineSites) if (site.kind == kind && site.number == number) return site.room;
        return -1;
    }

    // BeginFloor(BeginLoop 바로 뒤): 지점 표를 만들고, 켜져 있으면 지점 방을 '알게 된 방'으로 둔다.
    private void BeginMineMap(DungeonFloor next)
    {
        mineSites.Clear();
        mineMapFleetVersion = mineFleet != null ? mineFleet.MapVersion : 0;
        mineMapDone = 0;
        if (next != null && next.rooms != null)
        {
            var cache = new Dictionary<GameObject, int>();
            int waypoints = 0, unloads = 0;
            for (int i = 0; i < next.rooms.Length; i++)
            {
                var room = next.rooms[i];
                if (room == null) continue;
                if (room.props != null)
                    for (int k = 0; k < room.props.Length; k++)
                    {
                        var info = room.props[k];
                        int kind = info != null ? MineMapSites.KindOf(info.prefab, info, cache) : -1;
                        if (kind == (int)DungeonDetailMarkerKind.MineUnload) AddMineSite(DungeonDetailMarkerKind.MineUnload, unloads++, i, k, -1, info.spawnPosition);
                        else if (kind == (int)DungeonDetailMarkerKind.MineWaypoint) AddMineSite(DungeonDetailMarkerKind.MineWaypoint, waypoints++, i, k, -1, info.spawnPosition);
                    }
                if (next.objective == null || room.objectives == null) continue;
                foreach (var slot in room.objectives)
                {
                    if (slot == null || !slot.Assigned || slot.info == null) continue;
                    int kind = MineMapSites.KindOfSlot(next.objective, slot.index);
                    if (kind == (int)DungeonDetailMarkerKind.MineSummon) AddMineSite(DungeonDetailMarkerKind.MineSummon, slot.index, i, -1, slot.slot, slot.info.spawnPosition);
                    else if (kind == (int)DungeonDetailMarkerKind.MineWaypoint) AddMineSite(DungeonDetailMarkerKind.MineWaypoint, waypoints++, i, -1, slot.slot, slot.info.spawnPosition);
                }
            }
            if (next.objective is MineHaulObjectiveSO haul && haul.revealSitesOnMap)
                foreach (var site in mineSites)
                    if (site.room >= 0 && site.room < states.Length) states[site.room].discovered = true;
        }
        TouchMineMap();
    }

    private void AddMineSite(DungeonDetailMarkerKind kind, int number, int room, int prop, int slot, Vector2 local)
    {
        mineSites.Add(new MineMapSite { kind = kind, number = number, room = room, prop = prop, slot = slot, local = local });
    }

    // BuildDetails: 지점 Prop(prop ≥ 0)·목표 슬롯(slot ≥ 0)이면 폐광 배지 점을 낸다(index = 지점 번호, toRoom = Prop 번호 또는 −1).
    private bool TryMineSitePoint(int room, int prop, int slot, out DungeonRoomDetailPoint point)
    {
        for (int i = 0; i < mineSites.Count; i++)
        {
            var site = mineSites[i];
            if (site.room != room || site.prop != prop || site.slot != slot) continue;
            point = new DungeonRoomDetailPoint { local = site.local, kind = site.kind, index = site.number, toRoom = prop };
            return true;
        }
        point = default;
        return false;
    }

    // TickMine 끝: 기록 지도 상태·하역 수를 직전과 비교해 바뀐 프레임에 한 번 알린다.
    private void PollMineMap()
    {
        if (!HasMineMap) return;
        mineFleet?.PollMap();
        int version = mineFleet != null ? mineFleet.MapVersion : 0;
        int done = objectives.Done;
        if (version == mineMapFleetVersion && done == mineMapDone) return;
        mineMapFleetVersion = version;
        mineMapDone = done;
        TouchMineMap();
    }

    private void TouchMineMap()
    {
        MineMapVersion++;
        Raise(MineMapChanged);
    }

    /// <summary>
    /// 지점 배지 상태(3.10): 소환 = 기록 상태(MineCartFleet.SiteStateFor), 경유지 = 남은 운송(총 − 하역 − 실은 채 나가 있는 광차, 0이면 Finished),
    /// 하역장 = 하역 수(모두 하역하면 Finished). 지점이 없으면 기본값(Unknown).
    /// </summary>
    public DungeonMineSiteInfo SiteInfo(DungeonDetailMarkerKind kind, int index)
    {
        if (!HasMineMap || index < 0) return default;
        int total = objectives.Total, done = objectives.Done;
        switch (kind)
        {
            case DungeonDetailMarkerKind.MineSummon:
                return new DungeonMineSiteInfo(mineFleet != null ? mineFleet.SiteStateFor(index) : DungeonMineSiteState.Ready, 0, 0);
            case DungeonDetailMarkerKind.MineWaypoint:
            {
                int remaining = Mathf.Max(0, total - done - (mineFleet != null ? mineFleet.LoadedOut : 0));
                return new DungeonMineSiteInfo(remaining > 0 ? DungeonMineSiteState.Ready : DungeonMineSiteState.Finished, remaining, total);
            }
            case DungeonDetailMarkerKind.MineUnload:
                return new DungeonMineSiteInfo(total > 0 && done >= total ? DungeonMineSiteState.Finished : DungeonMineSiteState.Ready, done, total);
        }
        return default;
    }

    /// <summary>
    /// index번 광차 기록의 지도 표식(3.10): 살아 있음 = 광차 기준점(MapPoint − 방 원점)·탑승/달림/정지, 보관 = 도착 출입구 자리(터널 대기) 또는 떠날 때 자리.
    /// 제자리 정박(소환 배지 '대기'가 대신 — D35)·파손·퇴역이면 false.
    /// </summary>
    public bool TryGetMapCart(int index, out DungeonMineMapCart cart)
    {
        cart = default;
        if (!HasMineMap || mineFleet == null) return false;
        var records = mineFleet.Records;
        if (index < 0 || index >= records.Count) return false;
        var record = records[index];
        if (MineCartFleet.AtHome(record)) return false;
        int site = record.HomeSlot >= 0 ? record.ObjectiveIndex : -1;
        float health = record.MaxHealth > 0f ? Mathf.Clamp01(record.Health / record.MaxHealth) : 1f;
        switch (record.Where)
        {
            case MineCartFleet.Place.Live:
            {
                if (!record.Alive) return false;
                var live = record.Cart;
                var state = record.Ride != null && record.Ride.IsRiding ? DungeonMineMapCartState.Riding
                    : live.Mode == MineCart.State.Running || live.Mode == MineCart.State.Transit || live.Mode == MineCart.State.Airborne ? DungeonMineMapCartState.Running
                    : DungeonMineMapCartState.Idle;
                if (live.MaxHealth > 0f) health = Mathf.Clamp01(live.Health / live.MaxHealth);
                cart = new DungeonMineMapCart(site, record.Room, live.MapPoint - (Vector2)Origin(), state, live.HasCargo, health, live.TravelSign >= 0 ? 1 : -1);
                return true;
            }
            case MineCartFleet.Place.Stored:
            {
                if (record.Socket >= 0 && TryDoorLocal(record.Room, record.Socket, out var door))
                {
                    cart = new DungeonMineMapCart(site, record.Room, door, DungeonMineMapCartState.Waiting, record.Cargo, health, record.LastFacing);
                    return true;
                }
                var state = Mathf.Abs(record.Speed) > .01f ? DungeonMineMapCartState.Running : DungeonMineMapCartState.Idle;
                cart = new DungeonMineMapCart(site, record.Room, record.LastLocal, state, record.Cargo, health, record.LastFacing);
                return true;
            }
        }
        return false;
    }

    // 방 상세의 출입구(socket) 로컬 자리.
    private bool TryDoorLocal(int room, int socket, out Vector2 local)
    {
        local = default;
        if (details == null || room < 0 || room >= details.Length || details[room] == null || details[room].doors == null) return false;
        foreach (var door in details[room].doors)
            if (door.socket == socket) { local = door.local; return true; }
        return false;
    }
}
