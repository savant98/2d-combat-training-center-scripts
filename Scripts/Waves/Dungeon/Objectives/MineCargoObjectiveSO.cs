using System.Collections.Generic;
using System.Text;
using UnityEngine;

/// <summary>
/// 폐광 화물 운송 목표(2026-12-08 광차 P2 3단계, 사용자 결정 '시작 방 = 하역장'). 시작 방(하역 단말기·승강구)에서 1~3방 떨어진 전투 방의
/// 목표 슬롯에 화물 도크(PropMineCartDock — IDungeonObjectivePoint)를 방당 하나씩 세운다. 도크 광차의 화물을 하역 단말기에 내리면
/// 그 도크의 목표를 채운다(던전 광차 기록 MineCartFleet → DungeonManager.Mine). 기본은 모두 운송하면 시작 방 출구(승강구)가 열린다
/// (finish = ExitInStartRoom — 출구 Prefab을 연결하지 않으면 마지막 하역에서 바로 끝난다).
/// </summary>
/// <remarks>
/// 방 고르기는 레버와 같은 DungeonObjectiveRoomPicker(흩어 고르기·완화)를 쓰되 후보를 시작에서 maxStartDistance 안으로 줄인다.
/// 모자라면 한 칸씩 넓히고 완화 알림을 남긴다. 습격형 방(잠그지 않음)에 서므로 방 클리어를 막지 않는다(gatesRoomClear 끔).
/// 진행 번호(index)는 시작에서 가까운 도크부터 0, 1, 2…다(같은 거리면 방 id 순서).
/// 경로 보장(2026-12-09 P4): 광차는 되돌아가지 못하므로 도크가 어느 쪽으로 출발하는지가 중요하다. 템플릿 레일을 분석해(MineRailRoutes)
/// 도크에서 레일·출입구를 거쳐 시작 방 하역 단말기까지 실제로 갈 수 있는 슬롯만 후보로 센다. 먼저 '되돌아 나오기 없는 직통 경로'가 있는 슬롯만 보고,
/// 모자라면 막다른 정차 자리에서 내렸다 다시 타 반대로 나가는(입환) 경로도 허용한다(완화 알림).
/// 도크(4×3)는 슬롯(4×6)보다 낮아 바닥에 서도록 1.5칸 내려 세운다(SpawnOffsetFor — 완충기가 바닥선에 있어야 바닥 레일 끝에 붙는다).
/// 2차 재설계 R5(사용자 결정 2026-12-09 '빈 광차로 왕복'): 폐광 층은 dockPrefab에 적재 호퍼(DungeonPropMineCartHopper — PropMineCartDock 역할 Hopper,
/// 도크와 같은 4×3 기하)를 쓴다. 호퍼는 광차를 내지 않으므로 시작 방 출발대(하역장 차고)의 빈 광차가 호퍼까지 가야 한다 — 슬롯 후보는 출발대에서
/// 탑승해 갈 수 있는 자리(MineRailRoutes.DispatchRoute — 어디서든 되돌아 달림)이면서 돌아오는 경로(CargoRoute)가 있는 자리로 줄인다.
/// 옛 화물 도크(차고 역할 — 실은 광차를 냄)를 넣으면 나가는 길은 보지 않는다(회귀 호환).
/// 적재 광차 습격(R5 — 기본값 판단): 화물을 실은 광차가 있는 방의 적 구성(진입·재입장 순찰)은 escortAirScale·escortGroundScale로 비행 위주가 된다(DungeonManager.Mine).
/// </remarks>
[CreateAssetMenu(menuName = "Training/Dungeon Objective/Mine Cargo")]
public class MineCargoObjectiveSO : DungeonObjectiveSO
{
    [Tooltip("목표 슬롯에 세울 Prefab: 적재 호퍼(DungeonPropMineCartHopper — 빈 광차 왕복) 또는 옛 화물 도크(DungeonPropMineCartDock — 실은 광차를 냄).")]
    public GameObject dockPrefab;
    [Tooltip("놓을 화물 도크 수(= 운송할 화물 수).")]
    [Min(1)] public int count = 3;
    [Tooltip("도크 방이 시작 방(하역장)에서 떨어져야 하는 최소 BFS 거리.")]
    [Min(1)] public int minStartDistance = 1;
    [Tooltip("도크 방이 시작 방에서 떨어질 수 있는 최대 BFS 거리(이 안의 방이 모자라면 한 칸씩 넓힌다).")]
    [Min(1)] public int maxStartDistance = 3;
    [Tooltip("도크 방끼리의 최소 BFS 거리(모자라면 1까지 완화).")]
    [Min(1)] public int minSpacing = 2;
    [Tooltip("휴식 방(Rest 꼬리표)에도 놓을지.")]
    public bool allowRestRooms = false;
    [Tooltip("덧붙인 방(고리·추가 노드)에도 놓을지.")]
    public bool allowAppendedNodes = true;

    [Header("적재 광차 습격(2차 재설계 R5 — 기본값 판단)")]
    [Tooltip("화물을 실은 광차가 있는 방의 적 구성(진입·재입장 순찰)에서 공중 종류 가중치에 곱하는 값 — 작은 비행 적 위주로 광차를 노린다.")]
    [Min(0f)] public float escortAirScale = 4f;
    [Tooltip("같은 구성에서 지상 종류 가중치에 곱하는 값.")]
    [Min(0f)] public float escortGroundScale = .25f;

    /// <summary>화물 도크 높이(칸 — Prop 카탈로그 DungeonPropMineCartDock 4×3). 슬롯(4×6)보다 낮아 바닥에 서도록 내린다.</summary>
    public const int DockHeight = 3;
    /// <summary>경로 확인 완화 알림의 머리(Verify가 센다).</summary>
    public const string ShuntNote = DungeonObjectiveRoomPicker.RelaxedNote + " 화물 경로";
    private static readonly WaveDeviceSetting[] SideZero = { new WaveDeviceSetting(PropMineCartDock.SideKey, 0f) };

    // 새 에셋·실행 중 만든 인스턴스의 기본값(기반 클래스의 레버 문구 대신). 저장된 에셋은 직렬화 값이 덮는다.
    public MineCargoObjectiveSO()
    {
        title = "화물 운송";
        shortLabel = "CARGO";
        exitTitle = "승강구로 이동";
        exitShortLabel = "HATCH";
        finish = DungeonObjectiveFinish.ExitInStartRoom;
        gatesRoomClear = false;
    }

    /// <summary>도크를 슬롯 바닥에 세운다(슬롯 루트 = 4×6 가운데 → 도크 루트 = 4×3 가운데).</summary>
    public override Vector2 SpawnOffsetFor(int index) => new Vector2(0f, (DockHeight - DungeonObjectiveSlot.Size.y) * .5f);

    /// <summary>슬롯에 선 도크의 기하: 슬롯 루트 → 도크 루트 보정, 완충기 0번 쪽 바닥선(도크 루트 기준), 정차 간격. 도크 Prefab이 없으면 기본값과 false.</summary>
    public bool TryGetDockGeometry(out Vector2 offset, out Vector2 bufferLocal0, out float stopGap)
    {
        offset = SpawnOffsetFor(0);
        return DockGeometry(dockPrefab, out bufferLocal0, out stopGap);
    }

    /// <summary>
    /// 진행 번호 index 목표에 세울 도크의 기하(폐광 3차 X16 — 파생 목표가 번호마다 다른 Prefab을 세울 때). 기본은 index의 SpawnOffsetFor와
    /// PrefabFor(index)를 읽으므로 이 형(모든 번호가 dockPrefab)에서는 index 없는 판과 같은 값이다. Prefab이 없으면 기본값과 false.
    /// </summary>
    public virtual bool TryGetDockGeometry(int index, out Vector2 offset, out Vector2 bufferLocal0, out float stopGap)
    {
        offset = SpawnOffsetFor(index);
        return DockGeometry(PrefabFor(index), out bufferLocal0, out stopGap);
    }

    /// <summary>도크 Prefab에서 완충기 0번 쪽 바닥선(루트 기준)과 정차 간격을 읽는다(검사기·분석기 공용). 없으면 기본값과 false.</summary>
    public static bool DockGeometry(GameObject dock, out Vector2 bufferLocal0, out float stopGap)
    {
        bufferLocal0 = new Vector2(-1.5f, -1.5f);
        stopGap = 1.4f;
        if (dock == null || !dock.TryGetComponent(out PropMineCartDock prop)) return false;
        bufferLocal0 = prop.StopLocal(SideZero, out _);
        stopGap = prop.StopGap;
        return true;
    }

    public override bool TryPlace(DungeonObjectivePlanContext context, System.Random rng, List<DungeonObjectiveAssignment> result, StringBuilder notes)
    {
        result.Clear();
        string label = string.IsNullOrEmpty(title) ? name : title;
        if (dockPrefab == null)
        {
            notes?.AppendLine($"[목표] {name}: 화물 도크 Prefab(dockPrefab)이 비어 있어 배치하지 않았습니다.");
            return false;
        }
        if (context == null || context.layout == null || rng == null)
        {
            notes?.AppendLine($"[목표] {label}: 던전 배치가 없습니다.");
            return false;
        }
        var fromStart = context.distanceFromStart ?? System.Array.Empty<int>();
        int Dist(int id) => id >= 0 && id < fromStart.Length ? fromStart[id] : -1;
        int far = 0;
        foreach (var room in context.layout.rooms)
            if (room != null) far = Mathf.Max(far, Dist(room.id));
        int low = Mathf.Max(1, minStartDistance), high = Mathf.Max(low, maxStartDistance);
        var rules = new DungeonObjectiveRoomPicker.Rules
        {
            count = Mathf.Max(1, count),
            minStartDistance = low,
            startDistanceRatio = 0f,
            minSpacing = Mathf.Max(1, minSpacing),
            allowRestRooms = allowRestRooms,
            allowAppendedNodes = allowAppendedNodes,
        };
        // 슬롯마다 시작 방 하역 단말기까지 가는 경로의 되돌아 나오기 최소 횟수(−1 = 경로 없음).
        var routes = RouteCosts(context.layout);
        var picks = new List<DungeonObjectiveRoomPicker.Pick>();
        var attempt = new StringBuilder();
        // 1차 = 직통 경로(되돌아 나오기 0회) 슬롯만, 2차 = 입환 경로도 허용.
        for (int pass = 0; pass < 2; pass++)
        {
            int allowed = pass == 0 ? 0 : int.MaxValue;
            var usable = new Dictionary<int, List<int>>();
            foreach (var pair in routes)
            {
                List<int> list = null;
                for (int k = 0; k < pair.Value.Length; k++)
                    if (pair.Value[k] >= 0 && pair.Value[k] <= allowed) (list ??= new List<int>()).Add(k);
                if (list != null) usable[pair.Key] = list;
            }
            for (int limit = high; ; limit++)
            {
                int cap = limit;
                // 시작에서 cap칸보다 먼 방·경로가 없는 슬롯은 없는 것으로 보고 고른다(고르기 규칙·완화는 레버와 같다).
                var scoped = new DungeonObjectivePlanContext
                {
                    layout = context.layout,
                    distanceFromStart = context.distanceFromStart,
                    appendedFrom = context.appendedFrom,
                    slotCount = room => room != null && Dist(room.id) <= cap && usable.TryGetValue(room.id, out var list) ? list.Count : 0,
                };
                attempt.Clear();
                if (DungeonObjectiveRoomPicker.TryPick(scoped, rng, rules, picks, attempt, label))
                {
                    notes?.Append(attempt);
                    if (limit > high)
                        notes?.AppendLine($"{DungeonObjectiveRoomPicker.RelaxedNote} {label}: 시작에서 {high}칸 안의 도크 방이 모자라 {limit}칸까지 넓혔습니다.");
                    if (pass > 0)
                        notes?.AppendLine($"{ShuntNote} {label}: 직통 경로가 있는 도크 자리가 모자라 막다른 정차 자리에서 되돌아 나오는 경로도 허용했습니다.");
                    for (int i = 0; i < picks.Count; i++)
                        result.Add(new DungeonObjectiveAssignment { room = picks[i].room, slot = usable[picks[i].room][picks[i].slot], index = i });
                    return true;
                }
                if (limit >= far) break;
            }
            if (pass == 1)
            {
                notes?.Append(attempt);
                int direct = 0, any = 0;
                foreach (var pair in routes)
                {
                    bool d = false, a = false;
                    foreach (int cost in pair.Value) { d |= cost == 0; a |= cost >= 0; }
                    if (d) direct++;
                    if (a) any++;
                }
                notes?.AppendLine(UsesHopper
                    ? $"[목표] {label}: 시작 방 출발대에서 탑승해 갈 수 있고 하역 단말기까지 돌아오는 레일 경로가 있는 호퍼 자리가 있는 방이 모자랍니다(직통 {direct}곳·입환 포함 {any}곳, 필요 {rules.count}곳)."
                    : $"[목표] {label}: 시작 방 하역 단말기까지 레일로 갈 수 있는 도크 자리가 있는 방이 모자랍니다(직통 {direct}곳·입환 포함 {any}곳, 필요 {rules.count}곳).");
            }
        }
        return false;
    }

    /// <summary>목표 Prefab이 적재 호퍼인지(빈 광차 왕복 — 출발대에서 나가는 길도 본다).</summary>
    public bool UsesHopper => dockPrefab != null && dockPrefab.TryGetComponent(out PropMineCartDock prop) && prop.IsHopper;

    // 전투 방마다 슬롯별 경로 비용(되돌아 나오기 최소 횟수, −1 = 없음). 템플릿 분석은 이 배치 안에서만 기억한다.
    // 호퍼면 시작 방 출발대에서 탑승해 그 슬롯까지 갈 수 없는 자리도 −1이다(DispatchRoute).
    private Dictionary<int, int[]> RouteCosts(DungeonLayout layout)
    {
        var costs = new Dictionary<int, int[]>();
        bool hopper = UsesHopper;
        TryGetDockGeometry(out var offset, out var buffer, out _);
        // 옛 화물 목표 경로(DispatchRoute·CargoRoute)는 옛 끊긴 레일 속도 {13, 21}(속도 인자 없는 Analyze)로 분석한다. 설계 X15의 'DispatchRoute = 빈 광차 속도'
        // 전환은 G5b에서 보류했다 — 이 목표는 비루프 회귀 고정물이라 기대값(D58)을 그대로 두고, 루프 층은 DispatchRoute를 쓰지 않는다(G9·C에서 다시 정함).
        var cache = new Dictionary<DungeonRoomTemplateSO, MineRailRoutes>();
        MineRailRoutes RoutesOf(DungeonRoomNode room)
        {
            if (room == null || room.template == null) return null;
            if (!cache.TryGetValue(room.template, out var analysed))
                cache[room.template] = analysed = MineRailRoutes.Analyze(room.template, offset, buffer, out _);
            return analysed;
        }
        foreach (var room in layout.rooms)
        {
            if (room == null || room.kind != DungeonRoomKind.Combat) continue;
            var routes = RoutesOf(room);
            if (routes == null || routes.Slots.Count == 0) continue;
            var slotCosts = new int[routes.Slots.Count];
            for (int k = 0; k < slotCosts.Length; k++)
                slotCosts[k] = routes.Slots[k].Side < 0 || hopper && !MineRailRoutes.DispatchRoute(layout, room.id, k, RoutesOf)
                    ? -1 : MineRailRoutes.CargoRoute(layout, room.id, k, RoutesOf);
            costs[room.id] = slotCosts;
        }
        return costs;
    }

    public override GameObject PrefabFor(int index) => dockPrefab;
}
