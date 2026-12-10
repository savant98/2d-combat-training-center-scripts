using System;
using UnityEngine;

// 최종훈련(Summit 테마) 샘플 보관 장치(IDungeonObjectivePoint — 목표 레버와 같은 계약). footprint 4×6, 흰 대리석 받침 + 시안 상감 + 유리 원통 + 앰버 샘플 캡슐.
// - 템플릿에는 자리 표식(DungeonObjectiveSlot 4×6)만 두고, 목표가 배정된 슬롯에만 목표 SO(SampleObjectiveSO.PrefabFor)가 이 Prefab을 세운다.
//   세운 쪽(DungeonRoomStage)이 RoomId·Slot·Index를 채우고, 이미 집은 슬롯이면 SetCompleted(true, true)를 즉시 적용한다.
// - 방을 클리어하면 전원(SetRoomPowered) → 유리 덮개가 위로 미끄러져 머리 덮개 뒤로 들어가고 캡슐이 앰버로 맥동한다(Ready).
//   상호작용(↑)으로 집으면 IDungeonObjectiveHost.TryCompleteObjective로 요청하고, 받아들여지면 집게가 풀리고(회전) 캡슐이 떠올라 머리 덮개 안으로
//   들어가며 빛이 사라진 뒤 녹색 완료등이 켜진다. 마지막 샘플(출구 해금)이면 흔들림이 더 크다.
// - 상태: Locked(유리 닫힘·붉은 잠금등·캡슐 흐림) → Ready(유리 열림·앰버 준비등·캡슐 맥동) → Collecting(집게 풀림 → 캡슐 상승) → Done(빈 받침·녹색등).
// - 물리 질의 없음(거리 판정은 FacilityInteractPoint.InRange). 크기 변형 없음(이동·회전·밝기만 — 기계형 규칙). 소리는 기존 CC0 효과음을 생성 도구가 연결한다.
[DisallowMultipleComponent]
public sealed class PropSummitSamplePod : MonoBehaviour, IDungeonPropPart, IDungeonRoomPowered, IFacilityInteractTarget, IDungeonObjectivePoint,
    IDungeonObjectiveMarkerPoint, IFacilityHighlightSource, IFacilityBusy
{
    public enum State { Locked, Ready, Collecting, Done }

    [Header("움직임")]
    [SerializeField, Min(.05f), Tooltip("유리 덮개가 끝까지 열리거나 닫히는 시간(초).")] private float glassTime = .45f;
    [SerializeField, Tooltip("유리 덮개가 열릴 때 위로 미끄러지는 거리(칸 — 머리 덮개 뒤로 들어간다).")] private float glassTravel = 2.5f;
    [SerializeField, Min(.05f), Tooltip("집게가 풀리는 시간(초).")] private float unclampTime = .3f;
    [SerializeField, Tooltip("집게가 풀릴 때 회전(도). 짝수 번째 집게는 +, 홀수 번째는 −(둘 다 끝이 위로 젖혀진다).")] private float clampAngle = 35f;
    [SerializeField, Min(.05f), Tooltip("캡슐이 떠올라 머리 덮개 안으로 들어가는 시간(초).")] private float liftTime = .6f;
    [SerializeField, Tooltip("캡슐이 떠오르는 높이(칸 — 머리 덮개가 캡슐을 다 가리는 높이).")] private float liftHeight = 2f;
    [SerializeField, Min(.05f), Tooltip("완료 순간 녹색등이 번쩍였다 가라앉는 시간(초).")] private float flashTime = .9f;
    [SerializeField, Tooltip("Ready 캡슐 맥동 빠르기(라디안/초).")] private float pulseSpeed = 4f;

    [Header("흔들림(기존 FeedbackPlayer 경로 — DungeonObjectiveShake)")]
    [SerializeField, Min(0f), Tooltip("캡슐을 꺼낸 순간 임펄스 요청 세기.")] private float collectShake = .6f;
    [SerializeField, Min(0f), Tooltip("임펄스 지속 시간(초).")] private float collectShakeTime = .2f;
    [SerializeField, Min(1f), Tooltip("던전의 마지막 샘플(출구 해금)일 때 임펄스 배율.")] private float finalShakeScale = 1.3f;

    [Header("구성(생성 도구가 연결)")]
    [SerializeField, Tooltip("유리 덮개(이동만).")] private Transform glass;
    [SerializeField, Tooltip("샘플 캡슐(이동만).")] private Transform capsule;
    [SerializeField, Tooltip("캡슐을 잡은 집게(회전만, 0 = 왼쪽 · 1 = 오른쪽).")] private Transform[] clamps = Array.Empty<Transform>();
    [SerializeField, Tooltip("캡슐 앰버 발광.")] private Renderer[] capsuleGlow = Array.Empty<Renderer>();
    [SerializeField, Tooltip("캡슐 몸체(은색 마개 — 집은 뒤 숨김).")] private Renderer[] capsuleBody = Array.Empty<Renderer>();
    [SerializeField, Tooltip("캡슐 뒤 앰버 후광(Ready에서만 — 꺼 둔 채 저장).")] private Renderer[] halo = Array.Empty<Renderer>();
    [SerializeField, Tooltip("잠김 표시등(붉은 등 — 방 미클리어).")] private Renderer[] lockLamps = Array.Empty<Renderer>();
    [SerializeField, Tooltip("준비 표시등(앰버 등 — 집을 수 있음).")] private Renderer[] readyLamps = Array.Empty<Renderer>();
    [SerializeField, Tooltip("완료 표시등(녹색 등 — 집은 뒤).")] private Renderer[] doneLamps = Array.Empty<Renderer>();
    [SerializeField, Tooltip("시안 상감선(잠김이면 흐리게).")] private Renderer[] inlay = Array.Empty<Renderer>();
    [SerializeField, Tooltip("캡슐이 머리 덮개에 들어가는 순간 앰버 불꽃.")] private ParticleSystem collectBurst;
    [SerializeField] private FacilityInteractPoint interactPoint;
    [SerializeField, Tooltip("목표 UI 마커를 둘 자리(루트 기준, 장치 위).")] private Vector2 markerOffset = new Vector2(0f, 3.3f);

    [Header("효과(기존 효과음 재사용)")]
    [SerializeField, Tooltip("전원이 들어와 유리가 열릴 때.")] private SoundOptions openSound;
    [SerializeField, Tooltip("집기 시작(집게가 풀림 — 소리·작은 흔들림).")] private FeedbackDataSO collectFeedback;
    [SerializeField, Tooltip("캡슐이 떠오를 때.")] private SoundOptions liftSound;
    [SerializeField, Tooltip("캡슐을 꺼낸 뒤 완료음.")] private SoundOptions doneSound;

    private bool cached;
    private bool isLive;
    private bool powered;
    private bool completed;
    private bool finalSample;
    private bool lifting;
    private State state;
    private float open;            // 유리 열림(0 닫힘 ~ 1 열림)
    private float unclamp;         // 집게 풀림(0 ~ 1)
    private float lift;            // 캡슐 상승(0 ~ 1)
    private float collectTime;
    private float flash = -1f;     // 완료 빛 경과(음수면 없음)
    private float clock;
    private Vector3 glassHome, capsuleHome;
    private Quaternion[] clampHome = Array.Empty<Quaternion>();
    private FacilityLights capsuleLamp, bodyLamp, haloLamp, lockLamp, readyLamp, doneLamp, inlayLamp;

    public int RoomId { get; set; } = -1;
    public int Slot { get; set; } = -1;
    public int Index { get; set; } = -1;
    public bool IsCompleted => completed;
    public State CurrentState => state;
    public FacilityInteractPoint InteractPoint => interactPoint;
    /// <summary>목표 UI 마커 자리(월드, 장치 위 — IDungeonObjectiveMarkerPoint).</summary>
    public Vector3 MarkerPoint => transform.TransformPoint(markerOffset);
    /// <summary>키 안내가 지금 보이는지(UI 마커는 이때 숨긴다).</summary>
    public bool HintVisible => interactPoint != null && interactPoint.HintVisible;
    /// <summary>호스트에 완료를 요청한 횟수(검사용, 대여마다 0).</summary>
    public int Requests { get; private set; }
    /// <summary>유리 열림(0 닫힘 ~ 1 열림, 검사용).</summary>
    public float GlassOpen => open;
    /// <summary>캡슐 상승(0 ~ 1, 검사용).</summary>
    public float CapsuleLift => lift;
    /// <summary>캡슐을 꺼낸 순간 임펄스를 낸 횟수(FeedbackPlayer가 있을 때만 센다, 검사용).</summary>
    public int Impulses { get; private set; }
    /// <summary>마지막 임펄스 요청 세기(마지막 샘플이면 × finalShakeScale, 검사용).</summary>
    public float LastImpulse { get; private set; }
    /// <summary>이번 집기가 던전의 마지막 샘플이었는지(검사용).</summary>
    public bool WasFinal => finalSample;
    public bool FacilityReady => isLive && state == State.Ready && HostReady;
    private static bool HostReady => DungeonFacilityHost.Current is IDungeonObjectiveHost;
    /// <summary>집는 연출(집게 풀림 → 캡슐 상승)이 진행 중인지.</summary>
    public bool IsOperating => state == State.Collecting;
    /// <summary>IFacilityBusy: 집는 동안 크레인 직선·붙기를 막는다(레버 당김과 같은 규칙).</summary>
    public bool FacilityBusy => isLive && IsOperating;

    private void Awake() => Cache();

    private void Cache()
    {
        if (cached) return;
        cached = true;
        if (glass != null) glassHome = glass.localPosition;
        if (capsule != null) capsuleHome = capsule.localPosition;
        clampHome = new Quaternion[clamps.Length];
        for (int i = 0; i < clamps.Length; i++) clampHome[i] = clamps[i] != null ? clamps[i].localRotation : Quaternion.identity;
        capsuleLamp = new FacilityLights(capsuleGlow);
        bodyLamp = new FacilityLights(capsuleBody);
        haloLamp = new FacilityLights(halo);
        lockLamp = new FacilityLights(lockLamps);
        readyLamp = new FacilityLights(readyLamps);
        doneLamp = new FacilityLights(doneLamps);
        inlayLamp = new FacilityLights(inlay);
    }

    private void OnDisable()
    {
        // 집는 도중 꺼지면(관 통과로 방이 거둬짐) 완료는 이미 호스트에 적혔으므로 완료 모습으로 둔다(소리 없이).
        if (state == State.Collecting) { state = State.Done; unclamp = 1f; lift = 1f; lifting = false; }
        FacilityFeedback.Emit(collectBurst, false);
    }

    // ── 수명 ─────────────────────────────

    public void OnPropSpawned(DungeonProp prop)
    {
        Cache();
        isLive = true;
        RoomId = Slot = Index = -1;
        powered = false;
        completed = false;
        finalSample = false;
        lifting = false;
        state = State.Locked;
        open = 0f;
        unclamp = 0f;
        lift = 0f;
        collectTime = 0f;
        flash = -1f;
        clock = 0f;
        Requests = 0;
        Impulses = 0;
        LastImpulse = 0f;
        if (collectBurst != null) collectBurst.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        Apply();
    }

    public void OnPropReturning(DungeonProp prop)
    {
        isLive = false;
        lifting = false;
        if (glass != null) glass.localPosition = glassHome;
        if (capsule != null) capsule.localPosition = capsuleHome;
        for (int i = 0; i < clamps.Length; i++) if (clamps[i] != null) clamps[i].localRotation = clampHome[i];
        capsuleLamp?.Restore();
        bodyLamp?.Restore();
        haloLamp?.Restore();
        lockLamp?.Restore();
        readyLamp?.Restore();
        doneLamp?.Restore();
        inlayLamp?.Restore();
    }

    public void SetRoomPowered(bool on, bool instant)
    {
        Cache();
        bool was = powered;
        powered = on;
        if (completed) return;
        state = on ? State.Ready : State.Locked;
        if (instant) open = on ? 1f : 0f;
        if (on && !was && !instant) FacilityFeedback.Play(openSound, transform.position);
        Apply();
    }

    /// <summary>완료 모습을 적용한다(계약). instant면 연출 없이 바로(다시 세울 때 — 빈 받침), 아니면 집게가 풀리고 캡슐이 떠오르는 연출과 함께. 같은 값이면 아무 일도 없다.</summary>
    public void SetCompleted(bool done, bool instant)
    {
        Cache();
        if (done)
        {
            if (completed && (state == State.Collecting || state == State.Done) && !instant) return;
            completed = true;
            interactPoint?.HideHint();
            if (instant)
            {
                state = State.Done;
                open = 1f;
                unclamp = 1f;
                lift = 1f;
                lifting = false;
                flash = -1f;
                FacilityFeedback.Emit(collectBurst, false);
            }
            else
            {
                finalSample = IsFinalNow();
                state = State.Collecting;
                collectTime = 0f;
                unclamp = 0f;
                lift = 0f;
                lifting = false;
                FacilityFeedback.Play(collectFeedback, CapsuleCenter);
            }
        }
        else
        {
            completed = false;
            finalSample = false;
            lifting = false;
            state = powered ? State.Ready : State.Locked;
            unclamp = 0f;
            lift = 0f;
            flash = -1f;
            FacilityFeedback.Emit(collectBurst, false);
        }
        Apply();
    }

    // 호스트가 완료를 받아들인 뒤 진행이 다 찼으면 마지막 샘플(출구 해금). 진행 원본은 선택 인터페이스로만 읽는다(레버와 같은 규칙).
    private static bool IsFinalNow()
    {
        var host = DungeonFacilityHost.Current;
        if (host is IDungeonExitSource exit && exit.HasExit) return exit.ExitUnlocked;
        return host is IDungeonObjectiveSource source && source.HasObjective && source.ObjectiveTotal > 0 && source.ObjectiveDone >= source.ObjectiveTotal;
    }

    // ── 상호작용 ─────────────────────────────

    public bool ShowFacilityHint(PlayerController player, FacilityInteractPoint point)
        => isLive && state == State.Ready && powered && HostReady && FacilityAccess.CanUseObjective(player) && player.IsGrounded;

    public void FacilityInteract(PlayerController player, FacilityInteractPoint point)
    {
        if (!TryCollect(player)) point?.Reject();
    }

    /// <summary>샘플을 집는다(상호작용 키와 같은 경로, 검사에서도 쓴다). 호스트가 완료를 받아들이면 true.</summary>
    public bool TryCollect(PlayerController player)
    {
        Cache();
        if (!isLive || state != State.Ready || !powered || !isActiveAndEnabled) return false;
        if (!FacilityAccess.CanUseObjective(player)) return false;
        if (!(DungeonFacilityHost.Current is IDungeonObjectiveHost host)) return false;
        Requests++;
        if (!host.TryCompleteObjective(this)) return false;
        // 계약: 받아들여지면 실물이 완료 모습을 적용한다(호스트가 먼저 불렀다면 SetCompleted가 같은 값이라 다시 하지 않는다).
        SetCompleted(true, false);
        return true;
    }

    private Vector3 CapsuleCenter => capsule != null ? capsule.position : transform.position;

    // ── 표시 ─────────────────────────────

    private void Update()
    {
        if (!isLive) return;
        float dt = Time.deltaTime;
        clock += dt;
        open = Mathf.MoveTowards(open, state == State.Locked ? 0f : 1f, dt / glassTime);
        if (state == State.Collecting) StepCollect(dt);
        if (flash >= 0f)
        {
            flash += dt;
            if (flash >= flashTime) flash = -1f;
        }
        Apply();
    }

    // 집게가 풀린 뒤(unclampTime) 캡슐이 떠올라(liftTime) 머리 덮개 안으로 들어가면 끝.
    private void StepCollect(float dt)
    {
        collectTime += dt;
        unclamp = Mathf.Clamp01(collectTime / unclampTime);
        if (collectTime < unclampTime) return;
        if (!lifting)
        {
            lifting = true;
            FacilityFeedback.Play(liftSound, CapsuleCenter);
        }
        lift = Mathf.Clamp01((collectTime - unclampTime) / liftTime);
        if (lift >= 1f) Finish();
    }

    // 캡슐을 꺼냈다: 앰버 불꽃·임펄스(마지막 샘플은 더 크게)·완료음 → 녹색 완료등.
    private void Finish()
    {
        state = State.Done;
        lifting = false;
        flash = 0f;
        FacilityFeedback.Burst(collectBurst, 24);
        LastImpulse = collectShake * (finalSample ? finalShakeScale : 1f);
        if (DungeonObjectiveShake.Impulse(LastImpulse, collectShakeTime, CapsuleCenter)) Impulses++;
        FacilityFeedback.Play(doneSound, transform.position);
    }

    private void Apply()
    {
        float o = open * open * (3f - 2f * open);
        if (glass != null) glass.localPosition = glassHome + Vector3.up * (glassTravel * o);
        float u = unclamp * unclamp * (3f - 2f * unclamp);
        for (int i = 0; i < clamps.Length; i++)
            if (clamps[i] != null) clamps[i].localRotation = clampHome[i] * Quaternion.Euler(0f, 0f, (i % 2 == 0 ? 1f : -1f) * clampAngle * u);
        // 캡슐은 처음 천천히, 끝에서 빠르게 빨려 올라간다(이동만, 크기 변형 없음).
        if (capsule != null) capsule.localPosition = capsuleHome + Vector3.up * (liftHeight * lift * lift);

        bool host = HostReady;
        float wave = Mathf.Sin(clock * pulseSpeed);
        float capsuleLevel, haloLevel;
        switch (state)
        {
            case State.Ready:
                capsuleLevel = host ? 1.6f + .4f * wave : .8f;
                haloLevel = host ? .65f + .3f * wave : 0f;
                break;
            case State.Collecting:
                capsuleLevel = 2.1f * (1f - lift);
                haloLevel = 1.1f * (1f - lift);
                break;
            case State.Done:
                capsuleLevel = 0f;
                haloLevel = 0f;
                break;
            default:
                capsuleLevel = .35f;
                haloLevel = 0f;
                break;
        }
        capsuleLamp?.Set(capsuleLevel);
        haloLamp?.Set(haloLevel);
        bodyLamp?.Set(state == State.Done ? 0f : 1f);
        lockLamp?.Set(state == State.Locked ? .8f + .25f * Mathf.Sin(clock * 2.4f) : 0f);
        float readyLevel = state == State.Ready ? (host ? 1.1f + .35f * wave : .3f)
            : state == State.Collecting ? (Mathf.Repeat(clock, .14f) < .07f ? 1.5f : .5f) : 0f;
        readyLamp?.Set(readyLevel);
        float burst = flash >= 0f ? 1f - flash / flashTime : 0f;
        doneLamp?.Set(state == State.Done ? 1.1f + .8f * burst : 0f);
        inlayLamp?.Set(state == State.Locked ? .45f : state == State.Collecting ? 1.3f : 1f);
    }
}
