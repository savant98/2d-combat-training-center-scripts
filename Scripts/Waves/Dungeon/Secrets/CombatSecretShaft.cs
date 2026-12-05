using System;
using System.Collections;
using System.Collections.Generic;
using Unity.Cinemachine;
using UnityEngine;

/// <summary>
/// 1) 잠금해제장치 바닥 해치에서 Player만 고속 자유낙하해 Pioneer 보스방으로 진입하는 연출(RunFreeFallDescent)
///    - 기존 전투훈련 엘리베이터(FieldElevatorRide) 고속이동 연출을 재활용하되 바람·잔상 방향을 위로 반전한다.
///    - 방 전환 시 Player·RaycastMotor2D 구속·CameraAnchor·Main Camera를 원자적으로 함께 재배치하고,
///      갱도 암흑과 천장 위 FieldElevatorSurround로 로딩·플랫폼 전환을 완전히 가린다.
/// 2) Pioneer 처치 후 우측 확장 방 ↔ Lobby 원형 승강기 실시간 왕복 연출(RunElevatorRide)
///    - 탑승·문 닫힘(Animation+Sound) → 경고등·모터음·흔들림·가속 출발 → 고속 갱도 → 암흑 내 방 전환 → 감속 착지(완충기·먼지·충격음) → 문 열림까지
///      전투훈련 승강기(FieldElevatorRide)와 동일한 실시간 승강 연출을 수행한다.
/// </summary>
[DefaultExecutionOrder(98)]
public sealed class CombatSecretShaft : MonoBehaviour
{
    public enum Phase
    {
        Idle,
        Boarding,
        EnteringPit,
        Ascending,
        Descending,
        Rush,
        Holding,
        Arriving,
        Landing,
    }

    public const float AccelerationSeconds = 1.55f;
    public const float RushSeconds = 1.75f;
    private const float RushRampSeconds = 0.4f;
    public const float ArrivalSeconds = 1.50f;
    public const float SlamArrivalSeconds = 1.05f;
    private const float BlendOutWaitSeconds = 1.15f;

    [Header("카메라·표시")]
    [SerializeField] private CinemachineCamera rideCamera;
    [SerializeField] private Transform cameraAnchor;
    [SerializeField, Tooltip("이동 카메라의 방 밖 독립 Confiner 상자(RoomViewRules가 출발 방 경계에 카메라를 묶지 않도록 보장)")]
    private BoxCollider2D rideBounds;
    [SerializeField] private Transform carHolder;
    [SerializeField] private MeshFilter exteriorFill;
    [SerializeField] private Transform scenery;

    [Header("이동·카메라 수치")]
    [SerializeField, Min(1f)] private float cruiseSpeed = 18f;
    [SerializeField, Min(0.05f)] private float centerTime = 0.22f;
    [SerializeField, Min(0.05f)] private float boardTime = 0.38f;
    [SerializeField, Min(0f)] private float spinUpTime = 0.32f;
    [SerializeField, Min(0f)] private float landingSettle = 0.22f;
    [SerializeField, Min(0f)] private float sideMargin = 0.12f, topMargin = 0.12f;
    [SerializeField, Min(1f)] private float rideLens = 7f;
    [SerializeField] private int ridePriority = 60;
    [SerializeField] private int idlePriority = -1;
    [SerializeField, Tooltip("자유낙하 시 아래 시야를 열어 두는 카메라 오프셋")] private float descentLookY = -1.2f;
    [SerializeField, Tooltip("승강기 탑승 시 카메라 높이 오프셋")] private float carLookY = 2.6f;
    [SerializeField, Min(0.5f)] private float framingStart = 9.5f;
    [SerializeField, Min(1f)] private float fillHalfWidth = 34f;
    [SerializeField, Min(0f)] private float fillVerticalMargin = 14f;
    [SerializeField, Min(0.5f)] private float beamSpacing = 4f;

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
    public bool BlueChuteMaintained { get; private set; }
    public bool BlendPreserved { get; private set; }
    public FieldElevatorSurround Surround => surround;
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
    private Vector2 cameraTakeoverFrom;
    private float cameraTakeoverT = 1f;
    private Vector3 lastTrackedCameraPos;
    private bool hasLastCameraPos;

    private Rect previousArea, currentArea;
    private double sampleTime;
    private float playerAboveFloor = 0.75f;
    private Rect interior;
    private Vector2 trainingOffset;
    private float peakSpeed, shaftUrgency, arrivalProgress;
    private float railDistance, beamScroll;
    private float arrivalCeilingY;
    private bool liftMode, liftAscending;
    private bool followingCar;

    private bool ownsUi, previousPause;
    private bool suppressOwned, previousSuppress;
    private bool confined;
    private readonly List<RoomBgmPlayer> mutedBgm = new();
    private readonly List<SavedSorting> boostedPlayerRenderers = new();
    private SoundHandle loop;
    private CinemachineImpulseManager.ImpulseEvent shake;
    private CinemachineImpulseListener rideImpulse;
    private float impulseGain, motorPitch, motorVolume;

    private Mesh fillMesh, darkMesh, beamMesh;
    private MeshRenderer fillRenderer, darkRenderer, beamRenderer;
    private Transform shaftVisuals;
    private MaterialPropertyBlock fillTint;
    private readonly List<Vector3> fillVertices = new(24);
    private readonly List<Color> fillColors = new(24);
    private readonly List<int> fillTriangles = new(36);
    private readonly List<Vector3> beamVertices = new(768);
    private readonly List<Color> beamColors = new(768);
    private readonly List<int> beamTriangles = new(1024);
    private float shaftMinY, shaftMaxY;
    private FieldElevatorSurround surround;
    private CombatSecretLift destLift;

    private static readonly int TintId = Shader.PropertyToID("_Color");
    private static readonly Color VoidColor = new(0.003f, 0.003f, 0.003f, 1f);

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
        if (scenery != null) scenery.gameObject.SetActive(false);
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

    private void SetRideBounds(Rect world)
    {
        if (rideBounds == null) return;
        var t = rideBounds.transform;
        t.position = new Vector3(world.center.x, world.center.y, t.position.z);
        t.rotation = Quaternion.identity;
        rideBounds.offset = Vector2.zero;
        var scale = t.lossyScale;
        rideBounds.size = new Vector2(
            world.width / Mathf.Max(0.0001f, Mathf.Abs(scale.x)),
            world.height / Mathf.Max(0.0001f, Mathf.Abs(scale.y)));
        Physics2D.SyncTransforms();
        var confiner = rideCamera != null ? rideCamera.GetComponent<CinemachineConfiner2D>() : null;
        if (confiner != null) confiner.InvalidateBoundingShapeCache();
    }

    // ===================== 1. 잠금해제 바닥 해치 → 고속 자유낙하 → Pioneer 보스방 =====================

    internal IEnumerator RunFreeFallDescent(RoomTransitionContext context, CombatSecretEventSO asset, Room room,
        PlayerController rider, Vector3 hatchFloor, float initialFallSpeed = 0f)
    {
        EnsureComponents();
        ActiveRide = this;
        settings = asset;
        targetRoom = room;
        host = room != null ? room.GetComponent<TrainingRoomHost>() : null;
        player = rider;
        motor = rider != null ? rider.Motor : null;
        car = null;
        destLift = null;
        liftMode = false;
        liftAscending = false;
        followingCar = false;
        IsRiding = true;
        HasSwitchedRoom = false;
        WavesBegun = false;
        LoadingPanelHidden = false;
        WindUpward = true;
        FallSpeed = -Mathf.Max(0f, initialFallSpeed);
        ShaftDarkness = 0f;
        CameraMovedDistance = 0f;
        hasLastCameraPos = false;
        railDistance = beamScroll = arrivalProgress = 0f;

        bool completed = false;
        try
        {
            if (player == null || motor == null || room == null || host == null || host.entryPoint == null)
                yield break;

            // ---- 1. 준비: 일시정지·HUD 숨김 + Player 모든 부위를 Player 정렬층으로 보장 ----
            bool alreadyFalling = initialFallSpeed > 1f;
            CurrentPhase = alreadyFalling ? Phase.Descending : Phase.EnteringPit;
            AcquireUi();
            BoostPlayerRenderers();
            if (player.AbilityManager != null) player.AbilityManager.InterruptAllAbilities();
            player.Velocity = Vector2.zero;
            player.externalForce = Vector2.zero;

            // ---- 2. 출발 갱도·독립 Confiner·구속·카메라 즉시 장악 ----
            // 물리 낙하가 진행 중이던 현재 Player 위치 기준으로 갱도와 카메라 경계를 넉넉하게 잡는다.
            Vector3 startAnchor = alreadyFalling
                ? new Vector3(hatchFloor.x, player.transform.position.y, transform.position.z)
                : new Vector3(hatchFloor.x, hatchFloor.y, transform.position.z);
            transform.position = startAnchor;

            float dropClearance = Mathf.Max(15f, rideLens * 2f + 4f);
            float baseCruise = Mathf.Max(cruiseSpeed, dropClearance * 2f / AccelerationSeconds);
            peakSpeed = Mathf.Max(baseCruise, initialFallSpeed);
            float halfWidth = ShaftHalfWidth();
            float descentDuration = alreadyFalling ? 0.72f : AccelerationSeconds;
            float accelDrop = alreadyFalling ? peakSpeed * descentDuration : peakSpeed * AccelerationSeconds * 0.5f;
            var departFill = Rect.MinMaxRect(-halfWidth, -(accelDrop + fillVerticalMargin + rideLens * 3f), halfWidth, 45f);
            CreateShaftVisuals();
            BuildFill(departFill);
            SetExteriorOpacity(0f);
            SetRushEffects(false, 0f);

            // 방 밖 독립 Confiner 상자를 출발 지점 위·아래로 넉넉하게 설정해 RoomViewRules가 카메라를 출발 방에 묶지 않도록 한다.
            var departWorldBounds = Rect.MinMaxRect(
                startAnchor.x - halfWidth - 20f,
                startAnchor.y - (accelDrop + peakSpeed * 2.5f + fillVerticalMargin + rideLens * 4f),
                startAnchor.x + halfWidth + 20f,
                Mathf.Max(hatchFloor.y + 30f, startAnchor.y + 40f));
            SetRideBounds(departWorldBounds);

            motor.ConfineAroundBody(sideMargin, topMargin);
            confined = true;
            ResetSamples(motor.Confinement);
            playerAboveFloor = player.transform.position.y - currentArea.yMin;

            TakeoverCamera(room.VirtualCamera);

            PlaySound(ResolveSound(spinUpSound, settings.spinUpSound), player.transform.position);
            StartMotor(ResolveSound(motorLoop, settings.motorLoopSound), player.transform);
            StartShake(player.transform.position);
            MuffleCurrentBgm();

            if (alreadyFalling)
            {
                // 이미 물리 중력으로 1.5초 떨어지고 있으므로 속도를 0으로 끊지 않고 그대로 이어 떨어지며
                // X축만 갱도 중앙으로 부드럽게 정렬하고 어둠·바람으로 자연스럽게 전환한다.
                CurrentPhase = Phase.Descending;
                float startX = currentArea.center.x;
                float startY = currentArea.yMin;
                float v0 = Mathf.Clamp(initialFallSpeed, 14f, peakSpeed);
                var tick = new WaitForFixedUpdate();
                int count = Mathf.Max(1, Mathf.RoundToInt(descentDuration / Time.fixedDeltaTime));
                for (int index = 1; index <= count; index++)
                {
                    if (motor == null || !motor.IsConfined) throw new InvalidOperationException("낙하 중 구속이 해제되었습니다.");
                    float p = (float)index / count;
                    float smoothX = p * p * (3f - 2f * p);
                    float targetX = Mathf.Lerp(startX, hatchFloor.x, smoothX);
                    float dropped = (v0 * p + 0.5f * (peakSpeed - v0) * p * p) * descentDuration;
                    float targetY = startY - dropped;
                    Vector2 delta = new Vector2(targetX - currentArea.center.x, targetY - currentArea.yMin);
                    FallSpeed = delta.y / Time.fixedDeltaTime;
                    motor.ShiftConfinement(delta);
                    float fade = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.10f, 0.85f, p));
                    SetExteriorOpacity(fade);
                    // 10차: 해치 낙하 중 파란색 통로를 끊기지 않고 유지한다(초반부터 파란 레일·화살표 활성).
                    SetRushEffects(true, Mathf.Lerp(0.18f, 0.55f, p));
                    Moved(delta.y);
                    yield return tick;
                    Sample();
                }
            }
            else
            {
                // 레거시 직접 진입 시: 해치 중앙 축으로 모으며 가속 낙하
                var startFeet = new Vector2(currentArea.center.x, currentArea.yMin);
                var centeredFeet = new Vector2(hatchFloor.x, Mathf.Min(currentArea.yMin - 1.2f, hatchFloor.y - 2.2f));
                for (var step = Haul(startFeet, centeredFeet, centerTime); step.MoveNext();)
                    yield return step.Current;

                CurrentPhase = Phase.Descending;
                float accelerationDistance = peakSpeed * AccelerationSeconds;
                for (var step = TravelVertical(AccelerationSeconds, t => -accelerationDistance * RampDistance(t),
                    t => SetExteriorOpacity(Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.18f, 0.88f, t)))); step.MoveNext();)
                    yield return step.Current;
            }

            // ---- 4. 고속 낙하 갱도 돌입(파란색 통로 유지 + 바람·속도 잔상이 아래에서 위로 치솟음) ----
            CurrentPhase = Phase.Rush;
            float startUrgency = alreadyFalling ? 0.55f : 0.25f;
            SetRushEffects(true, startUrgency);
            float rampDistance = peakSpeed * RushRampSeconds;
            for (var step = TravelVertical(RushRampSeconds, t => -rampDistance * t,
                t => SetRushEffects(true, Mathf.Lerp(startUrgency, 1f, Mathf.SmoothStep(0f, 1f, t)))); step.MoveNext();)
                yield return step.Current;

            float cruiseDuration = Mathf.Max(0.4f, RushSeconds - 2f * RushRampSeconds);
            double cruiseStarted = Time.timeAsDouble;

            // ---- 5. 완전 차폐 상태에서 Pioneer 보스방 비동기 스테이징 ----
            FallSpeed = 0f;
            staging = host.Stage(context.request.waveData);
            while (staging.MoveNext())
            {
                Moved(-peakSpeed * Time.deltaTime);
                yield return staging.Current;
            }
            staging.Dispose();
            staging = null;

            // ---- 6. 방 전환 + Player·구속·카메라를 Pioneer 천장 위로 원자적 재배치(로딩 패널 숨김) ----
            float stagedSeconds = (float)(Time.timeAsDouble - cruiseStarted);
            float remaining = Mathf.Max(0f, cruiseDuration - stagedSeconds);
            SwitchToPioneer(context, remaining + RushRampSeconds);

            if (remaining > 0f)
            {
                float cruiseDist = peakSpeed * remaining;
                for (var step = TravelVertical(remaining, t => -cruiseDist * t); step.MoveNext();)
                    yield return step.Current;
            }

            // ---- 7. 로딩이 남아 있으면 고속 낙하 갱도 안에서 끊김 없이 대기 ----
            if (host.IsLoading)
            {
                CurrentPhase = Phase.Holding;
                FallSpeed = 0f;
                float held = 0f;
                while (host.IsLoading)
                {
                    Moved(-peakSpeed * Time.deltaTime);
                    held += Time.deltaTime;
                    if (held > 30f) break;
                    yield return null;
                }
            }

            // ---- 8. 고속 낙하 유지 + 천장 Surround 생성(플랫폼 변경 완전 차폐, 감속 없음) ----
            CurrentPhase = Phase.Rush;
            for (var step = TravelVertical(RushRampSeconds, t => -rampDistance * t,
                t => SetRushEffects(true, 1f)); step.MoveNext();)
                yield return step.Current;

            LandingY = ResolveLandingY(host.entryPoint.position);
            BuildSurround(host.entryPoint.position, shaftAboveCeiling: true);

            // ---- 9. Pioneer 보스방 천장에서 바닥으로 가속 낙하 → 바닥에 퍽 내리꽂힘 ----
            CurrentPhase = Phase.Arriving;
            float drop = Mathf.Max(0.5f, currentArea.yMin - LandingY);
            ArrivalStartSpeed = 0f;
            ArrivalImpactSpeed = 0f;
            for (var step = TravelVertical(SlamArrivalSeconds,
                t => -drop * SlamFallCurve(t),
                t =>
                {
                    arrivalProgress = t;
                    float downSpeed = Mathf.Abs(FallSpeed);
                    if (ArrivalStartSpeed <= 0f && downSpeed > 0.01f) ArrivalStartSpeed = downSpeed;
                    ArrivalImpactSpeed = downSpeed;
                    SetRushEffects(true, Mathf.Lerp(1f, 1.35f, t));
                    SetExteriorOpacity(Mathf.SmoothStep(1f, 0f, Mathf.InverseLerp(0.18f, 0.56f, t)));
                }); step.MoveNext();)
                yield return step.Current;

            // ---- 10. 착지: 강한 바닥 내리꽂힘 충격·흔들림 → 구속·정렬·카메라·HUD 복원 → 즉시 Pioneer 전투 시작 ----
            CurrentPhase = Phase.Landing;
            SetRushEffects(false, 0f);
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

    private void SwitchToPioneer(RoomTransitionContext context, float remainingRushSeconds)
    {
        previousSuppress = targetRoom.SuppressAutomaticWaves;
        targetRoom.SuppressAutomaticWaves = true;
        host.PrepareArrivalOnLoad = true;
        suppressOwned = true;
        MuteRoomBgm(targetRoom.ContentRoot);

        var manager = RoomManager.Instance;
        var sound = SoundManager.Instance;
        AudioClip prevClip = sound != null ? sound.CurrentBgmClip : null;
        manager.OnRoomChanged += HandleSwitched;
        try { context.SwitchRoom(); }
        finally { manager.OnRoomChanged -= HandleSwitched; }

        HasSwitchedRoom = manager.CurrentRoom == targetRoom;
        TrainingRoomLoadingPanel.Dismiss(host);
        LoadingPanelHidden = true;

        if (targetRoom.ContentRoot != null && targetRoom.ContentRoot.GetComponent<CombatSecretArena>() == null)
        {
            var arena = targetRoom.ContentRoot.AddComponent<CombatSecretArena>();
            arena.Configure(settings, targetRoom, false);
        }

        if (host.Content != null && host.Content.TryGetComponent(out WaveCellTerrain terrain))
            terrain.ResetForArrival();

        interior = InteriorRect();
        arrivalCeilingY = interior.yMax;
        var roomFollow = targetRoom.VirtualCamera != null ? targetRoom.VirtualCamera.GetComponent<CinemachineFollow>() : null;
        trainingOffset = roomFollow != null ? (Vector2)roomFollow.FollowOffset : Vector2.zero;

        // Player·구속·CameraAnchor·Main Camera를 Pioneer 천장 위로 원자적 재배치한다(중간 끊김·유실 0).
        // SlamFallCurve(t)=t*(0.68+0.32*t)의 시작 속도가 peakSpeed 이상이 되도록 낙하 높이를 확보해 감속 없이 가속 내리꽂힘으로 잇는다.
        Vector2 entry = host.entryPoint.position;
        LandingY = interior.yMin + 0.012f;
        float arrivalDrop = Mathf.Max(peakSpeed * SlamArrivalSeconds / 0.68f, arrivalCeilingY - LandingY + 12f);
        float totalAboveLanding = arrivalDrop + peakSpeed * Mathf.Max(0f, remainingRushSeconds);
        Vector2 relocatedFeet = new Vector2(entry.x, LandingY + totalAboveLanding);
        RelocateAtomically(relocatedFeet);

        float halfWidth = ShaftHalfWidth();
        float vert = Mathf.Max(fillVerticalMargin, rideLens + 3f);
        var outer = Rect.MinMaxRect(
            Mathf.Min(interior.xMin, entry.x - halfWidth),
            interior.yMin - vert,
            Mathf.Max(interior.xMax, entry.x + halfWidth),
            Mathf.Max(interior.yMax + vert, relocatedFeet.y + rideLens * 2f));
        var origin = (Vector2)transform.position;
        BuildFill(Subtract(Offset(outer, -origin), Offset(interior, -origin)));
        SetRideBounds(UnionRect(RoomCameraBox(), outer));
        SetExteriorOpacity(1f);

        if (prevClip != null && sound != null) sound.FadeOutBGM(prevClip, 1.2f);
    }

    // ===================== 2. Pioneer 우측 확장 방 ↔ Lobby 원형 승강기 실시간 왕복 =====================

    internal IEnumerator RunElevatorRide(RoomTransitionContext context, CombatSecretEventSO asset, Room room,
        PlayerController rider, CombatSecretLift sourceLift, bool toLobby)
    {
        EnsureComponents();
        ActiveRide = this;
        settings = asset;
        targetRoom = room;
        host = room != null ? room.GetComponent<TrainingRoomHost>() : null;
        player = rider;
        motor = rider != null ? rider.Motor : null;
        destLift = null;
        liftMode = true;
        liftAscending = toLobby;
        followingCar = false;
        IsRiding = true;
        HasSwitchedRoom = false;
        WavesBegun = false;
        LoadingPanelHidden = false;
        WindUpward = !toLobby;
        FallSpeed = 0f;
        ShaftDarkness = 0f;
        CameraMovedDistance = 0f;
        hasLastCameraPos = false;
        railDistance = beamScroll = arrivalProgress = 0f;

        bool completed = false;
        try
        {
            if (player == null || motor == null || room == null || sourceLift == null)
                yield break;

            // ---- 1. 준비·탑승: 케이지 안쪽으로 정렬 후 케이지 문 + 외문 애니메이션·효과음으로 닫기 ----
            CurrentPhase = Phase.Boarding;
            AcquireUi();
            BoostPlayerRenderers();
            if (player.AbilityManager != null) player.AbilityManager.InterruptAllAbilities();
            player.Velocity = Vector2.zero;
            player.externalForce = Vector2.zero;

            Vector3 departFloor = sourceLift.transform.position;
            transform.position = new Vector3(departFloor.x, departFloor.y, transform.position.z);
            car = sourceLift.DetachCarForRide(CarHolder);
            if (car != null)
            {
                car.transform.position = new Vector3(departFloor.x, departFloor.y, car.transform.position.z);
                car.SetCableTop(departFloor + Vector3.up * Mathf.Max(20f, sourceLift.CableHeight));
            }

            float clearance = Mathf.Max(15f, rideLens * 2f + 4f);
            peakSpeed = Mathf.Max(14f, clearance * 2f / AccelerationSeconds);
            float halfWidth = ShaftHalfWidth();
            float accelDist = peakSpeed * AccelerationSeconds * 0.5f;
            // 10차: 출발 차폐(departFill)를 정확한 천장(Pioneer 우측 홀 y=14) 또는 바닥(Lobby y=0)에서 시작해 공중 부유·허공 노출을 없앤다.
            float departCeilingOffset = toLobby ? 14f : 0f;
            var departFill = toLobby
                ? Rect.MinMaxRect(-halfWidth, departCeilingOffset, halfWidth, departCeilingOffset + accelDist + fillVerticalMargin + rideLens * 3f)
                : Rect.MinMaxRect(-halfWidth, -(accelDist + fillVerticalMargin + rideLens * 3f), halfWidth, 0f);
            var departShaftOpen = toLobby
                ? Rect.MinMaxRect(-3.05f, departCeilingOffset - 0.1f, 3.05f, departCeilingOffset + accelDist + fillVerticalMargin + rideLens * 3f)
                : Rect.MinMaxRect(-3.05f, -(accelDist + fillVerticalMargin + rideLens * 3f), 3.05f, 0.1f);
            CreateShaftVisuals();
            BuildFill(Subtract(departFill, departShaftOpen));
            var departBounds = Offset(departFill, (Vector2)departFloor);
            SetRideBounds(UnionRect(
                Rect.MinMaxRect(departFloor.x - halfWidth - 20f, departFloor.y - 30f, departFloor.x + halfWidth + 20f, departFloor.y + 30f),
                Rect.MinMaxRect(departBounds.xMin - 20f, departBounds.yMin - 30f, departBounds.xMax + 20f, departBounds.yMax + 30f)));
            SetExteriorOpacity(1f);
            SetRushEffects(false, 0f);

            motor.ConfineAroundBody(sideMargin, topMargin);
            confined = true;
            ResetSamples(motor.Confinement);
            playerAboveFloor = player.transform.position.y - currentArea.yMin;

            TakeoverCamera(RoomManager.Instance?.CurrentRoom?.VirtualCamera);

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

            // ---- 2. 출발 준비: 경고등·화살표·구동음·모터음·흔들림·BGM 감쇠 ----
            Vector3 soundPos = car != null ? car.transform.position : player.transform.position;
            PlaySound(ResolveSound(spinUpSound, settings.spinUpSound), soundPos);
            if (car != null)
            {
                car.SetBeacons(true);
                car.SetPanel(toLobby ? FieldElevatorCar.PanelMode.Up : FieldElevatorCar.PanelMode.Down);
            }
            StartMotor(ResolveSound(motorLoop, settings.motorLoopSound), car != null ? car.transform : player.transform);
            StartShake(soundPos);
            MuffleCurrentBgm();
            for (float t = 0f; t < spinUpTime; t += Time.deltaTime) yield return null;

            // ---- 3. 가속 출발(Lobby행 상승 / Pioneer행 하강) + 출발 방이 화면 밖으로 완전히 벗어날 때까지 유지 ----
            CurrentPhase = toLobby ? Phase.Ascending : Phase.Descending;
            float sign = toLobby ? 1f : -1f;
            float accelTotal = peakSpeed * AccelerationSeconds;
            for (var step = TravelVertical(AccelerationSeconds, t => sign * accelTotal * RampDistance(t)); step.MoveNext();)
                yield return step.Current;

            // 출발 방이 화면에서 완전히 벗어날 때까지 고속 이동 유지(FieldElevatorRide와 동일 — 플랫폼 공중 부유 방지)
            float departClearY = toLobby ? (departFloor.y + 14.5f) : (departFloor.y - 3.5f);
            float extraWait = 0f;
            var clearTick = new WaitForFixedUpdate();
            while (extraWait < 1.0f && motor != null && motor.IsConfined)
            {
                var viewCam = Camera.main;
                float camY = viewCam != null ? viewCam.transform.position.y : cameraAnchor.position.y;
                float camH = viewCam != null ? viewCam.orthographicSize : rideLens;
                bool cleared = toLobby ? (camY - camH >= departClearY) : (camY + camH <= departClearY);
                if (cleared) break;
                float dy = sign * peakSpeed * Time.fixedDeltaTime;
                FallSpeed = sign * peakSpeed;
                motor.ShiftConfinement(new Vector2(0f, dy));
                Moved(dy);
                extraWait += Time.fixedDeltaTime;
                yield return clearTick;
                Sample();
            }

            // ---- 4. 고속 갱도 돌입 ----
            CurrentPhase = Phase.Rush;
            SetRushEffects(true, 0f);
            float rampDist = peakSpeed * RushRampSeconds;
            for (var step = TravelVertical(RushRampSeconds, t => sign * rampDist * t,
                t => SetRushEffects(true, Mathf.SmoothStep(0f, 1f, t))); step.MoveNext();)
                yield return step.Current;

            float cruiseDuration = Mathf.Max(0.4f, RushSeconds - 2f * RushRampSeconds);
            double cruiseStarted = Time.timeAsDouble;

            // Pioneer 재입장 시 갱도 암흑 안에서 비동기 스테이징
            if (!toLobby && host != null && context.request.waveData != null)
            {
                FallSpeed = 0f;
                staging = host.Stage(context.request.waveData);
                while (staging.MoveNext())
                {
                    Moved(sign * peakSpeed * Time.deltaTime);
                    yield return staging.Current;
                }
                staging.Dispose();
                staging = null;
            }

            // ---- 5. 암흑 속 방 전환 + 목적지 승강로 위/아래로 원자적 재배치 ----
            float stagedSeconds = (float)(Time.timeAsDouble - cruiseStarted);
            float remaining = Mathf.Max(0f, cruiseDuration - stagedSeconds);
            SwitchForLiftRide(context, toLobby, remaining + RushRampSeconds);

            if (remaining > 0f)
            {
                float cruiseDist = peakSpeed * remaining;
                for (var step = TravelVertical(remaining, t => sign * cruiseDist * t); step.MoveNext();)
                    yield return step.Current;
            }

            if (!toLobby && host != null && host.IsLoading)
            {
                CurrentPhase = Phase.Holding;
                FallSpeed = 0f;
                if (car != null) car.SetPanel(FieldElevatorCar.PanelMode.Hold, host.LoadingProgress);
                float held = 0f;
                while (host.IsLoading)
                {
                    if (car != null) car.SetPanel(FieldElevatorCar.PanelMode.Hold, host.LoadingProgress);
                    Moved(sign * peakSpeed * Time.deltaTime);
                    held += Time.deltaTime;
                    if (held > 30f) break;
                    yield return null;
                }
                if (car != null) car.SetPanel(FieldElevatorCar.PanelMode.Down);
            }
            if (!toLobby && targetRoom != null && targetRoom.ContentRoot != null
                && targetRoom.ContentRoot.TryGetComponent(out CombatSecretArena revisitArena))
            {
                revisitArena.EnsureRightRoomOpened();
                if (destLift == null) destLift = revisitArena.ReturnLift;
            }

            // ---- 6. 고속 잔상 정리 + 도착 Surround 구축 ----
            CurrentPhase = Phase.Rush;
            for (var step = TravelVertical(RushRampSeconds, t => sign * rampDist * t,
                t => SetRushEffects(true, Mathf.SmoothStep(1f, 0f, t))); step.MoveNext();)
                yield return step.Current;

            if (!toLobby && destLift != null)
                BuildSurround(destLift.transform.position, shaftAboveCeiling: true);
            SetRushEffects(false, 0f);

            // ---- 7. 감속 도착(목적지 정박대 바닥에 정확히 안착, 카메라가 방 경계 안으로 완전히 들어올 때까지 블라인더 유지) ----
            CurrentPhase = Phase.Arriving;
            float arrivalDelta = LandingY - currentArea.yMin;
            for (var step = TravelVertical(ArrivalSeconds,
                t => arrivalDelta * SmoothArrival(t),
                t =>
                {
                    arrivalProgress = t;
                    // 카메라가 Lobby 바닥 아래·Pioneer 천장 위에 있는 초반에는 블라인더(ExteriorFill)를 100% 불투명으로 유지하고
                    // 카메라가 목적지 방 경계 안으로 완전히 들어온 후반에만 부드럽게 걷는다.
                    SetExteriorOpacity(Mathf.SmoothStep(1f, 0f, Mathf.InverseLerp(0.68f, 0.96f, t)));
                }); step.MoveNext();)
                yield return step.Current;

            // ---- 8. 착지: 충격음·흔들림·먼지·완충기 반동 → 케이지 도킹 → 문 열림 애니메이션·효과음 ----
            CurrentPhase = Phase.Landing;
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

    private void SwitchForLiftRide(RoomTransitionContext context, bool toLobby, float remainingRushSeconds)
    {
        previousSuppress = targetRoom.SuppressAutomaticWaves;
        if (!toLobby)
        {
            targetRoom.SuppressAutomaticWaves = true;
            if (host != null) host.PrepareArrivalOnLoad = true;
            suppressOwned = true;
        }
        MuteRoomBgm(targetRoom.ContentRoot);

        var manager = RoomManager.Instance;
        var sound = SoundManager.Instance;
        AudioClip prevClip = sound != null ? sound.CurrentBgmClip : null;
        manager.OnRoomChanged += HandleSwitched;
        try { context.SwitchRoom(); }
        finally { manager.OnRoomChanged -= HandleSwitched; }

        HasSwitchedRoom = manager.CurrentRoom == targetRoom;
        if (host != null)
        {
            TrainingRoomLoadingPanel.Dismiss(host);
            LoadingPanelHidden = true;
        }

        if (toLobby)
        {
            destLift = CombatSecretLift.FindLobbyLift(targetRoom);
            if (destLift != null) destLift.SetOpen(false, true, false);
            interior = RoomCameraBox();
        }
        else
        {
            if (host != null && host.Content != null && host.Content.TryGetComponent(out WaveCellTerrain terrain))
                terrain.ResetForArrival();
            CombatSecretArena arena = null;
            if (targetRoom.ContentRoot != null)
            {
                arena = targetRoom.ContentRoot.GetComponent<CombatSecretArena>()
                    ?? targetRoom.ContentRoot.AddComponent<CombatSecretArena>();
                arena.Configure(settings, targetRoom, true, suppressLiftCarSpawn: true);
            }
            destLift = arena != null ? arena.ReturnLift : null;
            if (destLift != null) destLift.SetOpen(false, true, false);
            interior = InteriorRect();
        }

        var roomFollow = targetRoom.VirtualCamera != null ? targetRoom.VirtualCamera.GetComponent<CinemachineFollow>() : null;
        trainingOffset = roomFollow != null ? (Vector2)roomFollow.FollowOffset : Vector2.zero;

        Vector2 dockFloor = destLift != null ? (Vector2)destLift.transform.position : (Vector2)context.request.teleportPoint.position;
        LandingY = dockFloor.y;
        float arrivalSpan = Mathf.Max(peakSpeed * ArrivalSeconds * 0.55f, 15.5f);
        float totalSpan = arrivalSpan + peakSpeed * Mathf.Max(0f, remainingRushSeconds);
        // Lobby행(상승)은 정박대 아래에서 출발해 올라오고, Pioneer행(하강)은 천장 위에서 출발해 내려온다.
        Vector2 relocatedFeet = toLobby
            ? new Vector2(dockFloor.x, LandingY - totalSpan)
            : new Vector2(dockFloor.x, LandingY + totalSpan);

        RelocateAtomically(relocatedFeet);

        float halfWidth = ShaftHalfWidth();
        float vert = Mathf.Max(fillVerticalMargin, rideLens + 3f);
        // 10차: Lobby 바닥 아래 및 Pioneer 우측 홀(y 0..14) 바깥 허공을 완벽히 가리고 수직 승강로(±3.05)만 열어 둔다.
        Rect openWindow = toLobby
            ? Rect.MinMaxRect(dockFloor.x - 42f, dockFloor.y, dockFloor.x + 42f, dockFloor.y + 30f)
            : Rect.MinMaxRect(dockFloor.x - 16f, dockFloor.y, dockFloor.x + 24f, dockFloor.y + 14f);
        Rect shaftSlot = toLobby
            ? Rect.MinMaxRect(dockFloor.x - 3.05f, relocatedFeet.y - rideLens * 2f, dockFloor.x + 3.05f, dockFloor.y + 0.2f)
            : Rect.MinMaxRect(dockFloor.x - 3.05f, dockFloor.y + 13.8f, dockFloor.x + 3.05f, relocatedFeet.y + rideLens * 2f);
        var outer = Rect.MinMaxRect(
            Mathf.Min(openWindow.xMin, dockFloor.x - halfWidth),
            Mathf.Min(openWindow.yMin - vert, relocatedFeet.y - rideLens * 2f),
            Mathf.Max(openWindow.xMax, dockFloor.x + halfWidth),
            Mathf.Max(openWindow.yMax + vert, relocatedFeet.y + rideLens * 2f));
        var origin = (Vector2)transform.position;
        var maskRects = Subtract(Offset(outer, -origin), Offset(openWindow, -origin));
        var finalMask = new List<Rect>(maskRects.Length * 2);
        var localSlot = Offset(shaftSlot, -origin);
        for (int i = 0; i < maskRects.Length; i++)
            finalMask.AddRange(Subtract(maskRects[i], localSlot));
        BuildFill(finalMask.ToArray());
        SetRideBounds(UnionRect(RoomCameraBox(), outer));
        SetExteriorOpacity(1f);

        if (prevClip != null && sound != null) sound.FadeOutBGM(prevClip, 1.2f);
    }

    private static Rect UnionRect(Rect a, Rect b)
        => Rect.MinMaxRect(Mathf.Min(a.xMin, b.xMin), Mathf.Min(a.yMin, b.yMin), Mathf.Max(a.xMax, b.xMax), Mathf.Max(a.yMax, b.yMax));

    private void RelocateAtomically(Vector2 feetTarget)
    {
        Vector3 prevFeet = new Vector3(currentArea.center.x, currentArea.yMin, 0f);
        Vector3 delta = new Vector3(feetTarget.x - prevFeet.x, feetTarget.y - prevFeet.y, 0f);

        transform.position = new Vector3(feetTarget.x, feetTarget.y, transform.position.z);
        if (car != null && followingCar)
        {
            car.transform.position = new Vector3(feetTarget.x, feetTarget.y, car.transform.position.z);
            car.SetCableTop(car.transform.position + Vector3.up * 22f);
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

    // ===================== 카메라·정렬층·UI 관리 =====================

    private void TakeoverCamera(CinemachineCamera referenceCam)
    {
        departingCamera = RoomManager.Instance?.CurrentRoom?.VirtualCamera;
        disabledDepartingCamera = false;
        var view = Camera.main;
        cameraTakeoverFrom = view != null ? (Vector2)view.transform.position : TrackedFeet();
        cameraTakeoverT = 0f;

        if (departingCamera != null && departingCamera.enabled)
        {
            departingCamera.enabled = false;
            disabledDepartingCamera = true;
        }

        if (rideCamera != null)
        {
            var lensSource = referenceCam != null ? referenceCam : departingCamera;
            if (lensSource != null)
            {
                var lens = lensSource.Lens;
                lens.OrthographicSize = rideLens;
                rideCamera.Lens = lens;
            }
            else rideCamera.Lens.OrthographicSize = rideLens;

            cameraAnchor.position = new Vector3(cameraTakeoverFrom.x, cameraTakeoverFrom.y, 0f);
            rideCamera.transform.position = new Vector3(cameraTakeoverFrom.x, cameraTakeoverFrom.y, -20f);
            rideCamera.gameObject.SetActive(true);
            rideCamera.enabled = true;
            rideCamera.Priority = ridePriority;
            rideCamera.PreviousStateIsValid = false;
        }
        if (view != null)
        {
            lastTrackedCameraPos = view.transform.position;
            hasLastCameraPos = true;
        }
    }

    private void ReleaseToArenaAndBeginFight()
    {
        RetireSurround();
        SetExteriorOpacity(0f);
        SetRushEffects(false, 0f);
        RestorePlayerRenderers();
        if (confined && player != null && motor != null)
        {
            motor.ClearConfinement();
            player.externalForce = Vector2.zero;
            player.Velocity = Vector2.zero;
        }
        confined = false;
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
        if (rideCamera != null) rideCamera.Priority = idlePriority;
        RestoreUi();
        RestoreBgm();
        RestoreSuppress();
        IsRiding = false;

        if (targetRoom != null && targetRoom.WaveManager != null && !targetRoom.WaveManager.IsWaveActive
            && RoomManager.Instance != null && RoomManager.Instance.CurrentRoom == targetRoom)
        {
            targetRoom.WaveManager.BeginWaves();
            WavesBegun = true;
        }
    }

    private void ReleaseAfterLiftRide()
    {
        RetireSurround();
        SetExteriorOpacity(0f);
        SetRushEffects(false, 0f);
        RestorePlayerRenderers();
        if (confined && player != null && motor != null)
        {
            motor.ClearConfinement();
            player.externalForce = Vector2.zero;
            player.Velocity = Vector2.zero;
        }
        confined = false;
        if (targetRoom != null && targetRoom.VirtualCamera != null)
        {
            targetRoom.VirtualCamera.enabled = true;
            targetRoom.VirtualCamera.PreviousStateIsValid = false;
        }
        if (rideCamera != null) rideCamera.Priority = idlePriority;
        RestoreUi();
        RestoreBgm();
        RestoreSuppress();
        IsRiding = false;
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
        ClearSurround();
        RestorePlayerRenderers();
        if (confined && player != null && motor != null)
        {
            motor.ClearConfinement();
            player.externalForce = Vector2.zero;
            player.Velocity = Vector2.zero;
        }
        confined = false;
        if (disabledDepartingCamera && !HasSwitchedRoom && departingCamera != null)
            departingCamera.enabled = true;
        disabledDepartingCamera = false;
        if (HasSwitchedRoom && targetRoom != null && targetRoom.VirtualCamera != null)
            targetRoom.VirtualCamera.enabled = true;
        if (rideCamera != null) rideCamera.Priority = idlePriority;
        RestoreUi();
        RestoreBgm();
        RestoreSuppress();
        if (!liftMode && HasSwitchedRoom && !WavesBegun && targetRoom != null && targetRoom.WaveManager != null
            && RoomManager.Instance != null && RoomManager.Instance.CurrentRoom == targetRoom)
        {
            targetRoom.WaveManager.BeginWaves();
            WavesBegun = true;
        }
        IsRiding = false;
        CurrentPhase = Phase.Idle;
        if (ActiveRide == this) ActiveRide = null;
    }

    // ===================== 물리 틱 이동(RaycastMotor2D 구속 영역 기반) =====================

    private IEnumerator TravelVertical(float duration, Func<float, float> deltaCurve, Action<float> present = null)
    {
        float from = currentArea.yMin;
        var tick = new WaitForFixedUpdate();
        int count = Mathf.Max(1, Mathf.RoundToInt(duration / Time.fixedDeltaTime));
        for (int index = 1; index <= count; index++)
        {
            if (motor == null || !motor.IsConfined) throw new InvalidOperationException("이동 중 구속이 해제되었습니다.");
            float progress = (float)index / count;
            float step = from + deltaCurve(progress) - currentArea.yMin;
            FallSpeed = step / Time.fixedDeltaTime;
            motor.ShiftConfinement(Vector2.up * step);
            present?.Invoke(progress);
            Moved(step);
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
            if (motor == null || !motor.IsConfined) throw new InvalidOperationException("정렬 중 구속이 해제되었습니다.");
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

    private static float RampDistance(float t) => t * t * t * (1f - t * 0.5f);
    private static float ArrivalFallCurve(float t) => Mathf.Lerp(t, (t - RampDistance(t)) * 2f, 0.55f);
    // 자유낙하 착지 전용 단조 가속 곡선: f'(0)=0.68 → f'(1)=1.32로 바닥에 닿을 때까지 꾸준히 빨라지다 퍽 내리꽂힌다.
    private static float SlamFallCurve(float t) => t * (0.68f + 0.32f * t);
    private static float SmoothArrival(float t) => t * t * t * (10f + t * (-15f + t * 6f));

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

    private void Sample()
    {
        double time = Time.fixedTimeAsDouble;
        if (time == sampleTime) { currentArea = motor.Confinement; return; }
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
            if (cameraTakeoverT < 1f) cameraTakeoverT = Mathf.Min(1f, cameraTakeoverT + Time.deltaTime / 0.24f);
            Vector2 feet = TrackedFeet();
            if (followingCar && car != null)
            {
                car.transform.position = new Vector3(feet.x, feet.y, car.transform.position.z);
                car.SetCableTop(car.transform.position + Vector3.up * 22f);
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
        }
        if (shake != null)
        {
            Vector3 at = car != null ? car.transform.position : (player != null ? player.transform.position : transform.position);
            shake.Position = at;
        }
        UpdateShaftVisuals();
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
                baseLens *= duel.RoomZoomScale;
        }
        return Mathf.Max(4f, baseLens);
    }

    private void UpdateAnchor()
    {
        if (cameraAnchor == null) return;
        Vector2 floor = TrackedFeet();
        float lookY = liftMode ? carLookY : descentLookY;
        Vector2 anchor = floor + Vector2.up * lookY;

        if (cameraTakeoverT < 1f)
        {
            float s = cameraTakeoverT * cameraTakeoverT * (3f - 2f * cameraTakeoverT);
            anchor = Vector2.Lerp(cameraTakeoverFrom, anchor, s);
        }

        // 10차: Arriving뿐 아니라 Landing 단계에서도 RoomClamped 프레이밍을 유지해 착지 순간 바닥 아래 스냅을 방지한다.
        if (HasSwitchedRoom && CurrentPhase >= Phase.Arriving && CurrentPhase != Phase.Holding)
        {
            float destLens = EffectiveDestinationLens();
            float blend;
            if (CurrentPhase == Phase.Landing)
            {
                blend = 1f;
            }
            else
            {
                float distanceProgress = liftMode && liftAscending
                    ? Mathf.InverseLerp(LandingY - framingStart, LandingY, floor.y)
                    : Mathf.InverseLerp(LandingY + framingStart, LandingY, floor.y);
                float timeProgress = Mathf.InverseLerp(0.32f, 1f, arrivalProgress);
                blend = SmoothArrival(Mathf.Min(distanceProgress, timeProgress));
            }
            float activeLens = Mathf.Lerp(rideLens, destLens, blend);
            if (rideCamera != null && Mathf.Abs(rideCamera.Lens.OrthographicSize - activeLens) > 0.005f)
            {
                var l = rideCamera.Lens;
                l.OrthographicSize = activeLens;
                rideCamera.Lens = l;
            }
            // 자유낙하(Pioneer 보스방) 도착 시에는 Player를 쫓지 않고 안정된 아레나 시점으로 부드럽게 정착한다.
            Vector2 desired = !liftMode
                ? new Vector2(interior.center.x + 12f, interior.yMin + destLens * 0.62f)
                : new Vector2(floor.x, floor.y + playerAboveFloor) + trainingOffset;
            Vector2 view = RoomClamped(desired, activeLens);
            anchor = Vector2.Lerp(anchor, view, blend);
        }
        cameraAnchor.position = new Vector3(anchor.x, anchor.y, 0f);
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
    {
        var confiner = targetRoom != null && targetRoom.VirtualCamera != null
            ? targetRoom.VirtualCamera.GetComponent<CinemachineConfiner2D>()
            : null;
        if (confiner != null && confiner.BoundingShape2D is BoxCollider2D box)
        {
            var t = box.transform;
            Vector2 center = t.TransformPoint(box.offset);
            Vector2 size = Vector2.Scale(box.size, new Vector2(Mathf.Abs(t.lossyScale.x), Mathf.Abs(t.lossyScale.y)));
            return new Rect(center - size * 0.5f, size);
        }
        return Rect.MinMaxRect(interior.xMin - 1f, interior.yMin - 4.5f, interior.xMax + 1f, interior.yMax + 1f);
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

    // ===================== 갱도 어둠·바깥 채움·방향별 바람/속도 잔상 =====================

    private void CreateShaftVisuals()
    {
        if (shaftVisuals != null) return;
        fillTint = new MaterialPropertyBlock();

        if (exteriorFill == null)
        {
            var fillGo = new GameObject("ExteriorFill");
            fillGo.transform.SetParent(transform, false);
            exteriorFill = fillGo.AddComponent<MeshFilter>();
            fillRenderer = fillGo.AddComponent<MeshRenderer>();
            fillRenderer.sharedMaterial = CreateDefaultSpriteMaterial();
        }
        else if (!exteriorFill.TryGetComponent(out fillRenderer))
        {
            fillRenderer = exteriorFill.gameObject.AddComponent<MeshRenderer>();
        }
        if (fillRenderer.sharedMaterial == null) fillRenderer.sharedMaterial = CreateDefaultSpriteMaterial();
        fillRenderer.sortingLayerID = 0;
        fillRenderer.sortingOrder = 31997;

        var root = new GameObject("ShaftVisuals");
        shaftVisuals = root.transform;
        shaftVisuals.SetParent(transform, false);

        darkMesh = new Mesh { name = "SecretShaftDarkness" };
        darkMesh.vertices = new[] { new Vector3(-1f, -1f), new Vector3(-1f, 1f), new Vector3(1f, 1f), new Vector3(1f, -1f) };
        darkMesh.colors = new[] { Color.white, Color.white, Color.white, Color.white };
        darkMesh.triangles = new[] { 0, 1, 2, 0, 2, 3 };
        darkMesh.RecalculateBounds();
        darkRenderer = AddShaftRenderer("Darkness", darkMesh, fillRenderer.sharedMaterial, 31998);
        var props = new MaterialPropertyBlock();
        props.SetColor(TintId, VoidColor);
        darkRenderer.SetPropertyBlock(props);

        beamMesh = new Mesh { name = "SecretShaftBeams" };
        beamMesh.MarkDynamic();
        beamRenderer = AddShaftRenderer("PassingBeams", beamMesh, fillRenderer.sharedMaterial, 31999);
    }

    private static Material CreateDefaultSpriteMaterial()
    {
        var shader = Shader.Find("Sprites/Default") ?? Shader.Find("Universal Render Pipeline/2D/Sprite-Unlit-Default");
        return shader != null ? new Material(shader) : null;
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

    private void UpdateShaftVisuals()
    {
        if (shaftVisuals == null || darkRenderer == null || (!darkRenderer.enabled && !beamRenderer.enabled)) return;
        var cam = Camera.main;
        float height = Mathf.Max(rideLens, cam != null ? cam.orthographicSize : rideLens);
        float width = height * (cam != null ? cam.aspect : 16f / 9f);
        if (cameraAnchor != null)
            shaftVisuals.position = new Vector3(cameraAnchor.position.x, cameraAnchor.position.y, shaftVisuals.position.z);
        darkRenderer.transform.localScale = new Vector3(width + 5f, height + 5f, 1f);
        if (!beamRenderer.enabled) return;

        // 하강·자유낙하 중에는 바람·구조물 잔상이 위로 치솟고, 상승(Lobby행) 중에는 아래로 흘러내린다.
        const float spacing = 3f;
        bool ascending = liftMode && liftAscending;
        WindUpward = !ascending;
        float scrollStep = Time.deltaTime * Mathf.Lerp(12f, 68f, shaftUrgency);
        beamScroll = Mathf.Repeat(beamScroll + scrollStep, 192f);

        beamVertices.Clear();
        beamColors.Clear();
        beamTriangles.Clear();
        float extentY = height + 4f;
        float edge = width + 5f;
        shaftMinY = -extentY;
        shaftMaxY = extentY;

        float light = shaftUrgency * 0.26f;
        if (!liftMode)
        {
            // 10차: 해치→Pioneer 보스방 고속 자유낙하 중에도 중앙의 파란색 통로(좌·우 시안 레일 + 하강 유도 V 쉐브론)를 삭제하지 않고 그대로 유지한다.
            BlueChuteMaintained = true;
            float chuteAlpha = Mathf.Clamp01(0.72f + shaftUrgency * 0.28f);
            Color outerBlue = new(0.08f, 0.54f, 1.0f, chuteAlpha);
            Color innerBlue = new(0.35f, 0.86f, 1.0f, chuteAlpha * 0.78f);
            Color chevronCol = new(0.18f, 0.78f, 1.0f, chuteAlpha * 0.85f);
            // 통로 바깥 블라인더 암흑과 파란색 레일 경계(OpenPitVisual x = ±2.86 / ±2.66과 동일 규격)
            AddShaftBeam(-2.90f, -extentY, -2.82f, extentY, outerBlue);
            AddShaftBeam(2.82f, -extentY, 2.90f, extentY, outerBlue);
            AddShaftBeam(-2.69f, -extentY, -2.63f, extentY, innerBlue);
            AddShaftBeam(2.63f, -extentY, 2.69f, extentY, innerBlue);

            const float chevronSpacing = 2.2f;
            float chevShift = Mathf.Repeat(beamScroll * 0.65f, chevronSpacing);
            int chevCount = Mathf.CeilToInt((extentY + chevronSpacing * 2f) / chevronSpacing);
            for (int i = -chevCount; i <= chevCount; i++)
            {
                float cy = i * chevronSpacing + chevShift;
                if (cy < -extentY - 0.5f || cy > extentY + 0.5f) continue;
                AddBlueChuteChevron(-1.4f, cy, chevronCol);
                AddBlueChuteChevron(1.4f, cy, chevronCol);
            }
        }
        else
        {
            Color rail = new(0.15f, 0.20f, 0.24f, light * 0.56f);
            AddShaftBeam(-3.6f, -extentY, -3.44f, extentY, rail);
            AddShaftBeam(3.44f, -extentY, 3.6f, extentY, rail);
        }
        int count = Mathf.CeilToInt((extentY + spacing * 4f) / spacing);
        float beamShift = Mathf.Repeat(beamScroll * 0.5f, spacing * 4f);
        for (int i = -count; i <= count; i++)
        {
            float y = ascending ? (i * spacing - beamShift) : (i * spacing + beamShift - spacing * 4f);
            float thickness = i % 4 == 0 ? 0.31f : 0.15f;
            Color beam = new(0.22f, 0.27f, 0.32f, light * (i % 4 == 0 ? 0.80f : 0.48f));
            AddShaftBeam(-edge, y - thickness, -2.55f, y, beam);
            AddShaftBeam(2.55f, y - thickness, edge, y, beam);
        }
        AddSpeedStreaks(width, extentY, ascending);
        beamMesh.Clear();
        beamMesh.SetVertices(beamVertices);
        beamMesh.SetColors(beamColors);
        beamMesh.SetTriangles(beamTriangles, 0);
    }

    private void AddBlueChuteChevron(float cx, float cy, Color color)
    {
        // OpenPitVisual과 동일한 하강 유도 'V' 화살표 두 팔
        AddShaftSegment(new Vector2(cx - 0.35f, cy + 0.22f), new Vector2(cx, cy - 0.12f), 0.036f, color);
        AddShaftSegment(new Vector2(cx, cy - 0.12f), new Vector2(cx + 0.35f, cy + 0.22f), 0.036f, color);
    }

    private void AddShaftSegment(Vector2 a, Vector2 b, float halfWidth, Color color)
    {
        Vector2 d = b - a;
        float len = d.magnitude;
        if (len < 1e-4f) return;
        Vector2 n = new Vector2(-d.y, d.x) * (halfWidth / len);
        int first = beamVertices.Count;
        beamVertices.Add(new Vector3(a.x - n.x, a.y - n.y, 0f));
        beamVertices.Add(new Vector3(a.x + n.x, a.y + n.y, 0f));
        beamVertices.Add(new Vector3(b.x + n.x, b.y + n.y, 0f));
        beamVertices.Add(new Vector3(b.x - n.x, b.y - n.y, 0f));
        beamColors.Add(color); beamColors.Add(color); beamColors.Add(color); beamColors.Add(color);
        beamTriangles.Add(first); beamTriangles.Add(first + 1); beamTriangles.Add(first + 2);
        beamTriangles.Add(first); beamTriangles.Add(first + 2); beamTriangles.Add(first + 3);
    }

    private void AddSpeedStreaks(float width, float height, bool ascending)
    {
        const float interval = 7.5f;
        float laneWidth = Mathf.Max(0.4f, width - 1.4f);
        int lanes = liftMode ? 7 : 9;
        for (int side = -1; side <= 1; side += 2)
        for (int lane = 0; lane < lanes; lane++)
        {
            bool near = lane % 3 != 0;
            float baseOffset = liftMode ? 2.9f : 1.15f;
            float x = side * (baseOffset + laneWidth * (0.04f + lane * (0.92f / lanes)));
            float phase = lane * 3.19f + (side > 0 ? 1.82f : 0f);
            float offset = Mathf.Repeat(beamScroll * (near ? 1.05f : 0.55f) + phase, interval);
            float length = Mathf.Lerp(0.75f, near ? 6.2f : 3.5f, shaftUrgency) * (0.72f + 0.1f * (lane % 4));
            float halfWidth = near ? 0.036f + 0.008f * (lane % 3) : 0.022f;
            Color color = liftMode
                ? new(0.55f, 0.78f, 0.94f, shaftUrgency * (near ? 0.60f : 0.32f))
                : new(0.74f, 0.90f, 1.0f, shaftUrgency * (near ? 0.72f : 0.36f));
            int count = Mathf.CeilToInt((height + length + interval) / interval);
            for (int row = -count; row <= count; row++)
            {
                float bottom = ascending ? (row * interval - offset) : (row * interval + offset - interval);
                float low = Mathf.Max(bottom, shaftMinY);
                float high = Mathf.Min(bottom + length, shaftMaxY);
                if (low >= high) continue;
                AddSpeedStreak(x, low, high - low, halfWidth, color, !ascending);
            }
        }
    }

    private void AddSpeedStreak(float x, float y, float length, float width, Color color, bool upwardTail)
    {
        int first = beamVertices.Count;
        Color clear = color;
        clear.a = 0f;
        float peakFrac = upwardTail ? 0.77f : 0.23f;
        beamVertices.Add(new Vector3(x - width * 0.4f, y));
        beamVertices.Add(new Vector3(x - width, y + length * peakFrac));
        beamVertices.Add(new Vector3(x - width * 0.24f, y + length));
        beamVertices.Add(new Vector3(x + width * 0.24f, y + length));
        beamVertices.Add(new Vector3(x + width, y + length * peakFrac));
        beamVertices.Add(new Vector3(x + width * 0.4f, y));
        beamColors.Add(clear);
        beamColors.Add(color);
        beamColors.Add(clear);
        beamColors.Add(clear);
        beamColors.Add(color);
        beamColors.Add(clear);
        beamTriangles.Add(first); beamTriangles.Add(first + 1); beamTriangles.Add(first + 4);
        beamTriangles.Add(first); beamTriangles.Add(first + 4); beamTriangles.Add(first + 5);
        beamTriangles.Add(first + 1); beamTriangles.Add(first + 2); beamTriangles.Add(first + 3);
        beamTriangles.Add(first + 1); beamTriangles.Add(first + 3); beamTriangles.Add(first + 4);
    }

    private void AddShaftBeam(float left, float bottom, float right, float top, Color color)
    {
        bottom = Mathf.Max(bottom, shaftMinY);
        top = Mathf.Min(top, shaftMaxY);
        if (bottom >= top) return;
        int first = beamVertices.Count;
        beamVertices.Add(new Vector3(left, bottom));
        beamVertices.Add(new Vector3(left, top));
        beamVertices.Add(new Vector3(right, top));
        beamVertices.Add(new Vector3(right, bottom));
        for (int i = 0; i < 4; i++) beamColors.Add(color);
        beamTriangles.Add(first); beamTriangles.Add(first + 1); beamTriangles.Add(first + 2);
        beamTriangles.Add(first); beamTriangles.Add(first + 2); beamTriangles.Add(first + 3);
    }

    private float ShaftHalfWidth()
    {
        var cam = Camera.main;
        return Mathf.Max(fillHalfWidth, rideLens * (cam != null ? cam.aspect : 16f / 9f) + 5f);
    }

    private void SetExteriorOpacity(float opacity)
    {
        if (fillRenderer == null) return;
        fillTint.SetColor(TintId, new Color(1f, 1f, 1f, opacity));
        fillRenderer.SetPropertyBlock(fillTint);
        fillRenderer.enabled = opacity > 0f;
    }

    private void BuildFill(params Rect[] rects)
    {
        if (exteriorFill == null) return;
        if (fillMesh == null)
        {
            fillMesh = new Mesh { name = "SecretShaftExteriorFill" };
            fillMesh.MarkDynamic();
        }
        if (exteriorFill.sharedMesh != fillMesh) exteriorFill.sharedMesh = fillMesh;
        fillVertices.Clear(); fillColors.Clear(); fillTriangles.Clear();
        foreach (var r in rects)
        {
            if (r.width <= 0f || r.height <= 0f) continue;
            int first = fillVertices.Count;
            fillVertices.Add(new Vector3(r.xMin, r.yMin));
            fillVertices.Add(new Vector3(r.xMin, r.yMax));
            fillVertices.Add(new Vector3(r.xMax, r.yMax));
            fillVertices.Add(new Vector3(r.xMax, r.yMin));
            for (int i = 0; i < 4; i++) fillColors.Add(VoidColor);
            fillTriangles.Add(first); fillTriangles.Add(first + 1); fillTriangles.Add(first + 2);
            fillTriangles.Add(first); fillTriangles.Add(first + 2); fillTriangles.Add(first + 3);
        }
        fillMesh.Clear();
        fillMesh.SetVertices(fillVertices);
        fillMesh.SetColors(fillColors);
        fillMesh.SetTriangles(fillTriangles, 0);
        fillMesh.RecalculateBounds();
    }

    private static Rect Offset(Rect r, Vector2 delta) => new(r.position + delta, r.size);

    private static Rect[] Subtract(Rect outer, Rect hole)
    {
        var cut = Rect.MinMaxRect(
            Mathf.Max(outer.xMin, hole.xMin), Mathf.Max(outer.yMin, hole.yMin),
            Mathf.Min(outer.xMax, hole.xMax), Mathf.Min(outer.yMax, hole.yMax));
        if (cut.width <= 0f || cut.height <= 0f) return new[] { outer };
        return new[]
        {
            Rect.MinMaxRect(outer.xMin, outer.yMin, outer.xMax, cut.yMin),
            Rect.MinMaxRect(outer.xMin, cut.yMax, outer.xMax, outer.yMax),
            Rect.MinMaxRect(outer.xMin, cut.yMin, cut.xMin, cut.yMax),
            Rect.MinMaxRect(cut.xMax, cut.yMin, outer.xMax, cut.yMax),
        };
    }

    private void SetRushEffects(bool dark, float urgency)
    {
        shaftUrgency = Mathf.Clamp01(urgency);
        ShaftDarkness = dark ? 1f : 0f;
        if (darkRenderer != null) darkRenderer.enabled = dark;
        if (beamRenderer != null) beamRenderer.enabled = shaftUrgency > 0f;
        if (rideImpulse != null) rideImpulse.Gain = impulseGain * Mathf.Lerp(1f, 3.2f, shaftUrgency);
        var src = loop != null ? loop.GetSource() : null;
        if (src != null)
        {
            src.pitch = motorPitch * Mathf.Lerp(1f, 1.55f, shaftUrgency);
            src.volume = motorVolume * Mathf.Lerp(1f, 1.25f, shaftUrgency);
        }
    }

    // ===================== Surround·BGM·소리·흔들림 =====================

    private void BuildSurround(Vector2 entryWorld, bool shaftAboveCeiling)
    {
        if (host == null || host.Content == null || !host.Content.TryGetComponent(out WaveCellTerrain terrain)) return;
        if (surround == null)
        {
            var node = new GameObject("FieldElevatorSurround");
            node.transform.SetParent(transform, false);
            surround = node.AddComponent<FieldElevatorSurround>();
        }
        surround.Build(terrain, entryWorld, shaftAboveCeiling: shaftAboveCeiling);
    }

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
        RestorePlayerRenderers();
        if (ActiveRide == this) ActiveRide = null;
        if (fillMesh != null) Destroy(fillMesh);
        if (darkMesh != null) Destroy(darkMesh);
        if (beamMesh != null) Destroy(beamMesh);
    }
}
