using System.Collections.Generic;
using System.Text;
using UnityEngine;

/// <summary>
/// 폐광 3차 던전 루프 목표(소환 3곳 · 경유지 적재 · 하역장 하역). 층 목표(DungeonFloor.objective)가 이 형이면
/// DungeonManager가 그 층을 '루프'로 본다(DungeonManager.MineLoop의 LoopActive — floor.objective 기준, X23).
/// 루프 층에서는 시작 방에 닿지 않은 모든 연결 출입구가 잔해(DoorState.Blocked)로 막혀 있고, Player 출처 피해로 잔해 체력(rubbleHealth)을 깎아 치운다.
/// 방 클리어는 그 방에 닿는 잔해가 모두 치워졌을 때뿐이다(적 전멸로는 클리어되지 않는다). 함정은 클리어와 무관하게 늘 작동한다(hazardsAlwaysOn).
/// </summary>
/// <remarks>
/// 운송(G5b — 6차 D14·D24~D27, X16·X27): 진행 번호 0..count−1 = 소환 도크(dockPrefab — 실행 중 역할 Summon, 휴면 → '광차 호출' → 1.2초 조립),
/// count = 경유지 적재 호퍼(hopperPrefab — 재고 없음, 배달하지 않은 소환 광차면 싣는다). 필요 수(RequiredCount)는 count다(소환 지점 하나당 한 번 운송).
/// 셋째 하역 뒤 시작 방 출구 → 다음 층(감독관)은 기존 흐름(finish = ExitInStartRoom)이다.
/// 배치(TryPlace): 경유지(필수 waypointMinRatio — 시작에서 먼 방) → 소환 count곳(필수 summonEdgeMin — 맵 끄트머리) → 노선 선택 필수 조건(requireRouteChoice)
/// → 남는 완화는 소환 간격 1과 requireAlternateRoute 끄기(켰을 때만)뿐이고 단계마다 '[목표] 완화' 알림을 남긴다. 그래도 못 놓으면 false(생성기가 시드를 바꿔
/// 다시 시도). 시작 거리 비율·외곽 조건은 완화하지 않는다(실패 시드는 숨기지 않고 보고한다 — D60).
/// 레일 경로 분석은 구간 광차 속도로 한다(X15): 소환 → 경유지 = 빈 광차(HaulRoute), 경유지 → 하역 = 적재 광차(CargoRoute·RouteStats).
/// 상속 필드 중 minStartDistance·maxStartDistance·minSpacing은 루프 배치에서 읽지 않는다(옛 화물 목표 전용).
/// 생성 키(spawnOnClearedRooms 등)는 G5c(입장 1회 생성·광차 근처 생성)에서 읽는다.
/// 적재 광차 방 종류 배율(상속 escortAirScale·escortGroundScale)은 루프에서 끈다(6차 D61 — 1·1). 부모 필드 기본값이 4·.25라
/// 새 인스턴스의 기본값을 여기서 1·1로 바꾸고, 생성 도구도 에셋을 만들 때 1·1을 명시한다.
/// </remarks>
[CreateAssetMenu(menuName = "Training/Dungeon Objective/Mine Haul Loop")]
public class MineHaulObjectiveSO : MineCargoObjectiveSO
{
    [Header("운송 배치(폐광 3차 G5b — 6차 D24~D26·X27)")]
    [Tooltip("경유지 적재 호퍼 Prefab(DungeonPropMineCartHopper — 역할 Hopper). 진행 번호 count 슬롯에 선다. 소환 도크는 상속 dockPrefab(차고 도크 Prefab — 실행 중 역할 Summon)이다.")]
    public GameObject hopperPrefab;
    [Tooltip("경유지 방의 시작 거리 하한 = 올림(이 값 × 최대 거리). 필수 조건이다(완화하지 않는다).")]
    [Range(0f, 1f)] public float waypointMinRatio = .6f;
    [Tooltip("소환 방끼리의 최소 연결 거리. 모자라면 1까지 완화한다('[목표] 완화' 알림).")]
    [Min(1)] public int summonMinSpacing = 2;
    [Tooltip("소환 방의 외곽 점수 하한(방 격자 사각형이 던전 외곽 사각형의 변에 닿으면 1, 가운데로 갈수록 0). 필수 조건이다(완화하지 않는다).")]
    [Range(0f, 1f)] public float summonEdgeMin = .5f;
    [Tooltip("소환 방 점수에서 외곽 점수에 곱하는 가중.")]
    [Min(0f)] public float summonEdgeWeight = 2f;
    [Tooltip("소환 방이 막다른 방(연결 1개)이면 더하는 점수.")]
    [Min(0f)] public float summonDeadEndBonus = 1f;
    [Tooltip("경유지 점수: 경유지 → 하역 레일 최단 방 수가 도보 최단보다 길면(우회) 더하는 점수.")]
    [Min(0f)] public float routeDetourBonus = 1f;
    [Tooltip("노선 선택 필수 조건(X27): 운송 구간(소환 i → 경유지, 경유지 → 하역) 중 하나 이상이 레일 갈래 ≥ 2이거나 레일 최단 방 수 > 도보 최단 방 수여야 한다. 못 맞추면 배치 실패(생성기 재시도).")]
    public bool requireRouteChoice = true;
    [Tooltip("켜면 경유지 → 하역 레일 경로가 2갈래 이상인 경유지만 쓴다(못 맞추면 끄고 다시 고르며 '[목표] 완화' 알림).")]
    public bool requireAlternateRoute = false;

    [Header("출입구 잔해(폐광 3차 — 6차 D16·D65)")]
    [Tooltip("잔해 실물 Prefab: 루트에 DungeonProp + MineDoorRubble, Enemy 레이어 hurtbox(파인 칸 2×3 + 실내 쪽 0.4칸 트리거). 서거나 막히는 충돌체는 두지 않는다(고체는 출입구 blocker).")]
    public GameObject rubblePrefab;
    [Tooltip("잔해 하나의 체력. Player 출처 피해만 깎인다(적·함정·광차·화상 틱처럼 출처가 없는 피해는 깎지 않는다). 방을 나가도 유지되고 층을 다시 시작하면 처음 값이다.")]
    [Min(1f)] public float rubbleHealth = 270f;

    [Header("함정·이동 시설(6차 D31)")]
    [Tooltip("켜면 방 클리어와 무관하게 함정이 늘 작동한다(클리어해도 멈추지 않음). 크레인·운반대는 들어오자마자 켠다.")]
    public bool hazardsAlwaysOn = true;

    [Header("지도(X19)")]
    [Tooltip("소환·경유지·하역 지점을 처음부터 지도에 드러낸다(G7c에서 사용). 끄면 HUD 광차 줄도 소환 방을 세워 보기 전에는 미확인이다.")]
    public bool revealSitesOnMap = true;

    [Header("입장 생성(G5c에서 사용)")]
    [Tooltip("클리어한 방에 다시 들어와도 입장 생성을 한다.")]
    public bool spawnOnClearedRooms = true;
    [Tooltip("레일 걷는 구간을 지상 적 생성 받침 후보로 쓴다(X24).")]
    public bool spawnOnRails = true;
    [Tooltip("탑승하지 않은 입장 생성을 고르게 나눌 가로 띠 수.")]
    [Min(1)] public int spreadBands = 4;
    [Tooltip("탑승 입장 생성의 광차 근처 가중 척도(칸) — 가중 = exp(−차체 선분까지 거리 / 이 값)(6차 D72).")]
    [Min(.1f)] public float rideNearScale = 6f;
    [Tooltip("광차 차체 선분에서 이 거리(칸) 안에는 생성하지 않는다(6차 D72).")]
    [Min(0f)] public float rideCartClearance = 1.5f;
    [Tooltip("빈 광차 진행 레일 띠의 반폭(칸) — 이 띠 안에는 생성하지 않는다(X26).")]
    [Min(0f)] public float emptyLaneHalfWidth = 1.3f;
    [Tooltip("남은 잔해 출입구 근처 생성 가중(1 + 이 값 · exp(−(d / 반경)²), X25).")]
    [Min(0f)] public float rubbleGuardWeight = 2f;
    [Tooltip("잔해 근처 생성 가중의 반경(칸).")]
    [Min(.1f)] public float rubbleGuardRadius = 8f;
    [Tooltip("탑승 입장 생성일 때 Player 최소 거리(칸) — 맵 생성·첫 파도·생성 직전 대기 세 곳 모두(D74).")]
    [Min(0f)] public float focusPlayerClearance = 4f;

    /// <summary>소환 도크·경유지 호퍼 높이(칸 — 둘 다 4×3. G9가 소환 도크 발자국을 바꿀 때 여기서 나눈다).</summary>
    public const int SummonDockHeight = DockHeight, HopperDockHeight = DockHeight;
    // 소환 고르기를 같은 조건에서 다시 굴려 보는 횟수(상위 2개 중 무작위라 다시 굴리면 다른 조합이 나온다 — 방 고르기 공용 규칙과 같은 값).
    private const int TriesPerLevel = 4;

    // 새 에셋·실행 중 만든 인스턴스의 기본값. 저장된 에셋은 직렬화 값이 덮는다(부모 생성자가 먼저 돈다).
    public MineHaulObjectiveSO()
    {
        escortAirScale = 1f;
        escortGroundScale = 1f;
    }

    /// <summary>소환 지점 수(= 운송 횟수 = 필요 수). 진행 번호 0..SummonCount−1이 소환 도크다.</summary>
    public int SummonCount => Mathf.Max(1, count);
    /// <summary>경유지 호퍼의 진행 번호(= SummonCount). 필요 수에는 들지 않는다.</summary>
    public int WaypointIndex => SummonCount;
    /// <summary>진행 번호 index가 소환 도크인지.</summary>
    public bool IsSummonIndex(int index) => index >= 0 && index < SummonCount;

    /// <summary>진행 번호 0..count−1 = 소환 도크(dockPrefab), count 이상 = 경유지 호퍼(hopperPrefab).</summary>
    public override GameObject PrefabFor(int index) => IsSummonIndex(index) ? dockPrefab : hopperPrefab;

    /// <summary>필요 수 = 소환 지점 수(경유지는 필요 목표가 아니다 — 배치 수 count + 1 중 count).</summary>
    public override int RequiredCount(int placed) => SummonCount;

    /// <summary>소환 도크·호퍼를 슬롯 바닥에 세운다(슬롯 루트 = 4×6 가운데 → 실물 루트 = 4×3 가운데).</summary>
    public override Vector2 SpawnOffsetFor(int index)
        => new Vector2(0f, ((IsSummonIndex(index) ? SummonDockHeight : HopperDockHeight) - DungeonObjectiveSlot.Size.y) * .5f);

    /// <summary>
    /// 진행 번호판 도크 기하(X16): index &lt; count → 소환 도크, 그 밖(= count) → 경유지 호퍼. 음수는 소환 도크로 본다.
    /// 슬롯 루트 → 실물 루트 보정, 완충기 0번 쪽 바닥선(실물 루트 기준), 정차 간격. Prefab이 없으면 기본값과 false.
    /// </summary>
    public override bool TryGetDockGeometry(int index, out Vector2 offset, out Vector2 bufferLocal0, out float stopGap)
    {
        int i = index < 0 ? 0 : index;
        offset = SpawnOffsetFor(i);
        return DockGeometry(PrefabFor(i), out bufferLocal0, out stopGap);
    }

    // ── 배치(TryPlace) ─────────────────────────────

    public override bool TryPlace(DungeonObjectivePlanContext context, System.Random rng, List<DungeonObjectiveAssignment> result, StringBuilder notes)
    {
        result.Clear();
        string label = string.IsNullOrEmpty(title) ? name : title;
        if (dockPrefab == null)
        {
            notes?.AppendLine($"[목표] {name}: 소환 도크 Prefab(dockPrefab)이 비어 있어 배치하지 않았습니다.");
            return false;
        }
        if (hopperPrefab == null)
        {
            notes?.AppendLine($"[목표] {name}: 경유지 호퍼 Prefab(hopperPrefab)이 비어 있어 배치하지 않았습니다.");
            return false;
        }
        if (context == null || context.layout == null || rng == null)
        {
            notes?.AppendLine($"[목표] {label}: 던전 배치가 없습니다.");
            return false;
        }
        var planner = new Planner(this, context.layout, context.distanceFromStart, context.slotCount, context.appendedFrom);
        if (planner.GeometryDiffers)
            notes?.AppendLine($"[목표] {label}: 경유지 호퍼와 소환 도크의 완충기 기하가 달라 소환 도크 기하로 레일 경로를 분석했습니다(G9 발자국 작업에서 맞출 것).");

        // 단계: 기준 → 소환 간격 1 → (켰을 때만) 경유지 2갈래 조건 끔. 시작 거리 비율·외곽 조건·노선 선택은 어느 단계에서도 풀지 않는다(X27).
        int strictSpacing = Mathf.Max(1, summonMinSpacing);
        var stages = new List<(int spacing, bool alternate)> { (strictSpacing, requireAlternateRoute) };
        if (strictSpacing > 1) stages.Add((1, requireAlternateRoute));
        if (requireAlternateRoute) stages.Add((1, false));
        var plan = new Plan();
        var diagnosis = new StringBuilder();
        foreach (var (spacing, alternate) in stages)
        {
            diagnosis.Clear();
            if (!planner.TryStage(rng, spacing, alternate, plan, diagnosis)) continue;
            if (spacing != strictSpacing || alternate != requireAlternateRoute)
            {
                var relaxed = new List<string>();
                if (spacing != strictSpacing) relaxed.Add($"소환 간격 ≥ {spacing}(기준 {strictSpacing})");
                if (alternate != requireAlternateRoute) relaxed.Add("경유지 → 하역 2갈래 조건 끔");
                notes?.AppendLine($"{DungeonObjectiveRoomPicker.RelaxedNote} {label}: 조건을 줄여 배치했습니다({string.Join(" / ", relaxed)}).");
            }
            // 진행 번호: 소환은 시작에서 가까운 방부터(같으면 방 id 순서) 0..count−1, 경유지 = count.
            plan.summons.Sort((a, b) => planner.Dist(a.room) != planner.Dist(b.room) ? planner.Dist(a.room).CompareTo(planner.Dist(b.room)) : a.room.CompareTo(b.room));
            for (int i = 0; i < plan.summons.Count; i++)
                result.Add(new DungeonObjectiveAssignment { room = plan.summons[i].room, slot = plan.summons[i].slot, index = i });
            result.Add(new DungeonObjectiveAssignment { room = plan.waypointRoom, slot = plan.waypointSlot, index = WaypointIndex });
            return true;
        }
        notes?.AppendLine($"[목표] {label}: {diagnosis.ToString().Trim()} (시작 거리 비율·외곽·노선 선택 조건은 완화하지 않음 — 생성기가 시드를 바꿔 다시 시도)");
        return false;
    }

    // ── 배치 설명(미리보기 문구·Verify·생성 회귀) ─────────────────────────────

    /// <summary>던전 배치에 놓인 루프 목표의 지표(TryDescribe). 거리는 연결 BFS 단계 수, 없으면 −1.</summary>
    public struct HaulPlanStats
    {
        /// <summary>배치된 소환 지점 수·필요 수.</summary>
        public int summons, required;
        /// <summary>경유지 방·슬롯·시작 거리, 던전 최대 시작 거리(보스 방 제외), 경유지 시작 거리 하한(올림(waypointMinRatio × 최대)).</summary>
        public int waypointRoom, waypointSlot, waypointDistance, farthest, waypointMinDistance;
        /// <summary>시작 방에 닿지 않은 연결 수(= 층 시작 잔해 수 — DungeonManager.BeginLoop과 같은 규칙).</summary>
        public int rubbleLinks;
        /// <summary>외곽 사각형 변에 닿은 소환 방 수·소환 방 외곽 점수 최솟값.</summary>
        public int summonEdgeTouches;
        public float minSummonEdge;
        /// <summary>소환 → 경유지 경로가 있는 구간 수(HaulRoute).</summary>
        public int haulLegsFound;
        /// <summary>경유지 → 하역 구간 지표(적재 광차 속도).</summary>
        public MineRailRoutes.RouteStat cargo;
        /// <summary>노선 선택이 있는 구간 수(소환 구간 + 경유지 → 하역 구간 중).</summary>
        public int choiceLegs;
        /// <summary>노선 선택 필수 조건 충족(choiceLegs ≥ 1).</summary>
        public bool RouteChoice => choiceLegs > 0;
        /// <summary>경유지가 시작 거리 하한을 넘는지.</summary>
        public bool WaypointFarEnough => waypointDistance >= 0 && waypointDistance >= waypointMinDistance;
    }

    /// <summary>
    /// 생성된 배치(layout.objectives)에서 루프 목표 지표를 센다(편집기 미리보기·MineDungeonSetup.Verify·L10 회귀). 경유지 배정이 없으면 false.
    /// 레일 분석은 TryPlace와 같은 기하·구간 속도를 쓴다(Scene·물리 없음).
    /// </summary>
    public bool TryDescribe(DungeonLayout layout, out HaulPlanStats stats)
    {
        stats = new HaulPlanStats { required = SummonCount, waypointRoom = -1, waypointSlot = -1, waypointDistance = -1, minSummonEdge = 1f };
        stats.cargo = new MineRailRoutes.RouteStat { RailHops = -1, WalkHops = -1 };
        if (layout == null) return false;
        var planner = new Planner(this, layout, null, null, int.MaxValue);
        stats.farthest = planner.Far;
        stats.waypointMinDistance = planner.WaypointMinDistance;
        stats.rubbleLinks = RubbleLinks(layout);
        var summonList = new List<DungeonObjectiveAssignment>();
        foreach (var a in layout.objectives)
        {
            if (IsSummonIndex(a.index)) summonList.Add(a);
            else if (a.index == WaypointIndex) { stats.waypointRoom = a.room; stats.waypointSlot = a.slot; }
        }
        stats.summons = summonList.Count;
        foreach (var a in summonList)
        {
            var room = layout.Room(a.room);
            float edge = room != null ? planner.Edge(room) : 0f;
            stats.minSummonEdge = Mathf.Min(stats.minSummonEdge, edge);
            if (edge >= 1f - 1e-4f) stats.summonEdgeTouches++;
        }
        if (summonList.Count == 0) stats.minSummonEdge = 0f;
        if (stats.waypointRoom < 0) return false;
        stats.waypointDistance = planner.Dist(stats.waypointRoom);
        stats.cargo = planner.CargoStat(stats.waypointRoom, stats.waypointSlot);
        if (stats.cargo.Choice) stats.choiceLegs++;
        foreach (var a in summonList)
        {
            if (planner.HaulFound(a.room, a.slot, stats.waypointRoom, stats.waypointSlot)) stats.haulLegsFound++;
            if (planner.HaulStat(a.room, a.slot, stats.waypointRoom, stats.waypointSlot).Choice) stats.choiceLegs++;
        }
        return true;
    }

    /// <summary>미리보기 한 줄: "소환 3 · 경유지 1(거리 d) · 잔해 링크 N · 경유지→하역 경로 k갈래 · 노선 선택 ✓/✗". 경유지 배정이 없으면 false와 빈 문자열.</summary>
    public bool TryDescribeLine(DungeonLayout layout, out string line)
    {
        line = string.Empty;
        if (!TryDescribe(layout, out var s)) return false;
        line = $"소환 {s.summons} · 경유지 1(거리 {s.waypointDistance}) · 잔해 링크 {s.rubbleLinks} · 경유지→하역 경로 {s.cargo.Routes}갈래 · 노선 선택 {(s.RouteChoice ? "✓" : "✗")}";
        return true;
    }

    // 시작 방에 닿지 않은 연결 수(한 연결 = 잔해 하나 — DungeonManager.BeginLoop과 같은 규칙: 양쪽 방이 있고 어느 쪽도 시작 방이 아님).
    private static int RubbleLinks(DungeonLayout layout)
    {
        int start = layout.startRoom, links = 0;
        foreach (var room in layout.rooms)
        {
            if (room == null || room.id == start) continue;
            foreach (var link in room.links)
            {
                if (link.toRoom == start || layout.Room(link.toRoom) == null) continue;
                // 양쪽 방에서 한 번씩 보이므로 (방, 소켓) 순서가 작은 쪽에서만 센다.
                if (room.id < link.toRoom || (room.id == link.toRoom && link.socket < link.toSocket)) links++;
            }
        }
        return links;
    }

    // ── 배치 계산(순수 C# — 템플릿 레일 분석은 이 배치 안에서만 기억한다) ─────────────────────────────

    private sealed class Plan
    {
        public int waypointRoom = -1, waypointSlot = -1;
        public readonly List<(int room, int slot)> summons = new List<(int room, int slot)>();
    }

    private sealed class WaypointOption
    {
        public int room, slot;
        public float score;
        public MineRailRoutes.RouteStat cargo;
        public List<SummonOption> summons;   // 이 경유지에 대한 소환 후보(처음 쓸 때 센다)
    }

    private sealed class SummonOption
    {
        public int room;
        public float edge, baseScore;
        public readonly List<int> slots = new List<int>();        // 경유지까지 레일 경로가 있는 슬롯
        public readonly List<int> choiceSlots = new List<int>();  // 그중 노선 선택이 있는 구간의 슬롯
        public bool HasChoice => choiceSlots.Count > 0;
    }

    private sealed class Planner
    {
        private readonly MineHaulObjectiveSO so;
        private readonly DungeonLayout layout;
        private readonly int[] fromStart;
        private readonly System.Func<DungeonRoomNode, int> slotCount;
        private readonly int appendedFrom;
        private readonly Dictionary<DungeonRoomTemplateSO, MineRailRoutes> emptyCache = new Dictionary<DungeonRoomTemplateSO, MineRailRoutes>();
        private readonly Dictionary<DungeonRoomTemplateSO, MineRailRoutes> loadedCache = new Dictionary<DungeonRoomTemplateSO, MineRailRoutes>();
        private readonly Dictionary<(int, int, int, int), MineRailRoutes.RouteStat> haulStats = new Dictionary<(int, int, int, int), MineRailRoutes.RouteStat>();
        private readonly Dictionary<(int, int), MineRailRoutes.RouteStat> cargoStats = new Dictionary<(int, int), MineRailRoutes.RouteStat>();
        private readonly Dictionary<int, int[]> pairs = new Dictionary<int, int[]>();
        private readonly Vector2 offset, buffer;
        private readonly float[] emptySpeeds, loadedSpeeds;
        private readonly int minX, maxX, minY, maxY;
        private readonly int[] branch;
        private List<WaypointOption> waypoints;

        public readonly int Far;
        public readonly int WaypointMinDistance;
        public readonly bool GeometryDiffers;

        public Planner(MineHaulObjectiveSO so, DungeonLayout layout, int[] distanceFromStart, System.Func<DungeonRoomNode, int> slotCount, int appendedFrom)
        {
            this.so = so;
            this.layout = layout;
            this.slotCount = slotCount;
            this.appendedFrom = appendedFrom;
            if (distanceFromStart == null)
            {
                var raw = DungeonGenerator.Distances(layout);
                distanceFromStart = new int[raw.Length];
                for (int i = 0; i < raw.Length; i++) distanceFromStart[i] = raw[i] == int.MaxValue ? -1 : raw[i];
            }
            fromStart = distanceFromStart;
            // 소환 도크 기하로 분석한다(배정되지 않은 슬롯 정차 자리도 실행 중에 0번 기하로 선다 — MineCartFleet.RegisterPorts).
            so.TryGetDockGeometry(0, out offset, out buffer, out float gap);
            so.TryGetDockGeometry(so.WaypointIndex, out var hopperOffset, out var hopperBuffer, out float hopperGap);
            GeometryDiffers = (hopperOffset - offset).sqrMagnitude > 1e-6f || (hopperBuffer - buffer).sqrMagnitude > 1e-6f || Mathf.Abs(hopperGap - gap) > 1e-4f;
            // 구간 광차 속도(X15): 소환 도크가 세우는 광차의 규칙에서 읽는다(없으면 옛 {13, 21}).
            var rules = CartRules(so.dockPrefab);
            emptySpeeds = MineRailRoutes.FlightSpeedsFor(rules, false);
            loadedSpeeds = MineRailRoutes.FlightSpeedsFor(rules, true);
            foreach (var room in layout.rooms)
            {
                if (room == null) continue;
                int d = Dist(room.id);
                if (d > 0 && room.kind != DungeonRoomKind.Boss) Far = Mathf.Max(Far, d);
            }
            WaypointMinDistance = Mathf.Max(1, Mathf.CeilToInt(Mathf.Clamp01(so.waypointMinRatio) * Far - 1e-4f));
            minX = minY = int.MaxValue;
            maxX = maxY = int.MinValue;
            foreach (var room in layout.rooms)
            {
                if (room == null) continue;
                foreach (var unit in room.Units)
                {
                    minX = Mathf.Min(minX, unit.x); maxX = Mathf.Max(maxX, unit.x);
                    minY = Mathf.Min(minY, unit.y); maxY = Mathf.Max(maxY, unit.y);
                }
            }
            branch = DungeonObjectiveRoomPicker.Branches(layout);
        }

        private static MineCartRulesSO CartRules(GameObject dockPrefab)
        {
            if (dockPrefab == null || !dockPrefab.TryGetComponent(out PropMineCartDock dock) || dock.CartPrefab == null) return null;
            return dock.CartPrefab.TryGetComponent(out MineCart cart) ? cart.Rules : null;
        }

        public int Dist(int id) => id >= 0 && id < fromStart.Length ? fromStart[id] : -1;

        private MineRailRoutes Empty(DungeonRoomNode room) => Routes(room, emptyCache, emptySpeeds);
        private MineRailRoutes Loaded(DungeonRoomNode room) => Routes(room, loadedCache, loadedSpeeds);

        private MineRailRoutes Routes(DungeonRoomNode room, Dictionary<DungeonRoomTemplateSO, MineRailRoutes> cache, float[] speeds)
        {
            if (room == null || room.template == null) return null;
            if (!cache.TryGetValue(room.template, out var analysed))
                cache[room.template] = analysed = MineRailRoutes.Analyze(room.template, offset, buffer, speeds, out _);
            return analysed;
        }

        /// <summary>외곽 점수: 방 격자 사각형이 던전 외곽 사각형의 변에 닿으면 1, 아니면 축마다 1 − 변까지 거리 / 반폭 중 큰 값(0~1).</summary>
        public float Edge(DungeonRoomNode room)
        {
            if (room == null || minX > maxX) return 0f;
            int rMinX = int.MaxValue, rMaxX = int.MinValue, rMinY = int.MaxValue, rMaxY = int.MinValue;
            foreach (var unit in room.Units)
            {
                rMinX = Mathf.Min(rMinX, unit.x); rMaxX = Mathf.Max(rMaxX, unit.x);
                rMinY = Mathf.Min(rMinY, unit.y); rMaxY = Mathf.Max(rMaxY, unit.y);
            }
            if (rMinX > rMaxX) return 0f;
            float Axis(int low, int high, int min, int max)
            {
                float half = (max - min + 1) * .5f;
                int gap = Mathf.Min(low - min, max - high);
                return gap <= 0 ? 1f : half > 0f ? 1f - gap / half : 1f;
            }
            return Mathf.Clamp01(Mathf.Max(Axis(rMinX, rMaxX, minX, maxX), Axis(rMinY, rMaxY, minY, maxY)));
        }

        // 목표 후보 방(방 고르기 공용 규칙과 같다): 전투 방·적 구성 있음·시작에서 닿음(시작 방 제외)·휴식/덧붙인 방 규칙.
        private bool Candidate(DungeonRoomNode room)
        {
            if (room == null || room.kind != DungeonRoomKind.Combat || !room.HasFight || room.template == null || Dist(room.id) <= 0) return false;
            if (!so.allowRestRooms && room.template.HasTag(DungeonRoomTags.Rest)) return false;
            if (!so.allowAppendedNodes && room.id >= appendedFrom) return false;
            return true;
        }

        // 레일 끝이 닿는 목표 슬롯(도크가 완충기 방향을 정할 수 있는 슬롯).
        private void UsableSlots(DungeonRoomNode room, List<int> slots)
        {
            slots.Clear();
            var routes = Empty(room);
            if (routes == null) return;
            int limit = routes.Slots.Count;
            if (slotCount != null) limit = Mathf.Min(limit, slotCount(room));
            for (int k = 0; k < limit && k < 31; k++)
                if (routes.Slots[k].Side >= 0) slots.Add(k);
        }

        public MineRailRoutes.RouteStat CargoStat(int room, int slot)
        {
            if (!cargoStats.TryGetValue((room, slot), out var stat))
                cargoStats[(room, slot)] = stat = MineRailRoutes.RouteStats(layout, room, slot, layout.startRoom, -1, Loaded);
            return stat;
        }

        public bool HaulFound(int room, int slot, int toRoom, int toSlot) => MineRailRoutes.HaulRoute(layout, room, slot, toRoom, toSlot, Empty) >= 0;

        public MineRailRoutes.RouteStat HaulStat(int room, int slot, int toRoom, int toSlot)
        {
            var key = (room, slot, toRoom, toSlot);
            if (!haulStats.TryGetValue(key, out var stat))
                haulStats[key] = stat = MineRailRoutes.RouteStats(layout, room, slot, toRoom, toSlot, Empty);
            return stat;
        }

        private int Pair(int a, int b)
        {
            if (!pairs.TryGetValue(a, out var distances)) pairs[a] = distances = DungeonGenerator.DistancesFrom(layout, a);
            return b >= 0 && b < distances.Length ? distances[b] : int.MaxValue;
        }

        private int Branch(int id) => id >= 0 && id < branch.Length ? branch[id] : -1;

        // 경유지 후보(시작 거리 ≥ 하한, 슬롯에서 시작 방 하역 단말기까지 적재 광차 레일 경로가 있음). 점수 = 시작 거리 + 우회 보너스 + 2갈래 1.
        private List<WaypointOption> Waypoints()
        {
            if (waypoints != null) return waypoints;
            waypoints = new List<WaypointOption>();
            var slots = new List<int>();
            foreach (var room in layout.rooms)
            {
                if (!Candidate(room) || Dist(room.id) < WaypointMinDistance) continue;
                UsableSlots(room, slots);
                foreach (int k in slots)
                {
                    if (MineRailRoutes.CargoRoute(layout, room.id, k, Loaded) < 0) continue;
                    var cargo = CargoStat(room.id, k);
                    if (!cargo.Found) continue;
                    float score = Dist(room.id) + (cargo.Detour ? so.routeDetourBonus : 0f) + (cargo.Routes >= 2 ? 1f : 0f);
                    waypoints.Add(new WaypointOption { room = room.id, slot = k, score = score, cargo = cargo });
                }
            }
            waypoints.Sort((a, b) => a.score != b.score ? b.score.CompareTo(a.score) : a.room != b.room ? a.room.CompareTo(b.room) : a.slot.CompareTo(b.slot));
            return waypoints;
        }

        // 경유지 w에 대한 소환 후보(경유지 방 제외, 외곽 점수 ≥ summonEdgeMin(필수), 슬롯에서 경유지 호퍼까지 빈 광차 레일 경로가 있음).
        private List<SummonOption> Summons(WaypointOption w)
        {
            if (w.summons != null) return w.summons;
            w.summons = new List<SummonOption>();
            var slots = new List<int>();
            foreach (var room in layout.rooms)
            {
                if (!Candidate(room) || room.id == w.room) continue;
                float edge = Edge(room);
                if (edge < so.summonEdgeMin - 1e-4f) continue;
                UsableSlots(room, slots);
                SummonOption option = null;
                foreach (int k in slots)
                {
                    if (!HaulFound(room.id, k, w.room, w.slot)) continue;
                    option ??= new SummonOption { room = room.id, edge = edge };
                    option.slots.Add(k);
                    if (HaulStat(room.id, k, w.room, w.slot).Choice) option.choiceSlots.Add(k);
                }
                if (option == null) continue;
                option.baseScore = so.summonEdgeWeight * edge + (room.links.Count == 1 ? so.summonDeadEndBonus : 0f) + .5f * Dist(room.id);
                w.summons.Add(option);
            }
            return w.summons;
        }

        /// <summary>한 완화 단계: 경유지 후보를 점수 순(첫째는 상위 2개 중 무작위)으로 보며 소환 count곳을 고른다. 실패하면 diagnosis에 사유.</summary>
        public bool TryStage(System.Random rng, int spacing, bool alternate, Plan plan, StringBuilder diagnosis)
        {
            int need = so.SummonCount;
            var all = Waypoints();
            var order = new List<WaypointOption>();
            foreach (var w in all) if (!alternate || w.cargo.Routes >= 2) order.Add(w);
            if (order.Count == 0)
            {
                diagnosis.Append($"경유지 후보가 없습니다(시작 거리 ≥ {WaypointMinDistance}/{Far}{(alternate ? " · 하역까지 2갈래" : string.Empty)} · 하역 단말기까지 레일 경로).");
                return false;
            }
            if (order.Count > 1)
            {
                int first = rng.Next(Mathf.Min(2, order.Count));
                if (first != 0) (order[0], order[first]) = (order[first], order[0]);
            }
            int bestSummons = 0;
            bool choiceMissing = false;
            var chosen = new List<SummonOption>();
            foreach (var w in order)
            {
                var candidates = Summons(w);
                bestSummons = Mathf.Max(bestSummons, candidates.Count);
                if (candidates.Count < need) continue;
                bool needChoice = so.requireRouteChoice && !w.cargo.Choice;
                if (needChoice && !candidates.Exists(c => c.HasChoice)) { choiceMissing = true; continue; }
                for (int attempt = 0; attempt < TriesPerLevel; attempt++)
                {
                    if (!TryGreedy(w, candidates, spacing, needChoice, need, rng, chosen)) continue;
                    plan.waypointRoom = w.room;
                    plan.waypointSlot = w.slot;
                    plan.summons.Clear();
                    bool choice = w.cargo.Choice;
                    foreach (var c in chosen)
                    {
                        // 노선 선택이 있는 구간의 슬롯을 먼저 쓴다(같은 방 안에서는 무작위).
                        var pool = c.HasChoice ? c.choiceSlots : c.slots;
                        plan.summons.Add((c.room, pool[rng.Next(pool.Count)]));
                        choice |= c.HasChoice;
                    }
                    if (so.requireRouteChoice && !choice) continue;   // 구성상 오지 않는다(첫 소환이 노선 선택 구간) — 지키기만 한다
                    return true;
                }
            }
            diagnosis.Append($"경유지 후보 {order.Count}곳 중 소환 {need}곳을 놓지 못했습니다(외곽 ≥ {so.summonEdgeMin:0.##}·경유지까지 레일 경로가 있는 소환 후보 최대 {bestSummons}곳, 소환 간격 ≥ {spacing}");
            if (choiceMissing) diagnosis.Append(", 노선 선택 구간이 있는 조합 없음");
            diagnosis.Append(").");
            return false;
        }

        // 소환 고르기: 서로 spacing 이상 떨어진 후보 중 점수(기본 점수 + 경유지·고른 소환과 다른 가지면 1) 상위 2개에서 무작위로 count곳이 찰 때까지.
        // 노선 선택이 필요하면(경유지 → 하역 구간에 없으면) 첫 소환을 노선 선택 구간이 있는 후보에서 고른다(조건을 푸는 것이 아니라 그 조건을 만족하는 후보로 이끈다).
        private bool TryGreedy(WaypointOption w, List<SummonOption> candidates, int spacing, bool needChoice, int need, System.Random rng, List<SummonOption> chosen)
        {
            chosen.Clear();
            var scored = new List<(SummonOption option, float score)>();
            while (chosen.Count < need)
            {
                scored.Clear();
                foreach (var c in candidates)
                {
                    if (chosen.Contains(c)) continue;
                    if (chosen.Count == 0 && needChoice && !c.HasChoice) continue;
                    int nearest = int.MaxValue;
                    bool newBranch = Branch(c.room) != Branch(w.room);
                    foreach (var other in chosen)
                    {
                        nearest = Mathf.Min(nearest, Pair(other.room, c.room));
                        if (Branch(other.room) == Branch(c.room)) newBranch = false;
                    }
                    if (chosen.Count > 0 && (nearest == int.MaxValue || nearest < spacing)) continue;
                    scored.Add((c, c.baseScore + (newBranch ? 1f : 0f)));
                }
                if (scored.Count == 0) return false;
                scored.Sort((a, b) => a.score != b.score ? b.score.CompareTo(a.score) : a.option.room.CompareTo(b.option.room));
                chosen.Add(scored[rng.Next(Mathf.Min(2, scored.Count))].option);
            }
            return true;
        }
    }
}
