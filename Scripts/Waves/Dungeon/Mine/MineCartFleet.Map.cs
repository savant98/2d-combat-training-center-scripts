using UnityEngine;

/// <summary>
/// 폐광 3차 G7c: 지도 원본이 읽는 광차 기록 쪽(MineCartFleet partial).
/// - <see cref="MapVersion"/>: 지도에 보이는 상태(기록마다 자리·방·정박·달림·탑승·화물·운송 완료)와 조립 단계가 바뀔 때 +1.
///   기록은 <see cref="PollMap"/>(던전 TickMine 끝)이 직전 값과 비교하고, 조립 단계는 SummonStageChanged가 바로 올린다. 방 안 좌표는 넣지 않는다.
/// - <see cref="SiteStateFor"/>: 소환 지점 배지 상태(HUD LoopInfoFor와 같은 우선순위 — 운송 완료 > 광차 있음 > 조립 중 > 파손 > 휴면).
/// - 보관 광차의 지도 자리(Record.LastLocal·LastFacing)는 방을 떠날 때·무인 포트 이동 때 적는다(NoteMapPoint). 할당 없음.
/// </summary>
public sealed partial class MineCartFleet
{
    private readonly System.Collections.Generic.List<int> mapCodes = new System.Collections.Generic.List<int>();

    /// <summary>지도에 보이는 광차·소환 상태가 바뀔 때마다 1씩 는다.</summary>
    public int MapVersion { get; private set; }

    private void TouchMap() => MapVersion++;

    /// <summary>기록마다 지도 상태를 직전과 비교해 하나라도 바뀌었으면 MapVersion을 올린다(기록 수가 바뀌어도). 프레임마다 불러도 할당 없음.</summary>
    public void PollMap()
    {
        bool changed = false;
        if (mapCodes.Count > records.Count)
        {
            mapCodes.RemoveRange(records.Count, mapCodes.Count - records.Count);
            changed = true;
        }
        for (int i = 0; i < records.Count; i++)
        {
            int code = MapCode(records[i]);
            if (i >= mapCodes.Count) { mapCodes.Add(code); changed = true; }
            else if (mapCodes[i] != code) { mapCodes[i] = code; changed = true; }
        }
        if (changed) TouchMap();
    }

    /// <summary>
    /// 소환 지점(진행 번호 index) 배지 상태: 운송 완료 = Finished, 광차가 제자리 정박(보관 포함) = Docked, 그 밖에 나가 있음 = Out,
    /// 조립 중 = Assembling, 파손 = Wrecked, 기록 없음·운송 전에 거둠(D73) = Ready(휴면).
    /// </summary>
    public DungeonMineSiteState SiteStateFor(int index)
    {
        if (index < 0) return DungeonMineSiteState.Unknown;
        Record record = null;
        foreach (var candidate in records)
            if (candidate.HomeSlot >= 0 && candidate.ObjectiveIndex == index) { record = candidate; break; }
        if (record != null && record.Delivered) return DungeonMineSiteState.Finished;
        if (record != null && (record.Where == Place.Live || record.Where == Place.Stored))
            return AtHome(record) ? DungeonMineSiteState.Docked : DungeonMineSiteState.Out;
        if (assemblingAt.ContainsKey(index)) return DungeonMineSiteState.Assembling;
        if (record != null && record.Where == Place.Destroyed) return DungeonMineSiteState.Wrecked;
        return DungeonMineSiteState.Ready;
    }

    /// <summary>광차가 소환 방 자기 도크에 정박해 있는지(살아 있으면 광차 상태, 보관 중이면 기록 상태 — 지도는 이 광차 표식을 숨기고 배지 '대기'로 보인다, D35).</summary>
    public static bool AtHome(Record record)
    {
        if (record == null || record.Room != record.HomeRoom) return false;
        if (record.Where == Place.Live) return record.Alive && record.Cart.Mode == MineCart.State.Docked;
        return record.Where == Place.Stored && record.Mode == MineCart.State.Docked;
    }

    /// <summary>살아 있거나 보관 중인 광차 중 화물을 실은(운송 전) 수 — 경유지 남은 운송 수 계산용.</summary>
    public int LoadedOut
    {
        get
        {
            int n = 0;
            foreach (var record in records)
            {
                if (record.Delivered) continue;
                if (record.Where == Place.Live ? record.Alive && record.Cart.HasCargo : record.Where == Place.Stored && record.Cargo) n++;
            }
            return n;
        }
    }

    // 방을 떠나 보관하거나 무인으로 포트를 지날 때: 지도 자리(광차 기준점 − 방 원점)와 진행 방향을 적는다.
    private void NoteMapPoint(Record record, MineCart cart)
    {
        if (record == null || cart == null) return;
        record.LastLocal = cart.MapPoint - (Vector2)host.MineOrigin;
        record.LastFacing = cart.TravelSign >= 0 ? 1 : -1;
    }

    // 지도 상태 부호: 방(+1) · 표식 상태(0 없음, 1 탑승, 2 제자리 정박, 3 정지, 4 달림, 5 터널 대기) · 자리(Place) · 화물 · 운송 완료.
    private static int MapCode(Record r)
    {
        int state = 0, cargo = 0;
        if (r.Where == Place.Live)
        {
            if (r.Alive)
            {
                var cart = r.Cart;
                state = r.Ride != null && r.Ride.IsRiding ? 1
                    : AtHome(r) ? 2
                    : cart.Mode == MineCart.State.Running || cart.Mode == MineCart.State.Transit || cart.Mode == MineCart.State.Airborne ? 4 : 3;
                cargo = cart.HasCargo ? 1 : 0;
            }
        }
        else if (r.Where == Place.Stored)
        {
            state = r.Socket >= 0 ? 5 : AtHome(r) ? 2 : Mathf.Abs(r.Speed) > .01f ? 4 : 3;
            cargo = r.Cargo ? 1 : 0;
        }
        int code = (r.Room + 1) & 0xFFFF;
        code = code * 8 + state;
        code = code * 4 + (int)r.Where;
        code = code * 2 + cargo;
        return code * 2 + (r.Delivered ? 1 : 0);
    }
}
