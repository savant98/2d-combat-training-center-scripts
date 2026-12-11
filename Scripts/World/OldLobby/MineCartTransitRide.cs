using System;
using System.Collections;
using System.Collections.Generic;
using Unity.Cinemachine;
using UnityEngine;

/// <summary>
/// 구 로비 ↔ 훈련 방 광차 이동 연출(2026-12-08 사용자 요청: "승강기 연출을 왼→오로 가는 느낌으로"). FieldElevatorRide의 순서를 가로축으로 옮겼다.
/// - Outbound(출발): 정거장 광차에 올라탐(구속 상자를 차체 안쪽 바닥으로 옮김) → 전조등·경적·구동음 → 오른쪽으로 가속(구 로비 오른쪽 벽의 갱도로)
///   → 구 로비가 화면을 벗어나면 어두운 갱도 돌진(지나가는 갱도 골조·레일 침목·붉은 표지등·잔상) → 갱도가 화면을 가리는 동안 훈련 방 준비(host.Stage)
///   → 방 전환(Wave 자동 시작 막음·로딩 표시 숨김) → 훈련 방 시작 지점 왼쪽 어둠 속에서 최고 속도로 들어와 감속·정지(제동 불꽃)
///   → Player가 오른쪽으로 뛰어내림(시작 지점) → 구속 해제·Wave 시작 → 빈 광차는 왼쪽 갱도로 되돌아감 → 장치를 끄고 광차를 구 로비 정거장에 돌려 둔다
///   (MineCartStation.ReceiveCar — 호출이 풀렸으므로 갱도 대기 자리, Away).
/// - Return(귀환): 훈련 방에서 화면을 어둡게 → 구 로비로 방 전환 → 오른쪽 갱도 어둠 속에서 들어와 정거장에 정지 → 승강장으로 뛰어내림 → 해제
///   → 빈 광차는 다시 오른쪽 갱도로 떠난다(2026-12-11 사용자 10차 결정 D48 — 정박대는 비고, 다음 호출은 언제나 '도착').
/// - 전조등은 진행 방향 쪽을 켠다(MineCartTransitCar.SetLead — 오른쪽으로 달리면 +1, 왼쪽이면 −1).
/// - Player는 위치를 직접 바꾸지 않는다: 모터 구속(ConfineAroundBody)을 물리 틱마다 ShiftConfinement로 옮긴다(지형보다 구속이 우선이라 벽 속 갱도를 지난다).
///   방을 옮길 때만 ResetPlayerPosition(구속도 같이 옮겨진다)을 쓴다(FieldElevatorRide와 같음).
/// - 표시: 광차·카메라 기준점은 LateUpdate(98, Brain 갱신 직전)에서 직전 두 물리 틱의 구속 영역을 보간해 놓는다.
/// - 방 바깥은 어둠(exteriorFill, Default 층 31997), 돌진 중에는 화면 전체 어둠(31998)과 갱도 골조(31999)를 덮는다. 광차·Player는 Player 층이라 위에 보인다.
/// </summary>
[DisallowMultipleComponent, DefaultExecutionOrder(98)]
public sealed class MineCartTransitRide : MonoBehaviour
{
    public enum Mode { Outbound, Return }
    public enum Phase { Idle, Boarding, Accelerating, Rush, Holding, Arriving, Landing, Alighting, Releasing, Departing }

    [Header("구성")]
    [SerializeField, Tooltip("이동 중에만 켜는 표시 장치(카메라·채움·갱도)")] private GameObject rig;
    [SerializeField, Tooltip("이동 중 광차가 붙는 부모")] private Transform carHolder;
    [SerializeField] private CinemachineCamera rideCamera;
    [SerializeField, Tooltip("이동 카메라가 따라가는 기준점")] private Transform cameraAnchor;
    [SerializeField, Tooltip("이동 카메라 범위(실행 중 월드 사각형으로 맞춘다)")] private BoxCollider2D rideBounds;
    [SerializeField, Tooltip("방 바깥을 어둡게 덮는 채움(실행 중 메시를 만든다). 재질은 정점 색·_Color를 쓴다")] private MeshFilter exteriorFill;
    [SerializeField, Tooltip("갱도 골조·레일·잔상 재질(정점 색 × _Color, HDR). 비우면 채움 재질을 쓴다")] private Material tunnelLineMaterial;

    [Header("움직임")]
    [SerializeField, Min(1f), Tooltip("최고 속도(칸/초)")] private float cruiseSpeed = 22f;
    [SerializeField, Min(.05f)] private float boardTime = .5f;
    [SerializeField, Min(0f), Tooltip("올라탈 때·뛰어내릴 때 포물선 높이")] private float hopHeight = .9f;
    [SerializeField, Min(0f)] private float spinUpTime = .55f;
    [SerializeField, Min(.5f)] private float accelerationSeconds = 3f;
    [SerializeField, Min(.5f), Tooltip("갱도 돌진 최소 시간(방 준비가 더 걸리면 그만큼 길어진다)")] private float rushSeconds = 2.6f;
    [SerializeField, Min(.1f)] private float rushRampSeconds = .5f;
    [SerializeField, Min(.5f)] private float arrivalSeconds = 3.2f;
    [SerializeField, Min(.5f)] private float returnArrivalSeconds = 2.8f;
    [SerializeField, Min(0f)] private float landingSettle = .35f;
    [SerializeField, Min(.3f), Tooltip("정지한 광차에서 내려 서는 곳까지(시작 지점은 광차 오른쪽)")] private float alightDistance = 1.9f;
    [SerializeField, Min(.05f)] private float alightTime = .42f;
    [SerializeField, Min(0f)] private float departDelay = .55f;
    [SerializeField, Min(.5f)] private float departSpeed = 14f;
    [SerializeField, Min(.5f)] private float departAcceleration = 10f;
    [SerializeField, Min(0f)] private float sideMargin = .12f, topMargin = .12f;

    [Header("카메라")]
    [SerializeField] private int ridePriority = 40;
    [SerializeField] private int idlePriority = -1;
    [SerializeField, Min(1f)] private float rideLens = 7f;
    [SerializeField, Tooltip("광차 바닥에서 카메라 기준점까지(x는 진행 방향 앞)")] private Vector2 lookAhead = new Vector2(4.5f, 2.2f);
    [SerializeField, Min(.5f), Tooltip("정지 지점까지 이 거리 안에서 방 카메라 화면으로 맞춘다")] private float framingStart = 10f;
    [SerializeField, Min(0f), Tooltip("방 카메라로 넘긴 뒤 장치를 끄기까지(블렌드보다 길게)")] private float blendOutWait = 1.1f;
    [SerializeField, Min(.05f)] private float returnFadeOut = .45f;
    [SerializeField, Min(.05f)] private float returnFadeIn = .8f;

    [Header("소리·진동")]
    [SerializeField] private SoundOptions hornSound;
    [SerializeField] private SoundOptions spinUpSound;
    [SerializeField, Tooltip("이동 중 반복음(광차를 따라감)")] private SoundOptions motorLoop;
    [SerializeField, Tooltip("레일 이음매를 지날 때")] private SoundOptions railTick;
    [SerializeField] private SoundOptions brakeSound;
    [SerializeField] private SoundOptions hopSound;
    [SerializeField, Tooltip("정지할 때(소리·흔들림)")] private FeedbackDataSO stopFeedback;
    [SerializeField, Min(0f), Tooltip("움직이는 동안의 지속 흔들림 세기")] private float rideShake = .08f;
    [SerializeField, Min(.5f), Tooltip("레일 이음매 간격(칸)")] private float railJoint = 6f;

    [Header("BGM")]
    [SerializeField, Range(0f, 1f), Tooltip("출발할 때 지금 방 BGM을 멀리 들리게 줄이는 음량")] private float departBgmDistanceVolume = .12f;
    [SerializeField, Tooltip("출발할 때 지금 방 BGM의 고음 상한(Hz)")] private float departBgmCutoff = 700f;
    [SerializeField, Min(0f)] private float departBgmRamp = 2.5f;
    [SerializeField, Min(0f)] private float departBgmFadeOut = 1.5f;

    public static MineCartTransitRide Instance { get; private set; }

    public Mode CurrentMode { get; private set; }
    public Phase CurrentPhase { get; private set; } = Phase.Idle;
    /// <summary>탑승부터 구속 해제(출발이면 Wave 시작)까지.</summary>
    public bool IsRiding { get; private set; }
    /// <summary>이동 중이거나 빈 광차가 떠나는 중(새 이동을 받지 않는다).</summary>
    public bool IsBusy => IsRiding || departRoutine != null;
    public bool HasSwitchedRoom { get; private set; }
    public bool WavesBegun { get; private set; }
    public float CarSpeed { get; private set; }
    public float PeakSpeed => peakSpeed;
    /// <summary>갱도에서 방을 바꾸는 데 걸린 시간(ms). 아직이면 -1. 검증에서 끊김을 잰다.</summary>
    public float SwitchMilliseconds { get; private set; } = -1f;
    /// <summary>방 준비를 기다리며 제자리 돌진을 이어 간 시간(초).</summary>
    public float HoldSeconds { get; private set; }
    /// <summary>이번 이동에서 광차가 멈춘 자리(레일 위 바닥).</summary>
    public Vector2 StopPoint { get; private set; }
    public float TunnelCover { get; private set; }
    public CinemachineCamera RideCamera => rideCamera;
    public GameObject Rig => rig;
    public MineCartTransitCar Car => car;

    private MineCartStation station;
    private MineCartTransitCar car;
    private PlayerController player;
    private RaycastMotor2D motor;
    private Room room;
    private TrainingRoomHost host;
    private Coroutine rideRoutine, departRoutine;
    private IEnumerator<object> staging;
    private Rect previousArea, currentArea;
    private double sampleTime;
    private bool following, confined, parkPending;
    private float playerAboveFloor = .75f;
    private float direction = 1f;
    private float peakSpeed, urgency, arrivalProgress, jointDistance, scroll;
    private Vector2 roomOffset;
    private float roomLens;
    private Rect interior;
    private Vector3 cameraStart;
    private float cameraTakeover = 1f;

    private bool ownsUi, previousPause;
    private bool suppressOwned, previousSuppress;
    private readonly List<RoomBgmPlayer> mutedBgm = new List<RoomBgmPlayer>();
    private SoundHandle loop;
    private float motorPitch = 1f, motorVolume = 1f;
    private CinemachineImpulseManager.ImpulseEvent shake;

    private Mesh fillMesh, darkMesh, lineMesh;
    private MeshRenderer fillRenderer, darkRenderer, lineRenderer;
    private Transform tunnelVisuals;
    private MaterialPropertyBlock fillTint;
    private readonly List<Vector3> vertices = new List<Vector3>(1024);
    private readonly List<Color> colors = new List<Color>(1024);
    private readonly List<int> triangles = new List<int>(1536);
    // 바깥 채움의 정점 색(갱도 골조가 공용 목록을 다시 쓰므로 따로 둔다)과, 그중 도착 중에 걷는 벽 띠(카메라 상자 안·실내 밖)의 정점 범위.
    private readonly List<Color> fillColors = new List<Color>(64);
    private int bandStart, bandEnd;
    private static readonly int TintId = Shader.PropertyToID("_Color");
    private static readonly Color VoidColor = new Color(.003f, .003f, .003f, 1f);
    private static readonly Color LineTint = new Color(2.2f, 2.3f, 2.45f, 1f);

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() => Instance = null;

    /// <summary>Scene의 이동 장치. 없으면 구 로비 설정의 Prefab으로 Scene 루트에 하나 만든다. 설정이 없으면 null.</summary>
    public static MineCartTransitRide Ensure()
    {
        if (Instance != null) return Instance;
        var existing = FindAnyObjectByType<MineCartTransitRide>(FindObjectsInactive.Include);
        if (existing != null) { Instance = existing; return existing; }
        var settings = OldLobbySettingsSO.Load();
        if (settings == null || settings.transitRidePrefab == null) return null;
        var made = Instantiate(settings.transitRidePrefab);
        made.name = "MineCartTransitRide";
        Instance = made;
        return made;
    }

    private void Awake()
    {
        if (Instance == null || Instance == this) Instance = this;
        if (rig != null && rig.activeSelf) rig.SetActive(false);
        if (rideCamera != null) rideCamera.Priority = idlePriority;
        if (exteriorFill != null) exteriorFill.TryGetComponent(out fillRenderer);
    }

    private void OnDisable()
    {
        // 멈춘 코루틴의 finally는 돌지 않으므로 여기서 정리한다. 개체째 꺼지는 중에는 부모를 바꾸거나 자식을 끌 수 없으므로
        // 계층은 그대로 두고 다음에 켜질 때(LateUpdate) 정박시킨다.
        rideRoutine = null;
        departRoutine = null;
        bool hierarchy = gameObject.activeInHierarchy;
        if (IsRiding) Cleanup(hierarchy);
        else ParkRig(hierarchy);
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
        if (fillMesh != null) Destroy(fillMesh);
        if (darkMesh != null) Destroy(darkMesh);
        if (lineMesh != null) Destroy(lineMesh);
    }

    // ===================== 시작 =====================

    /// <summary>전환 효과(MineCartTransitSO)가 부른다. 시작했으면 true(아니면 전환 효과가 암전 전환으로 대신한다).</summary>
    public bool Begin(RoomTransitionContext context, Mode mode, MineCartStation fromStation)
    {
        if (IsRiding || !isActiveAndEnabled || context == null || context.request == null || context.request.targetRoom == null) return false;
        var who = GameManager.Instance != null ? GameManager.Instance.Player : null;
        if (who == null || who.Motor == null || rig == null || carHolder == null || rideCamera == null || cameraAnchor == null) return false;
        var target = context.request.targetRoom;
        var targetHost = target.GetComponent<TrainingRoomHost>();
        var dockStation = fromStation != null ? fromStation : OldLobbyRoom.Find()?.Station;
        if (dockStation == null || dockStation.Car == null || dockStation.Dock == null) return false;
        // 지난 이동의 빈 광차가 아직 떠나는 중이면 멈추고 정거장에 돌려 둔다(멈춘 코루틴의 finally는 돌지 않는다).
        if (departRoutine != null) { StopCoroutine(departRoutine); departRoutine = null; }
        ParkRig();
        // 출발은 정박한 광차에만 탄다(탑승 안내 MineCartStation.ShowFacilityHint와 같은 판정 — 어긋나면 MineCartTransitSO가 암전 전환으로 대신한다).
        // 귀환은 비어 있는(Away) 정거장에서도 광차를 가져가므로 이 조건을 보지 않는다.
        if (mode == Mode.Outbound && (targetHost == null || targetHost.entryPoint == null || !dockStation.IsDocked)) return false;

        CurrentMode = mode;
        station = dockStation;
        room = target;
        host = targetHost;
        player = who;
        motor = who.Motor;
        IsRiding = true;
        HasSwitchedRoom = WavesBegun = false;
        SwitchMilliseconds = -1f;
        HoldSeconds = 0f;
        CarSpeed = urgency = arrivalProgress = jointDistance = 0f;
        TunnelCover = 0f;
        rideRoutine = StartCoroutine(mode == Mode.Outbound ? OutboundRoutine(context) : ReturnRoutine(context));
        return true;
    }

    // ===================== 출발: 구 로비 → 훈련 방 =====================

    private IEnumerator OutboundRoutine(RoomTransitionContext context)
    {
        bool completed = false;
        try
        {
            CurrentPhase = Phase.Boarding;
            HoldPlayer();
            direction = 1f;
            var from = RoomManager.Instance != null ? RoomManager.Instance.CurrentRoom : null;
            Rect fromBox = CameraBox(from);
            // 장치를 정박대 자리로 먼저 옮긴 뒤 광차를 붙인다. DetachCar는 월드 위치를 유지하므로 순서가 바뀌면 광차가 장치 이동량만큼 한 번 더 밀린다
            // (2026-12-09 사용자 보고 '광차 이동이 지나치게 오래 걸리고 카메라가 이상한 곳을 비춤': 광차가 정박대 좌표의 두 배 자리에 붙어 Player가 그쪽으로 끌려가고,
            // 카메라는 구 로비 범위 모서리에 묶인 채 '구 로비가 화면을 벗어날 때까지' 반복이 약 26초 이어졌다).
            Vector2 dock = station.Dock.position;
            rig.transform.position = new Vector3(dock.x, dock.y, rig.transform.position.z);
            car = station.DetachCar(carHolder);
            car.transform.position = new Vector3(dock.x, dock.y, car.transform.position.z);

            // 구 로비가 화면을 완전히 벗어날 때까지 가속한다(카메라 왼쪽 끝이 방 오른쪽 끝을 넘을 만큼).
            float halfWidth = ViewHalfWidth();
            float clearance = Mathf.Max(8f, fromBox.xMax + halfWidth - lookAhead.x + 2f - dock.x);
            peakSpeed = Mathf.Max(cruiseSpeed, clearance * 2f / accelerationSeconds);
            float run = peakSpeed * accelerationSeconds * .5f;
            var outer = Rect.MinMaxRect(fromBox.xMin - 4f, fromBox.yMin - rideLens * 2f, Mathf.Max(fromBox.xMax, dock.x + run) + halfWidth * 2f + 8f, fromBox.yMax + rideLens * 2f);
            BuildFill(Subtract(Offset(outer, -(Vector2)rig.transform.position), Offset(fromBox, -(Vector2)rig.transform.position)));
            SetBounds(Union(fromBox, outer));
            rig.SetActive(true);
            CreateTunnelVisuals();
            SetExteriorOpacity(0f);
            SetRush(false, 0f);
            TakeoverCamera(from);

            // 1. 탑승: 구속 상자를 차체 안쪽 바닥으로 옮긴다(작은 포물선).
            BeginConfinement();
            for (var step = Haul(Feet(), car.Deck, boardTime, hopHeight); step.MoveNext();) yield return step.Current;
            following = true;
            PlaySound(hopSound, car.transform.position);

            // 2. 출발 준비: 전조등·경고등·경적·구동음·흔들림, 지금 방 BGM은 멀리 들리게. 전조등은 진행 방향(오른쪽 = 원점 +x 끝).
            car.SetLead(1f);
            car.SetPowered(true);
            car.SetBeacons(true);
            PlaySound(hornSound, car.transform.position);
            PlaySound(spinUpSound, car.transform.position);
            StartMotor(motorLoop, car.transform);
            StartShake(car.transform.position);
            var sound = SoundManager.Instance;
            if (sound != null && sound.CurrentBgmClip != null) sound.SetBGMDistance(sound.CurrentBgmClip, departBgmDistanceVolume, departBgmCutoff, departBgmRamp);
            for (float t = 0f; t < spinUpTime; t += Time.deltaTime) yield return null;

            // 3. 가속: 바퀴 불꽃, 방 바깥 어둠이 차오른다.
            CurrentPhase = Phase.Accelerating;
            float accelerationDistance = peakSpeed * accelerationSeconds;
            for (var step = Travel(accelerationSeconds, t => accelerationDistance * RampDistance(t), t =>
            {
                SetExteriorOpacity(Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.25f, .95f, t)));
                car.SetSparks(t < .35f ? Mathf.Lerp(.6f, .15f, t / .35f) : .1f);
            }); step.MoveNext();)
                yield return step.Current;

            // 보간된 출력 카메라로 확인한다. 화면 왼쪽에 구 로비가 남아 있으면 더 간다.
            yield return null;
            const float clearanceStep = .1f;
            var view = Camera.main;
            while (view != null && view.transform.position.x - view.orthographicSize * view.aspect < fromBox.xMax)
                for (var step = Travel(clearanceStep, t => peakSpeed * clearanceStep * t); step.MoveNext();)
                    yield return step.Current;

            // 4. 갱도 돌진: 화면을 어둠이 덮고 갱도 골조가 지나간다.
            CurrentPhase = Phase.Rush;
            car.SetBeacons(false);
            SetRush(true, 0f);
            float rampDistance = peakSpeed * rushRampSeconds;
            for (var step = Travel(rushRampSeconds, t => rampDistance * t, t => SetRush(true, Mathf.SmoothStep(0f, 1f, t))); step.MoveNext();)
                yield return step.Current;

            float cruiseDuration = Mathf.Max(0f, rushSeconds - 2f * rushRampSeconds);
            double cruiseStarted = Time.timeAsDouble;
            if (RoomManager.Instance.CurrentRoom != room)
            {
                // 갱도가 화면을 가리는 동안 좌표는 그대로 두고 갱도 골조·바퀴만 흘린다.
                CarSpeed = peakSpeed;
                staging = host.Stage(context.request.waveData);
                while (staging.MoveNext())
                {
                    Moved(peakSpeed * Time.deltaTime);
                    yield return staging.Current;
                }
                staging.Dispose();
                staging = null;
            }
            float stagedSeconds = (float)(Time.timeAsDouble - cruiseStarted);
            float remaining = Mathf.Max(0f, cruiseDuration - stagedSeconds);
            HoldSeconds = Mathf.Max(0f, stagedSeconds - cruiseDuration);
            SwitchToTraining(context, remaining + rushRampSeconds);
            if (remaining > 0f)
            {
                float distance = peakSpeed * remaining;
                for (var step = Travel(remaining, t => distance * t); step.MoveNext();) yield return step.Current;
            }
            if (host.IsLoading)
            {
                CurrentPhase = Phase.Holding;
                float warned = HoldSeconds;
                while (host.IsLoading)
                {
                    // 로딩을 기다리는 동안에도 최고 속도의 연출을 이어 간다(좌표는 그대로).
                    Moved(peakSpeed * Time.deltaTime);
                    HoldSeconds += Time.deltaTime;
                    if (HoldSeconds - warned >= 15f)
                    {
                        warned = HoldSeconds;
                        Debug.LogWarning($"[MineCartTransitRide] 입장 로딩 {HoldSeconds:0}초 경과(진행률 {host.LoadingProgress:P0}).", this);
                    }
                    yield return null;
                }
            }

            // 방이 완성된 뒤 갱도 어둠을 걷으며 최고 속도로 다가간다.
            CurrentPhase = Phase.Rush;
            for (var step = Travel(rushRampSeconds, t => rampDistance * t, t => SetRush(true, Mathf.SmoothStep(1f, 0f, t))); step.MoveNext();)
                yield return step.Current;
            SetRush(false, 0f);

            // 5. 도착: 최고 속도에서 감속해 시작 지점 왼쪽에 정지(제동 불꽃·제동음).
            yield return Arrive(arrivalSeconds, true);

            // 6. 하차 → 해제 → Wave 시작 → 빈 광차가 떠난다.
            yield return Alight(new Vector2(host.entryPoint.position.x, StopPoint.y));
            Release(true);
            completed = true;
            departRoutine = StartCoroutine(DepartRoutine(-1f));
        }
        finally
        {
            rideRoutine = null;
            if (!completed) Cleanup();
        }
    }

    // 갱도가 화면을 가리는 동안 훈련 방으로 바꾸고, 시작 지점 왼쪽 어둠 속(남은 돌진 + 감속 거리)으로 옮긴다.
    private void SwitchToTraining(RoomTransitionContext context, float remainingRush)
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        previousSuppress = room.SuppressAutomaticWaves;
        room.SuppressAutomaticWaves = true;
        host.PrepareArrivalOnLoad = true;
        suppressOwned = true;
        MuteRoomBgm(room.ContentRoot);
        var manager = RoomManager.Instance;
        var sound = SoundManager.Instance;
        AudioClip departClip = sound != null ? sound.CurrentBgmClip : null;
        // 방 전환이 Player를 입장 지점으로 순간이동시키므로 그 전 자리를 기준으로 옮긴다(구속 영역은 아직 갱도에 있다).
        Vector3 playerBefore = player.transform.position;
        manager.OnRoomChanged += HandleSwitched;
        try { context.SwitchRoom(); }
        finally { manager.OnRoomChanged -= HandleSwitched; }
        HasSwitchedRoom = manager.CurrentRoom == room;
        TrainingRoomLoadingPanel.Dismiss(host);
        if (!HasSwitchedRoom) throw new InvalidOperationException("방 전환 뒤 지금 방이 목적지가 아닙니다.");
        if (host.Content != null && host.Content.TryGetComponent(out WaveCellTerrain terrain)) terrain.ResetForArrival();

        interior = TrainingInterior();
        ReadRoomFraming();
        Vector2 entry = host.entryPoint.position;
        // 입장 지점은 Player 몸 기준이다. 광차 바퀴는 그 발밑 바닥에 선다(도착 직전에 실제 바닥으로 다시 맞춘다).
        float floorY = entry.y - playerAboveFloor;
        StopPoint = new Vector2(entry.x - alightDistance, floorY);
        float approach = peakSpeed * (remainingRush + arrivalSeconds * .5f);
        Relocate(new Vector2(StopPoint.x - approach, floorY), playerBefore);
        BuildRoomFill(StopPoint.x - approach);
        if (departClip != null && sound != null) sound.FadeOutBGM(departClip, departBgmFadeOut);
        SwitchMilliseconds = (float)watch.Elapsed.TotalMilliseconds;
    }

    private void HandleSwitched(RoomType _) => MuteRoomBgm(room != null ? room.ContentRoot : null);

    // ===================== 귀환: 훈련 방 → 구 로비 =====================

    private IEnumerator ReturnRoutine(RoomTransitionContext context)
    {
        bool completed = false;
        try
        {
            CurrentPhase = Phase.Boarding;
            HoldPlayer();
            direction = -1f;
            peakSpeed = cruiseSpeed;
            yield return CombatSecretShaft.Fade(1f, returnFadeOut);

            // 화면이 어두운 동안 구 로비로 바꾸고 광차를 오른쪽 갱도 어둠 속에 놓는다. 훈련 방 BGM은 줄여 멈추고, 구 로비 BGM은 내린 뒤에 시작한다.
            MuteRoomBgm(room.ContentRoot);
            var sound = SoundManager.Instance;
            AudioClip departClip = sound != null ? sound.CurrentBgmClip : null;
            var manager = RoomManager.Instance;
            manager.OnRoomChanged += HandleSwitched;
            try { context.SwitchRoom(); }
            finally { manager.OnRoomChanged -= HandleSwitched; }
            HasSwitchedRoom = manager.CurrentRoom == room;
            if (!HasSwitchedRoom) throw new InvalidOperationException("방 전환 뒤 지금 방이 구 로비가 아닙니다.");
            if (departClip != null && sound != null) sound.FadeOutBGM(departClip, departBgmFadeOut);
            interior = CameraBox(room);
            ReadRoomFraming();

            car = station.DetachCar(carHolder);
            Vector2 dock = station.Dock.position;
            StopPoint = dock;
            float approach = peakSpeed * returnArrivalSeconds * .5f;
            var start = new Vector2(dock.x + approach, dock.y);
            rig.SetActive(true);
            CreateTunnelVisuals();
            SetRush(false, 0f);
            BeginConfinement();
            Relocate(start, player.transform.position);
            BuildRoomFill(start.x);
            SetExteriorOpacity(1f);
            TakeoverCamera(null);
            following = true;
            car.SetLead(-1f);   // 왼쪽(정박대 쪽)으로 달리므로 광석차 끝 전조등
            car.SetPowered(true);
            car.SetBeacons(true);
            StartMotor(motorLoop, car.transform);
            StartShake(car.transform.position);

            UIManager.Instance?.StartScreenFade(0f, returnFadeIn);
            yield return Arrive(returnArrivalSeconds, false);
            yield return Alight(station.AlightStand.position);
            Release(false);
            completed = true;
            // 하차 순간까지는 정박대에 서 있다가 빈 광차는 다시 오른쪽 갱도로 떠난다(D48 — 끝나면 ParkRig → ReceiveCar → Away).
            departRoutine = StartCoroutine(DepartRoutine(1f));
        }
        finally
        {
            rideRoutine = null;
            if (!completed) Cleanup();
        }
    }

    // ===================== 함께 쓰는 단계 =====================

    // 최고 속도에서 감속해 StopPoint에 선다. 방 카메라 상자 밖(방 카메라도 비추지 않는 곳)은 하차할 때까지 계속 덮고,
    // 상자 안의 실내 밖 띠(벽)만 앞쪽 일부가 이미 드러나도록 접근 초반부터 걷는다(2026-12-09 사용자 보고 '카메라가 이상한 곳을 비춤':
    // 예전엔 채움 전체를 일찍 걷어 화면의 최대 92%가 방 범위 밖 — 훈련 방 기본 배경 장치 — 을 반투명하게 비췄다).
    private IEnumerator Arrive(float seconds, bool refineFloor)
    {
        CurrentPhase = Phase.Arriving;
        if (refineFloor) StopPoint = new Vector2(StopPoint.x, ResolveFloorY(StopPoint));
        float brakeDistance = peakSpeed * seconds;
        float startX = currentArea.center.x;
        float correction = direction * (StopPoint.x - startX) - brakeDistance * .5f;
        float floorShift = StopPoint.y + car.DeckHeight - currentArea.yMin;
        bool braking = false;
        SetExteriorOpacity(1f);
        for (var step = Travel(seconds, t => brakeDistance * (t - RampDistance(t)) + correction * SmoothArrival(t), t =>
        {
            arrivalProgress = t;
            SetBandOpacity(Mathf.SmoothStep(1f, 0f, Mathf.InverseLerp(.1f, .62f, t)));
            if (!braking && t > .45f) { braking = true; PlaySound(brakeSound, car.transform.position); }
            car.SetSparks(t > .45f ? Mathf.Lerp(.35f, 1f, Mathf.InverseLerp(.45f, .95f, t)) : 0f);
        }, floorShift); step.MoveNext();)
            yield return step.Current;

        CurrentPhase = Phase.Landing;
        CarSpeed = 0f;
        car.SetSparks(0f);
        car.SetBeacons(false);
        StopMotor();
        EndShake();
        if (stopFeedback != null && FeedbackPlayer.Instance != null) FeedbackPlayer.Instance.Play(stopFeedback, car.transform.position);
        for (float t = 0f; t < landingSettle; t += Time.deltaTime) yield return null;
    }

    // 정지한 광차에서 바깥으로 뛰어내린다(구속 상자를 포물선으로 옮김). 광차는 그 자리에 남는다.
    private IEnumerator Alight(Vector2 standFeet)
    {
        CurrentPhase = Phase.Alighting;
        following = false;
        PlaySound(hopSound, car.transform.position);
        float floor = ResolveFloorY(standFeet);
        for (var step = Haul(Feet(), new Vector2(standFeet.x, floor), alightTime, hopHeight); step.MoveNext();) yield return step.Current;
    }

    // 하차 뒤: 구속 해제 → 방 카메라로 넘김 → HUD·일시정지·BGM 복원 → Wave 자동 시작 막기 복원 → (출발이면) Wave 시작.
    private void Release(bool beginWaves)
    {
        CurrentPhase = Phase.Releasing;
        ReleaseConfinement();
        following = false;
        if (room.VirtualCamera != null) room.VirtualCamera.PreviousStateIsValid = false;
        rideCamera.Priority = idlePriority;
        SetExteriorOpacity(0f);
        RestoreUi();
        RestoreBgm();
        RestoreSuppress();
        if (beginWaves && room.WaveManager != null && RoomManager.Instance != null && RoomManager.Instance.CurrentRoom == room)
        {
            room.WaveManager.BeginWaves();
            WavesBegun = true;
        }
        IsRiding = false;
        if (station != null) station.ClearCall();
    }

    // 승객이 내리면 빈 광차는 dir 쪽 갱도로 떠나(−1 = 훈련 방 왼쪽 갱도, +1 = 구 로비 오른쪽 갱도 — 귀환 뒤 D48) 화면 밖에서 구 로비 정거장에 돌아간다(ReceiveCar).
    // 광차 외형은 충돌체가 없는 표시 전용 개체라 Transform으로 옮긴다(물리 판정 없음). 오른쪽 화면 밖 판정의 반 차체는 외형 값 car.HalfLength(X6).
    private IEnumerator DepartRoutine(float dir)
    {
        try
        {
            CurrentPhase = Phase.Departing;
            float sign = dir < 0f ? -1f : 1f;
            if (car != null) car.SetLead(sign);   // 진행 방향 전조등
            for (float t = 0f; t < departDelay; t += Time.deltaTime) yield return null;
            if (car == null || car.transform.parent != carHolder) yield break;
            car.SetBeacons(true);
            StartMotor(motorLoop, car.transform);
            float speed = 0f, started = Time.time;
            var view = Camera.main;
            while (true)
            {
                if (car == null || car.transform.parent != carHolder) yield break;
                float dt = Time.deltaTime;
                speed = Mathf.Min(departSpeed, speed + departAcceleration * dt);
                float step = speed * dt * sign;
                car.transform.position += Vector3.right * step;
                car.AddTravel(step);
                CarSpeed = speed;
                float x = car.transform.position.x;
                bool outOfView = view == null || (sign < 0f ? x + 3f < ViewRect(view).xMin : x - car.HalfLength - .5f > ViewRect(view).xMax);
                if (outOfView && Time.time - started > blendOutWait) break;
                if (Time.time - started > 12f) break;
                yield return null;
            }
        }
        finally
        {
            departRoutine = null;
            ParkRig();
        }
    }

    /// <summary>
    /// 빈 광차가 떠나는 중이면(출발 연출 DepartRoutine) 멈추고 곧바로 정거장에 돌려 둔다 — 호출 도착 직전에 정거장·감독이 부른다
    /// (도착 실행자와 출발 연출이 같은 광차를 함께 움직이지 않게. 멈춘 코루틴의 finally는 돌지 않으므로 ParkRig를 직접 부른다). 탑승 이동 중이거나 떠나는 광차가 없으면 아무것도 하지 않는다.
    /// </summary>
    internal void SettleDeparture()
    {
        if (IsRiding) return;
        if (departRoutine != null) { StopCoroutine(departRoutine); departRoutine = null; }
        if (parkPending || (car != null && carHolder != null && car.transform.parent == carHolder)) ParkRig();
    }

    // 장치를 끄고 광차를 구 로비 정거장에 돌려 둔다(ReceiveCar가 호출 상태로 정박대·대기 자리를 정한다). 여러 번 불러도 같다. hierarchy가 거짓이면(개체째 꺼지는 중) 계층은 다음 LateUpdate로 미룬다.
    private void ParkRig(bool hierarchy = true)
    {
        StopMotor();
        EndShake();
        following = false;
        CarSpeed = 0f;
        if (rideCamera != null) rideCamera.Priority = idlePriority;
        SetRush(false, 0f);
        SetExteriorOpacity(0f);
        if (!IsRiding) CurrentPhase = Phase.Idle;
        if (!hierarchy) { parkPending = true; return; }
        parkPending = false;
        if (car != null && carHolder != null && car.transform.parent == carHolder && station != null) station.ReceiveCar();
        car = null;
        if (rig != null && rig.activeSelf) rig.SetActive(false);
    }

    // 끝까지 가지 못했을 때(예외·비활성화) 맡은 것을 모두 되돌린다. 여러 번 불러도 같다.
    private void Cleanup(bool hierarchy = true)
    {
        if (!IsRiding) return;
        try
        {
            staging?.Dispose();
            staging = null;
            ReleaseConfinement();
            following = false;
            UIManager.Instance?.StartScreenFade(0f, .3f);
            bool afterSwitch = HasSwitchedRoom && !WavesBegun && room != null && host != null && CurrentMode == Mode.Outbound;
            // 전환이 중단되어 방 바깥이나 지형에 남은 Player를 시작점으로 돌려 둔다.
            if (afterSwitch && player != null && host.entryPoint != null) player.ResetPlayerPosition(host.entryPoint.position);
            else if (CurrentMode == Mode.Return && HasSwitchedRoom && player != null && station != null) player.ResetPlayerPosition(station.AlightStand.position);
            RestoreBgm();
            RestoreSuppress();
            if (afterSwitch && room.isActiveAndEnabled && RoomManager.Instance != null && RoomManager.Instance.CurrentRoom == room)
                room.StartCoroutine(BeginWavesWhenLoaded(room, host));
            RestoreUi();
            if (HasSwitchedRoom && station != null) station.ClearCall();
        }
        finally
        {
            IsRiding = false;
            ParkRig(hierarchy);
        }
    }

    private static IEnumerator BeginWavesWhenLoaded(Room target, TrainingRoomHost targetHost)
    {
        var content = target.ContentRoot;
        while (targetHost != null && targetHost.IsLoading) yield return null;
        if (target != null && content == target.ContentRoot && RoomManager.Instance != null && RoomManager.Instance.CurrentRoom == target
            && !target.SuppressAutomaticWaves && target.WaveManager != null)
            target.WaveManager.BeginWaves();
    }

    // ===================== Player 구속·이동(위치를 직접 바꾸지 않고 구속 영역만 옮긴다) =====================

    private void HoldPlayer()
    {
        var ui = UIManager.Instance;
        if (ui != null && !ownsUi)
        {
            previousPause = ui.PauseInputBlocked;
            ui.PauseInputBlocked = true;
            ui.HUDVisible(false);
            ownsUi = true;
        }
        if (player.AbilityManager != null) player.AbilityManager.InterruptAllAbilities();
        player.Velocity = Vector2.zero;
        player.externalForce = Vector2.zero;
    }

    private void BeginConfinement()
    {
        motor.ConfineAroundBody(sideMargin, topMargin);
        confined = true;
        ResetSamples(motor.Confinement);
        playerAboveFloor = player.transform.position.y - currentArea.yMin;
    }

    private void ReleaseConfinement()
    {
        if (confined && player != null && motor != null)
        {
            motor.ClearConfinement();
            player.externalForce = Vector2.zero;
            player.Velocity = Vector2.zero;
        }
        confined = false;
    }

    private Vector2 Feet() => new Vector2(currentArea.center.x, currentArea.yMin);

    // 광차 바닥(레일 위)을 floor에 두도록 장치·Player·카메라를 함께 옮긴다(방을 옮길 때만). playerBefore는 지금 구속 영역(Feet)과 같은 때의 Player 자리.
    private void Relocate(Vector2 floor, Vector3 playerBefore)
    {
        var view = Camera.main;
        Vector3 cameraBefore = view != null ? view.transform.position : Vector3.zero;
        Vector2 deck = floor + Vector2.up * car.DeckHeight;
        Vector3 delta = (Vector3)(deck - Feet());
        rig.transform.position += delta;
        player.ResetPlayerPosition(playerBefore + delta);
        ResetSamples(motor.Confinement);
        PlaceCar(Feet());
        UpdateAnchor();
        CinemachineCore.OnTargetObjectWarped(cameraAnchor, delta);
        rideCamera.PreviousStateIsValid = false;
        if (view != null) view.transform.position = cameraBefore + delta;
        cameraTakeover = 1f;
    }

    // 각 구간의 속도 곡선을 적분한 위치를 물리 틱에 적용한다(진행 방향 direction). floorShift는 같은 시간 동안 함께 흡수할 높이 차이.
    private IEnumerator Travel(float duration, Func<float, float> distance, Action<float> present = null, float floorShift = 0f)
    {
        float fromX = currentArea.center.x, fromY = currentArea.yMin;
        var tick = new WaitForFixedUpdate();
        int count = Mathf.Max(1, Mathf.RoundToInt(duration / Time.fixedDeltaTime));
        for (int index = 1; index <= count; index++)
        {
            RequireConfinement();
            float progress = (float)index / count;
            float dx = fromX + direction * distance(progress) - currentArea.center.x;
            float dy = floorShift != 0f ? fromY + floorShift * SmoothArrival(progress) - currentArea.yMin : 0f;
            CarSpeed = Mathf.Abs(dx) / Time.fixedDeltaTime;
            motor.ShiftConfinement(new Vector2(dx, dy));
            present?.Invoke(progress);
            Moved(dx);
            yield return tick;
            Sample();
        }
    }

    // 구속 영역의 바닥 가운데를 from에서 to로 옮긴다(처음과 끝이 느림, hop만큼 포물선).
    private IEnumerator Haul(Vector2 from, Vector2 to, float duration, float hop)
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
            float s = t * t * (3f - 2f * t);
            Vector2 point = Vector2.Lerp(from, to, s) + Vector2.up * (hop * 4f * s * (1f - s));
            Vector2 delta = point - Feet();
            if (t >= 1f && delta.sqrMagnitude < 1e-8f) { CarSpeed = 0f; break; }
            motor.ShiftConfinement(delta);
        }
    }

    private void RequireConfinement()
    {
        if (!motor.IsConfined) throw new InvalidOperationException("이동 중에 이동 구속이 풀렸습니다.");
    }

    private void Moved(float dx)
    {
        if (car != null && dx != 0f) car.AddTravel(dx);
        scroll += Mathf.Abs(dx);
        jointDistance += Mathf.Abs(dx);
        float spacing = Mathf.Lerp(railJoint, railJoint * .5f, urgency);
        if (jointDistance >= spacing)
        {
            jointDistance %= spacing;
            if (car != null) PlaySound(railTick, car.transform.position);
        }
    }

    // 직전 물리 틱의 Move가 반영된 구속 영역을 표본으로 남긴다(FixedMotionBody와 같은 시각 기준).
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

    // 지금 방의 바닥(질의는 모터의 기존 함수). 바닥이 없거나 몸이 끼면 받은 높이를 그대로 쓴다.
    private float ResolveFloorY(Vector2 feet)
    {
        if (motor == null) return feet.y;
        var floor = motor.RaycastFloorBelow(feet, 1.2f, 3f);
        if (floor.collider == null || floor.distance <= .02f) return feet.y;
        return floor.point.y + .012f;
    }

    // ===================== 표시(LateUpdate 98: Brain 갱신(99) 직전) =====================

    private void LateUpdate()
    {
        if (parkPending && !IsRiding) ParkRig();
        if (rig == null || !rig.activeSelf) return;
        if (following && car != null)
        {
            float alpha = Mathf.Clamp01((float)((Time.timeAsDouble - sampleTime) / Mathf.Max(.0001f, Time.fixedDeltaTime)));
            var r = new Rect(Vector2.Lerp(previousArea.position, currentArea.position, alpha), Vector2.Lerp(previousArea.size, currentArea.size, alpha));
            PlaceCar(new Vector2(r.center.x, r.yMin));
        }
        if (IsRiding) UpdateAnchor();
        UpdateTunnelVisuals();
    }

    private void PlaceCar(Vector2 deck)
    {
        if (car == null || car.transform.parent != carHolder) return;
        var t = car.transform;
        t.position = new Vector3(deck.x, deck.y - car.DeckHeight, t.position.z);
    }

    private void TakeoverCamera(Room from)
    {
        var source = from != null && from.VirtualCamera != null ? from.VirtualCamera : room != null ? room.VirtualCamera : null;
        if (source != null)
        {
            var lens = source.Lens;
            lens.OrthographicSize = rideLens;
            rideCamera.Lens = lens;
        }
        else rideCamera.Lens.OrthographicSize = rideLens;
        var view = Camera.main;
        cameraStart = view != null ? view.transform.position : cameraAnchor.position;
        cameraTakeover = from != null ? 0f : 1f;
        UpdateAnchor();
        rideCamera.PreviousStateIsValid = false;
        rideCamera.Priority = ridePriority;
    }

    // 진행 방향 앞을 비추고, 정지 지점에 가까워지면 방 카메라 화면으로 맞춘다. 출발 직후에는 방 카메라 자리에서 서서히 넘겨받는다.
    private void UpdateAnchor()
    {
        if (cameraAnchor == null) return;
        Vector2 deck = car != null ? car.Deck : (Vector2)cameraAnchor.position;
        Vector2 anchor = deck + new Vector2(direction * lookAhead.x, lookAhead.y);
        if (cameraTakeover < 1f)
        {
            cameraTakeover = Mathf.Min(1f, cameraTakeover + Time.deltaTime / Mathf.Max(.05f, boardTime + spinUpTime));
            anchor = Vector2.Lerp(cameraStart, anchor, SmoothArrival(cameraTakeover));
        }
        if (HasSwitchedRoom && CurrentPhase >= Phase.Arriving && CurrentPhase != Phase.Holding)
        {
            float distanceProgress = Mathf.InverseLerp(framingStart, 0f, Mathf.Abs(StopPoint.x - deck.x));
            float timeProgress = Mathf.InverseLerp(.3f, 1f, arrivalProgress);
            float progress = CurrentPhase >= Phase.Landing ? 1f : SmoothArrival(Mathf.Min(distanceProgress, timeProgress));
            float lens = Mathf.Lerp(rideLens, roomLens, progress);
            rideCamera.Lens.OrthographicSize = lens;
            Vector2 view = RoomClamped(Feet() + Vector2.up * playerAboveFloor + roomOffset, lens);
            anchor = Vector2.Lerp(anchor, view, progress);
        }
        cameraAnchor.position = new Vector3(anchor.x, anchor.y, cameraAnchor.position.z);
    }

    private void ReadRoomFraming()
    {
        var follow = room.VirtualCamera != null ? room.VirtualCamera.GetComponent<CinemachineFollow>() : null;
        roomOffset = follow != null ? (Vector2)follow.FollowOffset : Vector2.zero;
        roomLens = room.VirtualCamera != null ? room.VirtualCamera.Lens.OrthographicSize : rideLens;
    }

    // 방 카메라 범위(방 카메라의 Confiner 상자)에 렌즈·화면비로 가둔 중심.
    private Vector2 RoomClamped(Vector2 point, float lens)
    {
        var area = CameraBox(room);
        var view = Camera.main;
        float halfHeight = lens, halfWidth = lens * (view != null ? view.aspect : 16f / 9f);
        float x = area.width > halfWidth * 2f ? Mathf.Clamp(point.x, area.xMin + halfWidth, area.xMax - halfWidth) : area.center.x;
        float y = area.height > halfHeight * 2f ? Mathf.Clamp(point.y, area.yMin + halfHeight, area.yMax - halfHeight) : area.center.y;
        return new Vector2(x, y);
    }

    private Rect CameraBox(Room target)
    {
        var confiner = target != null && target.VirtualCamera != null ? target.VirtualCamera.GetComponent<CinemachineConfiner2D>() : null;
        if (confiner != null && confiner.BoundingShape2D is BoxCollider2D box) return WorldRect(box);
        Vector2 at = target != null ? (Vector2)target.transform.position : Vector2.zero;
        return new Rect(at - new Vector2(20f, 10f), new Vector2(40f, 20f));
    }

    private Rect TrainingInterior()
    {
        var data = host.PlayData;
        var local = data != null ? WaveRoomState.LayoutAt(data, 0).bounds : new Rect(-4f, -3f, 26f, 17f);
        Vector2 a = host.transform.TransformPoint(local.min), b = host.transform.TransformPoint(local.max);
        return Rect.MinMaxRect(Mathf.Min(a.x, b.x), Mathf.Min(a.y, b.y), Mathf.Max(a.x, b.x), Mathf.Max(a.y, b.y));
    }

    // Collider.bounds는 물리 동기화보다 늦을 수 있어 Transform·offset·size로 계산한다(회전 없는 상자).
    private static Rect WorldRect(BoxCollider2D box)
    {
        var t = box.transform;
        Vector2 center = t.TransformPoint(box.offset);
        Vector2 size = Vector2.Scale(box.size, new Vector2(Mathf.Abs(t.lossyScale.x), Mathf.Abs(t.lossyScale.y)));
        return new Rect(center - size * .5f, size);
    }

    private static Rect ViewRect(Camera view)
    {
        float halfHeight = view.orthographicSize, halfWidth = halfHeight * view.aspect;
        Vector2 center = view.transform.position;
        return Rect.MinMaxRect(center.x - halfWidth, center.y - halfHeight, center.x + halfWidth, center.y + halfHeight);
    }

    private float ViewHalfWidth()
    {
        var view = Camera.main;
        return rideLens * (view != null ? view.aspect : 16f / 9f);
    }

    private void SetBounds(Rect world)
    {
        if (rideBounds == null) return;
        var t = rideBounds.transform;
        t.position = new Vector3(world.center.x, world.center.y, t.position.z);
        t.rotation = Quaternion.identity;
        rideBounds.offset = Vector2.zero;
        var scale = t.lossyScale;
        rideBounds.size = new Vector2(world.width / Mathf.Max(.0001f, Mathf.Abs(scale.x)), world.height / Mathf.Max(.0001f, Mathf.Abs(scale.y)));
        var confiner = rideCamera != null ? rideCamera.GetComponent<CinemachineConfiner2D>() : null;
        if (confiner != null) confiner.InvalidateBoundingShapeCache();
    }

    // 도착 방(훈련 방 또는 구 로비) 바깥을 덮는 채움과 카메라 범위. fromX는 광차가 나타나는 가장 먼 자리.
    private void BuildRoomFill(float fromX)
    {
        var box = CameraBox(room);
        float halfWidth = ViewHalfWidth();
        float margin = Mathf.Max(8f, rideLens * 2f);
        var outer = Rect.MinMaxRect(Mathf.Min(box.xMin, fromX - halfWidth - 6f), Mathf.Min(box.yMin, StopPoint.y - margin), Mathf.Max(box.xMax, fromX + halfWidth + 6f), Mathf.Max(box.yMax, StopPoint.y + margin));
        var hole = Rect.MinMaxRect(Mathf.Max(interior.xMin, box.xMin), Mathf.Max(interior.yMin, box.yMin), Mathf.Min(interior.xMax, box.xMax), Mathf.Min(interior.yMax, box.yMax));
        if (hole.width <= 0f || hole.height <= 0f) hole = box;
        Vector2 origin = rig.transform.position;
        // 상자 밖은 도착 내내 덮고, 상자 안·실내 밖 띠(벽)는 도착 중에 걷는다(SetBandOpacity).
        BuildFill(Subtract(Offset(outer, -origin), Offset(box, -origin)), Subtract(Offset(box, -origin), Offset(hole, -origin)));
        SetBounds(Union(box, outer));
    }

    // ===================== 바깥 채움·갱도 =====================

    private void SetExteriorOpacity(float opacity)
    {
        if (fillRenderer == null) return;
        fillTint ??= new MaterialPropertyBlock();
        fillTint.SetColor(TintId, new Color(1f, 1f, 1f, opacity));
        fillRenderer.SetPropertyBlock(fillTint);
        fillRenderer.enabled = opacity > 0f;
    }

    // band는 같은 채움 안에서 따로 걷을 수 있는 띠(정점 알파로 조절 — SetBandOpacity).
    private void BuildFill(Rect[] rects, Rect[] band = null)
    {
        if (exteriorFill == null) return;
        if (fillMesh == null)
        {
            fillMesh = new Mesh { name = "MineCartExteriorFill" };
            fillMesh.MarkDynamic();
        }
        if (exteriorFill.sharedMesh != fillMesh) exteriorFill.sharedMesh = fillMesh;
        vertices.Clear(); colors.Clear(); triangles.Clear();
        foreach (var r in rects) AddQuad(r.xMin, r.yMin, r.xMax, r.yMax, VoidColor);
        bandStart = vertices.Count;
        if (band != null) foreach (var r in band) AddQuad(r.xMin, r.yMin, r.xMax, r.yMax, VoidColor);
        bandEnd = vertices.Count;
        fillColors.Clear();
        fillColors.AddRange(colors);
        fillMesh.Clear();
        fillMesh.SetVertices(vertices);
        fillMesh.SetColors(fillColors);
        fillMesh.SetTriangles(triangles, 0);
        fillMesh.RecalculateBounds();
    }

    private void SetBandOpacity(float opacity)
    {
        if (fillMesh == null || bandEnd <= bandStart || bandEnd > fillColors.Count) return;
        var color = new Color(VoidColor.r, VoidColor.g, VoidColor.b, opacity);
        for (int i = bandStart; i < bandEnd; i++) fillColors[i] = color;
        fillMesh.SetColors(fillColors);
    }

    private static Rect[] Subtract(Rect outer, Rect hole)
    {
        var inner = Rect.MinMaxRect(Mathf.Max(outer.xMin, hole.xMin), Mathf.Max(outer.yMin, hole.yMin), Mathf.Min(outer.xMax, hole.xMax), Mathf.Min(outer.yMax, hole.yMax));
        if (inner.width <= 0f || inner.height <= 0f) return new[] { outer };
        return new[]
        {
            Rect.MinMaxRect(outer.xMin, outer.yMin, inner.xMin, outer.yMax),
            Rect.MinMaxRect(inner.xMax, outer.yMin, outer.xMax, outer.yMax),
            Rect.MinMaxRect(inner.xMin, outer.yMin, inner.xMax, inner.yMin),
            Rect.MinMaxRect(inner.xMin, inner.yMax, inner.xMax, outer.yMax),
        };
    }

    private static Rect Offset(Rect r, Vector2 by) => new Rect(r.position + by, r.size);
    private static Rect Union(Rect a, Rect b) => Rect.MinMaxRect(Mathf.Min(a.xMin, b.xMin), Mathf.Min(a.yMin, b.yMin), Mathf.Max(a.xMax, b.xMax), Mathf.Max(a.yMax, b.yMax));

    // Default 층의 방 위에 어둠과 갱도 골조를 얹는다. Player 층의 광차와 Player는 계속 보인다.
    private void CreateTunnelVisuals()
    {
        if (tunnelVisuals != null || fillRenderer == null) return;
        var root = new GameObject("TunnelVisuals");
        tunnelVisuals = root.transform;
        tunnelVisuals.SetParent(rig.transform, false);
        fillRenderer.sortingOrder = 31997;

        darkMesh = new Mesh { name = "MineCartTunnelDarkness" };
        darkMesh.vertices = new[] { new Vector3(-1f, -1f), new Vector3(-1f, 1f), new Vector3(1f, 1f), new Vector3(1f, -1f) };
        darkMesh.colors = new[] { Color.white, Color.white, Color.white, Color.white };
        darkMesh.triangles = new[] { 0, 1, 2, 0, 2, 3 };
        darkMesh.RecalculateBounds();
        darkRenderer = AddTunnelRenderer("Darkness", darkMesh, fillRenderer.sharedMaterial, 31998);
        var dark = new MaterialPropertyBlock();
        dark.SetColor(TintId, VoidColor);
        darkRenderer.SetPropertyBlock(dark);

        lineMesh = new Mesh { name = "MineCartTunnelLines" };
        lineMesh.MarkDynamic();
        lineRenderer = AddTunnelRenderer("TunnelLines", lineMesh, tunnelLineMaterial != null ? tunnelLineMaterial : fillRenderer.sharedMaterial, 31999);
        var lines = new MaterialPropertyBlock();
        lines.SetColor(TintId, LineTint);
        lineRenderer.SetPropertyBlock(lines);
    }

    private MeshRenderer AddTunnelRenderer(string name, Mesh mesh, Material material, int order)
    {
        var node = new GameObject(name);
        node.transform.SetParent(tunnelVisuals, false);
        node.AddComponent<MeshFilter>().sharedMesh = mesh;
        var renderer = node.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = material;
        renderer.sortingLayerID = fillRenderer.sortingLayerID;
        renderer.sortingOrder = order;
        renderer.enabled = false;
        return renderer;
    }

    private void SetRush(bool covered, float strength)
    {
        TunnelCover = covered ? 1f : 0f;
        urgency = strength;
        if (darkRenderer != null)
        {
            darkRenderer.enabled = covered;
            lineRenderer.enabled = strength > 0f;
        }
        var audio = loop?.GetSource();
        if (audio != null)
        {
            audio.pitch = motorPitch * Mathf.Lerp(1f, 1.5f, strength);
            audio.volume = Mathf.Clamp01(motorVolume * Mathf.Lerp(1f, 1.35f, strength));
        }
    }

    // 지나가는 갱도: 레일 두 줄·침목, 일정 간격의 갱도 골조(속이 빈 사각 틀)와 붉은 표지등, 빠른 잔상. 광차 바닥 높이를 기준으로 그린다.
    private void UpdateTunnelVisuals()
    {
        if (tunnelVisuals == null || darkRenderer == null || (!darkRenderer.enabled && !lineRenderer.enabled)) return;
        var view = Camera.main;
        float height = Mathf.Max(rideLens, view != null ? view.orthographicSize : rideLens);
        float width = height * (view != null ? view.aspect : 16f / 9f);
        tunnelVisuals.position = new Vector3(cameraAnchor.position.x, cameraAnchor.position.y, tunnelVisuals.position.z);
        darkRenderer.transform.localScale = new Vector3(width + 5f, height + 5f, 1f);
        if (!lineRenderer.enabled) return;

        vertices.Clear(); colors.Clear(); triangles.Clear();
        float rail = (car != null ? car.transform.position.y : cameraAnchor.position.y - lookAhead.y) - tunnelVisuals.position.y;
        float left = -width - 3f, right = width + 3f;
        float light = urgency;
        // 레일 두 줄(가까운 쪽이 더 밝다)과 침목.
        AddQuad(left, rail - .05f, right, rail, new Color(.55f, .58f, .62f, .62f * light));
        AddQuad(left, rail - .2f, right, rail - .17f, new Color(.4f, .42f, .45f, .35f * light));
        const float tieSpacing = 1.2f;
        float tieShift = Mathf.Repeat(scroll * direction, tieSpacing);
        for (float x = left - tieShift; x < right; x += tieSpacing)
            AddQuad(x, rail - .36f, x + .16f, rail - .06f, new Color(.32f, .33f, .35f, .4f * light));

        // 갱도 골조: 바닥에서 천장까지 속이 빈 틀. 몇 개마다 붉은 표지등.
        const float ribSpacing = 9f;
        float ribShift = Mathf.Repeat(scroll * direction, ribSpacing);
        float floor = rail - .45f, ceiling = rail + 6.2f;
        int index = 0;
        for (float x = left - ribShift; x < right + ribSpacing; x += ribSpacing, index++)
        {
            Color frame = new Color(.85f, .9f, 1f, .5f * light);
            AddQuad(x - .06f, floor, x, ceiling, frame);
            AddQuad(x + 1.1f, floor, x + 1.16f, ceiling, frame);
            AddQuad(x - .06f, ceiling - .06f, x + 1.16f, ceiling, frame);
            AddQuad(x - .5f, ceiling, x + 1.6f, ceiling + .05f, new Color(.6f, .64f, .7f, .3f * light));
            int global = Mathf.FloorToInt((scroll * direction - ribShift) / ribSpacing) + index;
            if ((global & 3) == 0)
                AddQuad(x + .43f, ceiling - .62f, x + .67f, ceiling - .38f, new Color(1f, .1f, .07f, .9f * light));
        }

        // 빠른 잔상(진행 반대쪽으로 흐른다).
        const float interval = 7f;
        for (int lane = 0; lane < 9; lane++)
        {
            float y = rail + .6f + lane * .78f + (lane % 3) * .21f;
            float phase = lane * 2.71f;
            float offset = Mathf.Repeat(scroll * (lane % 2 == 0 ? 1.4f : .9f) + phase, interval);
            float length = Mathf.Lerp(.8f, 5f, light) * (.7f + .1f * (lane % 4));
            Color streak = new Color(.7f, .78f, .88f, .28f * light);
            // 오른쪽으로 달리면 잔상은 왼쪽으로, 왼쪽으로 달리면 오른쪽으로 흐른다.
            for (float x = left - interval; x < right + interval; x += interval)
            {
                float sx = x + (direction > 0f ? interval - offset : offset);
                AddQuad(sx, y, sx + length, y + .035f, streak);
            }
        }

        lineMesh.Clear();
        lineMesh.SetVertices(vertices);
        lineMesh.SetColors(colors);
        lineMesh.SetTriangles(triangles, 0);
        lineMesh.RecalculateBounds();
    }

    private void AddQuad(float left, float bottom, float right, float top, Color color)
    {
        if (right <= left || top <= bottom) return;
        int first = vertices.Count;
        vertices.Add(new Vector3(left, bottom)); vertices.Add(new Vector3(left, top));
        vertices.Add(new Vector3(right, top)); vertices.Add(new Vector3(right, bottom));
        for (int i = 0; i < 4; i++) colors.Add(color);
        triangles.Add(first); triangles.Add(first + 1); triangles.Add(first + 2);
        triangles.Add(first); triangles.Add(first + 2); triangles.Add(first + 3);
    }

    // ===================== 소리·흔들림·BGM·UI =====================

    private void StartMotor(SoundOptions sound, Transform follow)
    {
        StopMotor();
        if (sound == null || sound.clip == null || SoundManager.Instance == null || follow == null) return;
        loop = SoundManager.Instance.PlayLoop(sound, follow.position, follow);
        var audio = loop?.GetSource();
        if (audio != null) { motorPitch = audio.pitch; motorVolume = audio.volume; }
    }

    private void StopMotor()
    {
        if (loop != null && SoundManager.Instance != null) SoundManager.Instance.StopLoop(loop);
        loop = null;
    }

    private void StartShake(Vector3 position)
    {
        EndShake();
        if (rideShake > 0f && FeedbackPlayer.Instance != null) shake = FeedbackPlayer.Instance.BeginHeldShake(rideShake, position);
    }

    private void EndShake()
    {
        if (shake != null && FeedbackPlayer.Instance != null) FeedbackPlayer.Instance.EndHeldShake(shake);
        shake = null;
    }

    private static void PlaySound(SoundOptions sound, Vector3 position)
    {
        if (sound != null && sound.clip != null && SoundManager.Instance != null) SoundManager.Instance.PlaySound(sound, position);
    }

    private void MuteRoomBgm(GameObject content)
    {
        if (content == null) return;
        var bgm = content.GetComponent<RoomBgmPlayer>();
        if (bgm == null) bgm = content.GetComponentInChildren<RoomBgmPlayer>(true);
        if (bgm != null && bgm.enabled) { bgm.enabled = false; if (!mutedBgm.Contains(bgm)) mutedBgm.Add(bgm); }
    }

    // 꺼 둔 방 BGM 플레이어를 켠다. 한 프레임 뒤에도 곡이 없을 때만 다시 고르게 한다(곡을 두 번 시작하지 않게).
    private void RestoreBgm()
    {
        if (mutedBgm.Count == 0) return;
        var list = mutedBgm.ToArray();
        mutedBgm.Clear();
        foreach (var bgm in list) if (bgm != null) bgm.enabled = true;
        if (isActiveAndEnabled) StartCoroutine(RefreshBgmNextFrame(list));
        else foreach (var bgm in list) if (bgm != null && bgm.isActiveAndEnabled) bgm.RefreshWaveMusic();
    }

    private static IEnumerator RefreshBgmNextFrame(RoomBgmPlayer[] list)
    {
        yield return null;
        var sound = SoundManager.Instance;
        foreach (var bgm in list)
        {
            if (bgm == null || !bgm.isActiveAndEnabled) continue;
            var clip = bgm.Clip;
            if (sound == null || clip == null || sound.CurrentBgmClip != clip || !sound.IsBgmPlaying) bgm.RefreshWaveMusic();
        }
    }

    private void RestoreUi()
    {
        if (!ownsUi) return;
        ownsUi = false;
        var ui = UIManager.Instance;
        if (ui == null) return;
        ui.PauseInputBlocked = previousPause;
        ui.HUDVisible(true);
    }

    private void RestoreSuppress()
    {
        if (!suppressOwned) return;
        suppressOwned = false;
        if (host != null) host.PrepareArrivalOnLoad = false;
        if (room != null) room.SuppressAutomaticWaves = previousSuppress;
    }

    private static float RampDistance(float t) => t * t * t * (1f - t * .5f);

    // 끝점의 속도·가속도를 바꾸지 않고 남은 차이를 흡수한다.
    private static float SmoothArrival(float t) => t * t * t * (10f + t * (-15f + t * 6f));
}
