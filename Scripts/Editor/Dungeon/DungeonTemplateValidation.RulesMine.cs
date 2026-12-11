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
//     장치 없는 막다른 끝(끊긴 레일)은 빈 광차 대표 속도 두 가지(광차 규칙 — 폐광 3차 G9·X15) 포물선이 같은 레일에 내려앉으면 '빈 광차 전용 점프'
//     (운송 방 = 화물 구간에서는 경고 — 적재 광차는 느려 떨어진다, 그 밖은 권장 알림), 아니면 광차가 떨어져 부서지므로 오류.
//  M2 경로: 출입구로 들어온 광차는 다른 출입구(시작 방은 하역 단말기)로 나갈 수 있어야 하고(오류), 슬롯 도크에서 출발한 광차는 출입구에 닿아야 한다(오류).
//     시작 방(시작 가능 + 단말기)은 모든 출입구에서 단말기에 닿아야 한다(오류). 서로 닿지 않는 출입구 쌍은 권장 알림(화물 배치가 그 경로를 피한다 — MineCargoObjectiveSO).
//  M3 레일 위 공간(폐광 3차 G9 — 조합 광차): 레일을 따라 0.5칸마다 MineCartConsist.Footprint(두 차량 기울어진 상자 — 실행 중 탐침과 같은 기하, 양쪽 방향·적재)가
//     고체(지형·고체 Prop)와 겹치면 광차가 벽에 부딪혀 폭발하고, 기관차 갑판 위 탑승자 머리 띠(MineRiderHeight까지)에 고체가 있으면 머리가 닿는다.
//     몸 겹침은 오류, 머리 띠는 경고다(D59 — 폐광 3차 C 템플릿 재설계에서 몸 겹침을 오류로 올렸다). 막다른 끝(장치 정차·끊긴 끝)과
//     꺾여 붙는 합류 끝(다른 레일에 5°보다 꺾여 붙는 끝 — 몸은 받는 레일 방향으로 넘어가고 그 구간은 받는 레일 검사가 맡는다)에서는 핀이
//     끝에서 몸 앞 길이만큼 못 미친 자리까지만 센다(끝 접선으로 곧게 늘인 몸이 바닥·벽을 뚫는 거짓 겹침을 막는다). 출입구 포트 가까이(붙기 거리 + 몸 반 길이 + 0.5칸)에서는 파인 칸·벽 두께 칸을 세지 않는다
//     (광차가 포트에 닿으면 방 넘기기 연출·무인 터널 이동이 넘겨받는다 — 템플릿 지도에는 파인 칸이 닫힌 고체로 들어 있다).
//  M4 레일 점 자리: 레일 점은 실내 또는 출입구 파인 칸 안이어야 한다(벽 속 레일은 보이지 않고 광차가 부딪힌다).
//  M8 문 앞 직선(폐광 3차 G9 — D59, C 템플릿 재설계에서 오류로 올렸다): 출입구 포트에 닿는 레일은 문 중심에서 방 안쪽으로 MineDoorStraight칸 이상 수평 직선이어야 한다
//     (닫힌 문 앞 정지 4.55 + 몸 뒤 3.45 + 여유 0.5 — 문 앞 정지·통과·연결 연출이 직선을 전제로 한다). 끝이 이어진 레일로 넘어가며 잰다.
//  M10 지상 연결(폐광 3차 G9 — X24·D64, 경고): 운송 방(화물 구간)의 레일 걷는 면 중 지형·OneWay 받침에서 걸어 오를 수 있게 이어진 길이가
//     MineGroundLinkMin 이상이어야 레일 위 지상 적이 광차를 공격하러 올라올 수 있다(걷는 묶음 = MineRailPath.WalkableRuns, 받침 높이 차 MineGroundStep 안).
//  M5 분쇄기 구조(2차 재설계 R5 — 사용자 '떨어지면 페널티가 있어도 돼. 다시 올라올 수 있게만'): 분쇄기 바닥에 떨어진 Player는 튕겨 오르고(BounceHeight — 천장에서 멈춤)
//     그동안 붙기 반경이 RescueReach배가 된다. 띠의 서는 자리(몸 2칸)마다 튕겨 오르는 몸 가운데 길의 한 점에서 크레인(집·끝 도크 발 + BodyLift)이 '반경 × 배율' 안이고
//     시야(몸 1.5칸 직선)가 열렸거나, 길 옆 MineRescueDrift칸 안에 분쇄기가 아닌 서는 면(띠 윗변 이상·튕김 꼭대기 이하, 그 높이로 옆으로 지날 수 있음)이 있어야 한다(경고).
//     광차는 레일을 따라 움직여 늘 곁에 있지 않으므로 세지 않는다.
//  M6 조명(2차 재설계 R3·R5 — 기본은 어둡고 Player 주위만 밝다): 방마다 폐광 전등 MineLampMin개 이상(역마다 하나 — 꺼진 전등은 상호작용으로 켠다), 휴식 방은 처음부터 켜진 전등 1개 이상,
//     큰 방(휴식 방 제외)은 조명탄 발사대 MineLargeFlareMin개 이상(경고).
//  M7 레일 경사·곡선(2026-12-10 — 레일 윗면 = Player·지상 적이 서는 통과 발판): 걸을 수 없는(MineRailPath.SurfaceMaxAngle 초과) 구간 길이와
//     곡선 반경이 줄어든 모서리를 안내한다(광차는 달리므로 의도한 급경사일 수 있다). M1의 끊긴 레일 문구에는 곡선 때문에 합류 점에서 벗어난 끝이면
//     그 사유를 덧붙인다(편집 꺾은선에는 합류 거리 안, 실제 모양에서는 밖).
//  M11 배경 변형(폐광 3차 B7 — 사용자 결정 '템플릿마다 V1 또는 V2 한 안만'): 시차 배경 방은 backdropVariant 1(V1) 또는 2(V2)를 쓰고(0은 오류),
//     정적 벽면 방은 0을 쓴다(오류).
public static partial class DungeonTemplateValidation
{
    /// <summary>폐광 테마 폴더 이름(Assets/Data/Dungeon/Templates/Mine).</summary>
    public const string MineTheme = "Mine";
    /// <summary>화물 도크 Prefab(검사기가 완충기 자리를 읽는다).</summary>
    public const string MineDockPrefabPath = "Assets/Prefabs/Environment/DungeonProps/Mine/DungeonPropMineCartDock.prefab";
    /// <summary>광차 Prefab(검사기가 광차 규칙 — 빈 광차 끊긴 레일 포물선 속도 — 을 읽는다).</summary>
    public const string MineCartPrefabPath = "Assets/Prefabs/Environment/DungeonProps/Mine/DungeonPropMineCart.prefab";
    /// <summary>
    /// M3: 조합 광차 몸 길이(기관차 앞 3.44 + 광석차 뒤 3.45)·몸 높이(적재 꼭대기 2.70 + 여유)와 탑승 Player 머리까지 높이(칸 — 폐광 3차 G9, 승인 외형 F 실측).
    /// 몸 겹침은 MineCartConsist.Footprint로 재고, 이 상수는 출입구 띠·문구에 쓴다.
    /// </summary>
    public const float MineCartWidth = 6.9f, MineCartHeight = 2.72f, MineRiderHeight = 4.5f;
    const float MineSample = .25f, MineFootprintStep = .5f, MineBoxGrid = .25f;
    /// <summary>M3: 탑승자가 서는 기관차 갑판 x 범위(기관차 차량 좌표 — 연결 핀 쪽 끝 ~ 1칸).</summary>
    static readonly Vector2 MineRiderDeck = new Vector2(-.04f, 1f);
    /// <summary>M8: 출입구 포트에 닿는 레일이 문 중심에서 방 안쪽으로 이어야 하는 수평 직선(칸 — 닫힌 문 앞 정지 4.55 + 몸 뒤 3.45 + 여유 0.5).</summary>
    public const float MineDoorStraight = 8.5f;
    /// <summary>M10: 화물 구간 레일 걷는 면 중 지상에서 걸어 오를 수 있게 이어진 길이 비율 하한(D64)과 받침에서 레일 윗면까지 오를 수 있는 높이 차(칸 — 판단값).</summary>
    public const float MineGroundLinkMin = .3f, MineGroundStep = .6f;
    /// <summary>M5: 튕겨 오르는 동안 옆으로 옮겨 내려앉을 수 있다고 보는 거리(칸 — 튕김 체공 약 1.1초 동안 공중 이동의 보수값).</summary>
    public const float MineRescueDrift = 6f;
    /// <summary>M6: 방마다 전등 하한·큰 방 조명탄 발사대 하한.</summary>
    public const int MineLampMin = 2, MineLargeFlareMin = 1;

    static bool IsMineTheme(Options options) => options != null && options.Theme == MineTheme;
    /// <summary>분쇄기 바닥(PropMineGrinderFloor — 2차 재설계 R2): 폐광 테마에서는 늘 도는 지형으로 보고 함정 묶음·정지 규칙 대신 M5 구조 규칙으로 본다.</summary>
    static bool IsMineGrinderFloor(Placed trap) => trap?.Prefab != null && trap.Prefab.GetComponent<PropMineGrinderFloor>() != null;
    /// <summary>레일·분쇄기 바닥(폐광의 선로·바닥 — 다른 테마의 지형에 해당): Prop 수 규칙(v4-11)에서 세지 않는다.</summary>
    static bool IsMineTrackProp(Placed item) => item?.Prefab != null && (item.Prefab.GetComponent<PropMineRail>() != null || item.Prefab.GetComponent<PropMineGrinderFloor>() != null);

    /// <summary>
    /// 폐광 템플릿 레일 분석(검사기·빌더 요약용 — 도크 기하는 화물 도크 Prefab에서 읽는다). 끊긴 레일 포물선은 빈 광차 대표 속도
    /// (광차 Prefab의 광차 규칙 — 폐광 3차 G9·X15, 규칙이 없으면 옛 {13, 21})로 그린다.
    /// </summary>
    public static MineRailRoutes AnalyzeMineRails(DungeonRoomTemplateSO template, out string error)
    {
        var dock = AssetDatabase.LoadAssetAtPath<GameObject>(MineDockPrefabPath);
        MineCargoObjectiveSO.DockGeometry(dock, out var buffer, out _);
        var offset = new Vector2(0f, (MineCargoObjectiveSO.DockHeight - DungeonObjectiveSlot.Size.y) * .5f);
        var cart = AssetDatabase.LoadAssetAtPath<GameObject>(MineCartPrefabPath);
        var rules = cart != null ? cart.GetComponentInChildren<MineCart>(true)?.Rules : null;
        return MineRailRoutes.Analyze(template, offset, buffer, MineRailRoutes.FlightSpeedsFor(rules, false), out error);
    }

    static string MineDoorLabel(MineRailRoutes routes, int socket)
    {
        var door = routes.Doors[socket];
        return $"출입구 {socket + 1}번({(door.Side == DungeonDoorSide.Left ? "왼쪽" : "오른쪽")} 바닥 {door.Port.y:0})";
    }

    /// <summary>M1 덧붙임: 곡선 때문에 합류 점에서 벗어난 끝.</summary>
    public const string MineCurveJoinNote = "(곡선 반경 때문에 합류 점에서 벗어남 — 반경을 줄이거나 합류 점을 곧은 구간에 두세요)";

    // 곡선 때문에 끊긴 합류 끝(2026-12-10): 장치 없는 막다른 끝 중, 다른 곡선 레일의 편집 꺾은선에는 합류 거리 안이고 실제 모양(표본)에서는 밖인 끝.
    static List<Vector2> MineCurveBrokenEnds(DungeonRoomTemplateSO template, MineRailRoutes routes)
    {
        var result = new List<Vector2>();
        var objects = template.MapLayer?.spawnObjects;
        if (objects == null || routes.OpenEnds.Count == 0) return result;
        var controls = new Dictionary<int, Vector2[]>();
        foreach (var track in routes.Tracks)
        {
            var info = track.SpawnIndex >= 0 && track.SpawnIndex < objects.Length ? objects[track.SpawnIndex] : null;
            if (info?.prefab == null || !info.prefab.TryGetComponent(out PropMineRail rail) || PropMineRail.CurveRadius(info.deviceSettings) <= 0f) continue;
            if (!rail.TryGetControlPoints(info.deviceSettings, out var local) || local == null) continue;
            controls[track.SpawnIndex] = local.Select(p => info.spawnPosition + p).ToArray();
        }
        if (controls.Count == 0) return result;
        foreach (var end in routes.OpenEnds)
            foreach (var other in routes.Tracks)
                if (controls.TryGetValue(other.SpawnIndex, out var control) && DungeonMineRailPaths.CurveBreaksJoin(end, control, other.Points))
                {
                    result.Add(end);
                    break;
                }
        return result;
    }

    /// <summary>M3: 합류 끝이 받는 레일과 곧게 이어졌다고 보는 접선 내적 하한(cos 5°).</summary>
    const float MineJoinStraightDot = .9962f;

    // M3: 점이 레일 위(0.1칸 안)에 있으면 가장 가까운 자리의 레일 거리를 낸다.
    static bool MineNearestOnTrack(MineRailRoutes.Track track, Vector2 p, out float at)
    {
        at = 0f;
        float best = .01f, run = 0f;
        bool found = false;
        var pts = track.Points;
        for (int i = 0; i + 1 < pts.Length; i++)
        {
            var a = pts[i];
            var ab = pts[i + 1] - a;
            float len = ab.magnitude;
            if (len > 1e-5f)
            {
                float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / (len * len));
                float dsq = (a + ab * t - p).sqrMagnitude;
                if (dsq <= best) { best = dsq; at = run + len * t; found = true; }
            }
            run += len;
        }
        return found;
    }

    static string MineCells(IEnumerable<Vector2Int> cells) =>string.Join(" ", cells.Take(3).Select(c => $"({c.x}, {c.y})"));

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
        MineBackdropRules(template, sink);
    }

    // M11 — 배경 변형: 시차 배경 방은 1(V1) 또는 2(V2) 한 안, 정적 벽면 방은 0.
    static void MineBackdropRules(DungeonRoomTemplateSO template, Sink sink)
    {
        sink.Rule = "Mine 배경 변형";
        bool parallax = template.ResolvedBackdrop == DungeonBackdropMode.Parallax;
        if (parallax && template.backdropVariant != 1 && template.backdropVariant != 2)
            sink.Firm($"시차 배경 방의 backdropVariant가 {template.backdropVariant}입니다 — 폐광 배경은 템플릿마다 V1(1) 또는 V2(2) 한 안만 씁니다.");
        else if (!parallax && template.backdropVariant != 0)
            sink.Firm($"정적 벽면 방인데 backdropVariant가 {template.backdropVariant}입니다 — 배경 변형은 시차 배경 방에만 씁니다(0).");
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
        var curveBroken = MineCurveBrokenEnds(template, routes);
        bool CurveBroken(Vector2 at) => curveBroken.Any(b => (b - at).sqrMagnitude < 1e-4f);
        foreach (var jump in routes.Jumps)
        {
            string note = CurveBroken(jump.From) ? " " + MineCurveJoinNote : "";
            if (jump.Lands)
            {
                string landed = $"빈 광차 전용 점프: ({jump.From.x:0.#}, {jump.From.y:0.#})에서 튀어 나가 ({jump.To.x:0.#}, {jump.To.y:0.#}) 레일에 내려앉습니다(빈 광차 대표 속도 {string.Join("·", routes.Speeds)}칸/초)";
                if (haul) sink.Warn($"{landed} — 운송 방은 화물 구간이라 점프를 쓰지 마세요(적재 광차는 느려 떨어짐, C 템플릿 재설계에서 정리).{note}");
                else sink.Advice($"{landed}.{note}");
            }
            else sink.Firm($"끊긴 레일·급한 꺾임 ({jump.From.x:0.#}, {jump.From.y:0.#}): 광차가 튀어 나가 내려앉을 레일이 없습니다(대표 속도마다 결과가 다르거나 떨어짐) — 장치를 붙이거나 레일을 잇고, 이음은 {Mathf.Acos(MineRailNetwork.MinTurnDot) * Mathf.Rad2Deg:0}° 미만으로 꺾으세요.{note}");
        }
        // 광차가 닿지 않는 끊긴 끝이라 점프 문구가 없어도 곡선 때문에 끊긴 합류는 알린다.
        foreach (var end in curveBroken)
            if (!routes.Jumps.Any(j => (j.From - end).sqrMagnitude < 1e-4f))
                sink.Advice($"끊긴 레일 끝 ({end.x:0.#}, {end.y:0.#}): 다른 레일에 합류하지 않습니다 {MineCurveJoinNote}.");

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
        var geometry = MineCartConsist.Geometry.Default;
        var cartCells = new HashSet<Vector2Int>();
        bool DeadEnd(Vector2 at)
        {
            foreach (var node in routes.Nodes)
                if (node.IsDeadEnd && (node.Position - at).sqrMagnitude <= .01f) return true;
            return false;
        }
        // 꺾여 붙는 합류 끝: 끝이 다른 레일 위(중간·끝)에 놓이고 두 접선이 5°보다 꺾이면 몸은 받는 레일 방향으로 넘어간다.
        bool AngledJoin(MineRailRoutes.Track self, bool atStart)
        {
            var end = self.PointAt(atStart ? 0f : self.Length, out var tangent);
            foreach (var other in routes.Tracks)
            {
                if (other == self || !MineNearestOnTrack(other, end, out float at)) continue;
                other.PointAt(at, out var hostTangent);
                if (Mathf.Abs(Vector2.Dot(tangent.normalized, hostTangent.normalized)) < MineJoinStraightDot) return true;
            }
            return false;
        }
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
            }
            // 조합 광차 발자국: 핀이 설 수 있는 구간(막다른 끝·꺾여 붙는 합류 끝에서는 몸 앞 길이만큼 못 미침)을 0.5칸마다, 양쪽 방향(차량 +x가 거리 증가·감소 쪽)·적재로 센다.
            float reach = Mathf.Max(geometry.frontReach, geometry.rearReach);
            float from = DeadEnd(track.Points[0]) || AngledJoin(track, true) ? reach : 0f;
            float to = track.Length - (DeadEnd(track.Points[track.Points.Length - 1]) || AngledJoin(track, false) ? reach : 0f);
            if (to < from) from = to = track.Length * .5f;
            for (float s = from; s <= to + 1e-3f; s += MineFootprintStep)
            {
                float d = Mathf.Min(s, to);
                bool nearDoor = NearDoor(track.PointAt(d));
                for (int heading = -1; heading <= 1; heading += 2)
                {
                    MineCartConsist.Footprint(track.Points, d, heading, true, true, geometry, out var loco, out var ore, out var locoPose);
                    cartCells.Clear();
                    MineBoxCells(loco, cartCells);
                    MineBoxCells(ore, cartCells);
                    foreach (var c in cartCells)
                        if (model.Blocked(c) && !(nearDoor && WallBand(c))) bodyHits.Add(c);
                    cartCells.Clear();
                    MineBoxCells(MineCartConsist.BodyBox(locoPose, MineRiderDeck.x, MineRiderDeck.y, MineCartHeight, MineRiderHeight), cartCells);
                    foreach (var c in cartCells)
                        if (model.Blocked(c) && !(nearDoor && WallBand(c)) && !bodyHits.Contains(c)) headHits.Add(c);
                }
            }
            string label = $"레일(맵 층 #{track.SpawnIndex + 1}, 시작 ({track.Points[0].x:0.#}, {track.Points[0].y:0.#}))";
            if (bodyHits.Count > 0) sink.Firm($"{label}: 조합 광차 몸(길이 {MineCartWidth}·높이 {MineCartHeight})이 고체 {bodyHits.Count}칸과 겹칩니다(예 {MineCells(bodyHits)}) — 광차가 벽에 부딪혀 폭발합니다.", 0, track.SpawnIndex, bodyHits.First(), bodyHits);
            if (headHits.Count > 0) sink.Warn($"{label}: 탑승한 Player 머리 높이({MineRiderHeight}칸)까지 고체 {headHits.Count}칸이 있습니다(예 {MineCells(headHits)} — 탑승 중 머리가 닿음).", 0, track.SpawnIndex, headHits.First(), headHits);
            if (outside.Count > 0) sink.Firm($"{label}: 레일이 실내·출입구 밖(벽 속) {outside.Count}칸을 지납니다(예 {MineCells(outside)}).", 0, track.SpawnIndex, outside.First(), outside);
        }

        // M8 — 문 앞 수평 직선(오류 — D59).
        sink.Rule = "Mine 문 앞 직선";
        for (int d = 0; d < routes.Doors.Count; d++)
        {
            if (!routes.Doors[d].Attached) continue;
            float straight = MineDoorStraightLength(routes, routes.Doors[d]);
            if (straight < MineDoorStraight - .05f)
                sink.Firm($"{MineDoorLabel(routes, d)}: 문 중심에서 방 안쪽으로 이어진 수평 직선 레일이 {straight:0.#}칸입니다({MineDoorStraight}칸 이상 — 닫힌 문 앞 정지·통과 연출이 직선을 전제로 함).");
        }

        // M10 — 화물 구간 레일 지상 연결(경고 — D64).
        if (haul) MineGroundLinkRules(routes, model, sink);

        MineSlopeRules(template, routes, sink);
    }

    // M3: 기울어진 상자가 덮는 칸(가장자리 0.05칸 안쪽 — 0.25칸 격자 표본).
    static void MineBoxCells(in MineCartConsist.Box box, HashSet<Vector2Int> cells)
    {
        float hx = box.size.x * .5f - .05f, hy = box.size.y * .5f - .05f;
        if (hx < 0f || hy < 0f) return;
        float rad = box.degrees * Mathf.Deg2Rad;
        var ax = new Vector2(Mathf.Cos(rad), Mathf.Sin(rad));
        var up = new Vector2(-ax.y, ax.x);
        int nx = Mathf.Max(1, Mathf.CeilToInt(hx * 2f / MineBoxGrid)), ny = Mathf.Max(1, Mathf.CeilToInt(hy * 2f / MineBoxGrid));
        for (int i = 0; i <= nx; i++)
            for (int j = 0; j <= ny; j++)
            {
                var p = box.center + ax * Mathf.Lerp(-hx, hx, i / (float)nx) + up * Mathf.Lerp(-hy, hy, j / (float)ny);
                cells.Add(new Vector2Int(Mathf.FloorToInt(p.x), Mathf.FloorToInt(p.y)));
            }
    }

    // M8: 출입구에 붙은 레일 끝에서 방 안쪽으로 0.25칸씩 걸으며 수평(끝 높이 ± 0.05)·안쪽으로 나아가는 동안의 가장 먼 x를 찾는다.
    // 선로 끝에 닿으면 그 자리 0.3칸 안을 지나는 다른 레일(끝 또는 중간)로 넘어가 안쪽 방향으로 잇는다. 문 중심부터 잰 길이를 돌려준다.
    static float MineDoorStraightLength(MineRailRoutes routes, MineRailRoutes.DoorInfo door)
    {
        float inward = door.Side == DungeonDoorSide.Left ? 1f : -1f;
        MineRailRoutes.Track track = null;
        float at = 0f, best = MineRailDoorPort.Reach * MineRailDoorPort.Reach + 1e-3f;
        foreach (var t in routes.Tracks)
        {
            float a = (t.Points[0] - door.Port).sqrMagnitude, b = (t.Points[t.Points.Length - 1] - door.Port).sqrMagnitude;
            if (a < best) { best = a; track = t; at = 0f; }
            if (b < best) { best = b; track = t; at = t.Length; }
        }
        if (track == null) return 0f;
        int dir = at <= 0f ? 1 : -1;
        Vector2 start = track.PointAt(at);
        float y0 = start.y, far = start.x;
        var visited = new HashSet<MineRailRoutes.Track> { track };
        for (int guard = 0; guard < 4000; guard++)
        {
            float next = at + dir * MineSample;
            bool ends = next <= 0f || next >= track.Length;
            next = Mathf.Clamp(next, 0f, track.Length);
            var p = track.PointAt(next);
            if (Mathf.Abs(p.y - y0) > .05f || (p.x - far) * inward < -1e-3f) break;
            far = inward > 0f ? Mathf.Max(far, p.x) : Mathf.Min(far, p.x);
            at = next;
            if (!ends) continue;
            MineRailRoutes.Track joined = null;
            float joinAt = 0f;
            foreach (var t in routes.Tracks)
            {
                if (visited.Contains(t)) continue;
                float s = MineRailPath.Closest(t.Points, p, out float sqr);
                if (sqr <= .09f) { joined = t; joinAt = s; break; }
            }
            if (joined == null) break;
            visited.Add(joined);
            track = joined;
            at = joinAt;
            dir = (track.PointAt(Mathf.Min(track.Length, at + .5f)).x - track.PointAt(Mathf.Max(0f, at - .5f)).x) * inward >= 0f ? 1 : -1;
        }
        return (far - door.Port.x) * inward;
    }

    // M10 — 화물 구간 레일 지상 연결(X24·D64): 걷는 묶음마다 한 점이라도 지형·OneWay 받침과 이어지면(옆 칸 포함, 높이 차 MineGroundStep 안) 그 묶음 길이 전체를 센다.
    static void MineGroundLinkRules(MineRailRoutes routes, Model model, Sink sink)
    {
        sink.Rule = "Mine 지상 연결";
        var runs = new List<Vector2Int>();
        float total = 0f, linked = 0f;
        foreach (var track in routes.Tracks)
        {
            MineRailPath.WalkableRuns(track.Points, runs);
            foreach (var run in runs)
            {
                float length = 0f;
                bool link = false;
                for (int i = run.x; i < run.y; i++)
                {
                    Vector2 a = track.Points[i], b = track.Points[i + 1];
                    float segment = (b - a).magnitude;
                    length += segment;
                    int steps = Mathf.Max(1, Mathf.CeilToInt(segment / MineFootprintStep));
                    for (int k = 0; k <= steps && !link; k++) link = MineGroundAt(model, Vector2.Lerp(a, b, k / (float)steps));
                }
                total += length;
                if (link) linked += length;
            }
        }
        if (total <= 0f) return;
        float ratio = linked / total;
        if (ratio < MineGroundLinkMin)
            sink.Warn($"화물 구간 레일 걷는 면 {total:0.#}칸 중 바닥(지형·OneWay)에서 걸어 오를 수 있게 이어진 길이가 {linked:0.#}칸({ratio * 100f:0}%)입니다({MineGroundLinkMin * 100f:0}% 이상 권장 — 레일 위 지상 적이 광차를 공격하러 올라올 길).");
    }

    // 레일 점 p의 칸·양옆 칸에 윗변이 p 높이 ± MineGroundStep인 서는 면(받침 칸, 그 위 칸은 고체가 아님)이 있는지.
    static bool MineGroundAt(Model model, Vector2 p)
    {
        int cx = Mathf.FloorToInt(p.x);
        int yLow = Mathf.FloorToInt(p.y - MineGroundStep) - 1, yHigh = Mathf.FloorToInt(p.y + MineGroundStep);
        for (int x = cx - 1; x <= cx + 1; x++)
            for (int y = yLow; y <= yHigh; y++)
            {
                if (Mathf.Abs(y + 1f - p.y) > MineGroundStep) continue;
                var c = new Vector2Int(x, y);
                if (model.Support(c) && !model.Blocked(new Vector2Int(x, y + 1))) return true;
            }
        return false;
    }

    // M7 — 레일 경사·곡선(2026-12-10): 레일 윗면은 Player·지상 적이 서는 통과 발판이다(MineRailPath.SurfaceMaxAngle 이하 구간만 — 더 가파르면 걷는 면이 없다).
    // 광차는 가파른 구간도 달리므로(롤러코스터 급경사는 의도일 수 있다) 안내만 한다. 길이는 실제 모양(표본 — MineRailRoutes가 TryGetPath로 읽음)으로 잰다.
    static void MineSlopeRules(DungeonRoomTemplateSO template, MineRailRoutes routes, Sink sink)
    {
        sink.Rule = "Mine 레일 경사·곡선";
        var objects = template.MapLayer?.spawnObjects;
        var shrunk = new List<(int index, float actual)>();
        foreach (var track in routes.Tracks)
        {
            string label = $"레일(맵 층 #{track.SpawnIndex + 1})";
            float steep = MineRailPath.SteepLength(track.Points, out _);
            if (steep > 0f)
                sink.Advice($"{label}: {MineRailPath.SurfaceMaxAngle:0}°보다 가파른 구간 {steep:0.#}칸 — Player·지상 적은 서지 못하고 지나갑니다(광차는 달림).", 0, track.SpawnIndex);
            var info = objects != null && track.SpawnIndex >= 0 && track.SpawnIndex < objects.Length ? objects[track.SpawnIndex] : null;
            if (info?.prefab == null || !info.prefab.TryGetComponent(out PropMineRail rail)) continue;
            float curve = PropMineRail.CurveRadius(info.deviceSettings);
            if (curve <= 0f || !rail.TryGetControlPoints(info.deviceSettings, out var control)) continue;
            DungeonMineRailPaths.ShrunkCorners(control, curve, shrunk);
            foreach (var (corner, actual) in shrunk)
                sink.Advice(actual > 0f
                    ? $"{label} 모서리 {corner}: 곡선 반경 {curve:0.#} → {actual:0.##}칸(이웃 점이 가까워 줄어듦)."
                    : $"{label} 모서리 {corner}: 곡선 반경 {curve:0.#} → 둥글리지 못함(이웃 점이 너무 가깝거나 끝 구간이 {MineRailPath.EndKeep:0}칸 이하).", 0, track.SpawnIndex);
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
