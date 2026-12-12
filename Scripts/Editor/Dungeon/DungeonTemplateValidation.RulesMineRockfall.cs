using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

// 폐광 낙석(폐광 3차 누락 보완 A5 — PropMineRockfall, 카탈로그 위험 모양 Danger.OreDrop) 규칙 — 규칙 이름 'Mine 낙석'.
// 천장 광석 빈에서 광석 덩이 3개가 가로 ±1.4칸/초로 흩어지며 떨어진다. 덩이는 모터를 고치지 않아(R1) OneWay를 지나 고체 받침이나 폐광 레일 윗면에서 부서진다.
// 위험 칸(OreDropCells — TrapDanger가 빌더·생성 구역·T10·크레인 경로 규칙에 같이 쓴다) = 차지 칸 + 차지 열 양옆 1열씩(5열) × 빈 아래 ~ 열마다 첫 고체 칸 또는 레일 칸.
//  1. (오류) 착지면 없음 — 5열 모두 고체·레일을 만나기 전에 실내를 벗어난다.
//  2. (오류) 낙하 열에 OneWay — 차지 열(가운데 3열)의 낙하 구간에 지형 OneWay 셀·OneWay Prop 칸(덩이가 보행로를 뚫고 지나가 보인다).
//  3. (경고) 감지 구역에 닿는 길 없음 — 감지 구역(천장 아래 0.9 ~ 감지 깊이 · 폭 2.2)에 걸치는 몸이 설 자리(서는 면 위 1.5칸 몸)나 레일(탑승 몸 2.4칸)이 없다.
// 심각도는 Sink(오류 = Firm — 엄격이면 오류).
public static partial class DungeonTemplateValidation
{
    /// <summary>폐광 낙석 감지 깊이 키·기본값(PropMineRockfall.DepthKey와 같다)과 감지 구역 위 끝·반폭(칸).</summary>
    public const string OreTriggerDepthKey = "oreTriggerDepth";
    public const float OreTriggerDepthDefault = 6f, OreTriggerTop = .9f, OreTriggerHalfWidth = 1.1f;
    /// <summary>감지 판정에 쓰는 몸 높이: 선 몸 1.5칸 · 레일 탑승 몸(레일 윗면 위) 2.4칸.</summary>
    const float OreStandBody = 1.5f, OreRideBody = 2.4f;
    /// <summary>위험 열: 차지 열 양옆으로 더 보는 열 수(덩이 가로 속도 ±1.4칸/초 · 흩어짐 판단값).</summary>
    const int OreSpread = 1;

    static bool IsOreDrop(Placed item) => item?.Entry != null && item.Entry.danger == DungeonPropCatalogSO.Danger.OreDrop;

    /// <summary>템플릿 맵 층의 폐광 레일 경로가 지나는 칸(레일 윗면 선 — 0.1칸 간격 표본, offset = 방 배치 오프셋). 레일이 없으면 빈 집합.</summary>
    static HashSet<Vector2Int> MineRailCells(WaveSpawnInfo[] spawns, Vector2 offset)
    {
        var cells = new HashSet<Vector2Int>();
        if (spawns == null) return cells;
        foreach (var spawn in spawns)
        {
            if (spawn?.prefab == null || !spawn.prefab.TryGetComponent(out PropMineRail rail)) continue;
            if (!rail.TryGetPath(spawn.deviceSettings, out var local) || local == null || local.Length < 2) continue;
            for (int i = 0; i + 1 < local.Length; i++)
            {
                Vector2 a = spawn.spawnPosition + offset + local[i], b = spawn.spawnPosition + offset + local[i + 1];
                int steps = Mathf.Max(1, Mathf.CeilToInt(Vector2.Distance(a, b) / .1f));
                for (int s = 0; s <= steps; s++)
                {
                    var p = Vector2.Lerp(a, b, s / (float)steps);
                    cells.Add(new Vector2Int(Mathf.FloorToInt(p.x), Mathf.FloorToInt(p.y)));
                }
            }
        }
        return cells;
    }

    /// <summary>
    /// 폐광 낙석 위험 칸: 열 x = 차지 열 ± OreSpread마다 차지 아랫줄 바로 밑부터 아래로 내려가며 실내·비고체 칸을 더하고, 첫 고체 칸(blocked — OneWay는 받침이 아님)에서 멈추거나
    /// 레일 칸(rails)을 만나면 그 칸까지 더하고 멈춘다. 한 열이라도 고체·레일에서 멈추면 supported.
    /// </summary>
    static HashSet<Vector2Int> OreDropCells(RectInt area, Func<Vector2Int, bool> blocked, Func<Vector2Int, bool> interior, HashSet<Vector2Int> rails, out bool supported)
    {
        var cells = new HashSet<Vector2Int>();
        supported = false;
        for (int x = area.xMin - OreSpread; x < area.xMax + OreSpread; x++)
        {
            int y = area.yMin - 1;
            for (int guard = 0; guard < DropScanLimit; guard++, y--)
            {
                var c = new Vector2Int(x, y);
                if (blocked(c)) { supported = true; break; }
                if (!interior(c)) break;
                cells.Add(c);
                if (rails != null && rails.Contains(c)) { supported = true; break; }
            }
        }
        return cells;
    }

    static void OreDropRules(Model model, List<Placed> traps, HashSet<Vector2Int> rails, Sink sink)
    {
        var bins = traps.Where(IsOreDrop).ToList();
        if (bins.Count == 0 || !model.HasRegion) return;
        sink.Rule = "Mine 낙석";
        var oneWay = new HashSet<Vector2Int>(model.OneWay);
        oneWay.UnionWith(model.PropOneWay);
        foreach (var item in model.Items)
            if (item.Entry != null && item.Entry.collision == DungeonPropCatalogSO.Collision.OneWay && item.Cells != null) oneWay.UnionWith(item.Cells);
        foreach (var t in bins)
        {
            var area = t.Area;
            var drop = OreDropCells(area, model.Blocked, model.Interior.Contains, rails, out bool supported);

            // 1. 착지면 없음.
            if (!supported)
            {
                sink.Firm($"{t.Label}: 광석이 떨어지는 열(x {area.xMin - OreSpread}~{area.xMax - 1 + OreSpread}) 아래에 고체 받침도 레일도 없습니다 — 덩이가 실내 밖으로 빠집니다.",
                    0, t.Index, area.position, CellsOf(area));
                continue;
            }

            // 2. 차지 열의 낙하 구간에 OneWay.
            var through = drop.Where(c => c.x >= area.xMin && c.x < area.xMax && oneWay.Contains(c)).OrderByDescending(c => c.y).ToList();
            if (through.Count > 0)
                sink.Firm($"{t.Label}: 광석이 떨어지는 열(x {area.xMin}~{area.xMax - 1})에 OneWay 칸 ({through[0].x}, {through[0].y})이 있습니다 — 덩이는 OneWay를 지나 아래 받침·레일에서 부서집니다(R1). "
                    + "보행로·정비 발판·팔레트·파괴 격자 위에는 두지 않습니다.", 0, t.Index, through[0], through);

            // 3. 감지 구역에 닿는 길: 서는 면 위 몸(1.5칸)이나 레일 탑승 몸(2.4칸)이 감지 구역 세로 범위에 걸치는 칸이 있는지.
            float depth = Mathf.Clamp(SettingOr(t.Spawn, OreTriggerDepthKey, OreTriggerDepthDefault), 2f, 12f);
            float ceiling = area.yMax, cx = (area.xMin + area.xMax) * .5f;
            float zoneTop = ceiling - OreTriggerTop, zoneBottom = ceiling - depth;
            int left = Mathf.FloorToInt(cx - OreTriggerHalfWidth), right = Mathf.CeilToInt(cx + OreTriggerHalfWidth) - 1;
            bool reach = false;
            for (int x = left; x <= right && !reach; x++)
                for (int y = Mathf.FloorToInt(zoneTop); y >= Mathf.FloorToInt(zoneBottom - OreRideBody) && !reach; y--)
                {
                    var c = new Vector2Int(x, y);
                    if (rails != null && rails.Contains(c) && y + 1 + OreRideBody > zoneBottom && y < zoneTop) reach = true;
                    else if (model.Interior.Contains(c) && !model.Blocked(c) && model.Support(new Vector2Int(x, y - 1)) && y + OreStandBody > zoneBottom && y < zoneTop) reach = true;
                }
            if (!reach)
                sink.Warn($"{t.Label}: 감지 구역(천장 아래 {OreTriggerTop:0.#}~{depth:0.#}칸 · 폭 {OreTriggerHalfWidth * 2f:0.#}칸)에 몸이 닿는 서는 자리·레일이 없습니다 — 낙석이 발동하지 않습니다. "
                    + $"감지 깊이({OreTriggerDepthKey})를 늘리거나 레일·보행로 위로 옮기세요.", 0, t.Index, area.position, CellsOf(area));
        }
    }
}
