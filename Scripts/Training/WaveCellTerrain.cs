using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.Tilemaps;

// 한 칸 데이터가 표시·충돌·전환의 유일한 원본이다. 기존 코스 Transform은 운동만 맡는다.
public sealed class WaveCellTerrain : MonoBehaviour
{
    private sealed class Channel
    {
        public int group;
        public Vector2 origin;
        public Transform parent;
        public Tilemap map;
        public TilemapCollider2D collider;
        public CompositeCollider2D composite;
    }
    private WaveDataSO data;
    private WaveManager waves;
    private readonly Dictionary<WaveMapCell, WaveTerrainCellView> pool = new();
    private readonly Dictionary<WaveMapCell, Channel> owners = new();
    private readonly Dictionary<(int group, int row, WaveCellKind kind, int style), Channel> channels = new();
    private readonly HashSet<WaveMapCell> active = new();
    // 지금 Wave의 초기맵. Wave마다 만들어 둔 집합(initialCaches)을 가리키므로 고치지 않는다.
    private HashSet<WaveMapCell> initial = new();
    // 초기맵 배열마다 한 번만 만드는 조회용 집합. 같은 배열을 이어 쓰는 Wave는 함께 쓴다.
    private sealed class InitialCache
    {
        // 만들 때의 배열 내용 지문. 실행 중에 같은 배열의 칸을 고치면(편집기) 달라지므로 다시 만든다.
        public ulong signature;
        public HashSet<WaveMapCell> cells;
        public HashSet<(Vector2Int, int)> keys;
        public readonly List<(WaveMapCell cell, Vector2 pivot)> pivots = new();
    }
    private readonly Dictionary<WaveMapCell[], InitialCache> initialCaches = new();
    // 연출 중이거나 충돌을 아직 맞추지 않은 칸. Wave가 끝날 때 이 칸들만 제자리 모습으로 되돌린다(켜진 칸 전부를 훑지 않는다).
    private readonly HashSet<WaveMapCell> unsettled = new();
    // 켜진 Platform 칸이나 그룹 위치가 바뀌어 연결 공간을 다시 구해야 하는지.
    private bool solidsDirty = true;
    // 마지막으로 구한 연결 공간의 빈 칸들. 기준점이 이 안에서만 움직였으면 공간을 다시 찾지 않는다.
    private readonly HashSet<Vector2Int> roomRegion = new();
    private int maxStyle;
    private readonly HashSet<WaveMapCell> persistent = new();
    private readonly List<WaveCellBatch> temporary = new();
    // 지금 Wave의 지형 추가 이벤트가 놓은 칸. 시간 생성 발판(temporary)과 함께 추격 분쇄기가 갈 수 있다.
    private readonly List<WaveMapCell[]> eventAdded = new();
    private readonly Dictionary<WaveMapCell, int> generations = new();
    private readonly Dictionary<WaveMapCell, (float time, int token)> expiry = new();
    // FixedUpdate가 이번 틱에 수명이 끝난 칸을 모으는 재사용 목록(매 틱 LINQ Where().ToArray() 할당 제거).
    private readonly List<KeyValuePair<WaveMapCell, (float time, int token)>> expiredRows = new();
    private readonly Dictionary<WaveMapCell, int> removing = new();
    // 추격 분쇄기(ChasingGrinder)가 삼킨 생성 발판. 충돌과 덩어리 외곽선에서는 빠졌고, 값이 true면 그림이 아직 켜져 있다(분쇄 날 사이로 보이는 동안).
    private readonly Dictionary<WaveMapCell, bool> ground = new();
    // 갈리거나 되살아나 충돌 형상을 다시 만들어야 하는 채널과, 덩어리 외곽선에서 빠져 한 칸 테두리를 켜야 하는 칸. 그 프레임의 LateUpdate가 한 번에 처리한다.
    private readonly HashSet<Channel> groundChannels = new();
    private readonly List<WaveMapCell> groundOutlines = new();
    // 갈린 칸이 원래 사라질 시각(수명이 있던 칸만). 되살릴 때 다시 건다.
    private readonly Dictionary<WaveMapCell, float> groundExpiry = new();
    // 분쇄 날에 닿아 그림만 흔들고 있는 켜진 칸과, 그 그림의 원래 위치.
    private readonly Dictionary<WaveMapCell, Vector3> grindingImages = new();
    private bool groundDirty;
    private Tile oneWayTile;
    // 구형 Template의 이동 기능 없이 좌표 보존용으로 복원한 그룹은 같은 고정 지형이다.
    private readonly HashSet<int> fixedOutlineGroups = new();
    private readonly Dictionary<WaveMapCell, int> outlineGroups = new();
    private int nextOutlineGroup;
    private readonly Dictionary<WaveMapCell, Vector2> animationPivots = new();
    // 묶음마다 만든 덩어리 외곽선: 그때의 요약값과 쓰고 있는 선(칸의 테두리 선을 빌려 온 것).
    private sealed class OutlineChunk { public ulong signature; public readonly List<LineRenderer> lines = new(); }
    private readonly Dictionary<(int group, int style, int assembly), OutlineChunk> outlineChunks = new();
    private readonly Dictionary<(int group, int style, int assembly), ulong> outlineSums = new();
    // 묶음마다 패널로 움직이지 않는 칸만의 요약값. 덩어리 외곽선의 모양은 이 칸들로 정해지므로 모양 캐시의 열쇠로 쓴다.
    private readonly Dictionary<(int group, int style, int assembly), ulong> outlineFixedSums = new();
    // 스타일 조건부 연결 그림(녹색 기본 지형)을 쓰는 묶음마다, 패널 여부를 뺀 칸 구성의 요약값과 그림을 마지막으로 고른 구성의 요약값.
    // 외곽선 모양 캐시로 윤곽 따기를 건너뛰어도 그림은 따로, 구성이 바뀐 때만 고른다(패널 연출 중에는 구성이 같아 다시 고르지 않는다).
    // 이 묶음의 칸은 생성 외형이 아니라 늘 같은 묶음에 속하고 칸 그림은 풀에 남으므로, 같은 구성이 다시 나오면 그림도 이미 맞다.
    private readonly Dictionary<(int group, int style, int assembly), ulong> connectionSums = new();
    private readonly Dictionary<(int group, int style, int assembly), ulong> connectionBuilt = new();
    private readonly HashSet<Vector2Int> connectionCells = new();
    private ulong oneWaySignature;
    private bool oneWayBuilt;
    // 큰 기본 지형 덩어리의 외곽선 모양(윤곽을 따라간 결과). 같은 칸 구성이 다시 나오면(Wave마다의 시작 지형) 윤곽을 다시 따라가지 않고 그대로 쓴다.
    // 입장 로딩이 Wave마다의 시작 지형 모양을 미리 넣어 둔다.
    private sealed class OutlineShape { public WaveMapCell[] owners; public Vector3[][] positions; }
    private readonly Dictionary<(int group, int style, int assembly), Dictionary<ulong, OutlineShape>> outlineShapes = new();
    private const int ShapeCacheMinimum = 200, ShapeCacheLimit = 12;
    // 기계팔 패널로 끼우거나 빼는 중인 칸의 진행 상태. 자세는 LateUpdate가 시간으로 계산해 적용한다.
    private sealed class PanelMotion
    {
        public float start;     // 시차를 더한 시작 시각(Time.time)
        public float length;    // 패널 한 장의 연출 시간(초)
        public bool install;    // 끼우기(true)·빼기(false)
        public uint seed;       // 칸마다 다른 방향·기울기
        public bool shown;      // 화면 안이어서 수납구·팔·소리를 낸다
        public bool sounded;    // 맞물림·풀림 소리를 이미 냈다
        public Vector2 pivot;   // 패널 그림의 중심(칸 중심 기준). OneWay는 칸 위쪽의 얇은 판이다
        public Vector2 half;    // 패널의 반 크기
        public Vector2 reach;   // 수납 위치까지의 거리 배율(얇은 판은 세로로 덜 벗어난다)
        public float tilt;      // 기울기 배율
        public Color flash;     // 맞물림 섬광의 색
    }
    private readonly Dictionary<WaveMapCell, PanelMotion> panels = new();
    // 물리 수명과 별개로 생성·OneWay 그림의 곡선을 화면 프레임마다 평가한다.
    private readonly Dictionary<WaveMapCell, (float start, float duration, bool add, int token)> visualAnimations = new();
    private WaveTerrainPanelRig rig;
    private bool rigFilled;
    // 패널 연출의 시계. 지형 갱신이 몰려 튄 프레임에도 연출이 건너뛰지 않도록 평소 프레임보다 훨씬 긴 프레임은 잘라서 흐른다.
    // 계속 느린 환경(30fps 미만)에서는 평소 프레임 시간이 따라 올라가 실제 시간과 같이 흐른다.
    private float panelClock;
    private float usualFrame = 1f / 60f;
    private const float PanelClockStep = 1f / 30f;
    // 충돌 Tile이 놓인 칸. 같은 상태를 다시 쓰지 않아 충돌 형상을 불필요하게 다시 만들지 않는다.
    private readonly HashSet<WaveMapCell> solidCells = new();
    private int legacyCompositeChecks = 3;
    // 끼운 패널이 덩어리 외곽선으로 합쳐질 때, 이웃과 맞닿은 이음매 선을 잠깐 남겼다가 지운다.
    private struct Seam { public Matrix4x4 cell; public int mask; public float start; public Color color; public float inset; public float width; }
    private readonly List<Seam> seams = new();
    private const float SeamFade = .3f;
    // 길이를 정한 묶음에서 패널 한 장이 쓰는 시간의 비율. 나머지는 칸 사이의 시차다.
    private const float PanelShare = .7f;
    private Camera viewCamera;
    private Rect? backdropBounds;
    public int MovingPanelCount => panels.Count;
    public WaveDataSO Data => data;
    private readonly List<GameObject> customObjects = new();
    private Transform staticRoot;
    private CinemachineConfiner2D roomConfiner;
    private BoxCollider2D originalCameraBounds;
    private bool automaticRoomSpace;
    private WaveRoomBackdrop automaticBackdrop;
    private HashSet<Vector2Int> roomSolids;
    private Vector2Int roomSeed;
    private Transform[] groupAnchors = Array.Empty<Transform>();
    private Vector3[] groupPositions = Array.Empty<Vector3>();
    private TrainingCourseStage[] courseStages = Array.Empty<TrainingCourseStage>();
    private bool roomSpaceDirty;
    private bool roomSpaceReset;
    // 크레인이 Player를 옮기는 동안: 출발·도착 지점(방 좌표)과 들어 올린 높이. 카메라와 배경 범위에 경로까지 넣는다.
    private bool carrying;
    private WaveTransitBackdrop transitBackdrop;
    private Vector2 carryFrom, carryTo;
    private float carryLift;
    private readonly HashSet<Vector2Int> carryRegion = new();
    // 다음 연결 공간 갱신은 지형이 그대로여도 건너뛰지 않는다(옮기기를 시작하고 끝낼 때 범위가 달라진다).
    private bool forceRoomSpace;
    // 던전 방을 즉시 바꾼 뒤(ShowRoom) Player가 새 방의 연결 공간에 들어설 때까지 공간을 찾을 시작점(방 좌표). 들어서면 비운다.
    private Vector2? shownRoomPoint;
    // 입장 로딩이 배경 모듈을 미리 만들 추가 공간(던전 방처럼 Wave 데이터에 없는 공간, 방 좌표).
    private readonly List<Rect> predictedSpaces = new();
    // 던전 정적 벽면 방의 키트 예열 요청(입장 로딩 Warm에서 키트 Mesh를 미리 합친다).
    private readonly List<DungeonRoomBackdropRequest> predictedRoomKits = new();
    // 커스텀 실내(TrainingRoomPresentation)의 카메라 범위: 지금 적용한 것과, 옮기기가 끝난 뒤 맞출 것.
    private Rect? presentationCamera, pendingPresentationCamera;
    // 옮기는 동안에는 방 카메라가 상자를 바짝 따라간다(평소 감쇠로는 빠르게 옮겨지는 상자가 화면 밖으로 나간다). 끝나면 원래 값으로 되돌린다.
    private const float CarryCameraDamping = .3f;
    private CinemachineFollow carryFollow;
    private Vector3 carryFollowDamping;
    // 지형 공간은 즉시 확정하고, 도착 카메라의 축소만 짧게 완화한다. 확장은 이동 경로를 먼저 확보한다.
    private const float CameraSettleDuration = .5f;
    private Vector2 cameraSettleFromSize, cameraSettleToSize;
    private Vector3 cameraSettleFromPosition, cameraSettleToPosition;
    private float cameraSettleTime;
    public bool IsCameraSettling { get; private set; }
    public Rect? ConnectedBounds { get; private set; }
    // 카메라 범위(Confiner)가 출력 시야보다 작거나 같으면 Cinemachine Confiner2D의 해답이 한 점으로 줄어 카메라가 Player를 따라가지 않는다(실내 높이 11칸 방).
    // 시야보다 이만큼(칸) 크게 늘린다. 세로는 천장 쪽으로만 늘려 아랫변(바닥 그림자 3줄 자리)을 지키고, 가로는 가운데 기준으로 늘린다.
    public const float CameraViewMargin = .05f;
    // 마지막으로 카메라 범위를 맞춘 공간(방 좌표)과 그때의 시야(방 좌표 칸). 화면 비율·렌즈가 바뀌면 같은 공간으로 다시 맞춘다.
    private Rect? cameraSpace;
    private Vector2 cameraView;
    // 방 가상 카메라 렌즈의 가장 큰 직교 크기. 보스 등장 확대처럼 잠깐 작아져도 범위를 줄이지 않는다.
    private float cameraLensSize;
    private CinemachineCamera roomCameraLens;
    private WaveRoomFloorShade floorShade;
    private const float ShadeFadeSeconds = .32f;
    private bool deferFloorShade;
    private float shadeOpacity = 1f;
    /// <summary>
    /// 지금 카메라 범위(Confiner)가 덮는 방 좌표 사각형. 시야보다 작으면 늘린 값이다.
    /// 일반 Wave: 연결 공간 + 좌우 1칸·아래 3칸. 던전 Wave: 연결 공간 + 사방 3칸을 셀 외접으로 자른 것(CameraFrameCells).
    /// </summary>
    public Rect? CameraRoomBounds { get; private set; }
    /// <summary>던전 방의 가장자리·덩어리 음영(아직 만들지 않았으면 null).</summary>
    public WaveRoomFloorShade FloorShade => floorShade;
    /// <summary>
    /// 던전 방 카메라 여유(칸): 천장·좌·우·아래 모두 이만큼 벽을 보인다.
    /// 벽 두께(DungeonRoomTemplateSO.WallThickness)·바닥 그림자 줄 수(WaveRoomRulesSO.BlinderRows)·음영 테두리 두께(WaveRoomFloorShade.EdgeRows)와 같아야 한다.
    /// </summary>
    public const int DungeonCameraMargin = 3;
    /// <summary>
    /// 던전 Wave 방에서 카메라 범위가 따르는 테두리(방 좌표 칸) = 연결 공간 + 사방 3칸을 셀 외접으로 자른 것(보통 셀 외접 그대로).
    /// 가장자리 음영의 기준이다. 던전이 아닌 Wave(기본 진행·커스텀 실내, 던전 생성에 실패해 기본 진행으로 넘긴 Wave 포함)에서는 null.
    /// </summary>
    public RectInt? CameraFrameCells { get; private set; }
    // 지난번 SetCameraBounds가 던전 공식을 썼는지와 그때의 셀 외접(Platform 칸, 방 좌표). 화면 비율이 바뀌어 다시 맞출 때 같은 값을 쓴다.
    private bool cameraFrameDungeon;
    private RectInt cameraCells;
    // 같은 WaveManager에 붙은 던전 진행 구성요소(실제 던전 여부를 묻는다). 던전 Wave가 있는 데이터에서만 찾는다.
    private DungeonManager dungeonManager;
    // roomSolids의 외접 사각형 캐시(같은 집합이면 다시 세지 않는다. Solids()는 바뀔 때마다 새 집합을 만든다).
    private HashSet<Vector2Int> solidBoxSource;
    private RectInt solidBox;
    public bool IsPreloaded { get; private set; }
    public bool IsTransitioning { get; private set; }
    public int PreloadedCount => pool.Count;
    public IReadOnlyCollection<WaveMapCell> ActiveCells => active;

    public void Configure(WaveDataSO source, WaveManager manager)
    {
        foreach (var _ in ConfigureInSteps(source, manager, false)) { }
    }

    internal IEnumerable<object> ConfigureInSteps(WaveDataSO source, WaveManager manager, bool spreadOverFrames)
    {
        data = source; waves = manager;
        var content = GetComponent<TrainingRoomContent>();
        roomConfiner = content != null && content.roomCamera != null ? content.roomCamera.GetComponent<CinemachineConfiner2D>() : null;
        if (roomConfiner == null) roomConfiner = GetComponentsInChildren<CinemachineConfiner2D>(true).FirstOrDefault(c => c.name == "VC");
        if (roomConfiner != null) originalCameraBounds = roomConfiner.BoundingShape2D as BoxCollider2D;
        foreach (var map in GetComponentsInChildren<Tilemap>(true))
        {
            var collision = map.GetComponent<TilemapCollider2D>();
            if (collision == null) continue;
            var render = map.GetComponent<TilemapRenderer>(); if (render != null) render.enabled = false;
            map.ClearAllTiles();
            if (collision != null) { collision.compositeOperation = Collider2D.CompositeOperation.None; collision.enabled = false; }
            var composite = map.GetComponent<CompositeCollider2D>();
            if (composite != null)
            {
                // 원본 Composite의 저장된 형상은 재사용하지 않는다. 이동 Transform만 보존한다.
                if (composite.attachedRigidbody != null) composite.attachedRigidbody.simulated = false;
                Destroy(composite);
            }
        }
        foreach (var line in GetComponentsInChildren<LineRenderer>(true))
            if (line.name == "PlatformLine" || line.name.StartsWith("PlatformLine (")) line.enabled = false;
        // 실내 치수 연출(TrainingRoomPresentation)을 따로 가진 방만 저장된 실내 범위를 쓴다(관리자 평가).
        // 그 밖의 방은 커스텀 코스가 있어도 셀로 만든 연결 공간에 카메라·배경·통창을 맞춘다.
        automaticRoomSpace = content != null && originalCameraBounds != null
            && (!data.customRoom || GetComponentInChildren<TrainingRoomPresentation>(true) == null);
        if (automaticRoomSpace)
        {
            automaticBackdrop = gameObject.AddComponent<WaveRoomBackdrop>();
            automaticBackdrop.Configure(transform, data.room.bounds);
            // 보스 결투 카메라(2026-12-01): 최대 줌 화면까지 덮는 반복 배경을 입장 로딩에서 미리 만든다.
            float duelZoom = DuelCameraLensSize();
            if (duelZoom > 0f)
            {
                var view = Camera.main;
                float aspect = view != null ? view.aspect : 16f / 9f;
                automaticBackdrop.ReserveViewport(new Vector2(duelZoom * aspect, duelZoom));
            }
            // 통창·케이블은 이쪽이 연결 공간에 맞춰 늘리므로 코스의 장식 늘리기와 겹치지 않게 한다.
            courseStages = GetComponentsInChildren<TrainingCourseStage>(true);
            foreach (var stage in courseStages) stage.AutomaticRoomSpace = true;
        }
        // 구형 TrainingRoom의 Tilemap을 삭제해도 저장된 그룹 원점에서 같은 배치를 복원한다.
        // 전용 방에 실제 앵커가 있으면 기존 코스 이동 연결을 그대로 사용한다.
        Transform generatedGroups = null;
        groupAnchors = data.cellMap.groups.Select((group, index) =>
        {
            var anchor = string.IsNullOrEmpty(group.path) ? null : transform.Find(group.path);
            if (anchor != null) return anchor;
            if (generatedGroups == null)
            {
                generatedGroups = new GameObject("CellGroupAnchors").transform;
                generatedGroups.SetParent(transform, false);
            }
            anchor = new GameObject("CellGroup_" + (index + 1)).transform;
            anchor.SetParent(generatedGroups, false);
            anchor.localPosition = group.origin;
            fixedOutlineGroups.Add(index + 1);
            return anchor;
        }).ToArray();
        groupPositions = groupAnchors.Select(a => a != null ? a.localPosition : Vector3.zero).ToArray();
        var background = gameObject.AddComponent<WaveRoomBackground>(); background.Configure(data);
        staticRoot = new GameObject("CellTerrain").transform; staticRoot.SetParent(transform, false);
        var rigNode = new GameObject("CellPanelRig"); rigNode.transform.SetParent(transform, false);
        rig = rigNode.AddComponent<WaveTerrainPanelRig>();
        var rules = WaveRoomRulesSO.Default;
        // 수납구·팔은 일반 지형(순서 0) 바로 뒤, 맞물림 섬광은 지형 선 위에 그린다.
        if (rules != null) rig.Configure(rules.panelRigMaterial, rules.panelFlashMaterial, data.cellMap.styles.Length > 0 ? data.cellMap.styles[0].sortingLayer : 0, -1, 2);
        oneWayTile = ScriptableObject.CreateInstance<Tile>();
        oneWayTile.colliderType = Tile.ColliderType.Grid;
        var all = new HashSet<WaveMapCell>(data.cellMap.cells);
        foreach (var wave in data.waves)
        {
            all.UnionWith(wave.cells);
            foreach (var batch in wave.cellBatches) all.UnionWith(batch.cells);
            foreach (var entry in wave.terrainEvents ?? Array.Empty<WaveTerrainEvent>())
                foreach (var position in entry.cells) all.Add(new WaveMapCell { position = position, kind = entry.cellKind, style = entry.cellStyle });
        }
        foreach (var step in PreloadCells(all, spreadOverFrames)) yield return step;
        if (spreadOverFrames) yield return null;
        IsPreloaded = true;
        waves.WavesReset += ResetMap; waves.WaveStarted += BeginEvents; waves.WaveEnded += EndEvents; waves.EnemySpawned += FaceCenter;
        ResetMap();
    }

    public void ApplyBackground() => ApplyBackground(waves != null ? waves.currentWaveIndex : 0);
    private void ApplyBackground(int index)
    {
        var background = GetComponent<WaveRoomBackground>();
        if (background == null) return;
        background.ApplyWave(index);
        background.SetRoomBounds(backdropBounds ?? ConnectedBounds ?? WaveRoomState.LayoutAt(data, index).bounds);
    }
    private WaveCellStyle Style(WaveMapCell cell) => data.cellMap.styles[Mathf.Clamp(cell.style, 0, data.cellMap.styles.Length - 1)];
    // 스타일에 같은 종류의 전용 Prefab이 있으면 그것을, 없으면 맵 기본 Prefab을 쓴다.
    private WaveTerrainCellView Source(WaveMapCell cell)
    {
        var own = data.cellMap.styles.Length > 0 ? Style(cell).prefab : null;
        if (own != null && own.kind == cell.kind) return own;
        return cell.kind == WaveCellKind.Platform ? data.cellMap.platformPrefab : data.cellMap.oneWayPrefab;
    }
    // 기본 지형(생성 외형이 아닌 스타일)의 선 재질. 스타일이 정하면 그것, 아니면 그 칸을 그리는 셀 Prefab의 기본 지형 선
    // (공장형 PlatformCell의 PlatformEdgeLine — WaveTerrainCellView.LineMaterialFor), 그것도 없으면 공통 규칙의 지형 선 재질이다.
    // 훈련마다 지형 선의 색을 다르게 줄 때 쓴다(공통 규칙을 바꾸면 모든 훈련과 Lobby 윤곽선이 함께 바뀌므로 셀 Prefab 쪽에서 바꾼다).
    private Material TerrainLine(WaveMapCell cell, WaveRoomRulesSO rules)
    {
        var style = Style(cell);
        if (style.lineMaterial != null) return style.lineMaterial;
        var source = Source(cell);
        var own = source != null ? source.LineMaterialFor(style) : null;
        return own != null ? own : rules != null ? rules.terrainLineMaterial : null;
    }
    // 덩어리 외곽선은 묶음(그룹·외형·생성 묶음 번호)마다 따로 기억하고, 요약값이 바뀐 묶음만 다시 만든다.
    // 요약값은 그 묶음의 켜진 칸과 패널로 움직이는 칸으로 정해진다. 수천 칸짜리 기본 지형을 시간별 발판이 생기고 사라질 때마다 다시 만들지 않는다.
    private static ulong OutlineHash(WaveMapCell cell, bool panel, int assembly)
    {
        unchecked
        {
            ulong h = (ulong)(uint)cell.GetHashCode() * 0x9E3779B97F4A7C15ul;
            h ^= (ulong)(uint)assembly * 0xD6E8FEB86659FD93ul;
            if (panel) h = h * 31 + 0x165667B19E3779F9ul;
            h ^= h >> 29;
            // 칸 수도 합에 들어가도록 상수를 더한다.
            return h * 0xBF58476D1CE4E5B9ul + 0x9E3779B97F4A7C15ul;
        }
    }
    private (int group, int style, int assembly) OutlineKey(WaveMapCell cell)
    {
        bool generated = Style(cell).generated;
        // 좌표 보존용 그룹 경계를 지형의 노출 면으로 그리지 않는다. 붙거나 겹친 일반 칸은 합집합의 윤곽만 남긴다.
        // 실제 이동용 Template 앵커와 생성 발판은 기존의 독립 묶음·연출을 유지한다.
        int group = !generated && fixedOutlineGroups.Contains(cell.group) ? 0 : cell.group;
        return (group, cell.style, generated && outlineGroups.TryGetValue(cell, out int id) ? id : 0);
    }
    private void RefreshOutlines()
    {
        outlineSums.Clear(); outlineFixedSums.Clear(); connectionSums.Clear();
        ulong oneWay = 0;
        (int, int, int) lastKey = default; ulong lastSum = 0, lastFixed = 0, lastWhole = 0; bool hasLast = false;
        foreach (var cell in active)
        {
            bool panel = panels.Count > 0 && panels.ContainsKey(cell);
            if (cell.kind != WaveCellKind.Platform)
            {
                unchecked { oneWay += OutlineHash(cell, panel, outlineGroups.TryGetValue(cell, out int row) ? row : 0); }
                continue;
            }
            if (Style(cell).color.a <= 0) continue;
            var key = OutlineKey(cell);
            ulong hash = OutlineHash(cell, panel, key.assembly);
            ulong fixedHash = panel ? 0 : hash;
            // 연결 그림은 끼워지는 패널까지 넣은 완성 모양으로 고르므로, 패널 여부를 뺀 값도 따로 더한다.
            // 빠지는 중인 칸은 넣지 않는다: 남는 덩어리는 외곽선(고정된 칸만으로 그림)과 같은 순간에 바깥 변 그림(테두리·투명 여백)이 된다.
            ulong wholeHash = removing.Count > 0 && removing.ContainsKey(cell) ? 0 : panel ? OutlineHash(cell, false, key.assembly) : hash;
            // 대부분의 칸이 같은 묶음(기본 지형)이라 직전 묶음의 합은 따로 들고 있다가 묶음이 바뀔 때만 적는다.
            if (hasLast && key == lastKey) { unchecked { lastSum += hash; lastFixed += fixedHash; lastWhole += wholeHash; } continue; }
            if (hasLast) { outlineSums[lastKey] = lastSum; outlineFixedSums[lastKey] = lastFixed; connectionSums[lastKey] = lastWhole; }
            lastKey = key; hasLast = true;
            unchecked
            {
                lastSum = (outlineSums.TryGetValue(key, out ulong sum) ? sum : 0) + hash;
                lastFixed = (outlineFixedSums.TryGetValue(key, out ulong fixedSum) ? fixedSum : 0) + fixedHash;
                lastWhole = (connectionSums.TryGetValue(key, out ulong wholeSum) ? wholeSum : 0) + wholeHash;
            }
        }
        if (hasLast) { outlineSums[lastKey] = lastSum; outlineFixedSums[lastKey] = lastFixed; connectionSums[lastKey] = lastWhole; }

        // 칸이 하나도 남지 않은 묶음: 빌려 쓰던 선을 끈다.
        List<(int, int, int)> gone = null;
        foreach (var row in outlineChunks) if (!outlineSums.ContainsKey(row.Key)) (gone ??= new List<(int, int, int)>()).Add(row.Key);
        if (gone != null)
            foreach (var key in gone)
            {
                foreach (var line in outlineChunks[key].lines) if (line != null) line.enabled = false;
                outlineChunks.Remove(key);
            }
        // 바뀐 묶음만 칸을 모아 다시 만든다.
        Dictionary<(int, int, int), List<WaveMapCell>> changed = null, connect = null;
        foreach (var row in outlineSums)
        {
            // 스타일 조건부 연결 그림 묶음은 칸 구성이 지난번에 그림을 고른 구성과 다를 때만 다시 고른다(외곽선 캐시와 별개).
            if (StyleConnects(row.Key.style) && (!connectionBuilt.TryGetValue(row.Key, out ulong linked) || linked != connectionSums[row.Key]))
                (connect ??= new Dictionary<(int, int, int), List<WaveMapCell>>())[row.Key] = new List<WaveMapCell>();
            if (outlineChunks.TryGetValue(row.Key, out var built) && built.signature == row.Value) continue;
            // 고정된 칸의 구성이 같은 모양을 이미 알고 있으면 칸을 모으지 않고 그대로 적용한다.
            // 패널로 움직이는 칸이 달라도 남은 덩어리가 같으면 같은 모양이다(Wave 전환의 시작과 끝 모두 입장 로딩이 넣어 둔 모양에 맞는다).
            if (outlineShapes.TryGetValue(row.Key, out var shapes) && shapes.TryGetValue(outlineFixedSums[row.Key], out var shape)) { ApplyOutlineShape(OutlineChunkFor(row.Key, row.Value), shape); continue; }
            (changed ??= new Dictionary<(int, int, int), List<WaveMapCell>>())[row.Key] = new List<WaveMapCell>();
        }
        if (changed != null || connect != null)
        {
            foreach (var cell in active)
            {
                if (cell.kind != WaveCellKind.Platform || Style(cell).color.a <= 0) continue;
                var key = OutlineKey(cell);
                if (changed != null && changed.TryGetValue(key, out var members)) members.Add(cell);
                if (connect != null && connect.TryGetValue(key, out var linked) && !removing.ContainsKey(cell)) linked.Add(cell);
            }
            if (connect != null) foreach (var row in connect) ApplyConnections(row.Key, row.Value);
            if (changed != null) foreach (var row in changed) BuildOutlineChunk(row.Key, row.Value, outlineSums[row.Key], outlineFixedSums[row.Key]);
        }
        if (oneWayBuilt && oneWay == oneWaySignature) return;
        oneWayBuilt = true; oneWaySignature = oneWay;
        BuildOneWayLines();
    }
    // 이 스타일의 Platform 칸이 스타일 조건부 연결 그림(ownVisual을 끈 Prefab의 이어진 그림)으로 그려지는지. Prefab 선택은 Source와 같다.
    private bool StyleConnects(int index)
    {
        var styles = data.cellMap.styles;
        if (styles.Length == 0) return false;
        var style = styles[Mathf.Clamp(index, 0, styles.Length - 1)];
        var own = style != null ? style.prefab : null;
        var view = own != null && own.kind == WaveCellKind.Platform ? own : data.cellMap.platformPrefab;
        return view != null && view.StyleConnects(style);
    }
    // 연결 그림 묶음의 칸마다 같은 묶음 안의 이웃 조합에 맞는 그림을 고른다(RuleTile처럼 놓기만 하면 이어진다).
    // 패널로 움직이는 칸까지 넣은 완성된 모양으로 골라 패널이 맞물릴 때 그림이 바뀌지 않게 하고, 조합이 같은 칸은 그림을 다시 넣지 않는다.
    private void ApplyConnections((int group, int style, int assembly) key, List<WaveMapCell> members)
    {
        connectionBuilt[key] = connectionSums[key];
        connectionCells.Clear();
        foreach (var cell in members) connectionCells.Add(cell.position);
        Func<Vector2Int, bool> connected = connectionCells.Contains;
        foreach (var cell in members) pool[cell].SetConnection(cell.position, connected);
    }
    // 묶음의 외곽선 기록을 새 요약값으로 바꾸고, 쓰고 있던 선을 끈다.
    private OutlineChunk OutlineChunkFor((int group, int style, int assembly) key, ulong signature)
    {
        if (!outlineChunks.TryGetValue(key, out var chunk)) outlineChunks[key] = chunk = new OutlineChunk();
        foreach (var line in chunk.lines) if (line != null) line.enabled = false;
        chunk.lines.Clear();
        chunk.signature = signature;
        return chunk;
    }
    // 기본 지형 덩어리(아래에서 위, 왼쪽에서 오른쪽 순서의 칸)의 윤곽을 따라가 선마다의 점을 만든다.
    private OutlineShape TraceOutlineShape(WaveMapCell[] cells, float inset)
    {
        var lineOwners = new List<WaveMapCell>(); var positions = new List<Vector3[]>();
        int index = 0;
        foreach (var contour in WaveCellContours.Trace(cells.Select(c => c.position), inset, false))
        {
            // 연결된 덩어리에 연속 선을 써 원본 UV·발광 패턴을 보존한다.
            var owner = cells[index++];
            // 변마다 양 끝 점을 넣는다(셀 경계의 점까지 있는 예전과 같은 점 구성이라 선의 무늬 위치가 그대로다).
            // 덩어리 외곽선은 고정된 칸만으로 만들므로 좌표는 칸 좌표에서 그룹 원점만 빼면 된다(움직이는 칸은 자기 테두리를 따로 그린다).
            var origin = owners[owner].origin;
            var points = new Vector3[contour.Length * 2];
            for (int i = 0; i < contour.Length; i++) { points[i * 2] = contour[i] - origin; points[i * 2 + 1] = contour[(i + 1) % contour.Length] - origin; }
            lineOwners.Add(owner); positions.Add(points);
        }
        return new OutlineShape { owners = lineOwners.ToArray(), positions = positions.ToArray() };
    }
    // 기본 지형 덩어리의 외곽선을 칸의 테두리 선(빌려 온 것)에 적용한다.
    private void ApplyOutlineShape(OutlineChunk chunk, OutlineShape shape)
    {
        var rules = WaveRoomRulesSO.Default;
        for (int i = 0; i < shape.owners.Length; i++)
        {
            var owner = shape.owners[i]; var line = pool[owner].edges[0];
            chunk.lines.Add(line);
            line.sharedMaterial = TerrainLine(owner, rules);
            line.widthMultiplier = rules.terrainLineWidth;
            line.sortingOrder = Style(owner).sortingOrder;
            line.transform.SetParent(owners[owner].parent, false);
            line.transform.localPosition = Vector3.zero;
            line.positionCount = shape.positions[i].Length; line.SetPositions(shape.positions[i]); line.loop = true; line.enabled = true;
        }
    }
    private void RememberOutlineShape((int group, int style, int assembly) key, ulong signature, OutlineShape shape)
    {
        if (!outlineShapes.TryGetValue(key, out var shapes)) outlineShapes[key] = shapes = new Dictionary<ulong, OutlineShape>();
        if (shapes.Count >= ShapeCacheLimit && !shapes.ContainsKey(signature)) shapes.Clear();
        shapes[signature] = shape;
    }
    // 한 묶음의 덩어리 외곽선과 이어진 그림을 다시 만든다.
    // signature: 이 묶음의 요약값(다시 만들지 판단). shapeKey: 고정된 칸만의 요약값(모양 캐시의 열쇠).
    private void BuildOutlineChunk((int group, int style, int assembly) key, List<WaveMapCell> members, ulong signature, ulong shapeKey)
    {
        var chunk = OutlineChunkFor(key, signature);
        // 전용 그림 셀은 외곽선과 같은 묶음 안의 이웃에 맞춰 이어진 그림을 고른다(RuleTile처럼 놓기만 하면 이어진다).
        // 패널로 움직이는 칸까지 넣은 완성된 모양으로 골라, 패널이 맞물릴 때 그림이 바뀌지 않게 한다.
        if (pool[members[0]].ownVisual)
        {
            var cellByPosition = new HashSet<Vector2Int>(members.Select(c => c.position));
            foreach (var cell in members) pool[cell].SetConnection(WaveTerrainCellView.ConnectionMask(cell.position, cellByPosition.Contains));
        }
        // 패널로 움직이는 칸은 자기 테두리를 따로 그리므로 덩어리 외곽선에서 뺀다. 남은 덩어리는 그 칸과 맞닿은 면에도 선이 생긴다.
        var cells = members.Where(c => !panels.ContainsKey(c)).OrderBy(c => c.position.y).ThenBy(c => c.position.x).ToArray();
        foreach (var cell in cells) pool[cell].SetOutline(0);
        if (cells.Length == 0) return;
        var rules = WaveRoomRulesSO.Default;
        bool generated = Style(cells[0]).generated;
        if (!generated && rules != null)
        {
            // 기본 지형: 윤곽을 따라간 모양을 기억해 두고(큰 덩어리만) 적용한다.
            var shape = TraceOutlineShape(cells, rules.terrainLineInset);
            // 전용 그림 셀(이웃에 맞춰 그림을 고르는 것)은 기억하지 않는다. 캐시로 건너뛰면 위의 그림 고르기도 건너뛰게 된다.
            if (cells.Length >= ShapeCacheMinimum && !pool[members[0]].ownVisual) RememberOutlineShape(key, shapeKey, shape);
            ApplyOutlineShape(chunk, shape);
            return;
        }
        float inset = generated ? 0 : .025f;
        int rendererIndex = 0;
        foreach (var contour in WaveCellContours.Trace(cells.Select(c => c.position), inset, generated))
        {
            // 연결된 덩어리에 연속 선을 써 원본 UV·발광 패턴을 보존한다. 생성 외형의 선은 칸 아래에 그대로 둔다.
            var owner = cells[rendererIndex++]; var line = pool[owner].edges[0];
            var center = (Vector2)owner.position + Vector2.one * .5f;
            chunk.lines.Add(line);
            line.positionCount = contour.Length; line.SetPositions(contour.Select(p => (Vector3)(p - center)).ToArray()); line.loop = true; line.enabled = true;
        }
    }
    // OneWay 발판의 윗면 선: 같은 높이에서 이어진 칸마다 선 하나. OneWay는 수가 적어 바뀔 때마다 전부 다시 만든다.
    private void BuildOneWayLines()
    {
        foreach (var cell in active)
            if (cell.kind == WaveCellKind.OneWayPlatform && !panels.ContainsKey(cell))
                foreach (var line in pool[cell].edges) line.enabled = line.name != "SurfaceLine";
        foreach(var row in active.Where(c=>c.kind==WaveCellKind.OneWayPlatform).GroupBy(c=>(c.group,c.style,c.position.y,assembly:outlineGroups.TryGetValue(c,out int id)?id:0)))
        {
            var run=new List<WaveMapCell>();
            void Finish()
            {
                if(run.Count==0)return;var owner=run[0];var line=pool[owner].edges.First(l=>l.name=="SurfaceLine");
                line.positionCount=2;line.SetPositions(new[]{new Vector3(-.5f,.5f),new Vector3(run[run.Count-1].position.x-owner.position.x+.5f,.5f)});line.loop=false;line.enabled=true;run.Clear();
            }
            var rowCells=new HashSet<int>(row.Select(c=>c.position.x));
            foreach(var cell in row) pool[cell].SetConnection((rowCells.Contains(cell.position.x-1)?WaveTerrainCellView.Left:0)|(rowCells.Contains(cell.position.x+1)?WaveTerrainCellView.Right:0));
            // 패널로 움직이는 칸은 자기 윗면 선을 따로 그리므로 이어진 선에서 뺀다.
            foreach(var cell in row.Where(c=>!panels.ContainsKey(c)).OrderBy(c=>c.position.x)){if(run.Count>0&&cell.position.x!=run[run.Count-1].position.x+1)Finish();run.Add(cell);}Finish();
        }
    }
    private void Update()
    {
        float delta = Time.deltaTime;
        panelClock += Mathf.Min(delta, Mathf.Max(PanelClockStep, usualFrame * 1.5f));
        usualFrame = Mathf.Lerp(usualFrame, delta, .1f);
    }
    private void LateUpdate()
    {
        UpdateCameraSettlement();
        WatchCameraView();
        UpdateFloorShadeTransition();
        if (!carrying && !IsCameraSettling && !IsTransitioning) transitBackdrop?.Hide();
        UpdatePanels();
        TrackGroupMotion();
        if (groundDirty) RebuildGround();
        foreach (var item in visualAnimations)
        {
            var cell = item.Key; var motion = item.Value;
            if (!generations.TryGetValue(cell, out var token) || token != motion.token) continue;
            float time = Mathf.Clamp(Time.time - motion.start, 0f, motion.duration);
            var view = pool[cell]; view.SetProgress(time / motion.duration, motion.add, time);
            if (animationPivots.TryGetValue(cell, out var pivot))
            {
                Vector2 localPivot = pivot - owners[cell].origin;
                view.transform.localPosition = localPivot + Vector2.Scale(CellCenter(cell) - localPivot, view.transform.localScale);
            }
        }
    }
    private IEnumerator WaitPanels(float length)
    {
        float end = panelClock + length;
        while (panelClock < end) yield return null;
    }

    // 기계팔 패널로 움직이는 칸: 실제로 보이는 지형 칸이다. 생성 외형 발판과 OneWay 발판은 공통 규칙에서 끌 수 있다(끄면 Prefab의 등장·소멸 곡선을 쓴다).
    private bool IsPanel(WaveMapCell cell)
    {
        var style = Style(cell);
        if (cell.kind == WaveCellKind.Platform && style.color.a <= 0) return false;
        if (cell.kind == WaveCellKind.Platform && !style.generated) return true;
        var rules = WaveRoomRulesSO.Default;
        return rules == null || rules.panelGeneratedTerrain;
    }
    // 묶음 중심(확대 중심)의 방 좌표. 묶음으로 생성한 칸은 이 점에서 가까운 순서로 끼우고 뺀다.
    private Vector2 RoomPivot(WaveMapCell cell, Vector2 pivot)
    {
        var owner = owners[cell];
        return owner.group == 0 ? pivot : (Vector2)transform.InverseTransformPoint(owner.parent.TransformPoint(pivot - owner.origin));
    }
    // 칸 중심의 방(이 Transform) 좌표. 그룹에 속한 칸은 그룹 Transform의 지금 위치를 따른다.
    // 그룹에 속하지 않은 칸의 채널은 이 Transform 바로 아래에 원점 그대로 놓이므로 변환 없이 구한다(수천 칸을 훑을 때의 비용).
    private Vector2 RoomPoint(WaveMapCell cell)
    {
        var owner = owners[cell];
        return owner.group == 0 ? CellCenter(cell) : (Vector2)transform.InverseTransformPoint(owner.parent.TransformPoint(CellCenter(cell)));
    }
    // 지금 화면에 보이는 범위(방 좌표). 카메라가 없으면 전부 보이는 것으로 본다.
    private Rect VisibleArea(float margin)
    {
        if (viewCamera == null) viewCamera = Camera.main;
        if (viewCamera == null || !viewCamera.orthographic) return new Rect(-100000, -100000, 200000, 200000);
        Vector2 center = transform.InverseTransformPoint(viewCamera.transform.position);
        var right = transform.InverseTransformVector(viewCamera.transform.right * viewCamera.orthographicSize * viewCamera.aspect);
        var up = transform.InverseTransformVector(viewCamera.transform.up * viewCamera.orthographicSize);
        var half = new Vector2(Mathf.Abs(right.x) + Mathf.Abs(up.x) + margin, Mathf.Abs(right.y) + Mathf.Abs(up.y) + margin);
        return new Rect(center - half, half * 2);
    }
    // 방 좌표 칸마다 보이는 Platform이 몇 장 겹쳐 있는지. 살펴볼 칸(around)이 놓인 범위 안만 센다.
    private Dictionary<Vector2Int, int> Occupancy(IReadOnlyList<WaveMapCell> around)
    {
        var map = new Dictionary<Vector2Int, int>();
        if (around.Count == 0) return map;
        Vector2 min = RoomPoint(around[0]), max = min;
        for (int i = 1; i < around.Count; i++) { Vector2 point = RoomPoint(around[i]); min = Vector2.Min(min, point); max = Vector2.Max(max, point); }
        min -= Vector2.one; max += Vector2.one;
        foreach (var cell in active)
        {
            if (cell.kind != WaveCellKind.Platform || Style(cell).color.a <= 0) continue;
            // 그룹에 속하지 않은 칸은 칸 좌표가 곧 방 좌표다(RoomPoint의 조회를 거치지 않는다).
            Vector2 point = cell.group == 0 ? (Vector2)cell.position + Vector2.one * .5f : RoomPoint(cell);
            if (point.x < min.x || point.x > max.x || point.y < min.y || point.y > max.y) continue;
            var key = Vector2Int.FloorToInt(point);
            map[key] = map.TryGetValue(key, out int count) ? count + 1 : 1;
        }
        return map;
    }
    // 패널이 퍼져 나가는 기준점: Player가 있는 자리(없으면 화면 가운데).
    private Vector2 PanelFocus()
    {
        var player = GameManager.Instance != null ? GameManager.Instance.Player : null;
        if (player != null) return transform.InverseTransformPoint(player.transform.position);
        return VisibleArea(0).center;
    }
    // 패널 묶음의 전체 길이: 패널 한 장의 시간에, 화면 안에서 바뀌는 범위에 비례한 시차를 더한다. 화면 안에 없으면 0이다(기다리지 않는다).
    private float PanelDuration(IReadOnlyList<WaveMapCell> cells)
    {
        Rect view = VisibleArea(3f);
        Vector2 focus = PanelFocus();
        float near = float.MaxValue, far = float.MinValue;
        foreach (var cell in cells)
        {
            if (!IsPanel(cell)) continue;
            Vector2 point = RoomPoint(cell);
            if (!view.Contains(point)) continue;
            float distance = Vector2.Distance(point, focus);
            near = Mathf.Min(near, distance); far = Mathf.Max(far, distance);
        }
        if (far < near) return 0f;
        return WaveTerrainPanelMotion.SingleDuration + (far - near > .01f ? Mathf.Clamp((far - near) * .045f, .15f, .8f) : 0f);
    }
    // 패널 연출을 예약한다. 화면에 보이는 칸은 기준점에서 가까운 순서로 시차를 두고, 안 보이는 칸은 바로 시작한다.
    // single: 패널 한 장의 시간. 나머지(duration - single)가 시차로 쓰인다.
    // pivotOrigins: 켜면 칸마다 자기 묶음의 확대 중심을 시차의 기준으로 삼는다(여러 묶음을 한꺼번에 예약해도 묶음마다 중심에서 번진다). 끄면 Player가 있는 자리가 기준이다.
    private void SchedulePanels(IReadOnlyList<WaveMapCell> cells, bool install, float duration, float single, bool pivotOrigins = false, bool driveSound = true)
    {
        if (cells.Count == 0) return;
        var rules = WaveRoomRulesSO.Default;
        Rect view = VisibleArea(3f);
        Vector2 focus = PanelFocus();
        var distances = new float[cells.Count];
        float near = float.MaxValue, far = float.MinValue;
        Vector2 sum = Vector2.zero; int shownCount = 0;
        // 묶음 중심 기준일 때는 거리 범위를 중심(묶음)마다 따로 잡는다. 크기가 다른 묶음을 한꺼번에 예약해도
        // 묶음마다 자기 중심에서 가장자리까지 같은 시간에 번진다(묶음을 하나씩 예약하던 때와 같은 모습).
        var origins = pivotOrigins ? new Vector2[cells.Count] : null;
        var ranges = pivotOrigins ? new Dictionary<Vector2, Vector2>() : null;
        for (int i = 0; i < cells.Count; i++)
        {
            Vector2 point = RoomPoint(cells[i]);
            distances[i] = -1;
            if (!view.Contains(point)) continue;
            Vector2 origin = pivotOrigins && animationPivots.TryGetValue(cells[i], out var pivot) ? RoomPivot(cells[i], pivot) : focus;
            distances[i] = Vector2.Distance(point, origin);
            near = Mathf.Min(near, distances[i]); far = Mathf.Max(far, distances[i]);
            sum += point; shownCount++;
            if (ranges == null) continue;
            origins[i] = origin;
            ranges[origin] = ranges.TryGetValue(origin, out var range)
                ? new Vector2(Mathf.Min(range.x, distances[i]), Mathf.Max(range.y, distances[i])) : new Vector2(distances[i], distances[i]);
        }
        single = Mathf.Clamp(single, 0f, duration);
        float stagger = Mathf.Max(0f, duration - single);
        float span = far - near;
        float now = panelClock;
        // 선 재질을 따로 정한 기본 지형의 섬광 색. 같은 재질이 이어지는 동안은 재질에서 다시 읽지 않는다.
        Material ownLine = null; Color ownFlash = default;
        for (int i = 0; i < cells.Count; i++)
        {
            var cell = cells[i];
            uint seed = WaveTerrainPanelMotion.Seed(cell.position, cell.group);
            bool shown = distances[i] >= 0;
            float low = near, width = span;
            if (shown && ranges != null) { var range = ranges[origins[i]]; low = range.x; width = range.y - range.x; }
            // 가까운 칸부터 물결처럼 번지되, 같은 거리의 칸이 한꺼번에 움직이지 않게 조금씩 어긋낸다.
            float delay = shown && width > .01f ? stagger * (.88f * (distances[i] - low) / width + .12f * WaveTerrainPanelMotion.Unit(seed, 5)) : 0f;
            var view2 = pool[cell];
            // 얇은 판(OneWay)은 수납구도 얇으므로 덜 벗어나고 덜 기운다.
            bool thin = cell.kind == WaveCellKind.OneWayPlatform;
            var style = Style(cell);
            Color flash = thin || style.generated ? WaveTerrainPanelRig.GeneratedFlash : WaveTerrainPanelRig.TerrainFlash;
            // 스타일 또는 셀 Prefab이 선 재질을 정했으면 섬광도 그 선의 발광색을 따른다(생성 외형·OneWay 포함 — 훈련 테마가 주황 섬광을 흑백 등으로 바꾼다).
            // 공장형 기본 지형·기본 외형 OneWay(PlatformOneWayCell)는 셀 Prefab의 스틸 화이트 선에서 유도한다.
            // 둘 다 없는 기본 지형(테마 없는 다른 Tile — TutorialWave 청록·FinalWave 투명 칸)은 실제로 그려지는 공통 규칙 선(녹색)에서 유도해 예전 초록 섬광과 같게 둔다.
            // 생성 외형·OneWay는 위의 주황 그대로다.
            var lineSource = style.lineMaterial != null ? style.lineMaterial : view2.LineMaterialFor(style);
            if (lineSource == null && !thin && !style.generated && rules != null) lineSource = rules.terrainLineMaterial;
            if (lineSource != null)
            {
                if (lineSource != ownLine) { ownLine = lineSource; ownFlash = WaveTerrainPanelRig.FlashFrom(LineColor(ownLine)); }
                flash = ownFlash;
            }
            panels[cell] = new PanelMotion
            {
                start = now + delay, length = single, install = install, seed = seed, shown = shown,
                pivot = view2.PanelPivot, half = view2.PanelHalf, reach = thin ? new Vector2(1f, .4f) : Vector2.one, tilt = thin ? .5f : 1f,
                flash = flash,
            };
            view2.ShowPanelOutline(TerrainLine(cell, rules), rules != null ? rules.terrainLineInset : .025f,
                rules != null ? rules.terrainLineWidth : .05f, style.sortingOrder);
            if (install) view2.SetVisible(false);
        }
        if (driveSound && shownCount > 0 && rules != null && FeedbackPlayer.Instance != null)
            FeedbackPlayer.Instance.Play(rules.panelDriveFeedback, transform.TransformPoint(sum / shownCount));
    }
    // 패널 연출을 끝내고 칸을 제자리 모습으로 되돌린다.
    private void SettlePanel(WaveMapCell cell)
    {
        panels.Remove(cell);
        var view = pool[cell];
        view.HidePanelOutline();
        view.SetAmount(1);
        view.transform.localPosition = CellCenter(cell);
    }
    private void ClearPanels()
    {
        foreach (var cell in panels.Keys.ToArray()) SettlePanel(cell);
        seams.Clear();
        if (rig != null && rigFilled) { rig.Clear(); rigFilled = false; }
    }
    // 방금 끼운 패널이 같은 덩어리의 이웃과 맞닿은 변(이음매)을 기록한다. 덩어리 외곽선으로 바뀐 뒤 잠깐 남았다가 사라진다.
    private void AddSeams(IReadOnlyList<WaveMapCell> cells)
    {
        if (cells.Count == 0) return;
        Rect view = VisibleArea(1f);
        var toRig = rig.transform.worldToLocalMatrix;
        var rules = WaveRoomRulesSO.Default;
        foreach (var cell in cells)
        {
            // OneWay는 윗면 선 하나뿐이라 이음매가 없다.
            if (cell.kind != WaveCellKind.Platform || !view.Contains(RoomPoint(cell))) continue;
            bool generated = Style(cell).generated;
            int assembly = generated && outlineGroups.TryGetValue(cell, out int id) ? id : 0;
            // 같은 덩어리 외곽선으로 합쳐지는 이웃과 맞닿은 변만 이음매다(생성 외형은 같은 묶음끼리만 합쳐진다).
            bool Joined(Vector2Int step)
            {
                var next = cell; next.position += step;
                return active.Contains(next) && (!generated || (outlineGroups.TryGetValue(next, out int other) ? other : 0) == assembly);
            }
            int mask = (Joined(Vector2Int.up) ? 1 : 0) | (Joined(Vector2Int.right) ? 2 : 0) | (Joined(Vector2Int.down) ? 4 : 0) | (Joined(Vector2Int.left) ? 8 : 0);
            if (mask == 0) continue;
            var line = generated && pool[cell].edges.Length > 0 ? pool[cell].edges[0].sharedMaterial : TerrainLine(cell, rules);
            seams.Add(new Seam
            {
                cell = toRig * owners[cell].parent.localToWorldMatrix * Matrix4x4.Translate(CellCenter(cell)), mask = mask, start = panelClock,
                color = LineColor(line), inset = generated ? 0f : rules != null ? rules.terrainLineInset : .025f,
                width = generated ? pool[cell].outlineWidth : rules != null ? rules.terrainLineWidth : .05f,
            });
        }
    }
    // 외곽선 재질과 같은 발광색(재질의 발광색 × 세기).
    private static Color LineColor(Material material)
    {
        if (material == null || !material.HasProperty("_EmissionColor")) return new Color(.88f, 4.5f, .88f, 1f);
        var color = material.GetColor("_EmissionColor") * (material.HasProperty("_Intensity") ? material.GetFloat("_Intensity") : 1f);
        color.a = 1f;
        return color;
    }
    // 움직이는 패널의 자세를 이 프레임의 시간으로 정하고, 화면 안 패널의 수납구·팔·섬광을 한 Mesh로 그린다.
    private void UpdatePanels()
    {
        if (panels.Count == 0 && seams.Count == 0)
        {
            if (rigFilled) { rig.Clear(); rigFilled = false; }
            return;
        }
        var rules = WaveRoomRulesSO.Default;
        var toRig = rig.transform.worldToLocalMatrix;
        float now = panelClock;
        rig.Begin();
        foreach (var row in panels)
        {
            var cell = row.Key; var motion = row.Value; var view = pool[cell];
            Vector3 center = CellCenter(cell);
            float t = (now - motion.start) / Mathf.Max(.0001f, motion.length);
            if (t <= 0f)
            {
                // 차례가 오기 전: 끼울 칸은 아직 없고, 뺄 칸은 제자리에서 테두리(이음매)만 드러난다.
                if (motion.install) view.SetVisible(false);
                else { view.SetPanelPose(center, 0, 1, 1); view.SetPanelOutline(1); }
                continue;
            }
            if (t >= 1f)
            {
                // 차례가 끝난 뒤: 끼운 칸은 제자리에 테두리를 두고, 뺀 칸은 숨긴다. 묶음 전체가 끝나면 덩어리 외곽선으로 바뀐다.
                if (motion.install) { view.SetPanelPose(center, 0, 1, 1); view.SetPanelOutline(1); }
                else view.SetVisible(false);
                continue;
            }
            var pose = WaveTerrainPanelMotion.Evaluate(t, motion.install, motion.seed);
            pose.offset = Vector2.Scale(pose.offset, motion.reach);
            pose.angle *= motion.tilt;
            // 패널 그림의 중심을 축으로 기울이고 키운다(OneWay의 판은 칸 중심이 아니라 위쪽에 있다).
            Vector3 pivot = motion.pivot;
            Vector3 turned = Quaternion.Euler(0f, 0f, pose.angle) * (pivot * pose.scale);
            // 움직이는 동안은 고정된 이웃 칸보다 앞에 그린다(들린 패널이 이웃을 살짝 덮는다).
            view.SetPanelPose(center + pivot - turned + (Vector3)pose.offset + Vector3.back * .02f, pose.angle, pose.scale, pose.brightness);
            view.SetPanelOutline(pose.outline);
            if (!motion.shown) continue;
            rig.Add(toRig * owners[cell].parent.localToWorldMatrix * Matrix4x4.Translate(center + pivot), pose, motion.seed, motion.half, motion.flash);
            if (motion.sounded || t < (motion.install ? WaveTerrainPanelMotion.LockTime : WaveTerrainPanelMotion.UnlockTime)) continue;
            motion.sounded = true;
            if (rules != null && FeedbackPlayer.Instance != null)
                FeedbackPlayer.Instance.Play(motion.install ? rules.panelLockFeedback : rules.panelReleaseFeedback, owners[cell].parent.TransformPoint(center + pivot));
        }
        if (seams.Count > 0)
        {
            for (int i = seams.Count - 1; i >= 0; i--)
            {
                var seam = seams[i];
                float fade = 1f - (now - seam.start) / SeamFade;
                if (fade <= 0f) { seams.RemoveAt(i); continue; }
                // 선이 가늘어지며 꺼진다(가산 혼합이라 색만 줄인다).
                var color = seam.color * (fade * fade);
                color.a = 1f;
                rig.AddSeam(seam.cell, seam.mask, color, seam.inset, seam.width * Mathf.Lerp(.35f, 1f, fade));
            }
        }
        rig.End();
        rigFilled = true;
    }
    // 코스가 그룹 Transform(천장·게이트·벽)을 옮기면 움직임이 멈춘 프레임에 연결 공간을 다시 구한다.
    // 지형 초기화와 코스 초기화는 같은 이벤트를 듣기 때문에 순서와 관계없이 마지막 위치를 따라간다.
    private void TrackGroupMotion()
    {
        if (!automaticRoomSpace) return;
        bool moved = false;
        for (int i = 0; i < groupAnchors.Length; i++)
        {
            if (groupAnchors[i] == null) continue;
            var position = groupAnchors[i].localPosition;
            if (position == groupPositions[i]) continue;
            groupPositions[i] = position; moved = true;
        }
        if (moved) solidsDirty = true;
        if (moved) { roomSpaceDirty = true; return; }
        if (!roomSpaceDirty) return;
        // 조각들이 시차를 두고 움직이는 동안에는 중간 모양으로 공간을 바꾸지 않는다.
        foreach (var stage in courseStages) if (stage != null && stage.IsMoving) return;
        roomSpaceDirty = false;
        RefreshRoomSpace(roomSpaceReset);
    }
    private Channel GetChannel(WaveMapCell cell)
    {
        var key = (cell.group, cell.kind == WaveCellKind.OneWayPlatform ? cell.position.y : int.MinValue, cell.kind, cell.style);
        if (channels.TryGetValue(key, out var cached)) return cached;
        Transform anchor = staticRoot;
        Vector2 origin = Vector2.zero;
        if (cell.group > 0 && cell.group <= data.cellMap.groups.Length)
        {
            var binding = data.cellMap.groups[cell.group - 1];
            anchor = groupAnchors[cell.group - 1]; origin = binding.origin;
        }
        var node = new GameObject($"{cell.kind}_{cell.group}_{key.Item2}");
        node.transform.SetParent(anchor, false);
        node.layer = cell.kind == WaveCellKind.OneWayPlatform ? LayerMask.NameToLayer("TransparentPlatform") : Style(cell).layer;
        GameObject physicsRoot = node;
        var body = physicsRoot.GetComponent<Rigidbody2D>();
        if (body == null) { body = physicsRoot.AddComponent<Rigidbody2D>(); body.bodyType = cell.group > 0 ? RigidbodyType2D.Kinematic : RigidbodyType2D.Static; }
        var composite = physicsRoot.GetComponent<CompositeCollider2D>();
        if (composite == null) composite = physicsRoot.AddComponent<CompositeCollider2D>();
        composite.geometryType = CompositeCollider2D.GeometryType.Polygons;
        var settings = Source(cell).GetComponent<CompositeCollider2D>();
        composite.generationType = settings.generationType;
        composite.vertexDistance = settings.vertexDistance; composite.offsetDistance = settings.offsetDistance; composite.edgeRadius = settings.edgeRadius;
        if (cell.kind == WaveCellKind.OneWayPlatform)
        {
            node.AddComponent<OneWayPlatform>(); node.GetComponent<BoxCollider2D>().enabled = false;
        }
        node.AddComponent<Grid>();
        var mapNode = new GameObject("CollisionCells"); mapNode.layer = node.layer; mapNode.transform.SetParent(node.transform, false);
        if (cell.kind == WaveCellKind.OneWayPlatform)
        {
            mapNode.transform.localPosition = new Vector3(0, cell.position.y - origin.y + .8f);
            mapNode.transform.localScale = new Vector3(1, .2f, 1);
        }
        var map = mapNode.AddComponent<Tilemap>();
        var collider = mapNode.AddComponent<TilemapCollider2D>(); collider.compositeOperation = Collider2D.CompositeOperation.Merge;
        var channel = new Channel { group = cell.group, origin = origin, parent = node.transform, map = map, collider = collider, composite = composite };
        channels.Add(key, channel); return channel;
    }
    private void Preload(WaveMapCell cell)
    {
        if (pool.ContainsKey(cell)) return;
        var owner = GetChannel(cell);
        var view = Source(cell).CreateVisual(owner.parent);
        view.ApplyStyle(Style(cell));
        view.name = $"{cell.kind}_{cell.position.x}_{cell.position.y}";
        view.transform.localPosition = (Vector2)cell.position - owner.origin + Vector2.one * .5f;
        view.gameObject.SetActive(false); pool.Add(cell, view); owners.Add(cell, owner);
        if (cell.style > maxStyle) maxStyle = cell.style;
    }
    private void Collision(WaveMapCell cell, bool enabled)
    {
        // 이미 같은 상태면 Tile을 다시 쓰지 않는다. 같은 Tile을 다시 써도 충돌 형상을 처음부터 다시 만든다.
        if (enabled ? !solidCells.Add(cell) : !solidCells.Remove(cell)) return;
        var owner = owners[cell];
        var point = Vector2Int.RoundToInt((Vector2)cell.position - owner.origin);
        if (cell.kind == WaveCellKind.OneWayPlatform) point.y = 0;
        var coordinate = (Vector3Int)point;
        // 전용 Prefab이 충돌 Tile을 정하면(시범 생성 발판: 셀 경계와 같은 Grid 충돌) 그것을 쓴다.
        var platformTile = Source(cell).collisionTile != null ? Source(cell).collisionTile : Style(cell).tile;
        owner.map.SetTile(coordinate, enabled ? cell.kind == WaveCellKind.Platform ? platformTile : oneWayTile : null);
        if (enabled && cell.kind == WaveCellKind.Platform)
        {
            owner.map.SetTileFlags(coordinate, TileFlags.None);
            owner.map.SetTransformMatrix(coordinate, Style(cell).transform);
        }
    }
    private void Rebuild(bool resetting = false)
    {
        RebuildTerrain();
        RefreshRoomSpace(resetting);
    }
    // 외곽선과 충돌 형상만 다시 만든다(연결 공간은 그대로 둔다).
    private void RebuildTerrain()
    {
        RefreshOutlines();
        ProcessCollision();
    }
    // 바뀐 충돌 Tile을 지금 물리에 반영한다.
    private void ProcessCollision()
    {
        // 이 지형이 만들지 않은 Composite는 물리에서 뺀다. 원본 Tilemap의 것은 Configure에서 지웠으므로(파괴는 그 프레임 끝)
        // 처음 몇 번과, 커스텀 예약 Prefab이 놓여 있는 동안에만 전체를 훑는다.
        if (legacyCompositeChecks > 0 || customObjects.Count > 0)
        {
            if (legacyCompositeChecks > 0) legacyCompositeChecks--;
            var owned = new HashSet<CompositeCollider2D>(channels.Values.Select(c => c.composite));
            foreach (var old in GetComponentsInChildren<CompositeCollider2D>(true))
                if (!owned.Contains(old) && old.attachedRigidbody != null) old.attachedRigidbody.simulated = false;
        }
        foreach (var channel in channels.Values) if (channel.collider != null && channel.collider.isActiveAndEnabled) channel.collider.ProcessTilemapChanges();
        foreach (var composite in channels.Values.Select(c => c.composite).Distinct())
            if (composite != null && composite.gameObject.activeInHierarchy && composite.generationType == CompositeCollider2D.GenerationType.Manual) composite.GenerateGeometry();
    }
    private void OnEnable() { if (IsPreloaded) Rebuild(); }
    private void Start() { if (IsPreloaded) Rebuild(); }
    // 방을 떠나면 진행 중이던 패널 연출을 제자리 모습으로 마친다(코루틴은 비활성화와 함께 멈춘다).
    private void OnDisable()
    {
        CancelCameraSettlement(true);
        transitBackdrop?.Hide();
        if (IsPreloaded) ClearPanels();
    }

    internal void ResetForArrival()
    {
        if (IsPreloaded && !roomSpaceReset) ResetMap();
    }

    private void ResetMap()
    {
        CancelCameraSettlement(true);
        transitBackdrop?.Hide();
        roomSpaceReset = true;
        ResetFloorShadeTransition();
        shownRoomPoint = null;
        StopAllCoroutines(); ClearPanels(); ClearGround(); visualAnimations.Clear(); ClearCustom(); temporary.Clear(); eventAdded.Clear(); persistent.Clear(); outlineGroups.Clear(); animationPivots.Clear(); nextOutlineGroup = 0; expiry.Clear(); generations.Clear(); removing.Clear(); IsTransitioning = false;
        ApplyBackground(0);
        roomSolids = null;
        ConnectedBounds = null;
        cameraSpace = null;
        CameraRoomBounds = null;
        CameraFrameCells = null;
        cameraFrameDungeon = false;
        floorShade?.Clear();
        backdropBounds = null;
        ApplyRoomPresentation(WaveRoomState.LayoutAt(data, 0));
        var basis = InitialFor(data.cellMap.cells);
        initial = basis.cells; ApplyInitialPivots(basis);
        // 기본 맵에 없는 칸만 끄고, 빠져 있는 칸만 켠다. 이미 제자리에 켜져 있는 칸(대부분)은 건드리지 않는다.
        foreach (var cell in active.ToArray())
            if (!initial.Contains(cell)) { pool[cell].gameObject.SetActive(false); Collision(cell, false); active.Remove(cell); }
        foreach (var cell in data.cellMap.cells)
        {
            bool added = active.Add(cell);
            if (!added && !unsettled.Contains(cell)) continue;
            Preload(cell);
            if (added) pool[cell].gameObject.SetActive(true);
            pool[cell].SetAmount(1); pool[cell].transform.localPosition = CellCenter(cell); Collision(cell, true);
        }
        unsettled.Clear();
        solidsDirty = true;
        Rebuild(true);
        // 다음 Wave 준비 전까지 코스가 지형을 되돌려도 첫 Wave 시작점 기준으로 공간을 고른다.
        roomSpaceReset = true;
    }

    /// <summary>
    /// 던전 방 이동: 켜진 지형을 cells로 패널 연출 없이 즉시 바꾼다(관 통과 연출이 화면을 가린 동안 부른다).
    /// ResetMap과 같은 차분 적용(빠진 칸만 끄고 없는 칸만 켠다)이며, 진행 중이던 패널·시간 묶음·분쇄 상태는 제자리로 마친다.
    /// 카메라·배경 범위는 roomPoint(방 좌표, 보통 도착 출입구 안쪽)에서 찾은 연결 공간에 정착 없이 바로 맞춘다.
    /// Player가 아직 옛 자리에 있어도 새 방 공간을 고르고, Player가 그 공간에 들어선 뒤부터는 평소처럼 Player 위치를 따른다.
    /// </summary>
    public void ShowRoom(WaveMapCell[] cells, Vector2 roomPoint)
    {
        if (!IsPreloaded || cells == null) return;
        ResetFloorShadeTransition();
        CancelCameraSettlement(true);
        transitBackdrop?.Hide();
        StopAllCoroutines(); ClearPanels(); ClearGround(); visualAnimations.Clear(); ClearCustom(); temporary.Clear(); eventAdded.Clear(); persistent.Clear(); outlineGroups.Clear(); animationPivots.Clear(); nextOutlineGroup = 0; expiry.Clear(); generations.Clear(); removing.Clear(); IsTransitioning = false;
        var basis = InitialFor(cells);
        initial = basis.cells; ApplyInitialPivots(basis);
        foreach (var cell in active.ToArray())
            if (!initial.Contains(cell)) { pool[cell].gameObject.SetActive(false); Collision(cell, false); active.Remove(cell); }
        foreach (var cell in cells)
        {
            bool added = active.Add(cell);
            if (!added && !unsettled.Contains(cell)) continue;
            Preload(cell);
            if (added) pool[cell].gameObject.SetActive(true);
            pool[cell].SetAmount(1); pool[cell].transform.localPosition = CellCenter(cell); Collision(cell, true);
        }
        unsettled.Clear();
        solidsDirty = true;
        roomSpaceDirty = false;
        shownRoomPoint = roomPoint;
        forceRoomSpace = true;
        RebuildTerrain();
        RefreshRoomSpace(immediateCamera: true);
    }
    /// <summary>앞으로 ShowRoom으로 켤 칸을 미리 만들어 둔다(Configure 뒤, 입장 로딩 전에 부른다). 이미 만든 칸은 건너뛴다.</summary>
    public void RegisterCells(IEnumerable<WaveMapCell> cells)
    {
        foreach (var _ in RegisterCellsInSteps(cells, false)) { }
    }

    internal IEnumerable<object> RegisterCellsInSteps(IEnumerable<WaveMapCell> cells, bool spreadOverFrames)
    {
        if (!IsPreloaded || cells == null) yield break;
        foreach (var step in PreloadCells(new HashSet<WaveMapCell>(cells), spreadOverFrames)) yield return step;
    }

    private IEnumerable<object> PreloadCells(IEnumerable<WaveMapCell> cells, bool spreadOverFrames)
    {
        double sliceStart = Time.realtimeSinceStartupAsDouble;
        foreach (var cell in cells.OrderBy(c => c.group).ThenBy(c => c.position.y).ThenBy(c => c.position.x))
        {
            Preload(cell);
            if (!spreadOverFrames || Time.realtimeSinceStartupAsDouble - sliceStart < WarmFrameBudget) continue;
            yield return null;
            sliceStart = Time.realtimeSinceStartupAsDouble;
        }
    }
    /// <summary>입장 로딩(Warm)이 반복 배경 모듈을 미리 만들 공간(방 좌표)을 더한다. Warm 전에 부른다.</summary>
    public void AddPredictedSpaces(IEnumerable<Rect> spaces)
    {
        if (spaces == null) return;
        foreach (var space in spaces) if (!predictedSpaces.Contains(space)) predictedSpaces.Add(space);
    }
    /// <summary>입장 로딩(Warm)이 미리 합쳐 둘 정적 벽면 방 키트 요청을 더한다(던전 — DungeonManager.PredictRoomKits).</summary>
    public void AddPredictedRoomKits(IEnumerable<DungeonRoomBackdropRequest> requests)
    {
        if (requests == null) return;
        foreach (var request in requests) if (request.kitPrefab != null && !predictedRoomKits.Contains(request)) predictedRoomKits.Add(request);
    }

    // 문 전환으로 화면이 가려진 동안 새 지형과 배경을 한 번에 준비한다.
    internal void PrepareCoveredRoom(int index)
    {
        roomSpaceReset = false;
        ApplyBackground(index);
        var layout = WaveRoomState.LayoutAt(data, index);
        if (waves.SpawnRoot != null) waves.SpawnRoot.position = transform.TransformPoint(layout.spawnOffset);
        ApplyRoomPresentation(layout);
        ShowRoom(WaveCellState.Initial(data, index), WaveRoomState.PlayerStartAt(data, index));
    }

    public IEnumerator Prepare(int index, Vector2? arrivalPoint = null)
    {
        roomSpaceReset = false;
        shownRoomPoint = arrivalPoint;
        ApplyBackground(index);
        var next = InitialFor(WaveCellState.Initial(data, index));
        if (index > 0 && (!initial.SetEquals(next.cells) || temporary.Count > 0 || eventAdded.Count > 0))
            BeginFloorShadeTransition(index);
        // EndEvents가 외곽선·충돌·연결 공간까지 다시 맞춘다.
        EndEvents();
        initial = next.cells; ApplyInitialPivots(next);
        // 새 초기맵이 소유한 셀에는 이전 임시 생성의 수명을 넘기지 않는다.
        var initialKeys = next.keys;
        if (expiry.Count > 0) foreach (var cell in expiry.Keys.Where(c => initialKeys.Contains((c.position, c.group))).ToArray()) expiry.Remove(cell);
        if (persistent.Count > 0) persistent.RemoveWhere(c => initialKeys.Contains((c.position, c.group)));
        var desired = initial;
        if (persistent.Count > 0) { desired = new HashSet<WaveMapCell>(initial); desired.UnionWith(persistent); }
        var remove = active.Where(c => !desired.Contains(c)).ToArray();
        var add = desired.Where(c => !active.Contains(c)).ToArray();
        IsTransitioning = true;
        // 벽이 빠지기 전에, 바뀐 뒤의 연결 공간까지 배경·통창을 미리 넓혀 둔다. 패널이 빠진 자리 뒤로 배경이 바로 보인다.
        if (remove.Length > 0) ExpandBackdropFor(Solids(desired), WaveRoomState.PlayerStartAt(data, index));
        // 확장 바닥을 먼저 완성한다. 새 경로가 생기기 전에 기존 바닥을 제거하지 않는다.
        // 일반 지형은 칸마다 기계팔 패널로 끼우고 빼므로, 화면 안에서 바뀌는 범위만큼 시차가 붙는다(길이 -1 = 자동).
        // 정리·끼우기·빼기의 준비 작업(외곽선·충돌 다시 만들기)이 한 프레임에 몰리지 않게 한 프레임씩 띄운다.
        if (add.Length > 0) { yield return null; yield return Animate(add, true, -1); }
        if (remove.Length > 0) { yield return null; yield return Animate(remove, false, -1); }
        var layout = WaveRoomState.LayoutAt(data, index);
        if (waves.SpawnRoot != null) waves.SpawnRoot.position = transform.TransformPoint(layout.spawnOffset);
        ApplyRoomPresentation(layout);
        // 끼우기·빼기가 LateUpdate로 미뤄 둔 연결 공간 갱신을 여기서 먼저 한다. 아래 판단이 바뀐 뒤의 공간을 봐야 한다(전환 중이라 배경은 아직 줄지 않는다).
        if (roomSpaceDirty && (add.Length > 0 || remove.Length > 0)) { roomSpaceDirty = false; RefreshRoomSpace(); }
        // 전환 동안 넓혀 두었던 배경·통창을 바뀐 뒤의 공간에 맞춘다. 줄일 것이 있으면 지형을 다시 만든 프레임과 겹치지 않게 한 프레임 띄운다.
        if (automaticRoomSpace && backdropBounds.HasValue && ConnectedBounds.HasValue && backdropBounds.Value != ConnectedBounds.Value) yield return null;
        IsTransitioning = false;
        RefreshRoomSpace();
    }
    public void RefreshPlayerSpace() => RefreshRoomSpace();
    /// <summary>
    /// 크레인이 Player를 from에서 to(방 좌표)로 옮기기 시작한다. 끝낼 때까지 카메라와 배경이 출발한 공간, 도착할 공간, 그 사이 경로를 모두 담는다.
    /// 지형이 바뀌어 두 공간이 나뉘거나 이어져도 옮겨지는 Player가 화면에서 벗어나지 않는다. EndCarry로 끝낸다.
    /// </summary>
    public void BeginCarry(Vector2 from, Vector2 to, float lift)
    {
        CancelCameraSettlement(true);
        carrying = true; carryFrom = from; carryTo = to; carryLift = Mathf.Max(0f, lift);
        BeginFloorShadeTransition(waves.currentWaveIndex);
        PrepareTransitBackdrop(from, to);
        if (carryFollow == null && roomConfiner != null && roomConfiner.TryGetComponent(out carryFollow))
        {
            carryFollowDamping = carryFollow.TrackerSettings.PositionDamping;
            var damping = carryFollowDamping;
            damping.x = Mathf.Min(damping.x, CarryCameraDamping); damping.y = Mathf.Min(damping.y, CarryCameraDamping);
            carryFollow.TrackerSettings.PositionDamping = damping;
        }
        forceRoomSpace = true;
        RefreshRoomSpace();
    }
    private void PrepareTransitBackdrop(Vector2 from, Vector2 to)
    {
        transitBackdrop?.Hide();
        int index = waves.currentWaveIndex;
        if (index <= 0) return;
        Rect leaving = WaveRoomState.LayoutAt(data, index - 1).bounds;
        Rect arriving = WaveRoomState.LayoutAt(data, index).bounds;
        if (!leaving.Contains(from) || !arriving.Contains(to) || !WaveTransitBackdrop.Separated(leaving, arriving))
        {
            // 명시 범위보다 셀이 결정하는 실내를 쓸 때에는 실제 연결 공간 두 곳을 비교한다.
            if (!automaticRoomSpace || !ConnectedBounds.HasValue || !ConnectedBounds.Value.Contains(from)) return;
            leaving = ConnectedBounds.Value;
            var next = WaveCellState.Initial(data, index);
            var cells = new HashSet<Vector2Int>(next.Where(cell => cell.kind == WaveCellKind.Platform
                && (cell.group == 0 || owners.ContainsKey(cell))).Select(RoomCell));
            if (!WaveCellRoomSpace.TryGetBounds(cells, to, out arriving) || !WaveTransitBackdrop.Separated(leaving, arriving)) return;
        }
        var material = WaveRoomRulesSO.Default != null ? WaveRoomRulesSO.Default.panelRigMaterial : null;
        if (material == null) return;
        transitBackdrop ??= new WaveTransitBackdrop(transform, material);
        transitBackdrop.Show(leaving, arriving);
    }

    /// <summary>
    /// 크레인 이동이 끝났다. 카메라와 배경을 Player가 있는 공간에 맞춘다.
    /// 도중에 끊겨 Player가 시작 좌표에 닿지 못했으면(arrived = false) 커스텀 실내의 카메라 범위는 새 실내 크기로 줄이지 않고 넓혀 둔 채로 둔다
    /// (줄이면 옮겨지던 자리에 남은 Player가 범위 밖에 놓인다. 다음 준비·초기화가 다시 맞춘다).
    /// </summary>
    public void EndCarry(bool arrived = true)
    {
        if (!carrying) return;
        carrying = false;
        if (carryFollow != null) { carryFollow.TrackerSettings.PositionDamping = carryFollowDamping; carryFollow = null; }
        forceRoomSpace = true;
        RefreshRoomSpace(immediateCamera: !arrived);
        if (arrived && pendingPresentationCamera.HasValue) SetPresentationCamera(pendingPresentationCamera.Value);
        pendingPresentationCamera = null;
    }
    /// <summary>
    /// index번째 Wave로 넘어가면 방 좌표 사각형 area에 지형(Platform) 칸이 새로 생기는지. 그 Wave의 지형을 준비하기 전에 묻는다.
    /// 시작 좌표 근처에 서 있어 옮기지 않으려는 Player의 자리가 새 지형에 묻히는지 볼 때 쓴다.
    /// </summary>
    public bool WillAddTerrain(int index, Rect area)
    {
        Vector2Int min = Vector2Int.FloorToInt(area.min), max = Vector2Int.FloorToInt(area.max);
        foreach (var cell in InitialFor(WaveCellState.Initial(data, index)).cells)
        {
            // 그룹 위치를 따라가는 칸은 미리 만들어 둔 것만 자리를 알 수 있다(실행 중 편집으로 방금 더한 칸은 건너뛴다).
            if (cell.kind != WaveCellKind.Platform || active.Contains(cell) || (cell.group != 0 && !owners.ContainsKey(cell))) continue;
            var at = RoomCell(cell);
            if (at.x < min.x || at.x > max.x || at.y < min.y || at.y > max.y) continue;
            // 같은 자리에 이미 다른 지형 칸이 켜져 있으면 새로 막히는 것이 아니다.
            bool occupied = false;
            foreach (var other in active)
            {
                if (other.kind != WaveCellKind.Platform || RoomCell(other) != at) continue;
                occupied = true;
                break;
            }
            if (!occupied) return true;
        }
        return false;
    }
    // 칸이 놓인 방 좌표 칸. 그룹에 묶이지 않은 칸은 저장된 좌표가 곧 방 좌표라 변환을 건너뛴다(수천 칸을 훑을 때 쓴다).
    private Vector2Int RoomCell(WaveMapCell cell) => cell.group == 0 ? cell.position : Vector2Int.FloorToInt(RoomPoint(cell));
    // 옮기는 경로를 감싸는 범위(들어 올린 높이와 상자 크기만큼 여유를 둔다).
    private Rect CarryPath()
        => Rect.MinMaxRect(Mathf.Min(carryFrom.x, carryTo.x) - 2f, Mathf.Min(carryFrom.y, carryTo.y) - 1f,
            Mathf.Max(carryFrom.x, carryTo.x) + 2f, Mathf.Max(carryFrom.y, carryTo.y) + carryLift + 3f);

    /// <summary>입장 로딩을 마쳤는지. 같은 방 내용으로 다시 들어오면 다시 하지 않는다.</summary>
    public bool IsWarm { get; private set; }
    private const float WarmFrameBudget = .006f;
    /// <summary>
    /// TrainingRoom 입장 로딩: Wave가 넘어갈 때 쓸 것을 미리 만들고 계산해 둔다. report는 (0~1 진행률, 단계 이름)이다.
    /// 하지 않아도 동작은 같다(그때그때 만든다). 여러 프레임에 나눠 실행하므로 StartCoroutine으로 부른다.
    /// </summary>
    public IEnumerator Warm(Action<float, string> report)
    {
        if (IsWarm) yield break;
        float slice = Time.realtimeSinceStartup;
        report?.Invoke(0f, "TERRAIN");
        // 1. Wave마다의 시작 지형: 조회용 집합과 큰 덩어리의 외곽선 모양
        var sources = new List<WaveMapCell[]> { data.cellMap.cells };
        for (int i = 0; i < data.waves.Length; i++)
        {
            var source = WaveCellState.Initial(data, i);
            if (!sources.Contains(source)) sources.Add(source);
        }
        for (int i = 0; i < sources.Count; i++)
        {
            InitialFor(sources[i]);
            WarmOutlineShapes(sources[i]);
            report?.Invoke(.3f * (i + 1) / sources.Count, "TERRAIN");
            if (Time.realtimeSinceStartup - slice < WarmFrameBudget) continue;
            yield return null; slice = Time.realtimeSinceStartup;
        }
        // 2. 앞으로 나올 연결 공간을 미리 구해, 거기에 필요한 반복 배경 모듈을 모두 만들어 둔다
        if (automaticRoomSpace && automaticBackdrop != null)
        {
            var spaces = PredictSpaces();
            foreach (var space in predictedSpaces) if (!spaces.Contains(space)) spaces.Add(space);
            yield return null;
            yield return automaticBackdrop.Prewarm(spaces, value => report?.Invoke(.3f + .65f * value, "BACKDROP"), WarmFrameBudget);
        }
        // 2-1. 던전 정적 벽면 방의 키트 Mesh도 미리 합쳐 둔다(첫 벽면 방에 들어가는 관 통과 프레임에 키트 생성·Mesh 결합이 몰리지 않게).
        var roomBackground = GetComponent<WaveRoomBackground>();
        if (roomBackground != null && predictedRoomKits.Count > 0)
        {
            yield return null; slice = Time.realtimeSinceStartup;
            for (int i = 0; i < predictedRoomKits.Count; i++)
            {
                roomBackground.PrewarmRoom(predictedRoomKits[i]);
                report?.Invoke(.95f + .05f * (i + 1) / predictedRoomKits.Count, "BACKDROP");
                if (Time.realtimeSinceStartup - slice < WarmFrameBudget) continue;
                yield return null; slice = Time.realtimeSinceStartup;
            }
        }
        // 3. 처음 실행될 때 번역되는 코드를 미리 한 번씩 부른다
        WarmCode();
        IsWarm = true;
        report?.Invoke(1f, "TERRAIN");
    }
    // 이 시작 지형의 큰 기본 지형 덩어리 모양을 미리 따라가 둔다(Wave가 이 지형으로 바뀌는 순간에 다시 따라가지 않는다).
    private void WarmOutlineShapes(WaveMapCell[] source)
    {
        var rules = WaveRoomRulesSO.Default;
        if (rules == null) return;
        foreach (var group in source.Where(c => c.kind == WaveCellKind.Platform && !Style(c).generated && Style(c).color.a > 0).GroupBy(OutlineKey))
        {
            var cells = group.Distinct().OrderBy(c => c.position.y).ThenBy(c => c.position.x).ToArray();
            if (cells.Length < ShapeCacheMinimum) continue;
            ulong signature = 0;
            foreach (var cell in cells) unchecked { signature += OutlineHash(cell, false, 0); }
            if (outlineShapes.TryGetValue(group.Key, out var shapes) && shapes.ContainsKey(signature)) continue;
            foreach (var cell in cells) Preload(cell);
            if (pool[cells[0]].ownVisual) continue;
            RememberOutlineShape(group.Key, signature, TraceOutlineShape(cells, rules.terrainLineInset));
        }
    }
    // Wave마다의 시작 지형과 코스가 열린 모습에서 생기는 연결 공간을 미리 구한다(지형은 건드리지 않는다).
    // 코스 조각은 잠깐 열린 자리로 옮겨 공간만 구하고 곧바로 되돌린다. 예측이 빗나간 공간의 모듈은 그때 만든다.
    private List<Rect> PredictSpaces()
    {
        var spaces = new List<Rect>();
        Rect? last = null;
        void Add(HashSet<Vector2Int> solids, Vector2 seed)
        {
            if (!WaveCellRoomSpace.TryGetBounds(solids, seed, out var bounds)) return;
            if (!spaces.Contains(bounds)) spaces.Add(bounds);
            // 전환 도중에는 앞뒤 공간을 합친 범위까지 배경을 넓혀 둔다.
            if (last.HasValue && last.Value != bounds) { var union = Union(last.Value, bounds); if (!spaces.Contains(union)) spaces.Add(union); }
            last = bounds;
        }
        var anchors = new List<(Transform anchor, Vector3 rest)>();
        void Open(TrainingCourseStage stage)
        {
            for (int i = 0; i < stage.SegmentCount; i++)
            {
                var map = stage.SegmentTilemap(i);
                if (map == null) continue;
                anchors.Add((map.transform, map.transform.localPosition));
                map.transform.localPosition += stage.SegmentOpenOffset(i);
            }
        }
        WaveMapCell[] lastSource = null; HashSet<Vector2Int> rest = null;
        try
        {
            for (int i = 0; i < data.waves.Length; i++)
            {
                var source = WaveCellState.Initial(data, i);
                if (!ReferenceEquals(source, lastSource)) { foreach (var cell in source) Preload(cell); rest = Solids(source); lastSource = source; }
                Vector2 start = WaveRoomState.PlayerStartAt(data, i);
                Add(rest, start);
                foreach (var info in data.waves[i].spawnObjects ?? Array.Empty<WaveSpawnInfo>())
                {
                    var activator = info.prefab != null ? info.prefab.GetComponent<TrainingCourseActivator>() : null;
                    var stage = activator != null ? Array.Find(courseStages, s => s != null && s.CourseKey == activator.CourseKey) : null;
                    if (stage == null) continue;
                    Open(stage);
                    Add(Solids(source), start);
                    if (stage.HandoffStage != null)
                    {
                        // 이 구간을 마치면 그 자리에서 다음 구간이 열린다(달리기 → Arena). 다음 Wave의 시작점에서 본 공간이다.
                        Open(stage.HandoffStage);
                        Add(Solids(source), i + 1 < data.waves.Length ? WaveRoomState.PlayerStartAt(data, i + 1) : start);
                    }
                    for (int k = anchors.Count - 1; k >= 0; k--) anchors[k].anchor.localPosition = anchors[k].rest;
                    anchors.Clear();
                    last = null;
                    Add(rest, start);
                }
            }
        }
        finally
        {
            for (int k = anchors.Count - 1; k >= 0; k--) anchors[k].anchor.localPosition = anchors[k].rest;
        }
        return spaces;
    }
    // 빈 입력으로 한 번씩 불러 둔다. 처음 Wave가 넘어가는 프레임에 코드 번역(JIT)이 몰리지 않는다. 상태는 바뀌지 않는다.
    private void WarmCode()
    {
        var none = Array.Empty<WaveMapCell>();
        var run = Animate(none, true, 0); while (run.MoveNext()) { }
        run = Animate(none, false, 0); while (run.MoveNext()) { }
        run = RelocateGroup(null, Vector3.zero, () => { }, 0); while (run.MoveNext()) { }
        SchedulePanels(none, true, 0, 0);
        PanelDuration(none); Occupancy(none); AddSeams(none); SettleGroup(null);
        for (int i = 0; i <= 4; i++) { WaveTerrainPanelMotion.Evaluate(i / 4f, true, 7u); WaveTerrainPanelMotion.Evaluate(i / 4f, false, 7u); }
        if (rig == null) return;
        // 수납구·팔·섬광·이음매 Mesh를 한 번 채웠다가 같은 프레임에 비운다(화면에는 그려지지 않는다).
        var far = Matrix4x4.Translate(new Vector3(100000f, 100000f, 0f));
        rig.Begin();
        rig.Add(far, WaveTerrainPanelMotion.Evaluate(.5f, true, 7u), 7u, new Vector2(.5f, .5f), WaveTerrainPanelRig.TerrainFlash);
        rig.Add(far, WaveTerrainPanelMotion.Evaluate(.86f, true, 9u), 9u, new Vector2(.5f, .125f), WaveTerrainPanelRig.GeneratedFlash);
        rig.AddSeam(far, 15, Color.white, .025f, .05f);
        rig.End();
        rig.Clear();
        rigFilled = false;
    }
    // 일반 Platform이 차지한 방 좌표 칸. 그룹에 속한 벽도 현재 Transform 위치로 합친다(movedGroup은 shift만큼 옮긴 것으로 본다).
    // 셀의 style·group 번호는 경계를 나누지 않는다.
    private HashSet<Vector2Int> Solids(IEnumerable<WaveMapCell> cells, int movedGroup = 0, Vector2 shift = default)
        => new HashSet<Vector2Int>(cells.Where(c => c.kind == WaveCellKind.Platform)
            .Select(c => Vector2Int.FloorToInt(RoomPoint(c) + (movedGroup > 0 && c.group == movedGroup ? shift : Vector2.zero))));
    // 지형이 바뀌기 전에 배경·통창만 미리 넓힌다. 줄이는 것은 지형이 다 바뀐 뒤 RefreshRoomSpace가 한다.
    private void ExpandBackdropFor(HashSet<Vector2Int> solids, Vector2 start)
    {
        if (!automaticRoomSpace || !ConnectedBounds.HasValue) return;
        Rect union = backdropBounds ?? ConnectedBounds.Value;
        var player = GameManager.Instance != null ? GameManager.Instance.Player : null;
        if (player != null && WaveCellRoomSpace.TryGetBounds(solids, transform.InverseTransformPoint(player.transform.position), out var around)) union = Union(union, around);
        if (WaveCellRoomSpace.TryGetBounds(solids, start, out var next)) union = Union(union, next);
        if (backdropBounds.HasValue && backdropBounds.Value == union) return;
        backdropBounds = union;
        automaticBackdrop.Resize(union);
        GetComponent<WaveRoomBackground>()?.SetRoomBounds(union);
    }
    private static Rect Union(Rect a, Rect b) => Rect.MinMaxRect(Mathf.Min(a.xMin, b.xMin), Mathf.Min(a.yMin, b.yMin), Mathf.Max(a.xMax, b.xMax), Mathf.Max(a.yMax, b.yMax));
    private void RefreshRoomSpace(bool resetting = false, bool immediateCamera = false)
    {
        if (!automaticRoomSpace) return;
        // 켜진 Platform 칸과 그룹 위치가 그대로면 지난번에 모은 것을 그대로 쓴다(수천 칸을 호출마다 다시 모으지 않는다).
        bool unchanged = !solidsDirty && roomSolids != null;
        var solids = unchanged ? roomSolids : Solids(active);
        solidsDirty = false;
        Vector2 start = WaveRoomState.PlayerStartAt(data, resetting ? 0 : waves.currentWaveIndex);
        Vector2 seed = start;
        var room = GetComponentInParent<Room>();
        if (!resetting && ConnectedBounds.HasValue && room != null && RoomManager.Instance != null && RoomManager.Instance.CurrentRoom == room
            && GameManager.Instance != null && GameManager.Instance.Player != null)
            seed = transform.InverseTransformPoint(GameManager.Instance.Player.transform.position);
        // 던전 방을 바로 바꾼 직후: Player가 새 방 공간에 들어설 때까지는 도착 출입구 쪽에서 공간을 찾는다(대체 시작점도 같다).
        if (shownRoomPoint.HasValue && !resetting)
        {
            if (unchanged && roomRegion.Contains(Vector2Int.FloorToInt(seed))) shownRoomPoint = null;
            else seed = start = shownRoomPoint.Value;
        }
        var seedCell = Vector2Int.FloorToInt(seed);
        // 미리 넓혀 둔 배경이 남아 있으면 공간이 그대로여도 다시 맞춘다.
        bool backdropMatches = backdropBounds.HasValue && ConnectedBounds.HasValue && backdropBounds.Value == ConnectedBounds.Value;
        if (!unchanged && roomSolids != null && roomSolids.SetEquals(solids)) unchanged = true;
        bool force = forceRoomSpace; forceRoomSpace = false;
        // 실제로 던전이 진행되는 Wave이거나 사방 3칸 외벽·블라인더 설정(useRoomBorderBlinder)을 켠 일반 Wave는 사방 3칸 카메라 범위·음영을 쓴다.
        // 마지막 Wave를 마친 뒤(currentWaveIndex == waves.Length)에는 마지막 Wave를 따른다(FrameWaveIndex — 클리어 뒤 보스 방에서 범위가 바뀌지 않게).
        bool borderFrame = BorderFrameAt(FrameWaveIndex(waves.currentWaveIndex, data.waves != null ? data.waves.Length : 0, resetting));
        // 지형이 그대로이고 기준점이 지난번에 찾은 공간 안에 있으면 같은 공간이다(옮기는 중에는 범위가 경로를 따라 정해지므로 건너뛰지 않는다).
        if (!force && !carrying && unchanged && backdropMatches && borderFrame == cameraFrameDungeon && (roomSeed == seedCell || roomRegion.Contains(seedCell))) { roomSolids = solids; roomSeed = seedCell; return; }
        roomSolids = solids;
        roomSeed = seedCell;
        var layout = WaveRoomState.LayoutAt(data, resetting ? 0 : waves.currentWaveIndex);
        roomRegion.Clear();
        if (!WaveCellRoomSpace.TryGetBounds(solids, seed, out var bounds, roomRegion))
        {
            roomRegion.Clear();
            if (!WaveCellRoomSpace.TryGetBounds(solids, start, out bounds, roomRegion)) { roomRegion.Clear(); bounds = layout.bounds; }
        }
        if (carrying)
        {
            // 크레인이 옮기는 동안: 출발한 공간과 도착할 공간, 그 사이 경로까지 담는다(Player는 지형을 지나 옮겨진다).
            // 사방 블라인더가 켜진 일반 Wave에서는 출발·도착 두 실내를 모두 roomRegion에 합쳐 이동 중 두 방 안쪽이 가려지지 않게 한다.
            carryRegion.Clear();
            if (WaveCellRoomSpace.TryGetBounds(solids, carryFrom, out var leaving, carryRegion)) { bounds = Union(bounds, leaving); roomRegion.UnionWith(carryRegion); }
            carryRegion.Clear();
            if (WaveCellRoomSpace.TryGetBounds(solids, carryTo, out var arriving, carryRegion)) { bounds = Union(bounds, arriving); roomRegion.UnionWith(carryRegion); }
            bounds = Union(bounds, CarryPath());
        }
        // Wave 전환 중에는 미리 넓혀 둔 배경·통창을 줄이지 않는다(끼우기가 먼저 끝나도 뒤이어 빠질 벽 뒤에 배경이 있어야 한다).
        // 전환이 끝나면 Prepare가 한 번 더 불러 실제 공간에 맞춘다.
        // 사방 3칸 외벽 방은 셀 외접도 범위를 정하므로, 공간이 같아도 셀 외접이나 Wave 종류가 바뀌면 다시 맞춘다(일반 Wave는 기존 조건 그대로).
        var cells = borderFrame ? SolidBoxAround(bounds) : default;
        bool cameraChanged = !ConnectedBounds.HasValue || ConnectedBounds.Value != bounds
            || borderFrame != cameraFrameDungeon || (borderFrame && !cells.Equals(cameraCells));
        if (cameraChanged) SetCameraBounds(bounds, resetting || immediateCamera || !ConnectedBounds.HasValue, borderFrame, cells);
        RefreshFloorShade();
        // 정착 중인 카메라가 아직 이전 범위를 볼 수 있으므로 배경·통창은 마지막에 줄인다.
        Rect backdrop = (IsTransitioning || IsCameraSettling) && backdropBounds.HasValue ? Union(backdropBounds.Value, bounds) : bounds;
        if (ConnectedBounds.HasValue && ConnectedBounds.Value == bounds && backdropBounds.HasValue && backdropBounds.Value == backdrop) return;
        ConnectedBounds = bounds;
        if (backdropBounds.HasValue && backdropBounds.Value == backdrop) return;
        backdropBounds = backdrop;
        automaticBackdrop.Resize(backdrop);
        GetComponent<WaveRoomBackground>()?.SetRoomBounds(backdrop);
    }
    private void SetCameraBounds(Rect bounds, bool immediate = false, bool dungeon = false, RectInt cells = default)
    {
        cameraSpace = bounds;
        cameraFrameDungeon = dungeon;
        cameraCells = dungeon ? cells : default;
        CameraFrameCells = dungeon ? DungeonCameraFrame(bounds, cells) : null;
        cameraView = CameraView();
        // 일반: 연결 공간 + 좌우 1칸·아래 3칸. 던전: 연결 공간 + 사방 3칸(셀 외접으로 자름). 시야보다 작으면 늘린다(큰 방은 그대로).
        var rect = FitCameraRect(RawCameraRect(bounds), cameraView);
        CameraRoomBounds = rect;
        var frame = originalCameraBounds.transform;
        var horizontal = frame.InverseTransformVector(transform.TransformVector(Vector3.right * rect.width));
        var vertical = frame.InverseTransformVector(transform.TransformVector(Vector3.up * rect.height));
        var size = new Vector2(Mathf.Abs(horizontal.x) + Mathf.Abs(vertical.x), Mathf.Abs(horizontal.y) + Mathf.Abs(vertical.y));
        Vector3 center = transform.TransformPoint(rect.center);
        Vector3 position = center - frame.TransformVector(originalCameraBounds.offset);
        position.z = frame.position.z;
        ApplyCameraBounds(size, position, immediate);
    }
    /// <summary>연결 공간(방 좌표)의 카메라 범위 사각형: 좌우 1칸(벽 한 줄), 아래 3칸(바닥 그림자 자리)을 더하고 위는 천장 아랫면까지.</summary>
    public static Rect CameraRectFor(Rect space) => Rect.MinMaxRect(space.xMin - 1f, space.yMin - 3f, space.xMax + 1f, space.yMax);
    /// <summary>
    /// 던전 방 카메라 범위 사각형: 연결 공간에 사방 DungeonCameraMargin(3)칸을 더하고 셀 외접(cells, Platform 칸 방 좌표)으로 자른다.
    /// 템플릿 바깥 벽이 실내 ± 3칸이라 보통 셀 외접 그대로가 되고(천장·좌·우 벽 3칸이 보인다), 연결된 출입구 쪽(판 칸만큼 공간이 2칸 넓다)도 셀 밖은 보이지 않는다.
    /// 연결 공간 자체는 자르지 않는다(크레인 운반 경로처럼 셀 밖으로 나간 공간 대비). cells가 비어 있으면 자르지 않는다.
    /// </summary>
    public static Rect DungeonCameraRectFor(Rect space, RectInt cells)
    {
        float m = DungeonCameraMargin;
        var rect = Rect.MinMaxRect(space.xMin - m, space.yMin - m, space.xMax + m, space.yMax + m);
        if (cells.width <= 0 || cells.height <= 0) return rect;
        float xMin = Mathf.Min(cells.xMin, space.xMin), yMin = Mathf.Min(cells.yMin, space.yMin);
        float xMax = Mathf.Max(cells.xMax, space.xMax), yMax = Mathf.Max(cells.yMax, space.yMax);
        return Rect.MinMaxRect(Mathf.Max(rect.xMin, xMin), Mathf.Max(rect.yMin, yMin), Mathf.Min(rect.xMax, xMax), Mathf.Min(rect.yMax, yMax));
    }
    /// <summary>DungeonCameraRectFor를 덮는 칸 사각형(가장자리 음영의 기준 테두리, CameraFrameCells).</summary>
    public static RectInt DungeonCameraFrame(Rect space, RectInt cells) => WaveRoomFloorShade.AreaFor(DungeonCameraRectFor(space, cells));
    // 지난번에 고른 공식(일반·던전)으로 연결 공간의 카메라 범위 사각형을 구한다(늘리기 전).
    private Rect RawCameraRect(Rect space) => cameraFrameDungeon ? DungeonCameraRectFor(space, cameraCells) : CameraRectFor(space);
    // 그 Wave가 실제로 던전으로 진행되는지(던전 카메라 범위를 쓰는지). 판정은 RefreshRoomSpace에서만 하고, 음영은 그때 고른 범위 공식(cameraFrameDungeon)을 따른다.
    // flowMode == Dungeon이어도 실행 데이터에 그 Wave의 던전이 없으면(생성 실패로 원본 그대로 기본 진행, 던전 진행 구성요소 없이 셀 지형만 쓴 경우) 기본 진행 범위다.
    private bool DungeonFrameAt(int index)
    {
        if (data == null || data.waves == null || index < 0 || index >= data.waves.Length || data.waves[index] == null
            || data.waves[index].flowMode != WaveFlowMode.Dungeon) return false;
        // 던전 진행 구성요소는 지형 Configure 뒤에 같은 WaveManager에 붙는다(TrainingRoomHost). 붙기 전에는 다음 호출이 다시 찾는다.
        if (dungeonManager == null && waves != null) dungeonManager = waves.GetComponent<DungeonManager>();
        return DungeonFrameFor(data, dungeonManager != null ? dungeonManager.Run : null, index);
    }
    /// <summary>
    /// 카메라 범위·가장자리 음영의 던전 판정(정적 — 회귀 검사도 쓴다): source의 index번 Wave가 flowMode == Dungeon이고
    /// 실행 데이터(run)에 그 Wave의 던전이 실제로 만들어졌을 때만 true. run이 없거나 생성에 실패한 Wave(FloorFor == null)는 기본 진행이라 false.
    /// </summary>
    public static bool DungeonFrameFor(WaveDataSO source, DungeonRun run, int index)
        => source != null && source.waves != null && index >= 0 && index < source.waves.Length && source.waves[index] != null
            && source.waves[index].flowMode == WaveFlowMode.Dungeon && run != null && run.FloorFor(index) != null;
    private bool BorderFrameAt(int index)
    {
        if (data != null && data.useRoomBorderBlinder) return true;
        return DungeonFrameAt(index);
    }
    /// <summary>사방 3칸 외벽 카메라 범위·블라인더(WaveRoomFloorShade) 사용 여부: 일반 Wave의 명시 설정 또는 실제 던전 Wave.</summary>
    public static bool BorderFrameFor(WaveDataSO source, DungeonRun run, int index)
        => (source != null && source.useRoomBorderBlinder) || DungeonFrameFor(source, run, index);
    /// <summary>
    /// 카메라 범위가 따르는 Wave 번호(정적 — 회귀 검사도 쓴다). 초기화 중이면 0, 그 밖에는 current를 [0, count − 1]로 자른다
    /// (마지막 Wave를 마친 뒤 WaveManager가 current를 count로 올려도 마지막 Wave의 범위를 유지한다).
    /// </summary>
    public static int FrameWaveIndex(int current, int count, bool resetting)
        => resetting || count <= 0 ? 0 : Mathf.Clamp(current, 0, count - 1);
    // 연구소 상시 서버 홀(2026-11-30): 켜진 칸에 멀리 떨어진 묶음(원점 서버 홀 ↔ 원격 방)이 함께 있으면 지금 연결 공간 근처(±SolidBoxReach)의 칸만으로
    // 외접을 구한다. 한 방만 켜진 기존 던전은 모든 칸이 근처라 SolidBox() 그대로다(결과 불변).
    private const int SolidBoxReach = 24;
    private RectInt SolidBoxAround(Rect space)
    {
        var box = SolidBox();
        if (box.width <= 0 || box.height <= 0) return box;
        int xMin = Mathf.FloorToInt(space.xMin) - SolidBoxReach, yMin = Mathf.FloorToInt(space.yMin) - SolidBoxReach;
        int xMax = Mathf.CeilToInt(space.xMax) + SolidBoxReach, yMax = Mathf.CeilToInt(space.yMax) + SolidBoxReach;
        if (box.xMin >= xMin && box.yMin >= yMin && box.xMax <= xMax && box.yMax <= yMax) return box;
        int nxMin = int.MaxValue, nyMin = int.MaxValue, nxMax = int.MinValue, nyMax = int.MinValue;
        foreach (var cell in roomSolids)
        {
            if (cell.x < xMin || cell.x >= xMax || cell.y < yMin || cell.y >= yMax) continue;
            if (cell.x < nxMin) nxMin = cell.x;
            if (cell.x > nxMax) nxMax = cell.x;
            if (cell.y < nyMin) nyMin = cell.y;
            if (cell.y > nyMax) nyMax = cell.y;
        }
        return nxMin == int.MaxValue ? default : new RectInt(nxMin, nyMin, nxMax - nxMin + 1, nyMax - nyMin + 1);
    }
    // 켜진 Platform 칸(roomSolids)의 외접 사각형(방 좌표). 같은 집합이면 지난 값을 쓴다.
    private RectInt SolidBox()
    {
        if (roomSolids == null || roomSolids.Count == 0) return default;
        if (ReferenceEquals(roomSolids, solidBoxSource)) return solidBox;
        int xMin = int.MaxValue, yMin = int.MaxValue, xMax = int.MinValue, yMax = int.MinValue;
        foreach (var cell in roomSolids)
        {
            if (cell.x < xMin) xMin = cell.x;
            if (cell.x > xMax) xMax = cell.x;
            if (cell.y < yMin) yMin = cell.y;
            if (cell.y > yMax) yMax = cell.y;
        }
        solidBoxSource = roomSolids;
        solidBox = new RectInt(xMin, yMin, xMax - xMin + 1, yMax - yMin + 1);
        return solidBox;
    }
    /// <summary>
    /// 카메라 범위가 시야(view, 방 좌표 칸)보다 CameraViewMargin 이상 크지 않으면 시야 + CameraViewMargin으로 늘린다.
    /// 세로는 아랫변을 두고 위(천장)로만, 가로는 가운데 기준으로 늘린다. 시야가 0이면(카메라 없음) 그대로 둔다.
    /// </summary>
    public static Rect FitCameraRect(Rect rect, Vector2 view)
    {
        if (view.x > 0f && rect.width < view.x + CameraViewMargin)
        {
            float grow = view.x + CameraViewMargin - rect.width;
            rect = Rect.MinMaxRect(rect.xMin - grow * .5f, rect.yMin, rect.xMax + grow * .5f, rect.yMax);
        }
        if (view.y > 0f && rect.height < view.y + CameraViewMargin)
            rect = Rect.MinMaxRect(rect.xMin, rect.yMin, rect.xMax, rect.yMin + view.y + CameraViewMargin);
        return rect;
    }
    // 출력 화면이 보는 넓이(방 좌표 칸): 방 가상 카메라 렌즈의 직교 크기(지금까지 가장 큰 값) × 출력 카메라 화면 비율.
    // 출력 카메라의 직교 크기는 RoomViewRules.Constrain이 범위에 맞춰 줄이므로 쓰지 않는다. 카메라가 없으면 0(늘리지 않는다).
    private Vector2 CameraView()
    {
        if (roomCameraLens == null && roomConfiner != null) roomCameraLens = roomConfiner.GetComponent<CinemachineCamera>();
        if (roomCameraLens != null) cameraLensSize = Mathf.Max(cameraLensSize, roomCameraLens.Lens.OrthographicSize);
        // 보스 결투 카메라(2026-12-01)는 VCam 렌즈를 바꾸지 않고 출력만 줌 아웃하므로, 그 최대 줌을 처음부터 카메라 범위에 넣는다.
        cameraLensSize = Mathf.Max(cameraLensSize, DuelCameraLensSize());
        if (viewCamera == null) viewCamera = Camera.main;
        if (viewCamera == null || !viewCamera.orthographic || cameraLensSize <= 0f) return Vector2.zero;
        var right = transform.InverseTransformVector(viewCamera.transform.right * cameraLensSize * viewCamera.aspect);
        var up = transform.InverseTransformVector(viewCamera.transform.up * cameraLensSize);
        return 2f * new Vector2(Mathf.Abs(right.x) + Mathf.Abs(up.x), Mathf.Abs(right.y) + Mathf.Abs(up.y));
    }
    /// <summary>
    /// 보스 결투 카메라(WaveDataSO.bossDuelCamera)의 최대 줌(직교 크기, 칸). 꺼져 있으면 0.
    /// 자동(0)이면 방 너비 + 양옆 1칸이 지금 화면 비율에서 한 화면에 들어오는 값이다(BossDuelFraming과 같은 식).
    /// </summary>
    public float DuelCameraLensSize()
    {
        var duel = data != null ? data.bossDuelCamera : null;
        if (duel == null || !duel.enabled) return 0f;
        if (viewCamera == null) viewCamera = Camera.main;
        float aspect = viewCamera != null ? viewCamera.aspect : 16f / 9f;
        return duel.MaxOrthographicSizeFor(data.room.bounds.width, aspect);
    }
    // 화면 비율·렌즈가 바뀌어 시야가 달라졌으면 같은 공간으로 카메라 범위를 다시 맞춘다. 늘린 결과가 같으면(큰 방) 범위는 건드리지 않는다.
    private void WatchCameraView()
    {
        if (!automaticRoomSpace || !cameraSpace.HasValue || originalCameraBounds == null) return;
        var view = CameraView();
        if (view == cameraView) return;
        var rect = RawCameraRect(cameraSpace.Value);
        if (FitCameraRect(rect, view) == FitCameraRect(rect, cameraView)) { cameraView = view; return; }
        CancelCameraSettlement(true);
        SetCameraBounds(cameraSpace.Value, true, cameraFrameDungeon, cameraCells);
        RefreshFloorShade();
    }
    private void BeginFloorShadeTransition(int index)
    {
        if (cameraFrameDungeon || BorderFrameAt(index)) deferFloorShade = true;
    }

    private void ResetFloorShadeTransition()
    {
        deferFloorShade = false;
        shadeOpacity = 1f;
        floorShade?.SetOpacity(1f);
    }

    private void UpdateFloorShadeTransition()
    {
        if (!deferFloorShade && shadeOpacity >= 1f) return;
        // 패널이 움직이는 동안에는 직전 실내의 음영만 서서히 지운다. 열린 외벽이나 이동 중인 카메라 범위로 그리지 않는다.
        float next = Mathf.MoveTowards(shadeOpacity, deferFloorShade ? 0f : 1f, Mathf.Min(Time.deltaTime, .05f) / ShadeFadeSeconds);
        if (next != shadeOpacity)
        {
            shadeOpacity = next;
            floorShade?.SetOpacity(next);
        }
        if (!deferFloorShade || shadeOpacity > 0f || IsTransitioning || carrying || IsCameraSettling) return;
        deferFloorShade = false;
        RefreshFloorShade();
        floorShade?.SetOpacity(0f);
    }

    // 카메라 범위가 던전 공식(cameraFrameDungeon)일 때만 가장자리·덩어리 음영을 지금 연결 공간·카메라 범위·테두리로 다시 계산한다. 다른 범위는 지운다(기존 Wave 화면 불변).
    // Wave 번호를 다시 판정하지 않고 범위를 정할 때 고른 공식을 그대로 따르므로, 범위와 음영이 서로 다른 판정을 쓰는 일이 없다
    // (화면 비율이 바뀌어 같은 공식으로 범위만 다시 맞출 때, 마지막 Wave를 마친 뒤 등).
    // 연결 공간을 다시 구했을 때(또는 화면 비율이 바뀌었을 때)만 불린다. 결과가 같으면 음영 쪽이 Mesh를 다시 만들지 않는다.
    private void RefreshFloorShade()
    {
        if (deferFloorShade) return;
        if (!cameraFrameDungeon || !CameraRoomBounds.HasValue || roomSolids == null || roomRegion.Count == 0)
        {
            floorShade?.Clear();
            return;
        }
        if (floorShade == null)
        {
            var node = new GameObject("RoomFloorShade");
            node.transform.SetParent(transform, false);
            floorShade = node.AddComponent<WaveRoomFloorShade>();
        }
        // 테두리가 없으면(이 Wave로 범위를 아직 다시 맞추지 않은 순간) 3차 규칙(위층 바닥 밑만)으로 그린다.
        floorShade.Rebuild(roomRegion, roomSolids, CameraRoomBounds.Value, CameraFrameCells ?? default);
    }
    private void ApplyRoomPresentation(WaveRoomLayout layout)
    {
        if (automaticRoomSpace) return;
        if (data.adaptCameraToRoom)
        {
            var presentation = GetComponent<TrainingRoomPresentation>();
            if (presentation != null) presentation.Apply(layout.bounds.width * .5f, layout.bounds.height);
            if (originalCameraBounds != null)
            {
                // 크레인이 Player를 옮기는 중이면 지금 범위와 합쳐 두고, 다 옮긴 뒤(EndCarry)에 새 실내 크기로 맞춘다.
                // 방이 줄어드는 Wave에서 아직 옮겨지고 있는 Player가 카메라 범위 밖에 남지 않는다.
                if (carrying && presentationCamera.HasValue && presentationCamera.Value != layout.bounds)
                {
                    pendingPresentationCamera = layout.bounds;
                    SetPresentationCamera(Union(Union(presentationCamera.Value, layout.bounds), CarryPath()));
                }
                else { pendingPresentationCamera = null; SetPresentationCamera(layout.bounds); }
            }
        }
    }
    private void SetPresentationCamera(Rect bounds)
    {
        bool immediate = roomSpaceReset || !presentationCamera.HasValue;
        presentationCamera = bounds;
        Vector3 center = transform.TransformPoint(bounds.center + Vector2.down * 1.5f);
        Vector3 position = center - originalCameraBounds.transform.TransformVector(originalCameraBounds.offset);
        position.z = originalCameraBounds.transform.position.z;
        ApplyCameraBounds(bounds.size + new Vector2(2, 3), position, immediate);
    }
    private void ApplyCameraBounds(Vector2 size, Vector3 position, bool immediate)
    {
        if (IsCameraSettling && size == cameraSettleToSize && position == cameraSettleToPosition && !immediate) return;
        var frame = originalCameraBounds.transform;
        Vector2 shift = frame.InverseTransformVector(position - frame.position);
        var oldHalf = originalCameraBounds.size * .5f;
        var nextHalf = size * .5f;
        bool expands = shift.x - nextHalf.x <= -oldHalf.x && shift.x + nextHalf.x >= oldHalf.x
            && shift.y - nextHalf.y <= -oldHalf.y && shift.y + nextHalf.y >= oldHalf.y;
        var room = GetComponentInParent<Room>();
        bool live = Application.isPlaying && isActiveAndEnabled && room != null
            && RoomManager.Instance != null && RoomManager.Instance.CurrentRoom == room;
        if (immediate || carrying || expands || !live)
        {
            IsCameraSettling = false;
            WriteCameraBounds(size, position);
            return;
        }
        cameraSettleFromSize = originalCameraBounds.size;
        cameraSettleFromPosition = frame.position;
        cameraSettleToSize = size;
        cameraSettleToPosition = position;
        if (viewCamera == null) viewCamera = Camera.main;
        if (viewCamera != null && viewCamera.orthographic)
        {
            // 이동 경로의 넓은 여백 대신 현재 화면과 목적지만 담은 범위에서 시작한다.
            // 그래야 경계가 화면에 닿는 마지막 순간에만 카메라가 빠르게 밀리지 않는다.
            var right = frame.InverseTransformVector(viewCamera.transform.right * viewCamera.orthographicSize * viewCamera.aspect);
            var up = frame.InverseTransformVector(viewCamera.transform.up * viewCamera.orthographicSize);
            var extent = new Vector2(Mathf.Abs(right.x) + Mathf.Abs(up.x), Mathf.Abs(right.y) + Mathf.Abs(up.y)) + Vector2.one * .05f;
            Vector2 cameraPoint = frame.InverseTransformPoint(viewCamera.transform.position);
            Vector2 targetCenter = (Vector2)frame.InverseTransformPoint(position) + originalCameraBounds.offset;
            Vector2 min = Vector2.Min(targetCenter - nextHalf, cameraPoint - extent);
            Vector2 max = Vector2.Max(targetCenter + nextHalf, cameraPoint + extent);
            cameraSettleFromSize = max - min;
            cameraSettleFromPosition = frame.TransformPoint((min + max) * .5f - originalCameraBounds.offset);
            cameraSettleFromPosition.z = position.z;
            WriteCameraBounds(cameraSettleFromSize, cameraSettleFromPosition);
        }
        if (cameraSettleFromSize == size && cameraSettleFromPosition == position)
        {
            IsCameraSettling = false;
            WriteCameraBounds(size, position);
            return;
        }
        cameraSettleTime = 0;
        IsCameraSettling = true;
    }
    private void WriteCameraBounds(Vector2 size, Vector3 position)
    {
        bool resized = originalCameraBounds.size != size;
        originalCameraBounds.size = size;
        originalCameraBounds.transform.position = position;
        // 위치 이동만으로는 형상 캐시를 다시 굽지 않는다. 크기가 바뀌는 짧은 정착 구간에서만 갱신한다.
        if (resized) roomConfiner.InvalidateBoundingShapeCache();
    }
    private void UpdateCameraSettlement()
    {
        if (!IsCameraSettling) return;
        cameraSettleTime += Time.deltaTime;
        float t = Mathf.Clamp01(cameraSettleTime / CameraSettleDuration);
        // 시작과 끝의 속도·가속도가 모두 0인 곡선으로 마지막 경계 Clamp도 서서히 멈춘다.
        float eased = t * t * t * (t * (t * 6f - 15f) + 10f);
        WriteCameraBounds(Vector2.Lerp(cameraSettleFromSize, cameraSettleToSize, eased),
            Vector3.Lerp(cameraSettleFromPosition, cameraSettleToPosition, eased));
        if (t < 1f) return;
        IsCameraSettling = false;
        RefreshRoomSpace();
    }
    private void CancelCameraSettlement(bool complete)
    {
        if (!IsCameraSettling) return;
        IsCameraSettling = false;
        if (complete && originalCameraBounds != null) WriteCameraBounds(cameraSettleToSize, cameraSettleToPosition);
    }
    // 초기맵 배열의 조회용 집합과 OneWay 줄의 확대 중심을 한 번만 만든다.
    private InitialCache InitialFor(WaveMapCell[] source)
    {
        // 배열을 한 번 훑어 지문을 구하는 비용은 집합을 다시 만드는 것의 수십 분의 일이다.
        ulong signature = (ulong)source.Length;
        unchecked
        {
            foreach (var cell in source)
            {
                signature = signature * 1099511628211UL + (ulong)(uint)cell.position.x;
                signature = signature * 1099511628211UL + (ulong)(uint)cell.position.y;
                signature = signature * 1099511628211UL + (ulong)(uint)cell.group;
                signature = signature * 1099511628211UL + ((ulong)(uint)cell.style << 1 | (ulong)(uint)cell.kind);
            }
        }
        if (initialCaches.TryGetValue(source, out var cache) && cache.signature == signature) return cache;
        cache = new InitialCache { signature = signature, cells = new HashSet<WaveMapCell>(source), keys = new HashSet<(Vector2Int, int)>() };
        foreach (var cell in source) cache.keys.Add((cell.position, cell.group));
        foreach (var row in cache.cells.Where(c=>c.kind==WaveCellKind.OneWayPlatform).GroupBy(c=>(c.group,c.style,c.position.y)))
        {
            var run=new List<WaveMapCell>();
            void Finish()
            {
                if(run.Count==0)return;
                var pivot=new Vector2((run[0].position.x+run[run.Count-1].position.x+1)*.5f,run[0].position.y+.5f);
                foreach(var cell in run)cache.pivots.Add((cell,pivot));run.Clear();
            }
            foreach(var cell in row.OrderBy(c=>c.position.x)) { if(run.Count>0&&cell.position.x!=run[run.Count-1].position.x+1)Finish();run.Add(cell); }
            Finish();
        }
        initialCaches[source] = cache;
        return cache;
    }
    /// <summary>
    /// 지금 데이터(기본 셀맵·Wave별 초기맵)도, 지금 초기맵도 쓰지 않는 셀 배열의 조회용 집합을 버린다.
    /// 던전 재생성처럼 실행 사본의 셀 배열을 새 배열로 갈아 끼운 뒤에 부른다(옛 배열을 키로 붙잡아 재도전마다 쌓이지 않게).
    /// 버린 배열을 나중에 다시 쓰면 InitialFor가 그때 다시 만든다. 지금 초기맵 집합(initial)은 필드가 따로 붙잡고 있어 그대로 쓸 수 있다.
    /// </summary>
    public void ForgetStaleInitialCaches()
    {
        if (initialCaches.Count == 0 || data == null) return;
        var keep = new HashSet<WaveMapCell[]>();
        if (data.cellMap != null && data.cellMap.cells != null) keep.Add(data.cellMap.cells);
        if (data.cellMap != null && data.waves != null)
            for (int i = 0; i < data.waves.Length; i++)
            {
                var source = WaveCellState.Initial(data, i);
                if (source != null) keep.Add(source);
            }
        List<WaveMapCell[]> stale = null;
        foreach (var pair in initialCaches)
            if (!keep.Contains(pair.Key) && !ReferenceEquals(pair.Value.cells, initial)) (stale ??= new List<WaveMapCell[]>()).Add(pair.Key);
        if (stale == null) return;
        foreach (var key in stale) initialCaches.Remove(key);
    }
    private void ApplyInitialPivots(InitialCache cache)
    {
        foreach (var (cell, pivot) in cache.pivots) animationPivots[cell] = pivot;
    }
    private Vector2 CellCenter(WaveMapCell cell) => (Vector2)cell.position - owners[cell].origin + Vector2.one * .5f;
    private IEnumerator Animate(WaveMapCell[] cells, bool add, float duration, float expiresAt = 0, bool keep = false, bool driveSound = true)
    {
        cells = cells.Distinct().Where(c => add || active.Contains(c)).ToArray();
        var visible = new HashSet<WaveMapCell>(cells.Where(active.Contains));
        var tokens = new Dictionary<WaveMapCell, int>();
        if (cells.Length == 0) yield break;
        solidsDirty = true;
        foreach (var cell in cells)
        {
            Preload(cell);
            visualAnimations.Remove(cell);
            unsettled.Add(cell);
            // 다른 묶음이 이 칸을 끼우거나 빼던 중이면 그 패널 연출을 여기서 마감한다(그 묶음은 아래에서 순번을 넘겨받아 끝 처리를 건너뛴다).
            // 마감하지 않으면 연출 항목이 남아 칸이 숨겨지거나 한 칸 테두리가 켜진 채 남는다. 새 연출이 필요하면 아래에서 다시 예약한다.
            if (panels.ContainsKey(cell)) SettlePanel(cell);
            int token = generations.TryGetValue(cell, out var oldToken) ? oldToken + 1 : 1;
            generations[cell] = token; tokens[cell] = token; expiry.Remove(cell);
            if (add) removing.Remove(cell); else removing[cell] = token;
            if (!add && cell.kind == WaveCellKind.Platform && Style(cell).generated) Collision(cell,false);
            if (add && keep) persistent.Add(cell); else persistent.Remove(cell);
            if (add) ForgetGround(cell);
            if (add && expiresAt > 0) expiry[cell] = (expiresAt, token);
            if (add)
            {
                // 새 칸이 놓일 자리(같은 위치·그룹)에 이미 켜져 있는 다른 종류·외형의 칸을 끈다.
                // 켜진 칸 전체를 훑지 않고, 있을 수 있는 종류·외형 조합을 하나씩 찾아본다.
                for (int kind = 0; kind < 2; kind++)
                    for (int style = 0; style <= maxStyle; style++)
                    {
                        if ((WaveCellKind)kind == cell.kind && style == cell.style) continue;
                        var old = new WaveMapCell { position = cell.position, group = cell.group, kind = (WaveCellKind)kind, style = style };
                        if (!active.Contains(old)) continue;
                        if (initial.Contains(old) && (initial.Contains(cell) || Style(cell).generated && old.kind == cell.kind)) continue;
                        if (panels.ContainsKey(old)) SettlePanel(old);
                        pool[old].gameObject.SetActive(false); Collision(old, false); active.Remove(old); expiry.Remove(old); persistent.Remove(old); generations[old] = generations.TryGetValue(old, out var prior) ? prior + 1 : 1;
                        unsettled.Remove(old);
                    }
                active.Add(cell);
                pool[cell].gameObject.SetActive(true); pool[cell].SetAmount(visible.Contains(cell) ? 1 : 0);
                if (cell.kind == WaveCellKind.OneWayPlatform) Collision(cell,true);
            }
        }
        // 일반 지형 칸은 기계팔 패널로 움직인다. 자세는 LateUpdate가 정하고, 여기서는 묶음 전체의 시간만 기다린다.
        // 같은 자리에 다른 지형이 이미 보이는 칸(그룹 지형과 일반 지형이 겹쳐 바뀌는 칸)은 모양이 그대로이므로 연출 없이 바꾼다.
        var panelCells = cells.Where(c => IsPanel(c) && (!add || !visible.Contains(c))).ToArray();
        var occupied = Occupancy(panelCells);
        bool Covered(WaveMapCell c) => occupied.TryGetValue(Vector2Int.FloorToInt(RoomPoint(c)), out int count) && count > 1;
        var moving = panelCells.Where(c => !Covered(c)).ToArray();
        var movingSet = new HashSet<WaveMapCell>(moving);
        var instant = new HashSet<WaveMapCell>(panelCells.Where(Covered));
        // 길이를 정하지 않은 묶음(Wave 사이 전환)은 화면 안에서 실제로 움직이는 패널 범위에 맞춘다. 움직일 것이 없으면 바로 끝난다.
        // 길이를 정한 묶음(시간별 생성·소멸)은 그 시간 안에서 패널 한 장을 조금 짧게 잡아, 묶음 중심에서 가까운 칸부터 차례로 움직이게 한다.
        float single = WaveTerrainPanelMotion.SingleDuration;
        bool pivotOrigins = false;
        if (duration < 0)
        {
            duration = moving.Length > 0 ? PanelDuration(moving) : 0f;
            if (cells.Any(c => !IsPanel(c) && (!add || !visible.Contains(c)))) duration = Mathf.Max(duration, .55f);
            // 화면 안에서 움직일 패널이 하나도 없으면 패널로 예약하지 않고 바로 바꾼다(예약했다가 곧바로 풀면 덩어리 외곽선을 두 번 다시 만든다).
            if (duration <= 0f && moving.Length > 0)
            {
                foreach (var cell in moving) instant.Add(cell);
                moving = Array.Empty<WaveMapCell>(); movingSet.Clear();
            }
        }
        else
        {
            single = Mathf.Min(single, duration * PanelShare);
            pivotOrigins = true;
        }
        if (add) foreach (var cell in instant) pool[cell].SetAmount(1);
        float panelEnd = panelClock + duration;
        SchedulePanels(moving, add, duration, single, pivotOrigins, driveSound);
        RefreshOutlines();
        // OneWay는 등장 시작부터, 생성 발판은 빼기 시작부터 충돌이 바뀐다. 연결 공간은 이 프레임의 LateUpdate가 한 번만 다시 구한다.
        if (cells.Any(c=>c.kind==WaveCellKind.OneWayPlatform&&add || c.kind==WaveCellKind.Platform&&!add&&Style(c).generated)) { ProcessCollision(); roomSpaceDirty = true; }
        if (duration > 0f)
            foreach (var cell in cells)
                if ((!add || !visible.Contains(cell)) && !movingSet.Contains(cell) && !instant.Contains(cell))
                    visualAnimations[cell] = (Time.time, duration, add, tokens[cell]);
        for (float time = 0; time < duration; time += Time.fixedDeltaTime)
        {
            float t = time / duration;
            foreach (var cell in cells) if (generations[cell] == tokens[cell] && (!add || !visible.Contains(cell)) && !movingSet.Contains(cell) && !instant.Contains(cell))
            {
                var view=pool[cell]; view.SetProgress(t,add,time);
                if (animationPivots.TryGetValue(cell,out var pivot))
                {
                    Vector2 localPivot = pivot - owners[cell].origin;
                    view.transform.localPosition = localPivot + Vector2.Scale(CellCenter(cell)-localPivot,view.transform.localScale);
                }
            }
            yield return new WaitForFixedUpdate();
        }
        // 긴 프레임 때문에 패널 시계가 뒤처졌으면 마지막 패널이 끝날 때까지 기다린다.
        if (moving.Length > 0) while (panelClock < panelEnd) yield return null;
        foreach (var cell in cells)
        {
            if (generations[cell] != tokens[cell]) continue;
            visualAnimations.Remove(cell);
            if (movingSet.Contains(cell)) { panels.Remove(cell); pool[cell].HidePanelOutline(); }
            pool[cell].SetAmount(1); pool[cell].transform.localPosition = CellCenter(cell); pool[cell].gameObject.SetActive(add); Collision(cell, add);
            unsettled.Remove(cell);
            if (!add) removing.Remove(cell);
            if (!add) active.Remove(cell);
        }
        if (add) AddSeams(moving);
        solidsDirty = true;
        RebuildTerrain();
        // 여러 묶음이 같은 프레임에 끝나도 연결 공간은 그 프레임의 LateUpdate가 한 번만 다시 구한다.
        roomSpaceDirty = true;
    }

    private void BeginEvents(Wave wave)
    {
        temporary.Clear(); eventAdded.Clear();
        foreach (var batch in wave.cellBatches) StartCoroutine(Batch(batch));
        foreach (var entry in wave.terrainEvents ?? Array.Empty<WaveTerrainEvent>()) StartCoroutine(Event(entry));
    }
    private IEnumerator Batch(WaveCellBatch batch)
    {
        if (batch.time > 0) yield return new WaitForSeconds(batch.time);
        batch = new WaveCellBatch { label = batch.label, time = batch.time, duration = batch.duration, hasAnimationPivot = batch.hasAnimationPivot, animationPivot = batch.animationPivot, lifetime = batch.lifetime, keepAfterWave = batch.keepAfterWave, cells = batch.cells.Where(c => !initial.Contains(c)).ToArray() };
        temporary.Add(batch);
        var rules=WaveRoomRulesSO.Default;
        if (batch.cells.Length > 0 && rules != null && FeedbackPlayer.Instance != null)
            FeedbackPlayer.Instance.Play(rules.platformSpawnFeedback, transform.TransformPoint((Vector2)batch.cells[0].position+Vector2.one*.5f));
        int outlineGroup = ++nextOutlineGroup;
        Vector2 pivot = batch.hasAnimationPivot ? batch.animationPivot : batch.cells.Length > 0
            ? new Vector2((batch.cells.Min(c=>c.position.x)+batch.cells.Max(c=>c.position.x)+1)*.5f,(batch.cells.Min(c=>c.position.y)+batch.cells.Max(c=>c.position.y)+1)*.5f) : Vector2.zero;
        foreach (var cell in batch.cells) { outlineGroups[cell] = outlineGroup; animationPivots[cell]=pivot; }
        // 묶음 등장음을 이미 냈으므로 패널 구동음은 겹치지 않는다(칸마다의 맞물림 소리는 난다).
        yield return Animate(batch.cells, true, batch.duration, batch.lifetime > 0 ? Time.time + batch.lifetime : 0, batch.keepAfterWave, false);
    }
    private IEnumerator Event(WaveTerrainEvent entry)
    {
        if (entry.time > 0) yield return new WaitForSeconds(entry.time);
        if (entry.custom) { if (entry.customPrefab != null) customObjects.Add(Instantiate(entry.customPrefab, transform)); yield break; }
        var positions = new HashSet<Vector2Int>(entry.cells);
        var cells = entry.operation == WaveTerrainOperation.Remove
            ? active.Where(c => positions.Contains(Vector2Int.FloorToInt((Vector2)transform.InverseTransformPoint(owners[c].parent.TransformPoint(CellCenter(c)))))).ToArray()
            : entry.cells.Select(p => new WaveMapCell { position = p, kind = entry.cellKind, style = entry.cellStyle }).ToArray();
        if (entry.operation == WaveTerrainOperation.Remove) persistent.ExceptWith(cells);
        else eventAdded.Add(cells.Where(c => !initial.Contains(c)).ToArray());
        yield return Animate(cells, entry.operation == WaveTerrainOperation.Add, entry.duration, entry.operation == WaveTerrainOperation.Add && entry.lifetime > 0 ? Time.time + entry.lifetime : 0, entry.operation == WaveTerrainOperation.Add && entry.keepAfterWave);
    }
    private void ClearCustom()
    {
        foreach (var item in customObjects) if (item != null) { item.SetActive(false); Destroy(item); }
        customObjects.Clear();
    }
    private void EndEvents()
    {
        StopAllCoroutines(); ClearPanels(); ClearCustom(); ClearGround();
        foreach (var row in removing.ToArray())
            if (generations.TryGetValue(row.Key, out var token) && token == row.Value)
            { active.Remove(row.Key); pool[row.Key].gameObject.SetActive(false); Collision(row.Key, false); solidsDirty = true; }
        removing.Clear();
        // 연출이 끝나지 않았던 칸만 제자리 모습·충돌로 되돌린다. 나머지 켜진 칸은 이미 그 상태다.
        foreach (var cell in unsettled)
            if (active.Contains(cell) && pool.TryGetValue(cell, out var view)) { view.SetAmount(1); view.transform.localPosition=CellCenter(cell); Collision(cell, true); }
        unsettled.Clear();
        Rebuild();
    }
    private void FixedUpdate()
    {
        if (expiry.Count == 0) return;
        // 같은 틱에 수명이 끝난 칸은 한 묶음으로 없앤다(패널 연출의 구동음·외곽선 갱신을 칸마다 반복하지 않는다).
        List<WaveMapCell> expired = null;
        // 예전 expiry.Where(...).ToArray()와 같은 조건·같은 순서(Dictionary 순회 순서)로 먼저 모은 뒤 지운다.
        // 순회 중에 Dictionary를 바꾸지 않도록 따로 모으는 것은 같고, 모을 곳만 재사용 목록으로 바꿔 매 틱 할당을 없앴다.
        expiredRows.Clear();
        foreach (var row in expiry)
            if (row.Value.time <= Time.time) expiredRows.Add(row);
        foreach (var row in expiredRows)
        {
            expiry.Remove(row.Key);
            if (active.Contains(row.Key) && generations.TryGetValue(row.Key, out var token) && token == row.Value.token)
                (expired ??= new List<WaveMapCell>()).Add(row.Key);
        }
        expiredRows.Clear();
        if (expired != null) StartCoroutine(Animate(expired.ToArray(), false, .55f));
    }
    private int GroupOf(Transform anchor) => anchor != null ? Array.IndexOf(groupAnchors, anchor) + 1 : 0;
    // 이 Transform이 셀 그룹(코스가 옮기는 지형 조각)이고 패널로 옮길 칸이 있는지.
    public bool CanRelocate(Transform anchor)
    {
        int group = GroupOf(anchor);
        return group > 0 && active.Any(c => c.group == group && IsPanel(c));
    }
    // 이 조각의 칸에 남아 있는 패널 연출을 제자리 모습으로 마친다. 조각 이동이 도중에 끊긴 뒤(코스가 열리다 닫힐 때) 부른다.
    public void SettleGroup(Transform anchor)
    {
        int group = GroupOf(anchor);
        if (group <= 0 || panels.Count == 0) return;
        bool settled = false;
        foreach (var cell in panels.Keys.Where(c => c.group == group).ToArray()) { SettlePanel(cell); settled = true; }
        if (settled) RefreshOutlines();
    }
    // 코스가 지형 조각(그룹 Transform)을 옮길 때 통째로 미끄러뜨리지 않고, 조각의 칸을 패널로 떼어 낸 뒤 옮긴 자리에 다시 끼운다.
    // snap은 조각을 목표 위치에 놓는 호출부의 동작이다(Kinematic 지형 이동). 화면 밖이거나 다른 지형에 묻히는 쪽은 연출 없이 넘어간다.
    public IEnumerator RelocateGroup(Transform anchor, Vector3 targetLocal, Action snap, float duration)
    {
        int group = GroupOf(anchor);
        var cells = group > 0 ? active.Where(c => c.group == group && IsPanel(c)).ToArray() : Array.Empty<WaveMapCell>();
        if (cells.Length == 0) { snap(); yield break; }
        // 이전 이동이 도중에 끊겼으면 제자리 모습에서 다시 시작한다.
        foreach (var cell in cells) if (panels.ContainsKey(cell)) SettlePanel(cell);
        Vector3 worldShift = anchor.parent != null ? anchor.parent.TransformVector(targetLocal - anchor.localPosition) : targetLocal - anchor.localPosition;
        Vector2 shift = transform.InverseTransformVector(worldShift);
        // 조각이 빠진 뒤 드러날 공간까지 배경·통창을 미리 넓힌다.
        ExpandBackdropFor(Solids(active, group, shift), WaveRoomState.PlayerStartAt(data, waves.currentWaveIndex));
        var others = Solids(active.Where(c => c.group != group));
        Rect view = VisibleArea(3f);
        bool Shown(WaveMapCell cell, Vector2 offset)
        {
            Vector2 point = RoomPoint(cell) + offset;
            return view.Contains(point) && !others.Contains(Vector2Int.FloorToInt(point));
        }
        var leaving = cells.Where(c => Shown(c, Vector2.zero)).ToArray();
        var arriving = cells.Where(c => Shown(c, shift)).ToArray();
        float part = leaving.Length > 0 && arriving.Length > 0 ? duration * .5f : duration;
        if (leaving.Length > 0)
        {
            float length = Mathf.Min(part, PanelDuration(leaving));
            SchedulePanels(leaving, false, length, WaveTerrainPanelMotion.SingleDuration);
            RefreshOutlines();
            yield return WaitPanels(length);
        }
        foreach (var cell in cells) if (panels.ContainsKey(cell)) SettlePanel(cell);
        snap();
        if (arriving.Length > 0)
        {
            float length = Mathf.Min(part, PanelDuration(arriving));
            SchedulePanels(arriving, true, length, WaveTerrainPanelMotion.SingleDuration);
            RefreshOutlines();
            yield return WaitPanels(length);
            foreach (var cell in arriving) if (panels.ContainsKey(cell)) SettlePanel(cell);
            AddSeams(arriving);
        }
        // 조각을 옮겨도 충돌 Tile은 그대로라 외곽선만 다시 맞춘다. 연결 공간은 코스의 모든 조각이 멈춘 뒤 한 번만 다시 구한다(TrackGroupMotion).
        RefreshOutlines();
        roomSpaceDirty = true;
    }
    private void FaceCenter(EnemyController enemy)
    {
        var layout = WaveRoomState.LayoutAt(data, waves.currentWaveIndex);
        if (layout.faceCenter) enemy.FacingUpdate(enemy.transform.position.x < transform.TransformPoint(layout.bounds.center).x ? 1 : -1);
    }
    public IEnumerator VanishCourseCells(Vector2 direction, float interval)
    {
        if (interval <= 0)
        {
            // 한꺼번에 없앨 때는 묶음마다 따로 예약하지 않는다(묶음 수만큼 외곽선·충돌·연결 공간을 되풀이해 한 프레임이 길어진다).
            // 한 번에 예약해도 칸마다 자기 묶음의 중심과 거리 범위로 시차를 잡으므로 묶음마다 번져 나가는 모습은 같다(SchedulePanels).
            var all = temporary.SelectMany(b => b.cells).ToArray();
            persistent.ExceptWith(all);
            if (all.Length > 0) StartCoroutine(Animate(all, false, .55f));
        }
        else
            foreach (var batch in temporary.OrderByDescending(b => b.cells.Length > 0 ? Vector2.Dot(b.cells[0].position, direction) : 0).ToArray())
            {
                StartCoroutine(Animate(batch.cells, false, .55f)); persistent.ExceptWith(batch.cells);
                yield return new WaitForSeconds(interval);
            }
        yield return new WaitForSeconds(.55f); temporary.Clear();
    }
    // ───────────── 추격 분쇄기가 삼키는 생성 발판 ─────────────
    // 분쇄기(ChasingGrinder)는 지금 Wave가 시간에 따라 만든 발판(cellBatches)과 지형 추가 이벤트가 놓은 칸만 간다.
    // Wave의 처음 지형(초기 칸)과 방의 기본 지형(바닥·벽)은 건드리지 않는다.
    // 갈린 칸은 켜진 칸 목록에서 빠지므로 Wave가 끝날 때의 소멸 연출·다음 Wave 준비에서는 이미 없는 칸으로 다뤄진다.

    /// <summary>지금 Wave가 시간에 따라 만든 발판 칸 가운데 켜져 있는 것을 모은다(분쇄기가 갈 수 있는 칸).</summary>
    public void CollectGrindable(List<WaveMapCell> cells)
    {
        cells.Clear();
        foreach (var batch in temporary)
            foreach (var cell in batch.cells)
                if (active.Contains(cell) && !removing.ContainsKey(cell)) cells.Add(cell);
        // 지형 추가 이벤트의 칸. 같은 칸을 시간 생성 발판이 다시 놓았을 수 있으므로 겹치면 한 번만 넣는다.
        int batched = cells.Count;
        foreach (var added in eventAdded)
            foreach (var cell in added)
                if (active.Contains(cell) && !removing.ContainsKey(cell) && (batched == 0 || cells.IndexOf(cell, 0, batched) < 0)) cells.Add(cell);
    }
    /// <summary>칸 중심의 월드 좌표. 이 지형이 미리 만들어 둔 칸에만 쓴다.</summary>
    public Vector2 CellWorldCenter(WaveMapCell cell) => owners[cell].parent.TransformPoint(CellCenter(cell));
    /// <summary>
    /// 분쇄기에 닿았거나 갈리는 칸의 그림만 흔들고 어둡게 한다(offset: 칸 크기 기준 위치 어긋남, brightness: 1이 제 밝기).
    /// 충돌과 덩어리 외곽선은 그대로다. 켜져 있는 칸은 칸(덩어리 외곽선을 빌려 준 칸일 수 있다)을 제자리에 두고 그림만 흔들고,
    /// 갈려 나온 조각은 자기 테두리와 함께 흔든다. 패널로 움직이거나 사라지는 중인 칸은 그 연출이 그림을 다루므로 건드리지 않는다.
    /// </summary>
    public void PoseGrinding(WaveMapCell cell, Vector2 offset, float brightness)
    {
        if (!pool.TryGetValue(cell, out var view) || panels.ContainsKey(cell) || removing.ContainsKey(cell)) return;
        if (!active.Contains(cell))
        {
            if (ground.TryGetValue(cell, out bool shown) && shown) view.SetPanelPose((Vector3)(CellCenter(cell) + offset), 0f, 1f, brightness);
            return;
        }
        view.SetPanelPose((Vector3)CellCenter(cell), 0f, 1f, brightness);
        if (view.image == null) return;
        if (!grindingImages.TryGetValue(cell, out var rest)) grindingImages[cell] = rest = view.image.transform.localPosition;
        view.image.transform.localPosition = rest + (Vector3)offset;
    }
    /// <summary>PoseGrinding으로 흔든 칸의 그림을 제자리·제 밝기로 되돌린다(분쇄기가 닿았다가 물러난 칸).</summary>
    public void SettleGrinding(WaveMapCell cell)
    {
        if (!pool.TryGetValue(cell, out var view)) return;
        SettleImage(cell, view);
        if (!active.Contains(cell) || panels.ContainsKey(cell)) return;
        view.SetAmount(1); view.transform.localPosition = CellCenter(cell);
    }
    // 켜진 칸을 흔들 때 옮긴 그림을 원래 자리로 돌린다.
    private void SettleImage(WaveMapCell cell, WaveTerrainCellView view)
    {
        if (!grindingImages.TryGetValue(cell, out var rest)) return;
        grindingImages.Remove(cell);
        if (view != null && view.image != null) view.image.transform.localPosition = rest;
    }
    /// <summary>
    /// 분쇄기가 삼킨 생성 칸을 지형에서 뺀다. 충돌과 덩어리 외곽선에서 빠지고, 그림은 HideGround를 부를 때까지 한 칸 조각으로 남는다(분쇄 날 사이로 보인다).
    /// 이미 갈렸거나, 켜져 있지 않거나, 사라지는 중인 칸이면 false다. 외곽선과 충돌 형상은 이 프레임의 LateUpdate가 한 번에 다시 만든다.
    /// </summary>
    public bool Grind(WaveMapCell cell)
    {
        if (ground.ContainsKey(cell) || !active.Contains(cell) || removing.ContainsKey(cell) || !pool.TryGetValue(cell, out var view)) return false;
        // 이 칸의 등장 연출과 수명이 남아 있으면 여기서 끊는다(순번을 올리면 진행 중인 연출이 이 칸을 건너뛴다).
        // 수명은 기억해 두었다가 되살릴 때 다시 건다.
        if (panels.ContainsKey(cell)) SettlePanel(cell);
        SettleImage(cell, view);
        generations[cell] = generations.TryGetValue(cell, out int token) ? token + 1 : 1;
        if (expiry.TryGetValue(cell, out var expires)) groundExpiry[cell] = expires.time;
        visualAnimations.Remove(cell); expiry.Remove(cell); unsettled.Remove(cell);
        active.Remove(cell);
        view.SetAmount(1); view.transform.localPosition = CellCenter(cell);
        Collision(cell, false);
        ground[cell] = true; groundChannels.Add(owners[cell]); groundOutlines.Add(cell); groundDirty = true;
        return true;
    }
    /// <summary>갈린 칸의 그림을 끈다(분쇄기 몸체 뒤로 완전히 들어갔을 때).</summary>
    public void HideGround(WaveMapCell cell)
    {
        if (!ground.TryGetValue(cell, out bool shown) || !shown) return;
        ground[cell] = false;
        if (!pool.TryGetValue(cell, out var view)) return;
        view.HidePanelOutline(); view.SetAmount(1); view.transform.localPosition = CellCenter(cell); view.gameObject.SetActive(false);
    }
    /// <summary>
    /// 분쇄기가 간 칸을 모두 되살린다(플레이어가 분쇄기에 닿아 구간을 처음부터 다시 시작할 때). 되살린 칸 수를 돌려준다.
    /// 수명이 있던 칸은 원래 사라질 시각을 다시 건다(이미 지났으면 곧바로 사라지기 시작한다).
    /// </summary>
    public int RestoreGround()
    {
        int count = 0;
        foreach (var cell in ground.Keys)
        {
            if (!pool.TryGetValue(cell, out var view)) continue;
            view.HidePanelOutline(); view.gameObject.SetActive(true); view.SetAmount(1); view.transform.localPosition = CellCenter(cell);
            active.Add(cell); Collision(cell, true); groundChannels.Add(owners[cell]);
            if (groundExpiry.TryGetValue(cell, out float expiresAt)) expiry[cell] = (expiresAt, generations.TryGetValue(cell, out int token) ? token : 0);
            count++;
        }
        ground.Clear(); groundOutlines.Clear(); groundExpiry.Clear();
        if (count > 0) groundDirty = true;
        return count;
    }
    public int GroundCount => ground.Count;
    // 갈린 칸이 같은 Wave에서 다시 놓이면(같은 칸을 다시 만드는 묶음·지형 추가) 갈린 기록을 버리고 일반 칸으로 돌아가게 한다.
    private void ForgetGround(WaveMapCell cell)
    {
        if (!ground.Remove(cell)) return;
        groundOutlines.Remove(cell); groundExpiry.Remove(cell);
        if (pool.TryGetValue(cell, out var view)) view.HidePanelOutline();
    }
    // Wave가 끝나거나 처음부터 다시 시작하면 갈린 칸 기록을 버린다. 조각으로 남아 있던 그림은 끄고, 흔들던 그림은 제자리로 돌린다.
    private void ClearGround()
    {
        foreach (var row in ground)
            if (row.Value && pool.TryGetValue(row.Key, out var view)) { view.HidePanelOutline(); view.SetAmount(1); view.transform.localPosition = CellCenter(row.Key); view.gameObject.SetActive(false); }
        foreach (var row in grindingImages)
            if (pool.TryGetValue(row.Key, out var view) && view.image != null) view.image.transform.localPosition = row.Value;
        ground.Clear(); groundChannels.Clear(); groundOutlines.Clear(); groundExpiry.Clear(); grindingImages.Clear(); groundDirty = false;
    }
    // 갈리거나 되살아난 칸의 덩어리 외곽선과 충돌 형상을 다시 만든다. 충돌은 그 칸이 속한 채널만 다시 만든다(수천 칸짜리 기본 지형은 건드리지 않는다).
    // 발판이 사라져도 방의 연결 공간(카메라·배경 범위)은 그대로이므로 다시 구하지 않는다.
    private void RebuildGround()
    {
        groundDirty = false;
        RefreshOutlines();
        // 덩어리 외곽선에서 빠진 조각은 자기 테두리를 그린다(덩어리 외곽선을 다시 만든 뒤에 켜야 빌려 쓰던 선이 꺼지지 않는다).
        foreach (var cell in groundOutlines)
            if (ground.TryGetValue(cell, out bool shown) && shown && pool.TryGetValue(cell, out var view))
            {
                view.ShowPanelOutline(null, 0f, view.outlineWidth, Style(cell).sortingOrder);
                view.SetPanelOutline(1f);
            }
        groundOutlines.Clear();
        foreach (var channel in groundChannels)
        {
            if (channel.collider != null && channel.collider.isActiveAndEnabled) channel.collider.ProcessTilemapChanges();
            if (channel.composite != null && channel.composite.gameObject.activeInHierarchy && channel.composite.generationType == CompositeCollider2D.GenerationType.Manual) channel.composite.GenerateGeometry();
        }
        groundChannels.Clear();
    }
    public Bounds LocalBounds(Transform source)
    {
        int group = GroupOf(source);
        var cells = active.Where(c => c.group == group).ToArray();
        if (cells.Length == 0) return new Bounds(Vector3.zero, Vector3.zero);
        Vector2 origin = group > 0 ? data.cellMap.groups[group - 1].origin : Vector2.zero;
        Vector2 min = cells[0].position, max = min + Vector2.one;
        foreach (var cell in cells) { min = Vector2.Min(min, cell.position); max = Vector2.Max(max, cell.position + Vector2.one); }
        return new Bounds((min + max) * .5f - origin, max - min);
    }
    private void OnDestroy()
    {
        transitBackdrop?.Release();
        if (waves != null) { waves.WavesReset -= ResetMap; waves.WaveStarted -= BeginEvents; waves.WaveEnded -= EndEvents; waves.EnemySpawned -= FaceCenter; }
        if (oneWayTile != null) Destroy(oneWayTile);
    }
}
