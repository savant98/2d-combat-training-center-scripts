using System;
using System.Collections.Generic;

/// <summary>길이로 자리를 찾는 꺾은선. 동선·보스 길·특수 구간의 길에 함께 쓴다.</summary>
public sealed class DestroyerChasePath
{
    private readonly ChasePoint[] points;
    private readonly double[] lengths;

    public DestroyerChasePath(IReadOnlyList<ChasePoint> source)
    {
        points = new ChasePoint[source.Count];
        lengths = new double[source.Count];
        for (int i = 0; i < points.Length; i++)
        {
            points[i] = source[i];
            if (i > 0)
                lengths[i] = lengths[i - 1] + DestroyerChaseMath.Distance(points[i - 1].x, points[i - 1].y, points[i].x, points[i].y);
        }
        Length = lengths[lengths.Length - 1];
    }

    /// <summary>보스가 도는 가장 작은 회전 반경.</summary>
    private const double TurnRadius = 4.7;

    /// <summary>모서리를 둥글린 뒤 보스가 관절이 꺾이는 한계 안에서 따라간 길. heading은 처음 방향(없으면 길의 방향).</summary>
    public static DestroyerChasePath Rounded(IReadOnlyList<ChasePoint> corners, double radius = 5, double? heading = null) =>
        new DestroyerChasePath(DestroyerChaseMath.Drive(DestroyerChaseMath.RoundCorners(corners, radius, 0.4), TurnRadius, heading));

    public double Length { get; }
    public int Count => points.Length;
    public ChasePoint this[int index] => points[index];

    /// <summary>index번째 점까지의 길이.</summary>
    public double LengthAt(int index) => lengths[index];

    private int Segment(double s)
    {
        int low = 0, high = points.Length - 1;
        while (high - low > 1)
        {
            int middle = (low + high) >> 1;
            if (lengths[middle] <= s) low = middle;
            else high = middle;
        }
        return low;
    }

    /// <summary>시작에서 s만큼 간 자리. 양 끝을 넘으면 끝 방향으로 곧게 이어 간다.</summary>
    public ChasePoint At(double s)
    {
        if (s <= 0)
            return Extend(points[1], points[0], -s);
        if (s >= Length)
            return Extend(points[points.Length - 2], points[points.Length - 1], s - Length);
        int low = Segment(s), high = low + 1;
        double span = lengths[high] - lengths[low];
        double t = (s - lengths[low]) / (span == 0 ? 1 : span);
        return new ChasePoint(DestroyerChaseMath.Lerp(points[low].x, points[high].x, t), DestroyerChaseMath.Lerp(points[low].y, points[high].y, t));
    }

    private static ChasePoint Extend(ChasePoint from, ChasePoint end, double distance)
    {
        double d = DestroyerChaseMath.Distance(from.x, from.y, end.x, end.y);
        if (d == 0) d = 1;
        return new ChasePoint(end.x + (end.x - from.x) / d * distance, end.y + (end.y - from.y) / d * distance);
    }

    private const double DirectionSpan = 0.55;

    /// <summary>s에서 나아가는 방향(앞뒤 0.55칸의 차이라 모서리에서도 부드럽다).</summary>
    public ChasePoint Direction(double s)
    {
        ChasePoint a = At(s - DirectionSpan), b = At(s + DirectionSpan);
        double d = DestroyerChaseMath.Distance(a.x, a.y, b.x, b.y);
        if (d == 0) d = 1;
        return new ChasePoint((b.x - a.x) / d, (b.y - a.y) / d);
    }

    /// <summary>(x, y)에 가장 가까운 자리. from~to만 본다 — 길이 가까이 겹치는 곳에서 엉뚱한 구간에 붙지 않게 한다.</summary>
    public double Project(double x, double y, double from, double to, out double distance)
    {
        int first = Segment(Math.Max(0, from));
        int last = Math.Min(points.Length - 2, Segment(Math.Min(Length, to)));
        double best = double.PositiveInfinity, result = lengths[first];
        for (int i = first; i <= last; i++)
        {
            ChasePoint a = points[i], b = points[i + 1];
            double dx = b.x - a.x, dy = b.y - a.y, squared = dx * dx + dy * dy;
            double t = squared > 0 ? DestroyerChaseMath.Clamp01(((x - a.x) * dx + (y - a.y) * dy) / squared) : 0;
            double qx = a.x + dx * t, qy = a.y + dy * t, d = (x - qx) * (x - qx) + (y - qy) * (y - qy);
            if (d >= best) continue;
            best = d;
            result = DestroyerChaseMath.Lerp(lengths[i], lengths[i + 1], t);
        }
        distance = Math.Sqrt(best);
        return result;
    }

    public double Project(double x, double y, double from, double to) => Project(x, y, from, to, out _);
}
