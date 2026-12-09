using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

// 폐광(Mine 테마) 템플릿 규칙 — 2026-12-09 P4(구 로비 폐광 운송 훈련 — 사용자 보고 '도착한 곳이 새 던전이 아님·템플릿이 Tool에 없음'으로 폐광 템플릿을 만들며 추가).
// 테마 폴더 'Mine'(Assets/Data/Dungeon/Templates/Mine)의 템플릿에 더하는 규칙(규칙 이름 'Mine …'). 레일 경로는 실행 중 레일 망과 같은 규칙으로 계산한다
// (MineRailRoutes — 화물 목표 배치도 같은 분석을 쓴다). 광차는 되돌아가지 못하므로 '들어온 광차가 어디로 나갈 수 있는지'를 템플릿마다 확인한다.
//  M1 레일 연결: 운송 방(전투 방·하역 단말기가 있는 방)은 모든 출입구에 레일 끝이 닿아야 한다(출입구 포트 1.25칸 — 아니면 이웃 방에서 들어온 광차가 나올 레일이 없다).
//     하역 단말기·목표 슬롯(도크 완충기 0번 쪽 → 1번 쪽, 0.75칸)에도 레일 끝이 닿아야 하고, 슬롯 완충기 두 쪽 모두에 끝이 있으면 도크 방향이 모호해 오류.
//     장치 없는 막다른 끝(끊긴 레일)은 대표 속도 두 가지 포물선이 같은 레일에 내려앉으면 '레일 점프'(권장 알림), 아니면 광차가 떨어져 부서지므로 오류.
//  M2 경로: 출입구로 들어온 광차는 다른 출입구(시작 방은 하역 단말기)로 나갈 수 있어야 하고(오류), 슬롯 도크에서 출발한 광차는 출입구에 닿아야 한다(오류).
//     시작 방(시작 가능 + 단말기)은 모든 출입구에서 단말기에 닿아야 한다(오류). 서로 닿지 않는 출입구 쌍은 권장 알림(화물 배치가 그 경로를 피한다 — MineCargoObjectiveSO).
//  M3 레일 위 공간: 레일 위 광차 몸(폭 MineCartWidth·높이 MineCartHeight)이 고체(지형·고체 Prop)와 겹치면 광차가 벽에 부딪혀 폭발하므로 오류.
//     탑승한 Player 머리 높이(MineRiderHeight)까지 고체가 있으면 경고. 출입구 포트 가까이(붙기 거리 + 몸 반폭 + 0.5칸)에서는 파인 칸·벽 두께 칸을 세지 않는다
//     (광차가 포트에 닿으면 방 넘기기 연출·무인 터널 이동이 넘겨받는다 — 템플릿 지도에는 파인 칸이 닫힌 고체로 들어 있다).
//  M4 레일 점 자리: 레일 점은 실내 또는 출입구 파인 칸 안이어야 한다(벽 속 레일은 보이지 않고 광차가 부딪힌다).
//  M5 분쇄기 구조(2차 재설계 R5 — 사용자 '떨어지면 페널티가 있어도 돼. 다시 올라올 수 있게만'): 분쇄기 바닥에 떨어진 Player는 튕겨 오르고(BounceHeight — 천장에서 멈춤)
//     그동안 붙기 반경이 RescueReach배가 된다. 띠의 서는 자리(몸 2칸)마다 튕겨 오르는 몸 가운데 길의 한 점에서 크레인(집·끝 도크 발 + BodyLift)이 '반경 × 배율' 안이고
//     시야(몸 1.5칸 직선)가 열렸거나, 길 옆 MineRescueDrift칸 안에 분쇄기가 아닌 서는 면(띠 윗변 이상·튕김 꼭대기 이하, 그 높이로 옆으로 지날 수 있음)이 있어야 한다(경고).
//     광차는 레일을 따라 움직여 늘 곁에 있지 않으므로 세지 않는다.
//  M6 조명(2차 재설계 R3·R5 — 기본은 어둡고 Player 주위만 밝다): 방마다 폐광 전등 MineLampMin개 이상(역마다 하나 — 꺼진 전등은 상호작용으로 켠다), 휴식 방은 처음부터 켜진 전등 1개 이상,
//     큰 방(휴식 방 제외)은 조명탄 발사대 MineLargeFlareMin개 이상(경고).
public static partial class DungeonTemplateValidation
{
    /// <summary>폐광 테마 폴더 이름(Assets/Data/Dungeon/Templates/Mine).</summary>
    public const string MineTheme = "Mine";
    /// <summary>화물 도크 Prefab(검사기가 완충기 자리를 읽는다).</summary>
    public const string MineDockPrefabPath = "Assets/Prefabs/Environment/DungeonProps/Mine/DungeonPropMineCartDock.prefab";
    /// <summary>M3: 광차 몸(폭·높이 — MineCart 모터 몸통 2.3·외형 꼭대기 약 1.94)과 탑승 Player 머리까지 높이(칸).</summary>
    public const float MineCartWidth = 2.3f, MineCartHeight = 1.9f, MineRiderHeight = 3.9f;
    const float MineSample = .25f;
    /// <summary>M5: 튕겨 오르는 동안 옆으로 옮겨 내려앉을 수 있다고 보는 거리(칸 — 튕김 체공 약 1.1초 동안 공중 이동의 보수값).</summary>
    public const float MineRescueDrift = 6f;
    /// <summary>M6: 방마다 전등 하한·큰 방 조명탄 발사대 하한.</summary>
    public const int MineLampMin = 2, MineLargeFlareMin = 1;

    static bool IsMineTheme(Options options) => options != null && options.Theme == MineTheme;
    /// <summary>분쇄기 바닥(PropMineGrinderFloor — 2차 재설계 R2): 폐광 테마에서는 늘 도는 지형으로 보고 함정 묶음·정지 규칙 대신 M5 구조 규칙으로 본다.</summary>
    static bool IsMineGrinderFloor(Placed trap) => trap?.Prefab != null && trap.Prefab.GetComponent<PropMineGrinderFloor>() != null;
    /// <summary>레일·분쇄기 바닥(폐광의 선로·바닥 — 다른 테마의 지형에 해당): Prop 수 규칙(v4-11)에서 세지 않는다.</summary>
    static bool IsMineTrackProp(Placed item) => item?.Prefab != null && (item.Prefab.GetComponent<PropMineRail>() != null || item.Prefab.GetComponent<PropMineGrinderFloor>() != null);

    /// <summary>폐광 템플릿 레일 분석(검사기·빌더 요약용 — 도크 기하는 화물 도크 Prefab에서 읽는다).</summary>
    public static MineRailRoutes AnalyzeMineRails(DungeonRoomTemplateSO template, out string error)
    {
        var dock = AssetDatabase.LoadAssetAtPath<GameObject>(MineDockPrefabPath);
        MineCargoObjectiveSO.DockGeometry(dock, out var buffer, out _);
        var offset = new Vector2(0f, (MineCargoObjectiveSO.DockHeight - DungeonObjectiveSlot.Size.y) * .5f);
        return MineRailRoutes.Analyze(template, offset, buffer, out error);
    }

    static string MineDoorLabel(MineRailRoutes routes, int socket)
    {
        var door = routes.Doors[socket];
        return $"출입구 {socket + 1}번({(door.Side == DungeonDoorSide.Left ? "왼쪽" : "오른쪽")} 바닥 {door.Port.y:0})";
    }

    static string MineCells(IEnumerable<Vector2Int> cells) => string.Join(" ", cells.Take(3).Select(c => $"({c.x}, {c.y})"));

    static string MineDoorList(MineRailRoutes routes, int mask)
    {
        var names = new List<string>();
        for (int d = 0; d < routes.Doors.Count && d < 31; d++)
            if ((mask & (1 << d)) != 0) names.Add($"{d + 1}번");
        return names.Count > 0 ? string.Join("·", names) : "없음";
    }

    static void MineRules(DungeonRoomTemplateSO template, Model model, List<CraneRoute> cranes, Sink sink)
    {
        MineRailRules(template, model, sink);
        if (model.HasRegion) MineGrinderRescueRules(model, cranes, sink);
        MineLightRules(template, model, sink);
    }

    // M1~M4 — 레일 연결·경로·공간·점 자리.
    static void MineRailRules(DungeonRoomTemplateSO template, Model model, Sink sink)
    {
        sink.Rule = "Mine 레일 연결";
        var routes = AnalyzeMineRails(template, out string error);
        if (routes == null)
        {
            sink.Firm($"레일 분석을 할 수 없습니다: {error}");
            return;
        }
        bool start = template.allowAsStart && routes.Terminals.Count > 0;
        bool fight = DungeonTemplateMeta.IsFightTemplate(template);
        bool haul = start || fight;
        if (haul && !routes.HasRails)
        {
            sink.Firm("폐광 운송 방(전투 방·하역장)에 레일이 없습니다 — 광차가 이 방을 지나갈 수 없습니다.");
            return;
        }
        if (!routes.HasRails) return;

        // M1 — 출입구·단말기·슬롯 붙음, 끊긴 레일.
        for (int d = 0; d < routes.Doors.Count; d++)
            if (!routes.Doors[d].Attached && haul)
                sink.Firm($"{MineDoorLabel(routes, d)}: 레일 끝이 출입구 바닥 가운데 ({routes.Doors[d].Port.x:0.#}, {routes.Doors[d].Port.y:0.#})에서 {MineRailDoorPort.Reach}칸 안에 없습니다 — 이웃 방에서 온 광차가 나올 레일이 없습니다.");
        for (int t = 0; t < routes.Terminals.Count; t++)
            if (!routes.Terminals[t].Attached)
                sink.Firm($"하역 단말기 {t + 1}번: 완충기 ({routes.Terminals[t].Buffer.x:0.#}, {routes.Terminals[t].Buffer.y:0.#})에서 {MineRailNetwork.StopTolerance}칸 안에 레일 막다른 끝이 없습니다.", 0, routes.Terminals[t].SpawnIndex);
        for (int k = 0; k < routes.Docks.Count; k++)
            if (!routes.Docks[k].Attached)
                sink.Firm($"광차 도크 {k + 1}번(차고): 완충기 ({routes.Docks[k].Buffer.x:0.#}, {routes.Docks[k].Buffer.y:0.#})에서 {MineRailNetwork.StopTolerance}칸 안에 레일 막다른 끝이 없습니다 — 광차를 세울 레일이 없습니다.", 0, routes.Docks[k].SpawnIndex);
        for (int k = 0; k < routes.Slots.Count; k++)
        {
            var slot = routes.Slots[k];
            if (slot.Side < 0)
            {
                sink.Firm($"목표 슬롯 {k + 1}번: 도크 완충기 자리 ({slot.Buffer0.x:0.#}, {slot.Buffer0.y:0.#}) 또는 ({slot.Buffer1.x:0.#}, {slot.Buffer1.y:0.#})에 레일 막다른 끝이 없습니다 — 화물 도크가 광차를 낼 수 없습니다.", 0, slot.SpawnIndex);
                continue;
            }
            Vector2 other = slot.Side == 0 ? slot.Buffer1 : slot.Buffer0;
            foreach (var node in routes.Nodes)
                if (node.IsDeadEnd && (node.Position - other).sqrMagnitude <= MineRailNetwork.StopTolerance * MineRailNetwork.StopTolerance)
                    sink.Firm($"목표 슬롯 {k + 1}번: 완충기 두 쪽 모두에 레일 끝이 있어 도크 방향이 모호합니다(0번 쪽이 먼저 — 반대쪽 끝은 열린 끝이 됩니다).", 0, slot.SpawnIndex);
        }
        foreach (var point in routes.Contested)
            sink.Warn($"레일 끝 ({point.x:0.#}, {point.y:0.#})이 장치 둘 이상의 붙기 거리 안에 있습니다(실행 순서에 따라 붙는 장치가 달라질 수 있음).");
        foreach (var jump in routes.Jumps)
        {
            if (jump.Lands) sink.Advice($"끊긴 레일 점프: ({jump.From.x:0.#}, {jump.From.y:0.#})에서 튀어 나가 ({jump.To.x:0.#}, {jump.To.y:0.#}) 레일에 내려앉습니다(대표 속도 {string.Join("·", MineRailRoutes.FlightSpeeds)}칸/초).");
            else sink.Firm($"끊긴 레일·급한 꺾임 ({jump.From.x:0.#}, {jump.From.y:0.#}): 광차가 튀어 나가 내려앉을 레일이 없습니다(대표 속도마다 결과가 다르거나 떨어짐) — 장치를 붙이거나 레일을 잇고, 이음은 {Mathf.Acos(MineRailNetwork.MinTurnDot) * Mathf.Rad2Deg:0}° 미만으로 꺾으세요.");
        }

        // M2 — 경로.
        sink.Rule = "Mine 경로";
        int attached = 0;
        for (int d = 0; d < routes.Doors.Count; d++) if (routes.Doors[d].Attached) attached |= 1 << d;
        var missing = new List<string>();
        for (int d = 0; d < routes.Doors.Count; d++)
        {
            var door = routes.Doors[d];
            if (!door.Attached) continue;
            int exits = door.Reach.Doors & ~(1 << d);
            if (start)
            {
                if (!door.Reach.AnyTerminal) sink.Firm($"{MineDoorLabel(routes, d)}: 이 출입구로 들어온 광차가 하역 단말기에 닿지 못합니다(시작 방 = 하역장).");
            }
            else if (exits == 0 && haul)
                sink.Firm($"{MineDoorLabel(routes, d)}: 이 출입구로 들어온 광차가 나갈 출입구가 없습니다(되돌아가지 못함 — 갈래 방향·꺾임을 확인).");
            for (int e = 0; e < routes.Doors.Count; e++)
                if (e != d && (attached & (1 << e)) != 0 && (exits & (1 << e)) == 0) missing.Add($"{d + 1}→{e + 1}");
        }
        if (missing.Count > 0 && haul && !start)
            sink.Advice($"직통으로 이어지지 않는 출입구 쌍(들어옴→나감): {string.Join(", ", missing)} — 화물 배치는 이 경로가 필요한 도크를 피하거나 입환(막다른 정차 자리에서 되돌아 나옴)으로 본다.");
        int covered = 0;
        for (int k = 0; k < routes.Slots.Count; k++)
        {
            var slot = routes.Slots[k];
            if (slot.Side < 0) continue;
            covered |= slot.Reach.Doors;
            if (slot.Reach.Doors == 0 && !slot.Reach.AnyTerminal)
                sink.Firm($"목표 슬롯 {k + 1}번: 도크에서 출발한 광차가 출입구에 닿지 못합니다({(slot.Side == 0 ? "오른쪽" : "왼쪽")}으로 출발 — 갈래 방향을 확인).", 0, slot.SpawnIndex);
        }
        // 차고 도크(템플릿에 직접 놓은 광차 도크): 다시 세운 광차가 화물을 가지러 나가야 하므로 출입구에 닿아야 한다.
        for (int k = 0; k < routes.Docks.Count; k++)
        {
            var garage = routes.Docks[k];
            if (garage.Attached && garage.Reach.Doors == 0)
                sink.Firm($"광차 도크 {k + 1}번(차고): 도크에서 출발한 광차가 출입구에 닿지 못합니다({(garage.Direction > 0 ? "오른쪽" : "왼쪽")}으로 출발 — 갈래 방향을 확인).", 0, garage.SpawnIndex);
        }
        if (fight && routes.Slots.Count > 0 && (attached & ~covered) != 0)
            sink.Advice($"어느 도크에서도 바로 닿지 않는 출입구: {MineDoorList(routes, attached & ~covered)} — 이 출입구 쪽에 시작 방이 놓이면 이 방은 화물 도크 후보에서 빠질 수 있습니다(반대 방향 도크 슬롯 권장).");
        if (start && routes.Terminals.Count == 0) sink.Complete("하역장(시작 방)에 하역 단말기가 없습니다.");

        // M3·M4 — 레일 위 공간과 점 자리.
        sink.Rule = "Mine 레일 공간";
        // 출입구 띠: 문 구멍과 그 바깥 3칸(문 높이 + 탑승자 머리 줄). 포트로 나가는 광차·탑승자가 지나는 자리로, 실행 때는 옆 방 출입구가 뚫려 있다.
        // L·ㄱ자 방의 안쪽 모서리 출입구는 바깥이 실내 상자 안이라 상자 기준만으로는 벽으로 잘못 잡혀 문 방향으로 띠를 만든다.
        var doorCells = new HashSet<Vector2Int>();
        var doorBandCells = new HashSet<Vector2Int>();
        int bandRows = Mathf.CeilToInt(MineRiderHeight);
        foreach (var door in model.Doors)
        {
            var carve = door.carve;
            for (int x = carve.xMin; x < carve.xMax; x++)
                for (int y = carve.yMin; y < carve.yMax; y++) doorCells.Add(new Vector2Int(x, y));
            int xFrom = carve.xMin, xTo = carve.xMax;
            if (door.side == DungeonDoorSide.Left) xFrom -= 3;
            else if (door.side == DungeonDoorSide.Right) xTo += 3;
            for (int x = xFrom; x < xTo; x++)
                for (int y = carve.yMin; y < carve.yMin + bandRows; y++) doorBandCells.Add(new Vector2Int(x, y));
        }
        float doorBand = MineRailDoorPort.Reach + MineCartWidth * .5f + .5f;
        bool NearDoor(Vector2 p)
        {
            foreach (var door in routes.Doors)
                if ((p - door.Port).sqrMagnitude <= doorBand * doorBand) return true;
            return false;
        }
        bool WallBand(Vector2Int c) => doorBandCells.Contains(c) || (model.HasRegion && (c.x < model.InteriorBox.xMin || c.x >= model.InteriorBox.xMax));
        foreach (var track in routes.Tracks)
        {
            var bodyHits = new HashSet<Vector2Int>();
            var headHits = new HashSet<Vector2Int>();
            var outside = new HashSet<Vector2Int>();
            for (float s = 0f; s <= track.Length + 1e-3f; s += MineSample)
            {
                var p = track.PointAt(Mathf.Min(s, track.Length));
                var at = new Vector2Int(Mathf.FloorToInt(p.x), Mathf.FloorToInt(p.y + .01f));
                if (model.HasRegion && !model.Interior.Contains(at) && !doorCells.Contains(at)) outside.Add(at);
                int x0 = Mathf.FloorToInt(p.x - MineCartWidth * .5f + .05f), x1 = Mathf.FloorToInt(p.x + MineCartWidth * .5f - .05f);
                int y0 = Mathf.FloorToInt(p.y + .05f);
                int yBody = Mathf.FloorToInt(p.y + MineCartHeight - .05f), yHead = Mathf.FloorToInt(p.y + MineRiderHeight - .05f);
                bool nearDoor = NearDoor(p);
                for (int x = x0; x <= x1; x++)
                    for (int y = y0; y <= yHead; y++)
                    {
                        var c = new Vector2Int(x, y);
                        if (!model.Blocked(c) || (nearDoor && WallBand(c))) continue;
                        if (y <= yBody) bodyHits.Add(c);
                        else headHits.Add(c);
                    }
            }
            string label = $"레일(맵 층 #{track.SpawnIndex + 1}, 시작 ({track.Points[0].x:0.#}, {track.Points[0].y:0.#}))";
            if (bodyHits.Count > 0) sink.Firm($"{label}: 광차 몸(폭 {MineCartWidth}·높이 {MineCartHeight})이 고체 {bodyHits.Count}칸과 겹칩니다(예 {MineCells(bodyHits)}) — 광차가 벽에 부딪혀 폭발합니다.", 0, track.SpawnIndex, bodyHits.First(), bodyHits);
            if (headHits.Count > 0) sink.Warn($"{label}: 탑승한 Player 머리 높이({MineRiderHeight}칸)까지 고체 {headHits.Count}칸이 있습니다(예 {MineCells(headHits)} — 탑승 중 머리가 닿음).", 0, track.SpawnIndex, headHits.First(), headHits);
            if (outside.Count > 0) sink.Firm($"{label}: 레일이 실내·출입구 밖(벽 속) {outside.Count}칸을 지납니다(예 {MineCells(outside)}).", 0, track.SpawnIndex, outside.First(), outside);
        }
    }

    // M5 — 분쇄기 구조: 튕겨 오른 자리에서 크레인(붙기 반경 × 구조 배율)·옆 서는 면 중 하나에 닿는지.
    static void MineGrinderRescueRules(Model model, List<CraneRoute> cranes, Sink sink)
    {
        sink.Rule = "Mine 분쇄기 구조";
        var grinders = model.Items.Where(IsMineGrinderFloor).ToList();
        if (grinders.Count == 0) return;
        var band = new HashSet<Vector2Int>();
        foreach (var grinder in grinders) band.UnionWith(CellsOf(grinder.Area));
        var cache = new Dictionary<(int, int, int, int), bool>();
        const float half = CraneBodySize * .5f - .05f;
        bool BoxClear(Vector2 center)
        {
            for (int cx = Mathf.FloorToInt(center.x - half); cx <= Mathf.FloorToInt(center.x + half); cx++)
                for (int cy = Mathf.FloorToInt(center.y - half); cy <= Mathf.FloorToInt(center.y + half); cy++)
                    if (model.Blocked(new Vector2Int(cx, cy))) return false;
            return true;
        }
        // 분쇄기가 아닌 서는 면: 몸 2×2가 비고, 받침이 고체·통과 발판이며, 몸이 띠 칸과 겹치지 않는다.
        bool Ledge(int x, int y)
            => Fits(model, x, y) && Grounded(model, x, y) && !band.Contains(new Vector2Int(x, y)) && !band.Contains(new Vector2Int(x + 1, y));
        foreach (var grinder in grinders)
        {
            var part = grinder.Prefab.GetComponent<PropMineGrinderFloor>();
            float bounce = part.BounceHeight, scale = part.RescueReach;
            int top = grinder.Area.yMax;
            var failed = new List<int>();
            for (int x = grinder.Area.xMin; x <= grinder.Area.xMax - 2; x++)
            {
                // 튕겨 오르는 몸 가운데 길: 띠 윗변에 선 발 + BodyLift에서 위로 bounce칸(몸 상자가 고체에 닿으면 거기서 멈춤).
                var start = new Vector2(x + 1f, top + DungeonCranePaths.BodyLift);
                float rise = 0f;
                if (BoxClear(start))
                    for (float h = .25f; h <= bounce + 1e-3f && BoxClear(start + Vector2.up * h); h += .25f) rise = h;
                bool rescued = false;
                foreach (var crane in cranes)
                {
                    for (int dock = 0; dock < (crane.Path && crane.Corners.Count >= 2 ? 2 : 1) && !rescued; dock++)
                    {
                        var target = (dock == 0 ? crane.Board : crane.Corners[crane.Corners.Count - 1]) + Vector2.up * DungeonCranePaths.BodyLift;
                        float reach = crane.Radius * scale;
                        var nearest = start + Vector2.up * Mathf.Clamp(target.y - start.y, 0f, rise);
                        if (Vector2.Distance(nearest, target) > reach + 1e-4f) continue;
                        // 가까운 점부터 시야를 본다(0.5칸 간격 + 가장 가까운 점).
                        var samples = new List<Vector2> { nearest };
                        for (float h = 0f; h <= rise + 1e-3f; h += .5f) samples.Add(start + Vector2.up * h);
                        foreach (var p in samples.OrderBy(q => (q - target).sqrMagnitude))
                        {
                            if (Vector2.Distance(p, target) > reach + 1e-4f) break;
                            if (BodyLineClear(model, p, target, cache)) { rescued = true; break; }
                        }
                    }
                    if (rescued) break;
                }
                // 옆 서는 면: 띠 윗변 ~ 튕김 꼭대기 높이에서 옆으로 MineRescueDrift칸 안, 그 높이로 몸이 지나갈 수 있다.
                int drift = Mathf.FloorToInt(MineRescueDrift);
                for (int y = top; y <= top + Mathf.FloorToInt(rise) && !rescued; y++)
                    for (int dx = -drift; dx <= drift && !rescued; dx++)
                    {
                        int lx = x + dx;
                        if (!Ledge(lx, y)) continue;
                        bool open = true;
                        for (int i = Mathf.Min(x, lx); i <= Mathf.Max(x, lx) && open; i++) open = Fits(model, i, y);
                        rescued = open;
                    }
                if (!rescued) failed.Add(x);
            }
            if (failed.Count == 0) continue;
            var runs = new List<(int a, int b)>();
            foreach (int x in failed)
            {
                if (runs.Count > 0 && runs[runs.Count - 1].b == x - 1) runs[runs.Count - 1] = (runs[runs.Count - 1].a, x);
                else runs.Add((x, x));
            }
            var cells = failed.SelectMany(x => new[] { new Vector2Int(x, top - 1), new Vector2Int(x + 1, top - 1) }).ToList();
            sink.Warn($"{grinder.Label}: 떨어져 튕겨 오른 Player가 닿을 구조 수단이 없는 자리 x {string.Join(", ", runs.Select(r => r.a == r.b ? $"{r.a}" : $"{r.a}~{r.b + 1}"))} "
                + $"(튕김 {bounce:0.#}칸·붙기 반경 × {scale:0.#} 안 크레인 없음 — 옆 {MineRescueDrift:0}칸 안 서는 면도 없음) — 구조 고정 크레인을 더하거나 역(발판 섬)을 넓히세요.",
                0, grinder.Index, cells[0], cells);
        }
    }

    // M6 — 조명: 방마다 전등 하한, 휴식 방 켜진 전등, 큰 방 조명탄 발사대.
    static void MineLightRules(DungeonRoomTemplateSO template, Model model, Sink sink)
    {
        sink.Rule = "Mine 조명";
        var lamps = model.Items.Where(i => i.Prefab != null && i.Prefab.GetComponent<PropMineLamp>() != null).ToList();
        int flares = model.Items.Count(i => i.Prefab != null && i.Prefab.GetComponent<PropMineFlareBeacon>() != null);
        bool rest = template.HasTag(DungeonRoomTags.Rest);
        if (lamps.Count < MineLampMin)
            sink.Warn($"폐광 전등이 {lamps.Count}개입니다 — 기본이 어두운 갱도라 역(발판 섬)마다 하나씩, 방마다 {MineLampMin}개 이상 두세요.");
        if (rest && !lamps.Any(l => SettingOr(l.Spawn, PropMineLamp.LitKey, 0f) >= .5f))
            sink.Warn($"휴식 방에 처음부터 켜진 전등({PropMineLamp.LitKey})이 없습니다 — 안전 지대는 들어설 때부터 밝게 둡니다.");
        if (template.sizeClass == DungeonRoomSize.Large && !rest && flares < MineLargeFlareMin)
            sink.Warn($"큰 방인데 조명탄 발사대가 {flares}개입니다 — 넓은 갱도는 조명탄 발사대를 {MineLargeFlareMin}개 이상 둡니다.");
    }
}
