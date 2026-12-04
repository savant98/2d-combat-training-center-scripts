using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 서버 → 출구 문 변신(연구소 2차, 2026-12-01 사용자 지적 10 — DESIGN_V2 §3.2). DungeonPropExitGate Variant(LabServerGate.prefab) 루트에
/// PropExitGate·PropServerCore와 함께 붙는다. 기본은 서버 모습(하우징 닫힘·코어는 서버 가운데 아래 바닥 받침 위)이고, 출구 해금 연출이 시작되면
/// (PropExitGate.State.Unlocking — 모든 전투 구역 제압 뒤 컷씬 또는 Player가 홀에서 본다) 다음 순서로 문이 된다
/// (2026-12-04 사용자 — '코어는 서버 중앙 아래에 있다가, 위로 올라와서 서버와 합체하며 문으로 변신', 기계적 Animation과 소리):
/// ① 표시등 흰 깜박임 + 바닥 받침 집게가 바깥으로 젖혀짐(unclampTime, 회전만) + 고정 해제 소리·증기
/// → ② 가위형 리프트가 펴지며 코어를 꼭대기 요람까지 밀어 올림(riseTime, 막대 회전·이동만 — 크기 늘이기 없음) + 리프트 소리
/// → ③ 요람에 닿으면 꼭대기 집게 2개가 닫혀 코어를 문 위에 결합(dockTime) + 결합 소리·불꽃·흔들림
/// → ④ 리프트가 다시 접히고(lowerTime) housingDelay 뒤 하우징이 좌우로 미끄러져 벽 속으로(housingTime, 이동만) + 시작 소리·증기, 코어 빛은 dockedLight로 낮아짐
/// → ⑤ 하우징이 다 열리면 문(PropExitGate의 볼트·봉인·문짝 연출 — 그때까지 HoldSequence로 기다리게 한다)이 열리고 끝 소리·진동.
/// 도착 모드(다음 던전 시작 방)·이미 열린 문은 문 모습(코어 결합·하우징 열림)으로 바로 선다(도착 모드는 서버를 숨긴다).
/// 같은 루트의 부품만 IDungeonPropPart를 받으므로(DungeonProp.Parts) 자식 부품에 생성·반환을 넘겨준다.
/// 3차(2026-12-01): 서버 옆 수신기(귀환 터널)를 지웠다 — 원격 방어로 바뀜(DESIGN_V3 §3.2).
/// 자식: Server/Housing/Left·Right, Server/Core, Server/CoreBase/JawL·JawR, Server/Lift/S{단}A·B·Platform, Server/Latches/Left·Right,
/// Effects/TransformBurst, Effects/DoorReveal, Effects/LiftSteam, Effects/DockSparks(없는 부품은 건너뛴다 — 옛 Prefab 호환).
/// </summary>
[DisallowMultipleComponent]
public sealed class LabServerGate : MonoBehaviour, IDungeonPropPart
{
    public enum Form { Server, Transforming, Door }

    /// <summary>가위형 리프트 단 수(Prefab 부품 S0A·S0B ~ S3A·S3B와 같다).</summary>
    public const int LiftStages = 4;

    [SerializeField, Tooltip("변신 시작 — 하우징이 열릴 때(LabServerTransformStart)")] private FeedbackDataSO transformStartFeedback;
    [SerializeField, Tooltip("변신 끝 — 문이 열렸을 때(LabServerTransformEnd)")] private FeedbackDataSO transformEndFeedback;
    [SerializeField, Tooltip("코어 고정 해제 — 바닥 받침 집게가 젖혀질 때(LabCoreUnclamp)")] private FeedbackDataSO unclampFeedback;
    [SerializeField, Tooltip("코어 상승 — 가위형 리프트가 펴질 때(LabCoreLift)")] private FeedbackDataSO liftFeedback;
    [SerializeField, Tooltip("코어 결합 — 꼭대기 집게가 닫힐 때(LabCoreDock)")] private FeedbackDataSO dockFeedback;
    [SerializeField, Min(.05f), Tooltip("바닥 받침 집게가 젖혀지는 시간(초)")] private float unclampTime = .35f;
    [SerializeField, Min(.1f), Tooltip("코어가 바닥에서 꼭대기 요람까지 올라가는 시간(초)")] private float riseTime = 1.7f;
    [SerializeField, Min(.05f), Tooltip("꼭대기 집게가 닫히는 시간(초) — 결합 소리의 '찰-칵'(0.14·0.19초)에 맞춰 짧게 물린다")] private float dockTime = .2f;
    [SerializeField, Min(.1f), Tooltip("빈 리프트가 다시 접히는 시간(초)")] private float lowerTime = .8f;
    [SerializeField, Min(0f), Tooltip("결합 뒤 하우징이 움직이기 시작할 때까지(초)")] private float housingDelay = .25f;
    [SerializeField, Min(.05f), Tooltip("하우징이 열리는 시간(초)")] private float housingTime = .7f;
    [SerializeField, Min(0f), Tooltip("왼쪽 하우징이 미끄러지는 거리(칸)")] private float leftTravel = .9f;
    [SerializeField, Min(0f), Tooltip("오른쪽 하우징이 미끄러지는 거리(칸)")] private float rightTravel = 1.4f;
    [SerializeField, Tooltip("바닥 받침 위 코어 중심(루트 기준 — Prefab 생성 도구가 맞춘다)")] private Vector2 coreRest = new Vector2(0f, -1.62f);
    [SerializeField, Tooltip("꼭대기 요람에 결합한 코어 중심(루트 기준)")] private Vector2 coreDock = new Vector2(0f, 4.52f);
    [SerializeField, Min(.1f), Tooltip("코어 몸체 반지름(리프트 상판 위에 얹힌 높이)")] private float coreRadius = .62f;
    [SerializeField, Tooltip("리프트 바닥(받침 윗면) 높이(루트 기준)")] private float liftBase = -2.7f;
    [SerializeField, Min(.1f), Tooltip("리프트 막대 길이(칸)")] private float liftBarLength = 2f;
    [SerializeField, Min(.01f), Tooltip("리프트 상판 두께(칸)")] private float platformThickness = .12f;
    [SerializeField, Tooltip("바닥 받침 집게가 젖혀지는 각도(도 — 왼쪽 +, 오른쪽 −)")] private float jawOpenAngle = 55f;
    [SerializeField, Tooltip("꼭대기 집게가 열려 있는 각도(도 — 왼쪽 +, 오른쪽 −, 결합하면 0)")] private float latchOpenAngle = 60f;
    [SerializeField, Range(0f, 1f), Tooltip("결합한 뒤 코어 빛 세기(문의 동력 — 0이면 꺼짐)")] private float dockedLight = .45f;
    [SerializeField, Min(1f), Tooltip("문이 끝내 열리지 않아도 변신을 마치는 한도(초)")] private float finishLimit = 12f;

    private PropExitGate gate;
    private PropServerCore core;
    private Transform housingLeft, housingRight, coreNode, serverNode, jawLeft, jawRight, latchLeft, latchRight, platform;
    private readonly Transform[] barsA = new Transform[LiftStages], barsB = new Transform[LiftStages];
    private Vector3 homeLeft, homeRight;
    private ParticleSystem burst, reveal, liftSteam, dockSparks;
    private readonly List<IDungeonPropPart> childParts = new List<IDungeonPropPart>();
    private Form form = Form.Server;
    private float time;
    private bool unclamped, lifted, docked, started, released, hiddenForArrival, cached;

    public Form CurrentForm => form;
    /// <summary>변신을 시작한 뒤 흐른 시간(검사용).</summary>
    public float TransformTime => time;
    /// <summary>하우징 열림(0~1, 검사용).</summary>
    public float HousingOpen { get; private set; }
    /// <summary>코어 상승(0 바닥 받침 ~ 1 꼭대기 요람, 검사용).</summary>
    public float CoreRaised { get; private set; }
    /// <summary>가위형 리프트 펴짐(0 접힘 ~ 1 요람까지, 검사용).</summary>
    public float LiftExtended { get; private set; }
    /// <summary>꼭대기 집게 닫힘(0 열림 ~ 1 결합, 검사용).</summary>
    public float LatchClosed { get; private set; }
    /// <summary>바닥 받침 집게 젖혀짐(0 고정 ~ 1 열림, 검사용).</summary>
    public float JawOpen { get; private set; }
    /// <summary>코어가 요람에 결합한 시각(변신 시작 기준 초, 아직이면 −1 — 검사용).</summary>
    public float DockedAt { get; private set; } = -1f;
    /// <summary>문 연출(볼트·봉인·문짝)을 풀어 준 시각(변신 시작 기준 초, 아직이면 −1 — 검사용).</summary>
    public float ReleasedAt { get; private set; } = -1f;
    /// <summary>변신 전체 예상 시간(문 연출 시작까지, 초).</summary>
    public float ReleaseTime => DockStart + dockTime + housingDelay + housingTime;
    // 이전 이름 호환(검사용): 코어가 '가라앉음' 대신 올라가 결합한다 — 결합 정도를 돌려준다.
    public float CoreSunk => LatchClosed;

    private float RiseStart => unclampTime;
    private float DockStart => unclampTime + riseTime;
    private float LowerStart => DockStart + dockTime;
    private float HousingStart => LowerStart + housingDelay;

    private void Awake() => Cache();

    private void OnDisable() => ReleaseDoor();

    private void Cache()
    {
        if (cached) return;
        cached = true;
        gate = GetComponent<PropExitGate>();
        core = GetComponent<PropServerCore>();
        serverNode = LabPropSettings.Find(transform, "Server");
        housingLeft = LabPropSettings.Find(transform, "Server/Housing/Left");
        housingRight = LabPropSettings.Find(transform, "Server/Housing/Right");
        coreNode = LabPropSettings.Find(transform, "Server/Core");
        jawLeft = LabPropSettings.Find(transform, "Server/CoreBase/JawL");
        jawRight = LabPropSettings.Find(transform, "Server/CoreBase/JawR");
        latchLeft = LabPropSettings.Find(transform, "Server/Latches/Left");
        latchRight = LabPropSettings.Find(transform, "Server/Latches/Right");
        platform = LabPropSettings.Find(transform, "Server/Lift/Platform");
        for (int i = 0; i < LiftStages; i++)
        {
            barsA[i] = LabPropSettings.Find(transform, $"Server/Lift/S{i}A");
            barsB[i] = LabPropSettings.Find(transform, $"Server/Lift/S{i}B");
        }
        if (housingLeft != null) homeLeft = housingLeft.localPosition;
        if (housingRight != null) homeRight = housingRight.localPosition;
        burst = Particles("Effects/TransformBurst");
        reveal = Particles("Effects/DoorReveal");
        liftSteam = Particles("Effects/LiftSteam");
        dockSparks = Particles("Effects/DockSparks");
        // 루트가 아닌 자식의 부품. 루트 부품은 DungeonProp이 직접 부른다.
        foreach (var part in GetComponentsInChildren<IDungeonPropPart>(true))
            if (part is Component c && c.gameObject != gameObject) childParts.Add(part);
    }

    private ParticleSystem Particles(string path)
    {
        var node = LabPropSettings.Find(transform, path);
        return node != null ? node.GetComponent<ParticleSystem>() : null;
    }

    public void OnPropSpawned(DungeonProp prop)
    {
        Cache();
        SetServerForm();
        foreach (var part in childParts) SafeCall(() => part.OnPropSpawned(prop));
        // 풀에서 꺼낸 직후 SetArrivalSealed·SetProgress가 같은 프레임에 오므로, 첫 그리기 전에 Update가 모습을 맞춘다.
    }

    public void OnPropReturning(DungeonProp prop)
    {
        foreach (var part in childParts) SafeCall(() => part.OnPropReturning(prop));
        ReleaseDoor();
        if (core != null) core.SetTransforming(false, 1f);
    }

    private void Update()
    {
        if (!cached || gate == null) return;
        var state = gate.CurrentState;
        if (gate.IsArrival)
        {
            if (form != Form.Door || !hiddenForArrival) SetDoorForm(true);
            return;
        }
        bool doorState = state == PropExitGate.State.Open || state == PropExitGate.State.Entering || state == PropExitGate.State.Entered
            || state == PropExitGate.State.Closing || state == PropExitGate.State.Sealed;
        switch (form)
        {
            case Form.Server:
                if (state == PropExitGate.State.Unlocking) Begin();
                else if (doorState) SetDoorForm(false);
                break;
            case Form.Transforming:
                Step(Time.deltaTime, state);
                break;
            case Form.Door:
                // 진행이 처음으로 되돌려졌으면(같은 개체를 다시 세움 등) 서버로 돌아간다.
                if (state == PropExitGate.State.Locked) SetServerForm();
                break;
        }
    }

    private void Begin()
    {
        form = Form.Transforming;
        time = 0f;
        unclamped = lifted = docked = started = released = false;
        DockedAt = ReleasedAt = -1f;
        // 문(볼트·봉인·문짝)은 코어가 결합하고 하우징이 열릴 때까지 기다린다.
        if (gate != null) gate.HoldSequence = true;
        if (core != null)
        {
            core.Retire(false);
            core.SetTransforming(true, 1f);
        }
    }

    private void Step(float dt, PropExitGate.State state)
    {
        time += dt;
        Vector3 coreWorld = coreNode != null ? coreNode.position : transform.position;
        // ① 바닥 받침 집게가 젖혀짐(회전만) + 고정 해제 소리·증기.
        if (!unclamped)
        {
            unclamped = true;
            if (liftSteam != null) liftSteam.Play(true);
            LabFeedback.Play(unclampFeedback, coreWorld);
        }
        float jaw = Ease(Mathf.Clamp01(time / unclampTime));
        // ② 가위형 리프트가 펴지며 코어를 꼭대기 요람까지 밀어 올림.
        float rise = Mathf.Clamp01((time - RiseStart) / riseTime);
        if (!lifted && time >= RiseStart)
        {
            lifted = true;
            LabFeedback.Play(liftFeedback, coreWorld);
        }
        // ③ 요람에 닿으면 꼭대기 집게가 닫혀 결합.
        float latch = Ease(Mathf.Clamp01((time - DockStart) / dockTime));
        if (!docked && time >= DockStart)
        {
            docked = true;
            DockedAt = time;
            Vector3 dockWorld = transform.TransformPoint(coreDock);
            if (dockSparks != null) dockSparks.Play(true);
            LabFeedback.Play(dockFeedback, dockWorld);
        }
        // ④ 빈 리프트가 다시 접힘(결합 뒤) — 집게는 마지막 30%에 다시 닫힌다.
        float lower = Mathf.Clamp01((time - LowerStart) / lowerTime);
        float lift = time < LowerStart ? Ease(rise) : 1f - Ease(lower);
        if (time >= LowerStart) jaw = 1f - Ease(Mathf.Clamp01((lower - .7f) / .3f));
        PoseCore(Ease(rise));
        PoseLift(lift);
        PoseJaws(jaw);
        PoseLatches(latch);
        // 하우징 열림(이동만) — 결합 뒤 housingDelay부터.
        float h = Mathf.Clamp01((time - HousingStart) / housingTime);
        if (!started && time >= HousingStart)
        {
            started = true;
            if (burst != null) burst.Play(true);
            LabFeedback.Play(transformStartFeedback, transform.position + Vector3.up * 3f);
        }
        PoseHousing(Ease(h));
        // 코어 빛: 결합하면서 문의 동력 세기로 낮아진다.
        float fade = docked ? Mathf.Lerp(1f, dockedLight, Ease(Mathf.Clamp01((time - DockStart) / (dockTime + housingDelay + housingTime)))) : 1f;
        if (core != null) core.SetTransforming(true, fade);
        // ⑤ 하우징이 다 열리면 문 연출(볼트·봉인·문짝)을 풀어 준다.
        if (!released && h >= 1f)
        {
            released = true;
            ReleasedAt = time;
            if (gate != null) gate.HoldSequence = false;
            if (reveal != null) reveal.Play(true);
        }
        // 문이 열렸으면(PropExitGate가 볼트·봉인·문짝을 끝냄) 끝. 문이 끝내 열리지 않아도 한도에서 마친다.
        bool opened = state == PropExitGate.State.Open || state == PropExitGate.State.Entering || state == PropExitGate.State.Entered;
        if ((released && lower >= 1f && opened) || time >= finishLimit)
        {
            LabFeedback.Play(transformEndFeedback, transform.position + Vector3.up * 3f);
            form = Form.Door;
            ReleaseDoor();
            PoseCore(1f);
            PoseLift(0f);
            PoseJaws(0f);
            PoseLatches(1f);
            PoseHousing(1f);
            if (core != null) core.SetTransforming(false, dockedLight);
        }
    }

    private void SetServerForm()
    {
        form = Form.Server;
        time = 0f;
        unclamped = lifted = docked = started = released = false;
        DockedAt = ReleasedAt = -1f;
        hiddenForArrival = false;
        ReleaseDoor();
        if (serverNode != null && !serverNode.gameObject.activeSelf) serverNode.gameObject.SetActive(true);
        PoseHousing(0f);
        PoseCore(0f);
        PoseLift(0f);
        PoseJaws(0f);
        PoseLatches(0f);
        if (core != null) core.SetTransforming(false, 1f);
        foreach (var ps in new[] { burst, reveal, liftSteam, dockSparks })
            if (ps != null) ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
    }

    // 문 모습으로 바로(연출 없음 — 코어 결합·리프트 접힘·하우징 열림). arrival이면 서버를 숨긴다(다음 던전 시작 방의 도착 문 — 그냥 연구동 문).
    private void SetDoorForm(bool arrival)
    {
        form = Form.Door;
        hiddenForArrival = arrival;
        ReleaseDoor();
        PoseHousing(1f);
        PoseCore(1f);
        PoseLift(0f);
        PoseJaws(0f);
        PoseLatches(1f);
        if (core != null)
        {
            core.Retire(true);
            core.SetTransforming(false, dockedLight);
        }
        if (serverNode != null && serverNode.gameObject.activeSelf == arrival) serverNode.gameObject.SetActive(!arrival);
    }

    // 문 연출 대기를 푼다(풀 반환·비활성화·모습 바로 맞춤 — 문이 서 버리지 않게).
    private void ReleaseDoor()
    {
        if (gate != null) gate.HoldSequence = false;
    }

    private void PoseHousing(float t)
    {
        HousingOpen = t;
        if (housingLeft != null) housingLeft.localPosition = homeLeft + Vector3.left * leftTravel * t;
        if (housingRight != null) housingRight.localPosition = homeRight + Vector3.right * rightTravel * t;
    }

    // 코어: 바닥 받침(0) → 꼭대기 요람(1). 상승 동안은 리프트 상판 위에 얹혀 함께 움직인다(같은 높이 식).
    private void PoseCore(float t)
    {
        CoreRaised = t;
        if (coreNode == null) return;
        var local = (Vector3)Vector2.Lerp(coreRest, coreDock, t);
        local.z = coreNode.localPosition.z;
        coreNode.localPosition = ParentLocal(coreNode, local);
    }

    // 가위형 리프트(단 LiftStages개): 펴짐 t의 상판 윗면 = 코어 바닥(코어 높이 식과 같다). 단 높이 h = L sin θ로 막대 각도를 정한다 — 막대 길이는 그대로(회전·이동만).
    private void PoseLift(float t)
    {
        LiftExtended = t;
        float restTop = coreRest.y - coreRadius, dockTop = coreDock.y - coreRadius;
        float top = Mathf.Lerp(restTop, dockTop, t);
        float stage = Mathf.Max(.02f, (top - platformThickness - liftBase) / LiftStages);
        float angle = Mathf.Asin(Mathf.Clamp(stage / liftBarLength, 0f, .999f)) * Mathf.Rad2Deg;
        for (int i = 0; i < LiftStages; i++)
        {
            float y = liftBase + stage * (i + .5f);
            PoseBar(barsA[i], new Vector2(coreRest.x, y), angle);
            PoseBar(barsB[i], new Vector2(coreRest.x, y), -angle);
        }
        if (platform != null)
        {
            var local = new Vector3(coreRest.x, liftBase + stage * LiftStages + platformThickness * .5f, platform.localPosition.z);
            platform.localPosition = ParentLocal(platform, local);
        }
    }

    private void PoseBar(Transform bar, Vector2 rootPoint, float angle)
    {
        if (bar == null) return;
        var local = new Vector3(rootPoint.x, rootPoint.y, bar.localPosition.z);
        bar.localPosition = ParentLocal(bar, local);
        bar.localRotation = Quaternion.Euler(0f, 0f, angle);
    }

    private void PoseJaws(float t)
    {
        JawOpen = t;
        if (jawLeft != null) jawLeft.localRotation = Quaternion.Euler(0f, 0f, jawOpenAngle * t);
        if (jawRight != null) jawRight.localRotation = Quaternion.Euler(0f, 0f, -jawOpenAngle * t);
    }

    // 꼭대기 집게: 0 = 열림(바깥으로 latchOpenAngle), 1 = 닫혀 코어를 잡음.
    private void PoseLatches(float closed)
    {
        LatchClosed = closed;
        float a = latchOpenAngle * (1f - closed);
        if (latchLeft != null) latchLeft.localRotation = Quaternion.Euler(0f, 0f, a);
        if (latchRight != null) latchRight.localRotation = Quaternion.Euler(0f, 0f, -a);
    }

    // 루트 기준 점 → 부품 부모 기준 점(부모가 루트 바로 아래가 아니어도 — Server·Lift 묶음 원점이 0이 아니어도 맞게).
    private Vector3 ParentLocal(Transform node, Vector3 rootLocal)
    {
        var parent = node.parent;
        if (parent == null || parent == transform) return rootLocal;
        var p = parent.InverseTransformPoint(transform.TransformPoint(new Vector3(rootLocal.x, rootLocal.y, 0f)));
        return new Vector3(p.x, p.y, rootLocal.z);
    }

    private static float Ease(float t) => t * t * (3f - 2f * t);

    private static void SafeCall(System.Action action)
    {
        try { action(); }
        catch (System.Exception e) { Debug.LogException(e); }
    }
}
