using System;
using System.Collections.Generic;

/// <summary>추격 규칙 계산에 쓰는 수학 도구(Unity에 기대지 않아 편집기 밖에서도 검사할 수 있다).</summary>
public static class DestroyerChaseMath
{
    public static double Clamp(double v, double min, double max) => Math.Max(min, Math.Min(max, v));
    public static double Clamp01(double v) => Clamp(v, 0, 1);
    public static double Lerp(double a, double b, double t) => a + (b - a) * t;
    public static double Smooth(double t)
    {
        t = Clamp01(t);
        return t * t * (3 - 2 * t);
    }

    /// <summary>b에서 a까지 도는 가장 짧은 각(라디안).</summary>
    public static double AngleDelta(double a, double b)
    {
        double d = a - b;
        return Math.Atan2(Math.Sin(d), Math.Cos(d));
    }

    public static double Distance(double x0, double y0, double x1, double y1)
    {
        double dx = x1 - x0, dy = y1 - y0;
        return Math.Sqrt(dx * dx + dy * dy);
    }

    /// <summary>점에서 선분까지의 거리.</summary>
    public static double SegmentDistance(double px, double py, double ax, double ay, double bx, double by)
    {
        double dx = bx - ax, dy = by - ay, l = dx * dx + dy * dy;
        double t = l > 0 ? Clamp01(((px - ax) * dx + (py - ay) * dy) / l) : 0;
        return Distance(px, py, ax + dx * t, ay + dy * t);
    }

    /// <summary>반올림(0.5는 위로). Math.Round의 짝수 반올림을 쓰면 격자 자리가 한 칸씩 어긋난다.</summary>
    public static double Round(double v) => Math.Floor(v + 0.5);

    public static int Floor(double v) => (int)Math.Floor(v);

    /// <summary>모서리를 반지름 radius의 원호로 둥글린 꺾은선. 직각으로 꺾이는 길을 보스가 관절이 꺾이는 한계 안에서 돌 수 있게 한다.</summary>
    public static List<ChasePoint> RoundCorners(IReadOnlyList<ChasePoint> points, double radius, double step)
    {
        var result = new List<ChasePoint>();
        if (points.Count < 3)
        {
            result.AddRange(points);
            return result;
        }
        result.Add(points[0]);
        for (int i = 1; i < points.Count - 1; i++)
        {
            ChasePoint a = points[i - 1], b = points[i], c = points[i + 1];
            double d1 = Distance(a.x, a.y, b.x, b.y), d2 = Distance(b.x, b.y, c.x, c.y);
            if (d1 < 1e-6 || d2 < 1e-6) continue;
            var u1 = new ChasePoint((a.x - b.x) / d1, (a.y - b.y) / d1);
            var u2 = new ChasePoint((c.x - b.x) / d2, (c.y - b.y) / d2);
            double cos = Clamp(u1.x * u2.x + u1.y * u2.y, -1, 1);
            if (Math.PI - Math.Acos(cos) < 0.05)
            {
                result.Add(b);
                continue;
            }
            double half = Math.Acos(cos) / 2;
            // 양 끝 구간은 나눠 쓸 이웃 모서리가 없어 거의 다 쓴다.
            double first = d1 * (i == 1 ? 0.98 : 0.5), last = d2 * (i == points.Count - 2 ? 0.98 : 0.5);
            double t = Math.Min(Math.Min(radius / Math.Tan(half), first), last);
            double r = t * Math.Tan(half);
            var p1 = new ChasePoint(b.x + u1.x * t, b.y + u1.y * t);
            var p2 = new ChasePoint(b.x + u2.x * t, b.y + u2.y * t);
            double bx = u1.x + u2.x, by = u1.y + u2.y, bl = Math.Sqrt(bx * bx + by * by);
            if (bl == 0) bl = 1;
            double cd = r / Math.Sin(half);
            double cx = b.x + bx / bl * cd, cy = b.y + by / bl * cd;
            double a1 = Math.Atan2(p1.y - cy, p1.x - cx), a2 = Math.Atan2(p2.y - cy, p2.x - cx);
            double turn = AngleDelta(a2, a1);
            int n = Math.Max(2, (int)Math.Ceiling(Math.Abs(turn) * r / step));
            for (int k = 0; k <= n; k++)
            {
                double angle = a1 + turn * k / n;
                result.Add(new ChasePoint(cx + Math.Cos(angle) * r, cy + Math.Sin(angle) * r));
            }
        }
        result.Add(points[points.Count - 1]);
        return result;
    }

    private const double DriveStep = 0.35;
    private const int DriveLimit = 6000;

    /// <summary>정해 둔 길을 회전 반경 radius 안에서 따라간 자취. heading은 처음 방향(없으면 길의 방향), look은 앞을 내다보는 거리.</summary>
    public static List<ChasePoint> Drive(IReadOnlyList<ChasePoint> points, double radius, double? heading = null, double look = 3)
    {
        var path = new DestroyerChasePath(points);
        double x = points[0].x, y = points[0].y, at = 0, angle;
        if (heading.HasValue) angle = heading.Value;
        else
        {
            ChasePoint d = path.Direction(0.6);
            angle = Math.Atan2(d.y, d.x);
        }
        var result = new List<ChasePoint> { new ChasePoint(x, y) };
        for (int n = 0; n < DriveLimit; n++)
        {
            at = Math.Max(at, path.Project(x, y, at, at + 4));
            if (at >= path.Length - 0.05) break;
            ChasePoint t = path.At(at + look);
            double want = Math.Atan2(t.y - y, t.x - x);
            angle += Clamp(AngleDelta(want, angle), -DriveStep / radius, DriveStep / radius);
            x += Math.Cos(angle) * DriveStep;
            y += Math.Sin(angle) * DriveStep;
            result.Add(new ChasePoint(x, y));
        }
        if (result.Count < 2) result.Add(points[points.Count - 1]);
        return result;
    }
}
