using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Tilemaps;

/// <summary>
/// 엘리베이터가 시작 방으로 올라오는 도착 구간에만 방 바깥(카메라 테두리 밖)을 시작 방 벽과 같은 지형 그림으로 채운다(전투·광학 훈련 공통).
/// 그림·재질·색·정렬은 시작 방 벽이 쓰는 셀 스타일과 셀 Prefab을 그대로 쓰고, 연결 그림이면 같은 이웃 조합·2×2 강판 변형 규칙으로 골라 방 벽과 이어진다.
/// 테두리에서 멀어질수록 투명해져 검은 배경(암흑)으로 이어진다. 테두리 음영(WaveRoomFloorShade)이 있는 던전 방은 음영이 불투명하게 덮는
/// 위·왼쪽·오른쪽 변 바깥은 0이고, 바닥 아래는 음영의 가로 성분과 같은 밝기(실내 폭 아래 1, 벽 기둥 아래에서 0으로 줄어듦)에서 시작해 경계가 끊기지 않는다.
/// 케이지가 올라오는 갱도 자리는 비우고 그 둘레를 조금 어둡게 한다. 갱도 자리를 통로 그림이 덮는 이동(CombatSecretShaft)은 비우지 않고 채운다(sealShaft).
/// 충돌체 없이 Mesh 하나(텍스처마다 하위 Mesh)로 그리고 물리 질의를 하지 않는다. FieldElevatorRide가 차폐 중에 만들고, 도착을 마쳐
/// 교장 카메라로 넘길 때(Phase.Releasing) 지운다.
/// </summary>
[DisallowMultipleComponent, RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
public sealed class FieldElevatorSurround : MonoBehaviour
{
    /// <summary>카메라 테두리에서 이 거리(칸)만큼 멀어지면 완전히 어둡다. 판단값: 도착 후반에 화면 아래로 보이는 깊이(약 7칸) + 2.</summary>
    public const float FadeCells = 9f;
    /// <summary>케이지가 올라오는 갱도 구멍의 반 폭(칸). 갱도 레일(±3.4)에 맞춘다.</summary>
    public const float ShaftHalfWidth = 3f;
    /// <summary>갱도 바로 옆의 밝기 배율과, 원래 밝기로 돌아오는 거리(칸).</summary>
    public const float ShaftShadow = .45f, ShaftShadowCells = 2f;
    /// <summary>꼭짓점 밝기가 모두 이 값 이하인 칸은 그리지 않는다(검은 배경과 구별되지 않는다).</summary>
    public const float VisibleThreshold = 1f / 255f;
    /// <summary>해제 순간 직전 화면에 그린 칸이 걸려 있었으면(카메라 지연·흔들림) 이 시간 동안 투명하게 한 뒤 지운다.</summary>
    public const float RetireSeconds = .35f;
    // 화면 경계에 딱 닿기만 한 칸은 보이지 않는 것으로 센다.
    private const float ViewInset = .01f;
    // 그림별 Mesh 조각 캐시 상한(그림은 에셋이라 보통 수백 개를 넘지 않는다).
    private const int ShapeCacheLimit = 1024;

    private enum Look { Connected, OwnVisual, Tile }
    private struct Shape { public Vector2[] vertices, uv; public ushort[] triangles; }

    /// <summary>지금 그린 칸 수(방 좌표 칸).</summary>
    public int CellCount => cells.Count;
    /// <summary>지금 그린 칸(방 좌표, WaveMapCell.position과 같은 좌표).</summary>
    public IReadOnlyList<Vector2Int> Cells => cells;
    /// <summary>채움의 안쪽 경계(카메라 테두리 칸, 던전 방은 WaveCellTerrain.CameraFrameCells).</summary>
    public RectInt Frame => frame;
    /// <summary>테두리 음영에 맞춰 밝기를 정했는지(던전 방).</summary>
    public bool Shaded => shaded;
    public bool IsShown => meshRenderer != null && meshRenderer.enabled && cells.Count > 0;
    /// <summary>해제 뒤 투명하게 사라지는 중인지.</summary>
    public bool IsRetiring => retiring;
    /// <summary>전체 불투명도(사라지는 중에만 1보다 작다).</summary>
    public float Opacity => opacity;
    /// <summary>밝기 1일 때의 정점색(셀 스타일 색). 정점 알파 = BaseColor.a × BrightnessAt.</summary>
    public Color BaseColor => baseColor;
    public MeshRenderer Renderer => meshRenderer;
    public Mesh FillMesh => mesh;
    public WaveCellTerrain Terrain => terrain;
    public int BuildCount { get; private set; }
    public float BuildMilliseconds { get; private set; }
    /// <summary>마지막으로 지운 프레임(아직 지우지 않았으면 -1).</summary>
    public int RemovedFrame { get; private set; } = -1;
    /// <summary>Retire 때 넘겨받은 화면에 걸린 칸 수(0이면 바로 지웠다. 아직 부르지 않았으면 -1).</summary>
    public int VisibleAtRemoval { get; private set; } = -1;

    private static readonly int MainTexId = Shader.PropertyToID("_MainTex");
    private static readonly int ColorId = Shader.PropertyToID("_Color");

    private readonly List<Vector2Int> cells = new List<Vector2Int>(512);
    private readonly List<Vector2Int> removed = new List<Vector2Int>(512);
    private readonly HashSet<Vector2Int> solids = new HashSet<Vector2Int>();
    private readonly HashSet<Vector2Int> occupied = new HashSet<Vector2Int>();
    private readonly Dictionary<int, int> styleUse = new Dictionary<int, int>();
    private readonly Dictionary<Sprite, Shape> shapes = new Dictionary<Sprite, Shape>();
    private readonly List<Texture2D> textures = new List<Texture2D>(2);
    private readonly List<List<int>> indices = new List<List<int>>(2);
    private readonly List<Vector3> vertices = new List<Vector3>(2048);
    private readonly List<Vector2> uvs = new List<Vector2>(2048);
    private readonly List<Color> colors = new List<Color>(2048);
    private Material[] materials = System.Array.Empty<Material>();
    private System.Func<Vector2Int, bool> connectedTest;
    private Mesh mesh;
    private MeshFilter filter;
    private MeshRenderer meshRenderer;
    private MaterialPropertyBlock block;

    private WaveCellTerrain terrain;
    private Vector2 entry;
    private RectInt frame, inner, hidden;
    private float shaftMin, shaftMax;
    private bool shaftAbove, shaftSealed;
    private float halfSpan;
    private bool shaded, armed, retiring;
    private float opacity = 1f;
    // 그리는 그림(시작 방 벽의 셀 스타일·셀 Prefab에서 고른다)
    private Look look;
    private WaveTerrainCellView source;
    private Sprite fixedSprite;
    private Material material;
    private Color baseColor = Color.white, materialTint = Color.white;
    private Matrix4x4 spriteMatrix = Matrix4x4.identity;
    private int sortingLayer, sortingOrder;
    // 다시 그릴지 판단하는 지형 상태(테두리·음영·켜진 칸 수)
    private RectInt? builtFrame;
    private int builtShade = -1, builtActive = -1;
    private bool builtShadeVisible;

    private void Awake() => Ensure();

    private void Ensure()
    {
        if (meshRenderer != null) return;
        filter = GetComponent<MeshFilter>();
        meshRenderer = GetComponent<MeshRenderer>();
        meshRenderer.enabled = false;
        meshRenderer.shadowCastingMode = ShadowCastingMode.Off;
        meshRenderer.receiveShadows = false;
        meshRenderer.lightProbeUsage = LightProbeUsage.Off;
        meshRenderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
        block = new MaterialPropertyBlock();
        connectedTest = IsConnected;
    }

    private void OnDestroy()
    {
        if (mesh != null) Destroy(mesh);
        mesh = null;
    }

    // ===================== 만들기·지우기 =====================

    /// <summary>
    /// 지금 지형(시작 방)의 바깥을 채운다. entryWorld는 케이지가 올라오는 축(입장 지점, 월드)이다. 그린 칸이 있으면 true.
    /// 이후 지형의 테두리·음영·켜진 칸이 바뀌면 LateUpdate가 다시 그린다(Retire·Clear 전까지).
    /// sealShaft: 통로 그림이 갱도 자리를 따로 덮을 때 쓴다. 구멍과 둘레 그림자 없이 통로가 지나는 변만 채우고, 방 지형의 맨 끝 줄도 안쪽 그림으로 덮어
    /// 지형이 끊긴 자국(가장자리 그림·외곽선)을 없앤다. span은 축에서 좌우로 그릴 거리(칸, 0이면 테두리 전체)이다.
    /// </summary>
    public bool Build(WaveCellTerrain target, Vector2 entryWorld, bool shaftAboveCeiling = false, bool sealShaft = false, float span = 0f)
    {
        Ensure();
        RemovedFrame = -1;
        VisibleAtRemoval = -1;
        removed.Clear();
        terrain = target;
        entry = entryWorld;
        shaftAbove = shaftAboveCeiling;
        shaftSealed = sealShaft;
        halfSpan = Mathf.Max(0f, span);
        armed = terrain != null;
        return Redraw();
    }

    /// <summary>
    /// 도착을 마쳤을 때 부른다. view(지금 출력 화면, 월드)에 그린 칸이 걸리지 않으면 바로 지우고,
    /// 걸려 있으면 RetireSeconds 동안 투명하게 한 뒤 지운다(화면이 튀지 않게).
    /// </summary>
    public void Retire(Rect view)
    {
        armed = false;
        if (!IsShown) { Clear(); return; }
        VisibleAtRemoval = CountVisible(view);
        if (VisibleAtRemoval == 0 || !isActiveAndEnabled) Clear();
        else retiring = true;
    }

    /// <summary>채움을 바로 지운다. 그리고 있었으면 지운 프레임과 칸을 남겨 둔다(회귀가 제거 순간의 화면을 확인한다).</summary>
    public void Clear()
    {
        Ensure();
        armed = false;
        if (IsShown)
        {
            removed.Clear();
            removed.AddRange(cells);
            RemovedFrame = Time.frameCount;
        }
        ResetGeometry();
    }

    private void LateUpdate()
    {
        if (retiring)
        {
            opacity = Mathf.MoveTowards(opacity, 0f, Time.deltaTime / RetireSeconds);
            if (opacity <= 0f) Clear();
            else ApplyProperties();
            return;
        }
        if (!armed) return;
        if (terrain == null) { Clear(); return; }
        // 첫 방 준비가 늦게 끝나 테두리·음영·칸이 바뀌면(보통은 없음) 같은 규칙으로 다시 그린다.
        if (!SameState()) Redraw();
    }

    private bool Redraw()
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        ResetGeometry();
        if (terrain != null)
        {
            RememberState();
            if (Compose()) Commit();
        }
        BuildCount++;
        BuildMilliseconds = (float)watch.Elapsed.TotalMilliseconds;
        return cells.Count > 0;
    }

    private void ResetGeometry()
    {
        retiring = false;
        opacity = 1f;
        cells.Clear();
        solids.Clear();
        occupied.Clear();
        vertices.Clear();
        uvs.Clear();
        colors.Clear();
        textures.Clear();
        foreach (var list in indices) list.Clear();
        if (mesh != null) mesh.Clear();
        if (meshRenderer != null) meshRenderer.enabled = false;
    }

    private void RememberState()
    {
        var shade = terrain.FloorShade;
        builtFrame = terrain.CameraFrameCells;
        builtShade = shade != null ? shade.BuildCount : -1;
        builtShadeVisible = shade != null && shade.IsVisible;
        builtActive = terrain.ActiveCells != null ? terrain.ActiveCells.Count : 0;
    }

    private bool SameState()
    {
        var shade = terrain.FloorShade;
        return System.Nullable.Equals(builtFrame, terrain.CameraFrameCells)
            && builtShade == (shade != null ? shade.BuildCount : -1)
            && builtShadeVisible == (shade != null && shade.IsVisible)
            && builtActive == (terrain.ActiveCells != null ? terrain.ActiveCells.Count : 0);
    }

    // ===================== 칸 고르기 =====================

    private bool Compose()
    {
        var map = terrain.Data != null ? terrain.Data.cellMap : null;
        if (map == null || map.styles == null || map.styles.Length == 0 || terrain.ActiveCells == null) return false;
        // 켜진 칸: 연결 판정에 쓰는 고정 Platform 칸, 겹침을 피할 모든 칸, 가장 많이 쓴 기본 지형 스타일(생성 외형·투명 제외)
        styleUse.Clear();
        foreach (var cell in terrain.ActiveCells)
        {
            occupied.Add(cell.position);
            if (cell.kind != WaveCellKind.Platform || cell.group != 0) continue;
            solids.Add(cell.position);
            int index = Mathf.Clamp(cell.style, 0, map.styles.Length - 1);
            var candidate = map.styles[index];
            if (candidate == null || candidate.generated || candidate.color.a <= 0f) continue;
            styleUse.TryGetValue(index, out int used);
            styleUse[index] = used + 1;
        }
        if (solids.Count == 0 || styleUse.Count == 0) return false;
        int chosen = -1, most = 0;
        foreach (var pair in styleUse)
            if (pair.Value > most || (pair.Value == most && pair.Key < chosen)) { chosen = pair.Key; most = pair.Value; }
        var style = map.styles[chosen];
        var own = style.prefab;
        // WaveCellTerrain.Source와 같은 선택: 스타일 전용 Platform Prefab, 없으면 맵 기본 Prefab
        source = own != null && own.kind == WaveCellKind.Platform ? own : map.platformPrefab;
        if (source == null || !ChooseLook(style)) return false;

        // 안쪽 경계: 던전 방은 카메라 테두리(셀 외접), 그 밖은 고정 Platform 칸 외접
        var cameraFrame = terrain.CameraFrameCells;
        frame = cameraFrame ?? BoundsOf(solids);
        if (frame.width <= 0 || frame.height <= 0) return false;
        var shade = terrain.FloorShade;
        shaded = cameraFrame.HasValue && shade != null && shade.IsVisible;
        inner = WaveRoomFloorShade.InnerOf(frame);
        // 넓은 화면에서 카메라 범위가 테두리보다 넓으면 그 여백은 음영이 불투명하게 덮으므로 그리지 않는다.
        hidden = shaded && shade.Area.width > 0 && shade.Area.height > 0 ? Union(frame, shade.Area) : frame;
        Vector2 axis = terrain.transform.InverseTransformPoint(entry);
        shaftMin = Mathf.Floor(axis.x - ShaftHalfWidth);
        shaftMax = Mathf.Ceil(axis.x + ShaftHalfWidth);

        var toNode = transform.worldToLocalMatrix * terrain.transform.localToWorldMatrix;
        // 연결 그림은 셀과 같이 선(덩어리 외곽선)보다 조금 멀리 둔다(WaveTerrainCellView.ApplyStyle).
        float depth = look == Look.Connected ? WaveTerrainCellView.ConnectedDepth : 0f;
        int reach = Mathf.CeilToInt(FadeCells) + 1;
        if (shapes.Count > ShapeCacheLimit) shapes.Clear();
        int xFrom = frame.xMin - reach, xTo = frame.xMax + reach, yFrom = frame.yMin - reach, yTo = frame.yMax + reach;
        if (halfSpan > 0f)
        {
            xFrom = Mathf.Max(xFrom, Mathf.FloorToInt(axis.x - halfSpan));
            xTo = Mathf.Min(xTo, Mathf.CeilToInt(axis.x + halfSpan));
        }
        if (shaftSealed)
        {
            // 통로가 지나는 변의 바깥과 그 변에 닿은 방 지형 한 줄만 그린다.
            if (shaftAbove) yFrom = frame.yMax - 1; else yTo = frame.yMin + 1;
        }
        for (int y = yFrom; y < yTo; y++)
            for (int x = xFrom; x < xTo; x++)
            {
                var cell = new Vector2Int(x, y);
                bool seam = shaftSealed && frame.Contains(cell);
                if (seam ? !solids.Contains(cell) : hidden.Contains(cell) || occupied.Contains(cell) || IsShaft(cell) || CornerBrightness(cell) <= VisibleThreshold) continue;
                var sprite = SpriteFor(cell);
                if (sprite != null) AddCell(cell, sprite, toNode, depth, seam);
            }
        // 방 지형의 맨 끝 줄과 그 외곽선 위에 그려야 이음매가 가려진다.
        if (shaftSealed) sortingOrder++;
        return cells.Count > 0;
    }

    private bool ChooseLook(WaveCellStyle style)
    {
        spriteMatrix = Matrix4x4.identity;
        fixedSprite = null;
        var image = source.image != null ? source.image : source.visualRoot != null ? source.visualRoot.GetComponentInChildren<SpriteRenderer>(true) : null;
        if (source.StyleConnects(style))
        {
            // 스타일 조건부 연결 그림(공장형·연구소 기본 지형): Prefab의 이어진 그림 세트·재질, 스타일의 색·정렬(WaveTerrainCellView.ApplyStyle과 같다).
            look = Look.Connected;
            material = source.connectedMaterial != null ? source.connectedMaterial : style.material;
            baseColor = style.color;
            sortingLayer = style.sortingLayer;
            sortingOrder = style.sortingOrder;
        }
        else if (source.ownVisual)
        {
            // 전용 그림 셀: Prefab 그림을 그대로 쓴다(이웃 조합 그림이 있으면 그것).
            if (image == null) return false;
            look = Look.OwnVisual;
            fixedSprite = image.sprite;
            material = image.sharedMaterial;
            baseColor = image.color;
            sortingLayer = image.sortingLayerID;
            sortingOrder = image.sortingOrder;
            var root = source.visualRoot != null ? source.visualRoot.transform : source.transform;
            spriteMatrix = root.worldToLocalMatrix * image.transform.localToWorldMatrix;
        }
        else
        {
            // 다른 테마의 스타일 Tile 그림
            look = Look.Tile;
            fixedSprite = style.tile is Tile tile ? tile.sprite : null;
            if (fixedSprite == null) return false;
            material = style.material;
            baseColor = style.color;
            sortingLayer = style.sortingLayer;
            sortingOrder = style.sortingOrder;
            spriteMatrix = style.transform;
        }
        if (material == null) return false;
        materialTint = material.HasProperty(ColorId) ? material.GetColor(ColorId) : Color.white;
        // 셀 그림과 같은 GameObject 층(같은 카메라 조건)에 그린다.
        int layer = image != null ? image.gameObject.layer : style.layer;
        if (layer >= 0 && layer < 32) gameObject.layer = layer;
        return true;
    }

    private Sprite SpriteFor(Vector2Int cell)
    {
        if (look == Look.Connected) return source.ConnectedSprite(cell, connectedTest);
        if (look == Look.OwnVisual && source.connectedSprites != null && source.connectedSprites.Length == 256)
        {
            var linked = source.ConnectedSprite(WaveTerrainCellView.ConnectionMask(cell, connectedTest));
            if (linked != null) return linked;
        }
        return fixedSprite;
    }

    // 연결 그림의 같은 묶음 판정: 테두리 밖(채움)과 방의 고정 Platform 칸은 이어지고, 갱도 구멍과 방 실내 빈 칸은 끊긴다.
    // 그래서 채움은 방 벽과 이음매 없이 이어지는 안쪽 강판으로 그려지고, 갱도 쪽만 가장자리 그림이 된다.
    private bool IsConnected(Vector2Int cell) => !IsShaft(cell) && (!frame.Contains(cell) || solids.Contains(cell));

    private bool IsShaft(Vector2Int cell) => !shaftSealed && (shaftAbove ? cell.y >= frame.yMax : cell.y < frame.yMin) && cell.x >= shaftMin && cell.x < shaftMax;

    private float CornerBrightness(Vector2Int cell)
        => Mathf.Max(Mathf.Max(BrightnessAt(new Vector2(cell.x, cell.y)), BrightnessAt(new Vector2(cell.x + 1, cell.y))),
            Mathf.Max(BrightnessAt(new Vector2(cell.x, cell.y + 1)), BrightnessAt(new Vector2(cell.x + 1, cell.y + 1))));

    // ===================== 밝기 =====================

    /// <summary>
    /// 방 좌표 점의 채움 밝기(0~1, 검은 배경 위에서 보이는 비율). 테두리까지의 거리가 FadeCells에 가까워질수록 0으로 줄고,
    /// 테두리 음영이 덮는 변(위·왼쪽·오른쪽) 바깥은 0, 갱도 둘레는 ShaftShadow까지 어둡다. 테두리 안쪽 점은 0이다.
    /// </summary>
    public float BrightnessAt(Vector2 point)
    {
        if (frame.width <= 0 || frame.height <= 0) return 0f;
        if (point.x > frame.xMin && point.x < frame.xMax && point.y > frame.yMin && point.y < frame.yMax) return 0f;
        float x = Mathf.Clamp(point.x, frame.xMin, frame.xMax), y = Mathf.Clamp(point.y, frame.yMin, frame.yMax);
        float edge = EdgeBrightness(x, y);
        if (edge <= 0f) return 0f;
        float distance = Vector2.Distance(point, new Vector2(x, y));
        return edge * (1f - Smooth(distance / FadeCells)) * ShaftFactor(point);
    }

    // 테두리 위 가장 가까운 점 (x, y)에서 시작하는 밝기. 음영이 없는 방은 모든 변이 1이다.
    // 음영이 있는 방: 위·왼쪽·오른쪽 변은 테두리 쪽이 불투명한 음영이라 0. 바닥 변은 음영의 바닥 줄 규칙(가로 성분만)과 같이
    // 실내 폭(InnerOf) 아래는 1, 벽 기둥 아래에서는 GradientRows칸에 걸쳐 0으로 줄어든다.
    private float EdgeBrightness(float x, float y)
    {
        if (!shaded) return 1f;
        if (shaftAbove ? y < frame.yMax : y > frame.yMin) return 0f;
        float outside = Mathf.Max(inner.xMin - x, x - inner.xMax);
        return 1f - Mathf.Clamp01(outside / WaveRoomFloorShade.GradientRows);
    }

    // 갱도 구멍(테두리 아래, 케이지 축 ±ShaftHalfWidth)에 가까울수록 어둡다.
    private float ShaftFactor(Vector2 point)
    {
        if (shaftSealed) return 1f;
        float dx = Mathf.Max(0f, Mathf.Max(shaftMin - point.x, point.x - shaftMax));
        float dy = shaftAbove ? Mathf.Max(0f, frame.yMax - point.y) : Mathf.Max(0f, point.y - frame.yMin);
        return Mathf.Lerp(ShaftShadow, 1f, Smooth(Mathf.Sqrt(dx * dx + dy * dy) / ShaftShadowCells));
    }

    private static float Smooth(float t)
    {
        t = Mathf.Clamp01(t);
        return t * t * (3f - 2f * t);
    }

    // ===================== Mesh =====================

    // seam: 방 지형의 맨 끝 줄을 덮는 칸(테두리 안쪽이라 거리 밝기 대신 원래 밝기로 그린다).
    private void AddCell(Vector2Int cell, Sprite sprite, Matrix4x4 toNode, float depth, bool seam)
    {
        var texture = sprite.texture;
        int sub = textures.IndexOf(texture);
        if (sub < 0)
        {
            sub = textures.Count;
            textures.Add(texture);
            if (indices.Count <= sub) indices.Add(new List<int>(1536));
        }
        var shape = ShapeOf(sprite);
        int first = vertices.Count;
        float cx = cell.x + .5f, cy = cell.y + .5f;
        for (int i = 0; i < shape.vertices.Length; i++)
        {
            Vector3 local = spriteMatrix.MultiplyPoint3x4(shape.vertices[i]);
            var point = new Vector3(cx + local.x, cy + local.y, depth + local.z);
            vertices.Add(toNode.MultiplyPoint3x4(point));
            uvs.Add(shape.uv[i]);
            var color = baseColor;
            if (!seam) color.a *= BrightnessAt(point);
            colors.Add(color);
        }
        var list = indices[sub];
        for (int i = 0; i < shape.triangles.Length; i++) list.Add(first + shape.triangles[i]);
        cells.Add(cell);
    }

    // Sprite.vertices·uv·triangles는 읽을 때마다 새 배열을 만들므로 그림마다 한 번만 읽는다.
    private Shape ShapeOf(Sprite sprite)
    {
        if (!shapes.TryGetValue(sprite, out var shape))
            shapes[sprite] = shape = new Shape { vertices = sprite.vertices, uv = sprite.uv, triangles = sprite.triangles };
        return shape;
    }

    private void Commit()
    {
        if (mesh == null)
        {
            mesh = new Mesh { name = "FieldElevatorArrivalSurround" };
            mesh.MarkDynamic();
        }
        mesh.Clear();
        mesh.indexFormat = vertices.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16;
        mesh.SetVertices(vertices);
        mesh.SetUVs(0, uvs);
        mesh.SetColors(colors);
        mesh.subMeshCount = textures.Count;
        for (int i = 0; i < textures.Count; i++) mesh.SetTriangles(indices[i], i, false);
        mesh.RecalculateBounds();
        filter.sharedMesh = mesh;
        if (materials.Length != textures.Count) materials = new Material[textures.Count];
        for (int i = 0; i < materials.Length; i++) materials[i] = material;
        meshRenderer.sharedMaterials = materials;
        meshRenderer.sortingLayerID = sortingLayer;
        meshRenderer.sortingOrder = sortingOrder;
        opacity = 1f;
        ApplyProperties();
        meshRenderer.enabled = true;
    }

    // SpriteRenderer처럼 그림 텍스처를 하위 Mesh마다 넣고, 사라지는 중에는 재질 색 알파를 줄인다(셰이더가 정점색에 곱한다).
    private void ApplyProperties()
    {
        for (int i = 0; i < textures.Count; i++)
        {
            block.Clear();
            if (textures[i] != null) block.SetTexture(MainTexId, textures[i]);
            if (opacity < 1f)
            {
                var tint = materialTint;
                tint.a *= opacity;
                block.SetColor(ColorId, tint);
            }
            meshRenderer.SetPropertyBlock(block, i);
        }
    }

    // ===================== 확인용 =====================

    /// <summary>방 좌표 칸의 월드 사각형.</summary>
    public Rect CellWorldRect(Vector2Int cell)
    {
        if (terrain == null) return default;
        var t = terrain.transform;
        Vector2 a = t.TransformPoint(new Vector3(cell.x, cell.y)), b = t.TransformPoint(new Vector3(cell.x + 1, cell.y + 1));
        return Rect.MinMaxRect(Mathf.Min(a.x, b.x), Mathf.Min(a.y, b.y), Mathf.Max(a.x, b.x), Mathf.Max(a.y, b.y));
    }

    /// <summary>지금 그린 칸 가운데 화면(월드 사각형)에 걸린 칸 수.</summary>
    public int CountVisible(Rect worldView) => CountVisible(worldView, cells);

    /// <summary>마지막으로 지운 칸 가운데 화면(월드 사각형)에 걸린 칸 수(제거 순간 그 자리가 화면에 있었는지).</summary>
    public int CountRemovedVisible(Rect worldView) => CountVisible(worldView, removed);

    private int CountVisible(Rect view, List<Vector2Int> list)
    {
        if (terrain == null || view.width <= 2f * ViewInset || view.height <= 2f * ViewInset) return 0;
        var inset = Rect.MinMaxRect(view.xMin + ViewInset, view.yMin + ViewInset, view.xMax - ViewInset, view.yMax - ViewInset);
        int count = 0;
        foreach (var cell in list) if (CellWorldRect(cell).Overlaps(inset)) count++;
        return count;
    }

    private static RectInt BoundsOf(HashSet<Vector2Int> set)
    {
        if (set.Count == 0) return default;
        int xMin = int.MaxValue, yMin = int.MaxValue, xMax = int.MinValue, yMax = int.MinValue;
        foreach (var c in set)
        {
            if (c.x < xMin) xMin = c.x;
            if (c.y < yMin) yMin = c.y;
            if (c.x > xMax) xMax = c.x;
            if (c.y > yMax) yMax = c.y;
        }
        return new RectInt(xMin, yMin, xMax - xMin + 1, yMax - yMin + 1);
    }

    private static RectInt Union(RectInt a, RectInt b)
    {
        int xMin = Mathf.Min(a.xMin, b.xMin), yMin = Mathf.Min(a.yMin, b.yMin);
        return new RectInt(xMin, yMin, Mathf.Max(a.xMax, b.xMax) - xMin, Mathf.Max(a.yMax, b.yMax) - yMin);
    }
}
