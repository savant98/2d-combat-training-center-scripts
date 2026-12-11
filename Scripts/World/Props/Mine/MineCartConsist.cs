using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 폐광 3차 G8: 두 량 조합 광차(기관차 + 광석차)의 자세 계산(설계 A3 3.3). 루트(핀 = 레일 위 커서 자리)는 지금처럼 모터가 옮기고,
/// 각 차량은 자기 바퀴 두 축을 레일 위에 놓아 정한다 — 차량 축 = 두 축 레일 점을 잇는 방향, 차량 원점 = 축 레일 점 − 축 × 축 x.
/// - 차량 좌표: 원점 = 연결 핀, +x = 기관차 쪽. 기관차가 앞장서면(LocoLeads) 차량 x가 곧 진행 방향 거리이고, 광석차가 앞장서면 부호가 바뀐다.
/// - 차지한 길(path): 핀 뒤 KeepBehind칸(지나온 선로 — 설계의 trail)부터 핀 앞 FrontNeed칸(앞 축 탐침이 고른 선로)까지 선로 구간을 진행 순서로 둔다.
///   앞쪽을 늘릴 때 처음 만나는 마디는 lane으로 고르고 차선 계획(Plan — MineRailLanePlan)에 적어, 핀(MineRailNetwork.Advance 계획 오버로드)이 같은 갈래로 지나게 한다.
/// - 역주행(Reverse): 길을 거꾸로 뒤집는다 — 뒤 차량이 놓인 갈래가 새 앞길이 되고(계획도 그 갈래로 다시 채움), 앞 차량이 지난 갈래가 새 뒷길이 된다.
/// - 세우기·방 넘기기(Reset): 뒷길을 레일을 거꾸로 굴려 채운다(갈림은 가장 곧은 갈래). 착지는 뒷길 없이 착지 방향 직선으로 잇는다.
/// - 길 끝 너머(막다른 끝·끊긴 레일 끝·채우지 못한 뒤)는 그 끝의 접선 방향 직선으로 늘인다.
/// - 공중(Rigid)은 두 차량을 직선 강체로 둔다. 상자(BodyBox·Footprint)는 충돌 탐침·피격 경로·Editor 템플릿 검사(M3)가 같은 기하를 쓴다. 할당 없음.
/// </summary>
public sealed class MineCartConsist
{
    /// <summary>핀 뒤로 보관하는 길이(차체 길이 + 2칸).</summary>
    public const float KeepBehind = 9f;
    /// <summary>핀 앞으로 미리 정하는 길이(앞 축 최대 2.5칸 + 여유).</summary>
    public const float FrontNeed = 3f;

    /// <summary>
    /// 차량 기하(차량 좌표). 기본값은 승인 외형(F) 실측에 맞춘 상수(OQ-1 — 앞 3.44·뒤 3.45·꼭대기 빈 2.68/적재 2.70·바퀴 축 F 실측).
    /// 몸 안쪽 끝(locoRear·oreFront)은 연결 고리 두 핀(−.039·−.35), 몸 아래 .35, 광석 통 테 2.32.
    /// </summary>
    public struct Geometry
    {
        /// <summary>기관차·광석차 바퀴 축 x 두 개(순서 무관).</summary>
        public Vector2 locoAxles, oreAxles;
        /// <summary>기관차 몸 x 범위(뒤 끝 locoRear ~ 앞 끝 frontReach).</summary>
        public float locoRear, frontReach;
        /// <summary>광석차 몸 x 범위(뒤 끝 −rearReach ~ 앞 끝 oreFront).</summary>
        public float oreFront, rearReach;
        /// <summary>몸 아래(레일 선 위 높이)·기관차 꼭대기·빈 광석 통 테·적재 꼭대기.</summary>
        public float bottom, locoTop, oreTop, loadedTop;

        public static Geometry Default => new Geometry
        {
            locoAxles = new Vector2(1.1472f, 2.3528f),
            oreAxles = new Vector2(-2.45f, -1.2833f),
            locoRear = -.04f,
            frontReach = 3.44f,
            oreFront = -.35f,
            rearReach = 3.45f,
            bottom = .35f,
            locoTop = 2.68f,
            oreTop = 2.32f,
            loadedTop = 2.7f,
        };
    }

    /// <summary>차량 하나의 월드 자세: 원점(연결 핀 자리), +x 축(기관차 쪽), 위 축(거울 반전을 반영한 차량 +y).</summary>
    public struct CarPose
    {
        public Vector2 origin, axis, up;
        /// <summary>+x 축의 월드 각(도).</summary>
        public float Degrees => Mathf.Atan2(axis.y, axis.x) * Mathf.Rad2Deg;
        public Vector2 Point(float x, float y) => origin + axis * x + up * y;
        public Vector2 Point(Vector2 local) => origin + axis * local.x + up * local.y;

        /// <summary>mirror(+1 = 기관차가 화면 오른쪽, −1 = 왼쪽)에 맞는 위 축: 축을 +90°(거울이면 −90°) 돌린 방향.</summary>
        public static Vector2 UpOf(Vector2 axis, int mirror) => mirror >= 0 ? new Vector2(-axis.y, axis.x) : new Vector2(axis.y, -axis.x);
        public static CarPose Make(Vector2 origin, Vector2 axis, int mirror) => new CarPose { origin = origin, axis = axis, up = UpOf(axis, mirror) };
    }

    /// <summary>월드 상자(가운데·크기·각). 모터 공격 질의(OverlapAttackBox)와 같은 형식.</summary>
    public struct Box
    {
        public Vector2 center, size;
        public float degrees;
    }

    private struct Segment
    {
        public MineRailNetwork.Track track;
        public int dir;
        /// <summary>진행 방향으로 from → to(선로 위 거리).</summary>
        public float from, to;
        /// <summary>from·to 자리의 마디(선로 끝이거나 마디가 아니면 null).</summary>
        public MineRailNetwork.Node startNode, endNode;
        public float Length => Mathf.Abs(to - from);
    }

    private readonly List<Segment> path = new List<Segment>(16);
    private int pin = -1;
    private float pinAt;
    private static readonly MineCartConsist scratch = new MineCartConsist();

    /// <summary>차선 계획(앞 축이 고른 갈래 — 핀의 Advance가 따른다).</summary>
    public MineRailLanePlan Plan { get; } = new MineRailLanePlan();
    /// <summary>핀 자리가 정해져 있는지.</summary>
    public bool IsValid => pin >= 0;
    /// <summary>검사용: 차지한 길의 구간 수·핀 뒤 길이·핀 앞 길이.</summary>
    public int SegmentCount => path.Count;
    public float BehindLength => pin < 0 ? 0f : Behind();
    public float AheadLength => pin < 0 ? 0f : Ahead();

    /// <summary>길을 비운다(풀 재사용).</summary>
    public void Clear()
    {
        path.Clear();
        Plan.Clear();
        pin = -1;
    }

    /// <summary>
    /// 핀을 at에 새로 세운다(도크 세우기·방 넘기기·레일망 재계산·착지). straightTail이면 뒷길을 채우지 않고(착지 — 뒤는 착지 방향 직선),
    /// 아니면 레일을 거꾸로 굴려 KeepBehind칸까지 채운다(갈림은 가장 곧은 갈래). 앞길은 lane으로 FrontNeed칸까지 정한다.
    /// </summary>
    public void Reset(MineRailCursor at, bool straightTail, int lane)
    {
        Clear();
        if (!at.IsValid) return;
        int dir = at.Direction >= 0 ? 1 : -1;
        var seg = new Segment { track = at.Track, dir = dir, from = at.Distance, to = EndOf(at.Track, at.Distance, dir, out var ahead) };
        seg.endNode = ahead;
        if (!straightTail) seg.from = EndOf(at.Track, at.Distance, -dir, out seg.startNode);
        path.Add(seg);
        pin = 0;
        pinAt = at.Distance;
        if (!straightTail) FillBehind();
        ExtendFront(lane);
    }

    /// <summary>
    /// 핀이 한 물리 틱 진행한 뒤 부른다: 길 위에서 핀 자리를 찾고(못 찾으면 그 자리에서 다시 세운다), 뒤를 KeepBehind칸으로 자르고, 앞을 FrontNeed칸까지 늘인다.
    /// </summary>
    public void Follow(MineRailCursor at, int lane)
    {
        if (!at.IsValid) { Clear(); return; }
        if (pin < 0) { Reset(at, false, lane); return; }
        int dir = at.Direction >= 0 ? 1 : -1;
        int found = -1;
        for (int k = pin; k < path.Count && found < 0; k++)
        {
            var s = path[k];
            if (s.track == at.Track && s.dir == dir && Within(s, at.Distance)) found = k;
        }
        if (found < 0) { Reset(at, false, lane); return; }
        pin = found;
        pinAt = at.Distance;
        Trim();
        ExtendFront(lane);
    }

    /// <summary>
    /// 역주행(진행 방향을 뒤집은 커서 at — 같은 자리): 길을 거꾸로 뒤집어 뒤 차량이 놓인 갈래를 새 앞길로 삼고 계획을 그 갈래로 다시 채운다.
    /// 앞 차량이 지난 갈래는 새 뒷길이 된다.
    /// </summary>
    public void Reverse(MineRailCursor at, int lane)
    {
        if (!at.IsValid) { Clear(); return; }
        if (pin < 0) { Reset(at, false, lane); return; }
        path.Reverse();
        for (int i = 0; i < path.Count; i++)
        {
            var s = path[i];
            (s.from, s.to) = (s.to, s.from);
            (s.startNode, s.endNode) = (s.endNode, s.startNode);
            s.dir = -s.dir;
            path[i] = s;
        }
        pin = path.Count - 1 - pin;
        var here = path[pin];
        int dir = at.Direction >= 0 ? 1 : -1;
        if (here.track != at.Track || here.dir != dir || !Within(here, at.Distance)) { Reset(at, false, lane); return; }
        pinAt = at.Distance;
        Plan.Clear();
        for (int i = pin + 1; i < path.Count; i++)
        {
            var s = path[i];
            if (s.startNode != null) Plan.Record(s.startNode, new MineRailCursor { Track = s.track, Distance = s.from, Direction = s.dir });
        }
        Trim();
        ExtendFront(lane);
    }

    /// <summary>핀에서 진행 방향으로 offset칸(음수 = 뒤) 떨어진 길 위 점. 길 끝 너머는 그 끝의 접선 직선.</summary>
    public Vector2 PointAt(float offset)
    {
        if (pin < 0) return Vector2.zero;
        var s = path[pin];
        if (offset >= 0f)
        {
            float left = offset, room = Mathf.Abs(s.to - pinAt);
            if (left <= room) return s.track.PointAt(pinAt + s.dir * left);
            left -= room;
            for (int i = pin + 1; i < path.Count; i++)
            {
                s = path[i];
                if (left <= s.Length) return s.track.PointAt(s.from + s.dir * left);
                left -= s.Length;
            }
            s = path[path.Count - 1];
            Vector2 end = s.track.PointAt(s.to, out var tangent);
            return end + tangent * (s.dir * left);
        }
        else
        {
            float left = -offset, room = Mathf.Abs(pinAt - s.from);
            if (left <= room) return s.track.PointAt(pinAt - s.dir * left);
            left -= room;
            for (int i = pin - 1; i >= 0; i--)
            {
                s = path[i];
                if (left <= s.Length) return s.track.PointAt(s.to - s.dir * left);
                left -= s.Length;
            }
            s = path[0];
            Vector2 start = s.track.PointAt(s.from, out var tangent);
            return start - tangent * (s.dir * left);
        }
    }

    /// <summary>
    /// 지금 길에서 두 차량 자세: 각 차량의 두 축을 길 위에 놓는다. locoLeads면 차량 x = 진행 거리, 아니면 −진행 거리.
    /// mirror는 외형 거울 부호(위 축 방향)다.
    /// </summary>
    public void Pose(bool locoLeads, int mirror, in Geometry g, out CarPose loco, out CarPose ore)
    {
        float sign = locoLeads ? 1f : -1f;
        loco = Car(Mathf.Min(g.locoAxles.x, g.locoAxles.y), Mathf.Max(g.locoAxles.x, g.locoAxles.y), sign, mirror);
        ore = Car(Mathf.Min(g.oreAxles.x, g.oreAxles.y), Mathf.Max(g.oreAxles.x, g.oreAxles.y), sign, mirror);
    }

    /// <summary>공중: 두 차량을 핀 pin에서 같은 +x 축(axis)으로 둔 직선 강체.</summary>
    public static void Rigid(Vector2 pin, Vector2 axis, int mirror, out CarPose loco, out CarPose ore)
    {
        axis = axis.sqrMagnitude > 1e-8f ? axis.normalized : Vector2.right * (mirror >= 0 ? 1f : -1f);
        loco = CarPose.Make(pin, axis, mirror);
        ore = loco;
    }

    /// <summary>차량 좌표 사각형(x0~x1, y0~y1)의 월드 상자.</summary>
    public static Box BodyBox(in CarPose p, float x0, float x1, float y0, float y1)
        => new Box { center = p.Point((x0 + x1) * .5f, (y0 + y1) * .5f), size = new Vector2(Mathf.Abs(x1 - x0), Mathf.Abs(y1 - y0)), degrees = p.Degrees };

    /// <summary>기관차 몸 상자(빈·적재 공통 꼭대기 locoTop).</summary>
    public static Box LocoBox(in CarPose p, in Geometry g) => BodyBox(p, g.locoRear, g.frontReach, g.bottom, g.locoTop);
    /// <summary>광석차 몸 상자(적재면 꼭대기 loadedTop).</summary>
    public static Box OreBox(in CarPose p, in Geometry g, bool loaded) => BodyBox(p, -g.rearReach, g.oreFront, g.bottom, loaded ? g.loadedTop : g.oreTop);

    /// <summary>
    /// Editor 템플릿 검사(M3)·회귀용: 핀이 커서 at에 선(뒷길은 레일을 거꾸로 굴려 채움 — 세우기와 같다) 조합 광차의 차량별 몸 상자.
    /// 지금 레일망(MineRailNetwork)에 at의 선로가 있어야 한다. 정적 작업용 사본을 쓴다(메인 스레드 전용).
    /// </summary>
    public static void Footprint(MineRailCursor at, bool locoLeads, bool loaded, in Geometry g, out Box loco, out Box ore)
    {
        scratch.Reset(at, false, 0);
        Vector2 heading = at.Heading;
        int travel = heading.x >= 0f ? 1 : -1;
        scratch.Pose(locoLeads, travel * (locoLeads ? 1 : -1), g, out var lp, out var op);
        loco = LocoBox(lp, g);
        ore = OreBox(op, g, loaded);
        scratch.Clear();
    }

    /// <summary>
    /// Editor 템플릿 검사(M3 — 폐광 3차 G9)용: 꺾은선 points(방 로컬 레일 윗면) 위 거리 at에 핀이 선 조합 광차의 차량별 몸 상자와 기관차 자세.
    /// heading = 진행 방향(+1 점 순서·−1 반대). 꺾은선 끝 너머는 그 끝의 접선 직선(실행 중 길 끝과 같다). 갈림 너머 다른 레일은 보지 않는다.
    /// 레일망 없이 계산한다(할당 없음).
    /// </summary>
    public static void Footprint(IReadOnlyList<Vector2> points, float at, int heading, bool locoLeads, bool loaded, in Geometry g,
        out Box loco, out Box ore, out CarPose locoPose)
    {
        float length = MineRailPath.Length(points);
        float sign = (heading >= 0 ? 1f : -1f) * (locoLeads ? 1f : -1f);   // 차량 +x 방향 = 꺾은선 거리 증가 방향 × sign
        Vector2 ahead = PolyPoint(points, length, at + sign * .5f) - PolyPoint(points, length, at - sign * .5f);
        int mirror = ahead.x >= 0f ? 1 : -1;
        locoPose = PolyCar(points, length, at, sign, Mathf.Min(g.locoAxles.x, g.locoAxles.y), Mathf.Max(g.locoAxles.x, g.locoAxles.y), mirror);
        var orePose = PolyCar(points, length, at, sign, Mathf.Min(g.oreAxles.x, g.oreAxles.y), Mathf.Max(g.oreAxles.x, g.oreAxles.y), mirror);
        loco = LocoBox(locoPose, g);
        ore = OreBox(orePose, g, loaded);
    }

    // ── 내부 ─────────────────────────────

    // 꺾은선 위 거리 d의 점(끝 너머는 접선 직선).
    private static Vector2 PolyPoint(IReadOnlyList<Vector2> points, float length, float d)
    {
        int n = points.Count;
        if (n < 2) return n == 1 ? points[0] : Vector2.zero;
        if (d < 0f)
        {
            Vector2 t = (points[1] - points[0]).normalized;
            return points[0] + t * d;
        }
        if (d > length)
        {
            Vector2 t = (points[n - 1] - points[n - 2]).normalized;
            return points[n - 1] + t * (d - length);
        }
        for (int i = 0; i + 1 < n; i++)
        {
            float seg = (points[i + 1] - points[i]).magnitude;
            if (d <= seg || i + 2 == n) return seg > 1e-6f ? Vector2.Lerp(points[i], points[i + 1], Mathf.Clamp01(d / seg)) : points[i];
            d -= seg;
        }
        return points[n - 1];
    }

    private static CarPose PolyCar(IReadOnlyList<Vector2> points, float length, float at, float sign, float x1, float x2, int mirror)
    {
        Vector2 p1 = PolyPoint(points, length, at + sign * x1), p2 = PolyPoint(points, length, at + sign * x2);
        Vector2 axis = p2 - p1;
        axis = axis.sqrMagnitude > 1e-8f ? axis.normalized : Vector2.right * mirror;
        return CarPose.Make(p1 - axis * x1, axis, mirror);
    }

    private CarPose Car(float x1, float x2, float sign, int mirror)
    {
        Vector2 p1 = PointAt(x1 * sign), p2 = PointAt(x2 * sign);
        Vector2 axis = p2 - p1;
        axis = axis.sqrMagnitude > 1e-8f ? axis.normalized : Vector2.right * sign;
        return CarPose.Make(p1 - axis * x1, axis, mirror);
    }

    // 선로 위 distance에서 dir 쪽으로 처음 만나는 마디(없으면 null)와 그 자리(없으면 선로 끝).
    private static float EndOf(MineRailNetwork.Track track, float distance, int dir, out MineRailNetwork.Node node)
    {
        node = track.NextNode(distance, dir, out float at);
        return at;
    }

    private static bool Within(in Segment s, float distance)
    {
        float lo = Mathf.Min(s.from, s.to), hi = Mathf.Max(s.from, s.to);
        return distance >= lo - 1e-3f && distance <= hi + 1e-3f;
    }

    private float Behind()
    {
        float sum = Mathf.Abs(pinAt - path[pin].from);
        for (int i = 0; i < pin; i++) sum += path[i].Length;
        return sum;
    }

    private float Ahead()
    {
        float sum = Mathf.Abs(path[pin].to - pinAt);
        for (int i = pin + 1; i < path.Count; i++) sum += path[i].Length;
        return sum;
    }

    // 뒷길 채우기: 첫 구간 시작 마디에서 거꾸로 가장 곧은 갈래를 골라 KeepBehind칸까지 앞에 끼운다.
    private void FillBehind()
    {
        float behind = Behind();
        for (int guard = 0; guard < 12 && behind < KeepBehind; guard++)
        {
            var first = path[0];
            var node = first.startNode;
            if (node == null || node.IsDeadEnd) return;
            var arriving = new MineRailCursor { Track = first.track, Distance = first.from, Direction = -first.dir };
            if (!MineRailNetwork.Choose(node, arriving, 0, out var back)) return;
            float end = EndOf(back.Track, back.Distance, back.Direction, out var farNode);
            var seg = new Segment
            {
                track = back.Track,
                dir = -back.Direction,
                from = end,
                to = back.Distance,
                startNode = farNode,
                endNode = node,
            };
            if (seg.Length < 1e-4f) return;
            path.Insert(0, seg);
            pin++;
            behind += seg.Length;
        }
    }

    // 앞길 늘이기: 끝 구간이 마디 앞에서 끝났으면(착지·역주행 뒤) 같은 선로로 다음 마디까지 늘이고, 마디마다 계획(없으면 lane)대로 다음 구간을 붙인다.
    private void ExtendFront(int lane)
    {
        float ahead = Ahead();
        for (int guard = 0; guard < 12 && ahead < FrontNeed; guard++)
        {
            int lastIndex = path.Count - 1;
            var last = path[lastIndex];
            if (last.endNode == null)
            {
                float end = EndOf(last.track, last.to, last.dir, out var node);
                if (Mathf.Abs(end - last.to) < 1e-4f) return;   // 선로 끝(열린 끝) — 너머는 직선
                ahead += Mathf.Abs(end - last.to);
                last.to = end;
                last.endNode = node;
                path[lastIndex] = last;
                continue;
            }
            var junction = last.endNode;
            if (junction.IsDeadEnd) return;   // 장치가 붙은 막다른 끝 — 너머는 직선
            var arriving = new MineRailCursor { Track = last.track, Distance = last.to, Direction = last.dir };
            if (!(Plan.TryGet(junction, out var chosen) && MineRailNetwork.Continues(junction, arriving, chosen)))
            {
                if (!MineRailNetwork.Choose(junction, arriving, lane, out chosen)) return;
                Plan.Record(junction, chosen);
            }
            float to = EndOf(chosen.Track, chosen.Distance, chosen.Direction, out var next);
            var seg = new Segment
            {
                track = chosen.Track,
                dir = chosen.Direction >= 0 ? 1 : -1,
                from = chosen.Distance,
                to = to,
                startNode = junction,
                endNode = next,
            };
            if (seg.Length < 1e-4f) return;
            path.Add(seg);
            ahead += seg.Length;
        }
    }

    // 핀 뒤로 KeepBehind칸을 넘는 구간을 버린다(핀 구간은 남긴다).
    private void Trim()
    {
        float behind = Behind();
        while (pin > 0 && behind - path[0].Length >= KeepBehind)
        {
            behind -= path[0].Length;
            path.RemoveAt(0);
            pin--;
        }
    }
}
