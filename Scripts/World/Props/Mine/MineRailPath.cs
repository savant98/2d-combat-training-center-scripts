using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 폐광 레일 다각선의 공용 규칙과 계산(2026-12-08 광차 P2). 실행(PropMineRail·MineRailNetwork·MineCart)과 Wave 격자 편집기가 같은 키·규칙을 쓴다.
/// - 배치 설정: 점 수 railPointCount(2~8), 점 i(1..7) = 시작점 기준 칸 오프셋 railPoint{i}X·Y(눈금 0.5칸).
/// - 시작점(점 0) = 레일 Prop 루트(1×1 칸의 가운데) + (0, −0.5) = 그 칸의 바닥선. 레일 점은 광차 바퀴 바닥이 닿는 레일 윗면이다.
/// - 경로 크레인 키(cranePathCount 등)와 일부러 다른 키를 쓴다. 크레인 키가 있으면 던전 생성 단계가 그 Prop을 크레인(쓸기 상자·붙기 반경)으로 분류한다.
/// </summary>
public static class MineRailPath
{
    public const string CountKey = "railPointCount";
    public const int MinPoints = 2, MaxPoints = 8;
    /// <summary>점 오프셋 눈금(칸)과 편집 한계(칸).</summary>
    public const float PointStep = .5f, LimitX = 80f, LimitY = 60f;
    /// <summary>레일 Prop 루트 → 시작점(칸 바닥선).</summary>
    public static readonly Vector2 StartLocal = new Vector2(0f, -.5f);

    /// <summary>
    /// 가대 다리 깊이(2차 재설계 R4d): 시작점 바닥선 아래 몇 칸까지 레일을 받치는 가대 다리를 그릴지(0 = 없음, 눈금 1칸).
    /// 다리는 모두 같은 바닥선(시작점 − 깊이)까지 내려간다. 외형만이며 판정은 없다.
    /// </summary>
    public const string TrestleKey = "railTrestle";
    public const float TrestleLimit = 40f;

    public static string PointXKey(int index) => "railPoint" + index + "X";
    public static string PointYKey(int index) => "railPoint" + index + "Y";
    public static float Snap(float value, float limit) => Mathf.Clamp(Mathf.Round(value / PointStep) * PointStep, -limit, limit);

    /// <summary>열린 다각선의 길이.</summary>
    public static float Length(IReadOnlyList<Vector2> points)
    {
        float total = 0f;
        if (points == null) return 0f;
        for (int i = 1; i < points.Count; i++) total += Vector2.Distance(points[i - 1], points[i]);
        return total;
    }

    /// <summary>처음부터 distance만큼 간 점과 그 구간의 진행 방향(범위 밖이면 양 끝으로 자른다).</summary>
    public static Vector2 PointAt(IReadOnlyList<Vector2> points, float distance, out Vector2 tangent)
    {
        tangent = Vector2.right;
        if (points == null || points.Count == 0) return Vector2.zero;
        if (points.Count == 1) return points[0];
        for (int i = 1; i < points.Count; i++)
        {
            Vector2 a = points[i - 1], b = points[i];
            float segment = Vector2.Distance(a, b);
            if (segment > 1e-5f) tangent = (b - a) / segment;
            if (distance <= segment || i == points.Count - 1)
                return segment > 1e-5f ? Vector2.Lerp(a, b, Mathf.Clamp01(distance / segment)) : b;
            distance -= segment;
        }
        return points[points.Count - 1];
    }

    /// <summary>point에서 가장 가까운 다각선 위 거리. sqrDistance = 그 점까지 거리의 제곱.</summary>
    public static float Closest(IReadOnlyList<Vector2> points, Vector2 point, out float sqrDistance)
    {
        sqrDistance = float.PositiveInfinity;
        float best = 0f, walked = 0f;
        if (points == null || points.Count == 0) return 0f;
        if (points.Count == 1) { sqrDistance = (points[0] - point).sqrMagnitude; return 0f; }
        for (int i = 1; i < points.Count; i++)
        {
            Vector2 a = points[i - 1], b = points[i], ab = b - a;
            float length = ab.magnitude;
            float t = length > 1e-5f ? Mathf.Clamp01(Vector2.Dot(point - a, ab) / (length * length)) : 0f;
            float sqr = (a + ab * t - point).sqrMagnitude;
            if (sqr < sqrDistance) { sqrDistance = sqr; best = walked + length * t; }
            walked += length;
        }
        return best;
    }

    /// <summary>
    /// 이동 선분 from → to가 다각선을 위에서 아래로 지나는지(공중의 광차가 레일에 내려앉는 순간). 가파른 구간(기울기 60° 초과)에는 내려앉지 않는다.
    /// 지나면 그 자리의 다각선 위 거리 distance, 교차점 at, 이동 선분 위 비율 fraction(0 = from)을 준다. 여러 구간을 지나면 from에 가장 가까운 것.
    /// </summary>
    public static bool CrossesFromAbove(IReadOnlyList<Vector2> points, Vector2 from, Vector2 to, out float distance, out Vector2 at, out float fraction)
    {
        distance = 0f; at = to; fraction = 1f;
        if (points == null || points.Count < 2) return false;
        bool found = false;
        float walked = 0f;
        Vector2 move = to - from;
        for (int i = 1; i < points.Count; i++)
        {
            Vector2 a = points[i - 1], b = points[i], ab = b - a;
            float length = ab.magnitude;
            if (length < 1e-5f) continue;
            Vector2 tangent = ab / length;
            if (Mathf.Abs(tangent.x) >= .5f)
            {
                // 위쪽 법선(y > 0)으로 잰 부호 거리: 시작은 위(또는 면 위), 끝은 아래여야 한다.
                Vector2 up = tangent.x > 0f ? new Vector2(-tangent.y, tangent.x) : new Vector2(tangent.y, -tangent.x);
                float before = Vector2.Dot(from - a, up), after = Vector2.Dot(to - a, up);
                if (before >= -.02f && after < 0f && before - after > 1e-5f)
                {
                    float t = Mathf.Clamp01(before / (before - after));
                    Vector2 hit = from + move * t;
                    float along = Vector2.Dot(hit - a, tangent);
                    if (along >= -.05f && along <= length + .05f && (!found || t < fraction))
                    {
                        found = true;
                        fraction = t;
                        along = Mathf.Clamp(along, 0f, length);
                        at = a + tangent * along;
                        distance = walked + along;
                    }
                }
            }
            walked += length;
        }
        return found;
    }
}
