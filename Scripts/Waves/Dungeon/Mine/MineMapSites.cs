using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 폐광 3차 G7c: 지도 지점 분류기(설계 X8). 큰 지도·미니맵의 폐광 배지(소환·경유지·하역장)를 어떤 배치에 붙일지 정한다.
/// - 운송 목표 슬롯(<see cref="KindOfSlot"/>): 소환 = 진행 번호 &lt; 소환 수, 경유지 = 진행 번호 소환 수. 다른 목표(레버·옛 화물 목표)는 −1(기존 목표 표식 그대로).
/// - Prop(<see cref="KindOf"/>): 하역 단말기 → 하역장, 적재 호퍼 도크 → 경유지. 수동 배치 차고 도크·그 밖은 −1(기존 시설 분류로 넘어간다).
/// 물리 질의 없이 Prefab 구성만 읽는다. 같은 Prefab은 호출자가 넘긴 캐시로 한 번만 찾는다.
/// </summary>
public static class MineMapSites
{
    /// <summary>Prop Prefab의 폐광 지점 종류(DungeonDetailMarkerKind 정수). 폐광 지점이 아니면 −1.</summary>
    public static int KindOf(GameObject prefab, WaveSpawnInfo info, Dictionary<GameObject, int> cache = null)
    {
        if (prefab == null) return -1;
        if (cache != null && cache.TryGetValue(prefab, out int cached)) return cached;
        int kind = -1;
        if (prefab.GetComponentInChildren<PropMineCartTerminal>(true) != null) kind = (int)DungeonDetailMarkerKind.MineUnload;
        else
        {
            var dock = prefab.GetComponentInChildren<PropMineCartDock>(true);
            if (dock != null && dock.CurrentRole == PropMineCartDock.DockRole.Hopper) kind = (int)DungeonDetailMarkerKind.MineWaypoint;
        }
        if (cache != null) cache[prefab] = kind;
        return kind;
    }

    /// <summary>목표 슬롯(진행 번호 index)의 폐광 지점 종류. 운송 목표가 아니거나 범위 밖이면 −1.</summary>
    public static int KindOfSlot(DungeonObjectiveSO objective, int index)
    {
        if (!(objective is MineHaulObjectiveSO haul) || index < 0) return -1;
        if (haul.IsSummonIndex(index)) return (int)DungeonDetailMarkerKind.MineSummon;
        return index == haul.WaypointIndex ? (int)DungeonDetailMarkerKind.MineWaypoint : -1;
    }
}
