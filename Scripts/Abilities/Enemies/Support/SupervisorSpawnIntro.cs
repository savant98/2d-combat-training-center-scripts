using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// 보스 Supervisor(감독관) 전용 등장 연출(2026-12-21 적 검수 1차 SV-spawn — "톱니를 돌리면서 천장에서 나타나서 착지").
// - 이 컴포넌트가 있으면 EnemySpawnController가 기본 장치 연출(빔·운반·상승) 대신 이것을 쓴다(IEnemyCustomSpawn → 전용 분류).
// - 루트(모터·판정 위치)는 움직이지 않는다. 생성 Freeze 동안(충돌체 꺼짐·무적·AI 멈춤) Model만 위로 올렸다가 내린다(그림 전용).
// - 출현선 = 루트 위 천장 아래면(모터 위쪽 질의 — 통과 발판 제외, 몸 폭 안 여러 곳 중 가장 낮은 곳)과 카메라 위 끝 중 낮은 쪽.
//   출현선 위 그림은 SpriteMask로 자른다. 같은 자리의 다른 적 Mask와 섞이지 않게 연출 동안만 Sorting Group으로 묶는다.
// - 체인 속도·추진기는 SupervisorRig.SetPresentation으로 정한다: 하강 동안 톱니가 빨리 돌고 추진기가 아래로 분사하며 감속한다.
// - 착지: 착지 피드백(먼지·소리·흔들림), 추진기 한 번 세게 점화, 작게 튀었다 내려앉는다. 칼날 자세(숨은 동안 들어 올림 → 착지 때 아래로 휘청 →
//   대기 자세)는 Supervisor_Spawn Clip이 같은 시간표로 맡는다(Freeze 때 Animator가 Spawn 상태).
// - 실행 순서 240: Animator 뒤, SupervisorRig(250)·연결 사슬(260)·대비 선(300) 앞 — 뒤 단계가 옮긴 Model 위치를 본다.
[DefaultExecutionOrder(240)]
[DisallowMultipleComponent]
public sealed class SupervisorSpawnIntro : MonoBehaviour, IEnemyCustomSpawn
{
    [SerializeField] private EnemyController controller;
    [SerializeField] private SupervisorRig rig;
    [Tooltip("출현선 아래만 보이게 하는 Mask(루트 자식 — Model 밖, 평소 꺼 둠)")]
    [SerializeField] private SpriteMask ceilingMask;
    [Tooltip("착지 피드백(먼지·소리·흔들림). 루트 아래 바닥에서 재생한다")]
    [SerializeField] private FeedbackDataSO landFeedback;

    [Header("Timeline (초) — Supervisor_Spawn Clip과 같은 시간표")]
    [Tooltip("숨은 채 톱니·추진기를 돌리는 시간")]
    [SerializeField, Min(0f)] private float preTime = .15f;
    [Tooltip("출현선에서 바닥까지 내려오는 시간")]
    [SerializeField, Min(.1f)] private float descentTime = 1.2f;
    [Tooltip("착지 뒤 튀었다 내려앉는 시간")]
    [SerializeField, Min(0f)] private float reboundTime = .28f;
    [Tooltip("내려앉은 뒤 칼날이 자리를 잡는 시간")]
    [SerializeField, Min(0f)] private float settleTime = .37f;

    [Header("Descent")]
    [Tooltip("몸 아래 끝·위 끝(루트 기준 y, 대기 자세)")]
    [SerializeField] private Vector2 bodySpanY = new(-1.62f, 3.08f);
    [Tooltip("천장을 재는 x 위치(루트 기준). 가장 낮은 천장을 출현선으로 쓴다")]
    [SerializeField] private float[] ceilingProbeX = { -3f, 0f, 3f };
    [SerializeField, Min(1f)] private float ceilingProbeDistance = 40f;
    [Tooltip("천장도 카메라도 없을 때 몸 아래 끝에서 출현선까지 높이")]
    [SerializeField, Min(1f)] private float fallbackHeight = 12f;
    [Tooltip("내려오는 거리 한도(최소·최대 칸)")]
    [SerializeField] private Vector2 heightRange = new(4f, 40f);
    [Tooltip("착지 순간 내려오는 속도(칸/초)")]
    [SerializeField, Min(0f)] private float touchdownSpeed = 3f;
    [Tooltip("착지 뒤 튀어 오르는 높이(칸)")]
    [SerializeField, Min(0f)] private float reboundHeight = .14f;

    [Header("Mechanism")]
    [Tooltip("하강 동안 체인 속도(칼날 체인 이빨/초 · 연결 사슬 롤러/초)")]
    [SerializeField] private Vector2 spinSpeed = new(22f, 46f);
    [Tooltip("하강 동안 추진기 세기(출현 → 착지 직전)")]
    [SerializeField] private Vector2 descentThrust = new(.55f, 1.25f);
    [Tooltip("착지 순간 추진기 점화 세기")]
    [SerializeField, Min(0f)] private float touchdownKick = 1.8f;

    private readonly List<Renderer> buffer = new();
    private readonly List<Renderer> masked = new();
    private readonly List<SpriteMaskInteraction> savedMasks = new();
    private SortingGroup isolation;
    private bool isolationOwned;
    private Transform model;
    private Vector3 modelRest;
    private bool resolved;
    private bool playing;
    private float offset;
    private int stepFrame;

    public bool IsPlaying => playing;
    public int PlayCount { get; private set; }
    public bool Landed { get; private set; }
    /// <summary>지금 Model을 올린 높이(칸). 연출 밖이면 0</summary>
    public float Offset => playing ? offset : 0f;
    public float EmergenceLineY { get; private set; }
    public float StartHeight { get; private set; }
    public float TouchdownTime => preTime + descentTime;
    public float TotalTime => preTime + descentTime + reboundTime + settleTime;
    public int MaskedCount => masked.Count;
    public bool IsIsolated => isolationOwned && isolation != null && isolation.enabled;

    private void Awake() => Resolve();

    private void Resolve()
    {
        if (controller == null) controller = GetComponent<EnemyController>();
        if (rig == null) rig = GetComponent<SupervisorRig>();
        if (resolved || controller == null || controller.model == null) return;
        model = controller.model.transform;
        modelRest = model.localPosition;
        resolved = true;
    }

    private void OnDisable() => Finish();

    public void ResetCustomSpawn() => Finish();

    public void CompleteCustomSpawnInstantly()
    {
        Resolve();
        Finish();
    }

    public IEnumerator PlayCustomSpawn()
    {
        Resolve();
        if (model == null) yield break;
        Begin();
        try
        {
            float elapsed = 0f;
            while (playing && elapsed < TotalTime)
            {
                Evaluate(elapsed);
                stepFrame = Time.frameCount;
                yield return null;
                elapsed += Time.deltaTime;
            }
        }
        finally
        {
            Finish();
        }
    }

    private void LateUpdate()
    {
        if (!playing) return;
        // 연출 코루틴이 정리 없이 멈추면(소유자 중단) 모습을 되돌린다.
        if (Time.frameCount - stepFrame > 2) { Finish(); return; }
        ApplyOffset();
        HoldMask();
    }

    private void Begin()
    {
        Finish();
        playing = true;
        Landed = false;
        PlayCount++;
        stepFrame = Time.frameCount;

        Vector3 root = transform.position;
        float bottom = root.y + bodySpanY.x;
        float top = root.y + bodySpanY.y;
        float line = float.PositiveInfinity;
        if (controller != null && controller.Motor != null)
            foreach (float x in ceilingProbeX)
            {
                var hit = controller.Motor.RaycastEnvironment(new Vector2(root.x + x, root.y), Vector2.up, ceilingProbeDistance);
                if (hit.collider != null && hit.distance > 0f) line = Mathf.Min(line, hit.point.y);
            }
        var cam = Camera.main;
        if (cam != null && cam.orthographic) line = Mathf.Min(line, cam.transform.position.y + cam.orthographicSize);
        if (float.IsInfinity(line)) line = bottom + fallbackHeight;
        line = Mathf.Max(line, top + .05f);
        float height = Mathf.Clamp(line - bottom + .1f, heightRange.x, Mathf.Max(heightRange.x, heightRange.y));
        // 한도에 걸려 시작 자리가 출현선보다 낮으면 출현선을 내려 처음부터 숨긴다.
        line = Mathf.Min(line, bottom + height - .1f);
        EmergenceLineY = line;
        StartHeight = height;
        offset = height;

        MaskRenderers();
        Isolate(true);
        if (ceilingMask != null) ceilingMask.enabled = true;
        ApplyOffset();
        HoldMask();
        if (rig != null) rig.SetPresentation(spinSpeed, 0f, Vector2.down);
    }

    private void Evaluate(float elapsed)
    {
        float touchdown = TouchdownTime;
        if (elapsed < preTime)
        {
            offset = StartHeight;
            if (rig != null) rig.SetPresentation(spinSpeed, descentThrust.x * Mathf.Clamp01(elapsed / preTime), Vector2.down);
        }
        else if (elapsed < touchdown)
        {
            float p = Mathf.Clamp01((elapsed - preTime) / descentTime);
            offset = Descent(p);
            if (rig != null) rig.SetPresentation(spinSpeed, Mathf.Lerp(descentThrust.x, descentThrust.y, p * p), Vector2.down);
        }
        else
        {
            if (!Landed) Touchdown();
            float k = reboundTime > 0f ? (elapsed - touchdown) / reboundTime : 1f;
            offset = k < 1f ? reboundHeight * Mathf.Sin(Mathf.PI * k) : 0f;
        }
        ApplyOffset();
        HoldMask();
    }

    // 출현선을 뚫고 나올 때 가장 빠르고 바닥에는 touchdownSpeed로 닿는다: y(p) = (H - vT)(1 - p)^3 + vT(1 - p).
    private float Descent(float p)
    {
        float vt = touchdownSpeed * descentTime;
        float q = 1f - p;
        return (StartHeight - vt) * q * q * q + vt * q;
    }

    private void Touchdown()
    {
        Landed = true;
        if (rig != null)
        {
            rig.SetPresentation(rig.IdleSpeed, 0f, Vector2.down);
            rig.KickThrusters(touchdownKick, 0f);
        }
        if (landFeedback == null || FeedbackPlayer.Instance == null) return;
        Vector3 root = transform.position;
        float floorY = root.y + bodySpanY.x;
        if (controller != null && controller.Motor != null)
        {
            var hit = controller.Motor.RaycastFloorBelow(new Vector2(root.x, floorY), .5f, 3f);
            if (hit.collider != null) floorY = hit.point.y;
        }
        FeedbackPlayer.Instance.PlayExact(landFeedback, new Vector3(root.x, floorY, root.z), Quaternion.identity, controller);
    }

    private void Finish()
    {
        bool wasPlaying = playing;
        playing = false;
        offset = 0f;
        if (wasPlaying && model != null) model.localPosition = modelRest;
        if (ceilingMask != null) ceilingMask.enabled = false;
        RestoreRenderers();
        Isolate(false);
        if (wasPlaying && rig != null) rig.ClearPresentation();
    }

    private void ApplyOffset()
    {
        if (model == null) return;
        var parent = model.parent;
        float scale = parent != null ? Mathf.Abs(parent.lossyScale.y) : 1f;
        model.localPosition = modelRest + Vector3.up * (offset / Mathf.Max(1e-4f, scale));
    }

    // Mask 위 변을 출현선에 둔다. 루트는 생성 Freeze 동안 움직이지 않아 화면 보간(FixedMotionBody) 보정을 하지 않는다
    // (풀에서 꺼내 옮긴 첫 프레임의 보간 값은 지난 자리라, PioneerRig처럼 보정하면 그 프레임에 Mask가 그만큼 어긋난다).
    private void HoldMask()
    {
        if (ceilingMask == null) return;
        var t = ceilingMask.transform;
        float half = ceilingMask.sprite != null
            ? ceilingMask.sprite.bounds.extents.y * Mathf.Abs(t.lossyScale.y)
            : Mathf.Abs(t.lossyScale.y) * .5f;
        t.position = new Vector3(transform.position.x, EmergenceLineY - half, t.position.z);
    }

    private void MaskRenderers()
    {
        RestoreRenderers();
        if (model == null) return;
        model.GetComponentsInChildren(true, buffer);
        foreach (var r in buffer)
        {
            SpriteMaskInteraction before;
            switch (r)
            {
                case SpriteRenderer s: before = s.maskInteraction; s.maskInteraction = SpriteMaskInteraction.VisibleInsideMask; break;
                case ParticleSystemRenderer p: before = p.maskInteraction; p.maskInteraction = SpriteMaskInteraction.VisibleInsideMask; break;
                case TrailRenderer tr: before = tr.maskInteraction; tr.maskInteraction = SpriteMaskInteraction.VisibleInsideMask; break;
                case LineRenderer lr: before = lr.maskInteraction; lr.maskInteraction = SpriteMaskInteraction.VisibleInsideMask; break;
                default: continue;
            }
            masked.Add(r);
            savedMasks.Add(before);
        }
        buffer.Clear();
    }

    private void RestoreRenderers()
    {
        for (int i = 0; i < masked.Count; i++)
        {
            if (masked[i] == null) continue;
            var interaction = savedMasks[i];
            switch (masked[i])
            {
                case SpriteRenderer s: s.maskInteraction = interaction; break;
                case ParticleSystemRenderer p: p.maskInteraction = interaction; break;
                case TrailRenderer tr: tr.maskInteraction = interaction; break;
                case LineRenderer lr: lr.maskInteraction = interaction; break;
            }
        }
        masked.Clear();
        savedMasks.Clear();
    }

    // 본체 그림이 가장 많은 층, 그 층에서 가장 낮은 순서로 묶는다(같은 층의 Player가 앞에 남게). 이미 켜진 묶음은 건드리지 않는다.
    private void Isolate(bool on)
    {
        if (!on)
        {
            if (isolation != null && isolationOwned) isolation.enabled = false;
            isolationOwned = false;
            return;
        }
        if (isolation == null)
        {
            isolation = GetComponent<SortingGroup>();
            if (isolation == null)
            {
                isolation = gameObject.AddComponent<SortingGroup>();
                isolation.enabled = false;
            }
        }
        if (isolation.enabled) return;
        var layers = new Dictionary<int, int>();
        foreach (var r in masked)
            if (r is SpriteRenderer && r != null)
                layers[r.sortingLayerID] = layers.TryGetValue(r.sortingLayerID, out int n) ? n + 1 : 1;
        int layer = 0, best = -1;
        foreach (var pair in layers)
            if (pair.Value > best) { best = pair.Value; layer = pair.Key; }
        int order = int.MaxValue;
        foreach (var r in masked)
            if (r is SpriteRenderer && r != null && r.sortingLayerID == layer) order = Mathf.Min(order, r.sortingOrder);
        isolation.sortingLayerID = layer;
        isolation.sortingOrder = order == int.MaxValue ? 0 : order;
        isolation.enabled = true;
        isolationOwned = true;
    }
}
