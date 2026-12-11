using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 폐광 레일 다각선의 공용 규칙과 계산(2026-12-08 광차 P2). 실행(PropMineRail·MineRailNetwork·MineCart)과 Wave 격자 편집기가 같은 키·규칙을 쓴다.
/// - 배치 설정: 점 수 railPointCount(2~24), 점 i(1..23) = 시작점 기준 칸 오프셋 railPoint{i}X·Y(눈금 0.5칸, 가로 ±160·세로 ±90).
/// - 곡선(2026-12-10 경사면·곡선 레일): railCurveRadius(칸, 0 = 꺾은선 그대로)가 있으면 꺾이는 점을 그 반경의 원호로 둥글린다.
///   실제 레일 모양(표본)은 Sample 하나로만 얻는다 — 광차 주행·갈림길·착지(MineRailNetwork), 그림·걷는 면(PropMineRail),
///   격자 Tool 미리보기, 경로 분석(MineRailRoutes)·템플릿 검사가 모두 이 함수의 결과를 쓴다. 곡선을 끄면 편집 점을 그대로 복사한다.
/// - 시작점(점 0) = 레일 Prop 루트(1×1 칸의 가운데) + (0, −0.5) = 그 칸의 바닥선. 레일 점은 광차 바퀴 바닥이 닿는 레일 윗면이다.
/// - 경로 크레인 키(cranePathCount 등)와 일부러 다른 키를 쓴다. 크레인 키가 있으면 던전 생성 단계가 그 Prop을 크레인(쓸기 상자·붙기 반경)으로 분류한다.
/// </summary>
public static class MineRailPath
{
    public const string CountKey = "railPointCount";
    public const int MinPoints = 2, MaxPoints = 24;
    /// <summary>점 오프셋 눈금(칸)과 편집 한계(칸). 가로 160 = 비행 격자 가로(320칸 × 0.5)와 같다.</summary>
    public const float PointStep = .5f, LimitX = 160f, LimitY = 90f;
    /// <summary>레일 Prop 루트 → 시작점(칸 바닥선).</summary>
    public static readonly Vector2 StartLocal = new Vector2(0f, -.5f);

    /// <summary>
    /// 가대 다리 깊이(2차 재설계 R4d): 시작점 바닥선 아래 몇 칸까지 레일을 받치는 가대 다리를 그릴지(0 = 없음, 눈금 1칸).
    /// 다리는 모두 같은 바닥선(시작점 − 깊이)까지 내려간다. 외형만이며 판정은 없다.
    /// </summary>
    public const string TrestleKey = "railTrestle";
    public const float TrestleLimit = 40f;

    /// <summary>곡선 반경 키(칸, 0이거나 키가 없으면 꺾은선 — 예전과 같은 점).</summary>
    public const string CurveKey = "railCurveRadius";
    /// <summary>곡선 반경 한계·눈금(칸)과 원호를 나누는 최대 각도(도).</summary>
    public const float CurveLimit = 16f, CurveStep = .5f, ArcStepDegrees = 5f;
    /// <summary>
    /// 레일 양 끝에서 곧게 남길 길이(칸). 갈림길 방향을 재는 거리(MineRailNetwork.LookAhead)와 같다 — 도크·단말기·출입구 포트·갈림길 판정이 예전처럼 곧은 끝을 본다.
    /// </summary>
    public const float EndKeep = 2f;
    /// <summary>원호로 둥글리지 않는 꺾인 각(도): 이보다 곧거나 거의 되돌아가는 모서리.</summary>
    public const float MinTurnDegrees = .5f, MaxTurnDegrees = 179f;
    const int MaxArcSamples = 36;
    /// <summary>
    /// 걷는 면(Player·지상 적이 서는 통과 발판)을 만들 최대 기울기(도) = 모터 기본 최대 경사. 더 가파른 구간에는 걷는 면이 없다(광차는 달린다).
    /// </summary>
    public const float SurfaceMaxAngle = RaycastMotor2D.DefaultMaxSlopeAngle;

    public static string PointXKey(int index) => "railPoint" + index + "X";
    public static string PointYKey(int index) => "railPoint" + index + "Y";
    public static float Snap(float value, float limit) => Mathf.Clamp(Mathf.Round(value / PointStep) * PointStep, -limit, limit);
    /// <summary>점 오프셋 키(railPoint{i}X·Y)인지. 점 수 키(railPointCount)는 아니다.</summary>
    public static bool IsPointKey(string key) => key != null && key != CountKey && key.StartsWith("railPoint", System.StringComparison.Ordinal);
    /// <summary>곡선 반경 값을 범위·눈금으로 맞춘다(0 이하 = 끔).</summary>
    public static float SnapCurve(float radius) => radius <= 0f ? 0f : Mathf.Clamp(Mathf.Round(radius / CurveStep) * CurveStep, CurveStep, CurveLimit);

    /// <summary>
    /// 구간 하나가 걸을 수 있는 기울기인지(가로 길이가 있고 SurfaceMaxAngle + 모터 각도 여유 이하). 모터의 최소 바닥 법선(cos(최대 + 여유))과 같은 경계다.
    /// </summary>
    public static bool IsWalkable(Vector2 segment) => Mathf.Abs(segment.x) > 1e-4f
        && Mathf.Atan2(Mathf.Abs(segment.y), Mathf.Abs(segment.x)) * Mathf.Rad2Deg <= SurfaceMaxAngle + RaycastMotor2D.SlopeAngleEpsilon;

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

    // ── 곡선(2026-12-10) ─────────────────────────────

    /// <summary>
    /// 편집 점 c의 모서리 i(1..n−2)를 반경 radius의 원호로 둥글릴 자리. 접선 길이 = min(r·tan(꺾인 각/2), 양옆 구간 한도)이고,
    /// 한도는 안쪽 구간이면 길이/2(이웃 모서리 원호와 겹치지 않게), 끝 구간이면 길이 − EndKeep(0 이상 — 끝에서 EndKeep칸은 곧게 남김)이다.
    /// 꺾인 각이 MinTurnDegrees 미만·MaxTurnDegrees 초과이거나, 이웃 점과 겹치거나, 접선 길이가 1e-3 미만이면 false(꺾은선 그대로).
    /// enter·exit = 원호가 들어오는·나가는 접점, center = 원 중심, rEff = 실제 반경(≤ radius — 짧은 구간에서 줄어든다, false면 0),
    /// turnDegrees = 꺾인 각(이웃 점과 겹치면 0), side = +1 왼쪽(반시계)·−1 오른쪽으로 꺾임.
    /// </summary>
    public static bool Fillet(IReadOnlyList<Vector2> c, int i, float radius, out Vector2 enter, out Vector2 exit,
                              out Vector2 center, out float rEff, out float turnDegrees, out float side)
    {
        int n = c?.Count ?? 0;
        enter = exit = center = i >= 0 && i < n ? c[i] : Vector2.zero;
        rEff = 0f; turnDegrees = 0f; side = 0f;
        if (n < 3 || i < 1 || i > n - 2) return false;
        Vector2 a = c[i - 1], p = c[i], b = c[i + 1];
        Vector2 inDir = p - a, outDir = b - p;
        float inLen = inDir.magnitude, outLen = outDir.magnitude;
        if (inLen < 1e-4f || outLen < 1e-4f) return false;
        inDir /= inLen; outDir /= outLen;
        float cross = inDir.x * outDir.y - inDir.y * outDir.x;
        // 꺾인 각(0 = 곧음). acos(내적)은 180°에 가까운 꺾임(머리핀)에서 float 오차가 커져 tan(꺾인 각/2)로 구한 반경·중심이
        // 접선 끝(exit)과 어긋나고 마지막 현이 원호 간격보다 더 꺾였다. atan2(|외적|, 내적)는 모든 각에서 정밀하다.
        float turn = Mathf.Atan2(Mathf.Abs(cross), Vector2.Dot(inDir, outDir));
        turnDegrees = turn * Mathf.Rad2Deg;
        side = cross >= 0f ? 1f : -1f;
        if (radius <= 0f || turnDegrees < MinTurnDegrees || turnDegrees > MaxTurnDegrees) return false;
        float half = Mathf.Tan(turn * .5f);
        float maxIn = i - 1 == 0 ? inLen - EndKeep : inLen * .5f;
        float maxOut = i + 1 == n - 1 ? outLen - EndKeep : outLen * .5f;
        float tangent = Mathf.Min(radius * half, Mathf.Max(0f, Mathf.Min(maxIn, maxOut)));
        if (tangent < 1e-3f) return false;
        rEff = Mathf.Min(radius, tangent / half);
        enter = p - inDir * tangent;
        exit = p + outDir * tangent;
        center = enter + new Vector2(-inDir.y, inDir.x) * (side * rEff);
        return true;
    }

    /// <summary>
    /// 편집 점(꺾은선) → 실제 레일 모양(표본). 모든 사용처가 이 함수 하나를 쓴다.
    /// radius ≤ 0이거나 점이 3개 미만이면 입력을 그대로 복사한다(곡선 끔 — 예전과 비트 단위로 같은 점, 겹친 점도 그대로).
    /// 곡선이면 모서리마다 Fillet 자리에 원호를 ArcStepDegrees 이하 간격(모서리당 최대 36조각)으로 넣는다. 양 끝점은 바뀌지 않는다.
    /// 직전 점과 거의 같은 점(제곱 거리 1e-8 이하)은 넣지 않는다.
    /// sharp를 주면 둥글리지 않은 안쪽 꼭짓점(볼트 고리 자리 — 곡선 끔이면 안쪽 점 전부, 곡선이면 곧은 모서리를 뺀 둥글리지 못한 모서리)을 담는다.
    /// output·sharp는 비우고 채운다(할당 없음 — 목록 용량이 모자랄 때만 늘어난다).
    /// </summary>
    public static void Sample(IReadOnlyList<Vector2> control, float radius, List<Vector2> output, List<Vector2> sharp = null)
    {
        output.Clear();
        sharp?.Clear();
        int n = control?.Count ?? 0;
        if (n == 0) return;
        if (radius <= 0f || n < 3)
        {
            for (int i = 0; i < n; i++) output.Add(control[i]);
            if (sharp != null) for (int i = 1; i < n - 1; i++) sharp.Add(control[i]);
            return;
        }
        output.Add(control[0]);
        for (int i = 1; i < n - 1; i++)
        {
            Vector2 p = control[i];
            if (!Fillet(control, i, radius, out var enter, out var exit, out var center, out _, out float turnDegrees, out float side))
            {
                AddPoint(output, p);
                // 곧은 모서리(꺾인 각 0.5° 미만)는 고리를 달지 않는다. 이웃 점과 겹친 모서리는 꺾인 자리일 수 있어 단다.
                bool overlapped = (p - control[i - 1]).sqrMagnitude < 1e-8f || (control[i + 1] - p).sqrMagnitude < 1e-8f;
                if (sharp != null && (overlapped || turnDegrees >= MinTurnDegrees)) sharp.Add(p);
                continue;
            }
            float turn = side * turnDegrees * Mathf.Deg2Rad;
            int steps = Mathf.Clamp(Mathf.CeilToInt(turnDegrees / ArcStepDegrees), 1, MaxArcSamples);
            Vector2 from = enter - center;
            AddPoint(output, enter);
            for (int s = 1; s < steps; s++) AddPoint(output, center + Rotate(from, turn * s / steps));
            AddPoint(output, exit);
        }
        // 끝점은 편집 점 그대로(직전 점과 거의 겹쳐 빠졌으면 그 자리를 끝점으로 바꾼다).
        Vector2 last = control[n - 1];
        if (output.Count >= 2 && (output[output.Count - 1] - last).sqrMagnitude <= 1e-8f) output[output.Count - 1] = last;
        else output.Add(last);
    }

    private static void AddPoint(List<Vector2> output, Vector2 p)
    {
        if (output.Count == 0 || (output[output.Count - 1] - p).sqrMagnitude > 1e-8f) output.Add(p);
    }

    private static Vector2 Rotate(Vector2 v, float radians)
    {
        float c = Mathf.Cos(radians), s = Mathf.Sin(radians);
        return new Vector2(v.x * c - v.y * s, v.x * s + v.y * c);
    }

    // ── 걷는 면(2026-12-10) ─────────────────────────────

    /// <summary>
    /// 표본 points에서 걷는 면 조각이 될 묶음(표본 번호 [x, y], x &lt; y)을 runs에 채우고(null이면 세기만) 수를 돌려준다.
    /// 한 묶음 = 걸을 수 있고(IsWalkable) 가로 방향(dx 부호)이 같은 연속 구간. 가파른·수직 구간과 방향이 바뀌는 점에서 끊는다.
    /// 길이가 거의 0인 구간(겹친 점)은 묶음을 끊지 않고 건너뛴다(조각 점을 채울 때 겹친 점은 하나만 넣는다).
    /// PropMineRail(실행 걷는 면)과 격자 Tool 정보 줄·회귀가 같은 규칙을 쓴다.
    /// </summary>
    public static int WalkableRuns(IReadOnlyList<Vector2> points, List<Vector2Int> runs = null)
    {
        runs?.Clear();
        int count = 0, n = points?.Count ?? 0, start = -1, end = -1;
        float sign = 0f;
        for (int j = 1; j < n; j++)
        {
            Vector2 d = points[j] - points[j - 1];
            if (d.sqrMagnitude <= 1e-10f)
            {
                if (start >= 0) end = j;
                continue;
            }
            if (IsWalkable(d))
            {
                float s = d.x > 0f ? 1f : -1f;
                if (start >= 0 && s == sign) { end = j; continue; }
                if (start >= 0) { runs?.Add(new Vector2Int(start, end)); count++; }
                start = j - 1; end = j; sign = s;
            }
            else if (start >= 0)
            {
                runs?.Add(new Vector2Int(start, end)); count++;
                start = -1;
            }
        }
        if (start >= 0) { runs?.Add(new Vector2Int(start, end)); count++; }
        return count;
    }

    /// <summary>
    /// 표본 points에서 걸을 수 없는(IsWalkable 거짓 — SurfaceMaxAngle보다 가파르거나 수직) 구간 길이의 합. stretches = 이어진 걸을 수 없는 구간 묶음 수.
    /// 길이가 거의 0인 구간은 세지 않는다.
    /// </summary>
    public static float SteepLength(IReadOnlyList<Vector2> points, out int stretches)
    {
        stretches = 0;
        float total = 0f;
        bool inside = false;
        int n = points?.Count ?? 0;
        for (int j = 1; j < n; j++)
        {
            Vector2 d = points[j] - points[j - 1];
            if (d.sqrMagnitude <= 1e-10f) continue;
            if (IsWalkable(d)) { inside = false; continue; }
            total += d.magnitude;
            if (!inside) stretches++;
            inside = true;
        }
        return total;
    }
}
