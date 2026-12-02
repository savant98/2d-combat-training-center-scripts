using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 서버 → 출구 문 변신(연구소 2차, 2026-12-01 사용자 지적 10 — DESIGN_V2 §3.2). DungeonPropExitGate Variant(LabServerGate.prefab) 루트에
/// PropExitGate·PropServerCore와 함께 붙는다. 기본은 서버 모습(하우징 닫힘·코어 위)이고, 출구 해금 연출이 시작되면
/// (PropExitGate.State.Unlocking — 모든 전투 구역 제압 뒤 Player가 홀에서 본다) 다음 순서로 문이 된다:
/// ① 표시등 주황 깜박임 → ② housingDelay 뒤 하우징이 좌우로 미끄러져 벽 속으로(housingTime, 이동만) + 증기·불꽃 + 시작 소리·진동
/// → ③ 코어가 가라앉으며 꺼짐(coreSinkTime, 이동만) + 빛 가루 → ④ 문(PropExitGate의 기존 볼트·봉인·문짝 연출)이 열리면 끝 소리·진동.
/// 도착 모드(다음 던전 시작 방)·이미 열린 문은 문 모습으로 바로 선다(도착 모드는 서버를 숨긴다).
/// 같은 루트의 부품만 IDungeonPropPart를 받으므로(DungeonProp.Parts) 자식 부품에 생성·반환을 넘겨준다.
/// 3차(2026-12-01): 서버 옆 수신기(귀환 터널)를 지웠다 — 원격 방어로 바뀜(DESIGN_V3 §3.2).
/// 자식: Server/Housing/Left·Right, Server/Core, Effects/TransformBurst, Effects/DoorReveal.
/// </summary>
[DisallowMultipleComponent]
public sealed class LabServerGate : MonoBehaviour, IDungeonPropPart
{
    public enum Form { Server, Transforming, Door }

    [SerializeField, Tooltip("변신 시작 — 하우징이 열릴 때(LabServerTransformStart)")] private FeedbackDataSO transformStartFeedback;
    [SerializeField, Tooltip("변신 끝 — 문이 열렸을 때(LabServerTransformEnd)")] private FeedbackDataSO transformEndFeedback;
    [SerializeField, Min(0f), Tooltip("경보 뒤 하우징이 움직이기 시작할 때까지(초)")] private float housingDelay = .25f;
    [SerializeField, Min(.05f), Tooltip("하우징이 열리는 시간(초)")] private float housingTime = .7f;
    [SerializeField, Min(.05f), Tooltip("코어가 가라앉는 시간(초)")] private float coreSinkTime = .5f;
    [SerializeField, Min(0f), Tooltip("왼쪽 하우징이 미끄러지는 거리(칸)")] private float leftTravel = .9f;
    [SerializeField, Min(0f), Tooltip("오른쪽 하우징이 미끄러지는 거리(칸)")] private float rightTravel = 1.4f;
    [SerializeField, Min(0f), Tooltip("코어가 가라앉는 깊이(칸)")] private float coreSink = .6f;
    [SerializeField, Min(1f), Tooltip("문이 끝내 열리지 않아도 변신을 마치는 한도(초)")] private float finishLimit = 8f;

    private PropExitGate gate;
    private PropServerCore core;
    private Transform housingLeft, housingRight, coreNode, serverNode;
    private Vector3 homeLeft, homeRight, homeCore;
    private ParticleSystem burst, reveal;
    private readonly List<IDungeonPropPart> childParts = new List<IDungeonPropPart>();
    private Form form = Form.Server;
    private float time;
    private bool started, revealed, hiddenForArrival, cached;

    public Form CurrentForm => form;
    /// <summary>변신을 시작한 뒤 흐른 시간(검사용).</summary>
    public float TransformTime => time;
    /// <summary>하우징 열림(0~1, 검사용).</summary>
    public float HousingOpen { get; private set; }
    /// <summary>코어 가라앉음(0~1, 검사용).</summary>
    public float CoreSunk { get; private set; }

    private void Awake() => Cache();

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
        if (housingLeft != null) homeLeft = housingLeft.localPosition;
        if (housingRight != null) homeRight = housingRight.localPosition;
        if (coreNode != null) homeCore = coreNode.localPosition;
        var b = LabPropSettings.Find(transform, "Effects/TransformBurst");
        burst = b != null ? b.GetComponent<ParticleSystem>() : null;
        var r = LabPropSettings.Find(transform, "Effects/DoorReveal");
        reveal = r != null ? r.GetComponent<ParticleSystem>() : null;
        // 루트가 아닌 자식의 부품. 루트 부품은 DungeonProp이 직접 부른다.
        foreach (var part in GetComponentsInChildren<IDungeonPropPart>(true))
            if (part is Component c && c.gameObject != gameObject) childParts.Add(part);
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
        started = revealed = false;
        if (core != null)
        {
            core.Retire(false);
            core.SetTransforming(true, 1f);
        }
    }

    private void Step(float dt, PropExitGate.State state)
    {
        time += dt;
        // ② 하우징 열림(이동만).
        float h = Mathf.Clamp01((time - housingDelay) / housingTime);
        if (!started && time >= housingDelay)
        {
            started = true;
            if (burst != null) burst.Play(true);
            LabFeedback.Play(transformStartFeedback, transform.position + Vector3.up * 3f);
        }
        PoseHousing(Ease(h));
        // ③ 코어 가라앉음(이동만) — 하우징이 다 열린 뒤.
        float c = Mathf.Clamp01((time - housingDelay - housingTime) / coreSinkTime);
        PoseCore(Ease(c));
        if (core != null) core.SetTransforming(c < 1f, 1f - c);
        if (!revealed && c >= 1f)
        {
            revealed = true;
            if (reveal != null) reveal.Play(true);
        }
        // ④ 문이 열렸으면(PropExitGate가 볼트·봉인·문짝을 끝냄) 끝. 문이 끝내 열리지 않아도 한도에서 마친다.
        bool opened = state == PropExitGate.State.Open || state == PropExitGate.State.Entering || state == PropExitGate.State.Entered;
        if ((c >= 1f && opened) || time >= finishLimit)
        {
            LabFeedback.Play(transformEndFeedback, transform.position + Vector3.up * 3f);
            form = Form.Door;
            if (core != null) core.SetTransforming(false, 0f);
        }
    }

    private void SetServerForm()
    {
        form = Form.Server;
        time = 0f;
        started = revealed = false;
        hiddenForArrival = false;
        if (serverNode != null && !serverNode.gameObject.activeSelf) serverNode.gameObject.SetActive(true);
        PoseHousing(0f);
        PoseCore(0f);
        if (core != null) core.SetTransforming(false, 1f);
        if (burst != null) burst.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        if (reveal != null) reveal.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
    }

    // 문 모습으로 바로(연출 없음). arrival이면 서버를 숨긴다(다음 던전 시작 방의 도착 문 — 그냥 연구동 문).
    private void SetDoorForm(bool arrival)
    {
        form = Form.Door;
        hiddenForArrival = arrival;
        PoseHousing(1f);
        PoseCore(1f);
        if (core != null)
        {
            core.Retire(true);
            core.SetTransforming(false, 0f);
        }
        if (serverNode != null && serverNode.gameObject.activeSelf == arrival) serverNode.gameObject.SetActive(!arrival);
    }

    private void PoseHousing(float t)
    {
        HousingOpen = t;
        if (housingLeft != null) housingLeft.localPosition = homeLeft + Vector3.left * leftTravel * t;
        if (housingRight != null) housingRight.localPosition = homeRight + Vector3.right * rightTravel * t;
    }

    private void PoseCore(float t)
    {
        CoreSunk = t;
        if (coreNode != null) coreNode.localPosition = homeCore + Vector3.down * coreSink * t;
    }

    private static float Ease(float t) => t * t * (3f - 2f * t);

    private static void SafeCall(System.Action action)
    {
        try { action(); }
        catch (System.Exception e) { Debug.LogException(e); }
    }
}
