using System;
using System.Collections;
using TMPro;
using Unity.Cinemachine;
using UnityEngine;

/// <summary>
/// 구 로비 오른쪽 끝 광차 정거장(2026-12-08 사용자 요청: "이동은 광차로 구 로비 우측 통로에서 탑승").
/// - 광차 자리 상태 Berth(2026-12-11 폐광 3차 G6a — 사용자 10차 결정 '귀환 뒤 빈 광차는 갱도로 떠남, 호출은 언제나 도착'):
///   Away(정박대가 빔 — 광차는 오른쪽 갱도 안 대기 자리 HoldPoint에서 전원이 꺼진 채 기다린다) → Arriving(호출을 받아 갱도에서 들어오는 중) → Docked(정박).
///   HoldsCar(광차가 정거장 자식인가)의 뜻은 그대로 두고, 탑승 안내·이동 장치 출발 조건은 IsDocked(= HoldsCar && Docked)를 쓴다.
///   이동 장치가 광차를 가져가도(DetachCar) Berth는 바꾸지 않는다. 돌려받을 때(ReceiveCar) '어느 상태에서 가져갔는가'와 호출 여부로 자리를 정한다.
/// - 평소: 정박대가 비어 있다(표시등 희미한 붉은빛, 행선판 STANDBY).
/// - 훈련 메뉴에서 '광차 호출'(RequestCall): 비어 있으면 광차가 갱도에서 전조등을 켜고 들어와 불꽃을 튀기며 제동·정박한다.
///   같은 개체에 호출 감독(ICallDirector — 컷씬)이 있으면 감독이 시작 시점·화면을 맡아 실행자 ArriveSequence를 직접 돌리고,
///   없거나 감독이 맡지 않으면 정거장이 같은 실행자를 배경 도착으로 돌린다(조작 유지). 이미 정박해 있으면 지금처럼 표시등·전원만 켠다(PowerUp).
/// - 탑승(상호작용): 광차 이동(MineCartTransitSO, 출발)으로 훈련 방에 들어간다. 이동이 끝나면 호출이 풀리고 빈 광차는 대기 자리로 돌아온다(Away).
/// - 귀환(OldLobbyRoom.CreateReturnRequest): 광차가 오른쪽 갱도에서 들어와 정박대에 서고, Player가 내리면 빈 광차는 다시 갱도로 떠난다(Away).
/// 광차 모델은 이동 중에 MineCartTransitRide가 가져가고(DetachCar), 끝나면 ReceiveCar로 돌려 둔다.
/// 광차 외형은 충돌체가 없는 표시 전용 개체라 도착 움직임은 Transform으로 옮긴다(이동 장치 DepartRoutine과 같은 선례 — 물리 판정이 없고 Player는 건드리지 않는다).
/// </summary>
[DisallowMultipleComponent]
public sealed class MineCartStation : MonoBehaviour, IFacilityInteractTarget
{
    /// <summary>광차 자리 상태.</summary>
    public enum Berth { Away, Arriving, Docked }

    /// <summary>도착 실행자(ArriveSequence)의 진행 단계. 감독·회귀가 읽는다.</summary>
    public enum ArrivalStage { None, Signal, Approach, Braking, Docked }

    /// <summary>
    /// 호출 도착을 맡는 감독(폐광 3차 G6b — 구 로비 광차 호출 컷씬). 정거장과 같은 개체에 두면 정거장이 찾아 쓴다.
    /// 정거장은 비어 있을 때 호출이 들어오면 Request()를 부르고, true면 배경 도착을 돌리지 않는다(감독이 시작 조건을 기다렸다가 ArriveSequence를 돌린다).
    /// 감독은 끝·건너뛰기·끊김 어느 경우든 도착이 남아 있으면 CompleteArrival()로 정박을 확정한다.
    /// </summary>
    public interface ICallDirector
    {
        /// <summary>호출 도착을 맡으면 true. 맡지 않으면(배경 도착 설정 등) false — 정거장이 배경 도착을 돌린다.</summary>
        bool Request();
        /// <summary>시작을 기다리는 중(메뉴 닫힘·방 전환 끝 대기).</summary>
        bool IsPending { get; }
        /// <summary>재생 중(조작을 돌려줄 때까지).</summary>
        bool IsPlaying { get; }
    }

    /// <summary>
    /// 도착 실행자 인자. 감독은 자기 설정(SO 시간표·소리)을 옮겨 담아 넘기고, 감독이 없으면 정거장 기본값(DefaultPlan — 배경 도착)을 쓴다.
    /// 걸리는 시간 = 표시등 lampInterval × (표시등 수 − 1) + signalSettle + 순항 (D − B)/v0 + 제동 2B/v0(D = holdDistance, B = brakeDistance, v0 = cruiseSpeed).
    /// </summary>
    public sealed class ArrivalPlan
    {
        /// <summary>표시등이 아래부터 켜지는 간격(초). 0이면 한꺼번에 켜고 릴레이 소리는 한 번.</summary>
        public float lampInterval;
        /// <summary>마지막 표시등 뒤 광차가 움직이기 시작할 때까지(초).</summary>
        public float signalSettle;
        /// <summary>갱도 대기 자리까지(정박대 오른쪽, 칸).</summary>
        public float holdDistance = 22f;
        /// <summary>순항 속도(칸/초).</summary>
        public float cruiseSpeed = 10f;
        /// <summary>제동 거리(칸). 이 거리를 등감속해 정박대에서 정확히 멈춘다(넘침 없음).</summary>
        public float brakeDistance = 8f;
        /// <summary>접근하는 동안의 지속 흔들림 세기(0 = 없음).</summary>
        public float rumbleShake;
        /// <summary>레일 이음 소리 간격(칸).</summary>
        public float railJoint = 6f;
        /// <summary>표시등 릴레이(표시등마다, 간격 0이면 한 번).</summary>
        public SoundOptions relaySound;
        /// <summary>광차 전원이 들어올 때.</summary>
        public SoundOptions powerSound;
        /// <summary>접근 구동음(반복 — 광차를 따라간다).</summary>
        public SoundOptions approachLoop;
        /// <summary>레일 이음을 지날 때.</summary>
        public SoundOptions railTick;
        /// <summary>제동을 시작할 때(1회).</summary>
        public SoundOptions brakeSound;
        /// <summary>정지 0.1초 뒤 공기 제동 풀림.</summary>
        public SoundOptions airReleaseSound;
        /// <summary>광차 전원이 들어올 때(소리·흔들림).</summary>
        public FeedbackDataSO powerFeedback;
        /// <summary>정지 충격(소리·흔들림).</summary>
        public FeedbackDataSO stopFeedback;
    }

    [Header("구성")]
    [SerializeField] private MineCartTransitCar car;
    [SerializeField, Tooltip("광차 정박 자리(레일 위 바퀴 바닥 가운데)")] private Transform dock;
    [SerializeField, Tooltip("귀환한 광차에서 내린 Player가 서는 곳(정박대 왼쪽 승강장)")] private Transform alightStand;
    [SerializeField] private FacilityInteractPoint boardPoint;
    [SerializeField, Tooltip("정거장 표시등(대기 = 희미한 붉은빛, 호출 = 흰빛)")] private Renderer[] lamps = System.Array.Empty<Renderer>();
    [SerializeField] private TMP_Text destinationBoard;
    [SerializeField, Tooltip("훈련 방. 비우면 TrainingRoomHost가 있는 방을 찾는다")] private Room trainingRoom;

    [Header("빛·글씨")]
    [SerializeField, ColorUsage(true, true)] private Color lampIdle = new Color(.55f, .05f, .04f, 1f);
    [SerializeField, ColorUsage(true, true)] private Color lampCalled = new Color(2.3f, 2.45f, 2.6f, 1f);
    [SerializeField] private string idleText = "LINE 02  |  STANDBY";
    [SerializeField, Tooltip("{0} = 훈련 제목")] private string calledFormat = "LINE 02  |  {0}";

    [Header("연출")]
    [SerializeField, Min(0f)] private float powerUpTime = 1.1f;
    [SerializeField] private SoundOptions callSound;
    [SerializeField] private SoundOptions powerSound;
    [SerializeField] private FeedbackDataSO powerFeedback;

    [Header("호출 도착(폐광 3차)")]
    [SerializeField, Min(0f), Tooltip("광차 대기 자리 = 정박대 오른쪽으로 이 거리(칸, 갱도 안 — 방 카메라 밖). 감독 설정이 없을 때의 배경 도착도 여기서 출발한다")]
    private float fallbackHoldDistance = 22f;
    [SerializeField, Tooltip("호출 동안 켜는 정거장 작업등(어둠 광원 DarknessLight 등). 비어 있으면 아무것도 하지 않는다")]
    private Behaviour[] callLights = System.Array.Empty<Behaviour>();
    [SerializeField, Tooltip("호출 동안 켜는 작업등 발광 그림(최종 아트 — 작업등과 같은 시간에 0 → 1로 밝아진다). 비어 있으면 아무것도 하지 않는다")]
    private Renderer[] callGlow = System.Array.Empty<Renderer>();

    private const float AirReleaseDelay = .1f;
    private const float CallLightFade = .3f;
    private static readonly int ColorId = Shader.PropertyToID("_Color");
    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");
    private FacilityLights callGlowLights;
    private float callGlowLevel, callGlowTarget;
    private MaterialPropertyBlock block;
    private Coroutine powerRoutine, arrivalRoutine;
    private IEnumerator backgroundSequence;
    private ICallDirector director;
    private ArrivalPlan activePlan;
    private int arrivalSerial;
    private SoundHandle approachLoop;
    private CinemachineImpulseManager.ImpulseEvent rumble;

    /// <summary>호출한 훈련(없으면 null).</summary>
    public WaveDataSO PendingWave { get; private set; }
    public bool IsCalled => PendingWave != null;
    public bool IsPoweringUp => powerRoutine != null;
    public MineCartTransitCar Car => car;
    public Transform Dock => dock;
    public Transform AlightStand => alightStand != null ? alightStand : dock;
    public FacilityInteractPoint BoardPoint => boardPoint;
    /// <summary>광차가 정거장 자식인가(이동 중에는 이동 장치가 가져간다). 정박 여부는 IsDocked를 본다.</summary>
    public bool HoldsCar => car != null && car.transform.parent == transform;
    public int Calls { get; private set; }

    /// <summary>광차 자리 상태(처음 = Away).</summary>
    public Berth CurrentBerth { get; private set; } = Berth.Away;
    /// <summary>광차가 정박대에 서 있다(탑승 안내·출발 조건).</summary>
    public bool IsDocked => HoldsCar && CurrentBerth == Berth.Docked;
    /// <summary>호출 도착이 진행 중(도착 중이거나 감독이 시작을 기다리는·재생하는 중). 이 동안 단말기 메뉴·탑승 안내를 막는다.</summary>
    public bool IsCallBusy
    {
        get
        {
            if (CurrentBerth == Berth.Arriving) return true;
            var d = Director;
            return d != null && (d.IsPending || d.IsPlaying);
        }
    }
    /// <summary>도착 실행자의 지금 단계(도착 중이 아니면 None, 정박 확정 뒤 Docked).</summary>
    public ArrivalStage ArrivalStep { get; private set; }
    /// <summary>정박 확정 횟수(정상·건너뛰기·끊김 모두 — 검사용).</summary>
    public int Arrivals { get; private set; }
    /// <summary>도착 실행자가 제동을 시작한 횟수(제동 소리 큐 — 검사용).</summary>
    public int BrakeCues { get; private set; }
    /// <summary>정박 자리(레일 위 바퀴 바닥 가운데).</summary>
    public Vector2 DockPoint => dock != null ? (Vector2)dock.position : (Vector2)transform.position;
    /// <summary>갱도 대기 자리(정박대 오른쪽 — 진행 중인 도착이 있으면 그 대기 거리, 없으면 fallbackHoldDistance).</summary>
    public Vector2 HoldPoint => DockPoint + Vector2.right * (activePlan != null ? Mathf.Max(.01f, activePlan.holdDistance) : fallbackHoldDistance);

    /// <summary>정박이 확정될 때(CompleteArrival 한 곳 — 정상 도착·건너뛰기·끊김·꺼졌다 켜짐 모두).</summary>
    public event Action<MineCartStation> CarDocked;

    // 같은 개체의 호출 감독. 없으면 null(G6a — 감독 없이 배경 도착).
    private ICallDirector Director
    {
        get
        {
            if (director is UnityEngine.Object gone && gone == null) director = null;
            if (director == null) TryGetComponent(out director);
            return director;
        }
    }

    private void OnEnable()
    {
        block ??= new MaterialPropertyBlock();
        // 꺼진 동안 끊긴 도착: 호출은 살아 있으므로 정박으로 확정한다(방 전환 순간이라 소리·피드백 없음).
        if (CurrentBerth == Berth.Arriving) { CompleteArrival(); return; }
        if (HoldsCar)
        {
            if (CurrentBerth == Berth.Docked) PlaceCar(DockPoint.x);
            else
            {
                PlaceCar(HoldPoint.x);
                car.SetPowered(false, 0f);
            }
        }
        ApplyIdleOrCalled();
    }

    private void OnDisable()
    {
        if (powerRoutine != null) { StopCoroutine(powerRoutine); powerRoutine = null; }
        // 상태는 Arriving으로 남긴다(다음 OnEnable에서 정박으로 확정). 멈춘 실행자의 finally는 돌지 않으므로 소리·흔들림을 여기서 끈다.
        StopBackgroundArrival();
        StopApproachEffects();
    }

    /// <summary>훈련 메뉴의 '광차 호출'. 같은 훈련을 다시 골라도 된다(행선판만 바뀐다).</summary>
    public void RequestCall(WaveDataSO wave)
    {
        if (wave == null) return;
        bool already = IsCalled;
        PendingWave = wave;
        Calls++;
        SetBoard();
        switch (CurrentBerth)
        {
            case Berth.Arriving:
                return;   // 도착 중: 행선판만 바꾼다.
            case Berth.Docked:
                if (already) return;   // 정박·호출 중에 다시 고름: 행선판만(컷씬 없음).
                // 정박해 있는데 호출이 없던 경우(방 전환 전 끊김 복구 등 예외 경로): 지금의 짧은 기동(1.1초, 조작 유지).
                if (powerRoutine != null) StopCoroutine(powerRoutine);
                powerRoutine = isActiveAndEnabled ? StartCoroutine(PowerUp()) : null;
                if (powerRoutine == null) ApplyIdleOrCalled();
                return;
            default:
                BeginArrival();   // 비어 있음: 광차가 갱도에서 들어온다.
                return;
        }
    }

    /// <summary>이동을 마쳤거나 호출을 거둘 때.</summary>
    public void ClearCall()
    {
        PendingWave = null;
        if (powerRoutine != null) { StopCoroutine(powerRoutine); powerRoutine = null; }
        ApplyIdleOrCalled();
    }

    private IEnumerator PowerUp()
    {
        Vector3 at = dock != null ? dock.position : transform.position;
        FacilityFeedback.Play(callSound, at);
        SetCallLights(true, CallLightFade);
        // 표시등이 차례로 켜진다.
        for (int i = 0; i < lamps.Length; i++)
        {
            if (lamps[i] != null) Tint(lamps[i], lampCalled);
            for (float t = 0f; t < powerUpTime * .5f / Mathf.Max(1, lamps.Length); t += Time.deltaTime) yield return null;
        }
        FacilityFeedback.Play(powerSound, at);
        if (powerFeedback != null && FeedbackPlayer.Instance != null) FeedbackPlayer.Instance.Play(powerFeedback, at);
        if (car != null && IsDocked)
        {
            car.SetPowered(true);
            car.SetBeacons(true);
        }
        for (float t = 0f; t < powerUpTime * .5f; t += Time.deltaTime) yield return null;
        if (car != null && IsDocked) car.SetBeacons(false);
        powerRoutine = null;
    }

    // ===================== 호출 도착 =====================

    // 비어 있는 정거장에 호출이 들어왔다. 꺼져 있으면 Arriving으로만 두고 다음 OnEnable에서 정박으로 확정한다.
    private void BeginArrival()
    {
        if (powerRoutine != null) { StopCoroutine(powerRoutine); powerRoutine = null; }
        CurrentBerth = Berth.Arriving;
        ArrivalStep = ArrivalStage.None;
        if (!isActiveAndEnabled) return;
        // 귀환 뒤 갱도로 떠나던 빈 광차를 먼저 돌려받는다(메뉴가 열린 동안이라 보이지 않는다 — 실행자와 출발 연출이 같은 광차를 함께 움직이지 않게).
        SettleCar();
        var d = Director;
        if (d != null && d.Request()) return;
        StartBackgroundArrival(null);
    }

    /// <summary>
    /// 컷씬 없이 광차만 도착시킨다(조작 유지 — 감독이 없을 때, 감독의 배경 재생 방식도 이 길을 쓸 수 있다). plan이 null이면 정거장 기본값. 시작했으면 true.
    /// </summary>
    internal bool StartBackgroundArrival(ArrivalPlan plan)
    {
        if (!isActiveAndEnabled) return false;
        StopBackgroundArrival();
        CurrentBerth = Berth.Arriving;
        var sequence = ArriveSequence(plan ?? DefaultPlan());
        backgroundSequence = sequence;
        arrivalRoutine = StartCoroutine(RunBackgroundArrival(sequence));
        return true;
    }

    private IEnumerator RunBackgroundArrival(IEnumerator sequence)
    {
        while (sequence.MoveNext()) yield return sequence.Current;
        if (backgroundSequence == sequence) { backgroundSequence = null; arrivalRoutine = null; }
    }

    private void StopBackgroundArrival()
    {
        if (arrivalRoutine != null) StopCoroutine(arrivalRoutine);
        arrivalRoutine = null;
        backgroundSequence = null;
    }

    /// <summary>
    /// 감독이 없을 때(배경 도착)의 기본 인자: 표시등은 한꺼번에(릴레이 1번), 대기 fallbackHoldDistance(22칸)·순항 10·제동 8칸 → 3.0초.
    /// 소리는 정거장의 기존 연결(callSound = 릴레이, powerSound·powerFeedback = 전원)만 쓴다. 감독은 이 값을 바탕으로 자기 설정을 덮어 써도 된다.
    /// </summary>
    internal ArrivalPlan DefaultPlan() => new ArrivalPlan
    {
        holdDistance = fallbackHoldDistance,
        relaySound = callSound,
        powerSound = powerSound,
        powerFeedback = powerFeedback,
    };

    /// <summary>
    /// 도착 실행자: 표시등(Signal) → 갱도 대기 자리의 광차가 진행 방향(왼쪽 = 광석차 끝) 전조등을 켜고 순항(Approach) → 제동 불꽃(Braking)
    /// → 정박대에서 정확히 멈춤(정박 확정 + 정지 피드백). 감독은 MoveNext로 직접 돌리고(건너뛰기·끊김이면 Dispose 뒤 CompleteArrival),
    /// 감독이 없으면 정거장이 배경 도착으로 돌린다. 도중에 다른 경로가 정박을 확정하거나 광차를 치우면(CompleteArrival·DebugStowAway) 다음 프레임에 스스로 끝난다.
    /// </summary>
    internal IEnumerator ArriveSequence(ArrivalPlan plan)
    {
        plan ??= DefaultPlan();
        if (powerRoutine != null) { StopCoroutine(powerRoutine); powerRoutine = null; }
        StopApproachEffects();
        CurrentBerth = Berth.Arriving;
        activePlan = plan;
        int serial = ++arrivalSerial;
        SettleCar();
        if (car == null || dock == null || !HoldsCar)
        {
            // 움직일 광차가 없다(탑승 이동 중 등). 정박으로만 확정하고, 광차는 이동 장치가 돌려줄 때(ReceiveCar) 정박대에 선다.
            FinishArrival(false);
            yield break;
        }
        try
        {
            float distance = Mathf.Max(.01f, plan.holdDistance);
            float brake = Mathf.Clamp(plan.brakeDistance, .01f, distance);
            float cruise = Mathf.Max(.1f, plan.cruiseSpeed);
            float brakeStart = (distance - brake) / cruise;
            float travelTime = brakeStart + 2f * brake / cruise;
            float lampGap = Mathf.Max(0f, plan.lampInterval);
            float signalTime = lampGap * Mathf.Max(0, lamps.Length - 1) + Mathf.Max(0f, plan.signalSettle);
            float dockX = DockPoint.x;
            Vector3 at = DockPoint;

            PlaceCar(dockX + distance);
            car.SetSparks(0f);
            car.SetBraking(false);
            car.SetBeacons(false);
            car.SetPowered(false, 0f);

            // 1. 표시등: 아래부터 차례로 흰빛(간격 0이면 한꺼번에) + 릴레이, 작업등, 행선판.
            ArrivalStep = ArrivalStage.Signal;
            SetBoard();
            SetCallLights(true, CallLightFade);
            if (lamps.Length == 0) FacilityFeedback.Play(plan.relaySound, at);
            int lit = 0;
            bool approaching = false, braking = false;
            float clock = 0f, joint = 0f;
            while (true)
            {
                while (lit < lamps.Length && (lampGap <= 0f || clock >= lit * lampGap))
                {
                    if (lamps[lit] != null) Tint(lamps[lit], lampCalled);
                    if (lit == 0 || lampGap > 0f) FacilityFeedback.Play(plan.relaySound, at);
                    lit++;
                }
                if (!approaching && clock >= signalTime)
                {
                    // 2. 접근: 진행 방향(왼쪽) 전조등을 켜고 갱도에서 들어온다.
                    approaching = true;
                    ArrivalStep = ArrivalStage.Approach;
                    car.SetLead(-1f);
                    car.SetPowered(true);
                    FacilityFeedback.Play(plan.powerSound, car.transform.position);
                    FacilityFeedback.Play(plan.powerFeedback, car.transform.position);
                    StartApproachEffects(plan, at);
                }
                if (approaching)
                {
                    float t = Mathf.Min(clock - signalTime, travelTime);
                    float x = dockX + ArrivalRemaining(t, distance, cruise, brake);
                    float dx = x - car.transform.position.x;
                    PlaceCar(x);
                    car.AddTravel(dx);
                    joint += Mathf.Abs(dx);
                    if (plan.railJoint > 0f && joint >= plan.railJoint)
                    {
                        joint %= plan.railJoint;
                        FacilityFeedback.Play(plan.railTick, car.transform.position);
                    }
                    if (!braking && t >= brakeStart)
                    {
                        // 3. 제동: 끽 소리 1회, 바퀴 불꽃이 점점 세진다.
                        braking = true;
                        ArrivalStep = ArrivalStage.Braking;
                        BrakeCues++;
                        FacilityFeedback.Play(plan.brakeSound, car.transform.position);
                        car.SetBraking(true);
                    }
                    if (braking) car.SetSparks(Mathf.Lerp(.35f, 1f, Mathf.InverseLerp(brakeStart, travelTime, t)));
                    if (t >= travelTime) break;
                }
                yield return null;
                if (serial != arrivalSerial || CurrentBerth != Berth.Arriving || !HoldsCar) yield break;
                clock += Time.deltaTime;
            }
            // 4. 정박: 정박 확정 + 정지 피드백·공기 제동 풀림.
            FinishArrival(true);
        }
        finally
        {
            // 감독의 Dispose(건너뛰기·끊김)에서도 구동음·흔들림을 끈다. 그 사이 새 도착이 시작됐으면 그쪽 것이므로 두지 않는다.
            if (serial == arrivalSerial) StopApproachEffects();
        }
    }

    /// <summary>
    /// 도착을 곧바로 정박으로 확정한다(건너뛰기·끊김·시작 대기 시간 초과·꺼졌다 켜짐 — 정지 피드백·소리 없음). 도착 중이 아니면 아무것도 하지 않는다.
    /// 광차를 정박대에 두고 불꽃·제동을 끄고 출발 방향(오른쪽) 전조등으로 돌린 뒤 전원·표시등·작업등을 호출 상태에 맞춘다. 감독은 자기 실행자 열거자를 Dispose한 뒤 부른다.
    /// </summary>
    internal void CompleteArrival()
    {
        if (CurrentBerth != Berth.Arriving) return;
        StopBackgroundArrival();
        FinishArrival(false);
    }

    // 정박 확정의 한 곳(정상 끝 = feedback 참). 돌고 있던 실행자는 일련번호가 바뀌어 다음 프레임에 스스로 끝난다.
    private void FinishArrival(bool feedback)
    {
        var plan = activePlan;
        activePlan = null;
        arrivalSerial++;
        StopApproachEffects();
        CurrentBerth = Berth.Docked;
        ArrivalStep = ArrivalStage.Docked;
        if (car != null && HoldsCar)
        {
            PlaceCar(DockPoint.x);
            car.SetSparks(0f);
            car.SetBraking(false);
            car.SetBeacons(false);
            car.SetLead(1f);
        }
        ApplyIdleOrCalled();
        Arrivals++;
        if (feedback && plan != null && car != null && HoldsCar)
        {
            Vector3 at = car.transform.position;
            FacilityFeedback.Play(plan.stopFeedback, at);
            if (plan.airReleaseSound != null && plan.airReleaseSound.clip != null && isActiveAndEnabled) StartCoroutine(PlayLater(plan.airReleaseSound, at, AirReleaseDelay));
        }
        CarDocked?.Invoke(this);
    }

    /// <summary>
    /// 시험용: 광차를 곧바로 갱도 대기 자리로 돌린다(Away — 호출은 그대로 둔다. 개발 메뉴·회귀가 도착을 다시 볼 때). 탑승 이동 중이면 아무것도 하지 않는다.
    /// 개발 메뉴(편집기 어셈블리)가 부르므로 public이다(OldLobbyFlags.DebugSet과 같음).
    /// </summary>
    public void DebugStowAway()
    {
        SettleCar();
        if (car != null && !HoldsCar) return;
        StopBackgroundArrival();
        if (powerRoutine != null) { StopCoroutine(powerRoutine); powerRoutine = null; }
        activePlan = null;
        arrivalSerial++;
        StopApproachEffects();
        CurrentBerth = Berth.Away;
        ArrivalStep = ArrivalStage.None;
        if (car != null)
        {
            car.SetSparks(0f);
            car.SetBraking(false);
            car.SetBeacons(false);
            PlaceCar(HoldPoint.x);
            car.SetPowered(false, 0f);
        }
        ApplyIdleOrCalled();
    }

    // 남은 거리(A6 4.2-(2) MineCartArrivalProfile과 같은 식): 순항 v0로 D − B를 간 뒤 B를 등감속(a = v0²/2B)해 끝점에서 정확히 0이 된다(넘침 없음).
    private static float ArrivalRemaining(float t, float distance, float cruise, float brake)
    {
        float cruiseTime = (distance - brake) / cruise;
        if (t <= cruiseTime) return distance - cruise * Mathf.Max(0f, t);
        float tau = Mathf.Min(t - cruiseTime, 2f * brake / cruise);
        float decel = cruise * cruise / (2f * brake);
        return Mathf.Max(0f, brake - (cruise * tau - .5f * decel * tau * tau));
    }

    // 빈 광차가 아직 이동 장치에 있으면(귀환 뒤 갱도로 떠나는 중) 멈추고 곧바로 돌려받는다(ReceiveCar). 탑승 이동 중이면 건드리지 않는다.
    private void SettleCar()
    {
        if (car == null || HoldsCar) return;
        var ride = MineCartTransitRide.Instance;
        if (ride != null && !ride.IsRiding) ride.SettleDeparture();
    }

    private void StartApproachEffects(ArrivalPlan plan, Vector3 at)
    {
        StopApproachEffects();
        var sound = SoundManager.Instance;
        if (plan.approachLoop != null && plan.approachLoop.clip != null && sound != null && car != null)
            approachLoop = sound.PlayLoop(plan.approachLoop, car.transform.position, car.transform);
        if (plan.rumbleShake > 0f && FeedbackPlayer.Instance != null) rumble = FeedbackPlayer.Instance.BeginHeldShake(plan.rumbleShake, at);
    }

    private void StopApproachEffects()
    {
        if (approachLoop != null && SoundManager.Instance != null) SoundManager.Instance.StopLoop(approachLoop);
        approachLoop = null;
        if (rumble != null && FeedbackPlayer.Instance != null) FeedbackPlayer.Instance.EndHeldShake(rumble);
        rumble = null;
    }

    private static IEnumerator PlayLater(SoundOptions sound, Vector3 at, float delay)
    {
        for (float t = 0f; t < delay; t += Time.deltaTime) yield return null;
        FacilityFeedback.Play(sound, at);
    }

    // ===================== 탑승 =====================

    public bool ShowFacilityHint(PlayerController player, FacilityInteractPoint point) =>
        IsCalled && powerRoutine == null && IsDocked && !IsCallBusy && player != null && player.Health != null && !player.Health.IsDead
        && (RoomTransitionManager.Instance == null || !RoomTransitionManager.Instance.IsTransitioning)
        && (MineCartTransitRide.Instance == null || !MineCartTransitRide.Instance.IsBusy);

    public void FacilityInteract(PlayerController player, FacilityInteractPoint point)
    {
        if (!ShowFacilityHint(player, point)) { point.Reject(); return; }
        var target = ResolveTrainingRoom(out var host);
        if (target == null || host == null || host.entryPoint == null) { point.Reject(); return; }
        point.HideHint();
        RoomTransitionManager.Instance.RequestTransition(new RoomTransitionRequest
        {
            targetRoom = target,
            waveData = PendingWave,
            teleportPoint = host.entryPoint,
            transitionEffect = MineCartTransitSO.Create(MineCartTransitRide.Mode.Outbound, this),
        });
    }

    private Room ResolveTrainingRoom(out TrainingRoomHost host)
    {
        host = trainingRoom != null ? trainingRoom.GetComponent<TrainingRoomHost>() : TrainingHome.FindTrainingHost();
        return host != null ? host.GetComponent<Room>() : null;
    }

    // ===================== 이동 장치와 주고받기 =====================

    /// <summary>이동 장치가 광차를 가져간다(부모만 바꾸고 월드 위치는 그대로). Berth는 바꾸지 않는다(돌려받을 때 판단 근거).</summary>
    internal MineCartTransitCar DetachCar(Transform holder)
    {
        if (car == null) return null;
        if (CurrentBerth == Berth.Arriving) CompleteArrival();   // 보루: 도착 중에 가져가면 정박으로 확정한 뒤 넘긴다.
        car.transform.SetParent(holder, true);
        return car;
    }

    /// <summary>
    /// 이동 장치가 광차를 돌려준다(MineCartTransitRide.ParkRig — 정거장이 꺼져 있거나 방 전환 순간에도 불리므로 코루틴·소리·피드백·이벤트를 쓰지 않는다).
    /// - 정박 상태에서 가져갔고 호출이 살아 있으면(방 전환 전에 끊긴 출발) 정박대로 — 다시 탈 수 있다.
    /// - 도착을 준비하는 중이면(호출 직전 떠나던 빈 광차를 돌려받음) 대기 자리에 두고 도착 실행자가 이어서 데려온다.
    /// - 그 밖(출발 완료·귀환 뒤 갱도로 떠남)은 대기 자리·Away·전원 끔(작업등은 호출 상태를 따라 꺼진다).
    /// </summary>
    internal void ReceiveCar()
    {
        if (car == null) return;
        if (car.transform.parent != transform) car.transform.SetParent(transform, true);
        car.SetBeacons(false);
        car.SetSparks(0f);
        car.SetBraking(false);
        if (CurrentBerth == Berth.Docked && IsCalled)
        {
            PlaceCar(DockPoint.x);
            car.SetLead(1f);
        }
        else
        {
            if (CurrentBerth != Berth.Arriving)
            {
                CurrentBerth = Berth.Away;
                ArrivalStep = ArrivalStage.None;
            }
            PlaceCar(HoldPoint.x);
            car.SetPowered(false, 0f);
        }
        ApplyIdleOrCalled();
    }

    // 광차를 레일 위 x에 둔다(높이 = 정박대, 기울기 없음, 두 량 자세는 처음대로).
    private void PlaceCar(float x)
    {
        if (car == null) return;
        var t = car.transform;
        float y = dock != null ? dock.position.y : transform.position.y;
        t.position = new Vector3(x, y, t.position.z);
        t.rotation = Quaternion.identity;
        car.ResetPose();
    }

    // 표시등·작업등·광차 전원을 호출 상태에 맞춘다. 도착 중에는 실행자가 맡으므로 행선판만 맞춘다.
    // 광차 전원은 정박해 있을 때만 건드린다(탑승 이동 중에는 이동 장치가, 대기 자리에서는 ReceiveCar·OnEnable이 맡는다).
    private void ApplyIdleOrCalled()
    {
        if (CurrentBerth != Berth.Arriving)
        {
            bool lit = IsCalled && CurrentBerth == Berth.Docked;
            foreach (var lamp in lamps) if (lamp != null) Tint(lamp, lit ? lampCalled : lampIdle);
            if (car != null && IsDocked) car.SetPowered(IsCalled);
            SetCallLights(IsCalled && IsDocked, CallLightFade);
        }
        SetBoard();
    }

    private void SetCallLights(bool on, float fade)
    {
        callGlowTarget = on ? 1f : 0f;
        if (fade <= 0f) StepCallGlow(1f);
        foreach (var light in callLights)
        {
            if (light == null) continue;
            if (light is DarknessLight dark)
            {
                dark.enabled = true;
                dark.SetOn(on, fade);
            }
            else light.enabled = on;
        }
    }

    // 작업등 발광 그림: 작업등 광원과 같은 CallLightFade초에 걸쳐 밝아지거나 꺼진다(컷씬 시간 정지와 무관하게 실제 시간).
    private void Update()
    {
        if (callGlow.Length > 0 && !Mathf.Approximately(callGlowLevel, callGlowTarget)) StepCallGlow(Time.unscaledDeltaTime / CallLightFade);
    }

    private void StepCallGlow(float step)
    {
        callGlowLevel = Mathf.MoveTowards(callGlowLevel, callGlowTarget, step);
        callGlowLights ??= new FacilityLights(callGlow);
        callGlowLights.Set(callGlowLevel);
    }

    private void SetBoard()
    {
        if (destinationBoard == null) return;
        if (!IsCalled) { destinationBoard.text = idleText; return; }
        var entry = TrainingCatalogSO.Load()?.FindByWaveData(PendingWave);
        string title = entry != null ? entry.Title : PendingWave.name;
        destinationBoard.text = string.Format(calledFormat, title);
    }

    private void Tint(Renderer r, Color color)
    {
        block ??= new MaterialPropertyBlock();
        r.GetPropertyBlock(block);
        var m = r.sharedMaterial;
        if (m != null && m.HasProperty(BaseColorId)) block.SetColor(BaseColorId, color);
        if (m != null && m.HasProperty(EmissionColorId)) block.SetColor(EmissionColorId, color);   // 최종 아트 표시등(GlowMultiply 흰 텍스처 × 색)
        block.SetColor(ColorId, color);
        r.SetPropertyBlock(block);
    }
}
