using System.Collections.Generic;
using System.Reflection;
using Unity.Cinemachine;
using UnityEngine;

/// <summary>
/// 추격전 카메라. Pioneer 결투(BossDuelFraming)처럼 Player와 보스 머리를 한 화면에 담도록 멀어지고, 기본 줌보다 가까워지지는 않는다.
/// 추격전이라 더한 것: 달아날 앞길을 함께 담고(다 안 들어오면 머리보다 먼저), 가까워질 때는 느리게 움직이며,
/// 통로를 꿰뚫는 구간에서는 드나드는 머리 대신 그 자리의 높이 전체를 담는다.
/// 공통 프레이밍(PlayerCameraFraming) 바로 뒤, 카메라 범위 보정 앞에서 위치와 줌을 정한다.
/// </summary>
[DisallowMultipleComponent]
public sealed class DestroyerChaseFraming : CinemachineExtension
{
    private const float FarthestZoom = 12f, ZoomOutTime = 0.5f, ZoomInTime = 2.4f, MoveTime = 0.2f, MoveSpeed = 26f, BlendTime = 0.5f;
    /// <summary>담는 것 둘레의 여백, 앞길의 길이와 폭.</summary>
    private const float MarginX = 2.5f, MarginY = 1.5f, Ahead = 7f, AheadHalfX = 0.5f, AheadHalfY = 1.2f, AheadMarginX = 1.6f, AheadMarginY = 1f;
    private const float PlayerHalf = 0.75f, PlayerEdgeX = 2.2f, PlayerEdgeY = 1.7f;
    /// <summary>머리는 드릴 뿌리 근처를 중심으로 담는다. 최대 줌의 이만큼보다 멀면 담으려 하지 않는다.</summary>
    private const float HeadReach = 2.4f, HeadHalf = 1.4f, HeadNear = 1.45f, HeadStay = 1.6f;
    private const float LensStep = 0.03f;

    private static readonly PropertyInfo ExtensionsProperty =
        typeof(CinemachineVirtualCameraBase).GetProperty("Extensions", BindingFlags.Instance | BindingFlags.NonPublic);

    private Transform room;
    private DestroyerChaseSimulation sim;
    private DestroyerChaseBossRig rig;
    private CinemachineConfiner2D confiner;
    private CinemachineImpulseListener shake;
    private float shakeGain = 1f, shownLens = -1f;
    private int lastFrame = -10;
    private bool cut = true, headNear;
    private float weight, headBlend, spanBlend, spanBottom, spanTop, zoom, zoomVelocity;
    private Vector2 focus, focusVelocity;
    private Rect head;

    /// <summary>진행하는 동안만 켠다.</summary>
    public bool Active { get; set; }
    /// <summary>지금 내보낸 화면 세로의 절반(칸).</summary>
    public float Zoom => zoom;
    /// <summary>보스 머리를 화면에 담고 있는지.</summary>
    public bool HoldsHead => headNear;

    public void Configure(Transform roomRoot, DestroyerChaseSimulation simulation, DestroyerChaseBossRig bossRig)
    {
        room = roomRoot;
        sim = simulation;
        rig = bossRig;
    }

    /// <summary>자리가 한꺼번에 바뀌었을 때(시작, 되돌아옴): 다음 프레임에 바로 그 자리를 보여 준다.</summary>
    public void Cut() => cut = true;

    protected override void Awake()
    {
        base.Awake();
        confiner = GetComponent<CinemachineConfiner2D>();
        shake = GetComponent<CinemachineImpulseListener>();
        if (shake != null) shakeGain = shake.Gain;
    }

    private void OnDisable() => Release();

    protected override void OnDestroy()
    {
        Release();
        base.OnDestroy();
    }

    private void Release()
    {
        if (shake != null) shake.Gain = shakeGain;
        weight = 0f;
        cut = true;
    }

    protected override void ConnectToVcam(bool connect)
    {
        base.ConnectToVcam(connect);
        if (!connect || ComponentOwner == null || ExtensionsProperty?.GetValue(ComponentOwner) is not List<CinemachineExtension> list || !list.Remove(this)) return;
        int framing = list.FindIndex(extension => extension is PlayerCameraFraming);
        list.Insert(framing >= 0 ? framing + 1 : 0, this);
    }

    public override void ForceCameraPosition(CinemachineVirtualCameraBase vcam, Vector3 pos, Quaternion rot) => cut = true;

    public override void OnTargetObjectWarped(CinemachineVirtualCameraBase vcam, Transform target, Vector3 positionDelta)
    {
        base.OnTargetObjectWarped(vcam, target, positionDelta);
        cut = true;
    }

    protected override void PostPipelineStageCallback(CinemachineVirtualCameraBase vcam, CinemachineCore.Stage stage, ref CameraState state, float deltaTime)
    {
        if (stage != CinemachineCore.Stage.Body || sim == null || !state.Lens.Orthographic) return;
        PlayerController player = GameManager.Instance != null ? GameManager.Instance.Player : null;
        if (player == null || (!Active && weight <= 0f)) return;
        float nearest = state.Lens.OrthographicSize;
        // 같은 프레임에 이 VCam 갱신이 또 오면 상태를 더 진행하지 않고 같은 화면을 다시 놓는다.
        if (Time.frameCount != lastFrame) Advance(player, state.Lens.Aspect, nearest, deltaTime);
        float w = Mathf.SmoothStep(0f, 1f, weight);
        state.RawPosition = Vector3.Lerp(state.RawPosition, new Vector3(focus.x, focus.y, state.RawPosition.z), w);
        LensSettings lens = state.Lens;
        lens.OrthographicSize = Mathf.Lerp(nearest, zoom, w);
        state.Lens = lens;
        Show(lens.OrthographicSize, nearest);
    }

    // Confiner2D는 줌이 바뀐 것을 스스로 알지 못한다. 화면 진동은 월드 칸 단위라, 멀어진 만큼 키워 화면에서 같은 크기로 보이게 한다.
    private void Show(float size, float nearest)
    {
        if (confiner != null && Mathf.Abs(size - shownLens) >= LensStep)
        {
            shownLens = size;
            confiner.InvalidateLensCache();
        }
        if (shake != null) shake.Gain = shakeGain * size / nearest;
    }

    private void Advance(PlayerController player, float aspect, float nearest, float deltaTime)
    {
        bool snap = cut || deltaTime < 0f || Time.frameCount > lastFrame + 2;
        lastFrame = Time.frameCount;
        cut = false;
        float dt = snap ? 0f : deltaTime;
        FixedMotionBody.GetPresentationPose(player.transform, out Vector3 world, out _);
        Vector2 body = room.InverseTransformPoint(world);

        Frame(body, aspect, nearest, dt, snap, out Vector2 target, out float wanted);
        target = room.TransformPoint(target);
        weight = snap ? Active ? 1f : 0f : Mathf.MoveTowards(weight, Active ? 1f : 0f, dt / BlendTime);
        if (snap)
        {
            focus = target;
            zoom = wanted;
            focusVelocity = Vector2.zero;
            zoomVelocity = 0f;
        }
        else if (dt > 0f)
        {
            zoom = Mathf.Max(nearest, Mathf.SmoothDamp(zoom, wanted, ref zoomVelocity, wanted < zoom ? ZoomInTime : ZoomOutTime, Mathf.Infinity, dt));
            focus = Vector2.SmoothDamp(focus, target, ref focusVelocity, MoveTime, MoveSpeed, dt);
        }
        // Player는 언제나 화면 안에 둔다.
        float limitX = zoom * aspect - PlayerEdgeX, limitY = zoom - PlayerEdgeY;
        Vector2 at = world, off = focus - at;
        if (Mathf.Abs(off.x) > limitX) (focus.x, focusVelocity.x) = (at.x + Mathf.Clamp(off.x, -limitX, limitX), 0f);
        if (Mathf.Abs(off.y) > limitY) (focus.y, focusVelocity.y) = (at.y + Mathf.Clamp(off.y, -limitY, limitY), 0f);
    }

    // ------------------------------------------------------------------ 담을 범위(방 좌표)

    private void Frame(Vector2 body, float aspect, float nearest, float dt, bool snap, out Vector2 center, out float wanted)
    {
        float farthest = Mathf.Max(nearest, FarthestZoom);
        float Need(Rect r) => Mathf.Max((r.width + 2f * MarginX) / (2f * aspect), r.height * 0.5f + MarginY);
        Rect must = Rect.MinMaxRect(body.x - PlayerHalf, body.y - PlayerHalf, body.x + PlayerHalf, body.y + PlayerHalf);
        if (sim.Phase == ChasePhase.Run)
        {
            ChasePoint ahead = sim.Track.Route.At(System.Math.Min(sim.Track.Route.Length, sim.Progress + Ahead));
            must = Union(must, Around(new Vector2((float)ahead.x, (float)ahead.y), AheadHalfX, AheadHalfY));
        }

        Rect all = must;
        ChaseSequenceData data = sim.Sequence != null && sim.Sequence.Index >= 0 ? sim.SequenceData(sim.Sequence.Index) : null;
        bool inSpan = data != null && data.viewTop > data.viewBottom && body.y > data.viewBottom && body.y < data.viewTop + 1;
        if (inSpan) (spanBottom, spanTop) = ((float)data.viewBottom, (float)data.viewTop);
        float span = Ease(ref spanBlend, inSpan, dt, snap);
        if (span > 0f) all = Mix(all, Rect.MinMaxRect(body.x, spanBottom, body.x, spanTop), span);

        bool near = false;
        if (!sim.Boss.hidden)
        {
            Vector2 at = rig.Pose.MouthAt(HeadReach);
            if (span > 0f) at.y = Mathf.Lerp(at.y, Mathf.Clamp(at.y, spanBottom, spanTop), span);
            Rect found = Around(at, HeadHalf, HeadHalf * (1f - span));
            near = Need(Union(all, found)) < farthest * (headNear ? HeadStay : HeadNear);
            if (near) head = found;
        }
        headNear = near;
        float held = Ease(ref headBlend, near, dt, snap);
        if (held > 0f) all = Mix(all, head, held);

        wanted = Mathf.Clamp(Need(all), nearest, farthest);
        float half = Mathf.Max(wanted, snap ? wanted : zoom);
        center = new Vector2(
            Keep(all.center.x, must.xMin, must.xMax, body.x, half * aspect, AheadMarginX, MarginX),
            Keep(all.center.y, must.yMin, must.yMax, body.y, half, AheadMarginY, MarginY));
    }

    /// <summary>가운데를 잡되, 앞길이 화면에 남게 하고 그보다 먼저 Player가 화면에 남게 민다.</summary>
    private static float Keep(float middle, float min, float max, float body, float half, float aheadMargin, float bodyMargin)
    {
        float reach = half - aheadMargin;
        float at = max - min > 2f * reach ? body : Mathf.Clamp(middle, max - reach, min + reach);
        reach = half - bodyMargin;
        return PlayerHalf > reach ? body : Mathf.Clamp(at, body + PlayerHalf - reach, body - PlayerHalf + reach);
    }

    private static float Ease(ref float amount, bool on, float dt, bool snap)
    {
        amount = snap ? on ? 1f : 0f : Mathf.MoveTowards(amount, on ? 1f : 0f, dt / BlendTime);
        return Mathf.SmoothStep(0f, 1f, amount);
    }

    private static Rect Around(Vector2 at, float halfX, float halfY) => Rect.MinMaxRect(at.x - halfX, at.y - halfY, at.x + halfX, at.y + halfY);

    private static Rect Union(Rect a, Rect b) =>
        Rect.MinMaxRect(Mathf.Min(a.xMin, b.xMin), Mathf.Min(a.yMin, b.yMin), Mathf.Max(a.xMax, b.xMax), Mathf.Max(a.yMax, b.yMax));

    private static Rect Mix(Rect a, Rect b, float k)
    {
        Rect u = Union(a, b);
        return Rect.MinMaxRect(Mathf.Lerp(a.xMin, u.xMin, k), Mathf.Lerp(a.yMin, u.yMin, k), Mathf.Lerp(a.xMax, u.xMax, k), Mathf.Lerp(a.yMax, u.yMax, k));
    }
}
