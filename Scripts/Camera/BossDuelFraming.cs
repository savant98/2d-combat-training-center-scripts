using System.Collections.Generic;
using System.Reflection;
using Unity.Cinemachine;
using UnityEngine;

// 보스 결투 카메라(CinemachineExtension 상속, 2026-12-01 — 파이오니어 DEMO 결투장 사용자 요청).
// "카메라가 항상 보스와 Player의 중간 지점을 잡고, 너무 멀어지면 줌 아웃해서 한 화면에 늘 보스와 Player가 잡히도록."
// WaveDataSO.bossDuelCamera를 켠 방의 VCam에 TrainingRoomHost가 붙인다. PlayerCameraFraming 바로 뒤·Confiner2D 앞(Body 단계)에서 위치와 줌을 정하므로
// 경계 보정(Confiner2D·RoomViewRules)과 카메라 흔들림(Impulse, 뒤 단계)은 그대로 적용된다. VCam의 Lens·Follow 설정 값은 바꾸지 않는다(출력 상태만 바꾼다).
// - 대상: Wave가 낸 보스(WaveManager.EnemySpawned, IsBossEnemy)가 살아 있고 VCam Follow가 Player일 때만 맡는다.
//   보스 등장·페이즈 연출(Room)이 Follow를 보스·연출 기준점으로 바꾸면 그 연출에 맡기고, 끝나면 blendTime 동안 다시 섞어 들어온다.
// - 줌: Player 몸과 보스 몸(IBossCameraSubject — 없으면 켜진 Collider2D 범위)을 여백과 함께 담는 직교 크기. VCam 기본 렌즈보다 작아지지 않고 최대 줌을 넘지 않는다.
// - 위치: 둘을 담은 사각형의 가운데. 바닥 아래로는 카메라 범위(바닥 아래 3칸)가 막으므로 줌 아웃은 위쪽으로 넓어진다(일반 방 카메라 범위 규칙과 같다).
// - 최대 줌에 맞는 카메라 범위·반복 배경은 WaveCellTerrain이 방에 들어올 때 미리 넓혀 둔다(줌 아웃 중에 범위를 다시 굽지 않는다).
// 2026-12-01 2차(사용자 "최대 줌을 조금 줄여 어지러움을 막고, 기본값이 지금보다 멀리 보도록 — 이 방에서만"):
// - 기본 줌(baseOrthographicSize)을 주면 VCam 렌즈를 그 비율(기본 줌 ÷ 처음 VCam 렌즈)로 늘 키워 내보낸다(보스가 없을 때도).
//   보스 등장 연출의 확대(렌즈 0.75배)도 같은 비율로 키워져 확대 느낌은 그대로다.
// - 최대 줌으로도 둘이 다 들어오지 않으면 Player 몸 + 여백이 화면 안에 남도록 가운데를 Player 쪽으로 민다(보스 쪽 끝이 잘린다).
// - 화면 진동(같은 VCam의 CinemachineImpulseListener)은 월드 칸 단위라 줌 아웃할수록 화면에서 작아 보인다 — Gain에 (지금 줌 ÷ 처음 VCam 렌즈)를 곱해
//   화면 대비 크기를 일반 방과 같게 둔다(사용자 "패턴에 화면 진동도 추가"). 꺼지거나 사라질 때 원래 Gain으로 되돌린다.
[DisallowMultipleComponent]
[AddComponentMenu("Cinemachine/Procedural/Extensions/Boss Duel Framing")]
public sealed class BossDuelFraming : CinemachineExtension
{
    private static readonly PropertyInfo ExtensionsProperty =
        typeof(CinemachineVirtualCameraBase).GetProperty("Extensions", BindingFlags.Instance | BindingFlags.NonPublic);
    // 줌이 이만큼(칸) 넘게 바뀌면 Confiner2D 렌즈 캐시를 다시 구하게 한다(빠르지만 할당이 있어 프레임마다 하지 않는다).
    private const float LensInvalidateStep = .03f;

    [SerializeField] private BossDuelCameraSettings settings = new();
    private WaveManager waves;
    private WaveCellTerrain terrain;
    private CinemachineConfiner2D confiner;
    private readonly List<EnemyController> bosses = new();
    private bool subscribed;
    private bool hasFrame;
    private float weight;
    private float zoom, zoomVelocity;
    private Vector2 focus, focusVelocity;
    private float invalidatedZoom = -1f;
    private int lastFrame = -10;
    // 붙을 때의 VCam 렌즈(연출이 바꾸기 전 기본값). 기본 줌 비율의 기준이다.
    private float referenceLens;
    private CinemachineImpulseListener impulseListener;
    private float impulseBaseGain = 1f;
    private bool impulseGainOwned;

    /// <summary>이번 프레임에 보스 결투 프레이밍을 맡을 조건이 맞았는지(검증용).</summary>
    public bool Active { get; private set; }
    /// <summary>원래 카메라와 섞는 비율(0 = 원래 카메라, 1 = 결투 카메라).</summary>
    public float Weight => weight;
    /// <summary>지금 내보낸 직교 크기(섞기 전)와 목표·최대·기본 크기(칸).</summary>
    public float Zoom => zoom;
    public float TargetZoom { get; private set; }
    public float MaxZoom { get; private set; }
    public float BaseZoom { get; private set; }
    /// <summary>마지막으로 담은 보스·Player 사각형(월드, 여백 제외).</summary>
    public Rect Subjects { get; private set; }
    public EnemyController CurrentBoss { get; private set; }
    public BossDuelCameraSettings Settings => settings;
    /// <summary>VCam 렌즈에 곱해 내보내는 이 방의 기본 줌 비율(기본 줌 ÷ 처음 VCam 렌즈, 기본 줌이 없으면 1).</summary>
    public float RoomZoomScale => settings != null && settings.baseOrthographicSize > 0f && referenceLens > 0f ? settings.baseOrthographicSize / referenceLens : 1f;
    /// <summary>최대 줌으로도 둘이 다 들어오지 않아 Player 쪽으로 가운데를 민 프레임인지(검증용).</summary>
    public bool PlayerPriority { get; private set; }
    /// <summary>지금 화면 진동 Gain 배율(줌 ÷ 처음 VCam 렌즈, 검증용).</summary>
    public float ImpulseGainScale { get; private set; } = 1f;

    public void Configure(BossDuelCameraSettings source, WaveManager manager, WaveCellTerrain cells)
    {
        settings = source ?? new BossDuelCameraSettings();
        var vcam = GetComponent<CinemachineCamera>();
        referenceLens = vcam != null && vcam.Lens.OrthographicSize > 0f ? vcam.Lens.OrthographicSize : 7f;
        SetSubscription(false);
        waves = manager;
        terrain = cells;
        bosses.Clear();
        SetSubscription(isActiveAndEnabled);
    }

    protected override void Awake()
    {
        base.Awake();
        confiner = GetComponent<CinemachineConfiner2D>();
        impulseListener = GetComponent<CinemachineImpulseListener>();
        if (impulseListener != null) impulseBaseGain = impulseListener.Gain;
    }

    // 진동 Gain을 줌 비율만큼 키운다(맡지 않을 때도 이 방의 기본 줌 비율은 적용 — 출력이 늘 그만큼 넓다).
    private void ApplyImpulseGain(float outputZoom)
    {
        if (impulseListener == null || referenceLens <= 0f) return;
        ImpulseGainScale = Mathf.Max(1f, outputZoom / referenceLens);
        impulseListener.Gain = impulseBaseGain * ImpulseGainScale;
        impulseGainOwned = true;
    }

    private void RestoreImpulseGain()
    {
        if (!impulseGainOwned || impulseListener == null) return;
        impulseListener.Gain = impulseBaseGain;
        impulseGainOwned = false;
        ImpulseGainScale = 1f;
    }

    protected override void OnEnable()
    {
        base.OnEnable();
        SetSubscription(true);
    }

    private void OnDisable()
    {
        SetSubscription(false);
        RestoreImpulseGain();
        hasFrame = false;
        weight = 0f;
        Active = false;
    }

    protected override void OnDestroy()
    {
        SetSubscription(false);
        RestoreImpulseGain();
        base.OnDestroy();
    }

    protected override void ConnectToVcam(bool connect)
    {
        base.ConnectToVcam(connect);
        // PlayerCameraFraming 바로 뒤, Prefab에 먼저 붙은 Confiner2D보다 앞에서 위치·줌을 정한다(나중에 붙는 PlayerCameraFraming은 맨 앞에 들어간다).
        if (!connect || ComponentOwner == null || ExtensionsProperty?.GetValue(ComponentOwner) is not List<CinemachineExtension> list || !list.Remove(this)) return;
        int framing = list.FindIndex(extension => extension is PlayerCameraFraming);
        list.Insert(framing >= 0 ? framing + 1 : 0, this);
    }

    public override void ForceCameraPosition(CinemachineVirtualCameraBase vcam, Vector3 pos, Quaternion rot) => hasFrame = false;

    public override void OnTargetObjectWarped(CinemachineVirtualCameraBase vcam, Transform target, Vector3 positionDelta)
    {
        base.OnTargetObjectWarped(vcam, target, positionDelta);
        if (hasFrame) focus += (Vector2)positionDelta;
    }

    private void SetSubscription(bool value)
    {
        if (subscribed == value || (value && waves == null)) return;
        if (value) waves.EnemySpawned += HandleEnemySpawned;
        else if (waves != null) waves.EnemySpawned -= HandleEnemySpawned;
        subscribed = value;
    }

    private void HandleEnemySpawned(EnemyController enemy)
    {
        if (enemy != null && enemy.Health != null && enemy.Health.IsBossEnemy && !bosses.Contains(enemy)) bosses.Add(enemy);
    }

    protected override void PostPipelineStageCallback(CinemachineVirtualCameraBase vcam, CinemachineCore.Stage stage, ref CameraState state, float deltaTime)
    {
        if (stage != CinemachineCore.Stage.Body) return;
        var camera = vcam as CinemachineCamera;
        bool continuous = deltaTime >= 0f && hasFrame && Time.frameCount - lastFrame <= 2;
        lastFrame = Time.frameCount;
        float dt = continuous ? Mathf.Max(0f, deltaTime) : 0f;
        // 이 방의 기본 줌: VCam 렌즈(연출이 바꾼 값 포함)를 같은 비율로 키워 늘 내보낸다.
        float scale = RoomZoomScale;
        if (!Mathf.Approximately(scale, 1f))
        {
            var scaled = state.Lens;
            scaled.OrthographicSize *= scale;
            state.Lens = scaled;
        }
        BaseZoom = (camera != null ? camera.Lens.OrthographicSize : state.Lens.OrthographicSize / scale) * scale;
        Vector3 target = state.RawPosition;
        float targetZoom = BaseZoom;
        Active = camera != null && state.Lens.Orthographic && TryFrame(camera, state.Lens.Aspect, out target, out targetZoom);
        float blend = Mathf.Max(.01f, settings.blendTime);
        weight = continuous ? Mathf.MoveTowards(weight, Active ? 1f : 0f, dt / blend) : (Active ? 1f : 0f);
        if (!Active)
        {
            // 맡지 않는 동안에는 지금 출력 쪽으로 따라가 둔다(다시 맡을 때 튀지 않게 섞는다).
            if (weight <= 0f) { hasFrame = false; RefreshLens(state.Lens.OrthographicSize); ApplyImpulseGain(state.Lens.OrthographicSize); return; }
            target = state.RawPosition;
            targetZoom = BaseZoom;
        }
        TargetZoom = targetZoom;
        if (!hasFrame || !continuous)
        {
            focus = target;
            zoom = targetZoom;
            focusVelocity = Vector2.zero;
            zoomVelocity = 0f;
            hasFrame = true;
        }
        else
        {
            zoom = Mathf.SmoothDamp(zoom, targetZoom, ref zoomVelocity, Mathf.Max(.01f, settings.zoomSmoothTime), Mathf.Infinity, dt);
            focus = Vector2.SmoothDamp(focus, target, ref focusVelocity, Mathf.Max(.01f, settings.focusSmoothTime), Mathf.Infinity, dt);
        }
        float w = weight >= 1f ? 1f : weight * weight * (3f - 2f * weight);
        var position = state.RawPosition;
        state.RawPosition = new Vector3(Mathf.Lerp(position.x, focus.x, w), Mathf.Lerp(position.y, focus.y, w), position.z);
        var lens = state.Lens;
        lens.OrthographicSize = Mathf.Lerp(lens.OrthographicSize, zoom, w);
        state.Lens = lens;
        RefreshLens(lens.OrthographicSize);
        ApplyImpulseGain(lens.OrthographicSize);
    }

    // Confiner2D는 렌즈 크기가 바뀌었다고 스스로 다시 구하지 않는다(캐시) — 줌이 눈에 띄게 바뀌면 다시 구하게 한다.
    private void RefreshLens(float size)
    {
        if (confiner == null) return;
        if (invalidatedZoom >= 0f && Mathf.Abs(size - invalidatedZoom) < LensInvalidateStep) return;
        invalidatedZoom = size;
        confiner.InvalidateLensCache();
    }

    // 살아 있는 보스와 Player를 담는 위치·줌. 맡을 조건이 아니면 false.
    private bool TryFrame(CinemachineCamera camera, float aspect, out Vector3 target, out float targetZoom)
    {
        target = default;
        targetZoom = BaseZoom;
        var player = GameManager.Instance != null ? GameManager.Instance.Player : null;
        if (player == null || !player.isActiveAndEnabled) return false;
        // 보스 등장·페이즈 연출이 Follow를 바꾼 동안은 그 연출에 맡긴다.
        if (camera.Follow == null || FixedMotionPresentation.SourceOf(camera.Follow) != player.transform) return false;
        var boss = PickBoss();
        CurrentBoss = boss;
        if (boss == null) return false;
        var rect = BodyRect(player);
        rect = Union(rect, BossRect(boss));
        // 땅속에 숨은 보스(땅속 습격)는 바닥 아래까지 담지 않는다 — 방 실내(연결 공간) 위아래 1칸 안으로 자른다.
        if (TryRoomRect(out var room))
            rect = Rect.MinMaxRect(rect.xMin, Mathf.Clamp(rect.yMin, room.yMin - 1f, room.yMax), rect.xMax, Mathf.Clamp(rect.yMax, rect.yMin, room.yMax + 1f));
        Subjects = rect;
        aspect = Mathf.Max(.1f, aspect);
        Vector2 margin = settings.margin;
        float width = rect.width + 2f * margin.x, height = rect.height + 2f * margin.y;
        float roomWidth = TryRoomRect(out room) ? room.width : width;
        MaxZoom = Mathf.Max(BaseZoom, settings.MaxOrthographicSizeFor(roomWidth, aspect));
        targetZoom = Mathf.Clamp(Mathf.Max(width / (2f * aspect), height * .5f), BaseZoom, MaxZoom);
        target = new Vector3(rect.center.x, rect.center.y, 0f);
        // 최대 줌에서는 여백을 줄여서라도 둘을 담는다(가운데 그대로). 여백 없이도 다 들어오지 않을 때만 Player 몸 + 여백이 화면 안에 남도록
        // 가운데를 Player 쪽으로 민다(보스 쪽 끝이 잘린다).
        var body = BodyRect(player);
        float halfW = targetZoom * aspect, halfH = targetZoom;
        float x = target.x, y = target.y;
        if (rect.width > 2f * halfW) x = Mathf.Clamp(x, body.xMax + margin.x - halfW, body.xMin - margin.x + halfW);
        if (rect.height > 2f * halfH) y = Mathf.Clamp(y, body.yMax + margin.y - halfH, body.yMin - margin.y + halfH);
        PlayerPriority = Mathf.Abs(x - target.x) > .001f || Mathf.Abs(y - target.y) > .001f;
        target = new Vector3(x, y, 0f);
        return true;
    }

    private EnemyController PickBoss()
    {
        EnemyController best = null;
        for (int i = bosses.Count - 1; i >= 0; i--)
        {
            var boss = bosses[i];
            if (boss == null || !boss.isActiveAndEnabled || boss.Health == null || !boss.Health.IsBossEnemy) { bosses.RemoveAt(i); continue; }
            if (boss.Health.currentHP <= 0f) continue;
            if (best == null) best = boss;
        }
        return best;
    }

    private static Rect BodyRect(CharacterController2D player)
    {
        if (player.TryGetComponent<Collider2D>(out var collider) && collider.enabled)
        {
            var b = collider.bounds;
            return Rect.MinMaxRect(b.min.x, b.min.y, b.max.x, b.max.y);
        }
        Vector2 p = player.transform.position;
        return Rect.MinMaxRect(p.x - .75f, p.y - .75f, p.x + .75f, p.y + .75f);
    }

    private static readonly List<Collider2D> colliders = new();

    private static Rect BossRect(EnemyController boss)
    {
        if (boss.TryGetComponent<IBossCameraSubject>(out var subject) && subject.TryGetCameraBounds(out var custom))
            return Rect.MinMaxRect(custom.min.x, custom.min.y, custom.max.x, custom.max.y);
        boss.GetComponentsInChildren(false, colliders);
        bool any = false;
        var bounds = new Bounds(boss.transform.position, Vector3.zero);
        foreach (var collider in colliders)
        {
            if (collider == null || !collider.enabled || collider.isTrigger && collider.GetComponent<EnemyHealth>() == null) continue;
            var b = collider.bounds;
            if (b.size.x > 40f || b.size.y > 40f) continue;
            if (!any) { bounds = b; any = true; }
            else bounds.Encapsulate(b);
        }
        colliders.Clear();
        return Rect.MinMaxRect(bounds.min.x, bounds.min.y, bounds.max.x, bounds.max.y);
    }

    private bool TryRoomRect(out Rect rect)
    {
        rect = default;
        if (terrain == null || !terrain.ConnectedBounds.HasValue) return false;
        var local = terrain.ConnectedBounds.Value;
        Vector2 min = terrain.transform.TransformPoint(local.min), max = terrain.transform.TransformPoint(local.max);
        rect = Rect.MinMaxRect(Mathf.Min(min.x, max.x), Mathf.Min(min.y, max.y), Mathf.Max(min.x, max.x), Mathf.Max(min.y, max.y));
        return true;
    }

    private static Rect Union(Rect a, Rect b) => Rect.MinMaxRect(Mathf.Min(a.xMin, b.xMin), Mathf.Min(a.yMin, b.yMin), Mathf.Max(a.xMax, b.xMax), Mathf.Max(a.yMax, b.yMax));
}
