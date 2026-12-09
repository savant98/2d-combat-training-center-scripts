using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 폐광 레일(Wave 격자 Tool에 놓는 Prop — 2026-12-08 광차 P2). 배치 설정의 다각선(2~8점)을 따라 광차가 달린다.
/// - 판정 없음: 레일은 충돌체가 아니다. 광차는 레일 망(MineRailNetwork)이 준 목표 점까지 자기 모터(RaycastMotor2D.Move)로 움직인다.
/// - 좌표: 시작점(점 0) = 루트 + (0, −0.5) = 놓은 칸의 바닥선, 점 i = 시작점 + (railPoint{i}X, railPoint{i}Y). 레일 점은 레일 윗면(광차 바퀴 바닥)이다.
/// - 외형(검정 기반 + 흰 발광 외곽, WAVE_ENVIRONMENT_DESIGN): 레일 몸통(검은 띠) 위아래 흰 발광선 2줄, 아래 침목(어두운 흑연 블록),
///   꺾이는 점의 흰 볼트 고리, 열린 끝(끊긴 레일)의 붉은 경고 표지(위험한 자리만 빨강). 배치마다 정점을 새로 채운다(늘이기 아님 — FacilityMesh).
/// - 방에 세워지면 월드 점을 계산해 레일 망에 올리고(OnEnable·OnPropSpawned), 풀로 돌아가거나 꺼질 때 내린다.
/// </summary>
[DisallowMultipleComponent]
public sealed class PropMineRail : MonoBehaviour, IDungeonPropPart, IDungeonPropSettings
{
    [Header("경로(배치 기본값)")]
    [SerializeField, Range(MineRailPath.MinPoints, MineRailPath.MaxPoints)] private int pointCount = 2;
    [SerializeField, Tooltip("점 1..7의 시작점 기준 오프셋(칸). 0번 칸은 쓰지 않는다.")]
    private Vector2[] pointDefaults = { Vector2.zero, new Vector2(8f, 0f), Vector2.zero, Vector2.zero, Vector2.zero, Vector2.zero, Vector2.zero, Vector2.zero };

    [Header("외형(생성 도구가 연결)")]
    [SerializeField, Tooltip("레일 몸통(검은 띠).")] private MeshFilter body;
    [SerializeField, Tooltip("레일 윗면·아랫면 흰 발광선.")] private MeshFilter lines;
    [SerializeField, Tooltip("침목.")] private MeshFilter ties;
    [SerializeField, Tooltip("꺾이는 점의 볼트 고리.")] private MeshFilter joints;
    [SerializeField, Tooltip("열린 끝 붉은 경고 표지(장치가 붙지 않은 막다른 끝에만 켠다).")] private MeshFilter endMarks;
    [Header("가대 다리(배치 설정 railTrestle > 0 — 2차 재설계 R4d)")]
    [SerializeField, Tooltip("가대 다리 몸통(검은 기둥·머리 보·발판).")] private MeshFilter trestleBody;
    [SerializeField, Tooltip("가대 다리 흰 테두리·X 가새(속은 빔).")] private MeshFilter trestleLines;
    [SerializeField, Tooltip("가대 다리 발 붉은 점.")] private MeshFilter trestleFeet;
    [SerializeField, Min(1f), Tooltip("다리 사이 간격(레일 길이 칸).")] private float trestleSpacing = 4f;
    [SerializeField, Min(.05f), Tooltip("다리 위쪽 반폭(머리 보 아래).")] private float trestleTopHalf = .26f;
    [SerializeField, Min(.05f), Tooltip("다리 아래쪽 반폭(발).")] private float trestleBottomHalf = .62f;
    [SerializeField, Min(.02f), Tooltip("기둥 굵기.")] private float trestlePost = .12f;
    [SerializeField, Min(.3f), Tooltip("X 가새 한 칸 높이.")] private float trestleBraceStep = 1.4f;
    [SerializeField, Min(.02f)] private float railHeight = .14f;
    [SerializeField, Min(.005f)] private float lineWidth = .03f;
    [SerializeField, Min(.2f)] private float tieSpacing = .7f;
    [SerializeField, Min(.02f)] private float tieDepth = .18f;
    [SerializeField, Min(.02f)] private float tieWidth = .16f;
    [SerializeField, Min(.02f)] private float jointRadius = .09f;
    [SerializeField] private Color bodyColor = new Color(.035f, .037f, .042f, 1f);
    [SerializeField] private Color lineColor = new Color(1f, 1f, 1f, 1f);
    [SerializeField] private Color tieColor = new Color(.11f, .115f, .125f, 1f);
    [SerializeField] private Color jointColor = new Color(1f, 1f, 1f, 1f);
    [SerializeField] private Color endColor = new Color(1f, .16f, .12f, 1f);

    private int activeCount = MineRailPath.MinPoints;
    private readonly Vector2[] activeOffsets = new Vector2[MineRailPath.MaxPoints];
    private Vector2[] worldPoints = Array.Empty<Vector2>();
    private Mesh bodyMesh, linesMesh, tiesMesh, jointsMesh, endMesh, trestleBodyMesh, trestleLinesMesh, trestleFeetMesh;
    private float trestleDepth;
    private bool live;
    private bool registered;
    private int builtVersion = -1;

    /// <summary>지금 배치의 레일 점(월드). 방에 세워지지 않았으면 빈 배열.</summary>
    public Vector2[] WorldPoints => worldPoints;
    /// <summary>방에 세워져 레일 망에 올라 있는지(검사용).</summary>
    public bool Registered => registered;

    // ── 배치별 설정 ─────────────────────────────

    private WaveDeviceParameter CountParameter => new WaveDeviceParameter(MineRailPath.CountKey, "레일 점 수",
        "시작점(점 0)을 포함한 꺾은선 점 수입니다. 레일 끝이 다른 레일 위에 닿으면 분기·합류가 되고, 도크·하역 단말기가 붙지 않은 끝은 끊긴 레일(광차가 튀어 나감)입니다.",
        "개", MineRailPath.MinPoints, MineRailPath.MaxPoints, 1f, pointCount, true);

    private WaveDeviceParameter PointParameter(int index, bool y)
    {
        Vector2 fallback = pointDefaults != null && index < pointDefaults.Length ? pointDefaults[index] : Vector2.zero;
        return y
            ? new WaveDeviceParameter(MineRailPath.PointYKey(index), "점 " + index + " 세로", "시작점(놓은 칸의 바닥선)에서 점 " + index + "까지 세로 칸(위 +).", "칸", -MineRailPath.LimitY, MineRailPath.LimitY, MineRailPath.PointStep, fallback.y, true)
            : new WaveDeviceParameter(MineRailPath.PointXKey(index), "점 " + index + " 가로", "시작점에서 점 " + index + "까지 가로 칸(오른쪽 +).", "칸", -MineRailPath.LimitX, MineRailPath.LimitX, MineRailPath.PointStep, fallback.x, true);
    }

    private static WaveDeviceParameter TrestleParameter => new WaveDeviceParameter(MineRailPath.TrestleKey, "가대 다리 깊이",
        "시작점(놓은 칸의 바닥선) 아래 몇 칸까지 레일을 받치는 가대 다리를 그릴지입니다(0 = 없음). 다리는 모두 같은 바닥선(시작점 − 깊이)까지 내려가 "
        + "기울어진 레일 아래에서는 길이가 달라집니다. 바닥선보다 0.6칸 이상 높은 자리와 거의 수직이 아닌 구간에만 세웁니다. 외형만이며 판정은 없습니다.",
        "칸", 0f, MineRailPath.TrestleLimit, 1f, 0f, true);

    public WaveDeviceParameter[] PropParameters
    {
        get
        {
            var list = new WaveDeviceParameter[2 + (MineRailPath.MaxPoints - 1) * 2];
            int k = 0;
            list[k++] = CountParameter;
            for (int i = 1; i < MineRailPath.MaxPoints; i++)
            {
                list[k++] = PointParameter(i, false);
                list[k++] = PointParameter(i, true);
            }
            list[k++] = TrestleParameter;
            return list;
        }
    }

    public void ApplyPropSettings(WaveDeviceSetting[] overrides)
    {
        overrides ??= WaveDeviceSettings.None;
        activeCount = Mathf.Clamp(Mathf.RoundToInt(WaveDeviceSettings.Value(overrides, CountParameter)), MineRailPath.MinPoints, MineRailPath.MaxPoints);
        activeOffsets[0] = Vector2.zero;
        for (int i = 1; i < MineRailPath.MaxPoints; i++)
            activeOffsets[i] = new Vector2(WaveDeviceSettings.Value(overrides, PointParameter(i, false)), WaveDeviceSettings.Value(overrides, PointParameter(i, true)));
        trestleDepth = TrestleDepth(overrides);
        // 편집기 미리보기(Edit Mode)는 값만 기억한다(경로 그림은 격자 Tool이 같은 키로 따로 그린다). 실행 중 세워진 레일만 다시 계산한다.
        if (Application.isPlaying && live) Rebuild();
    }

    public bool TryGetPropRange(WaveDeviceSetting[] overrides, out WaveDeviceRange range)
    {
        range = default;
        return false;
    }

    /// <summary>편집기·검사용 읽기 API: 이 설정의 레일 점(루트 기준 로컬, 점 0 = (0, −0.5)). 실행 상태에 기대지 않는다.</summary>
    public bool TryGetPath(WaveDeviceSetting[] overrides, out Vector2[] local)
    {
        overrides ??= WaveDeviceSettings.None;
        int count = Mathf.Clamp(Mathf.RoundToInt(WaveDeviceSettings.Value(overrides, CountParameter)), MineRailPath.MinPoints, MineRailPath.MaxPoints);
        local = new Vector2[count];
        for (int i = 0; i < count; i++)
        {
            Vector2 offset = i == 0 ? Vector2.zero : new Vector2(WaveDeviceSettings.Value(overrides, PointParameter(i, false)), WaveDeviceSettings.Value(overrides, PointParameter(i, true)));
            local[i] = MineRailPath.StartLocal + offset;
        }
        return count >= MineRailPath.MinPoints;
    }

    /// <summary>편집기·검사용 읽기 API: 이 설정의 가대 다리 깊이(칸, 0 = 없음).</summary>
    public static float TrestleDepth(WaveDeviceSetting[] overrides)
        => Mathf.Clamp(Mathf.Round(WaveDeviceSettings.Value(overrides ?? WaveDeviceSettings.None, TrestleParameter)), 0f, MineRailPath.TrestleLimit);

    /// <summary>검사용: 지금 그린 가대 다리 수(세워진 레일만).</summary>
    public int TrestleLegs { get; private set; }

    // ── 수명 ─────────────────────────────

    public void OnPropSpawned(DungeonProp prop)
    {
        live = true;
        Rebuild();
    }

    public void OnPropReturning(DungeonProp prop)
    {
        live = false;
        Unregister();
    }

    private void OnEnable()
    {
        if (live) Register();
    }

    private void OnDisable() => Unregister();

    private void OnDestroy()
    {
        Unregister();
        FacilityMesh.Release(ref bodyMesh);
        FacilityMesh.Release(ref linesMesh);
        FacilityMesh.Release(ref tiesMesh);
        FacilityMesh.Release(ref jointsMesh);
        if (endMesh != null) { if (Application.isPlaying) Destroy(endMesh); else DestroyImmediate(endMesh); endMesh = null; }
        ReleaseOwned(ref trestleBodyMesh);
        ReleaseOwned(ref trestleLinesMesh);
        ReleaseOwned(ref trestleFeetMesh);
    }

    private static void ReleaseOwned(ref Mesh mesh)
    {
        if (mesh == null) return;
        if (Application.isPlaying) Destroy(mesh); else DestroyImmediate(mesh);
        mesh = null;
    }

    private void Register()
    {
        if (registered || !isActiveAndEnabled) return;
        registered = true;
        MineRailNetwork.Register(this);
    }

    private void Unregister()
    {
        if (!registered) return;
        registered = false;
        MineRailNetwork.Unregister(this);
    }

    // 배치 설정대로 월드 점을 다시 계산하고 외형을 새로 그린 뒤 레일 망에 알린다.
    private void Rebuild()
    {
        var points = new Vector2[activeCount];
        for (int i = 0; i < activeCount; i++) points[i] = transform.TransformPoint(MineRailPath.StartLocal + activeOffsets[i]);
        worldPoints = points;
        DrawShape();
        if (registered) MineRailNetwork.MarkDirty();
        else Register();
    }

    private void LateUpdate()
    {
        // 끝 표지(열린 끝만 붉게)는 레일 망이 다시 계산될 때만 고친다(도크·단말기가 붙으면 그 끝은 열린 끝이 아니다).
        if (!registered) return;
        MineRailNetwork.EnsureBuilt();
        if (MineRailNetwork.Version != builtVersion) DrawEnds();
    }

    // ── 외형 ─────────────────────────────

    // 로컬 다각선(루트 기준). 레일 윗면 = 점, 몸통 = 윗면 아래 railHeight.
    private Vector2[] LocalPoints()
    {
        var local = new Vector2[worldPoints.Length];
        for (int i = 0; i < local.Length; i++) local[i] = transform.InverseTransformPoint(worldPoints[i]);
        return local;
    }

    private void DrawShape()
    {
        var local = LocalPoints();
        if (local.Length < 2) return;
        float half = railHeight * .5f;
        var center = Shift(local, -half);
        if (body != null) body.sharedMesh = bodyMesh = FacilityMesh.Polyline(bodyMesh, center, railHeight, 0f, 1, bodyColor, name + "_RailBody");
        if (lines != null) lines.sharedMesh = linesMesh = FacilityMesh.Polyline(linesMesh, center, lineWidth, railHeight - lineWidth, 2, lineColor, name + "_RailLines");
        if (ties != null) ties.sharedMesh = tiesMesh = FacilityMesh.Ties(tiesMesh, Shift(local, -railHeight - tieDepth * .5f), tieSpacing, tieDepth * .5f, tieWidth, tieColor, name + "_RailTies");
        if (joints != null)
        {
            var corners = new List<Vector2>();
            for (int i = 1; i < local.Length - 1; i++) corners.Add(local[i] + Vector2.down * half);
            joints.sharedMesh = jointsMesh = FacilityMesh.Rings(jointsMesh, corners, jointRadius, lineWidth, 12, jointColor, name + "_RailJoints");
        }
        DrawTrestle(local);
        builtVersion = -1;
    }

    // ── 가대 다리(2차 재설계 R4d — 롤러코스터 레일을 받치는 속 빈 가대) ─────────────────────────────

    private sealed class Buffer
    {
        public readonly List<Vector3> Vertices = new List<Vector3>();
        public readonly List<Color> Colors = new List<Color>();
        public readonly List<int> Triangles = new List<int>();
        public void Clear() { Vertices.Clear(); Colors.Clear(); Triangles.Clear(); }

        public void Quad(Vector2 a, Vector2 b, Vector2 c, Vector2 d, Color color)
        {
            int first = Vertices.Count;
            Vertices.Add(a); Vertices.Add(b); Vertices.Add(c); Vertices.Add(d);
            for (int i = 0; i < 4; i++) Colors.Add(color);
            Triangles.Add(first); Triangles.Add(first + 1); Triangles.Add(first + 2);
            Triangles.Add(first); Triangles.Add(first + 2); Triangles.Add(first + 3);
        }

        public void Segment(Vector2 from, Vector2 to, float width, Color color)
        {
            Vector2 dir = to - from;
            if (dir.sqrMagnitude < 1e-6f) return;
            Vector2 n = new Vector2(-dir.y, dir.x).normalized * (width * .5f);
            Quad(from + n, from - n, to - n, to + n, color);
        }

        public void Dot(Vector2 center, float radius, Color color)
        {
            int first = Vertices.Count;
            Vertices.Add(center); Colors.Add(color);
            for (int i = 0; i < 8; i++)
            {
                float a = (i * 45f + 22.5f) * Mathf.Deg2Rad;
                Vertices.Add(center + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * radius);
                Colors.Add(color);
            }
            for (int i = 0; i < 8; i++) { Triangles.Add(first); Triangles.Add(first + 1 + (i + 1) % 8); Triangles.Add(first + 1 + i); }
        }
    }

    private static readonly Buffer trestleBodyBuffer = new Buffer(), trestleLineBuffer = new Buffer(), trestleFootBuffer = new Buffer();
    private static readonly List<Vector2> trestleTops = new List<Vector2>();

    /// <summary>
    /// 편집기·검사용 읽기 API: 이 설정의 가대 다리 자리(루트 기준 로컬 — 다리 꼭대기 가운데 = 침목 아래)와 공통 바닥선 y. 세울 다리가 없으면 false.
    /// 실행 중 그림(DrawTrestle)과 같은 규칙이다.
    /// </summary>
    public bool TryGetTrestle(WaveDeviceSetting[] overrides, out float ground, out List<Vector2> tops)
    {
        tops = new List<Vector2>();
        ground = MineRailPath.StartLocal.y;
        return TryGetPath(overrides, out var local) && TrestleStations(local, TrestleDepth(overrides), tops, out ground);
    }

    /// <summary>가대 다리 위쪽·아래쪽 반폭(칸 — 격자 Tool 그림용).</summary>
    public Vector2 TrestleHalfWidths => new Vector2(trestleTopHalf, trestleBottomHalf);

    // 레일 길이 trestleSpacing마다(양 끝 0.5칸 안쪽까지 고르게) 다리 자리. 거의 수직인 구간·바닥선보다 0.6칸 미만으로 높은 자리는 건너뛴다.
    private bool TrestleStations(Vector2[] local, float depth, List<Vector2> tops, out float ground)
    {
        tops.Clear();
        ground = MineRailPath.StartLocal.y - depth;
        if (depth <= 0f || local == null || local.Length < 2) return false;
        float length = MineRailPath.Length(local);
        float usable = Mathf.Max(0f, length - 1f);
        int count = Mathf.Max(1, Mathf.FloorToInt(usable / trestleSpacing) + 1);
        for (int i = 0; i < count; i++)
        {
            float s = count == 1 ? length * .5f : .5f + usable * i / (count - 1);
            Vector2 p = MineRailPath.PointAt(local, s, out var tangent);
            if (Mathf.Abs(tangent.x) < .35f) continue;
            float top = p.y - railHeight - tieDepth;
            if (top - ground < .6f) continue;
            tops.Add(new Vector2(p.x, top));
        }
        return tops.Count > 0;
    }

    // 레일 길이 trestleSpacing마다(양 끝 0.5칸 안쪽까지 고르게) 침목 아래에서 공통 바닥선(시작점 − 깊이)까지 아래가 벌어진 기둥 2개 + 머리 보 + X 가새를 세운다.
    // 검은 몸통 위에 흰 테두리(속은 빔)·발 붉은 점. 바닥선보다 0.6칸 이상 높은 자리와 거의 수직이 아닌 구간에만 세운다.
    private void DrawTrestle(Vector2[] local)
    {
        trestleBodyBuffer.Clear();
        trestleLineBuffer.Clear();
        trestleFootBuffer.Clear();
        TrestleLegs = 0;
        if (TrestleStations(local, trestleDepth, trestleTops, out float ground))
            foreach (var top in trestleTops)
            {
                Leg(top.x, top.y, ground);
                TrestleLegs++;
            }
        Fill(trestleBody, ref trestleBodyMesh, trestleBodyBuffer, "_TrestleBody");
        Fill(trestleLines, ref trestleLinesMesh, trestleLineBuffer, "_TrestleLines");
        Fill(trestleFeet, ref trestleFeetMesh, trestleFootBuffer, "_TrestleFeet");
    }

    private void Leg(float x, float top, float ground)
    {
        float half = trestlePost * .5f, line = lineWidth;
        for (int side = -1; side <= 1; side += 2)
        {
            Vector2 a = new Vector2(x + side * trestleTopHalf, top), b = new Vector2(x + side * trestleBottomHalf, ground);
            Vector2 n = new Vector2(-(b - a).y, (b - a).x).normalized;
            trestleBodyBuffer.Quad(a + n * half, a - n * half, b - n * half, b + n * half, bodyColor);
            trestleLineBuffer.Segment(a + n * half, b + n * half, line, lineColor);
            trestleLineBuffer.Segment(a - n * half, b - n * half, line, lineColor);
            // 발판(검은 받침 + 흰 윗선)과 붉은 점
            Vector2 foot = b;
            trestleBodyBuffer.Quad(foot + new Vector2(-.2f, 0f), foot + new Vector2(.2f, 0f), foot + new Vector2(.2f, .1f), foot + new Vector2(-.2f, .1f), bodyColor);
            trestleLineBuffer.Segment(foot + new Vector2(-.2f, .1f), foot + new Vector2(.2f, .1f), line, lineColor);
            trestleFootBuffer.Dot(foot + new Vector2(0f, .2f), .055f, endColor);
        }
        // 머리 보(침목 바로 아래 — 검은 띠 + 흰 외곽)
        float capHalf = trestleTopHalf + .14f;
        Vector2 c0 = new Vector2(x - capHalf, top - .14f), c1 = new Vector2(x + capHalf, top);
        trestleBodyBuffer.Quad(c0, new Vector2(c1.x, c0.y), c1, new Vector2(c0.x, c1.y), bodyColor);
        trestleLineBuffer.Segment(new Vector2(c0.x, c1.y), c1, line, lineColor);
        trestleLineBuffer.Segment(c0, new Vector2(c1.x, c0.y), line, lineColor);
        // X 가새(위에서 아래로 trestleBraceStep마다 — 마지막 칸은 남은 높이)
        float height = top - .14f - ground;
        int bays = Mathf.Max(1, Mathf.RoundToInt(height / trestleBraceStep));
        for (int k = 0; k < bays; k++)
        {
            float t0 = (float)k / bays, t1 = (float)(k + 1) / bays;
            Vector2 l0 = Post(x, -1, top - .14f, ground, t0), r0 = Post(x, 1, top - .14f, ground, t0);
            Vector2 l1 = Post(x, -1, top - .14f, ground, t1), r1 = Post(x, 1, top - .14f, ground, t1);
            trestleLineBuffer.Segment(l0, r1, line * .8f, lineColor);
            trestleLineBuffer.Segment(r0, l1, line * .8f, lineColor);
            if (k > 0) trestleLineBuffer.Segment(l0, r0, line * .8f, lineColor);
        }
    }

    // 기둥 안쪽 선 위의 점(t 0 = 머리 보 아래, 1 = 바닥).
    private Vector2 Post(float x, int side, float top, float ground, float t)
    {
        float halfAt = Mathf.Lerp(trestleTopHalf, trestleBottomHalf, t) - trestlePost * .5f;
        return new Vector2(x + side * halfAt, Mathf.Lerp(top, ground, t));
    }

    private void Fill(MeshFilter filter, ref Mesh mesh, Buffer buffer, string suffix)
    {
        if (filter == null) return;
        if (mesh == null) mesh = new Mesh { name = name + suffix, hideFlags = HideFlags.DontSave };
        mesh.Clear();
        mesh.SetVertices(buffer.Vertices);
        mesh.SetColors(buffer.Colors);
        mesh.SetTriangles(buffer.Triangles, 0);
        mesh.RecalculateBounds();
        filter.sharedMesh = mesh;
    }

    private static readonly List<Vector3> markVertices = new List<Vector3>();
    private static readonly List<Color> markColors = new List<Color>();
    private static readonly List<int> markTriangles = new List<int>();

    // 열린 끝(장치 없는 막다른 끝)에만 붉은 경고 표지: 레일 끝을 가로지르는 짧은 세로 막대(레일 윗면 위 0.06 ~ 침목 바닥).
    private void DrawEnds()
    {
        builtVersion = MineRailNetwork.Version;
        if (endMarks == null) return;
        markVertices.Clear(); markColors.Clear(); markTriangles.Clear();
        foreach (var node in MineRailNetwork.Nodes)
        {
            if (!node.IsOpenEnd || node.Ports[0].Track.Rail != this) continue;
            var port = node.Ports[0];
            port.Track.PointAt(port.Distance, out var tangent);
            Vector2 outward = port.AtEnd ? tangent : -tangent;
            Vector2 side = new Vector2(-outward.y, outward.x);
            if (side.y < 0f) side = -side;
            Vector2 at = (Vector2)transform.InverseTransformPoint(node.Position) - outward * .06f;
            AddBar(at + side * .06f, at - side * (railHeight + tieDepth), lineWidth * 1.2f, endColor);
        }
        if (endMesh == null) endMesh = new Mesh { name = name + "_RailEnds", hideFlags = HideFlags.DontSave };
        endMesh.Clear();
        endMesh.SetVertices(markVertices);
        endMesh.SetColors(markColors);
        endMesh.SetTriangles(markTriangles, 0);
        endMesh.RecalculateBounds();
        endMarks.sharedMesh = endMesh;
    }

    private static void AddBar(Vector2 from, Vector2 to, float width, Color color)
    {
        Vector2 dir = to - from;
        if (dir.sqrMagnitude < 1e-6f) return;
        Vector2 n = new Vector2(-dir.y, dir.x).normalized * (width * .5f);
        int first = markVertices.Count;
        markVertices.Add(from + n); markVertices.Add(from - n); markVertices.Add(to - n); markVertices.Add(to + n);
        for (int i = 0; i < 4; i++) markColors.Add(color);
        markTriangles.Add(first); markTriangles.Add(first + 1); markTriangles.Add(first + 2);
        markTriangles.Add(first); markTriangles.Add(first + 2); markTriangles.Add(first + 3);
    }

    private static Vector2[] Shift(Vector2[] points, float dy)
    {
        var result = new Vector2[points.Length];
        for (int i = 0; i < points.Length; i++) result[i] = points[i] + new Vector2(0f, dy);
        return result;
    }
}
