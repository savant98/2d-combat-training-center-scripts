using System;
using System.Collections.Generic;

/// <summary>동선 한 구간이 가는 방향.</summary>
public enum ChaseHeading { Right, Left, Up, Down }

/// <summary>동선의 꼭짓점과 꼭짓점 사이.</summary>
public sealed class ChaseSegment
{
    public int index, zone;
    public double start, end;
    public ChaseHeading heading;
    /// <summary>오르내림보다 옆으로 가는 쪽(비스듬한 굴에서도 −1 왼쪽, +1 오른쪽, 곧은 굴은 0).</summary>
    public int side;
    /// <summary>0보다 크면 이 구간에서만 쓰는 '길에서 벗어남' 거리(넓은 굴).</summary>
    public double lostDistance;
    public bool IsWide => lostDistance > 0;
}

/// <summary>
/// 코스 자료로 만든 실행용 길. Player 진행도(동선 위의 거리)와 보스 길을 잇는다.
/// 보스 길은 꺾은선을 둥글린 뒤 S자로 휘게 한 것이고, 되돌아 달리기 전·후 두 갈래다.
/// </summary>
public sealed class DestroyerChaseTrack
{
    private const double LaneStep = 0.4, CornerRadius = 5.4, TableStep = 0.5;
    private const double WaveWidth = 1.7, WaveLength = 19.5, WaveFade = 11;
    private const double LaneTurnRadius = 4.9, LaneLook = 2.2;

    private readonly double[] laneTable;
    private readonly DestroyerChasePath[] lanes;

    public DestroyerChaseTrack(DestroyerChaseCourse course)
    {
        Course = course;
        Route = new DestroyerChasePath(course.route);
        TurnBack = Route.LengthAt(course.turnBackVertex);
        Segments = BuildSegments(course, Route);
        lanes = new[] { BuildLane(course.laneBefore), BuildLane(course.laneAfter) };
        laneTable = BuildLaneTable(course);
    }

    public DestroyerChaseCourse Course { get; }
    public DestroyerChasePath Route { get; }
    public ChaseSegment[] Segments { get; }

    /// <summary>되돌아 달리기 시작하는 진행도.</summary>
    public double TurnBack { get; }

    public double Progress(ChaseMark mark) => Route.LengthAt(mark.vertex) + mark.offset;
    public DestroyerChasePath Lane(int index) => lanes[index];
    public int LaneIndex(double progress) => progress >= TurnBack ? 1 : 0;

    public ChaseSegment SegmentAt(double progress)
    {
        ChaseSegment result = Segments[0];
        foreach (var segment in Segments)
        {
            if (progress < segment.start) break;
            result = segment;
        }
        return result;
    }

    /// <summary>진행도에 대응하는 보스 길 위의 자리.</summary>
    public double LanePosition(double progress)
    {
        int last = laneTable.Length - 1;
        double q = DestroyerChaseMath.Clamp(progress, 0, Route.Length) / TableStep;
        int i = Math.Min(last - 1, DestroyerChaseMath.Floor(q));
        bool before = progress < TurnBack;
        if (before != (i + 1) * TableStep < TurnBack)
            return before ? laneTable[i] : laneTable[i + 1];
        return DestroyerChaseMath.Lerp(laneTable[i], laneTable[i + 1], q - i);
    }

    private static ChaseSegment[] BuildSegments(DestroyerChaseCourse course, DestroyerChasePath route)
    {
        var result = new ChaseSegment[route.Count - 1];
        for (int i = 0; i < result.Length; i++)
        {
            ChasePoint a = route[i], b = route[i + 1];
            double dx = b.x - a.x, dy = b.y - a.y, low = Math.Min(a.y, b.y) + 0.1;
            bool slope = Math.Abs(dy) > Math.Abs(dx) * 0.5;      // 비스듬한 굴은 오르막으로 본다
            int zone = 0;
            for (int k = 0; k < course.zones.Length; k++)
                if (low >= course.zones[k].bottom) zone = k;
            result[i] = new ChaseSegment
            {
                index = i,
                zone = zone,
                start = route.LengthAt(i),
                end = route.LengthAt(i + 1),
                heading = slope ? (dy > 0 ? ChaseHeading.Up : ChaseHeading.Down) : dx > 0 ? ChaseHeading.Right : ChaseHeading.Left,
                side = Math.Sign(dx),
            };
        }
        foreach (var wide in course.wideSegments)
            if (wide.segment >= 0 && wide.segment < result.Length)
                result[wide.segment].lostDistance = wide.lostDistance;
        return result;
    }

    /// <summary>곧은 곳에서만 S자로 크게 휘고, 굽은 곳으로 갈수록 줄인다. 마지막에 다듬어 관절이 꺾이는 한계 안에 둔다.</summary>
    private static DestroyerChasePath BuildLane(ChasePoint[] corners)
    {
        var baseLine = new DestroyerChasePath(DestroyerChaseMath.RoundCorners(corners, CornerRadius, LaneStep));
        int n = (int)Math.Ceiling(baseLine.Length / LaneStep);
        var turn = new double[n + 1];
        for (int i = 0; i <= n; i++)
        {
            double u = baseLine.Length * i / n;
            ChasePoint a = baseLine.Direction(u - 1.2), b = baseLine.Direction(u + 1.2);
            turn[i] = Math.Abs(DestroyerChaseMath.AngleDelta(Math.Atan2(b.y, b.x), Math.Atan2(a.y, a.x)));
        }
        int window = (int)DestroyerChaseMath.Round(WaveFade / LaneStep);
        var points = new ChasePoint[n + 1];
        for (int i = 0; i <= n; i++)
        {
            double near = 1;
            for (int k = -window; k <= window; k++)
            {
                int j = i + k;
                if (j >= 0 && j <= n && turn[j] > 0.2) near = Math.Min(near, Math.Abs(k) / (double)window);
            }
            double u = baseLine.Length * i / n;
            ChasePoint p = baseLine.At(u), d = baseLine.Direction(u);
            double offset = WaveWidth * DestroyerChaseMath.Smooth(near) * Math.Sin(u * Math.PI * 2 / WaveLength);
            points[i] = new ChasePoint(p.x - d.y * offset, p.y + d.x * offset);
        }
        for (int pass = 0; pass < 24; pass++)
        {
            var smoothed = new ChasePoint[points.Length];
            smoothed[0] = points[0];
            smoothed[n] = points[n];
            for (int i = 1; i < n; i++)
                smoothed[i] = new ChasePoint(
                    points[i].x * 0.5 + (points[i - 1].x + points[i + 1].x) * 0.25,
                    points[i].y * 0.5 + (points[i - 1].y + points[i + 1].y) * 0.25);
            points = smoothed;
        }
        return new DestroyerChasePath(DestroyerChaseMath.Drive(points, LaneTurnRadius, null, LaneLook));
    }

    private double[] BuildLaneTable(DestroyerChaseCourse course)
    {
        int n = (int)Math.Ceiling(Route.Length / TableStep);
        var table = new double[n + 1];
        int lane = 0;
        ChasePoint first = Route[0], back = Route[course.turnBackVertex];
        double u = lanes[0].Project(first.x, first.y, 0, lanes[0].Length);
        for (int i = 0; i <= n; i++)
        {
            double s = Math.Min(Route.Length, i * TableStep);
            ChasePoint p = Route.At(s);
            if (lane == 0 && s >= TurnBack)
            {
                lane = 1;
                u = lanes[1].Project(back.x, back.y, 0, course.laneAfterSearch);
            }
            u = Math.Max(u, lanes[lane].Project(p.x, p.y, Math.Max(0, u - 0.01), u + 5));
            table[i] = u;
        }
        return table;
    }
}
