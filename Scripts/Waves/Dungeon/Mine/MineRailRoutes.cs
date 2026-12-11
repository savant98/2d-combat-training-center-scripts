using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 폐광 템플릿 레일 경로 분석(2026-12-09 P4 — 사용자 보고 '도착한 곳이 새 던전이 아님'으로 폐광 템플릿을 만들며 추가).
/// 템플릿 맵 층 자료(레일 Prop 배치 설정·출입구·목표 슬롯·하역 단말기)만으로, 실행 중 레일 망(MineRailNetwork)과 같은 규칙으로
/// '어디서 출발한 광차가 어디까지 갈 수 있는지'를 계산한다(Scene·물리 없음 — 방 로컬 좌표).
/// - 규칙은 MineRailNetwork를 그대로 따른다: 끝점 묶기·가운데 합류(JoinTolerance), 막다른 끝에 장치 붙이기(출입구 포트 MineRailDoorPort.Reach,
///   그 밖 StopTolerance — 가장 가까운 빈 끝), 갈래 방향(LookAhead칸 앞), 꺾임 한계(MinTurnDot), 고르기(↑ 가장 위·↓ 가장 아래·입력 없음 가장 곧게).
/// - 광차는 되돌아가지 못하므로 '도크가 어느 쪽으로 출발하는지'가 중요하다. 목표로 선 도크는 완충기 0번 쪽 → 1번 쪽 순서로 레일 막다른 끝이 닿는 쪽을
///   고른다(PropMineCartDock.ResolveObjectiveSide) — 여기서도 같은 순서로 정한다.
/// - 도달: 갈림 마디에서 ↑·↓·입력 없음 세 가지를 모두 따라간다(탑승한 Player가 고를 수 있는 갈래). 장치 없는 막다른 끝(끊긴 레일)과 급하게 꺾여
///   이어지지 못하는 마디에서는 광차가 공중으로 튀어 나가므로, 대표 속도 두 가지(FlightSpeeds)로 포물선을 그려 둘 다 같은 레일에 내려앉을 때만 이어 간다
///   (지형 충돌은 보지 않는다 — 템플릿 검사 M3이 레일 위 공간을 따로 본다).
/// - 목표가 배정되지 않은 슬롯도 정차 자리다: 던전이 그 자리에 도크 대신 정차 장치를 올린다(MineCartFleet — 슬롯 정차). 그래서 슬롯 끝은 열린 끝이 아니다.
/// - 템플릿 맵 층에 직접 놓은 광차 도크(차고 — 2차 재설계 R5: 하역장에서 부서진 광차를 다시 세우는 자리)도 정차 자리다. 실행 중에는 도크가 생성될 때
///   스스로 레일 망에 정차 자리로 등록한다(PropMineCartDock) — 여기서는 배치 설정 dockSide의 완충기 자리로 붙인다.
/// - 탑승 도달(2차 재설계 R5): 빈 광차는 Player가 타고 몰아 레일 어디서든 되돌아 달릴 수 있다(사용자 결정 '반대 방향키 유지'). 출발대 → 호퍼의
///   나가는 길은 이 규칙으로 본다(RiderReachFrom·DispatchRoute — 끊긴 레일 포물선만 한 방향).
/// - 쓰는 곳: 화물 목표(MineCargoObjectiveSO.TryPlace — 도크에서 시작 방 하역 단말기까지 실제로 갈 수 있는 슬롯만 고름, 호퍼면 출발대에서 갈 수 있는지도),
///   폐광 템플릿 검사(DungeonTemplateValidation.RulesMine — M1~M4).
/// - 폐광 3차(G5b): 끊긴 레일 포물선 속도를 고르는 Analyze 오버로드(X15 — 빈 광차·적재 광차 구간 분리, 옛 경로는 {13, 21} 그대로),
///   소환 → 경유지 경로(HaulRoute)와 구간 경로 지표(RouteStats — 갈래 수·railHops·walkHops, 노선 선택 필수 조건 X27)를 더했다(루프 목표 MineHaulObjectiveSO).
/// </summary>
public sealed class MineRailRoutes
{
    /// <summary>막다른 끝에 붙은 장치 종류.</summary>
    public enum StopKind { None = 0, Door = 1, Slot = 2, Terminal = 3, Dock = 4 }

    /// <summary>끊긴 레일 포물선에 쓰는 대표 속도(칸/초 — 광차 최고 속도 21과 출발 직후 정도).</summary>
    public static readonly float[] FlightSpeeds = { 13f, 21f };

    /// <summary>
    /// 광차 규칙의 화물 상태별 끊긴 레일 포물선 대표 속도(폐광 3차 G3 — 설계 A3 3.9). rules가 null이면 옛 FlightSpeeds {13, 21}(옛 회귀 보존).
    /// 빈 광차 (15.9, 25.7), 적재 광차 (5.1, 8.2). 노선별 호출부 교체는 G5b·G9가 한다(여기서는 함수만 더한다).
    /// </summary>
    public static float[] FlightSpeedsFor(MineCartRulesSO rules, bool loaded)
    {
        if (rules == null) return (float[])FlightSpeeds.Clone();
        Vector2 speeds = rules.FlightSpeeds(loaded);
        return new[] { speeds.x, speeds.y };
    }
    /// <summary>광차 공중 중력(칸/초² — MineCart.airGravity와 같다).</summary>
    public const float AirGravity = -55f;
    private const float FlightStep = .02f, FlightTime = 3f, MaxFall = 40f;

    /// <summary>레일 하나(방 로컬 다각선).</summary>
    public sealed class Track
    {
        public readonly Vector2[] Points;
        public readonly float Length;
        /// <summary>맵 층 항목 번호(검사 알림용).</summary>
        public readonly int SpawnIndex;
        internal readonly List<(float at, Node node)> Stations = new List<(float at, Node node)>();
        internal Track(Vector2[] points, int spawnIndex)
        {
            Points = points;
            SpawnIndex = spawnIndex;
            Length = MineRailPath.Length(points);
        }
        public Vector2 PointAt(float distance) => MineRailPath.PointAt(Points, distance, out _);
        public Vector2 PointAt(float distance, out Vector2 tangent) => MineRailPath.PointAt(Points, distance, out tangent);
        internal Node NextNode(float from, int direction, out float at)
        {
            at = direction > 0 ? Length : 0f;
            if (direction > 0)
            {
                for (int i = 0; i < Stations.Count; i++)
                    if (Stations[i].at > from + 1e-4f) { at = Stations[i].at; return Stations[i].node; }
            }
            else
            {
                for (int i = Stations.Count - 1; i >= 0; i--)
                    if (Stations[i].at < from - 1e-4f) { at = Stations[i].at; return Stations[i].node; }
            }
            return null;
        }
    }

    /// <summary>레일이 만나는 자리.</summary>
    public sealed class Node
    {
        public readonly Vector2 Position;
        internal readonly List<(Track track, float distance)> Ports = new List<(Track track, float distance)>();
        public StopKind Kind { get; internal set; }
        /// <summary>장치 번호(출입구 소켓·슬롯 순번·단말기 순번).</summary>
        public int StopIndex { get; internal set; } = -1;
        internal Node(Vector2 position) { Position = position; }
        public int PortCount => Ports.Count;
        public bool IsDeadEnd => Ports.Count == 1 && (Ports[0].distance <= 1e-3f || Ports[0].distance >= Ports[0].track.Length - 1e-3f);
        internal bool Has(Track track)
        {
            foreach (var port in Ports) if (port.track == track) return true;
            return false;
        }
    }

    private struct Cursor
    {
        public Track Track;
        public float Distance;
        public int Direction;
        public Vector2 Heading
        {
            get
            {
                Track.PointAt(Distance, out var tangent);
                return tangent * (Direction >= 0 ? 1f : -1f);
            }
        }
    }

    /// <summary>한 출발점에서 갈 수 있는 곳.</summary>
    public struct Reach
    {
        /// <summary>닿는 출입구(소켓 번호 비트).</summary>
        public int Doors;
        /// <summary>닿는 하역 단말기(단말기 순번 비트).</summary>
        public int Terminals;
        /// <summary>닿는 슬롯 정차 자리(슬롯 순번 비트).</summary>
        public int Slots;
        /// <summary>내려앉을 곳이 분명하지 않은 끊긴 레일·급한 꺾임에 닿을 수 있는지(그 너머는 세지 않았다).</summary>
        public bool Uncertain;
        public bool Has(int door) => door >= 0 && door < 31 && (Doors & (1 << door)) != 0;
        public bool AnyTerminal => Terminals != 0;
    }

    /// <summary>출입구 하나(TryReadDoors 순서 = 소켓 번호).</summary>
    public struct DoorInfo
    {
        public DungeonDoorSide Side;
        /// <summary>출입구 포트 기준점(파인 칸 가운데 x, 바닥선 — 방 로컬).</summary>
        public Vector2 Port;
        public bool Attached;
        public Reach Reach;
    }

    /// <summary>목표 슬롯 하나(템플릿 맵 층의 DungeonObjectiveSlot 순서 = 목표 슬롯 번호).</summary>
    public struct SlotInfo
    {
        public int SpawnIndex;
        /// <summary>도크가 고를 완충기 방향(0 = 완충기 왼쪽·오른쪽으로 출발, 1 = 반대, −1 = 레일 끝이 닿지 않음).</summary>
        public int Side;
        public Vector2 Buffer0, Buffer1;
        public Reach Reach;
    }

    /// <summary>하역 단말기 하나(템플릿 맵 층 순서).</summary>
    public struct TerminalInfo
    {
        public int SpawnIndex;
        public Vector2 Buffer;
        public bool Attached;
    }

    /// <summary>템플릿에 직접 놓은 광차 도크 하나(차고 — 맵 층 순서).</summary>
    public struct DockInfo
    {
        public int SpawnIndex;
        public Vector2 Buffer;
        /// <summary>출발 방향(+1 오른쪽·−1 왼쪽 — 배치 설정 dockSide).</summary>
        public int Direction;
        public bool Attached;
        public Reach Reach;
    }

    /// <summary>끊긴 레일·급한 꺾임에서 튀어 나간 자리와 결과(검사 알림용).</summary>
    public struct Jump
    {
        public Vector2 From;
        public bool Lands;
        public Vector2 To;
    }

    private readonly List<Track> tracks = new List<Track>();
    private readonly List<Node> nodes = new List<Node>();
    // 끊긴 레일 포물선 대표 속도(분석할 때 고른다 — 기본은 옛 FlightSpeeds).
    private float[] flightSpeeds = FlightSpeeds;
    /// <summary>이 분석이 쓴 끊긴 레일 포물선 대표 속도(칸/초 — 검사용).</summary>
    public IReadOnlyList<float> Speeds => flightSpeeds;
    public readonly List<DoorInfo> Doors = new List<DoorInfo>();
    public readonly List<SlotInfo> Slots = new List<SlotInfo>();
    public readonly List<TerminalInfo> Terminals = new List<TerminalInfo>();
    public readonly List<DockInfo> Docks = new List<DockInfo>();
    public readonly List<Jump> Jumps = new List<Jump>();
    /// <summary>장치가 붙지 않은 막다른 끝(끊긴 레일 — 포물선 결과는 Jumps).</summary>
    public readonly List<Vector2> OpenEnds = new List<Vector2>();
    /// <summary>둘 이상의 장치가 같은 막다른 끝을 노리는 자리(실행 순서에 따라 붙는 장치가 달라질 수 있음).</summary>
    public readonly List<Vector2> Contested = new List<Vector2>();

    public IReadOnlyList<Track> Tracks => tracks;
    public IReadOnlyList<Node> Nodes => nodes;
    public bool HasRails => tracks.Count > 0;

    /// <summary>
    /// 슬롯에 선 화물 도크의 완충기 두 자리(방 로컬). slotRoot = 슬롯 표식 루트(4×6 차지 칸 가운데), dockOffset = 목표 실물을 세울 때 더하는 자리
    /// (MineCargoObjectiveSO.SpawnOffsetFor), bufferLocal0 = 도크 완충기 0번 쪽 바닥선(도크 루트 기준 — PropMineCartDock.StopLocal).
    /// </summary>
    public static void SlotBuffers(Vector2 slotRoot, Vector2 dockOffset, Vector2 bufferLocal0, out Vector2 side0, out Vector2 side1)
    {
        Vector2 root = slotRoot + dockOffset;
        side0 = root + bufferLocal0;
        side1 = root + new Vector2(-bufferLocal0.x, bufferLocal0.y);
    }

    /// <summary>
    /// 템플릿을 분석한다. dockOffset·dockBufferLocal은 화물 도크 기준(MineCargoObjectiveSO.TryGetDockGeometry 또는 도크 Prefab에서 읽는다).
    /// 맵 층·출입구를 읽지 못하면 null과 사유.
    /// </summary>
    public static MineRailRoutes Analyze(DungeonRoomTemplateSO template, Vector2 dockOffset, Vector2 dockBufferLocal, out string error)
        => Analyze(template, dockOffset, dockBufferLocal, null, out error);

    /// <summary>
    /// 템플릿을 분석한다(폐광 3차 X15 — 끊긴 레일 포물선 대표 속도를 고른다). flightSpeeds가 null이거나 비면 옛 FlightSpeeds {13, 21}이다
    /// (위 오버로드 — 옛 회귀 고정 경로). 빈 광차 구간은 FlightSpeedsFor(rules, false), 적재 구간은 FlightSpeedsFor(rules, true)를 넘긴다.
    /// </summary>
    public static MineRailRoutes Analyze(DungeonRoomTemplateSO template, Vector2 dockOffset, Vector2 dockBufferLocal, float[] flightSpeeds, out string error)
    {
        error = null;
        if (template == null) { error = "템플릿이 없습니다."; return null; }
        var map = template.MapLayer;
        if (map == null) { error = "맵 층(Wave 1)이 없습니다."; return null; }
        var sockets = new List<DungeonDoorSocket>();
        if (!template.TryReadDoors(sockets, out error)) return null;
        var routes = new MineRailRoutes();
        if (flightSpeeds != null && flightSpeeds.Length > 0) routes.flightSpeeds = (float[])flightSpeeds.Clone();
        var objects = map.spawnObjects ?? Array.Empty<WaveSpawnInfo>();
        var stops = new List<(StopKind kind, int index, Vector2 point, float tolerance)>();

        // 1) 장치·레일 모으기(실행 중 등록 순서와 같게: 단말기 → 슬롯 정차·도크 → 출입구 포트).
        for (int i = 0; i < objects.Length; i++)
        {
            var info = objects[i];
            if (info?.prefab == null) continue;
            if (info.prefab.TryGetComponent(out PropMineRail rail))
            {
                if (!rail.TryGetPath(info.deviceSettings, out var local) || local == null || local.Length < MineRailPath.MinPoints) continue;
                var points = new Vector2[local.Length];
                for (int p = 0; p < local.Length; p++) points[p] = info.spawnPosition + local[p];
                var track = new Track(points, i);
                if (track.Length >= .25f) routes.tracks.Add(track);
            }
            else if (info.prefab.TryGetComponent(out PropMineCartTerminal terminal))
            {
                var buffer = info.spawnPosition + terminal.StopLocal(info.deviceSettings, out _);
                stops.Add((StopKind.Terminal, routes.Terminals.Count, buffer, MineRailNetwork.StopTolerance));
                routes.Terminals.Add(new TerminalInfo { SpawnIndex = i, Buffer = buffer });
            }
            else if (info.prefab.TryGetComponent(out PropMineCartDock dock))
            {
                var buffer = info.spawnPosition + dock.StopLocal(info.deviceSettings, out int direction);
                stops.Add((StopKind.Dock, routes.Docks.Count, buffer, MineRailNetwork.StopTolerance));
                routes.Docks.Add(new DockInfo { SpawnIndex = i, Buffer = buffer, Direction = direction });
            }
            else if (info.prefab.GetComponent<DungeonObjectiveSlot>() != null)
            {
                SlotBuffers(info.spawnPosition, dockOffset, dockBufferLocal, out var b0, out var b1);
                routes.Slots.Add(new SlotInfo { SpawnIndex = i, Side = -1, Buffer0 = b0, Buffer1 = b1 });
            }
        }
        foreach (var socket in sockets)
            routes.Doors.Add(new DoorInfo { Side = socket.side, Port = new Vector2(socket.position.x, socket.floorY) });

        // 2) 마디(끝점 묶기 → 가운데 합류) — MineRailNetwork.Build와 같은 순서.
        foreach (var track in routes.tracks)
        {
            routes.AttachEnd(track, 0f);
            routes.AttachEnd(track, track.Length);
        }
        int endNodes = routes.nodes.Count;
        for (int n = 0; n < endNodes; n++)
        {
            var node = routes.nodes[n];
            foreach (var track in routes.tracks)
            {
                if (node.Has(track)) continue;
                float s = MineRailPath.Closest(track.Points, node.Position, out float sqr);
                float join = MineRailNetwork.JoinTolerance;
                if (sqr > join * join || s <= join || s >= track.Length - join) continue;
                node.Ports.Add((track, s));
                track.Stations.Add((s, node));
            }
        }

        // 3) 슬롯 도크 방향(0번 쪽 → 1번 쪽 순서로 빈 막다른 끝이 닿는 쪽 — 단말기가 먼저 붙은 끝은 빼고 본다).
        foreach (var stop in stops) routes.Bind(stop.kind, stop.index, stop.point, stop.tolerance);
        for (int k = 0; k < routes.Slots.Count; k++)
        {
            var slot = routes.Slots[k];
            if (routes.FreeDeadEnd(slot.Buffer0, MineRailNetwork.StopTolerance) != null) slot.Side = 0;
            else if (routes.FreeDeadEnd(slot.Buffer1, MineRailNetwork.StopTolerance) != null) slot.Side = 1;
            routes.Slots[k] = slot;
            if (slot.Side >= 0) routes.Bind(StopKind.Slot, k, slot.Side == 0 ? slot.Buffer0 : slot.Buffer1, MineRailNetwork.StopTolerance);
        }
        // 출입구 포트는 파인 칸 전체(Reach)를 본다.
        for (int d = 0; d < routes.Doors.Count; d++)
            routes.Bind(StopKind.Door, d, routes.Doors[d].Port, Mathf.Max(MineRailNetwork.StopTolerance, MineRailDoorPort.Reach));
        foreach (var track in routes.tracks) track.Stations.Sort((a, b) => a.at.CompareTo(b.at));

        // 4) 붙음·열린 끝 정리.
        foreach (var node in routes.nodes)
        {
            if (!node.IsDeadEnd) continue;
            switch (node.Kind)
            {
                case StopKind.Door: { var door = routes.Doors[node.StopIndex]; door.Attached = true; routes.Doors[node.StopIndex] = door; break; }
                case StopKind.Terminal: { var t = routes.Terminals[node.StopIndex]; t.Attached = true; routes.Terminals[node.StopIndex] = t; break; }
                case StopKind.Dock: { var k = routes.Docks[node.StopIndex]; k.Attached = true; routes.Docks[node.StopIndex] = k; break; }
                case StopKind.None: routes.OpenEnds.Add(node.Position); break;
            }
        }

        // 5) 출발점마다 도달 범위.
        for (int d = 0; d < routes.Doors.Count; d++)
        {
            var door = routes.Doors[d];
            if (!door.Attached) continue;
            door.Reach = routes.ReachFrom(routes.StopNode(StopKind.Door, d));
            routes.Doors[d] = door;
        }
        for (int k = 0; k < routes.Slots.Count; k++)
        {
            var slot = routes.Slots[k];
            if (slot.Side < 0) continue;
            slot.Reach = routes.ReachFrom(routes.StopNode(StopKind.Slot, k));
            routes.Slots[k] = slot;
        }
        for (int k = 0; k < routes.Docks.Count; k++)
        {
            var garage = routes.Docks[k];
            if (!garage.Attached) continue;
            garage.Reach = routes.ReachFrom(routes.StopNode(StopKind.Dock, k));
            routes.Docks[k] = garage;
        }
        return routes;
    }

    private void AttachEnd(Track track, float s)
    {
        Vector2 at = track.PointAt(s);
        Node node = null;
        float join = MineRailNetwork.JoinTolerance;
        foreach (var other in nodes)
            if ((other.Position - at).sqrMagnitude <= join * join) { node = other; break; }
        if (node == null)
        {
            node = new Node(at);
            nodes.Add(node);
        }
        node.Ports.Add((track, s));
        track.Stations.Add((s, node));
    }

    // 장치를 가장 가까운 빈 막다른 끝에 붙인다(MineRailNetwork.Build 3단계). 가까운 빈 끝이 둘 이상의 장치 범위에 들면 Contested에 남긴다.
    private void Bind(StopKind kind, int index, Vector2 point, float tolerance)
    {
        Node best = null;
        float bestSqr = tolerance * tolerance;
        foreach (var node in nodes)
        {
            if (!node.IsDeadEnd) continue;
            float sqr = (node.Position - point).sqrMagnitude;
            if (sqr > tolerance * tolerance) continue;
            if (node.Kind != StopKind.None) { if (!Contested.Contains(node.Position)) Contested.Add(node.Position); continue; }
            if (sqr <= bestSqr) { bestSqr = sqr; best = node; }
        }
        if (best == null) return;
        best.Kind = kind;
        best.StopIndex = index;
    }

    private Node FreeDeadEnd(Vector2 point, float tolerance)
    {
        Node best = null;
        float bestSqr = tolerance * tolerance;
        foreach (var node in nodes)
        {
            if (!node.IsDeadEnd || node.Kind != StopKind.None) continue;
            float sqr = (node.Position - point).sqrMagnitude;
            if (sqr <= bestSqr) { bestSqr = sqr; best = node; }
        }
        return best;
    }

    private Node StopNode(StopKind kind, int index)
    {
        foreach (var node in nodes) if (node.Kind == kind && node.StopIndex == index && node.IsDeadEnd) return node;
        return null;
    }

    // 장치가 붙은 막다른 끝에서 안쪽으로 출발해 갈 수 있는 곳(MineRailNetwork.TryFindStop → Advance를 갈래마다 따라간다).
    private Reach ReachFrom(Node origin)
    {
        var reach = new Reach();
        if (origin == null || origin.Ports.Count == 0) return reach;
        var start = origin.Ports[0];
        var frontier = new Stack<Cursor>();
        frontier.Push(new Cursor { Track = start.track, Distance = start.distance, Direction = start.distance <= 1e-3f ? 1 : -1 });
        var seen = new HashSet<(Track, int, Node)>();
        var landed = new HashSet<(Track, int, int)>();
        int guard = 0;
        while (frontier.Count > 0 && guard++ < 4096)
        {
            var cursor = frontier.Pop();
            var next = cursor.Track.NextNode(cursor.Distance, cursor.Direction, out float at);
            if (next == null) continue;
            if (!seen.Add((cursor.Track, cursor.Direction, next))) continue;
            var arriving = new Cursor { Track = cursor.Track, Distance = at, Direction = cursor.Direction };
            if (next.IsDeadEnd)
            {
                switch (next.Kind)
                {
                    case StopKind.Door: reach.Doors |= 1 << next.StopIndex; break;
                    case StopKind.Terminal: reach.Terminals |= 1 << next.StopIndex; break;
                    case StopKind.Slot: reach.Slots |= 1 << next.StopIndex; break;
                    case StopKind.Dock: break; // 차고 도크 완충기에 멈춘다(튀어 나가지 않음).
                    default: Fly(arriving, frontier, landed, ref reach); break;
                }
                continue;
            }
            bool any = false;
            for (int lane = -1; lane <= 1; lane++)
            {
                if (!Choose(next, arriving, lane, out var chosen)) continue;
                any = true;
                frontier.Push(chosen);
            }
            if (!any) Fly(arriving, frontier, landed, ref reach);
        }
        return reach;
    }

    // MineRailNetwork.Choose와 같은 식.
    private static bool Choose(Node node, Cursor arriving, int lane, out Cursor chosen)
    {
        chosen = default;
        float look = MineRailNetwork.LookAhead;
        Vector2 arrive = node.Position - arriving.Track.PointAt(arriving.Distance - arriving.Direction * look);
        if (arrive.sqrMagnitude < 1e-6f) arrive = arriving.Heading;
        arrive.Normalize();
        float best = float.NegativeInfinity;
        bool found = false;
        foreach (var port in node.Ports)
            for (int direction = -1; direction <= 1; direction += 2)
            {
                bool atStart = port.distance <= 1e-3f, atEnd = port.distance >= port.track.Length - 1e-3f;
                if (direction > 0 && atEnd) continue;
                if (direction < 0 && atStart) continue;
                if (port.track == arriving.Track && direction == -arriving.Direction && Mathf.Abs(port.distance - arriving.Distance) < 1e-3f) continue;
                Vector2 ahead = port.track.PointAt(port.distance + direction * look) - node.Position;
                if (ahead.sqrMagnitude < 1e-6f) continue;
                ahead.Normalize();
                float straight = Vector2.Dot(ahead, arrive);
                if (straight < MineRailNetwork.MinTurnDot) continue;
                float score = (lane > 0 ? ahead.y : lane < 0 ? -ahead.y : straight) + straight * 1e-3f;
                if (score <= best) continue;
                best = score;
                found = true;
                chosen = new Cursor { Track = port.track, Distance = port.distance, Direction = direction };
            }
        return found;
    }

    // 튀어 나간 광차(MineCart.BeginAir → Fly → MineRailNetwork.TryLand)를 대표 속도마다 그려, 모두 같은 레일·방향에 내려앉으면 그 자리에서 이어 간다.
    private void Fly(Cursor from, Stack<Cursor> frontier, HashSet<(Track, int, int)> landed, ref Reach reach)
    {
        Vector2 origin = from.Track.PointAt(from.Distance);
        Cursor? agreed = null;
        bool consistent = true;
        Vector2 to = origin;
        foreach (float speed in flightSpeeds)
        {
            if (!TryFlight(origin, from.Heading * speed, from.Track, from.Distance, out var landing, out var at))
            {
                consistent = false;
                break;
            }
            to = at;
            if (agreed == null) agreed = landing;
            else if (agreed.Value.Track != landing.Track || agreed.Value.Direction != landing.Direction) { consistent = false; break; }
        }
        bool known = false;
        foreach (var jump in Jumps) if ((jump.From - origin).sqrMagnitude < 1e-4f) { known = true; break; }
        if (!known) Jumps.Add(new Jump { From = origin, Lands = consistent && agreed != null, To = to });
        if (!consistent || agreed == null)
        {
            reach.Uncertain = true;
            return;
        }
        var cursor = agreed.Value;
        // 같은 착지 구간에서 다시 출발하지 않게(가까운 거리 묶음).
        if (!landed.Add((cursor.Track, cursor.Direction, Mathf.RoundToInt(cursor.Distance)))) return;
        frontier.Push(cursor);
    }

    private bool TryFlight(Vector2 position, Vector2 velocity, Track ignore, float ignoreDistance, out Cursor landing, out Vector2 at)
    {
        landing = default;
        at = position;
        for (float time = 0f; time < FlightTime; time += FlightStep)
        {
            velocity.y = Mathf.Max(velocity.y + AirGravity * FlightStep, -MaxFall);
            Vector2 next = position + velocity * FlightStep;
            float bestT = float.PositiveInfinity;
            foreach (var track in tracks)
            {
                if (!MineRailPath.CrossesFromAbove(track.Points, position, next, out float s, out Vector2 hit, out float t)) continue;
                if (track == ignore && Mathf.Abs(s - ignoreDistance) <= 1f) continue;
                if (t >= bestT) continue;
                bestT = t;
                track.PointAt(s, out var tangent);
                float dot = Vector2.Dot(tangent, velocity);
                int direction = Mathf.Abs(dot) > .05f ? (dot > 0f ? 1 : -1) : (Mathf.Abs(velocity.x) > .01f ? (Mathf.Sign(velocity.x) == Mathf.Sign(tangent.x) ? 1 : -1) : 1);
                landing = new Cursor { Track = track, Distance = s, Direction = direction };
                at = hit;
            }
            if (landing.Track != null) return true;
            position = next;
        }
        return false;
    }

    /// <summary>출입구 socket으로 들어온 광차(또는 그 출입구 벽 앞에 섰다가 되돌아 나가는 광차)의 도달 범위. 레일이 붙지 않았으면 false.</summary>
    public bool TryDoorReach(int socket, out Reach reach)
    {
        reach = default;
        if (socket < 0 || socket >= Doors.Count || !Doors[socket].Attached) return false;
        reach = Doors[socket].Reach;
        return true;
    }

    /// <summary>슬롯 slot의 도크에서 출발한 광차(또는 빈 슬롯 정차 자리에서 되돌아 나가는 광차)의 도달 범위. 레일 끝이 닿지 않으면 false.</summary>
    public bool TrySlotReach(int slot, out Reach reach)
    {
        reach = default;
        if (slot < 0 || slot >= Slots.Count || Slots[slot].Side < 0) return false;
        reach = Slots[slot].Reach;
        return true;
    }

    // ── 탑승 도달(2차 재설계 R5 — 빈 광차 왕복의 나가는 길) ─────────────────────────────

    private Reach?[] riderDoors, riderDocks;

    /// <summary>출입구 socket으로 들어온 광차를 탑승한 Player가 몰고 갈 수 있는 곳(어디서든 되돌아 달림 — RiderReachFrom). 레일이 붙지 않았으면 false.</summary>
    public bool TryRiderDoorReach(int socket, out Reach reach)
    {
        reach = default;
        if (socket < 0 || socket >= Doors.Count || !Doors[socket].Attached) return false;
        riderDoors ??= new Reach?[Doors.Count];
        riderDoors[socket] ??= RiderReachFrom(StopNode(StopKind.Door, socket));
        reach = riderDoors[socket].Value;
        return true;
    }

    /// <summary>템플릿에 놓은 차고 도크 dock(하역장 출발대)에서 탄 Player가 몰고 갈 수 있는 곳. 레일 끝이 붙지 않았으면 false.</summary>
    public bool TryRiderDockReach(int dock, out Reach reach)
    {
        reach = default;
        if (dock < 0 || dock >= Docks.Count || !Docks[dock].Attached) return false;
        riderDocks ??= new Reach?[Docks.Count];
        riderDocks[dock] ??= RiderReachFrom(StopNode(StopKind.Dock, dock));
        reach = riderDocks[dock].Value;
        return true;
    }

    /// <summary>
    /// 탑승한 Player가 몰고 갈 수 있는 곳(사용자 결정 2026-12-09 '반대 방향키 유지 = 제동 → 방향 전환'): 레일 어디서든 되돌아 달릴 수 있으므로
    /// 갈래(↑·↓·입력 없음)를 모두 따라가고 마디마다 지나온 쪽으로도 돌아간다. 끊긴 레일 포물선만 한 방향이다(되짚어 날 수 없음 — ReachFrom과 같은 Fly).
    /// 장치가 붙은 막다른 끝(출입구·슬롯·단말기·차고)에서는 멈췄다가 반대로 나간다.
    /// </summary>
    private Reach RiderReachFrom(Node origin)
    {
        var reach = new Reach();
        if (origin == null || origin.Ports.Count == 0) return reach;
        var start = origin.Ports[0];
        var frontier = new Stack<Cursor>();
        frontier.Push(new Cursor { Track = start.track, Distance = start.distance, Direction = start.distance <= 1e-3f ? 1 : -1 });
        var seen = new HashSet<(Track, int, Node)>();
        var landed = new HashSet<(Track, int, int)>();
        int guard = 0;
        while (frontier.Count > 0 && guard++ < 8192)
        {
            var cursor = frontier.Pop();
            var next = cursor.Track.NextNode(cursor.Distance, cursor.Direction, out float at);
            if (next == null) continue;
            if (!seen.Add((cursor.Track, cursor.Direction, next))) continue;
            var arriving = new Cursor { Track = cursor.Track, Distance = at, Direction = cursor.Direction };
            // 이 마디 앞에서 제동해 지나온 쪽으로 되돌아 달릴 수 있다.
            frontier.Push(new Cursor { Track = cursor.Track, Distance = at, Direction = -cursor.Direction });
            if (next.IsDeadEnd)
            {
                switch (next.Kind)
                {
                    case StopKind.Door: reach.Doors |= 1 << next.StopIndex; break;
                    case StopKind.Terminal: reach.Terminals |= 1 << next.StopIndex; break;
                    case StopKind.Slot: reach.Slots |= 1 << next.StopIndex; break;
                    case StopKind.Dock: break;
                    default: Fly(arriving, frontier, landed, ref reach); break;
                }
                continue;
            }
            bool any = false;
            for (int lane = -1; lane <= 1; lane++)
            {
                if (!Choose(next, arriving, lane, out var chosen)) continue;
                any = true;
                frontier.Push(chosen);
            }
            if (!any) Fly(arriving, frontier, landed, ref reach);
        }
        return reach;
    }

    /// <summary>
    /// 던전 배치 위에서 '시작 방 출발대(템플릿에 놓은 차고 도크) → 슬롯 호퍼' 경로가 있는지(2차 재설계 R5 — 빈 광차 왕복의 나가는 길, 화물 목표 배치·검증).
    /// 빈 광차는 Player가 타고 모므로 레일 어디서든 되돌아 달릴 수 있다(RiderReachFrom). 연결된 출입구에 닿으면 이웃 방 그 소켓으로 들어간다.
    /// 보스 방으로는 들어가지 않는다(CargoRoute와 같음). 시작 방에 레일이 붙은 차고 도크가 없으면 false.
    /// </summary>
    public static bool DispatchRoute(DungeonLayout layout, int slotRoom, int slot, Func<DungeonRoomNode, MineRailRoutes> routesOf)
    {
        if (layout == null || routesOf == null || slot < 0 || slot >= 31 || slotRoom < 0 || slotRoom >= layout.rooms.Count) return false;
        int start = layout.startRoom;
        if (start < 0 || start >= layout.rooms.Count || layout.rooms[start] == null) return false;
        var home = routesOf(layout.rooms[start]);
        if (home == null) return false;
        var seen = new HashSet<(int room, int socket)>();
        var queue = new Queue<(int room, Reach reach)>();
        for (int k = 0; k < home.Docks.Count; k++)
            if (home.TryRiderDockReach(k, out var garage)) queue.Enqueue((start, garage));
        int guard = 0;
        while (queue.Count > 0 && guard++ < 4096)
        {
            var (roomId, reach) = queue.Dequeue();
            if (roomId == slotRoom && (reach.Slots & (1 << slot)) != 0) return true;
            var room = layout.rooms[roomId];
            if (room == null) continue;
            for (int d = 0; d < 31; d++)
            {
                if ((reach.Doors & (1 << d)) == 0) continue;
                foreach (var link in room.links)
                {
                    if (link.socket != d || link.toRoom < 0 || link.toRoom >= layout.rooms.Count) continue;
                    var next = layout.rooms[link.toRoom];
                    if (next == null || next.kind == DungeonRoomKind.Boss || !seen.Add((link.toRoom, link.toSocket))) continue;
                    var routes = routesOf(next);
                    if (routes != null && routes.TryRiderDoorReach(link.toSocket, out var entered)) queue.Enqueue((link.toRoom, entered));
                }
            }
        }
        return false;
    }

    /// <summary>
    /// 던전 배치 위에서 '슬롯 도크 → 시작 방 하역 단말기' 경로를 찾는다(2026-12-09 P4 — 화물 목표 배치·검증).
    /// 상태 = (방, 출발점: 출입구로 들어옴 | 슬롯에서 출발). 열린(연결된) 출입구에 닿으면 이웃 방 그 소켓으로 들어간다(되돌아 나오기 0회).
    /// 연결되지 않은 출입구(벽)·슬롯 정차 자리에 닿으면 광차가 서고, Player가 내렸다가 다시 타면 반대로 나간다(MineCart.Depart — 되돌아 나오기 1회).
    /// 하역 단말기는 시작 방 것만 목표다(다른 방에는 두지 않는다). 찾으면 되돌아 나오기 최소 횟수, 못 찾으면 −1.
    /// </summary>
    public static int CargoRoute(DungeonLayout layout, int dockRoom, int dockSlot, Func<DungeonRoomNode, MineRailRoutes> routesOf)
    {
        if (layout == null || routesOf == null || dockRoom < 0 || dockRoom >= layout.rooms.Count) return -1;
        int start = layout.startRoom;
        // 0-1 너비 우선 탐색(되돌아 나오기 = 비용 1).
        var best = new Dictionary<(int room, bool slot, int index), int>();
        var deque = new LinkedList<((int room, bool slot, int index) state, int cost)>();
        void Push((int room, bool slot, int index) state, int cost)
        {
            if (best.TryGetValue(state, out int known) && known <= cost) return;
            best[state] = cost;
            if (cost == 0 || (deque.First != null && cost <= deque.First.Value.cost)) deque.AddFirst((state, cost));
            else deque.AddLast((state, cost));
        }
        Push((dockRoom, true, dockSlot), 0);
        int guard = 0;
        while (deque.Count > 0 && guard++ < 20000)
        {
            var (state, cost) = deque.First.Value;
            deque.RemoveFirst();
            if (best.TryGetValue(state, out int recorded) && recorded < cost) continue;
            var room = layout.rooms[state.room];
            var routes = room != null ? routesOf(room) : null;
            if (routes == null) continue;
            bool ok = state.slot ? routes.TrySlotReach(state.index, out var reach) : routes.TryDoorReach(state.index, out reach);
            if (!ok) continue;
            if (state.room == start && reach.AnyTerminal) return cost;
            for (int d = 0; d < routes.Doors.Count && d < 31; d++)
            {
                if ((reach.Doors & (1 << d)) == 0) continue;
                bool linked = false;
                foreach (var link in room.links)
                {
                    if (link.socket != d) continue;
                    linked = true;
                    if (link.toRoom >= 0 && link.toRoom < layout.rooms.Count && layout.rooms[link.toRoom] != null && layout.rooms[link.toRoom].kind != DungeonRoomKind.Boss)
                        Push((link.toRoom, false, link.toSocket), cost);
                }
                if (!linked) Push((state.room, false, d), cost + 1);
            }
            for (int k = 0; k < routes.Slots.Count && k < 31; k++)
                if ((reach.Slots & (1 << k)) != 0) Push((state.room, true, k), cost + 1);
        }
        return -1;
    }

    // ── 폐광 3차 운송 경로·경로 다양성(G5b — 설계 3.5·X27) ─────────────────────────────

    /// <summary>
    /// 던전 배치 위에서 '소환 도크 → 경유지 호퍼 슬롯' 경로를 찾는다(폐광 3차 G5b — 빈 광차 구간). CargoRoute와 같은 0-1 너비 우선 탐색이다
    /// (연결된 출입구 = 이웃 방으로 이어 달림, 벽 출입구·슬롯 정차 자리 = 되돌아 나오기 1회). 보스 방은 지나지 않는다.
    /// routesOf에는 빈 광차 속도(FlightSpeedsFor(rules, false))로 분석한 결과를 넘긴다(X15). 찾으면 되돌아 나오기 최소 횟수, 못 찾으면 −1.
    /// </summary>
    public static int HaulRoute(DungeonLayout layout, int summonRoom, int summonSlot, int hopperRoom, int hopperSlot, Func<DungeonRoomNode, MineRailRoutes> routesOf)
    {
        if (hopperSlot < 0) return -1;
        return ShuntRoute(layout, summonRoom, summonSlot, hopperRoom, hopperSlot, routesOf);
    }

    /// <summary>운송 구간 하나의 경로 지표(RouteStats — 배치 점수·노선 선택 필수 조건·미리보기 문구·생성 회귀).</summary>
    public struct RouteStat
    {
        /// <summary>레일로 갈 수 있는 경로가 있는지.</summary>
        public bool Found;
        /// <summary>출입구 연결(방향별)이 겹치지 않는 경로 수(2까지만 센다, 경로가 없으면 0). 같은 방 안에서 닿으면 1이다.</summary>
        public int Routes;
        /// <summary>레일로 가는 최단 방 이동 수(출입구 연결을 넘는 횟수, 경로가 없으면 −1).</summary>
        public int RailHops;
        /// <summary>걸어서(연결 BFS) 가는 방 이동 수(닿지 않으면 −1).</summary>
        public int WalkHops;
        /// <summary>노선 선택이 있는 구간인지(X27): 경로가 있고, 갈래 ≥ 2이거나 레일 최단이 도보 최단보다 길다(우회).</summary>
        public bool Choice => Found && (Routes >= 2 || (WalkHops >= 0 && RailHops > WalkHops));
        /// <summary>레일 최단이 도보 최단보다 긴지(우회 — 배치 점수 routeDetourBonus).</summary>
        public bool Detour => Found && WalkHops >= 0 && RailHops > WalkHops;
    }

    /// <summary>
    /// 운송 구간 하나의 경로 지표를 센다(폐광 3차 G5b — X27·설계 3.5). 출발 = fromRoom 방 fromSlot 슬롯 정차 자리, 도착 = toRoom 방 toSlot 슬롯
    /// (toSlot &lt; 0이면 toRoom 방의 하역 단말기). 이동 규칙은 CargoRoute와 같다(되돌아 나오기 허용, 보스 방 제외).
    /// - RailHops: 레일로 가는 최단 방 이동 수(되돌아 나오기는 세지 않는다).
    /// - Routes: 출입구 연결을 방향별로 한 번씩만 쓰는 경로 수의 최대(최대 유량 — 2까지만 센다).
    /// - WalkHops: 연결 그래프 BFS 방 이동 수(DungeonGenerator.DistancesFrom).
    /// routesOf에는 구간의 광차 속도로 분석한 결과를 넘긴다(소환 → 경유지 = 빈 광차, 경유지 → 하역 = 적재 광차 — X15).
    /// </summary>
    public static RouteStat RouteStats(DungeonLayout layout, int fromRoom, int fromSlot, int toRoom, int toSlot, Func<DungeonRoomNode, MineRailRoutes> routesOf)
    {
        var stat = new RouteStat { Found = false, Routes = 0, RailHops = -1, WalkHops = -1 };
        if (layout == null || routesOf == null || fromRoom < 0 || fromRoom >= layout.rooms.Count || toRoom < 0 || toRoom >= layout.rooms.Count) return stat;
        var walk = DungeonGenerator.DistancesFrom(layout, fromRoom);
        stat.WalkHops = walk[toRoom] == int.MaxValue ? -1 : walk[toRoom];

        // 1) 닿는 상태와 전이를 모은다(상태 = (방, 슬롯에서 출발 | 출입구로 들어옴, 번호)).
        var ids = new Dictionary<(int room, bool slot, int index), int>();
        var states = new List<(int room, bool slot, int index)>();
        var targets = new List<bool>();
        var moves = new List<List<(int to, int linkRoom, int linkSocket)>>();
        var frontier = new Queue<int>();
        int Id((int room, bool slot, int index) state)
        {
            if (ids.TryGetValue(state, out int id)) return id;
            id = states.Count;
            ids[state] = id;
            states.Add(state);
            targets.Add(false);
            moves.Add(new List<(int to, int linkRoom, int linkSocket)>());
            frontier.Enqueue(id);
            return id;
        }
        Id((fromRoom, true, fromSlot));
        int guard = 0;
        while (frontier.Count > 0 && guard++ < 20000)
        {
            int id = frontier.Dequeue();
            var state = states[id];
            var room = layout.rooms[state.room];
            var routes = room != null ? routesOf(room) : null;
            if (routes == null) continue;
            bool ok = state.slot ? routes.TrySlotReach(state.index, out var reach) : routes.TryDoorReach(state.index, out reach);
            if (!ok) continue;
            if (state.room == toRoom && (toSlot < 0 ? reach.AnyTerminal : toSlot < 31 && (reach.Slots & (1 << toSlot)) != 0)) targets[id] = true;
            for (int d = 0; d < routes.Doors.Count && d < 31; d++)
            {
                if ((reach.Doors & (1 << d)) == 0) continue;
                bool linked = false;
                foreach (var link in room.links)
                {
                    if (link.socket != d) continue;
                    linked = true;
                    if (link.toRoom < 0 || link.toRoom >= layout.rooms.Count || layout.rooms[link.toRoom] == null || layout.rooms[link.toRoom].kind == DungeonRoomKind.Boss) continue;
                    int next = Id((link.toRoom, false, link.toSocket));
                    moves[id].Add((next, state.room, d));
                }
                if (!linked) moves[id].Add((Id((state.room, false, d)), -1, -1));
            }
            for (int k = 0; k < routes.Slots.Count && k < 31; k++)
                if ((reach.Slots & (1 << k)) != 0) moves[id].Add((Id((state.room, true, k)), -1, -1));
        }

        // 2) 레일 최단 방 이동 수(0-1 너비 우선 — 출입구 연결 = 1, 되돌아 나오기 = 0).
        var hops = new int[states.Count];
        for (int i = 0; i < hops.Length; i++) hops[i] = int.MaxValue;
        var deque = new LinkedList<int>();
        hops[0] = 0;
        deque.AddFirst(0);
        while (deque.Count > 0)
        {
            int id = deque.First.Value;
            deque.RemoveFirst();
            foreach (var move in moves[id])
            {
                int cost = hops[id] + (move.linkRoom >= 0 ? 1 : 0);
                if (cost >= hops[move.to]) continue;
                hops[move.to] = cost;
                if (move.linkRoom >= 0) deque.AddLast(move.to);
                else deque.AddFirst(move.to);
            }
        }
        int best = int.MaxValue;
        for (int i = 0; i < states.Count; i++) if (targets[i] && hops[i] < best) best = hops[i];
        if (best == int.MaxValue) return stat;
        stat.Found = true;
        stat.RailHops = best;
        if (best == 0) { stat.Routes = 1; return stat; }

        // 3) 갈래 수: 출입구 연결(방향별) 용량 1, 방 안 전이 무한의 최대 유량(2까지).
        var flow = new FlowGraph();
        for (int i = 0; i < states.Count; i++) flow.AddNode();
        int sink = flow.AddNode();
        var linkNodes = new Dictionary<(int room, int socket), int>();
        for (int i = 0; i < states.Count; i++)
        {
            if (targets[i]) flow.AddEdge(i, sink, FlowGraph.Infinite);
            foreach (var move in moves[i])
            {
                if (move.linkRoom < 0) { flow.AddEdge(i, move.to, FlowGraph.Infinite); continue; }
                var key = (move.linkRoom, move.linkSocket);
                if (!linkNodes.TryGetValue(key, out int node))
                {
                    node = flow.AddNode();
                    linkNodes[key] = node;
                    flow.AddEdge(node, move.to, 1);
                }
                flow.AddEdge(i, node, FlowGraph.Infinite);
            }
        }
        stat.Routes = Mathf.Clamp(flow.MaxFlow(0, sink, 2), 1, 2);
        return stat;
    }

    // CargoRoute와 같은 0-1 너비 우선 탐색을 일반화했다(목표 = toRoom 방 toSlot 슬롯, toSlot < 0이면 하역 단말기). CargoRoute 자체는 그대로 둔다(옛 회귀 고정).
    private static int ShuntRoute(DungeonLayout layout, int fromRoom, int fromSlot, int toRoom, int toSlot, Func<DungeonRoomNode, MineRailRoutes> routesOf)
    {
        if (layout == null || routesOf == null || fromRoom < 0 || fromRoom >= layout.rooms.Count || toRoom < 0 || toRoom >= layout.rooms.Count) return -1;
        if (toSlot >= 31) return -1;
        var best = new Dictionary<(int room, bool slot, int index), int>();
        var deque = new LinkedList<((int room, bool slot, int index) state, int cost)>();
        void Push((int room, bool slot, int index) state, int cost)
        {
            if (best.TryGetValue(state, out int known) && known <= cost) return;
            best[state] = cost;
            if (cost == 0 || (deque.First != null && cost <= deque.First.Value.cost)) deque.AddFirst((state, cost));
            else deque.AddLast((state, cost));
        }
        Push((fromRoom, true, fromSlot), 0);
        int guard = 0;
        while (deque.Count > 0 && guard++ < 20000)
        {
            var (state, cost) = deque.First.Value;
            deque.RemoveFirst();
            if (best.TryGetValue(state, out int recorded) && recorded < cost) continue;
            var room = layout.rooms[state.room];
            var routes = room != null ? routesOf(room) : null;
            if (routes == null) continue;
            bool ok = state.slot ? routes.TrySlotReach(state.index, out var reach) : routes.TryDoorReach(state.index, out reach);
            if (!ok) continue;
            if (state.room == toRoom && (toSlot < 0 ? reach.AnyTerminal : (reach.Slots & (1 << toSlot)) != 0)) return cost;
            for (int d = 0; d < routes.Doors.Count && d < 31; d++)
            {
                if ((reach.Doors & (1 << d)) == 0) continue;
                bool linked = false;
                foreach (var link in room.links)
                {
                    if (link.socket != d) continue;
                    linked = true;
                    if (link.toRoom >= 0 && link.toRoom < layout.rooms.Count && layout.rooms[link.toRoom] != null && layout.rooms[link.toRoom].kind != DungeonRoomKind.Boss)
                        Push((link.toRoom, false, link.toSocket), cost);
                }
                if (!linked) Push((state.room, false, d), cost + 1);
            }
            for (int k = 0; k < routes.Slots.Count && k < 31; k++)
                if ((reach.Slots & (1 << k)) != 0) Push((state.room, true, k), cost + 1);
        }
        return -1;
    }

    // 작은 최대 유량(에드먼즈-카프, 한도까지만) — RouteStats의 갈래 수.
    private sealed class FlowGraph
    {
        public const int Infinite = 1 << 20;
        private readonly List<int> head = new List<int>();
        private readonly List<int> to = new List<int>(), capacity = new List<int>(), next = new List<int>();

        public int AddNode()
        {
            head.Add(-1);
            return head.Count - 1;
        }

        // 정방향 간선(짝수 번호)과 역방향 간선(홀수 번호)을 함께 넣는다 — e ^ 1이 짝이다.
        public void AddEdge(int from, int toNode, int cap)
        {
            Add(from, toNode, cap);
            Add(toNode, from, 0);
        }

        private void Add(int from, int toNode, int cap)
        {
            to.Add(toNode);
            capacity.Add(cap);
            next.Add(head[from]);
            head[from] = to.Count - 1;
        }

        public int MaxFlow(int source, int sink, int limit)
        {
            int total = 0;
            var via = new int[head.Count];
            var queue = new Queue<int>();
            while (total < limit)
            {
                for (int i = 0; i < via.Length; i++) via[i] = -1;
                via[source] = -2;
                queue.Clear();
                queue.Enqueue(source);
                while (queue.Count > 0 && via[sink] == -1)
                {
                    int u = queue.Dequeue();
                    for (int e = head[u]; e >= 0; e = next[e])
                    {
                        if (capacity[e] <= 0 || via[to[e]] != -1) continue;
                        via[to[e]] = e;
                        queue.Enqueue(to[e]);
                    }
                }
                if (via[sink] == -1) break;
                int push = limit - total;
                for (int v = sink; v != source; v = to[via[v] ^ 1]) push = Mathf.Min(push, capacity[via[v]]);
                for (int v = sink; v != source; v = to[via[v] ^ 1])
                {
                    capacity[via[v]] -= push;
                    capacity[via[v] ^ 1] += push;
                }
                total += push;
            }
            return total;
        }
    }
}
