using System.Collections.Generic;
using UnityEngine;

/// <summary>레일의 막다른 끝에 붙는 장치(도크·하역 단말기·다음 방 터널). 광차가 그 끝에 닿아 멈추면 CartArrived가 불린다.</summary>
public interface IMineRailStop
{
    /// <summary>레일 끝을 찾는 기준점(월드). 막다른 끝이 이 점에서 MineRailNetwork.StopTolerance 안이면 그 끝에 붙는다.</summary>
    Vector2 StopPoint { get; }
    /// <summary>광차 원점(바퀴 바닥 가운데)이 막다른 끝보다 이만큼 앞에서 선다(칸 — 차체 뒤가 완충기에 닿는 거리).</summary>
    float StopGap { get; }
    /// <summary>광차가 이 끝에 닿아 멈췄다.</summary>
    void CartArrived(MineCart cart);
}

/// <summary>
/// 레일 끝이 다음 방으로 이어지는 출입구 포트(2026-12-08 광차 P2 2단계 — 던전 방 넘기기, MineRailDoorPort).
/// 열려 있으면(PortalOpen) 광차는 감속하지 않고 달려가 정차 간격(StopGap — 차체 앞이 출입구 너머 벽에 닿기 전) 자리에서 터널로 들어간다(MineCart Transit):
/// 탑승 중이면 방 넘기기 연출이 광차와 Player를 다음 방 포트로 옮기고, 무인이면 다음 방 터널에서 기다린다(MineCartFleet).
/// 닫혀 있으면(잠김·봉인·연결 없는 벽) 보통 정차 장치처럼 감속해 선다.
/// </summary>
public interface IMineRailPortal : IMineRailStop
{
    /// <summary>막다른 끝을 이 포트에 붙이는 거리(칸 — 출입구 파인 칸 2칸을 덮는다).</summary>
    float AttachTolerance { get; }
    /// <summary>지금 터널로 들어갈 수 있는지(열린 출입구). 아니면 정차 장치로 행동한다.</summary>
    bool PortalOpen { get; }
    /// <summary>레일 망이 이 포트에 붙인 막다른 끝의 자리(정차 간격을 실제 끝에서 재도록 — 다시 계산할 때마다 알려 준다).</summary>
    void BindEnd(Vector2 end);
}

/// <summary>레일 위 광차 자리: 선로, 선로 위 거리, 진행 부호(+1 = 점 순서 방향).</summary>
public struct MineRailCursor
{
    public MineRailNetwork.Track Track;
    public float Distance;
    public int Direction;
    public bool IsValid => Track != null;
    public Vector2 Position => Track != null ? Track.PointAt(Distance) : Vector2.zero;
    /// <summary>진행 방향 단위 벡터.</summary>
    public Vector2 Heading
    {
        get
        {
            if (Track == null) return Vector2.right;
            Track.PointAt(Distance, out var tangent);
            return tangent * (Direction >= 0 ? 1f : -1f);
        }
    }
}

/// <summary>한 물리 틱 진행 결과.</summary>
public enum MineRailStep
{
    /// <summary>레일 위를 계속 달린다.</summary>
    Moving,
    /// <summary>장치가 붙은 막다른 끝(도크·하역 단말기·출입구 포트)의 정차 자리에 닿아 멈췄다(열린 출입구 포트면 그 자리에서 터널로 들어간다).</summary>
    Stopped,
    /// <summary>장치 없는 막다른 끝(끊긴 레일) — 광차가 공중으로 이어 간다.</summary>
    OpenEnd,
}

/// <summary>
/// 지금 세워진 폐광 레일들의 연결 그래프(2026-12-08 광차 P2). 물리 질의 없이 레일 Prop이 낸 다각선만으로 계산한다.
/// - 마디: 레일 끝점끼리 JoinTolerance 안이면 하나로 묶는다. 끝점이 다른 레일의 가운데 위(JoinTolerance 안)에 있으면 그 레일에도 마디를 단다(분기·합류).
/// - 막다른 끝(레일 하나의 끝만 있는 마디)에는 가까운 장치(IMineRailStop — 도크·하역 단말기·출입구 포트 IMineRailPortal)를 붙인다. 장치가 없으면 '열린 끝'이다.
/// - 갈래 고르기(사용자 결정 2026-12-08 '분기점에서 노선 선택'): 들어온 방향과 90° 미만으로 이어지는 갈래 중
///   ↑(lane +1) = 가장 위로 향하는 갈래, ↓(lane −1) = 가장 아래로 향하는 갈래, 입력 없음 = 가장 곧은 갈래. 되돌아가는 갈래는 고르지 않는다.
/// - 레일 Prop이 오르내리면(방 세우기·풀 반납·배치 설정) 다음 질의 때 다시 계산하고 Version을 올린다(광차는 그때 자기 자리를 다시 찾는다).
/// </summary>
public static class MineRailNetwork
{
    /// <summary>끝점끼리·끝점과 레일 가운데를 잇는 거리(칸).</summary>
    public const float JoinTolerance = .3f;
    /// <summary>장치 기준점과 막다른 끝을 잇는 거리(칸).</summary>
    public const float StopTolerance = .75f;
    /// <summary>갈래 방향을 잴 때 마디에서 앞뒤로 보는 거리(칸) — 바로 앞 기울기보다 갈래 전체의 방향을 본다.</summary>
    public const float LookAhead = 2f;
    /// <summary>이어질 수 있는 갈래의 최소 내적(약 84° 미만으로 꺾임).</summary>
    public const float MinTurnDot = .1f;

    /// <summary>레일 하나(다각선)와 그 위의 마디들.</summary>
    public sealed class Track
    {
        public readonly PropMineRail Rail;
        public readonly Vector2[] Points;
        public readonly float Length;
        private readonly List<Station> stations = new List<Station>();

        private readonly struct Station
        {
            public readonly float At;
            public readonly Node Node;
            public Station(float at, Node node) { At = at; Node = node; }
        }

        internal Track(PropMineRail rail, Vector2[] points)
        {
            Rail = rail;
            Points = points;
            Length = MineRailPath.Length(points);
        }

        public Vector2 PointAt(float distance, out Vector2 tangent) => MineRailPath.PointAt(Points, distance, out tangent);
        public Vector2 PointAt(float distance) => MineRailPath.PointAt(Points, distance, out _);
        public int NodeCount => stations.Count;
        public Node NodeAt(int index, out float at) { at = stations[index].At; return stations[index].Node; }

        internal void AddNode(Node node, float at) => stations.Add(new Station(at, node));
        internal void SortNodes() => stations.Sort((a, b) => a.At.CompareTo(b.At));

        /// <summary>from에서 direction 쪽으로 처음 만나는 마디(from 자리의 마디는 빼고). 없으면 null.</summary>
        public Node NextNode(float from, int direction, out float at)
        {
            at = direction > 0 ? Length : 0f;
            if (direction > 0)
            {
                for (int i = 0; i < stations.Count; i++)
                    if (stations[i].At > from + 1e-4f) { at = stations[i].At; return stations[i].Node; }
            }
            else
            {
                for (int i = stations.Count - 1; i >= 0; i--)
                    if (stations[i].At < from - 1e-4f) { at = stations[i].At; return stations[i].Node; }
            }
            return null;
        }
    }

    /// <summary>마디에 닿은 선로와 그 선로 위 거리.</summary>
    public readonly struct Port
    {
        public readonly Track Track;
        public readonly float Distance;
        public Port(Track track, float distance) { Track = track; Distance = distance; }
        public bool AtStart => Distance <= 1e-3f;
        public bool AtEnd => Distance >= Track.Length - 1e-3f;
    }

    /// <summary>레일이 만나는 자리(끝점·분기·합류).</summary>
    public sealed class Node
    {
        public readonly Vector2 Position;
        public readonly List<Port> Ports = new List<Port>();
        /// <summary>막다른 끝에 붙은 장치(없으면 null).</summary>
        public IMineRailStop Stop { get; internal set; }
        internal Node(Vector2 position) { Position = position; }
        /// <summary>레일 하나의 끝만 닿은 마디.</summary>
        public bool IsDeadEnd => Ports.Count == 1 && (Ports[0].AtStart || Ports[0].AtEnd);
        /// <summary>장치 없는 막다른 끝(끊긴 레일 — 광차가 공중으로 튀어 나간다).</summary>
        public bool IsOpenEnd => IsDeadEnd && Stop == null;
        internal bool Has(Track track)
        {
            for (int i = 0; i < Ports.Count; i++) if (Ports[i].Track == track) return true;
            return false;
        }
    }

    private static readonly List<PropMineRail> rails = new List<PropMineRail>();
    private static readonly List<IMineRailStop> stops = new List<IMineRailStop>();
    private static readonly List<Track> tracks = new List<Track>();
    private static readonly List<Node> nodes = new List<Node>();
    private static bool dirty = true;

    /// <summary>그래프를 다시 계산할 때마다 오른다(광차가 자기 자리를 다시 찾는 기준).</summary>
    public static int Version { get; private set; }
    public static IReadOnlyList<Track> Tracks { get { EnsureBuilt(); return tracks; } }
    public static IReadOnlyList<Node> Nodes { get { EnsureBuilt(); return nodes; } }

    public static void Register(PropMineRail rail)
    {
        if (rail == null || rails.Contains(rail)) return;
        rails.Add(rail);
        dirty = true;
    }

    public static void Unregister(PropMineRail rail)
    {
        if (rails.Remove(rail)) dirty = true;
    }

    public static void RegisterStop(IMineRailStop stop)
    {
        if (stop == null || stops.Contains(stop)) return;
        stops.Add(stop);
        dirty = true;
    }

    public static void UnregisterStop(IMineRailStop stop)
    {
        if (stops.Remove(stop)) dirty = true;
    }

    /// <summary>레일 모양·장치 자리가 바뀌었다(다음 질의 때 다시 계산).</summary>
    public static void MarkDirty() => dirty = true;

    public static void EnsureBuilt()
    {
        if (dirty) Build();
    }

    private static void Build()
    {
        dirty = false;
        Version++;
        tracks.Clear();
        nodes.Clear();
        for (int i = 0; i < rails.Count; i++)
        {
            var rail = rails[i];
            if (rail == null) { rails.RemoveAt(i--); continue; }
            var points = rail.WorldPoints;
            if (points == null || points.Length < MineRailPath.MinPoints) continue;
            var track = new Track(rail, points);
            if (track.Length >= .25f) tracks.Add(track);
        }
        // 1) 끝점 마디(가까운 끝점끼리 하나로).
        foreach (var track in tracks)
        {
            AttachEnd(track, 0f);
            AttachEnd(track, track.Length);
        }
        // 2) 끝점이 다른 레일 가운데 위에 있으면 그 레일에도 같은 마디를 단다(분기·합류). 끝 근처는 1)에서 이미 끝점끼리 묶였다.
        int endNodes = nodes.Count;
        for (int n = 0; n < endNodes; n++)
        {
            var node = nodes[n];
            foreach (var track in tracks)
            {
                if (node.Has(track)) continue;
                float s = MineRailPath.Closest(track.Points, node.Position, out float sqr);
                if (sqr > JoinTolerance * JoinTolerance || s <= JoinTolerance || s >= track.Length - JoinTolerance) continue;
                node.Ports.Add(new Port(track, s));
                track.AddNode(node, s);
            }
        }
        // 3) 막다른 끝에 장치를 붙인다(장치마다 가장 가까운 빈 막다른 끝 하나). 출입구 포트는 파인 칸 전체(AttachTolerance)를 본다.
        for (int i = 0; i < stops.Count; i++)
        {
            var stop = stops[i];
            if (stop == null || (stop is Object unity && unity == null)) { stops.RemoveAt(i--); continue; }
            Node best = null;
            float tolerance = stop is IMineRailPortal portal ? Mathf.Max(StopTolerance, portal.AttachTolerance) : StopTolerance;
            float bestSqr = tolerance * tolerance;
            foreach (var node in nodes)
            {
                if (!node.IsDeadEnd || node.Stop != null) continue;
                float sqr = (node.Position - stop.StopPoint).sqrMagnitude;
                if (sqr <= bestSqr) { bestSqr = sqr; best = node; }
            }
            if (best != null) best.Stop = stop;
            if (stop is IMineRailPortal bound) bound.BindEnd(best != null ? best.Position : stop.StopPoint);
        }
        foreach (var track in tracks) track.SortNodes();
    }

    private static void AttachEnd(Track track, float s)
    {
        Vector2 at = track.PointAt(s);
        Node node = null;
        foreach (var other in nodes)
            if ((other.Position - at).sqrMagnitude <= JoinTolerance * JoinTolerance) { node = other; break; }
        if (node == null)
        {
            node = new Node(at);
            nodes.Add(node);
        }
        node.Ports.Add(new Port(track, s));
        track.AddNode(node, s);
    }

    // ── 질의 ─────────────────────────────

    /// <summary>
    /// point에서 maxDistance 안의 가장 가까운 레일 자리(진행 부호는 heading과 같은 쪽, heading이 0이면 +1). 없으면 false.
    /// prefer가 있으면 그 레일 Prop의 선로를 먼저 본다(레일 망을 다시 계산한 뒤 갈림길 위의 광차가 다른 갈래로 옮겨 붙지 않게).
    /// </summary>
    public static bool TryFind(Vector2 point, Vector2 heading, float maxDistance, out MineRailCursor cursor, PropMineRail prefer = null)
    {
        EnsureBuilt();
        cursor = default;
        float bestSqr = maxDistance * maxDistance;
        bool preferred = false;
        foreach (var track in tracks)
        {
            float s = MineRailPath.Closest(track.Points, point, out float sqr);
            bool mine = prefer != null && track.Rail == prefer;
            if (sqr > maxDistance * maxDistance || (preferred && !mine)) continue;
            if (!(mine && !preferred) && sqr > bestSqr) continue;
            preferred |= mine;
            bestSqr = sqr;
            track.PointAt(s, out var tangent);
            float dot = Vector2.Dot(tangent, heading);
            cursor = new MineRailCursor { Track = track, Distance = s, Direction = dot < -1e-4f ? -1 : 1 };
        }
        return cursor.IsValid;
    }

    /// <summary>
    /// 공중의 광차가 from → to로 움직이는 동안 레일에 위에서 내려앉는지. ignore 선로의 ignoreDistance ± 1칸은 빼고 본다(방금 튀어 나온 끝).
    /// 진행 부호는 velocity를 그 자리의 레일 방향에 비춰 정한다(거의 수직으로 떨어지면 velocity.x 쪽, 그래도 0이면 +1).
    /// </summary>
    public static bool TryLand(Vector2 from, Vector2 to, Vector2 velocity, Track ignore, float ignoreDistance, out MineRailCursor cursor, out float fraction)
    {
        EnsureBuilt();
        cursor = default;
        fraction = 1f;
        bool found = false;
        foreach (var track in tracks)
        {
            if (!MineRailPath.CrossesFromAbove(track.Points, from, to, out float s, out _, out float t)) continue;
            if (track == ignore && Mathf.Abs(s - ignoreDistance) <= 1f) continue;
            if (found && t >= fraction) continue;
            found = true;
            fraction = t;
            track.PointAt(s, out var tangent);
            float dot = Vector2.Dot(tangent, velocity);
            int direction = Mathf.Abs(dot) > .05f ? (dot > 0f ? 1 : -1) : (Mathf.Abs(velocity.x) > .01f ? (Mathf.Sign(velocity.x) == Mathf.Sign(tangent.x) ? 1 : -1) : 1);
            cursor = new MineRailCursor { Track = track, Distance = s, Direction = direction };
        }
        return found;
    }

    /// <summary>
    /// 광차 자리를 distance만큼 진행한다. 마디를 지나면 갈래를 고르고(lane +1 = 위, −1 = 아래, 0 = 곧게), 갈래를 바꾼 수를 switches에 더한다.
    /// 장치가 붙은 막다른 끝에 닿으면 Stopped(stop = 그 장치, 자리는 끝), 장치 없는 막다른 끝이면 OpenEnd(자리는 끝, 남은 거리는 버린다).
    /// </summary>
    public static MineRailStep Advance(ref MineRailCursor cursor, float distance, int lane, out IMineRailStop stop, ref int switches)
        => Advance(ref cursor, distance, lane, null, out stop, ref switches);

    /// <summary>
    /// Advance와 같고 차선 계획(plan — 폐광 3차 G8 조합 광차)을 따른다: 마디에 적힌 갈래가 있으면(그리고 그 마디에서 되돌아가는 갈래가 아니면) 그 갈래로,
    /// 없으면 lane으로 고른다. 지난 마디의 기록은 지운다(핀이 지났다). plan이 null이면 기존 Advance와 같다.
    /// </summary>
    public static MineRailStep Advance(ref MineRailCursor cursor, float distance, int lane, MineRailLanePlan plan, out IMineRailStop stop, ref int switches)
    {
        stop = null;
        if (!cursor.IsValid) return MineRailStep.OpenEnd;
        for (int guard = 0; distance > 0f && guard < 32; guard++)
        {
            var track = cursor.Track;
            var next = track.NextNode(cursor.Distance, cursor.Direction, out float nodeAt);
            float room = next != null ? Mathf.Abs(nodeAt - cursor.Distance) : (cursor.Direction > 0 ? track.Length - cursor.Distance : cursor.Distance);
            if (next != null && next.IsDeadEnd && next.Stop != null)
            {
                // 장치가 붙은 막다른 끝: 끝보다 StopGap 앞에서 선다(이미 그 안이면 지금 자리에서).
                float limit = room - Mathf.Max(0f, next.Stop.StopGap);
                if (distance < limit)
                {
                    cursor.Distance += cursor.Direction * distance;
                    return MineRailStep.Moving;
                }
                cursor.Distance += cursor.Direction * Mathf.Max(0f, limit);
                stop = next.Stop;
                return MineRailStep.Stopped;
            }
            if (distance < room)
            {
                cursor.Distance += cursor.Direction * distance;
                return MineRailStep.Moving;
            }
            distance -= room;
            cursor.Distance = next != null ? nodeAt : (cursor.Direction > 0 ? track.Length : 0f);
            if (next == null) return MineRailStep.OpenEnd;
            MineRailCursor chosen = default;
            bool planned = plan != null && plan.TryGet(next, out chosen) && Continues(next, cursor, chosen);
            plan?.Remove(next);
            if (!planned && !Choose(next, cursor, lane, out chosen))
            {
                stop = next.Stop;
                return stop != null ? MineRailStep.Stopped : MineRailStep.OpenEnd;
            }
            if (chosen.Track != cursor.Track) switches++;
            cursor = chosen;
        }
        return MineRailStep.Moving;
    }

    /// <summary>
    /// cursor에서 lane 규칙으로 갈 때 lookahead칸 안에 장치가 붙은 막다른 끝(정차 자리 — StopGap 반영)이 있으면 그까지 거리. 감속에 쓴다. 없으면 false.
    /// </summary>
    public static bool DistanceToStop(MineRailCursor cursor, int lane, float lookahead, out float distance)
        => DistanceToStop(cursor, lane, lookahead, out distance, out _);

    /// <summary>DistanceToStop과 같고 그 장치도 돌려준다(출입구 포트면 감속하지 않고 방 넘기기를 준비한다).</summary>
    public static bool DistanceToStop(MineRailCursor cursor, int lane, float lookahead, out float distance, out IMineRailStop stop)
    {
        distance = 0f;
        stop = null;
        if (!cursor.IsValid) return false;
        var probe = cursor;
        for (int guard = 0; guard < 16; guard++)
        {
            var next = probe.Track.NextNode(probe.Distance, probe.Direction, out float at);
            if (next == null) return false;
            float room = Mathf.Abs(at - probe.Distance);
            if (next.IsDeadEnd && next.Stop != null)
            {
                distance += Mathf.Max(0f, room - Mathf.Max(0f, next.Stop.StopGap));
                stop = next.Stop;
                return distance <= lookahead;
            }
            distance += room;
            if (distance > lookahead) return false;
            probe.Distance = at;
            if (!Choose(next, probe, lane, out var chosen)) return false;
            probe = chosen;
        }
        return false;
    }

    /// <summary>
    /// cursor에서 lane 규칙으로 갈 때 lookahead칸 안에서 처음 만나는 다른 광차(레일 위 자리를 차지한 광차 — MineCart.OnRail)와 그까지 레일 거리(원점 사이).
    /// oncoming = 그 광차가 달리는 상태(Running — 줄 서서 멈춘 경우 포함)로 이쪽을 향한다. 같은 레일 줄 서기·정면 충돌에 쓴다(사용자 결정 2026-12-08). 할당 없음.
    /// </summary>
    public static bool CartAhead(MineCart self, MineRailCursor cursor, int lane, float lookahead, out MineCart other, out float distance, out bool oncoming)
    {
        other = null;
        distance = 0f;
        oncoming = false;
        var carts = MineCart.Active;
        if (!cursor.IsValid || carts.Count < 2) return false;
        var probe = cursor;
        float travelled = 0f;
        for (int guard = 0; guard < 16; guard++)
        {
            var track = probe.Track;
            var next = track.NextNode(probe.Distance, probe.Direction, out float at);
            float end = next != null ? at : (probe.Direction > 0 ? track.Length : 0f);
            float room = Mathf.Abs(end - probe.Distance);
            float nearest = float.MaxValue;
            MineCart found = null;
            for (int i = 0; i < carts.Count; i++)
            {
                var cart = carts[i];
                if (cart == null || cart == self || !cart.OnRail) continue;
                var place = cart.Cursor;
                if (place.Track != track) continue;
                float along = (place.Distance - probe.Distance) * probe.Direction;
                // 처음 구간은 바로 앞(0 초과)만, 마디를 지난 구간은 마디 자리(0)부터 본다.
                if (along < (guard == 0 ? 1e-4f : 0f) || along > room + 1e-4f || along >= nearest) continue;
                nearest = along;
                found = cart;
            }
            if (found != null)
            {
                distance = travelled + nearest;
                if (distance > lookahead) return false;
                other = found;
                oncoming = found.Mode == MineCart.State.Running && found.Cursor.Direction != probe.Direction;
                return true;
            }
            travelled += room;
            if (travelled > lookahead || next == null) return false;
            probe.Distance = at;
            if (!Choose(next, probe, lane, out var chosen)) return false;
            probe = chosen;
        }
        return false;
    }

    /// <summary>적힌 갈래 chosen이 마디 node에서 arriving에 이어 갈 수 있는 갈래인지(그 마디의 선로이고 들어온 선로를 되돌아가지 않음 — 차선 계획 검사).</summary>
    public static bool Continues(Node node, MineRailCursor arriving, MineRailCursor chosen)
    {
        if (node == null || !chosen.IsValid || !node.Has(chosen.Track)) return false;
        return !(chosen.Track == arriving.Track && chosen.Direction == -arriving.Direction && Mathf.Abs(chosen.Distance - arriving.Distance) < 1e-3f);
    }

    /// <summary>마디 node에서 arriving 방향으로 이어 갈 갈래를 고른다(없으면 false). 고르기 규칙은 클래스 설명.</summary>
    public static bool Choose(Node node, MineRailCursor arriving, int lane, out MineRailCursor chosen)
    {
        chosen = default;
        Vector2 arrive = node.Position - arriving.Track.PointAt(arriving.Distance - arriving.Direction * LookAhead);
        if (arrive.sqrMagnitude < 1e-6f) arrive = arriving.Heading;
        arrive.Normalize();
        float best = float.NegativeInfinity;
        foreach (var port in node.Ports)
            for (int direction = -1; direction <= 1; direction += 2)
            {
                if (direction > 0 && port.AtEnd) continue;
                if (direction < 0 && port.AtStart) continue;
                // 들어온 선로를 되돌아가는 갈래는 고르지 않는다.
                if (port.Track == arriving.Track && direction == -arriving.Direction && Mathf.Abs(port.Distance - arriving.Distance) < 1e-3f) continue;
                Vector2 ahead = port.Track.PointAt(port.Distance + direction * LookAhead) - node.Position;
                if (ahead.sqrMagnitude < 1e-6f) continue;
                ahead.Normalize();
                float straight = Vector2.Dot(ahead, arrive);
                if (straight < MinTurnDot) continue;
                float score = (lane > 0 ? ahead.y : lane < 0 ? -ahead.y : straight) + straight * 1e-3f;
                if (score <= best) continue;
                best = score;
                chosen = new MineRailCursor { Track = port.Track, Distance = port.Distance, Direction = direction };
            }
        return chosen.IsValid;
    }

    /// <summary>
    /// cursor 앞쪽 lookahead칸 안에서 처음 만나는 갈림 마디(갈래가 둘 이상)와 그 마디까지 거리. 탑승 안내(분기 표시)·입력 확정 시점에 쓴다. 없으면 false.
    /// </summary>
    public static bool NextJunction(MineRailCursor cursor, float lookahead, out Node node, out float distance)
        => NextJunction(cursor, lookahead, out node, out distance, out _);

    /// <summary>NextJunction과 같고, 마디에 닿는 순간의 자리(arriving — Choose·Branches의 기준)도 돌려준다(분기 표지등).</summary>
    public static bool NextJunction(MineRailCursor cursor, float lookahead, out Node node, out float distance, out MineRailCursor arriving)
    {
        node = null;
        distance = 0f;
        arriving = default;
        if (!cursor.IsValid) return false;
        var probe = cursor;
        for (int guard = 0; guard < 8; guard++)
        {
            var next = probe.Track.NextNode(probe.Distance, probe.Direction, out float at);
            if (next == null) return false;
            distance += Mathf.Abs(at - probe.Distance);
            if (distance > lookahead) return false;
            probe.Distance = at;
            if (BranchCount(next, probe) >= 2) { node = next; arriving = probe; return true; }
            if (!Choose(next, probe, 0, out var straight)) return false;
            probe = straight;
        }
        return false;
    }

    /// <summary>마디 node에서 arriving 방향으로 이어 갈 수 있는 갈래 수.</summary>
    public static int BranchCount(Node node, MineRailCursor arriving) => Branches(node, arriving, null);

    /// <summary>
    /// 마디 node에서 arriving 방향으로 이어 갈 수 있는 갈래(되돌아가기·MinTurnDot보다 크게 꺾임 제외)를 result에 더하고(null이면 세기만) 수를 돌려준다.
    /// 각 갈래는 마디 자리에서 그 방향으로 출발하는 자리다(Choose가 고르는 후보와 같다).
    /// </summary>
    public static int Branches(Node node, MineRailCursor arriving, List<MineRailCursor> result)
    {
        Vector2 arrive = node.Position - arriving.Track.PointAt(arriving.Distance - arriving.Direction * LookAhead);
        if (arrive.sqrMagnitude < 1e-6f) arrive = arriving.Heading;
        arrive.Normalize();
        int count = 0;
        foreach (var port in node.Ports)
            for (int direction = -1; direction <= 1; direction += 2)
            {
                if (direction > 0 && port.AtEnd) continue;
                if (direction < 0 && port.AtStart) continue;
                if (port.Track == arriving.Track && direction == -arriving.Direction && Mathf.Abs(port.Distance - arriving.Distance) < 1e-3f) continue;
                Vector2 ahead = port.Track.PointAt(port.Distance + direction * LookAhead) - node.Position;
                if (ahead.sqrMagnitude < 1e-6f) continue;
                if (Vector2.Dot(ahead.normalized, arrive) < MinTurnDot) continue;
                count++;
                result?.Add(new MineRailCursor { Track = port.Track, Distance = port.Distance, Direction = direction });
            }
        return count;
    }

    /// <summary>두 자리가 같은 갈래(같은 선로·같은 진행 부호·같은 거리)인지.</summary>
    public static bool SameBranch(MineRailCursor a, MineRailCursor b)
        => a.Track == b.Track && a.Direction == b.Direction && Mathf.Abs(a.Distance - b.Distance) < 1e-3f;

    /// <summary>
    /// 장치 stop이 붙은 막다른 끝과, 그 끝에서 안쪽으로 들어가는 자리(진행 부호 = 끝에서 멀어지는 쪽)를 찾는다.
    /// 도크의 첫 자리·방 넘기기 도착(출입구 포트)에서 광차를 세울 자리를 고를 때 쓴다. 붙은 끝이 없으면 false.
    /// </summary>
    public static bool TryFindStop(IMineRailStop stop, out Node node, out MineRailCursor inward)
    {
        EnsureBuilt();
        node = null;
        inward = default;
        if (stop == null) return false;
        foreach (var candidate in nodes)
        {
            if (!ReferenceEquals(candidate.Stop, stop) || candidate.Ports.Count == 0) continue;
            node = candidate;
            var port = candidate.Ports[0];
            inward = new MineRailCursor { Track = port.Track, Distance = port.Distance, Direction = port.AtStart ? 1 : -1 };
            return true;
        }
        return false;
    }

    /// <summary>
    /// rail의 처음(last = false)·마지막(last = true) 끝이 다른 레일의 '가운데'에 합류하면 그 합류 지점(상대 레일 위, 월드)을 준다(2026-12-10 걷는 면 합류 끝 맞춤).
    /// Build가 이미 계산한 마디(끝점 → 상대 선로 위 거리)를 읽어 상대 선로의 그 자리 점을 돌려준다. 끝점끼리만 묶인 마디·합류 없는 끝은 false. 할당 없음.
    /// </summary>
    public static bool TryGetEndJoin(PropMineRail rail, bool last, out Vector2 world)
    {
        EnsureBuilt();
        world = default;
        if (rail == null) return false;
        foreach (var track in tracks)
        {
            if (track.Rail != rail) continue;
            float end = last ? track.Length : 0f;
            for (int i = 0; i < track.NodeCount; i++)
            {
                var node = track.NodeAt(i, out float at);
                if (Mathf.Abs(at - end) > 1e-3f) continue;
                foreach (var port in node.Ports)
                {
                    if (port.Track == track || port.AtStart || port.AtEnd) continue;
                    world = port.Track.PointAt(port.Distance);
                    return true;
                }
                return false;
            }
            return false;
        }
        return false;
    }

    /// <summary>
    /// point에서 tolerance 안에 비었거나(장치 없음) owner가 붙은 막다른 끝이 있는지. 배치 설정 없이 선 화물 도크(던전 목표)가
    /// 완충기 방향을 고를 때 쓴다(2026-12-08 광차 P2 3단계).
    /// </summary>
    public static bool HasDeadEndNear(Vector2 point, float tolerance, IMineRailStop owner)
    {
        EnsureBuilt();
        float limit = tolerance * tolerance;
        foreach (var node in nodes)
            if (node.IsDeadEnd && (node.Stop == null || ReferenceEquals(node.Stop, owner)) && (node.Position - point).sqrMagnitude <= limit) return true;
        return false;
    }
}
