using System;
using System.Collections;
using Unity.Cinemachine;
using UnityEngine;

/// <summary>
/// 구 로비 광차 호출 컷씬 감독(2026-12-11 폐광 3차 G6b — 사용자 결정 '도착·정박 뒤 직접 탑승', 10차 D47~D49).
/// 훈련 메뉴에서 광차를 부르면(정거장이 비어 있을 때) 메뉴가 닫힌 다음 프레임부터
/// 검은 띠 + 전용 카메라가 정거장·갱도 입구를 비춘다 → 표시등 → 갱도에서 진행 방향 전조등을 켠 광차가 들어와 불꽃을 튀기며 제동·정박한다
/// → 카메라가 방 카메라로 돌아간 뒤 조작을 돌려준다. Player는 걸어가서 직접 탄다(탑승·출발 연출은 그대로).
/// - 같은 개체의 정거장(MineCartStation)이 Request()로 부른다. 광차 움직임은 정거장의 실행자 ArriveSequence가 맡고, 감독은 그것을 MoveNext로 직접 돌린다
///   (중첩 코루틴으로 넘기면 안쪽 예외가 바깥 finally를 돌리지 않아 입력 막기가 남는다 — 승강기 등장 연출과 같은 이유).
/// - 입력·카메라·띠 순서는 Pioneer 붕괴 컷씬(CombatSecretCollapse)을 따른다: 게임 입력 막기 + 일시정지 막기 + HUD 숨김 + 능력 중단,
///   방 렌즈를 복사한 전용 카메라(우선순위 60)로 EaseInOut 블렌드, 끝나면 우선순위 −1로 방 카메라에 돌아간다.
/// - 세이브당 첫 호출은 전체 판, 첫 관람 기록(OldLobbyFlags.MineCartCallSeen)이 있으면 짧은 판(D47). Background 설정이면 컷씬 없이 광차만 도착한다(조작 유지).
/// - 건너뛰기(D49): 시작 0.35초 뒤부터 Esc(고정 키)·메뉴 취소 → 짧은 암전 → 정박 확정·카메라 즉시 복귀 → 암전·띠가 함께 걷힘.
///   안내는 CinematicSkip 등록소를 읽는 UI(CinematicSkipHint)가 띠 아래 오른쪽에 낸다.
/// - 끝·건너뛰기·끊김(방 전환·비활성화·예외) 모두 Cleanup 한 곳에서 되돌리고, 광차가 도착 중이면 정거장 CompleteArrival로 정박을 확정한다.
/// - 차체는 강체다(정박 충격은 정거장 정지 피드백의 카메라 흔들림·소리로만 — D57). 경적은 없고 BGM은 건드리지 않는다(D52).
/// </summary>
[DisallowMultipleComponent, RequireComponent(typeof(MineCartStation))]
public sealed class MineCartCallCutscene : MonoBehaviour, ISkippableCinematic, MineCartStation.ICallDirector
{
    /// <summary>컷씬 단계(순서가 곧 진행 순서 — Closing 이후는 건너뛰기를 받지 않는다).</summary>
    public enum Phase { Idle, Waiting, Opening, Signal, Approach, Braking, Docked, Closing, Skipping }

    /// <summary>이번 재생 방식.</summary>
    public enum Cut { None, Full, Short, Background }

    [SerializeField, Tooltip("같은 개체의 정거장(비우면 자동)")] private MineCartStation station;
    [SerializeField, Tooltip("컷씬 전용 카메라(정거장 Prefab 자식 CallCamera — 우선순위 −1, 꺼 둔다). 비우면 자식 CallCamera를 찾는다")]
    private CinemachineCamera callCamera;

    private const string DefaultSkipLabel = "건너뛰기";
    // 정상 끝에서 방 카메라로 돌아간 뒤 전용 카메라를 끄기까지의 여유(초).
    private const float ViewOffGrace = .2f;
    // 복귀 블렌드가 프레임 차이로 조금 늦게 끝날 때 더 기다리는 최대 시간(초).
    private const float BlendSettleLimit = .2f;

    private static MineCartCallCutscene playing;
    private static bool missingSettingsReported;

    private Coroutine routine;
    private IEnumerator sequence;
    private MineCartCallCutsceneSO active;
    private MineCartCallCutsceneSO.Timing timing;
    private MineCartStation.ArrivalPlan plan;
    private Room room;
    private UIManager heldUi;
    private CinematicLetterbox.Lease letterbox;
    private string abortReason;
    private bool begun, skipRequested, normalEnd, ownsBlock, previousPause, fading;
    private bool blending, cutOut, pauseRestorePending, pauseRestoreValue, cleaning;
    private float openedAt, blendInTime = 1f, blendOutTime = 1f, viewOffAt = -1f;
    private int skipInputFrame = -1, cutRemovalFrame = -1;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        playing = null;
        missingSettingsReported = false;
    }

    /// <summary>재생 중인 컷씬이 있는가(시작 대기 Waiting은 빼고).</summary>
    public static bool AnyPlaying => Playing != null;
    /// <summary>재생 중인 컷씬(없으면 null).</summary>
    public static MineCartCallCutscene Playing => playing != null ? playing : null;

    public MineCartStation Station => station;
    public CinemachineCamera CallCamera => callCamera;
    public Phase CurrentPhase { get; private set; }
    public Cut CurrentCut { get; private set; }
    /// <summary>메뉴 닫힘·전환 끝·착지를 기다리는 중.</summary>
    public bool IsPending => CurrentPhase == Phase.Waiting;
    /// <summary>입력과 화면을 쥐고 있다(Opening부터 조작 반환까지).</summary>
    public bool IsPlaying => begun;
    /// <summary>재생 횟수(Opening까지 간 것만).</summary>
    public int Plays { get; private set; }
    public int Skips { get; private set; }
    /// <summary>끊김 횟수(방 전환·비활성화·예외·Abort 호출).</summary>
    public int Aborts { get; private set; }
    /// <summary>시작 대기 시간 초과로 컷씬 없이 정박한 횟수.</summary>
    public int Timeouts { get; private set; }
    /// <summary>Background 설정으로 컷씬 없이 도착시킨 횟수.</summary>
    public int BackgroundArrivals { get; private set; }
    public string LastAbort { get; private set; }
    public bool LastSkipped { get; private set; }
    /// <summary>마지막 재생의 Opening부터 조작 반환까지(초).</summary>
    public float LastDuration { get; private set; }
    public Cut LastCut { get; private set; }
    /// <summary>호출을 받은 뒤 시작까지 기다린 시간(실제 초).</summary>
    public float WaitedSeconds { get; private set; }
    /// <summary>Opening을 시작한 프레임(없으면 −1).</summary>
    public int OpenedFrame { get; private set; } = -1;
    /// <summary>이번 재생의 Opening부터 지난 시간(초, 재생 중이 아니면 0).</summary>
    public float Elapsed => begun ? Time.time - openedAt : 0f;
    /// <summary>이번 재생의 시간표(재생·대기 중이 아니면 null).</summary>
    public MineCartCallCutsceneSO.Timing ActiveTiming => timing;

    /// <summary>시험용: 설정 대신 쓸 사본(회귀가 Background 등을 볼 때). 직렬화하지 않으며 끝나면 null로 되돌린다.</summary>
    public MineCartCallCutsceneSO DebugSettingsOverride { get; set; }

    /// <summary>쓰는 설정(시험용 사본 → OldLobbySettingsSO.callCutscene). 없으면 null(컷씬 없이 배경 도착).</summary>
    public MineCartCallCutsceneSO Settings
    {
        get
        {
            if (DebugSettingsOverride != null) return DebugSettingsOverride;
            var settings = OldLobbySettingsSO.Load();
            return settings != null ? settings.callCutscene : null;
        }
    }

    /// <summary>시작했을 때(Opening).</summary>
    public event Action<MineCartCallCutscene> Started;
    /// <summary>조작을 돌려줬을 때(bool = 건너뜀). 끊겨도 부른다(false).</summary>
    public event Action<MineCartCallCutscene, bool> Finished;

    /// <summary>지금 건너뛰기를 받는가(시작 skipAfter초 뒤부터 Closing 전까지).</summary>
    public bool SkipAvailable => begun && !skipRequested && active != null
        && CurrentPhase >= Phase.Opening && CurrentPhase <= Phase.Docked && Elapsed >= active.skipAfter;

    /// <summary>건너뛰기 안내 낱말(키 표기는 안내 UI가 붙인다).</summary>
    public string SkipLabel
    {
        get
        {
            var settings = active != null ? active : Settings;
            return settings != null && !string.IsNullOrEmpty(settings.skipLabel) ? settings.skipLabel : DefaultSkipLabel;
        }
    }

    private Room OwnRoom => room != null ? room : room = GetComponentInParent<Room>(true);
    private static PlayerController Player => GameManager.Instance != null ? GameManager.Instance.Player : null;

    private void Reset() => station = GetComponent<MineCartStation>();

    private void Awake()
    {
        if (station == null) station = GetComponent<MineCartStation>();
        if (callCamera == null)
        {
            var child = transform.Find("CallCamera");
            if (child != null) child.TryGetComponent(out callCamera);
        }
        if (callCamera != null)
        {
            callCamera.Priority = -1;
            callCamera.gameObject.SetActive(false);
        }
    }

    // ===================== 호출 접수 =====================

    /// <summary>
    /// 정거장이 비어 있을 때 호출을 받는다(MineCartStation.BeginArrival). 맡으면 true — 컷씬은 시작 조건을 기다렸다가 재생하고,
    /// Background 설정이면 정거장 배경 도착을 이 설정으로 돌린다. 설정이 없거나 꺼져 있으면 false(정거장이 기본 배경 도착을 돌린다).
    /// </summary>
    public bool Request()
    {
        if (IsPending || IsPlaying) return true;
        if (station == null) station = GetComponent<MineCartStation>();
        if (station == null || !isActiveAndEnabled) return false;
        var settings = Settings;
        if (settings == null)
        {
            if (!missingSettingsReported)
            {
                missingSettingsReported = true;
                Debug.LogWarning("[MineCartCallCutscene] OldLobbySettings에 광차 호출 컷씬 설정(callCutscene)이 없어 컷씬 없이 광차만 도착합니다.", this);
            }
            return false;
        }
        var mode = settings.ModeFor(OldLobbyFlags.Has(OldLobbyFlags.MineCartCallSeen));
        var chosen = settings.TimingFor(mode);
        if (mode == MineCartCallCutsceneSO.RepeatMode.Background)
        {
            LastCut = Cut.Background;
            BackgroundArrivals++;
            return station.StartBackgroundArrival(BuildPlan(settings, chosen, true));
        }
        active = settings;
        timing = chosen;
        plan = BuildPlan(settings, chosen, false);
        CurrentCut = mode == MineCartCallCutsceneSO.RepeatMode.Full ? Cut.Full : Cut.Short;
        CurrentPhase = Phase.Waiting;
        skipRequested = false;
        normalEnd = false;
        abortReason = null;
        WaitedSeconds = 0f;
        routine = StartCoroutine(Run());
        return true;
    }

    /// <summary>
    /// 건너뛰기를 요청한다(입력 경로와 회귀가 같은 함수를 부른다). 재생 중 Opening~Docked에서만 받고, 코루틴이 바로 다음 갱신에 Skipping으로 넘어간다.
    /// 받았으면 true. 입력 경로는 여기에 더해 시작 skipAfter초 뒤부터만 부른다(SkipAvailable).
    /// </summary>
    public bool RequestSkip()
    {
        if (!begun || skipRequested || CurrentPhase < Phase.Opening || CurrentPhase > Phase.Docked) return false;
        skipRequested = true;
        return true;
    }

    /// <summary>컷씬을 곧바로 끊고 되돌린다(같은 프레임에 입력·HUD·띠·카메라 원복, 광차는 정박으로 확정). 대기·재생 중이 아니면 아무것도 하지 않는다.</summary>
    public void Abort(string reason)
    {
        if (cleaning || (!IsPending && !IsPlaying)) return;
        abortReason = string.IsNullOrEmpty(reason) ? "중단" : reason;
        Aborts++;
        LastAbort = abortReason;
        if (routine != null) StopCoroutine(routine);
        routine = null;
        Cleanup(true);
    }

    // 정거장 기본값(기존 전원 소리·피드백) 위에 이 설정의 시간표·소리를 덮어 쓴다. Background는 표시등을 한꺼번에 켜고 곧바로 출발하며 흔들림이 없다.
    private MineCartStation.ArrivalPlan BuildPlan(MineCartCallCutsceneSO settings, MineCartCallCutsceneSO.Timing t, bool background)
    {
        var result = station.DefaultPlan();
        result.lampInterval = background ? 0f : t.lampInterval;
        result.signalSettle = background ? 0f : t.signalSettle;
        result.holdDistance = t.holdDistance;
        result.cruiseSpeed = t.cruiseSpeed;
        result.brakeDistance = t.brakeDistance;
        result.rumbleShake = background ? 0f : settings.rumbleShake;
        result.railJoint = settings.railJoint;
        result.relaySound = settings.relaySound;
        result.approachLoop = settings.approachLoop;
        result.railTick = settings.railTick;
        result.brakeSound = settings.brakeSound;
        result.airReleaseSound = settings.airReleaseSound;
        result.stopFeedback = settings.stopFeedback;
        return result;
    }

    // ===================== 진행 =====================

    private IEnumerator Run()
    {
        try
        {
            // 0. 시작 대기: 메뉴 닫힘(FinishCleanup이 HUD를 켜고 메뉴 카메라를 내린 뒤)·전환 끝·착지·구 로비(D55). 넘치면 컷씬 없이 정박.
            float waited = 0f;
            while (true)
            {
                yield return null;
                if (ReadyToStart()) break;
                waited += Time.unscaledDeltaTime;
                WaitedSeconds = waited;
                if (waited >= active.startTimeout)
                {
                    Timeouts++;
                    LastAbort = "시작 대기 시간 초과";
                    Debug.LogWarning($"[MineCartCallCutscene] {active.startTimeout:0.#}초 안에 시작 조건(메뉴 닫힘·방 전환 끝·Player 착지·구 로비)을 만나지 못해 컷씬 없이 정박합니다.", this);
                    if (station != null) station.CompleteArrival();
                    normalEnd = true;
                    yield break;
                }
            }
            WaitedSeconds = waited;
            Begin();
            if (!begun) yield break;   // 시작 이벤트 구독자가 곧바로 끊은 경우

            // 1. Opening: 띠가 들어오고 전용 카메라로 블렌드.
            while (!skipRequested && Time.time - openedAt < timing.blendIn)
            {
                yield return null;
                if (Interrupted()) yield break;
            }

            // 2. Signal → Approach → Braking: 정거장 실행자를 직접 돌린다(끝나면 정박 확정·정지 피드백까지 실행자가 낸다).
            if (!skipRequested)
            {
                sequence = station.ArriveSequence(plan);
                while (!skipRequested)
                {
                    bool more = sequence.MoveNext();
                    if (!begun) yield break;   // 정박 이벤트(CarDocked) 구독자가 곧바로 끊은 경우
                    SyncPhase();
                    if (!more) { sequence = null; break; }
                    yield return sequence.Current;
                    if (Interrupted()) yield break;
                }
            }

            // 3. Docked: 정박한 광차를 잠시 비춘다. 첫 관람 기록을 남긴다.
            if (!skipRequested)
            {
                CurrentPhase = Phase.Docked;
                MarkSeen();
                if (!begun) yield break;
                float dockedAt = Time.time;
                while (!skipRequested && Time.time - dockedAt < timing.dockHold)
                {
                    yield return null;
                    if (Interrupted()) yield break;
                }
            }

            if (skipRequested)
            {
                // 건너뛰기: 암전 → (검은 화면에서) 정박 확정·카메라 즉시 복귀 → 암전·띠가 함께 걷힘 → 조작 반환.
                CurrentPhase = Phase.Skipping;
                Skips++;
                LastSkipped = true;
                if (heldUi != null) { heldUi.StartScreenFade(1f, active.skipFadeOut); fading = true; }
                float fadeAt = Time.time;
                while (Time.time - fadeAt < active.skipFadeOut)
                {
                    yield return null;
                    if (Interrupted()) yield break;
                }
                DisposeSequence();
                if (station.CurrentBerth == MineCartStation.Berth.Arriving) station.CompleteArrival();
                MarkSeen();
                if (!begun) yield break;
                BeginSnapBack();
                yield return null;   // 이 프레임의 Brain 갱신이 방 카메라로 끊어 바꾼다.
                FinishSnapBack();
                if (heldUi != null) heldUi.StartScreenFade(0f, active.skipFadeIn);
                letterbox?.Release(active.skipFadeIn);
                letterbox = null;
                float revealAt = Time.time;
                while (Time.time - revealAt < active.skipFadeIn)
                {
                    yield return null;
                    if (Interrupted()) yield break;
                }
            }
            else
            {
                // 4. Closing: 방 카메라로 EaseInOut 블렌드, 띠는 블렌드가 끝날 때 다 걷히게 걷는다. 조작은 블렌드가 끝난 뒤 돌려준다(D56).
                CurrentPhase = Phase.Closing;
                if (callCamera != null) callCamera.Priority = -1;
                float closeAt = Time.time;
                float releaseAt = Mathf.Max(0f, timing.blendOut - active.letterboxOut);
                while (true)
                {
                    if (letterbox != null && Time.time - closeAt >= releaseAt)
                    {
                        letterbox.Release(active.letterboxOut);
                        letterbox = null;
                    }
                    if (Time.time - closeAt >= timing.blendOut) break;
                    yield return null;
                    if (Interrupted()) yield break;
                }
                for (float settle = 0f; settle < BlendSettleLimit && BrainBlending(); settle += Time.unscaledDeltaTime) yield return null;
            }
            normalEnd = true;
        }
        finally
        {
            routine = null;
            if (!normalEnd && abortReason == null)
            {
                // 안쪽(실행자) 예외로 빠져나왔다. 예외 자체는 Unity가 남긴다.
                abortReason = "예외";
                Aborts++;
                LastAbort = abortReason;
            }
            Cleanup(abortReason != null);
        }
    }

    private bool ReadyToStart()
    {
        if (station == null) return false;
        var oldLobby = OldLobbyRoom.Find();
        var menu = oldLobby != null ? oldLobby.Menu : null;
        if (menu != null && menu.IsOpen) return false;
        var ui = UIManager.Instance;
        if (ui != null && ui.HasActiveInputUI) return false;
        var transition = RoomTransitionManager.Instance;
        if (transition != null && transition.IsTransitioning) return false;
        var ride = MineCartTransitRide.Instance;
        if (ride != null)
        {
            if (ride.IsRiding) return false;
            if (ride.IsBusy) ride.SettleDeparture();   // 귀환 뒤 갱도로 떠나던 빈 광차를 먼저 정리한다.
        }
        var player = Player;
        if (player == null || player.Health == null || player.Health.IsDead) return false;
        // 입력을 막으면 Player는 중력도 멈춰 그 자리에 선다. 공중에 뜨지 않도록 바닥을 디딘 뒤에 시작한다.
        if (!player.IsGrounded) return false;
        var own = OwnRoom;
        return own == null || RoomManager.Instance == null || RoomManager.Instance.CurrentRoom == own;
    }

    // 재생 중 감시(보루 — 입력이 막혀 있어 정상 경로로는 생기지 않는다). 끊어야 하면 이유를 남기고 true.
    private bool Interrupted()
    {
        if (!begun) return true;   // 이미 Abort로 정리됐다(이유는 Abort가 남겼다).
        string reason = null;
        var transition = RoomTransitionManager.Instance;
        if (transition != null && transition.IsTransitioning) reason = "방 전환";
        else
        {
            var player = Player;
            if (player == null || player.Health == null || player.Health.IsDead) reason = "Player 없음·사망";
        }
        if (reason == null) return false;
        abortReason = reason;
        Aborts++;
        LastAbort = reason;
        Debug.LogWarning($"[MineCartCallCutscene] 컷씬을 끊었습니다: {reason}", this);
        return true;
    }

    // 입력·HUD·능력·띠·건너뛰기 등록·카메라를 쥔다.
    private void Begin()
    {
        if (pauseRestorePending) ApplyPauseRestore();
        begun = true;
        CurrentPhase = Phase.Opening;
        openedAt = Time.time;
        OpenedFrame = Time.frameCount;
        Plays++;
        LastCut = CurrentCut;
        LastSkipped = false;
        LastDuration = 0f;

        heldUi = UIManager.Instance;
        if (heldUi != null)
        {
            heldUi.PushGameplayBlock();
            ownsBlock = true;
            previousPause = heldUi.PauseInputBlocked;
            heldUi.PauseInputBlocked = true;
            heldUi.HUDVisible(false);
        }
        var player = Player;
        if (player != null)
        {
            if (player.AbilityManager != null) player.AbilityManager.InterruptAllAbilities();
            player.Velocity = Vector2.zero;
            player.externalForce = Vector2.zero;
        }
        var prefab = active.letterboxPrefab;
        if (prefab == null)
        {
            var rules = DungeonRulesSO.Default;
            if (rules != null) prefab = rules.letterboxPrefab;
        }
        if (prefab != null) letterbox = CinematicLetterbox.Acquire(prefab, this);
        CinematicSkip.Register(this);
        playing = this;
        AimCamera();
        Started?.Invoke(this);
    }

    private void SyncPhase()
    {
        switch (station.ArrivalStep)
        {
            case MineCartStation.ArrivalStage.Signal: CurrentPhase = Phase.Signal; break;
            case MineCartStation.ArrivalStage.Approach: CurrentPhase = Phase.Approach; break;
            case MineCartStation.ArrivalStage.Braking: CurrentPhase = Phase.Braking; break;
            case MineCartStation.ArrivalStage.Docked: CurrentPhase = Phase.Docked; break;
        }
    }

    // 첫 관람 기록(전체·짧은 판을 끝까지 보았거나 건너뜀). 이미 있으면 저장하지 않는다.
    private void MarkSeen()
    {
        if (CurrentCut != Cut.Full && CurrentCut != Cut.Short) return;
        if (OldLobbyFlags.Has(OldLobbyFlags.MineCartCallSeen)) return;
        var data = DataManager.Instance;
        if (data != null) data.CompleteEvent(OldLobbyFlags.MineCartCallSeen);
    }

    private void DisposeSequence()
    {
        var running = sequence;
        sequence = null;
        if (running is IDisposable disposable) disposable.Dispose();
    }

    // ===================== 정리 =====================

    // 끝·건너뛰기·끊김 공통. 여러 번 불러도 같다. immediate면 카메라를 블렌드 없이 방 카메라로 돌린다.
    private void Cleanup(bool immediate)
    {
        if (cleaning || (!begun && CurrentPhase == Phase.Idle)) return;
        cleaning = true;
        try { CleanupCore(immediate); }
        finally { cleaning = false; }
    }

    private void CleanupCore(bool immediate)
    {
        bool wasBegun = begun;
        DisposeSequence();
        if (station != null && station.CurrentBerth == MineCartStation.Berth.Arriving) station.CompleteArrival();

        bool deferCut = false;
        if (callCamera != null)
        {
            callCamera.Priority = -1;
            if (immediate || !wasBegun)
            {
                if (immediate && wasBegun)
                {
                    var roomCamera = RoomCamera();
                    if (roomCamera != null) roomCamera.PreviousStateIsValid = false;
                    // 끊김: 이번 프레임의 Brain 갱신이 방 카메라로 끊어 바꾸도록 재정의(Cut)를 한 프레임 더 남긴다(꺼지는 중이면 바로 뗀다).
                    deferCut = blending && isActiveAndEnabled;
                }
                callCamera.gameObject.SetActive(false);
                viewOffAt = -1f;
            }
            else if (callCamera.gameObject.activeSelf) viewOffAt = Time.time + ViewOffGrace;
        }
        if (deferCut)
        {
            cutOut = true;
            cutRemovalFrame = Time.frameCount;
        }
        else
        {
            RemoveBlend();
            cutOut = false;
        }

        letterbox?.Dispose();
        letterbox = null;
        if (fading && UIManager.Instance != null) UIManager.Instance.StartScreenFade(0f, 0f);
        fading = false;

        if (heldUi != null)
        {
            if (ownsBlock) heldUi.PopGameplayBlock();
            // 건너뛰기 입력(Esc)을 소비한 프레임이면 일시정지 막기는 다음 프레임에 푼다(같은 프레임에 일시정지 메뉴가 열리지 않게).
            if (Time.frameCount == skipInputFrame && isActiveAndEnabled)
            {
                pauseRestorePending = true;
                pauseRestoreValue = previousPause;
            }
            else heldUi.PauseInputBlocked = previousPause;
            heldUi.HUDVisible(true);
        }
        ownsBlock = false;
        heldUi = null;

        CinematicSkip.Unregister(this);
        if (playing == this) playing = null;
        if (wasBegun) LastDuration = Time.time - openedAt;
        begun = false;
        skipRequested = false;
        CurrentPhase = Phase.Idle;
        CurrentCut = Cut.None;
        active = null;
        timing = null;
        plan = null;
        if (wasBegun) Finished?.Invoke(this, LastSkipped);
    }

    private void ApplyPauseRestore()
    {
        pauseRestorePending = false;
        if (UIManager.Instance != null) UIManager.Instance.PauseInputBlocked = pauseRestoreValue;
    }

    private void Update()
    {
        if (pauseRestorePending && Time.frameCount != skipInputFrame) ApplyPauseRestore();
        if (cutRemovalFrame >= 0 && Time.frameCount > cutRemovalFrame && !begun)
        {
            cutRemovalFrame = -1;
            RemoveBlend();
            cutOut = false;
        }
        if (viewOffAt >= 0f && Time.time >= viewOffAt)
        {
            viewOffAt = -1f;
            if (callCamera != null && !begun) callCamera.gameObject.SetActive(false);
        }
        if (!SkipAvailable) return;
        // 컷씬 동안 PauseInputBlocked이고 맨 위 UI가 없어 UIManager가 Esc를 소비하지 않고 넘긴다(일시정지 메뉴는 열리지 않는다).
        if (InputManager.Pressed(Button.Escape) || InputManager.MenuCancelPressed())
        {
            skipInputFrame = Time.frameCount;
            RequestSkip();
        }
    }

    // 컷씬 도중 방·정거장이 꺼지면 코루틴이 그대로 멈추므로(finally가 돌지 않는다) 여기서 되돌린다. 광차는 정박으로 확정한다.
    private void OnDisable()
    {
        if (IsPending || IsPlaying) Abort("비활성화");
        if (pauseRestorePending) ApplyPauseRestore();
        viewOffAt = -1f;
        if (callCamera != null) callCamera.gameObject.SetActive(false);
        cutRemovalFrame = -1;
        RemoveBlend();
        cutOut = false;
    }

    private void OnDestroy()
    {
        RemoveBlend();
        CinematicSkip.Unregister(this);
        if (playing == this) playing = null;
    }

    // ===================== 카메라 =====================

    /// <summary>컷씬 화면 중심(정박대 + viewFromDock을 방 카메라 상자에 렌즈·화면비로 가둔 값). 렌즈 = viewLens(0이면 방 렌즈).</summary>
    public Vector2 ViewCenter()
    {
        var settings = active != null ? active : Settings;
        var roomCamera = RoomCamera();
        float lens = settings != null && settings.viewLens > 0f ? settings.viewLens
            : roomCamera != null ? roomCamera.Lens.OrthographicSize : 7f;
        Vector2 offset = settings != null ? settings.viewFromDock : new Vector2(-3.7f, 4f);
        Vector2 dockPoint = station != null ? station.DockPoint : (Vector2)transform.position;
        return RoomClamped(dockPoint + offset, lens);
    }

    /// <summary>
    /// 광차가 방 카메라 밖에서 출발하는 최소 대기 거리(칸) = 방 카메라 상자 오른쪽 − 정박대 x + 광차 반 차체(car.HalfLength) + .5.
    /// 방 카메라 상자(Confiner의 BoxCollider2D)나 광차가 없으면 −1. Edit 모드에서도 쓸 수 있다.
    /// </summary>
    public float MinimumHoldDistance()
    {
        var target = station != null ? station : GetComponent<MineCartStation>();
        if (target == null || target.Car == null || !TryGetCameraBox(out var box)) return -1f;
        return MineCartCallCutsceneSO.MinimumHoldDistance(box.xMax, target.DockPoint.x, target.Car.HalfLength);
    }

    /// <summary>방 카메라 상자(방 VCam Confiner의 BoxCollider2D, 월드 좌표). 없으면 false.</summary>
    public bool TryGetCameraBox(out Rect box)
    {
        var roomCamera = RoomCamera();
        var confiner = roomCamera != null ? roomCamera.GetComponent<CinemachineConfiner2D>() : null;
        if (confiner != null && confiner.BoundingShape2D is BoxCollider2D collider)
        {
            box = WorldRect(collider);
            return true;
        }
        box = default;
        return false;
    }

    private CinemachineCamera RoomCamera()
    {
        var own = OwnRoom;
        if (own != null && own.VirtualCamera != null) return own.VirtualCamera;
        var current = RoomManager.Instance != null ? RoomManager.Instance.CurrentRoom : null;
        return current != null ? current.VirtualCamera : null;
    }

    // 방 렌즈를 복사한 전용 카메라를 정거장·갱도 입구에 두고 우선순위를 올린다(D50 — 들어가는 블렌드는 EaseInOut blendIn).
    private void AimCamera()
    {
        if (callCamera == null) return;
        var roomCamera = RoomCamera();
        if (roomCamera != null) callCamera.Lens = roomCamera.Lens;
        var lens = callCamera.Lens;
        if (active.viewLens > 0f) lens.OrthographicSize = active.viewLens;
        callCamera.Lens = lens;
        Vector2 dockPoint = station != null ? station.DockPoint : (Vector2)transform.position;
        Vector2 center = RoomClamped(dockPoint + active.viewFromDock, lens.OrthographicSize);
        float z = roomCamera != null ? roomCamera.transform.position.z : -20f;
        callCamera.transform.position = new Vector3(center.x, center.y, z);
        callCamera.Priority = active.cameraPriority;
        blendInTime = timing.blendIn;
        blendOutTime = timing.blendOut;
        cutOut = false;
        cutRemovalFrame = -1;
        InstallBlend();
        viewOffAt = -1f;
        callCamera.gameObject.SetActive(true);
        callCamera.PreviousStateIsValid = false;
    }

    // 건너뛰기: 화면이 검은 동안 방 카메라로 끊어 바꾼다(블렌드 재정의 = Cut, 방 카메라는 감쇠 없이 제자리).
    private void BeginSnapBack()
    {
        var roomCamera = RoomCamera();
        if (roomCamera != null) roomCamera.PreviousStateIsValid = false;
        if (callCamera == null) return;
        cutOut = true;
        callCamera.Priority = -1;
        // Cinemachine 3은 우선순위 재정렬을 vcam의 Update에서야 하므로(코루틴은 그 뒤에 돈다) 우선순위만 내리면 이번 프레임 Brain 갱신이 바꾸지 못한다.
        // 그러면 다음 프레임 FinishSnapBack이 Cut 재정의를 뗀 뒤에 일반 블렌드로 바뀐다 — 화면이 검은 동안 바로 꺼서 이번 갱신이 Cut으로 바꾸게 한다.
        callCamera.gameObject.SetActive(false);
        viewOffAt = -1f;
    }

    private void FinishSnapBack()
    {
        var brain = Brain();
        if (brain != null && brain.IsBlending) brain.ActiveBlend = null;   // 남은 블렌드가 있으면 끝낸다(검은 화면 동안).
        if (callCamera != null) callCamera.gameObject.SetActive(false);
        viewOffAt = -1f;
        RemoveBlend();
        cutOut = false;
    }

    private static CinemachineBrain Brain()
    {
        var main = Camera.main;
        return main != null ? main.GetComponent<CinemachineBrain>() : null;
    }

    private static bool BrainBlending()
    {
        var brain = Brain();
        return brain != null && brain.IsBlending;
    }

    private void InstallBlend()
    {
        if (blending) return;
        CinemachineCore.GetBlendOverride += BlendOverride;
        blending = true;
    }

    private void RemoveBlend()
    {
        if (!blending) return;
        CinemachineCore.GetBlendOverride -= BlendOverride;
        blending = false;
    }

    private CinemachineBlendDefinition BlendOverride(ICinemachineCamera from, ICinemachineCamera to, CinemachineBlendDefinition blend, UnityEngine.Object owner)
    {
        if (callCamera == null) return blend;
        if (ReferenceEquals(to, callCamera))
            return new CinemachineBlendDefinition(CinemachineBlendDefinition.Styles.EaseInOut, Mathf.Max(.01f, blendInTime));
        if (ReferenceEquals(from, callCamera))
            return cutOut
                ? new CinemachineBlendDefinition(CinemachineBlendDefinition.Styles.Cut, 0f)
                : new CinemachineBlendDefinition(CinemachineBlendDefinition.Styles.EaseInOut, Mathf.Max(.01f, blendOutTime));
        return blend;
    }

    // 방 카메라 상자에 렌즈·화면비로 가둔 중심(MineCartTransitRide.RoomClamped와 같은 식 — 이동 장치 파일을 덜 건드리려고 따로 둔다).
    private Vector2 RoomClamped(Vector2 point, float lens)
    {
        if (!TryGetCameraBox(out var area)) return point;
        var view = Camera.main;
        float halfHeight = lens, halfWidth = lens * (view != null ? view.aspect : 16f / 9f);
        float x = area.width > halfWidth * 2f ? Mathf.Clamp(point.x, area.xMin + halfWidth, area.xMax - halfWidth) : area.center.x;
        float y = area.height > halfHeight * 2f ? Mathf.Clamp(point.y, area.yMin + halfHeight, area.yMax - halfHeight) : area.center.y;
        return new Vector2(x, y);
    }

    // Collider.bounds는 물리 동기화보다 늦을 수 있어 Transform·offset·size로 계산한다(회전 없는 상자).
    private static Rect WorldRect(BoxCollider2D box)
    {
        var t = box.transform;
        Vector2 center = t.TransformPoint(box.offset);
        Vector2 size = Vector2.Scale(box.size, new Vector2(Mathf.Abs(t.lossyScale.x), Mathf.Abs(t.lossyScale.y)));
        return new Rect(center - size * .5f, size);
    }
}
