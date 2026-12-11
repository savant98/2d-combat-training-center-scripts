using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

/// <summary>
/// 폐광 레일·광차 도크·하역 단말기의 격자 Tool 그림과 경로 키 도우미(2026-12-08 광차 P2).
/// - 레일(PropMineRail): 배치 설정 railPointCount(2~24)·railPoint{i}X·Y(눈금 0.5칸, 가로 ±160·세로 ±90)·railCurveRadius(곡선 반경, 0 = 꺾은선).
///   점 0 = 놓은 칸의 바닥선(루트 + (0, −0.5)) = 레일 윗면(광차 바퀴 바닥).
///   크레인 경로 키(cranePath*)와 일부러 다른 키다 — 크레인 키가 있으면 방 생성·검사가 그 Prop을 크레인으로 분류한다.
/// - 곡선(2026-12-10): 통과 띠·레일 선은 실제 모양(표본 — PropMineRail.TryGetPath = MineRailPath.Sample)으로 그리고, 점 표식·번호는 편집 점(ControlPoints)에 찍는다.
///   곡선이면 편집 꺾은선을 흐린 회색으로 함께 그리고, 걸을 수 없는 구간(MineRailPath.SurfaceMaxAngle 초과 — Player·지상 적이 지나감)에 빨간 선을 덧그린다.
/// - 그림: 광차와 탑승자가 지나는 띠(레일 위 0.45~3칸 — 레일 위 통로는 3칸 이상 비운다. 탑승자는 지형을 통과하지만 광차는 지형에 닿으면 폭발한다.
///   가파른 경사 구간에서는 띠가 레일 선 아래로 내려간다 — 그 아래도 비운다),
///   레일 선, 점 번호, 시작점 사각형.
/// - 도크·하역 단말기: 레일 막다른 끝을 맞출 완충기 자리 고리(반지름 = MineRailNetwork.StopTolerance)와 출발·도착 방향 화살.
/// 설정 값 읽기·쓰기는 크레인 도우미(DungeonCranePaths.Value·With·Without — 키 이름과 무관한 일반 도우미)를 그대로 쓴다.
/// </summary>
public static class DungeonMineRailPaths
{
    /// <summary>레일 위로 비워야 하는 광차 몸 높이(칸 — 폐광 3차 G9: 조합 광차 적재 꼭대기 2.70 + 여유 = 템플릿 검사 M3 MineCartHeight).</summary>
    public const float ClearHeight = 2.72f;
    /// <summary>탑승한 Player 머리 높이(칸 — 템플릿 검사 M3 MineRiderHeight). 통과 띠 위에 점선으로 그린다(고체가 있으면 경고).</summary>
    public const float RiderHeight = 4.5f;
    /// <summary>광차 몸의 반 폭과 바닥 높이(칸 — G9: 조합 광차 앞 3.44·뒤 3.45 중 긴 쪽, 몸 아래 .35). 경사 구간에서는 띠가 레일 선 아래로 내려간다.</summary>
    public const float BodyHalfWidth = 3.45f, BodyBottom = .35f;
    /// <summary>걸을 수 없는 구간 표시 색(위험 빨강 — 격자 Tool 표시 전용).</summary>
    public static readonly Color SteepColor = new Color(1f, .22f, .18f);
    /// <summary>레일 선 색(폐광 테마 구분용 호박색 — 격자 Tool 표시 전용).</summary>
    public static readonly Color RailColor = new Color(1f, .62f, .22f);
    /// <summary>완충기 자리 표시 색(중립 기능 파랑 — 크레인 도크와 같은 색).</summary>
    public static readonly Color StopColor = new Color(.25f, .55f, 1f);

    public static bool IsRail(GameObject prefab) => prefab != null && prefab.GetComponent<PropMineRail>() != null;
    public static bool IsDock(GameObject prefab) => prefab != null && prefab.GetComponent<PropMineCartDock>() != null;
    public static bool IsTerminal(GameObject prefab) => prefab != null && prefab.GetComponent<PropMineCartTerminal>() != null;
    public static bool IsMineDevice(GameObject prefab) => IsRail(prefab) || IsDock(prefab) || IsTerminal(prefab);

    public static int PointCount(GameObject prefab, WaveDeviceSetting[] settings)
        => Mathf.Clamp(Mathf.RoundToInt(DungeonCranePaths.Value(prefab, settings, MineRailPath.CountKey, MineRailPath.MinPoints)), MineRailPath.MinPoints, MineRailPath.MaxPoints);

    /// <summary>점 오프셋(시작점 기준, [0] = (0, 0)). Prefab 기본값(점 1 = 오른쪽 8칸)을 따른다.</summary>
    public static List<Vector2> Offsets(GameObject prefab, WaveDeviceSetting[] settings)
    {
        int count = PointCount(prefab, settings);
        var list = new List<Vector2>(count) { Vector2.zero };
        for (int i = 1; i < count; i++)
            list.Add(new Vector2(DungeonCranePaths.Value(prefab, settings, MineRailPath.PointXKey(i), 0f), DungeonCranePaths.Value(prefab, settings, MineRailPath.PointYKey(i), 0f)));
        return list;
    }

    /// <summary>시작점(점 0, root 좌표계) = 놓은 칸의 바닥선.</summary>
    public static Vector2 Start(Vector2 root) => root + MineRailPath.StartLocal;

    /// <summary>곡선 반경(칸, 0 = 꺾은선). 레일 Prefab이면 실행 쪽 규칙(PropMineRail.CurveRadius), 아니면 키 해석.</summary>
    public static float CurveRadius(GameObject prefab, WaveDeviceSetting[] settings)
    {
        if (prefab != null && prefab.GetComponent<PropMineRail>() != null) return PropMineRail.CurveRadius(settings);
        return Mathf.Max(0f, DungeonCranePaths.Value(prefab, settings, MineRailPath.CurveKey, 0f));
    }

    /// <summary>편집 점(root 좌표계 — 꺾은선, 곡선을 켜도 바뀌지 않는다). 점 표식·번호·합류 검사용.</summary>
    public static List<Vector2> ControlPoints(GameObject prefab, Vector2 root, WaveDeviceSetting[] settings)
    {
        if (prefab != null && prefab.TryGetComponent<PropMineRail>(out var rail))
        {
            try
            {
                if (rail.TryGetControlPoints(settings ?? WaveDeviceSettings.None, out var local) && local != null && local.Length >= MineRailPath.MinPoints)
                    return local.Select(p => root + p).ToList();
            }
            catch (Exception) { /* Edit Mode에서 읽기가 실패하면 키 해석으로 대신한다. */ }
        }
        var start = Start(root);
        return Offsets(prefab, settings).Select(o => start + o).ToList();
    }

    /// <summary>레일 점(root 좌표계 — 실제 모양, 곡선이면 표본). 레일 Prefab이면 실행 쪽 읽기 API(PropMineRail.TryGetPath)를 정본으로 쓴다(키 해석과 같은 규칙).</summary>
    public static List<Vector2> Points(GameObject prefab, Vector2 root, WaveDeviceSetting[] settings)
    {
        if (prefab != null && prefab.TryGetComponent<PropMineRail>(out var rail))
        {
            try
            {
                if (rail.TryGetPath(settings ?? WaveDeviceSettings.None, out var local) && local != null && local.Length >= MineRailPath.MinPoints)
                    return local.Select(p => root + p).ToList();
            }
            catch (Exception) { /* Edit Mode에서 읽기가 실패하면 키 해석으로 대신한다. */ }
        }
        var start = Start(root);
        var control = Offsets(prefab, settings).Select(o => start + o).ToList();
        float curve = CurveRadius(prefab, settings);
        if (curve <= 0f) return control;
        var samples = new List<Vector2>();
        MineRailPath.Sample(control, curve, samples);
        return samples;
    }

    /// <summary>
    /// 곡선 때문에 실제 반경이 줄어든 모서리(편집 점 번호 i, 실제 반경 — 0이면 둥글리지 못함)를 result에 채운다(곡선 끔이면 없음).
    /// 짧은 구간(안쪽은 길이/2, 끝 구간은 길이 − MineRailPath.EndKeep)이 접선 길이를 자른 모서리다. 곧은 모서리는 세지 않는다.
    /// </summary>
    public static void ShrunkCorners(IReadOnlyList<Vector2> control, float radius, List<(int index, float actual)> result)
    {
        result.Clear();
        if (radius <= 0f || control == null) return;
        for (int i = 1; i < control.Count - 1; i++)
        {
            bool rounded = MineRailPath.Fillet(control, i, radius, out _, out _, out _, out float actual, out float turn, out _);
            if (turn < MineRailPath.MinTurnDegrees || turn > MineRailPath.MaxTurnDegrees) continue;
            if (!rounded) actual = 0f;
            if (actual < radius - 1e-3f) result.Add((i, actual));
        }
    }

    /// <summary>
    /// 끝점 end가 다른 레일의 편집 꺾은선에는 합류 거리(MineRailNetwork.JoinTolerance) 안인데 실제 모양(표본) 선에서는 밖인지 — 곡선 때문에 끊긴 합류.
    /// </summary>
    public static bool CurveBreaksJoin(Vector2 end, IReadOnlyList<Vector2> otherControl, IReadOnlyList<Vector2> otherSamples)
    {
        if (otherControl == null || otherSamples == null || otherControl.Count < 2) return false;
        float join = MineRailNetwork.JoinTolerance * MineRailNetwork.JoinTolerance;
        MineRailPath.Closest(otherControl, end, out float toControl);
        if (toControl > join) return false;
        MineRailPath.Closest(otherSamples, end, out float toSamples);
        return toSamples > join;
    }

    /// <summary>점(시작점 제외, 시작점 기준 오프셋)을 통째로 쓴 새 설정: railPointCount = 점 수 + 1(2~24), 눈금 0.5칸·한계로 자르고 쓰지 않는 번호의 키는 지운다.</summary>
    public static WaveDeviceSetting[] WithOffsets(GameObject prefab, WaveDeviceSetting[] settings, IReadOnlyList<Vector2> points)
    {
        int count = Mathf.Clamp((points?.Count ?? 0) + 1, MineRailPath.MinPoints, MineRailPath.MaxPoints);
        var result = DungeonCranePaths.With(prefab, settings, MineRailPath.CountKey, count);
        for (int i = 1; i < MineRailPath.MaxPoints; i++)
        {
            if (i < count)
            {
                var point = points != null && i - 1 < points.Count ? points[i - 1] : Vector2.zero;
                result = DungeonCranePaths.With(prefab, result, MineRailPath.PointXKey(i), MineRailPath.Snap(point.x, MineRailPath.LimitX));
                result = DungeonCranePaths.With(prefab, result, MineRailPath.PointYKey(i), MineRailPath.Snap(point.y, MineRailPath.LimitY));
            }
            else
            {
                result = DungeonCranePaths.Without(result, MineRailPath.PointXKey(i));
                result = DungeonCranePaths.Without(result, MineRailPath.PointYKey(i));
            }
        }
        return result;
    }

    public static Vector2 SnapOffset(Vector2 offset) => new Vector2(MineRailPath.Snap(offset.x, MineRailPath.LimitX), MineRailPath.Snap(offset.y, MineRailPath.LimitY));

    /// <summary>도크·하역 단말기의 완충기 자리(root 좌표계)와 방향(도크 = 출발, 단말기 = 들어옴; +1 오른쪽). 해당 장치가 아니면 false.</summary>
    public static bool TryStop(GameObject prefab, Vector2 root, WaveDeviceSetting[] settings, out Vector2 stop, out int direction, out bool dock)
    {
        stop = default; direction = 1; dock = false;
        if (prefab == null) return false;
        try
        {
            if (prefab.TryGetComponent<PropMineCartDock>(out var d)) { stop = root + d.StopLocal(settings, out direction); dock = true; return true; }
            if (prefab.TryGetComponent<PropMineCartTerminal>(out var t)) { stop = root + t.StopLocal(settings, out direction); return true; }
        }
        catch (Exception) { /* Edit Mode에서 읽기가 실패하면 그리지 않는다. */ }
        return false;
    }

    // 두 점의 통과 띠(조합 광차 몸 폭 × 레일 위 BodyBottom~ClearHeight)를 이은 볼록 다각형. 이 띠 안의 지형·고체 Prop은 광차를 폭발시킨다(탑승자 몸은 통과).
    private static List<Vector2> SegmentHull(Vector2 a, Vector2 b)
    {
        var points = new List<Vector2>();
        foreach (var p in new[] { a, b })
        {
            points.Add(new Vector2(p.x - BodyHalfWidth, p.y + BodyBottom)); points.Add(new Vector2(p.x + BodyHalfWidth, p.y + BodyBottom));
            points.Add(new Vector2(p.x + BodyHalfWidth, p.y + ClearHeight)); points.Add(new Vector2(p.x - BodyHalfWidth, p.y + ClearHeight));
        }
        var sorted = points.Distinct().OrderBy(p => p.x).ThenBy(p => p.y).ToList();
        if (sorted.Count < 3) return sorted;
        float Cross(Vector2 o, Vector2 u, Vector2 v) => (u.x - o.x) * (v.y - o.y) - (u.y - o.y) * (v.x - o.x);
        var hull = new List<Vector2>();
        foreach (var pass in new[] { sorted, Enumerable.Reverse(sorted).ToList() })
        {
            int start = hull.Count;
            foreach (var p in pass)
            {
                while (hull.Count >= start + 2 && Cross(hull[hull.Count - 2], hull[hull.Count - 1], p) <= 0f) hull.RemoveAt(hull.Count - 1);
                hull.Add(p);
            }
            hull.RemoveAt(hull.Count - 1);
        }
        return hull;
    }

    private static GUIStyle labelStyle;

    /// <summary>
    /// 격자 Tool 그림(WavePrefabVisuals.DrawRange에서 부른다). origin = 기준점의 화면 좌표, zoom = 칸당 픽셀.
    /// 레일: 통과 띠(흐린 호박색) → (곡선이면 편집 꺾은선 흐린 회색) → 레일 선(검은 몸통 + 호박색 윗선, 걸을 수 없는 구간 빨강) → 편집 점(시작 사각형·관절 원·번호).
    /// 도크·단말기: 완충기 자리 고리 + 방향 화살.
    /// 해당 장치가 아니면 false.
    /// </summary>
    public static bool Draw(GameObject prefab, Vector2 origin, float zoom, WaveDeviceSetting[] settings, float alpha = 1f)
    {
        bool rail = IsRail(prefab);
        bool stopDevice = TryStop(prefab, Vector2.zero, settings, out var stop, out int direction, out bool dock) && !rail;
        if (!rail && !stopDevice) return false;
        if (Event.current != null && Event.current.type != EventType.Repaint) return true;
        alpha = Mathf.Clamp01(alpha);
        Vector2 S(Vector2 local) => origin + new Vector2(local.x, -local.y) * zoom;
        Color Rail(float a) => new Color(RailColor.r, RailColor.g, RailColor.b, a * alpha);
        Color Stop(float a) => new Color(StopColor.r, StopColor.g, StopColor.b, a * alpha);
        var labels = new List<(Vector2 at, string text, Color color)>();
        Handles.BeginGUI();
        try
        {
            if (rail)
            {
                var points = Points(prefab, Vector2.zero, settings);
                Handles.color = Rail(.08f);
                for (int i = 0; i + 1 < points.Count; i++)
                {
                    var hull = SegmentHull(points[i], points[i + 1]).Select(p => (Vector3)S(p)).ToArray();
                    if (hull.Length >= 3) Handles.DrawAAConvexPolygon(hull);
                }
                // 탑승자 머리 선(G9 — 레일 위 RiderHeight 점선): 이 선 아래의 고체는 탑승 중 머리에 닿는다(템플릿 검사 M3 경고).
                if (points.Count >= 2)
                {
                    Handles.color = Rail(.35f);
                    Handles.DrawDottedLine(S(points[0] + new Vector2(0f, RiderHeight)), S(points[1] + new Vector2(0f, RiderHeight)), 4f);
                    for (int i = 1; i + 1 < points.Count; i++)
                        Handles.DrawDottedLine(S(points[i] + new Vector2(0f, RiderHeight)), S(points[i + 1] + new Vector2(0f, RiderHeight)), 4f);
                }
                var control = ControlPoints(prefab, Vector2.zero, settings);
                bool curved = CurveRadius(prefab, settings) > 0f && control.Count >= 3;
                // 곡선이면 편집 꺾은선(점을 잇는 선)을 흐린 회색으로 먼저 그린다(점 표식은 이 꺾은선의 꼭짓점이다).
                if (curved)
                {
                    Handles.color = new Color(.75f, .75f, .78f, .3f * alpha);
                    Handles.DrawAAPolyLine(1.5f, control.Select(p => (Vector3)S(p)).ToArray());
                }
                var line = points.Select(p => (Vector3)S(p)).ToArray();
                Handles.color = new Color(.04f, .04f, .05f, .9f * alpha);
                Handles.DrawAAPolyLine(Mathf.Max(3.5f, zoom * .16f), line);
                Handles.color = Rail(.95f);
                Handles.DrawAAPolyLine(2.5f, line);
                // 걸을 수 없는 구간(걷는 면이 없는 가파른·수직 구간 — Player·지상 적이 지나가고 광차는 달림)에 빨간 선을 덧그린다.
                Handles.color = new Color(SteepColor.r, SteepColor.g, SteepColor.b, .95f * alpha);
                for (int i = 0; i + 1 < points.Count; i++)
                {
                    Vector2 d = points[i + 1] - points[i];
                    if (d.sqrMagnitude > 1e-10f && !MineRailPath.IsWalkable(d)) Handles.DrawAAPolyLine(3f, S(points[i]), S(points[i + 1]));
                }
                // 가대 다리(배치 설정 railTrestle — 2차 재설계 R4d): 실행 그림과 같은 자리 규칙(PropMineRail.TryGetTrestle)으로 흐린 흰 다리·붉은 발을 그린다.
                if (prefab.TryGetComponent<PropMineRail>(out var railProp))
                {
                    bool legs = false;
                    float ground = 0f;
                    List<Vector2> tops = null;
                    try { legs = railProp.TryGetTrestle(settings ?? WaveDeviceSettings.None, out ground, out tops); }
                    catch (Exception) { /* Edit Mode에서 읽기가 실패하면 그리지 않는다. */ }
                    if (legs)
                    {
                        var half = railProp.TrestleHalfWidths;
                        foreach (var top in tops)
                            foreach (int side in new[] { -1, 1 })
                            {
                                Handles.color = new Color(.86f, .9f, .97f, .55f * alpha);
                                Handles.DrawAAPolyLine(2f, S(new Vector2(top.x + side * half.x, top.y)), S(new Vector2(top.x + side * half.y, ground)));
                                Handles.color = new Color(1f, .25f, .2f, .85f * alpha);
                                Handles.DrawSolidDisc(S(new Vector2(top.x + side * half.y, ground + .2f)), Vector3.forward, Mathf.Max(1.5f, zoom * .06f));
                            }
                        labels.Add((S(new Vector2(tops[0].x, ground)) + new Vector2(4f, -14f), "가대 바닥선", new Color(.86f, .9f, .97f)));
                    }
                }
                // 점 표식·번호는 편집 점에 찍는다(곡선 표본마다 번호가 찍히지 않게).
                float joint = Mathf.Max(2.5f, zoom * .13f);
                for (int i = 0; i < control.Count; i++)
                {
                    var p = S(control[i]);
                    if (i == 0) EditorGUI.DrawRect(new Rect(p.x - joint, p.y - joint, joint * 2f, joint * 2f), Rail(.95f));
                    else { Handles.color = Rail(curved ? .6f : .95f); Handles.DrawSolidDisc(p, Vector3.forward, joint); }
                    labels.Add((p + new Vector2(joint + 2f, -joint - 12f), i == 0 ? "0 시작" : i == control.Count - 1 ? i + " 끝" : i.ToString(), RailColor));
                }
            }
            else
            {
                // 적재 호퍼(2차 재설계)는 배치 설정이 없고 실행할 때 레일 끝이 닿은 쪽을 완충기로 고른다 — 왼쪽·오른쪽 자리를 함께 그린다.
                bool hopper = dock && prefab.TryGetComponent<PropMineCartDock>(out var hopperDock) && hopperDock.IsHopper;
                DrawStopMark(stop, direction, hopper ? "호퍼: 레일 끝(왼·오 자동)" : dock ? "도크: 레일 끝" : "하역: 레일 끝");
                if (hopper) DrawStopMark(new Vector2(-stop.x, stop.y), -direction, null);
            }

            // 완충기 자리: 레일 막다른 끝을 이 고리 안(반지름 0.75칸)에 둔다. 짧은 세로 막대 = 완충기, 화살 = 출발(도크)·들어옴(단말기) 방향.
            void DrawStopMark(Vector2 at, int heading, string label)
            {
                var center = S(at);
                float radius = MineRailNetwork.StopTolerance * zoom;
                Handles.color = Stop(.12f);
                Handles.DrawSolidDisc(center, Vector3.forward, radius);
                Handles.color = Stop(.9f);
                Handles.DrawWireDisc(center, Vector3.forward, radius);
                // 완충기는 도크면 출발 반대쪽, 단말기면 들어오는 방향의 앞쪽에 있다.
                float buffer = (dock ? -heading : heading) * .1f;
                Handles.DrawAAPolyLine(3f, S(at + new Vector2(buffer, 0f)), S(at + new Vector2(buffer, 1.2f)));
                Vector2 from = at + new Vector2(heading * (dock ? .5f : -2.6f), .6f);
                Vector2 to = from + new Vector2(heading * 2f, 0f);
                Handles.DrawAAPolyLine(2f, S(from), S(to));
                var tip = S(to); var d = new Vector2(heading, 0f); var n = new Vector2(0f, 1f);
                float s = Mathf.Max(4f, zoom * .25f);
                Handles.DrawAAConvexPolygon(tip + d * s * .4f, tip - d * s * .6f + n * s * .5f, tip - d * s * .6f - n * s * .5f);
                if (!string.IsNullOrEmpty(label)) labels.Add((center + new Vector2(radius + 3f, -14f), label, StopColor));
            }
        }
        finally { Handles.EndGUI(); }
        if (alpha >= .9f && zoom >= 8f && labels.Count > 0)
        {
            labelStyle ??= new GUIStyle(EditorStyles.miniBoldLabel);
            foreach (var (at, text, color) in labels)
            {
                labelStyle.normal.textColor = color;
                GUI.Label(new Rect(at, new Vector2(120f, 16f)), text, labelStyle);
            }
        }
        return true;
    }
}
