using System;
using System.Collections.Generic;

/// <summary>두 자세(자리와 방향)를 잇는 매끈한 곡선.</summary>
public sealed class ChaseCurve
{
    /// <summary>몸이 무리 없이 도는 회전 반경.</summary>
    public const double ComfortRadius = 4.4;
    private const int Steps = 36;
    private static readonly double[] Pulls = { 0.7, 1.1, 1.6, 2.2, 3 };

    public List<ChasePoint> points;
    public double length, minRadius, cost;

    /// <summary>회전 반경이 ComfortRadius 이상이면서 짧은 것을 고른다.</summary>
    public static ChaseCurve Between(double x0, double y0, ChasePoint d0, ChasePoint end, ChasePoint d1)
    {
        double distance = DestroyerChaseMath.Distance(x0, y0, end.x, end.y);
        ChaseCurve best = null;
        foreach (double pull0 in Pulls)
            foreach (double pull1 in Pulls)
            {
                ChaseCurve curve = Hermite(x0, y0, d0 * (pull0 * distance), end, d1 * (pull1 * distance));
                if (best == null || curve.cost < best.cost) best = curve;
            }
        return best;
    }

    private static ChaseCurve Hermite(double x0, double y0, ChasePoint t0, ChasePoint end, ChasePoint t1)
    {
        var points = new List<ChasePoint>(Steps + 1);
        double length = 0, radius = 99, lastAngle = 0, px = x0, py = y0;
        for (int i = 0; i <= Steps; i++)
        {
            double t = i / (double)Steps, t2 = t * t, t3 = t2 * t;
            double a = 2 * t3 - 3 * t2 + 1, b = t3 - 2 * t2 + t, c = -2 * t3 + 3 * t2, d = t3 - t2;
            double x = a * x0 + b * t0.x + c * end.x + d * t1.x, y = a * y0 + b * t0.y + c * end.y + d * t1.y;
            if (i > 0)
            {
                double step = DestroyerChaseMath.Distance(px, py, x, y), angle = Math.Atan2(y - py, x - px);
                if (i > 1 && step > 1e-6) radius = Math.Min(radius, step / Math.Max(1e-6, Math.Abs(DestroyerChaseMath.AngleDelta(angle, lastAngle))));
                lastAngle = angle;
                length += step;
            }
            points.Add(new ChasePoint(x, y));
            px = x;
            py = y;
        }
        return new ChaseCurve { points = points, length = length, minRadius = radius, cost = Math.Max(0, ComfortRadius - radius) * 6 + length * 0.12 };
    }
}
