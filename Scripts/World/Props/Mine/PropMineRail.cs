using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 폐광 레일(Wave 격자 Tool에 놓는 Prop — 2026-12-08 광차 P2). 배치 설정의 다각선(2~24점, 곡선 반경을 주면 모서리를 원호로 둥글린 모양)을 따라 광차가 달린다.
/// - 광차 주행은 물리 질의가 아니다: 광차는 레일 망(MineRailNetwork)이 준 목표 점까지 자기 모터(RaycastMotor2D.Move)로 움직인다.
/// - 좌표: 시작점(점 0) = 루트 + (0, −0.5) = 놓은 칸의 바닥선, 점 i = 시작점 + (railPoint{i}X, railPoint{i}Y). 레일 점은 레일 윗면(광차 바퀴 바닥)이다.
///   실제 모양(표본)은 MineRailPath.Sample 하나로 얻는다(곡선 끔이면 편집 점 그대로). 그림·걷는 면·레일 망·격자 Tool·검사가 같은 표본을 쓴다.
/// - 걷는 면(2026-12-10 사용자 결정 '레일 위에서 싸운다'): 레일 윗면을 따라 통과 발판(Surface/Edge — TransparentPlatform 층 EdgeCollider2D)을 둔다.
///   경사를 지원하는 몸(Player·지상 적)만 이 면에 서고, 아래·옆에서는 지나간다. 걸을 수 있는(MineRailPath.SurfaceMaxAngle 이하) x 단조 구간마다
///   EdgeCollider2D 조각 하나이며 더 가파른 구간에는 면이 없다. 한 레일의 조각은 모두 같은 Edge GameObject에 둔다(모터의 '같은 레일' 판정).
///   광차 모터는 통과 발판을 보지 않고 탑승자는 구속 중이라 광차 주행은 바뀌지 않는다.
/// - 외형(검정 기반 + 흰 발광 외곽, WAVE_ENVIRONMENT_DESIGN): 레일 몸통(검은 띠) 위아래 흰 발광선 2줄, 아래 침목(어두운 흑연 블록),
///   꺾이는 점의 흰 볼트 고리, 열린 끝(끊긴 레일)의 붉은 경고 표지(위험한 자리만 빨강). 배치마다 정점을 새로 채운다(늘이기 아님 — FacilityMesh).
/// - 최종 아트(폐광 3차 B3 — 생성 도구가 연결): stripLength > 0이면 body·lines를 경로를 따라 펼친 텍스처 띠(u = 호 길이 ÷ stripLength, Repeat)로 그리고
///   침목·볼트 고리는 비운다(띠 그림에 들어 있음). 가대 Sprite 4개가 있으면 다리 자리마다 기둥 2개(머리·세로 Tiled 기둥·기초)와 그 사이 가새(세로 Tiled)를
///   세우고 메시 가대는 비운다. 열린 끝은 광차가 튀어 나가는 자리라 차막이 그림 대신 붉은 경고 표지를 그대로 쓴다.
/// - 방에 세워지면 월드 점을 계산해 레일 망에 올리고(OnEnable·OnPropSpawned), 풀로 돌아가거나 꺼질 때 내린다.
/// </summary>
[DisallowMultipleComponent]
public sealed class PropMineRail : MonoBehaviour, IDungeonPropPart, IDungeonPropSettings
{
    [Header("경로(배치 기본값)")]
    [SerializeField, Range(MineRailPath.MinPoints, MineRailPath.MaxPoints)] private int pointCount = 2;
    [SerializeField, Tooltip("점 1..7의 시작점 기준 오프셋(칸). 0번 칸은 쓰지 않는다. 그 뒤 번호(8..23)의 기본값은 0이다.")]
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
    [Header("레일 윗면 통과 발판(생성 도구가 연결)")]
    [SerializeField, Tooltip("Surface/Edge의 첫 EdgeCollider2D. 배치 경로(곡선 포함)의 걸을 수 있는 x 단조 구간으로 채운다(모자라면 같은 GameObject에 조각을 더한다). Player·지상 적만 선다.")]
    private EdgeCollider2D surface;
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
    [Header("최종 아트(폐광 3차 B3 — 생성 도구가 연결, 비면 자리 표시 외형)")]
    [SerializeField, Min(0f), Tooltip("띠 텍스처 한 장이 덮는 레일 길이(칸). 0보다 크면 body(몸체 재질)·lines(발광 재질)를 경로를 따라 UV 띠로 그리고 침목·볼트 고리는 비운다.")]
    private float stripLength;
    [SerializeField, Tooltip("띠 텍스처 아래·위 끝(레일 윗면에서 법선 방향 칸 — 그림 v 0·1).")]
    private Vector2 stripSpan = new Vector2(-.9723f, .175f);
    [SerializeField, Tooltip("주형 아랫면(레일 윗면 아래 칸, 음수) — 최종 가대 머리를 매다는 높이.")]
    private float deckBottom = -.797f;
    [SerializeField, Tooltip("최종 가대 Sprite 4개(머리·기둥·가새·기초). 모두 있으면 다리 자리마다 기둥 2개(±bentHalf)와 가새를 Sprite로 세우고 메시 가대는 비운다.")]
    private Sprite[] trestleArt = Array.Empty<Sprite>();
    [SerializeField, Tooltip("최종 가대 Sprite 재질(몸체).")] private Material trestleArtMaterial;
    [SerializeField, Min(.3f), Tooltip("최종 가대 기둥 반간격(칸 — 가새 그림 폭의 절반).")] private float bentHalf = 1f;

    // 최종 가대 그림 치수(칸 — 아트 계약): 머리 그림 안 기둥 이음의 아래 끝, 기초 그림 안 기둥 이음의 위 끝, 기초 윗면, 짧은 기둥 허용(머리·기초 겹침).
    private const float CapPostBottom = .52f, FootPostTop = .62f, FootTop = .34f, ShortPostSlack = .2f;

    private int activeCount = MineRailPath.MinPoints;
    private readonly Vector2[] activeOffsets = new Vector2[MineRailPath.MaxPoints];
    private Vector2[] worldPoints = Array.Empty<Vector2>();
    private Mesh bodyMesh, linesMesh, tiesMesh, jointsMesh, endMesh, trestleBodyMesh, trestleLinesMesh, trestleFeetMesh;
    private Transform artHolder;
    private readonly List<SpriteRenderer> artParts = new List<SpriteRenderer>();
    private int artUsed;
    private MeshRenderer trestleRenderer;
    private float trestleDepth;
    private bool live;
    private bool registered;
    private int builtVersion = -1;
    private float activeCurve;
    // 걷는 면 조각(0번 = 직렬화된 surface, 그 뒤는 실행 중 같은 GameObject에 더한 조각 — 풀 재사용 때 다시 쓴다).
    private readonly List<EdgeCollider2D> surfaceEdges = new List<EdgeCollider2D>();
    private int surfaceCount;
    private int firstRun = -1, lastRun = -1;   // 표본 처음·끝에 닿은 조각 번호(합류 끝 맞춤용, 없으면 −1)
    private int snappedVersion = -1;
    private bool snapped;
    private static readonly List<Vector2> controlBuffer = new List<Vector2>(), sampleBuffer = new List<Vector2>(), sharpBuffer = new List<Vector2>(), runBuffer = new List<Vector2>();
    private static readonly List<Vector2Int> runRanges = new List<Vector2Int>();

    /// <summary>지금 배치의 레일 점(월드). 방에 세워지지 않았으면 빈 배열.</summary>
    public Vector2[] WorldPoints => worldPoints;
    /// <summary>방에 세워져 레일 망에 올라 있는지(검사용).</summary>
    public bool Registered => registered;
    /// <summary>지금 배치의 곡선 반경(칸, 0 = 꺾은선).</summary>
    public float CurveRadiusActive => activeCurve;

    /// <summary>검사용: 지금 켜진 걷는 면 조각(Surface/Edge의 EdgeCollider2D)을 result에 채우고 수를 돌려준다.</summary>
    public int GetSurfacePieces(List<EdgeCollider2D> result)
    {
        result?.Clear();
        int count = 0;
        for (int i = 0; i < surfaceCount && i < surfaceEdges.Count; i++)
        {
            var edge = surfaceEdges[i];
            if (edge == null || !edge.enabled) continue;
            result?.Add(edge);
            count++;
        }
        return count;
    }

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

    private static WaveDeviceParameter CurveParameter => new WaveDeviceParameter(MineRailPath.CurveKey, "곡선 반경",
        "꺾이는 점을 이 반경(칸)의 원호로 둥글립니다(0 = 꺾은선). 끝에서 " + MineRailPath.EndKeep + "칸은 곧게 남고, 짧은 구간에서는 반경이 줄어듭니다. "
        + MineRailPath.SurfaceMaxAngle + "°보다 가파른 구간은 Player·지상 적이 서지 못하고 지나갑니다(광차는 달림).",
        "칸", 0f, MineRailPath.CurveLimit, MineRailPath.CurveStep, 0f, true);

    /// <summary>편집기·검사용 읽기 API: 이 설정의 곡선 반경(칸, 0 = 꺾은선).</summary>
    public static float CurveRadius(WaveDeviceSetting[] overrides) => WaveDeviceSettings.Value(overrides ?? WaveDeviceSettings.None, CurveParameter);

    private static WaveDeviceParameter TrestleParameter => new WaveDeviceParameter(MineRailPath.TrestleKey, "가대 다리 깊이",
        "시작점(놓은 칸의 바닥선) 아래 몇 칸까지 레일을 받치는 가대 다리를 그릴지입니다(0 = 없음). 다리는 모두 같은 바닥선(시작점 − 깊이)까지 내려가 "
        + "기울어진 레일 아래에서는 길이가 달라집니다. 바닥선보다 0.6칸 이상 높은 자리와 거의 수직이 아닌 구간에만 세웁니다. 외형만이며 판정은 없습니다.",
        "칸", 0f, MineRailPath.TrestleLimit, 1f, 0f, true);

    public WaveDeviceParameter[] PropParameters
    {
        get
        {
            // [개수, 점 1..23 X·Y, 가대, 곡선] — 기존 키 순서 뒤에 곡선을 더한다.
            var list = new WaveDeviceParameter[3 + (MineRailPath.MaxPoints - 1) * 2];
            int k = 0;
            list[k++] = CountParameter;
            for (int i = 1; i < MineRailPath.MaxPoints; i++)
            {
                list[k++] = PointParameter(i, false);
                list[k++] = PointParameter(i, true);
            }
            list[k++] = TrestleParameter;
            list[k++] = CurveParameter;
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
        activeCurve = CurveRadius(overrides);
        // 편집기 미리보기(Edit Mode)는 값만 기억한다(경로 그림은 격자 Tool이 같은 키로 따로 그린다). 실행 중 세워진 레일만 다시 계산한다.
        if (Application.isPlaying && live) Rebuild();
    }

    public bool TryGetPropRange(WaveDeviceSetting[] overrides, out WaveDeviceRange range)
    {
        range = default;
        return false;
    }

    /// <summary>
    /// 편집기·검사용 읽기 API: 이 설정의 실제 레일 모양(표본 — 루트 기준 로컬, 점 0 = (0, −0.5)). 실행 상태에 기대지 않는다.
    /// 곡선을 끄면 편집 점(TryGetControlPoints)과 같은 배열이다. 실행 중 WorldPoints와 같은 함수(MineRailPath.Sample)로 만든다.
    /// </summary>
    public bool TryGetPath(WaveDeviceSetting[] overrides, out Vector2[] local)
    {
        if (!TryGetControlPoints(overrides, out var control)) { local = control; return false; }
        float curve = CurveRadius(overrides);
        if (curve <= 0f || control.Length < 3) { local = control; return true; }
        var samples = new List<Vector2>(control.Length * 8);
        MineRailPath.Sample(control, curve, samples);
        local = samples.ToArray();
        return true;
    }

    /// <summary>편집기·검사용 읽기 API: 이 설정의 편집 점(꺾은선 — 루트 기준 로컬, 점 0 = (0, −0.5)). 격자 Tool의 점 표식·번호가 쓴다.</summary>
    public bool TryGetControlPoints(WaveDeviceSetting[] overrides, out Vector2[] local)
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

    /// <summary>최종 가대 Sprite로 세운 기둥 수(다리마다 0~2 — 경로 밖·세로 조각·머리와 기초가 겹칠 만큼 낮은 자리는 건너뜀).</summary>
    public int TrestlePosts { get; private set; }

    /// <summary>지금 켜 둔 최종 가대 Sprite 수(머리·기둥·기초·가새).</summary>
    public int TrestleArtParts => artUsed;

    /// <summary>최종 아트 띠로 그리는지(stripLength > 0).</summary>
    public bool UsesStripArt => stripLength > 0f;

    /// <summary>최종 가대 Sprite로 그리는지(4개 모두 연결).</summary>
    public bool UsesTrestleArt => trestleArt != null && trestleArt.Length == 4 && trestleArt[0] != null && trestleArt[1] != null && trestleArt[2] != null && trestleArt[3] != null;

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
        for (int i = 0; i < surfaceEdges.Count; i++) if (surfaceEdges[i] != null) surfaceEdges[i].enabled = false;
        surfaceCount = 0;
        firstRun = lastRun = -1;
        snapped = false;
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

    // 배치 설정대로 월드 점(표본)을 다시 계산하고 외형·걷는 면을 새로 만든 뒤 레일 망에 알린다.
    // 곡선 끔이면 표본 = 편집 점 그대로라 예전과 같은 월드 점이다(같은 TransformPoint 입력).
    private void Rebuild()
    {
        controlBuffer.Clear();
        for (int i = 0; i < activeCount; i++) controlBuffer.Add(MineRailPath.StartLocal + activeOffsets[i]);
        MineRailPath.Sample(controlBuffer, activeCurve, sampleBuffer, sharpBuffer);
        var points = new Vector2[sampleBuffer.Count];
        for (int i = 0; i < points.Length; i++) points[i] = transform.TransformPoint(sampleBuffer[i]);
        worldPoints = points;
        DrawShape();
        BuildSurface(true);
        snappedVersion = -1;
        snapped = false;
        if (registered) MineRailNetwork.MarkDirty();
        else Register();
    }

    private void LateUpdate()
    {
        // 끝 표지(열린 끝만 붉게)는 레일 망이 다시 계산될 때만 고친다(도크·단말기가 붙으면 그 끝은 열린 끝이 아니다).
        if (!registered) return;
        MineRailNetwork.EnsureBuilt();
        if (MineRailNetwork.Version != builtVersion) DrawEnds();
        // 합류 끝 맞춤: 레일 망이 다시 계산되면 걷는 면의 합류 끝점만 상대 레일 위 합류 지점으로 옮긴다(외형·광차 경로는 그대로).
        if (surface != null && snappedVersion != MineRailNetwork.Version)
        {
            snappedVersion = MineRailNetwork.Version;
            SnapSurfaceJoins();
        }
    }

    // ── 걷는 면(2026-12-10) ─────────────────────────────

    // 표본(월드)에서 걸을 수 있는 x 단조 묶음마다 EdgeCollider2D 조각 하나를 채운다(점은 surface 기준 로컬, 겹친 점은 하나만).
    // assignEnabled면 쓰는 조각을 켜고 남는 조각을 끈다(배치가 바뀔 때). 거짓이면 점만 다시 쓴다(합류 끝 맞춤 — 방 보류 중 꺼 둔 상태를 건드리지 않는다).
    private void BuildSurface(bool assignEnabled)
    {
        if (surface == null) return;
        if (surfaceEdges.Count == 0 || surfaceEdges[0] != surface)
        {
            surfaceEdges.Remove(surface);
            surfaceEdges.Insert(0, surface);
        }
        var t = surface.transform;
        int runs = MineRailPath.WalkableRuns(worldPoints, runRanges);
        firstRun = lastRun = -1;
        for (int r = 0; r < runs; r++)
        {
            var range = runRanges[r];
            if (r >= surfaceEdges.Count || surfaceEdges[r] == null)
            {
                if (!assignEnabled) break;
                var added = surface.gameObject.AddComponent<EdgeCollider2D>();
                if (r >= surfaceEdges.Count) surfaceEdges.Add(added); else surfaceEdges[r] = added;
            }
            var edge = surfaceEdges[r];
            runBuffer.Clear();
            for (int k = range.x; k <= range.y; k++)
            {
                Vector2 p = t.InverseTransformPoint(worldPoints[k]);
                if (runBuffer.Count == 0 || (runBuffer[runBuffer.Count - 1] - p).sqrMagnitude > 1e-10f) runBuffer.Add(p);
            }
            edge.SetPoints(runBuffer);
            // 표본 처음·끝과 같은 자리에서 시작·끝나는 조각(겹친 끝점도 같은 자리로 본다).
            if (firstRun < 0 && (worldPoints[range.x] - worldPoints[0]).sqrMagnitude <= 1e-10f) firstRun = r;
            if ((worldPoints[range.y] - worldPoints[worldPoints.Length - 1]).sqrMagnitude <= 1e-10f) lastRun = r;
            if (!assignEnabled) continue;
            edge.edgeRadius = 0f;
            edge.isTrigger = false;
            edge.enabled = true;
        }
        if (!assignEnabled) return;
        surfaceCount = runs;
        for (int r = runs; r < surfaceEdges.Count; r++) if (surfaceEdges[r] != null) surfaceEdges[r].enabled = false;
    }

    // 처음·마지막 끝이 다른 레일 가운데에 합류하면(레일 망 마디) 그 끝에 닿은 조각의 끝점을 합류 지점으로 옮긴다 — 0.5칸 눈금 합류의 작은 턱을 없앤다.
    // 늘 원래 점에서 다시 맞춰 누적 오차가 없다. 옮긴 끝 구간이 걸을 수 없게 되거나 가로 방향이 바뀌면 그 끝은 맞추지 않는다.
    private void SnapSurfaceJoins()
    {
        if (surface == null || worldPoints.Length < 2 || surfaceCount == 0) return;
        Vector2 startAt = default, endAt = default;
        bool startJoin = firstRun >= 0 && MineRailNetwork.TryGetEndJoin(this, false, out startAt);
        bool endJoin = lastRun >= 0 && MineRailNetwork.TryGetEndJoin(this, true, out endAt);
        if (!startJoin && !endJoin && !snapped) return;
        BuildSurface(false);
        snapped = false;
        if (startJoin) snapped |= MoveSurfaceEnd(firstRun, false, startAt);
        if (endJoin) snapped |= MoveSurfaceEnd(lastRun, true, endAt);
    }

    private bool MoveSurfaceEnd(int piece, bool last, Vector2 world)
    {
        if (piece < 0 || piece >= surfaceEdges.Count || surfaceEdges[piece] == null) return false;
        var edge = surfaceEdges[piece];
        runBuffer.Clear();
        edge.GetPoints(runBuffer);
        if (runBuffer.Count < 2) return false;
        var t = surface.transform;
        int end = last ? runBuffer.Count - 1 : 0, inner = last ? runBuffer.Count - 2 : 1;
        Vector2 target = t.InverseTransformPoint(world);
        // 판정은 월드 기울기로 본다(조각 분할과 같은 기준).
        Vector2 before = (Vector2)t.TransformPoint(runBuffer[end]) - (Vector2)t.TransformPoint(runBuffer[inner]);
        Vector2 after = world - (Vector2)t.TransformPoint(runBuffer[inner]);
        if (!MineRailPath.IsWalkable(after) || Mathf.Sign(after.x) != Mathf.Sign(before.x)) return false;
        runBuffer[end] = target;
        edge.SetPoints(runBuffer);
        return true;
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
        if (UsesStripArt)
        {
            if (body != null) body.sharedMesh = bodyMesh = Strip(bodyMesh, local, name + "_RailStrip");
            if (lines != null) lines.sharedMesh = linesMesh = Strip(linesMesh, local, name + "_RailStripEmit");
            Blank(ties, ref tiesMesh, "_RailTies");
            Blank(joints, ref jointsMesh, "_RailJoints");
            DrawTrestle(local);
            builtVersion = -1;
            return;
        }
        float half = railHeight * .5f;
        var center = Shift(local, -half);
        if (body != null) body.sharedMesh = bodyMesh = FacilityMesh.Polyline(bodyMesh, center, railHeight, 0f, 1, bodyColor, name + "_RailBody");
        if (lines != null) lines.sharedMesh = linesMesh = FacilityMesh.Polyline(linesMesh, center, lineWidth, railHeight - lineWidth, 2, lineColor, name + "_RailLines");
        if (ties != null) ties.sharedMesh = tiesMesh = FacilityMesh.Ties(tiesMesh, Shift(local, -railHeight - tieDepth * .5f), tieSpacing, tieDepth * .5f, tieWidth, tieColor, name + "_RailTies");
        if (joints != null)
        {
            var corners = new List<Vector2>();
            if (activeCurve <= 0f)
                for (int i = 1; i < local.Length - 1; i++) corners.Add(local[i] + Vector2.down * half);
            else
                // 곡선이면 둥글리지 않은 꼭짓점에만 고리를 단다(원호 표본마다 고리가 생기지 않게). Rebuild가 방금 채운 sharpBuffer(루트 로컬)다.
                for (int i = 0; i < sharpBuffer.Count; i++)
                    corners.Add((Vector2)transform.InverseTransformPoint(transform.TransformPoint(sharpBuffer[i])) + Vector2.down * half);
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
    public Vector2 TrestleHalfWidths => UsesTrestleArt ? new Vector2(bentHalf, bentHalf) : new Vector2(trestleTopHalf, trestleBottomHalf);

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
        TrestlePosts = 0;
        artUsed = 0;
        bool art = UsesTrestleArt && trestleBody != null;
        if (TrestleStations(local, trestleDepth, trestleTops, out float ground))
            foreach (var top in trestleTops)
            {
                if (art) ArtLeg(local, top, ground);
                else Leg(top.x, top.y, ground);
                TrestleLegs++;
            }
        Fill(trestleBody, ref trestleBodyMesh, trestleBodyBuffer, "_TrestleBody");
        Fill(trestleLines, ref trestleLinesMesh, trestleLineBuffer, "_TrestleLines");
        Fill(trestleFeet, ref trestleFeetMesh, trestleFootBuffer, "_TrestleFeet");
        for (int i = artUsed; i < artParts.Count; i++) if (artParts[i] != null) artParts[i].enabled = false;
    }

    // ── 최종 아트(폐광 3차 B3) ─────────────────────────────────────────────────────────────

    private static readonly List<Vector3> stripVertices = new List<Vector3>();
    private static readonly List<Vector2> stripUvs = new List<Vector2>();
    private static readonly List<Color> stripColors = new List<Color>();
    private static readonly List<int> stripTriangles = new List<int>();

    // 레일 윗면 경로를 따라 법선 방향으로 stripSpan(아래·위)만큼 벌린 띠. u = 호 길이 ÷ stripLength(Repeat — 침목·보강판이 한 장 안에서 정수 번
    // 반복해 이음이 없다), v 0·1 = 그림 아래·위 끝. 꺾이는 점은 두 조각 법선의 이등분(마이터, 길이 2배까지)으로 잇는다.
    // 왼쪽으로 가는 경로는 법선과 u를 뒤집어 그림의 위쪽과 빛 방향(왼쪽 위)을 지킨다.
    private Mesh Strip(Mesh mesh, Vector2[] path, string meshName)
    {
        if (mesh == null) mesh = new Mesh { name = meshName, hideFlags = HideFlags.DontSave };
        stripVertices.Clear(); stripUvs.Clear(); stripColors.Clear(); stripTriangles.Clear();
        int count = path.Length;
        bool leftward = path[count - 1].x < path[0].x;
        float sign = leftward ? -1f : 1f, s = 0f;
        for (int i = 0; i < count; i++)
        {
            if (i > 0) s += Vector2.Distance(path[i - 1], path[i]);
            Vector2 before = i > 0 ? path[i] - path[i - 1] : path[1] - path[0];
            Vector2 after = i < count - 1 ? path[i + 1] - path[i] : before;
            Vector2 nIn = Normal(before) * sign, nOut = Normal(after) * sign;
            Vector2 n = nIn + nOut;
            n = n.sqrMagnitude < 1e-8f ? nOut : n.normalized;
            n /= Mathf.Max(.5f, Vector2.Dot(n, nOut));
            float u = sign * s / stripLength;
            stripVertices.Add(path[i] + n * stripSpan.x); stripUvs.Add(new Vector2(u, 0f));
            stripVertices.Add(path[i] + n * stripSpan.y); stripUvs.Add(new Vector2(u, 1f));
            stripColors.Add(Color.white); stripColors.Add(Color.white);
        }
        for (int i = 0; i < count - 1; i++)
        {
            int a = i * 2, b = a + 2;   // a = 점 i 아래, a + 1 = 점 i 위 (시계 방향 = 앞면)
            if (leftward) { stripTriangles.Add(b); stripTriangles.Add(b + 1); stripTriangles.Add(a + 1); stripTriangles.Add(b); stripTriangles.Add(a + 1); stripTriangles.Add(a); }
            else { stripTriangles.Add(a); stripTriangles.Add(a + 1); stripTriangles.Add(b + 1); stripTriangles.Add(a); stripTriangles.Add(b + 1); stripTriangles.Add(b); }
        }
        mesh.Clear();
        mesh.SetVertices(stripVertices);
        mesh.SetUVs(0, stripUvs);
        mesh.SetColors(stripColors);
        mesh.SetTriangles(stripTriangles, 0);
        mesh.RecalculateBounds();
        return mesh;
    }

    private static Vector2 Normal(Vector2 direction)
    {
        direction.Normalize();
        return new Vector2(-direction.y, direction.x);
    }

    // 최종 아트에서 쓰지 않는 메시(침목·볼트 고리)는 빈 메시로 바꾼다(Prefab의 팔레트용 1칸 조각이 실행 중에 남지 않게).
    private void Blank(MeshFilter filter, ref Mesh mesh, string suffix)
    {
        if (filter == null) return;
        if (mesh == null) mesh = new Mesh { name = name + suffix, hideFlags = HideFlags.DontSave };
        mesh.Clear();
        filter.sharedMesh = mesh;
    }

    // 최종 가대 한 벌: 다리 자리 x 양옆(±bentHalf)에 기둥(머리 → 세로 Tiled 기둥 → 기초) 2개, 둘 다 서면 그 사이에 가새(세로 Tiled —
    // 기초 윗면부터 낮은 쪽 주형 아랫면까지). 머리 = 그 x의 주형 아랫면, 기초 = 공통 바닥선. 정렬: 가새 < 기둥 < 머리·기초(모두 레일 띠 뒤).
    private void ArtLeg(Vector2[] local, Vector2 top, float ground)
    {
        if (trestleRenderer == null) trestleRenderer = trestleBody.GetComponent<MeshRenderer>();
        int order = trestleRenderer != null ? trestleRenderer.sortingOrder : 0;
        float rail = top.y + railHeight + tieDepth;   // 다리 자리의 레일 윗면(TrestleStations와 같은 규칙)
        float lowDeck = float.MaxValue;
        int stood = 0;
        for (int side = -1; side <= 1; side += 2)
        {
            float x = top.x + side * bentHalf;
            if (!DeckAt(local, x, rail, out float y, out float cos)) continue;
            float deck = y + deckBottom / cos;
            float shaftTop = deck - CapPostBottom, shaftBottom = ground + FootPostTop;
            if (shaftTop - shaftBottom < -ShortPostSlack) continue;
            ArtPart(trestleArt[3], new Vector2(x, ground), order + 2, Vector2.zero);
            ArtPart(trestleArt[0], new Vector2(x, deck), order + 2, Vector2.zero);
            if (shaftTop > shaftBottom) ArtPart(trestleArt[1], new Vector2(x, shaftTop), order + 1, new Vector2(trestleArt[1].bounds.size.x, shaftTop - shaftBottom));
            lowDeck = Mathf.Min(lowDeck, deck);
            stood++;
            TrestlePosts++;
        }
        float braceBottom = ground + FootTop;
        if (stood == 2 && lowDeck - braceBottom > .1f)
            ArtPart(trestleArt[2], new Vector2(top.x - bentHalf, braceBottom), order, new Vector2(bentHalf * 2f, lowDeck - braceBottom));
    }

    // 경로에서 x를 지나는 조각 중 높이가 near에 가장 가까운 점(2.5칸 안)의 높이와 기울기 cos. 세로에 가까운 조각(cos < .35)은 쓰지 않는다.
    private static bool DeckAt(Vector2[] path, float x, float near, out float y, out float cos)
    {
        y = 0f; cos = 1f;
        float best = 2.5f;
        bool found = false;
        for (int i = 0; i < path.Length - 1; i++)
        {
            Vector2 a = path[i], d = path[i + 1] - a;
            float len = d.magnitude;
            if (len < 1e-5f || Mathf.Abs(d.x) / len < .35f) continue;
            float t = (x - a.x) / d.x;
            if (t < -1e-4f || t > 1f + 1e-4f) continue;
            float at = a.y + d.y * Mathf.Clamp01(t);
            if (Mathf.Abs(at - near) >= best) continue;
            best = Mathf.Abs(at - near);
            y = at;
            cos = Mathf.Abs(d.x) / len;
            found = true;
        }
        return found;
    }

    // 가대 Sprite 하나를 켠다(풀 재사용 — 저장하지 않는 자식). tiled가 0이 아니면 세로 Tiled 크기.
    private void ArtPart(Sprite sprite, Vector2 at, int order, Vector2 tiled)
    {
        if (artUsed == artParts.Count)
        {
            if (artHolder == null)
            {
                var holder = new GameObject("TrestleArt") { hideFlags = HideFlags.DontSave, layer = trestleBody.gameObject.layer };
                holder.transform.SetParent(trestleBody.transform.parent, false);
                artHolder = holder.transform;
            }
            var go = new GameObject("TrestlePart") { hideFlags = HideFlags.DontSave, layer = artHolder.gameObject.layer };
            go.transform.SetParent(artHolder, false);
            var made = go.AddComponent<SpriteRenderer>();
            made.sharedMaterial = trestleArtMaterial;
            artParts.Add(made);
        }
        var part = artParts[artUsed++];
        if (trestleRenderer != null) part.sortingLayerID = trestleRenderer.sortingLayerID;
        part.sortingOrder = order;
        part.sprite = sprite;
        bool tile = tiled != Vector2.zero;
        part.drawMode = tile ? SpriteDrawMode.Tiled : SpriteDrawMode.Simple;
        if (tile) part.size = tiled;
        part.transform.localPosition = artHolder.InverseTransformPoint(transform.TransformPoint(at));
        part.enabled = true;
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
