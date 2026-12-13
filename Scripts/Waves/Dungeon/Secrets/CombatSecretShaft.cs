using System;
using System.Collections;
using System.Collections.Generic;
using Unity.Cinemachine;
using UnityEngine;

/// <summary>
/// 파란 통로를 따라 방과 방 사이를 끊김 없이 옮기는 연출.
/// 1) 잠금해제장치 바닥 해치 → Pioneer 보스방(RunFreeFallDescent): Player만 떨어져 바닥에 내리꽂힌다.
/// 2) Pioneer 우측 승강기 홀 ↔ Lobby(RunElevatorRide): 같은 통로를 케이지를 타고 오르내린다.
///
/// 두 연출이 함께 쓰는 화면 규칙
/// - 통로(CombatSecretChute)는 출발할 때부터 도착할 때까지 끊기지 않는다. 무늬는 월드에 붙어 있고, 어두운 구간에서 방 준비를 기다릴 때만
///   Player·카메라를 제자리에 둔 채 무늬를 같은 속도로 흘린다(제자리 이동).
/// - 통로 양옆의 어두운 공간에는 전투훈련 엘리베이터의 급속상승(FieldElevatorRide)과 같은 구조물 보와 속도 잔상을 그린다. 하강은 위로, 상승은 아래로 흐른다.
/// - 방은 화면 전체가 지형 밖 암흑 구간에 있을 때만 바꾼다. 도착 방을 모두 준비한 뒤에 실제 거리를 좁히므로 지형은 화면 끝에서부터 이어져 들어온다.
///   화면을 덮었다가 걷는 페이드는 쓰지 않는다.
/// </summary>
[DefaultExecutionOrder(98)]
public sealed class CombatSecretShaft : MonoBehaviour
{
    public enum Phase
    {
        Idle,
        Boarding,
        Ascending,
        Descending,
        Rush,
        Holding,
        Arriving,
        Landing,
    }

    public const float AccelerationSeconds = 1.55f;
    // 어두운 구간의 최소 급속 이동 시간(방 준비가 더 일찍 끝나도 이만큼은 지난다).
    public const float RushSeconds = 1.75f;
    private const float RushRampSeconds = 0.4f;
    // 물리 낙하를 이어받아 통로 가운데로 모으는 시간.
    private const float FallSettleSeconds = 0.72f;
    // 도착 방 준비가 끝난 뒤 최고 속도로 다가가는 최소 시간.
    private const float ApproachSeconds = 0.4f;
    public const float ArrivalSeconds = 1.50f;
    public const float SlamArrivalSeconds = 1.05f;
    private const float BlendOutWaitSeconds = 1.15f;
    // 방 카메라의 화면에서 이동 카메라의 화면으로 옮겨 가는 시간.
    private const float FallTakeoverSeconds = 0.5f;
    private const float LiftTakeoverSeconds = 0.9f;
    private const float LoadingLimitSeconds = 30f;
    private const float ChuteGlowSeconds = 0.3f;

    // 해치 구덩이(OpenPitVisual)와 같은 정렬. 승강기는 CombatSecretLift.RideChuteOrder를 쓴다.
    private const int HatchChuteOrder = -30;
    private const int DarknessOrder = 31998, RushOrder = 31999;
    // 양옆 구조물 보 간격. 4개마다 굵은 보가 온다.
    private const float SideBeamSpacing = 3f;
    // 보와 화살표(2.2칸 간격) 무늬가 함께 반복되는 길이.
    private const float PatternPeriod = 132f;
    // 흔들림으로 화면이 벗어나는 만큼의 여유(칸).
    private const float ViewMargin = 0.8f;
    private const float SurroundHalfSpan = 26f;
    private const float BackingHalfWidth = 48f, BackingDepth = 140f;

    [Header("카메라·표시")]
    [SerializeField] private CinemachineCamera rideCamera;
    [SerializeField] private Transform cameraAnchor;
    [SerializeField, Tooltip("이동 카메라의 방 밖 독립 Confiner 상자(RoomViewRules가 출발 방 경계에 카메라를 묶지 않도록 보장)")]
    private BoxCollider2D rideBounds;
    [SerializeField] private Transform carHolder;
    [SerializeField, Tooltip("지형 밖으로 비치는 방 배경을 가리는 검정 판")] private MeshFilter exteriorFill;
    [SerializeField, Tooltip("양옆 급속 이동 잔상 재질. 정점색을 그대로 쓰는 단색 재질이어야 한다")] private Material rushMaterial;

    [Header("이동·카메라 수치")]
    [SerializeField, Min(1f)] private float cruiseSpeed = 18f;
    [SerializeField, Min(0.05f)] private float boardTime = 0.38f;
    [SerializeField, Min(0f)] private float spinUpTime = 0.32f;
    [SerializeField, Min(0f)] private float landingSettle = 0.22f;
    [SerializeField, Min(0f)] private float sideMargin = 0.12f, topMargin = 0.12f;
    [SerializeField, Min(1f)] private float rideLens = 7f;
    [SerializeField] private int ridePriority = 60;
    [SerializeField] private int idlePriority = -1;
    [SerializeField, Tooltip("자유낙하 시 아래 시야를 열어 두는 카메라 오프셋")] private float descentLookY = -1.2f;
    [SerializeField, Tooltip("승강기 탑승 시 카메라 높이 오프셋")] private float carLookY = 2.6f;
    [SerializeField, Min(0.5f), Tooltip("승강기가 정박대까지 이만큼 남았을 때부터 도착 방 화면으로 맞춘다")] private float framingStart = 9.5f;
    [SerializeField, Min(0.5f), Tooltip("레일 소리 간격(칸)")] private float beamSpacing = 4f;

    [Header("소리·흔들림")]
    [SerializeField] private SoundOptions spinUpSound;
    [SerializeField] private SoundOptions motorLoop;
    [SerializeField] private SoundOptions railTick;
    [SerializeField, Min(0f)] private float rideShake = 0.11f;

    public static CombatSecretShaft ActiveRide { get; private set; }

    public Phase CurrentPhase { get; private set; } = Phase.Idle;
    public bool IsRiding { get; private set; }
    public bool HasSwitchedRoom { get; private set; }
    public bool WavesBegun { get; private set; }
    public bool LoadingPanelHidden { get; private set; }
    public float ShaftDarkness { get; private set; }
    public float FallSpeed { get; private set; }
    public float ArrivalStartSpeed { get; private set; }
    public float ArrivalImpactSpeed { get; private set; }
    public float LandingY { get; private set; }
    public bool WindUpward { get; private set; }
    public float CameraMovedDistance { get; private set; }
    /// <summary>카메라를 넘겨받은 뒤 화면에 걸린 통로를 한 프레임도 빠뜨리지 않았는지.</summary>
    public bool BlueChuteMaintained => ChuteFrames > 0 && ChuteGapFrames == 0;
    public int ChuteFrames { get; private set; }
    public int ChuteGapFrames { get; private set; }
    public bool BlendPreserved { get; private set; }
    public FieldElevatorSurround Surround => surround;
    public CombatSecretChute Chute => chute;
    public FieldElevatorCar ActiveCar => car;
    public Transform CarHolder => carHolder != null ? carHolder : transform;

    private struct SavedSorting
    {
        public Renderer renderer;
        public int layerId;
        public int order;
    }

    private CombatSecretEventSO settings;
    private PlayerController player;
    private RaycastMotor2D motor;
    private Room targetRoom;
    private TrainingRoomHost host;
    private FieldElevatorCar car;
    private IEnumerator<object> staging;

    private CinemachineCamera departingCamera;
    private bool disabledDepartingCamera;
    private Vector2 takeoverOffset;
    private float takeoverLens, takeoverElapsed, takeoverSeconds;
    private bool cutsIntoRide;
    private Vector3 lastTrackedCameraPos;
    private bool hasLastCameraPos;

    private Rect previousArea, currentArea;
    private double sampleTime;
    private float playerAboveFloor = 0.75f;
    private Rect interior;
    private Vector2 trainingOffset;
    private float peakSpeed, shaftUrgency, arrivalProgress;
    private float railDistance, rushScroll;
    private bool liftMode, liftAscending;
    private bool followingCar;

    // 통로. depart·arrive는 출발 방과 도착 방에서 통로가 열리는 자리다.
    private CombatSecretPort depart, arrive;
    private CombatSecretChute chute;
    private GameObject openPit;
    private bool openPitReplaced;
    private float chutePatternY, chuteGlow;
    // 제자리 이동 속도(0이면 실제로 움직인다)와 무늬를 흘려 둔 시각.
    private float virtualSpeed;
    private double virtualClock;
    private bool virtualEnding;
    private bool arrivalReady;
    private float? departViewBottom;

    private bool ownsUi, previousPause;
    private bool suppressOwned, previousSuppress;
    private bool confined;
    private readonly List<RoomBgmPlayer> mutedBgm = new();
    private readonly List<SavedSorting> boostedPlayerRenderers = new();
    private SoundHandle loop;
    private CinemachineImpulseManager.ImpulseEvent shake;
    private CinemachineImpulseListener rideImpulse;
    private float impulseGain, motorPitch, motorVolume;

    private Mesh fillMesh, darkMesh, rushMesh;
    private MeshRenderer fillRenderer, darkRenderer, rushRenderer;
    private Transform shaftVisuals;
    private readonly List<Vector3> fillVertices = new(8);
    private readonly List<int> fillTriangles = new(12);
    private readonly List<Vector3> rushVertices = new(1024);
    private readonly List<Color> rushColors = new(1024);
    private readonly List<int> rushTriangles = new(2048);
    private FieldElevatorSurround surround;
    private CombatSecretLift sourceLift, destLift;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() => ActiveRide = null;

    private void Awake()
    {
        EnsureComponents();
        if (rideCamera != null)
        {
            rideCamera.Priority = idlePriority;
            if (rideCamera.TryGetComponent(out rideImpulse)) impulseGain = rideImpulse.Gain;
        }
    }

    private void EnsureComponents()
    {
        if (carHolder == null)
        {
            var holder = new GameObject("CarHolder");
            holder.transform.SetParent(transform, false);
            carHolder = holder.transform;
        }
        if (cameraAnchor == null)
        {
            var anchor = new GameObject("CameraAnchor");
            anchor.transform.SetParent(transform, false);
            cameraAnchor = anchor.transform;
        }
        if (rideBounds == null)
        {
            var boundsGo = new GameObject("RideBounds");
            boundsGo.transform.SetParent(transform, false);
            rideBounds = boundsGo.AddComponent<BoxCollider2D>();
            rideBounds.isTrigger = true;
            rideBounds.size = new Vector2(120f, 320f);
        }
        if (rideCamera != null)
        {
            rideCamera.Target.TrackingTarget = cameraAnchor;
            rideCamera.LookAt = null;
            var confiner = rideCamera.GetComponent<CinemachineConfiner2D>()
                ?? rideCamera.gameObject.AddComponent<CinemachineConfiner2D>();
            confiner.BoundingShape2D = rideBounds;
            confiner.InvalidateBoundingShapeCache();
        }
    }

    // 이동 카메라를 가두지 않을 만큼 넓은 상자를 center 둘레에 놓는다.
    private void SetRideBoundsAround(Vector2 center)
    {
        if (rideBounds == null) return;
        var t = rideBounds.transform;
        t.position = new Vector3(center.x, center.y, t.position.z);
        t.rotation = Quaternion.identity;
        rideBounds.offset = Vector2.zero;
        var scale = t.lossyScale;
        rideBounds.size = new Vector2(180f / Mathf.Max(0.0001f, Mathf.Abs(scale.x)), 360f / Mathf.Max(0.0001f, Mathf.Abs(scale.y)));
        Physics2D.SyncTransforms();
        var confiner = rideCamera != null ? rideCamera.GetComponent<CinemachineConfiner2D>() : null;
        if (confiner != null) confiner.InvalidateBoundingShapeCache();
    }

    // ===================== 1. 잠금해제 바닥 해치 → 고속 자유낙하 → Pioneer 보스방 =====================

    internal IEnumerator RunFreeFallDescent(RoomTransitionContext context, CombatSecretEventSO asset, Room room,
        PlayerController rider, Vector3 hatchFloor, float initialFallSpeed, GameObject pitVisual)
    {
        BeginRide(asset, room, rider, lift: false, ascending: false);
        bool completed = false;
        try
        {
            if (player == null || motor == null || room == null || host == null || host.entryPoint == null)
                yield break;

            // ---- 1. 준비: 물리 낙하 중이던 위치·속도를 그대로 이어받고, 해치가 그려 둔 구덩이 통로를 같은 자리에서 이어 그린다 ----
            CurrentPhase = Phase.Descending;
            HoldPlayer();
            peakSpeed = Mathf.Max(RushSpeed(), initialFallSpeed);
            transform.position = new Vector3(hatchFloor.x, player.transform.position.y, transform.position.z);
            depart = CombatSecretPort.Hatch(hatchFloor);
            openPit = pitVisual;
            CreateShaftVisuals(HatchChuteOrder, 1f);
            // 구덩이 그림의 양옆 검정 판을 더 깊이까지 늘린 것과 같다(지형 외곽선·바닥 음영 위).
            BuildBacking(2, 0f,
                Rect.MinMaxRect(depart.axisX - BackingHalfWidth, depart.edgeY - BackingDepth, depart.axisX - CombatSecretChute.HalfWidth, depart.edgeY),
                Rect.MinMaxRect(depart.axisX + CombatSecretChute.HalfWidth, depart.edgeY - BackingDepth, depart.axisX + BackingHalfWidth, depart.edgeY));
            SetRideBoundsAround(player.transform.position);
            ConfinePlayer(Vector2.down * initialFallSpeed);
            TakeoverCamera(FallTakeoverSeconds, Vector2.down * initialFallSpeed);
            StartRideAudio(player.transform);

            // ---- 2. 속도를 끊지 않고 통로 가운데로 모으며 양옆 급속 하강 연출을 켠다 ----
            float startX = currentArea.center.x;
            float startSpeed = Mathf.Clamp(initialFallSpeed, 14f, peakSpeed);
            for (var step = Travel(FallSettleSeconds,
                t => -(startSpeed * t + 0.5f * (peakSpeed - startSpeed) * t * t) * FallSettleSeconds,
                t => SetRushEffects(0.55f * Smooth(t)),
                t => Mathf.Lerp(startX, depart.axisX, Smooth(t))); step.MoveNext();)
                yield return step.Current;

            // ---- 3. 출발 지형이 화면을 완전히 벗어날 때까지 실제로 떨어지며 급속 하강으로 올린다 ----
            for (var step = RushUntilDark(0.55f); step.MoveNext();) yield return step.Current;

            // ---- 4. 암흑 구간: 통로 안을 계속 떨어지면서 보스방을 미리 준비한다 ----
            double rushStarted = Time.timeAsDouble;
            BeginVirtualTravel(-peakSpeed);
            for (var step = StageTarget(context); step.MoveNext();) yield return step.Current;
            SwitchToPioneer(context);
            for (var step = HoldUntilLoaded(rushStarted); step.MoveNext();) yield return step.Current;

            // ---- 5. 도착 지형을 화면 밖에서 모두 이어 놓은 뒤 실제 거리를 좁힌다 ----
            LandingY = ResolveLandingY(host.entryPoint.position);
            PrepareRockEdge(host.Content != null ? host.Content.GetComponent<WaveCellTerrain>() : null, arrive);
            arrivalReady = true;
            // 준비로 길어진 프레임이 실제 접근에 섞이지 않게 두 프레임 더 흘린 뒤 출발한다.
            yield return null;
            yield return null;
            virtualEnding = true;
            CurrentPhase = Phase.Rush;
            float approach = Mathf.Max(0f, currentArea.yMin - LandingY - SlamDistance());
            for (var step = Travel(approach / peakSpeed, t => -approach * t); step.MoveNext();)
                yield return step.Current;

            // ---- 6. 천장 지형 속 통로 → 열린 도착 해치 → 바닥까지 감속 없이 가속해 내리꽂힌다 ----
            CurrentPhase = Phase.Arriving;
            float drop = Mathf.Max(0.5f, currentArea.yMin - LandingY);
            ArrivalStartSpeed = 0f;
            ArrivalImpactSpeed = 0f;
            for (var step = Travel(SlamArrivalSeconds,
                t => -drop * SlamFallCurve(t),
                t =>
                {
                    arrivalProgress = t;
                    float downSpeed = Mathf.Abs(FallSpeed);
                    if (ArrivalStartSpeed <= 0f && downSpeed > 0.01f) ArrivalStartSpeed = downSpeed;
                    ArrivalImpactSpeed = downSpeed;
                }); step.MoveNext();)
                yield return step.Current;

            // ---- 7. 착지: 강한 바닥 내리꽂힘 충격·흔들림 → 구속·정렬·카메라·HUD 복원 → 즉시 Pioneer 전투 시작 ----
            CurrentPhase = Phase.Landing;
            SetRushEffects(0f);
            FallSpeed = 0f;
            StopMotor();
            EndShake();
            PlayLanding(player.transform.position, heavySlam: true);
            for (float t = 0f; t < landingSettle; t += Time.deltaTime) yield return null;

            ReleaseToArenaAndBeginFight();
            completed = true;
            StartCoroutine(FinishAfterSurroundRetire());
        }
        finally
        {
            if (!completed) CleanupInterrupted();
        }
    }

    // SlamFallCurve의 시작 속도(0.68)가 최고 속도와 같아지는 낙하 거리. 감속 없이 가속 내리꽂힘으로 이어진다.
    private float SlamDistance() => peakSpeed * SlamArrivalSeconds / 0.68f;

    private void SwitchToPioneer(RoomTransitionContext context)
    {
        SwitchRoom(context, holdWaves: true);

        CombatSecretArena arena = null;
        if (targetRoom.ContentRoot != null && !targetRoom.ContentRoot.TryGetComponent(out arena))
        {
            arena = targetRoom.ContentRoot.AddComponent<CombatSecretArena>();
            arena.Configure(settings, targetRoom, false);
        }
        ResetArrivalTerrain();

        interior = InteriorRect();
        Vector2 entry = host.entryPoint.position;
        LandingY = interior.yMin + 0.012f;
        arrive = arena != null && arena.ArrivalHatch != null
            ? arena.ArrivalHatch.Port
            : CombatSecretPort.Above(entry.x, interior.yMax, arena != null ? arena.RockTopY : interior.yMax + 12f);

        // Player·구속·CameraAnchor·Main Camera를 보스방 천장 위 암흑 구간으로 한 번에 옮긴다(중간 끊김·유실 0).
        RelocateAtomically(new Vector2(entry.x, LandingY + HoldDistance(SlamDistance())));
        SetRideBoundsAround(new Vector2(entry.x, LandingY));
    }

    // ===================== 2. Pioneer 우측 확장 방 ↔ Lobby 원형 승강기 실시간 왕복 =====================

    internal IEnumerator RunElevatorRide(RoomTransitionContext context, CombatSecretEventSO asset, Room room,
        PlayerController rider, CombatSecretLift fromLift, bool toLobby)
    {
        BeginRide(asset, room, rider, lift: true, ascending: toLobby);
        sourceLift = fromLift;
        float sign = toLobby ? 1f : -1f;
        var travelPanel = toLobby ? FieldElevatorCar.PanelMode.Up : FieldElevatorCar.PanelMode.Down;

        bool completed = false;
        try
        {
            if (player == null || motor == null || room == null || sourceLift == null)
                yield break;

            // ---- 1. 준비·탑승: 케이지 안쪽으로 정렬 후 케이지 문 + 외문 애니메이션·효과음으로 닫기 ----
            CurrentPhase = Phase.Boarding;
            HoldPlayer();
            peakSpeed = RushSpeed();
            Vector3 departFloor = sourceLift.transform.position;
            transform.position = new Vector3(departFloor.x, departFloor.y, transform.position.z);
            car = sourceLift.DetachCarForRide(CarHolder);
            if (car != null)
            {
                car.transform.position = new Vector3(departFloor.x, departFloor.y, car.transform.position.z);
                SetCarCable(sourceLift);
            }

            // 승강기에 남겨 둔 통로를 같은 밝기로 이어받는다. 지형 밖으로 이어지는 부분은 화면에 들어오기 전에 만들어 둔다.
            depart = sourceLift.ShaftPort;
            CreateShaftVisuals(CombatSecretLift.RideChuteOrder, sourceLift.ShaftGlow);
            sourceLift.HideShaft();
            if (toLobby)
            {
                var arena = sourceLift.GetComponentInParent<CombatSecretArena>();
                PrepareRockEdge(arena != null ? arena.Terrain : null, depart);
                // 홀에서는 바닥 지형 아래가 보이지 않게 출발할 때까지 방 카메라 범위를 지킨다.
                if (TryGetCameraBox(RoomManager.Instance != null ? RoomManager.Instance.CurrentRoom : null, out var box))
                    departViewBottom = box.yMin;
            }
            else PrepareFloorEdge(depart);
            SetRideBoundsAround(departFloor);
            ConfinePlayer(Vector2.zero);
            TakeoverCamera(LiftTakeoverSeconds, Vector2.zero);

            var startFeet = new Vector2(currentArea.center.x, currentArea.yMin);
            var carFeet = new Vector2(departFloor.x, departFloor.y);
            for (var step = Haul(startFeet, carFeet, boardTime); step.MoveNext();)
                yield return step.Current;
            followingCar = true;

            // 케이지 격자 문 닫힘(AnimationClip + PlayCarCue 소리) & 외문 닫힘
            sourceLift.SetRideAlarm(true);
            if (car != null) car.SetDoors(false);
            var closeOuter = StartCoroutine(sourceLift.AnimateOuterDoors(false, true));
            for (float t = 0f; t < 0.75f && car != null && !(t > 0.05f && car.DoorsSettled); t += Time.deltaTime)
                yield return null;
            yield return closeOuter;

            // ---- 2. 출발 준비: 통로 점등·경고등·화살표·구동음·모터음·흔들림·BGM 감쇠 ----
            chuteGlow = 1f;
            if (car != null)
            {
                car.SetBeacons(true);
                car.SetPanel(travelPanel);
            }
            StartRideAudio(car != null ? car.transform : player.transform);
            for (float t = 0f; t < spinUpTime; t += Time.deltaTime) yield return null;

            // ---- 3. 가속 출발(Lobby행 상승 / Pioneer행 하강): 천장·바닥 지형 속 통로를 그대로 지나간다 ----
            CurrentPhase = toLobby ? Phase.Ascending : Phase.Descending;
            float accelerate = peakSpeed * AccelerationSeconds;
            for (var step = Travel(AccelerationSeconds, t => sign * accelerate * RampDistance(t),
                t => SetRushEffects(0.55f * Smooth(t))); step.MoveNext();)
                yield return step.Current;
            for (var step = RushUntilDark(0.55f); step.MoveNext();) yield return step.Current;

            // ---- 4. 암흑 구간: 통로 안을 계속 달리면서 도착 방을 준비한다 ----
            double rushStarted = Time.timeAsDouble;
            BeginVirtualTravel(sign * peakSpeed);
            if (!toLobby)
                for (var step = StageTarget(context); step.MoveNext();) yield return step.Current;
            SwitchForLiftRide(context, toLobby);
            for (var step = HoldUntilLoaded(rushStarted); step.MoveNext();) yield return step.Current;
            if (!toLobby && targetRoom.ContentRoot != null && targetRoom.ContentRoot.TryGetComponent(out CombatSecretArena revisitArena))
            {
                for (var step = revisitArena.PrepareRightRoom(); step.MoveNext();) yield return step.Current;
                revisitArena.EnsureRightRoomOpened();
                PrepareRockEdge(revisitArena.Terrain, arrive);
            }
            else PrepareFloorEdge(arrive);
            arrivalReady = true;
            yield return null;
            yield return null;
            virtualEnding = true;

            // ---- 5. 최고 속도로 다가가 같은 속도에서 감속하며 정박대에 멈춘다 ----
            CurrentPhase = Phase.Rush;
            float remaining = LandingY - currentArea.yMin;
            float approach = sign * Mathf.Max(0f, Mathf.Abs(remaining) - LiftArrivalDistance());
            for (var step = Travel(Mathf.Abs(approach) / peakSpeed, t => approach * t); step.MoveNext();)
                yield return step.Current;

            CurrentPhase = Phase.Arriving;
            float arrivalDelta = LandingY - currentArea.yMin;
            for (var step = Travel(ArrivalSeconds,
                t => arrivalDelta * BrakeCurve(t),
                t =>
                {
                    arrivalProgress = t;
                    SetRushEffects(1f - Smooth(t));
                }); step.MoveNext();)
                yield return step.Current;

            // ---- 6. 착지: 충격음·흔들림·먼지·완충기 반동 → 케이지 도킹 → 문 열림 애니메이션·효과음 ----
            CurrentPhase = Phase.Landing;
            SetRushEffects(0f);
            FallSpeed = 0f;
            StopMotor();
            EndShake();
            Vector3 dockPos = destLift != null ? destLift.transform.position : new Vector3(currentArea.center.x, LandingY, 0f);
            PlayLanding(dockPos);
            if (car != null)
            {
                car.PlayLandingDust();
                car.SetBeacons(false);
                car.SetPanel(FieldElevatorCar.PanelMode.Idle);
            }
            if (destLift != null) destLift.KickBuffers();

            for (float t = 0f; t < landingSettle; t += Time.deltaTime) yield return null;

            followingCar = false;
            var dockedCar = car;
            if (destLift != null)
            {
                destLift.DockArrivedCar(dockedCar);
                car = null; // destLift가 소유권을 인계받음
            }

            if (dockedCar != null) dockedCar.SetDoors(true);
            if (destLift != null) yield return destLift.AnimateOuterDoors(true, true);
            for (float t = 0f; t < 0.75f && dockedCar != null && !(t > 0.05f && dockedCar.DoorsSettled); t += Time.deltaTime)
                yield return null;
            // 10차: 도착해 문을 연 뒤 Player가 승강기에서 내리면 다시 자동으로 문이 닫히도록 예약한다.
            if (destLift != null) destLift.MarkCloseAfterExit();

            ReleaseAfterLiftRide();
            completed = true;
            StartCoroutine(FinishAfterSurroundRetire());
        }
        finally
        {
            if (!completed) CleanupInterrupted();
        }
    }

    // BrakeCurve의 시작 속도가 최고 속도와 같아지는 감속 거리.
    private float LiftArrivalDistance() => peakSpeed * ArrivalSeconds * 0.5f;

    private void SwitchForLiftRide(RoomTransitionContext context, bool toLobby)
    {
        ClearSurround();
        SwitchRoom(context, holdWaves: !toLobby);

        if (toLobby)
        {
            destLift = CombatSecretLift.FindLobbyLift(targetRoom);
            interior = RoomCameraBox();
        }
        else
        {
            ResetArrivalTerrain();
            CombatSecretArena arena = null;
            if (targetRoom.ContentRoot != null)
            {
                if (!targetRoom.ContentRoot.TryGetComponent(out arena)) arena = targetRoom.ContentRoot.AddComponent<CombatSecretArena>();
                arena.Configure(settings, targetRoom, true, suppressLiftCarSpawn: true);
            }
            destLift = arena != null ? arena.ReturnLift : null;
            interior = InteriorRect();
        }

        Vector2 dock = destLift != null ? (Vector2)destLift.transform.position : (Vector2)context.request.teleportPoint.position;
        LandingY = dock.y;
        if (destLift != null)
        {
            destLift.ExpectArrival();
            destLift.HideShaft();
            arrive = destLift.ShaftPort;
        }
        else arrive = toLobby ? CombatSecretPort.LobbyFloor(dock, interior.yMin) : CombatSecretPort.Above(dock.x, interior.yMax, interior.yMax + 12f);

        // Lobby행(상승)은 정박대 아래에서 올라오고, Pioneer행(하강)은 천장 위에서 내려온다.
        RelocateAtomically(new Vector2(dock.x, LandingY + arrive.outward * HoldDistance(LiftArrivalDistance())));
        SetRideBoundsAround(dock);
    }

    // ===================== 두 연출이 함께 쓰는 단계 =====================

    private void BeginRide(CombatSecretEventSO asset, Room room, PlayerController rider, bool lift, bool ascending)
    {
        EnsureComponents();
        ActiveRide = this;
        settings = asset;
        targetRoom = room;
        host = room != null ? room.GetComponent<TrainingRoomHost>() : null;
        player = rider;
        motor = rider != null ? rider.Motor : null;
        car = null;
        sourceLift = destLift = null;
        liftMode = lift;
        liftAscending = ascending;
        followingCar = false;
        IsRiding = true;
        HasSwitchedRoom = WavesBegun = LoadingPanelHidden = arrivalReady = false;
        WindUpward = !ascending;
        FallSpeed = ShaftDarkness = CameraMovedDistance = 0f;
        ChuteFrames = ChuteGapFrames = 0;
        hasLastCameraPos = false;
        departViewBottom = null;
        railDistance = rushScroll = arrivalProgress = virtualSpeed = shaftUrgency = 0f;
        virtualEnding = false;
    }

    // 최고 속도: 가속 구간이 끝날 때 화면 높이보다 조금 더 움직이는 속도.
    private float RushSpeed() => Mathf.Max(cruiseSpeed, Mathf.Max(15f, rideLens * 2f + 4f) * 2f / AccelerationSeconds);

    private void HoldPlayer()
    {
        AcquireUi();
        BoostPlayerRenderers();
        if (player.AbilityManager != null) player.AbilityManager.InterruptAllAbilities();
        player.Velocity = Vector2.zero;
        player.externalForce = Vector2.zero;
    }

    // velocity는 구속하기 직전의 이동 속도다. 한 틱 전 자리를 되짚어 두어야 첫 프레임부터 같은 속도로 보간된다.
    private void ConfinePlayer(Vector2 velocity)
    {
        motor.ConfineAroundBody(sideMargin, topMargin);
        confined = true;
        ResetSamples(motor.Confinement);
        previousArea.position -= velocity * Time.fixedDeltaTime;
        playerAboveFloor = player.transform.position.y - currentArea.yMin;
    }

    private void StartRideAudio(Transform follow)
    {
        PlaySound(ResolveSound(spinUpSound, settings.spinUpSound), follow.position);
        StartMotor(ResolveSound(motorLoop, settings.motorLoopSound), follow);
        StartShake(follow.position);
        MuffleCurrentBgm();
    }

    // 최고 속도로 실제 이동하면서 급속 연출을 끝까지 올리고, 출발 방 지형이 화면을 완전히 벗어날 때까지 유지한다.
    private IEnumerator RushUntilDark(float fromUrgency)
    {
        CurrentPhase = Phase.Rush;
        float sign = liftAscending ? 1f : -1f;
        var tick = new WaitForFixedUpdate();
        for (float time = 0f; time < RushRampSeconds || (!IsViewDark(depart) && time < 6f);)
        {
            RequireConfinement();
            time += Time.fixedDeltaTime;
            float dy = sign * peakSpeed * Time.fixedDeltaTime;
            FallSpeed = sign * peakSpeed;
            SetRushEffects(Mathf.Lerp(fromUrgency, 1f, Smooth(time / RushRampSeconds)));
            motor.ShiftConfinement(new Vector2(0f, dy));
            Moved(dy);
            yield return tick;
            Sample();
        }
    }

    private IEnumerator StageTarget(RoomTransitionContext context)
    {
        if (host == null || context.request.waveData == null) yield break;
        staging = host.Stage(context.request.waveData);
        while (staging.MoveNext()) yield return staging.Current;
        staging.Dispose();
        staging = null;
    }

    // 최소 급속 이동 시간을 채우고 도착 방의 입장 로딩이 끝날 때까지 제자리 이동을 계속한다.
    private IEnumerator HoldUntilLoaded(double rushStarted)
    {
        for (float held = 0f; ; held += Time.deltaTime)
        {
            bool loading = host != null && host.IsLoading && held < LoadingLimitSeconds;
            if (!loading && Time.timeAsDouble - rushStarted >= RushSeconds - ApproachSeconds) break;
            CurrentPhase = loading ? Phase.Holding : Phase.Rush;
            if (car != null && loading) car.SetPanel(FieldElevatorCar.PanelMode.Hold, host.LoadingProgress);
            yield return null;
        }
        if (car != null) car.SetPanel(liftAscending ? FieldElevatorCar.PanelMode.Up : FieldElevatorCar.PanelMode.Down);
    }

    private void SwitchRoom(RoomTransitionContext context, bool holdWaves)
    {
        previousSuppress = targetRoom.SuppressAutomaticWaves;
        if (holdWaves)
        {
            targetRoom.SuppressAutomaticWaves = true;
            if (host != null) host.PrepareArrivalOnLoad = true;
            suppressOwned = true;
        }
        MuteRoomBgm(targetRoom.ContentRoot);

        var manager = RoomManager.Instance;
        var sound = SoundManager.Instance;
        AudioClip previousClip = sound != null ? sound.CurrentBgmClip : null;
        manager.OnRoomChanged += HandleSwitched;
        try { context.SwitchRoom(); }
        finally { manager.OnRoomChanged -= HandleSwitched; }

        HasSwitchedRoom = manager.CurrentRoom == targetRoom;
        if (host != null)
        {
            TrainingRoomLoadingPanel.Dismiss(host);
            LoadingPanelHidden = true;
        }
        var roomFollow = targetRoom.VirtualCamera != null ? targetRoom.VirtualCamera.GetComponent<CinemachineFollow>() : null;
        trainingOffset = roomFollow != null ? (Vector2)roomFollow.FollowOffset : Vector2.zero;
        if (previousClip != null && sound != null) sound.FadeOutBGM(previousClip, 1.2f);
    }

    private void ResetArrivalTerrain()
    {
        if (host != null && host.Content != null && host.Content.TryGetComponent(out WaveCellTerrain terrain))
            terrain.ResetForArrival();
    }

    // 착지점에서 기다릴 자리까지의 거리: 화면이 완전히 어둡고, 최고 속도 접근(ApproachSeconds)과 도착 곡선(arrivalDistance)이 이어지는 만큼.
    private float HoldDistance(float arrivalDistance)
    {
        float look = liftMode ? carLookY : descentLookY;
        float dark = arrive.outward * (arrive.edgeY - LandingY) + arrive.darkDepth + ViewMargin + rideLens - arrive.outward * look;
        return Mathf.Max(arrivalDistance + peakSpeed * ApproachSeconds, dark + 0.5f);
    }

    private void RequireConfinement()
    {
        if (motor == null || !motor.IsConfined) throw new InvalidOperationException("이동 중 구속이 해제되었습니다.");
    }

    private void RelocateAtomically(Vector2 feetTarget)
    {
        Vector3 prevFeet = new Vector3(currentArea.center.x, currentArea.yMin, 0f);
        Vector3 delta = new Vector3(feetTarget.x - prevFeet.x, feetTarget.y - prevFeet.y, 0f);

        transform.position = new Vector3(feetTarget.x, feetTarget.y, transform.position.z);
        // 통로 무늬도 함께 옮겨 화면에서는 아무것도 움직이지 않는다.
        chutePatternY += delta.y;
        if (car != null && followingCar)
        {
            car.transform.position = new Vector3(feetTarget.x, feetTarget.y, car.transform.position.z);
            SetCarCable(destLift);
        }
        player.ResetPlayerPosition(new Vector3(feetTarget.x, feetTarget.y + playerAboveFloor, player.transform.position.z));
        ResetSamples(motor.Confinement);
        UpdateAnchor();

        if (cameraAnchor != null) CinemachineCore.OnTargetObjectWarped(cameraAnchor, delta);
        if (rideCamera != null)
        {
            rideCamera.transform.position = new Vector3(cameraAnchor.position.x, cameraAnchor.position.y, -20f);
            rideCamera.PreviousStateIsValid = false;
        }
        var view = Camera.main;
        if (view != null)
        {
            view.transform.position = new Vector3(cameraAnchor.position.x, cameraAnchor.position.y, view.transform.position.z);
            lastTrackedCameraPos = view.transform.position;
        }
    }

    private void SetCarCable(CombatSecretLift lift)
    {
        Vector3 at = car.transform.position;
        car.SetCableTop(new Vector3(at.x, lift != null ? lift.RideCableTopY(at.y) : at.y + 22f, at.z));
    }

    // ===================== 카메라·정렬층·UI 관리 =====================

    // 지금 화면에서 바로 이동 카메라로 넘긴다. Brain의 시간 블렌드는 멈춘 방 카메라를 섞어 낙하하는 Player를 잠깐 놓치므로 쓰지 않고,
    // 이동 중인 목표와 지금 화면의 간격(위치·렌즈)만 seconds 동안 줄인다. 카메라는 처음부터 Player와 같은 속도로 움직인다.
    // velocity는 넘겨받는 순간의 이동 속도다. 지금 화면은 지난 프레임 것이므로 그 사이 움직인 만큼을 빼야 한 프레임 멈칫하지 않는다.
    private void TakeoverCamera(float seconds, Vector2 velocity)
    {
        departingCamera = RoomManager.Instance != null && RoomManager.Instance.CurrentRoom != null ? RoomManager.Instance.CurrentRoom.VirtualCamera : null;
        disabledDepartingCamera = false;
        if (departingCamera != null && departingCamera.enabled)
        {
            departingCamera.enabled = false;
            disabledDepartingCamera = true;
        }

        var view = Camera.main;
        Vector2 target = AnchorTarget(out _);
        Vector2 from = view != null ? (Vector2)view.transform.position + velocity * Time.deltaTime : target;
        takeoverOffset = from - target;
        takeoverLens = view != null ? view.orthographicSize : rideLens;
        takeoverElapsed = 0f;
        takeoverSeconds = Mathf.Max(0.01f, seconds);

        if (rideCamera != null)
        {
            if (departingCamera != null) rideCamera.Lens = departingCamera.Lens;
            UpdateAnchor();
            rideCamera.transform.position = new Vector3(cameraAnchor.position.x, cameraAnchor.position.y, -20f);
            rideCamera.gameObject.SetActive(true);
            rideCamera.enabled = true;
            rideCamera.Priority = ridePriority;
            rideCamera.PreviousStateIsValid = false;
            if (!cutsIntoRide) CinemachineCore.GetBlendOverride += CutIntoRide;
            cutsIntoRide = true;
        }
        if (view != null)
        {
            lastTrackedCameraPos = view.transform.position;
            hasLastCameraPos = true;
        }
    }

    private CinemachineBlendDefinition CutIntoRide(ICinemachineCamera from, ICinemachineCamera to, CinemachineBlendDefinition blend, UnityEngine.Object owner)
        => ReferenceEquals(to, rideCamera) ? new CinemachineBlendDefinition(CinemachineBlendDefinition.Styles.Cut, 0f) : blend;

    private void StopCuttingIntoRide()
    {
        if (cutsIntoRide) CinemachineCore.GetBlendOverride -= CutIntoRide;
        cutsIntoRide = false;
    }

    private void ReleaseToArenaAndBeginFight()
    {
        ReleasePlayer();
        if (targetRoom != null && targetRoom.ContentRoot != null && targetRoom.ContentRoot.TryGetComponent(out CombatSecretArena arena)
            && arena.ArrivalHatch != null)
            arena.ArrivalHatch.Seal(settings != null ? settings.sealSound : null);
        if (targetRoom != null && targetRoom.VirtualCamera != null)
        {
            // 10차: 착지 직후에는 Player를 바로 포커스하지 않고 아레나 고정 시점을 유지해
            // Cinemachine Blend로 매끄럽게 넘긴 뒤, 보스 등장 완료 시 Player·결투 카메라로 블렌드한다.
            float destLens = EffectiveDestinationLens();
            Vector2 landingView = RoomClamped(new Vector2(interior.center.x + 12f, interior.yMin + destLens * 0.62f), destLens);
            targetRoom.HoldArenaLandingFocus(new Vector3(landingView.x, landingView.y, 0f));
            targetRoom.VirtualCamera.enabled = true;
            targetRoom.VirtualCamera.PreviousStateIsValid = false;
        }
        EndRide();

        if (targetRoom != null && targetRoom.WaveManager != null && !targetRoom.WaveManager.IsWaveActive
            && RoomManager.Instance != null && RoomManager.Instance.CurrentRoom == targetRoom)
        {
            targetRoom.WaveManager.BeginWaves();
            WavesBegun = true;
        }
    }

    private void ReleaseAfterLiftRide()
    {
        ReleasePlayer();
        if (destLift != null) destLift.ShowShaft(1f);
        if (sourceLift != null) sourceLift.CompleteDeparture();
        if (targetRoom != null && targetRoom.VirtualCamera != null)
        {
            targetRoom.VirtualCamera.enabled = true;
            targetRoom.VirtualCamera.PreviousStateIsValid = false;
        }
        EndRide();
    }

    private void ReleasePlayer()
    {
        RetireSurround();
        SetRushEffects(0f);
        RestorePlayerRenderers();
        if (confined && player != null && motor != null)
        {
            motor.ClearConfinement();
            player.externalForce = Vector2.zero;
            player.Velocity = Vector2.zero;
        }
        confined = false;
    }

    // 방 카메라로는 Brain의 기본 블렌드로 넘긴다.
    private void EndRide()
    {
        StopCuttingIntoRide();
        if (rideCamera != null) rideCamera.Priority = idlePriority;
        RestoreUi();
        RestoreBgm();
        RestoreSuppress();
        IsRiding = false;
        HideShaftVisuals();
    }

    private void BoostPlayerRenderers()
    {
        RestorePlayerRenderers();
        if (player == null) return;
        int playerLayerId = SortingLayer.NameToID("Player");
        int particleLayerId = SortingLayer.NameToID("Particle");
        int uiLayerId = SortingLayer.NameToID("UI");
        if (playerLayerId == 0) return;

        foreach (var r in player.GetComponentsInChildren<Renderer>(true))
        {
            if (r == null) continue;
            int id = r.sortingLayerID;
            if (id == playerLayerId || id == particleLayerId || id == uiLayerId) continue;
            boostedPlayerRenderers.Add(new SavedSorting { renderer = r, layerId = id, order = r.sortingOrder });
            r.sortingLayerID = playerLayerId;
        }
    }

    private void RestorePlayerRenderers()
    {
        for (int i = 0; i < boostedPlayerRenderers.Count; i++)
        {
            var saved = boostedPlayerRenderers[i];
            if (saved.renderer == null) continue;
            saved.renderer.sortingLayerID = saved.layerId;
            saved.renderer.sortingOrder = saved.order;
        }
        boostedPlayerRenderers.Clear();
    }

    private void AcquireUi()
    {
        var ui = UIManager.Instance;
        if (ui == null) return;
        previousPause = ui.PauseInputBlocked;
        ui.PauseInputBlocked = true;
        ui.HUDVisible(false);
        ownsUi = true;
    }

    private void MuffleCurrentBgm()
    {
        var sound = SoundManager.Instance;
        if (sound != null && sound.CurrentBgmClip != null)
            sound.SetBGMDistance(sound.CurrentBgmClip, 0.12f, 700f, 1.5f);
    }

    private IEnumerator FinishAfterSurroundRetire()
    {
        // 10차: CinemachineBrain 기본 Blend(1.0초)가 중간에 잘려 하드컷되지 않도록 최소 BlendOutWaitSeconds(1.15초) 동안 rideCamera를 유지한다.
        BlendPreserved = true;
        float elapsed = 0f;
        while (elapsed < BlendOutWaitSeconds || (surround != null && surround.IsRetiring))
        {
            elapsed += Time.deltaTime;
            yield return null;
        }
        FinishAndDestroy();
    }

    private void FinishAndDestroy()
    {
        StopMotor();
        EndShake();
        ClearSurround();
        RestorePlayerRenderers();
        CurrentPhase = Phase.Idle;
        if (ActiveRide == this) ActiveRide = null;
        if (gameObject != null) Destroy(gameObject);
    }

    private void CleanupInterrupted()
    {
        staging?.Dispose();
        staging = null;
        StopMotor();
        EndShake();
        ReleasePlayer();
        ClearSurround();
        if (!HasSwitchedRoom)
        {
            if (openPit != null && openPitReplaced) openPit.SetActive(true);
            if (disabledDepartingCamera && departingCamera != null) departingCamera.enabled = true;
            if (sourceLift != null)
            {
                if (car != null) sourceLift.DockArrivedCar(car);
                sourceLift.CompleteDeparture();
            }
        }
        else
        {
            // 갱도 한가운데에 남지 않도록 도착 지점에 내려 준다.
            if (player != null) player.ResetPlayerPosition(new Vector3(arrive.axisX, LandingY + playerAboveFloor, player.transform.position.z));
            if (targetRoom != null && targetRoom.VirtualCamera != null) targetRoom.VirtualCamera.enabled = true;
            if (destLift != null)
            {
                if (car != null) destLift.DockArrivedCar(car);
                destLift.CancelArrival();
                destLift.ShowShaft(1f);
            }
        }
        car = null;
        disabledDepartingCamera = false;
        EndRide();
        if (!liftMode && HasSwitchedRoom && !WavesBegun && targetRoom != null && targetRoom.WaveManager != null
            && RoomManager.Instance != null && RoomManager.Instance.CurrentRoom == targetRoom)
        {
            targetRoom.WaveManager.BeginWaves();
            WavesBegun = true;
        }
        CurrentPhase = Phase.Idle;
        if (ActiveRide == this) ActiveRide = null;
        // RestoreBgm이 다음 프레임에 음악을 되돌린 뒤 사라진다.
        Destroy(gameObject, 0.5f);
    }

    // ===================== 물리 틱 이동(RaycastMotor2D 구속 영역 기반) =====================

    // distance: 진행률(0~1) → 시작 높이에서 움직인 거리. axis: 진행률 → 축 x(생략하면 세로로만 움직인다).
    private IEnumerator Travel(float duration, Func<float, float> distance, Action<float> present = null, Func<float, float> axis = null)
    {
        float from = currentArea.yMin;
        var tick = new WaitForFixedUpdate();
        int count = Mathf.RoundToInt(duration / Time.fixedDeltaTime);
        for (int index = 1; index <= count; index++)
        {
            RequireConfinement();
            float progress = (float)index / count;
            var step = new Vector2(
                axis != null ? axis(progress) - currentArea.center.x : 0f,
                from + distance(progress) - currentArea.yMin);
            FallSpeed = step.y / Time.fixedDeltaTime;
            motor.ShiftConfinement(step);
            present?.Invoke(progress);
            Moved(step.y);
            yield return tick;
            Sample();
        }
    }

    private IEnumerator Haul(Vector2 from, Vector2 to, float duration)
    {
        var tick = new WaitForFixedUpdate();
        float time = 0f;
        while (true)
        {
            yield return tick;
            Sample();
            RequireConfinement();
            time += Time.fixedDeltaTime;
            float t = Mathf.Clamp01(time / duration);
            Vector2 point = Vector2.Lerp(from, to, t * t * (3f - 2f * t));
            Vector2 delta = point - new Vector2(currentArea.center.x, currentArea.yMin);
            if (t >= 1f && delta.sqrMagnitude < 1e-8f) { FallSpeed = 0f; break; }
            FallSpeed = delta.magnitude / Time.fixedDeltaTime;
            motor.ShiftConfinement(delta);
            Moved(delta.y);
        }
    }

    // 속도가 0에서 최고 속도까지 부드럽게 오르는 동안 움직인 거리(최고 속도 × 시간 기준, 끝값 0.5).
    private static float RampDistance(float t) => t * t * t * (1f - t * 0.5f);
    // 최고 속도에서 시작해 같은 곡선으로 멈춘다(앞 구간의 속도와 이어진다).
    private static float BrakeCurve(float t) => 2f * (t - RampDistance(t));
    // 자유낙하 착지 전용 단조 가속 곡선: f'(0)=0.68 → f'(1)=1.32로 바닥에 닿을 때까지 꾸준히 빨라지다 퍽 내리꽂힌다.
    private static float SlamFallCurve(float t) => t * (0.68f + 0.32f * t);
    private static float SmoothArrival(float t) => t * t * t * (10f + t * (-15f + t * 6f));
    private static float Smooth(float t)
    {
        t = Mathf.Clamp01(t);
        return t * t * (3f - 2f * t);
    }

    private void Moved(float dy)
    {
        if (car != null && dy != 0f) car.AddTravel(dy);
        railDistance += Mathf.Abs(dy);
        float spacing = Mathf.Lerp(beamSpacing, beamSpacing * 0.48f, shaftUrgency);
        if (railDistance >= spacing)
        {
            railDistance %= spacing;
            Vector3 at = car != null ? car.transform.position : (player != null ? player.transform.position : transform.position);
            PlaySound(ResolveSound(railTick, settings != null ? settings.railTickSound : null), at);
        }
    }

    // 제자리 이동: Player와 카메라를 멈춰 두고 통로 무늬를 반대로 흘린다. 화면의 Player는 물리 틱 사이를 보간해 한 틱 늦게 움직이므로,
    // 실제 이동의 보간이 끝나는 시각부터 흘리고 다음 실제 이동의 첫 틱 시각(Sample)까지만 흘려야 앞뒤 속도가 한 프레임도 끊기지 않는다.
    private void BeginVirtualTravel(float speed)
    {
        virtualSpeed = speed;
        virtualClock = sampleTime + Time.fixedDeltaTime;
        virtualEnding = false;
    }

    private void AdvanceVirtualTravel(double until)
    {
        if (virtualSpeed == 0f || until <= virtualClock) return;
        float dy = virtualSpeed * (float)(until - virtualClock);
        virtualClock = until;
        chutePatternY -= dy;
        FallSpeed = virtualSpeed;
        Moved(dy);
    }

    private void Sample()
    {
        double time = Time.fixedTimeAsDouble;
        if (time == sampleTime) { currentArea = motor.Confinement; return; }
        if (virtualEnding)
        {
            AdvanceVirtualTravel(time);
            virtualSpeed = 0f;
            virtualEnding = false;
        }
        previousArea = currentArea;
        currentArea = motor.Confinement;
        sampleTime = time;
    }

    private void ResetSamples(Rect area)
    {
        previousArea = currentArea = area;
        sampleTime = Time.fixedTimeAsDouble;
    }

    // ===================== LateUpdate 보간·카메라 추적·바람/갱도 잔상 =====================

    private void LateUpdate()
    {
        if (IsRiding)
        {
            if (takeoverElapsed < takeoverSeconds) takeoverElapsed += Time.deltaTime;
            AdvanceVirtualTravel(Time.timeAsDouble);
            Vector2 feet = TrackedFeet();
            if (followingCar && car != null)
            {
                car.transform.position = new Vector3(feet.x, feet.y, car.transform.position.z);
                SetCarCable(HasSwitchedRoom ? destLift : sourceLift);
            }
            UpdateAnchor();

            var view = Camera.main;
            if (view != null)
            {
                // RoomManager.ChangeRoom이 1프레임 Brain을 끄는 동안에도 카메라가 끊기지 않도록 유지한다.
                var brain = view.GetComponent<CinemachineBrain>();
                if (brain != null && !brain.enabled && cameraAnchor != null)
                    view.transform.position = new Vector3(cameraAnchor.position.x, cameraAnchor.position.y, view.transform.position.z);
                if (hasLastCameraPos)
                    CameraMovedDistance += Vector2.Distance(lastTrackedCameraPos, view.transform.position);
                lastTrackedCameraPos = view.transform.position;
                hasLastCameraPos = true;
            }
            UpdateShaftVisuals();
        }
        if (shake != null)
        {
            Vector3 at = car != null ? car.transform.position : (player != null ? player.transform.position : transform.position);
            shake.Position = at;
        }
    }

    private Vector2 TrackedFeet()
    {
        if (confined && motor != null)
        {
            float alpha = Mathf.Clamp01((float)((Time.timeAsDouble - sampleTime) / Mathf.Max(0.0001f, Time.fixedDeltaTime)));
            var r = new Rect(
                Vector2.Lerp(previousArea.position, currentArea.position, alpha),
                Vector2.Lerp(previousArea.size, currentArea.size, alpha));
            return new Vector2(r.center.x, r.yMin);
        }
        if (car != null) return car.transform.position;
        return player != null ? (Vector2)player.transform.position : (Vector2)transform.position;
    }

    private float EffectiveDestinationLens()
    {
        float baseLens = rideLens;
        if (targetRoom != null && targetRoom.VirtualCamera != null)
        {
            baseLens = targetRoom.VirtualCamera.Lens.OrthographicSize;
            var duel = targetRoom.VirtualCamera.GetComponent<BossDuelFraming>();
            if (duel != null && duel.RoomZoomScale > 0.1f)
                return Mathf.Max(4f, baseLens * duel.RoomZoomScale);
        }
        return PlayerCameraFraming.LensFor(targetRoom, Mathf.Max(4f, baseLens));
    }

    private void UpdateAnchor()
    {
        if (cameraAnchor == null) return;
        Vector2 anchor = AnchorTarget(out float lens);
        if (takeoverElapsed < takeoverSeconds)
        {
            float gap = 1f - Smooth(takeoverElapsed / takeoverSeconds);
            anchor += takeoverOffset * gap;
            lens = Mathf.Lerp(lens, takeoverLens, gap);
        }
        cameraAnchor.position = new Vector3(anchor.x, anchor.y, 0f);
        if (rideCamera != null && Mathf.Abs(rideCamera.Lens.OrthographicSize - lens) > 0.0005f)
        {
            var settled = rideCamera.Lens;
            settled.OrthographicSize = lens;
            rideCamera.Lens = settled;
        }
    }

    private Vector2 AnchorTarget(out float lens)
    {
        Vector2 floor = TrackedFeet();
        Vector2 anchor = floor + Vector2.up * (liftMode ? carLookY : descentLookY);
        lens = PlayerCameraFraming.LensFor(null, rideLens);
        if (!HasSwitchedRoom)
        {
            if (departViewBottom.HasValue) anchor.y = SoftMax(anchor.y, departViewBottom.Value + lens);
            return anchor;
        }
        if (CurrentPhase < Phase.Arriving) return anchor;

        // 10차: Arriving뿐 아니라 Landing 단계에서도 RoomClamped 프레이밍을 유지해 착지 순간 바닥 아래 스냅을 방지한다.
        float destLens = EffectiveDestinationLens();
        float blend = 1f;
        if (CurrentPhase == Phase.Arriving)
        {
            if (liftMode)
            {
                float distanceProgress = 1f - Mathf.Clamp01(Mathf.Abs(LandingY - floor.y) / framingStart);
                blend = SmoothArrival(Mathf.Min(distanceProgress, Mathf.InverseLerp(0.32f, 1f, arrivalProgress)));
            }
            // 자유낙하는 천장 지형을 지나는 동안부터 천천히 아레나 시점으로 옮겨 착지 직전에 카메라가 급하게 꺾이지 않는다.
            else blend = SmoothArrival(Mathf.InverseLerp(0.4f, 1f, arrivalProgress));
        }
        lens = Mathf.Lerp(lens, destLens, blend);
        // 자유낙하(Pioneer 보스방) 도착 시에는 Player를 쫓지 않고 안정된 아레나 시점으로 부드럽게 정착한다.
        Vector2 desired = !liftMode
            ? new Vector2(interior.center.x + 12f, interior.yMin + destLens * 0.62f)
            : new Vector2(floor.x, floor.y + playerAboveFloor) + trainingOffset;
        return Vector2.Lerp(anchor, RoomClamped(desired, lens), blend);
    }

    // a와 b 가운데 큰 값. 두 값이 바뀌는 자리를 약 1칸에 걸쳐 둥글게 이어 카메라가 갑자기 출발하지 않는다.
    private static float SoftMax(float a, float b)
    {
        float gap = a - b;
        return gap > 8f ? a : b + 0.5f * Mathf.Log(1f + Mathf.Exp(2f * gap));
    }

    private Vector2 RoomClamped(Vector2 point, float lensOverride = -1f)
    {
        var area = RoomCameraBox();
        var view = Camera.main;
        float halfHeight = lensOverride > 0f ? lensOverride : rideLens;
        float halfWidth = halfHeight * (view != null ? view.aspect : 16f / 9f);
        float x = area.width > halfWidth * 2f ? Mathf.Clamp(point.x, area.xMin + halfWidth, area.xMax - halfWidth) : area.center.x;
        float y = area.height > halfHeight * 2f ? Mathf.Clamp(point.y, area.yMin + halfHeight, area.yMax - halfHeight) : area.center.y;
        return new Vector2(x, y);
    }

    private Rect RoomCameraBox()
        => TryGetCameraBox(targetRoom, out var box)
            ? box
            : Rect.MinMaxRect(interior.xMin - 1f, interior.yMin - 4.5f, interior.xMax + 1f, interior.yMax + 1f);

    /// <summary>방 카메라가 비출 수 있는 범위(Confiner 상자, 월드).</summary>
    internal static bool TryGetCameraBox(Room room, out Rect world)
    {
        world = default;
        var confiner = room != null && room.VirtualCamera != null ? room.VirtualCamera.GetComponent<CinemachineConfiner2D>() : null;
        if (confiner == null || !(confiner.BoundingShape2D is BoxCollider2D box)) return false;
        var t = box.transform;
        Vector2 center = t.TransformPoint(box.offset);
        Vector2 size = Vector2.Scale(box.size, new Vector2(Mathf.Abs(t.lossyScale.x), Mathf.Abs(t.lossyScale.y)));
        world = new Rect(center - size * 0.5f, size);
        return true;
    }

    private Rect InteriorRect()
    {
        var data = host != null ? host.PlayData : null;
        var local = data != null ? WaveRoomState.LayoutAt(data, 0).bounds : new Rect(-60f, 0f, 120f, 17f);
        if (host == null) return local;
        Vector2 a = host.transform.TransformPoint(local.min), b = host.transform.TransformPoint(local.max);
        return Rect.MinMaxRect(Mathf.Min(a.x, b.x), Mathf.Min(a.y, b.y), Mathf.Max(a.x, b.x), Mathf.Max(a.y, b.y));
    }

    private float ResolveLandingY(Vector2 entry)
    {
        var feet = new Vector2(entry.x, entry.y - playerAboveFloor);
        if (motor == null) return interior.yMin + 0.012f;
        float above = Mathf.Min(1.2f, Mathf.Max(0.1f, currentArea.height - topMargin));
        var floor = motor.RaycastFloorBelow(feet, above, 4.5f);
        if (floor.collider == null || floor.distance <= 0.02f) return interior.yMin + 0.012f;
        return floor.point.y + 0.012f;
    }

    // ===================== 통로·양옆 급속 이동 잔상·암흑 =====================

    private void CreateShaftVisuals(int chuteOrder, float startGlow)
    {
        fillRenderer = exteriorFill.GetComponent<MeshRenderer>();
        fillRenderer.sortingLayerID = 0;

        shaftVisuals = new GameObject("ShaftVisuals").transform;
        shaftVisuals.SetParent(transform, false);
        darkMesh = new Mesh { name = "SecretShaftDarkness" };
        darkMesh.vertices = new[] { new Vector3(-1f, -1f), new Vector3(-1f, 1f), new Vector3(1f, 1f), new Vector3(1f, -1f) };
        darkMesh.triangles = new[] { 0, 1, 2, 0, 2, 3 };
        darkMesh.RecalculateBounds();
        darkRenderer = AddShaftRenderer("Darkness", darkMesh, fillRenderer.sharedMaterial, DarknessOrder);
        rushMesh = new Mesh { name = "SecretShaftRush" };
        rushMesh.MarkDynamic();
        rushRenderer = AddShaftRenderer("PassingBeams", rushMesh, rushMaterial, RushOrder);

        chutePatternY = depart.patternY;
        chuteGlow = startGlow;
        if (settings == null || settings.chute == null) return;
        chute = Instantiate(settings.chute, transform);
        chute.name = "RideChute";
        chute.SetSorting("Player", chuteOrder);
        chute.SetGlow(startGlow);
        chute.SetVisible(false);
    }

    private MeshRenderer AddShaftRenderer(string name, Mesh mesh, Material material, int order)
    {
        var node = new GameObject(name);
        node.transform.SetParent(shaftVisuals, false);
        node.AddComponent<MeshFilter>().sharedMesh = mesh;
        var renderer = node.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = material;
        renderer.sortingLayerID = 0;
        renderer.sortingOrder = order;
        renderer.enabled = false;
        return renderer;
    }

    private void HideShaftVisuals()
    {
        ShaftDarkness = 0f;
        if (chute != null) chute.SetVisible(false);
        if (darkRenderer != null) darkRenderer.enabled = false;
        if (rushRenderer != null) rushRenderer.enabled = false;
        if (fillRenderer != null) fillRenderer.enabled = false;
    }

    private void ViewSpan(out float bottom, out float top, out float halfWidth)
    {
        var view = Camera.main;
        float lens = rideCamera != null ? rideCamera.Lens.OrthographicSize : rideLens;
        bottom = cameraAnchor.position.y - lens;
        top = cameraAnchor.position.y + lens;
        halfWidth = lens * (view != null ? view.aspect : 16f / 9f);
    }

    // 화면 전체가 지형을 벗어난 암흑 구간에 있는지(흔들림 여유 포함).
    private bool IsViewDark(CombatSecretPort port)
    {
        ViewSpan(out float bottom, out float top, out _);
        return port.IsBeyond(bottom - ViewMargin, top + ViewMargin);
    }

    private void UpdateShaftVisuals()
    {
        if (shaftVisuals == null || cameraAnchor == null) return;
        ViewSpan(out float bottom, out float top, out float halfWidth);
        var port = HasSwitchedRoom ? arrive : depart;
        float centerY = cameraAnchor.position.y;
        chutePatternY -= PatternPeriod * Mathf.Round((chutePatternY - centerY) / PatternPeriod);

        UpdateChute(port, bottom, top);

        // 암흑 판은 화면이 어두운 구간에만 있을 때와 도착 방을 아직 준비하지 못했을 때 켠다.
        // 그 자리는 판이 없어도 검정이므로 켜고 끄는 순간이 화면에 드러나지 않는다.
        bool dark = HasSwitchedRoom ? !arrivalReady || IsViewDark(arrive) : IsViewDark(depart);
        ShaftDarkness = dark ? 1f : 0f;
        darkRenderer.enabled = dark;
        shaftVisuals.position = new Vector3(port.axisX, centerY, shaftVisuals.position.z);
        float reach = halfWidth + Mathf.Abs(cameraAnchor.position.x - port.axisX) + 5f;
        darkRenderer.transform.localScale = new Vector3(reach, (top - bottom) * 0.5f + 5f, 1f);

        UpdateRush(port, centerY, (top - bottom) * 0.5f, halfWidth, reach);
    }

    private void UpdateChute(CombatSecretPort port, float bottom, float top)
    {
        float neededBottom = bottom, neededTop = top;
        bool needed = port.TryClip(ref neededBottom, ref neededTop);
        if (chute != null)
        {
            chute.SetGlow(Mathf.MoveTowards(chute.Glow, chuteGlow, Time.deltaTime / ChuteGlowSeconds));
            float drawBottom = bottom - 3f, drawTop = top + 3f;
            bool visible = port.TryClip(ref drawBottom, ref drawTop);
            chute.SetVisible(visible);
            if (visible) chute.Draw(port.Section(drawBottom, drawTop, chutePatternY, liftAscending));
            if (openPit != null && !openPitReplaced)
            {
                openPitReplaced = true;
                openPit.SetActive(false);
            }
        }
        if (!needed) return;
        ChuteFrames++;
        if (chute == null || !chute.Covers(neededBottom, neededTop)) ChuteGapFrames++;
    }

    // 전투훈련 엘리베이터 급속상승(FieldElevatorRide)과 같은 색·굵기·간격·잔상 속도를 쓴다. 다른 점은 흐르는 방향과,
    // 보가 통로 무늬와 함께 월드에 붙어 있다는 것, 지형 가까이에서 밝기가 0으로 줄어드는 것(SideLight)이다.
    private void UpdateRush(CombatSecretPort port, float centerY, float halfHeight, float halfWidth, float reach)
    {
        float extent = halfHeight + 4f;
        bool lit = shaftUrgency > 0f && Mathf.Max(port.SideLight(centerY - extent), port.SideLight(centerY + extent)) > 0f;
        rushRenderer.enabled = lit;
        if (!lit) return;

        rushScroll = Mathf.Repeat(rushScroll + Time.deltaTime * Mathf.Lerp(10f, 62f, shaftUrgency), 192f);
        rushVertices.Clear();
        rushColors.Clear();
        rushTriangles.Clear();

        float light = shaftUrgency * 0.23f;
        int first = Mathf.FloorToInt((centerY - extent - chutePatternY) / SideBeamSpacing);
        int last = Mathf.CeilToInt((centerY + extent - chutePatternY) / SideBeamSpacing);
        for (int i = first; i <= last; i++)
        {
            float y = chutePatternY + i * SideBeamSpacing;
            bool thick = (i & 3) == 0;
            float at = port.SideLight(y);
            // 세로 레일은 보 간격마다 나눠 그려 높이별 밝기를 따른다.
            float next = port.SideLight(y + SideBeamSpacing);
            AddSideRail(-3.43f, y - centerY, light * 0.52f * at, light * 0.52f * next);
            AddSideRail(3.43f, y - centerY, light * 0.52f * at, light * 0.52f * next);
            var beam = new Color(0.23f, 0.25f, 0.27f, light * at * (thick ? 0.78f : 0.47f));
            float lower = y - centerY - (thick ? 0.31f : 0.15f);
            AddQuad(-reach, lower, -CombatSecretChute.HalfWidth, y - centerY, beam, beam);
            AddQuad(CombatSecretChute.HalfWidth, lower, reach, y - centerY, beam, beam);
        }
        AddSpeedStreaks(port, centerY, halfWidth, extent);

        rushMesh.Clear();
        rushMesh.SetVertices(rushVertices);
        rushMesh.SetColors(rushColors);
        rushMesh.SetTriangles(rushTriangles, 0);
    }

    private void AddSideRail(float x, float y, float lowAlpha, float highAlpha)
        => AddQuad(x - 0.07f, y, x + 0.07f, y + SideBeamSpacing, new Color(0.15f, 0.17f, 0.18f, lowAlpha), new Color(0.15f, 0.17f, 0.18f, highAlpha));

    private void AddSpeedStreaks(CombatSecretPort port, float centerY, float width, float extent)
    {
        // 시야 바깥쪽의 가까운 잔상과 통로 옆의 느린 잔상을 한 Mesh에서 그린다.
        const float interval = 8f;
        float laneWidth = Mathf.Max(0.4f, width - 2.9f);
        for (int side = -1; side <= 1; side += 2)
        for (int lane = 0; lane < 7; lane++)
        {
            bool near = lane % 3 != 0;
            float x = side * (2.9f + laneWidth * (0.08f + lane * 0.14f));
            float phase = lane * 3.19f + (side > 0 ? 1.82f : 0f);
            float offset = Mathf.Repeat(rushScroll * (near ? 1f : 0.5f) + phase, interval);
            float length = Mathf.Lerp(0.6f, near ? 5.6f : 3.2f, shaftUrgency) * (0.72f + 0.1f * (lane % 4));
            float halfWidth = near ? 0.033f + 0.008f * (lane % 3) : 0.021f;
            float alpha = shaftUrgency * (near ? 0.61f : 0.31f);
            int count = Mathf.CeilToInt((extent + length + interval) / interval);
            for (int row = -count; row <= count; row++)
            {
                float bottom = row * interval + (liftAscending ? -offset : offset - interval);
                if (bottom + length < -extent || bottom > extent) continue;
                float peak = bottom + length * (liftAscending ? 0.23f : 0.77f);
                float seen = alpha * port.SideLight(centerY + peak);
                if (seen > 0.002f) AddSpeedStreak(x, bottom, peak, bottom + length, halfWidth, new Color(0.62f, 0.72f, 0.83f, seen));
            }
        }
    }

    // 잔상은 흐르는 쪽 머리가 넓고 밝으며 반대쪽 꼬리로 갈수록 가늘고 투명하다.
    private void AddSpeedStreak(float x, float bottom, float peak, float top, float width, Color color)
    {
        int first = rushVertices.Count;
        Color clear = color;
        clear.a = 0f;
        float bottomWidth = width * (liftAscending ? 0.4f : 0.24f), topWidth = width * (liftAscending ? 0.24f : 0.4f);
        rushVertices.Add(new Vector3(x - bottomWidth, bottom));
        rushVertices.Add(new Vector3(x - width, peak));
        rushVertices.Add(new Vector3(x - topWidth, top));
        rushVertices.Add(new Vector3(x + topWidth, top));
        rushVertices.Add(new Vector3(x + width, peak));
        rushVertices.Add(new Vector3(x + bottomWidth, bottom));
        rushColors.Add(clear);
        rushColors.Add(color);
        rushColors.Add(clear);
        rushColors.Add(clear);
        rushColors.Add(color);
        rushColors.Add(clear);
        rushTriangles.Add(first); rushTriangles.Add(first + 1); rushTriangles.Add(first + 4);
        rushTriangles.Add(first); rushTriangles.Add(first + 4); rushTriangles.Add(first + 5);
        rushTriangles.Add(first + 1); rushTriangles.Add(first + 2); rushTriangles.Add(first + 3);
        rushTriangles.Add(first + 1); rushTriangles.Add(first + 3); rushTriangles.Add(first + 4);
    }

    private void AddQuad(float left, float bottom, float right, float top, Color low, Color high)
    {
        if (low.a <= 0.0005f && high.a <= 0.0005f) return;
        int first = rushVertices.Count;
        rushVertices.Add(new Vector3(left, bottom));
        rushVertices.Add(new Vector3(left, top));
        rushVertices.Add(new Vector3(right, top));
        rushVertices.Add(new Vector3(right, bottom));
        rushColors.Add(low);
        rushColors.Add(high);
        rushColors.Add(high);
        rushColors.Add(low);
        rushTriangles.Add(first); rushTriangles.Add(first + 1); rushTriangles.Add(first + 2);
        rushTriangles.Add(first); rushTriangles.Add(first + 2); rushTriangles.Add(first + 3);
    }

    // 천장 위로 이어지는 통로: 지형 윗면 너머에 같은 지형 그림을 어둠까지 이어 그리고(Surround), 그 뒤로 비치는 방 배경은 검정 판으로 가린다.
    private void PrepareRockEdge(WaveCellTerrain terrain, CombatSecretPort port)
    {
        if (terrain != null)
        {
            if (surround == null)
            {
                var node = new GameObject("FieldElevatorSurround");
                node.transform.SetParent(transform, false);
                surround = node.AddComponent<FieldElevatorSurround>();
            }
            surround.Build(terrain, new Vector2(port.axisX, port.edgeY), shaftAboveCeiling: true, sealShaft: true, span: SurroundHalfSpan);
        }
        // 지형·Surround(z 0)보다 뒤, 화면에 붙은 안개 막(정렬 -1)보다 앞.
        BuildBacking(0, 0.5f, Rect.MinMaxRect(port.axisX - BackingHalfWidth, port.edgeY, port.axisX + BackingHalfWidth, port.edgeY + BackingDepth));
    }

    // Lobby 바닥 아래로 이어지는 통로: 바닥 지형은 화면 아래 끝에서 이미 어두우므로 그 아래를 검정 판으로 잇는다(바닥 외곽선·음영보다 위).
    private void PrepareFloorEdge(CombatSecretPort port)
        => BuildBacking(3, 0f, Rect.MinMaxRect(port.axisX - BackingHalfWidth, port.edgeY - BackingDepth, port.axisX + BackingHalfWidth, port.edgeY + 0.1f));

    // 월드 사각형들을 검정으로 채운다. 시간에 따라 흐려지지 않고 지형처럼 그 자리에 있다.
    private void BuildBacking(int order, float z, params Rect[] world)
    {
        if (fillMesh == null) fillMesh = new Mesh { name = "SecretShaftBacking" };
        exteriorFill.sharedMesh = fillMesh;
        exteriorFill.transform.SetPositionAndRotation(new Vector3(0f, 0f, z), Quaternion.identity);
        fillVertices.Clear();
        fillTriangles.Clear();
        foreach (var r in world)
        {
            int first = fillVertices.Count;
            fillVertices.Add(new Vector3(r.xMin, r.yMin));
            fillVertices.Add(new Vector3(r.xMin, r.yMax));
            fillVertices.Add(new Vector3(r.xMax, r.yMax));
            fillVertices.Add(new Vector3(r.xMax, r.yMin));
            fillTriangles.Add(first); fillTriangles.Add(first + 1); fillTriangles.Add(first + 2);
            fillTriangles.Add(first); fillTriangles.Add(first + 2); fillTriangles.Add(first + 3);
        }
        fillMesh.Clear();
        fillMesh.SetVertices(fillVertices);
        fillMesh.SetTriangles(fillTriangles, 0);
        fillRenderer.sortingOrder = order;
        fillRenderer.enabled = true;
    }

    // urgency: 급속 연출 세기(0~1). 양옆 잔상과 함께 화면 흔들림·구동음도 커진다.
    private void SetRushEffects(float urgency)
    {
        shaftUrgency = Mathf.Clamp01(urgency);
        if (rideImpulse != null) rideImpulse.Gain = impulseGain * Mathf.Lerp(1f, 3.2f, shaftUrgency);
        var src = loop != null ? loop.GetSource() : null;
        if (src != null)
        {
            src.pitch = motorPitch * Mathf.Lerp(1f, 1.55f, shaftUrgency);
            src.volume = motorVolume * Mathf.Lerp(1f, 1.25f, shaftUrgency);
        }
    }

    // ===================== Surround·BGM·소리·흔들림 =====================

    private void RetireSurround()
    {
        if (surround == null) return;
        var cam = Camera.main;
        float h = cam != null ? cam.orthographicSize : rideLens;
        float w = h * (cam != null ? cam.aspect : 16f / 9f);
        Vector2 c = cam != null ? (Vector2)cam.transform.position : Vector2.zero;
        surround.Retire(new Rect(c.x - w, c.y - h, w * 2f, h * 2f));
    }

    private void ClearSurround()
    {
        if (surround != null) surround.Clear();
    }

    private void HandleSwitched(RoomType _) => MuteRoomBgm(targetRoom != null ? targetRoom.ContentRoot : null);

    private void MuteRoomBgm(GameObject content)
    {
        if (content == null) return;
        var bgm = content.GetComponent<RoomBgmPlayer>() ?? content.GetComponentInChildren<RoomBgmPlayer>(true);
        if (bgm != null && bgm.enabled)
        {
            bgm.enabled = false;
            mutedBgm.Add(bgm);
        }
    }

    private void RestoreBgm()
    {
        if (mutedBgm.Count == 0) return;
        var list = mutedBgm.ToArray();
        mutedBgm.Clear();
        for (int i = 0; i < list.Length; i++)
            if (list[i] != null) list[i].enabled = true;
        if (isActiveAndEnabled) StartCoroutine(RefreshBgmNextFrame(list));
        else
            for (int i = 0; i < list.Length; i++)
                if (list[i] != null && list[i].isActiveAndEnabled) list[i].RefreshWaveMusic();
    }

    private static IEnumerator RefreshBgmNextFrame(RoomBgmPlayer[] list)
    {
        yield return null;
        var sound = SoundManager.Instance;
        for (int i = 0; i < list.Length; i++)
        {
            var bgm = list[i];
            if (bgm == null || !bgm.isActiveAndEnabled) continue;
            var clip = bgm.Clip;
            if (sound == null || clip == null || sound.CurrentBgmClip != clip || !sound.IsBgmPlaying)
                bgm.RefreshWaveMusic();
        }
    }

    private void RestoreUi()
    {
        if (!ownsUi) return;
        ownsUi = false;
        var ui = UIManager.Instance;
        if (ui != null)
        {
            ui.PauseInputBlocked = previousPause;
            ui.HUDVisible(true);
        }
    }

    private void RestoreSuppress()
    {
        if (!suppressOwned) return;
        suppressOwned = false;
        if (targetRoom != null) targetRoom.SuppressAutomaticWaves = previousSuppress;
        if (host != null) host.PrepareArrivalOnLoad = false;
    }

    private static SoundOptions ResolveSound(SoundOptions primary, SoundOptions fallback)
        => primary != null && primary.clip != null ? primary : fallback;

    private static void PlaySound(SoundOptions sound, Vector3 at)
    {
        if (sound != null && sound.clip != null && SoundManager.Instance != null)
            SoundManager.Instance.PlaySound(sound, at);
    }

    private void StartMotor(SoundOptions sound, Transform follow)
    {
        StopMotor();
        if (sound == null || sound.clip == null || SoundManager.Instance == null) return;
        loop = SoundManager.Instance.PlayLoop(sound, follow.position, follow);
        var src = loop != null ? loop.GetSource() : null;
        if (src != null) { motorPitch = src.pitch; motorVolume = src.volume; }
    }

    private void StopMotor()
    {
        if (loop != null && SoundManager.Instance != null) SoundManager.Instance.StopLoop(loop);
        loop = null;
    }

    private void StartShake(Vector3 at)
    {
        EndShake();
        if (rideShake <= 0f) return;
        var def = new CinemachineImpulseDefinition
        {
            ImpulseChannel = 1,
            ImpulseShape = CinemachineImpulseDefinition.ImpulseShapes.Bump,
            ImpulseDuration = 100f,
            DissipationRate = 0f,
            DissipationDistance = 1000f,
        };
        shake = def.CreateAndReturnEvent(at, new Vector3(rideShake * 0.45f, rideShake, 0f));
    }

    private void EndShake()
    {
        if (shake != null) { shake.Cancel(Time.time, true); shake = null; }
        if (rideImpulse != null) rideImpulse.Gain = impulseGain;
    }

    private void PlayLanding(Vector3 at, bool heavySlam = false)
    {
        if (settings != null && settings.landingFeedback != null && FeedbackPlayer.Instance != null)
            FeedbackPlayer.Instance.Play(settings.landingFeedback, at);
        if (heavySlam)
        {
            var def = new CinemachineImpulseDefinition
            {
                ImpulseChannel = 1,
                ImpulseShape = CinemachineImpulseDefinition.ImpulseShapes.Bump,
                ImpulseDuration = 0.24f,
                DissipationRate = 0f,
                DissipationDistance = 1000f,
            };
            // 아레나 고정 시점에서 묵직한 착지감만 주고 카메라가 과하게 흔들려 깨지지 않도록 절제된 임펄스 적용
            def.CreateAndReturnEvent(at, new Vector3(0.08f, -0.24f, 0f));
        }
    }

    internal static IEnumerator Fade(float alpha, float seconds)
    {
        UIManager.Instance?.StartScreenFade(alpha, seconds);
        yield return new WaitForSecondsRealtime(seconds);
    }

    private void OnDestroy()
    {
        StopMotor();
        EndShake();
        StopCuttingIntoRide();
        RestorePlayerRenderers();
        if (ActiveRide == this) ActiveRide = null;
        if (fillMesh != null) Destroy(fillMesh);
        if (darkMesh != null) Destroy(darkMesh);
        if (rushMesh != null) Destroy(rushMesh);
    }
}
