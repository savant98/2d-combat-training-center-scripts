using UnityEngine;

/// <summary>
/// 견인 광선 기둥(연구소 새 이동 기믹, 2026-11-30 사용자 결정). 발사기에서 로컬 +Y로 빛기둥(폭 2칸·길이 beamLength)이 나가고,
/// Player 몸통 중심이 기둥 안에 들어오면 기둥 방향으로 실어 나른다(전투 중 사용·공격 가능). 바닥 발사기(위로)는 끝에서 멈춰 떠 있고,
/// 천장 발사기(아래로)는 천천히 내려 주며, 벽 발사기(옆으로)는 그 높이로 떠서 건너게 한다.
/// - 이동은 기존 경로를 따른다: Player의 Velocity만 바꾸고(실행 순서 100 — Player FixedUpdate의 모터 이동 뒤, 다음 틱에 반영), 위치를 직접 옮기지 않는다.
///   중력이 다음 틱에 더해지므로 그만큼 미리 빼 둔다. 좌우 입력(세로 기둥)은 그대로라 옆으로 빠져나올 수 있다.
/// - 놓아 주는 조건: 점프 입력(0.35초 동안 — 점프로 이탈), 대시 중(IgnoreExternalForces), 구속 중(크레인 등), 사망.
/// - 적은 실어 나르지 않는다. 함정이 아니라 방 클리어와 무관하게 늘 켜져 있다.
/// - 2차(2026-12-01 사용자 지적 4·7 — DESIGN_V2 §3.4): 이동 방향이 한눈에 보이게 Beam/Flow 입자가 광선 방향(로컬 +Y)으로 beamSpeed로 흐르고
///   (수명 = 길이 / 속도, 실어 나를 때 방출 2배), Beam/Chevrons의 화살 무늬가 같은 방향으로 흐른다. 소리: 가까이 있으면 조용한 험(탑승 중 크게),
///   탑승·이탈 Feedback.
/// - 3차(2026-12-01 사용자 지적 — 높은 곳에서 타면 못 올라가고 가라앉음, 입자·힘을 훨씬 강하게, DESIGN_V3 §3.5): 기본 속도 12칸/초, 가속 160칸/초²,
///   위로 실어 나르는 광선 안에서 떨어지는 속도는 즉시 없앤다(끝 근처 떠 있기 구간 제외). 흐름 입자 밀도 2배(옛 Prefab 값 대신 새 기본값이 쓰이게 필드 이름을 바꿈).
/// 자식(설계 §4): Visual/Emitter, Visual/Lens, Beam/Core, Beam/Glow, Beam/Rings/Ring0~3, Beam/End, Beam/Flow(ParticleSystem), Beam/Chevrons/*,
/// Beam/Rails(3차 — 이동 크레인 길처럼 가는 레일 2가닥·흐린 띠, 길이 1칸 기준 Mesh를 광선 길이로 늘린다),
/// Beam/Halo/Band0~(3차 발광 — 광선을 감싸는 넓은 후광 기둥, 같은 방법으로 늘린다).
/// - 3차 발광(사용자 — '부유 장치에 발광 추가'): 레일·코어·렌즈·화살 무늬를 HDR 세기로 올려 Bloom이 번지게 하고(탑승 중 더 밝게) 후광을 겹친다.
/// - 5차(2026-12-02 사용자 지적 — 입자 속도가 Player 상승 속도와 같아 타면 멈춘 사각형처럼 보임, 포탈의 중력 깔때기처럼 부피감 있게):
///   흐름 줄무늬(Beam/Flow)는 이동 속도 × StreakSpeed(2.2)로 Player를 앞질러 가고, 떠도는 알갱이(Beam/Motes)는 이동 속도 × MoteSpeed(0.3)로 느리게 오르며
///   광선 축을 나선으로 돈다(입자 모듈 궤도 운동). 깔때기 관(Beam/Funnel — Lab/TractorFunnel 셰이더, 노멀맵 나선 띠·일렁임·가장자리 빛)이 몸통이고,
///   띠는 이동 속도 × FunnelFlow(0.45)로 흐른다(_FlowSpeed). 넓은 빛·코어는 옅게 해 사각형 기둥 느낌을 줄였고, 고리(Beam/Rings)는 관을 감는 테다.
///   관 세기: 대기 1.4 → 탑승 1.9(테 HDR 약 2.5 → 3.4).
/// 자식(5차 추가): Beam/Funnel(길이 1칸 기준 Mesh — Core처럼 늘린다), Beam/Motes(ParticleSystem).
/// </summary>
[DisallowMultipleComponent]
[DefaultExecutionOrder(100)]
public sealed class PropTractorBeam : MonoBehaviour, IDungeonPropSettings, IDungeonPropPart
{
    private static WaveDeviceParameter LengthParameter => new WaveDeviceParameter("beamLength", "광선 길이", "발사기에서 광선 끝까지(칸).", "칸", 3f, 30f, 1f, 12f, true);
    private static WaveDeviceParameter SpeedParameter => new WaveDeviceParameter("beamSpeed", "이동 속도", "광선이 실어 나르는 속도.", "칸/초", 4f, 18f, .5f, 12f);

    /// <summary>광선 폭(칸, 발사기 footprint 폭과 같다).</summary>
    public const float Width = 2f;
    /// <summary>광선이 발사기 윗면에서 시작하는 높이(칸 — 발사기 1칸).</summary>
    public const float Start = .5f;
    /// <summary>5차: 흐름 줄무늬 속도 = 이동 속도 × 이 값(Player보다 빨라 지나쳐 보인다).</summary>
    public const float StreakSpeed = 2.2f;
    /// <summary>5차: 떠도는 알갱이 속도 = 이동 속도 × 이 값(느리게 오르며 광선 축을 나선으로 돈다).</summary>
    public const float MoteSpeed = .3f;
    /// <summary>5차: 깔때기 관 띠 흐름 속도 = 이동 속도 × 이 값(Player와 다른 속도).</summary>
    public const float FunnelFlow = .45f;
    private static readonly int FlowSpeedId = Shader.PropertyToID("_FlowSpeed");
    private static MaterialPropertyBlock funnelBlock;

    [SerializeField, Min(1f), Tooltip("속도를 맞추는 가속(칸/초²) — 3차: 60 → 160(높은 곳에서 떨어지며 타도 바로 받쳐 올림)")] private float liftAcceleration = 160f;
    [SerializeField, UnityEngine.Serialization.FormerlySerializedAs("carrySound"), Tooltip("광선 험 반복음(LabTractorLoop) — 가까우면 조용히, 탑승 중 크게")] private SoundOptions loopSound;
    [SerializeField, Tooltip("탑승(LabTractorEnter)")] private FeedbackDataSO enterFeedback;
    [SerializeField, Tooltip("이탈(LabTractorExit)")] private FeedbackDataSO exitFeedback;
    [SerializeField, Min(.5f), Tooltip("흐름 입자 기본 방출(초당, 길이 12칸 기준) — 3차: 14 → 30")] private float flowDensity = 30f;
    [SerializeField, Min(0f), Tooltip("5차: 떠도는 알갱이 기본 방출(초당, 길이 12칸 기준 — 탑승 중 1.5배)")] private float moteDensity = 12f;

    private float length = 12f, speed = 12f;
    private Transform beam, end;
    private Transform[] rings = System.Array.Empty<Transform>();
    private Transform[] chevrons = System.Array.Empty<Transform>();
    private Renderer[] core, glow, lensRenderers, chevronRenderers, railRenderers, funnelRenderers, ringRenderers;
    private LabGlowBands halo;
    private ParticleSystem flow, motes;
    private readonly LabLoopSound loop = new LabLoopSound();
    private PlayerController subscribed;
    private float releaseUntil, carryGlow, clock, ringTravel, lastCarryFx = -10f;
    private bool carrying, wasCarrying, cached;

    /// <summary>지금 Player를 실어 나르는지(검사용).</summary>
    public bool Carrying => carrying;
    public float Length => length;

    public WaveDeviceParameter[] PropParameters => new[] { LengthParameter, SpeedParameter };

    public void ApplyPropSettings(WaveDeviceSetting[] overrides)
    {
        length = LabPropSettings.Read(overrides, LengthParameter);
        speed = LabPropSettings.Read(overrides, SpeedParameter);
        PoseBeam();
    }

    public bool TryGetPropRange(WaveDeviceSetting[] overrides, out WaveDeviceRange range)
    {
        float l = LabPropSettings.Read(overrides, LengthParameter);
        range = new WaveDeviceRange(WaveEnvironmentTool.RangeShape.Box, new Vector2(0f, Start + l * .5f), new Vector2(Width, l), new Color(.25f, .66f, 1f, .55f));
        return true;
    }

    private void Awake() => Cache();

    private void Cache()
    {
        if (cached) return;
        cached = true;
        beam = LabPropSettings.Find(transform, "Beam");
        end = LabPropSettings.Find(transform, "Beam/End");
        var r = LabPropSettings.Find(transform, "Beam/Rings");
        if (r != null)
        {
            rings = new Transform[r.childCount];
            for (int i = 0; i < r.childCount; i++) rings[i] = r.GetChild(i);
        }
        core = LabPropSettings.Renderers(transform, "Beam/Core");
        glow = LabPropSettings.Renderers(transform, "Beam/Glow");
        lensRenderers = LabPropSettings.Renderers(transform, "Visual/Lens");
        var c = LabPropSettings.Find(transform, "Beam/Chevrons");
        if (c != null)
        {
            chevrons = new Transform[c.childCount];
            for (int i = 0; i < c.childCount; i++) chevrons[i] = c.GetChild(i);
        }
        chevronRenderers = LabPropSettings.Renderers(transform, "Beam/Chevrons");
        railRenderers = LabPropSettings.Renderers(transform, "Beam/Rails");
        halo = new LabGlowBands(transform, "Beam/Halo");
        var f = LabPropSettings.Find(transform, "Beam/Flow");
        flow = f != null ? f.GetComponent<ParticleSystem>() : null;
        var m = LabPropSettings.Find(transform, "Beam/Motes");
        motes = m != null ? m.GetComponent<ParticleSystem>() : null;
        funnelRenderers = LabPropSettings.Renderers(transform, "Beam/Funnel");
        ringRenderers = LabPropSettings.Renderers(transform, "Beam/Rings");
    }

    public void OnPropSpawned(DungeonProp prop)
    {
        Cache();
        carrying = wasCarrying = false;
        releaseUntil = 0f;
        PoseBeam();
        if (flow != null) { flow.Clear(true); flow.Play(true); }
        if (motes != null) { motes.Clear(true); motes.Play(true); }
    }

    public void OnPropReturning(DungeonProp prop)
    {
        Unsubscribe();
        carrying = wasCarrying = false;
        loop.Stop();
    }

    private void OnDisable()
    {
        Unsubscribe();
        loop.Stop();
    }

    private void Subscribe(PlayerController player)
    {
        if (subscribed == player) return;
        Unsubscribe();
        subscribed = player;
        if (player != null) { player.OnJumpInput += OnJump; player.OnDashInput += OnJump; }
    }

    private void Unsubscribe()
    {
        if (subscribed != null) { subscribed.OnJumpInput -= OnJump; subscribed.OnDashInput -= OnJump; }
        subscribed = null;
    }

    private void OnJump()
    {
        if (carrying) releaseUntil = Time.time + .35f;
    }

    private void FixedUpdate()
    {
        var player = GameManager.Instance != null ? GameManager.Instance.Player : null;
        if (player == null || !player.isActiveAndEnabled || player.Health == null || player.Health.IsDead) { carrying = false; return; }
        Subscribe(player);
        // 몸통 중심을 발사기 좌표로(물리 질의 없음 — Transform 계산).
        var c = player.GetComponent<Collider2D>();
        Vector3 body = c != null ? player.transform.TransformPoint(c.offset) : player.transform.position + Vector3.up * .75f;
        Vector2 local = transform.InverseTransformPoint(body);
        bool inside = Mathf.Abs(local.x) <= Width * .5f && local.y >= Start - .4f && local.y <= Start + length + .3f;
        bool released = Time.time < releaseUntil || player.IgnoreExternalForces || (player.Motor != null && player.Motor.IsConfined);
        carrying = inside && !released;
        if (!carrying) return;
        Vector2 axis = transform.up;
        float dt = Time.fixedDeltaTime;
        // 끝 1칸 안에서는 감속해 그 자리에 떠 있게 한다(끝을 넘으면 되돌린다).
        float remain = Start + length - local.y;
        float along = remain > 1f ? speed : remain > 0f ? speed * remain : -speed * .5f;
        var v = player.Velocity;
        if (Mathf.Abs(axis.y) > .5f)
        {
            float target = along * Mathf.Sign(axis.y);
            // 3차: 위로 실어 나르는 광선에서 떨어지던 속도는 바로 없앤다(끝 근처 떠 있기 구간은 제외 — 거기서는 되돌림이 아래로 향한다).
            if (axis.y > 0f && remain > 1f && v.y < 0f) v.y = 0f;
            // 다음 틱 중력(PlayerController.CalculateVelocity)이 더해지므로 미리 뺀다.
            float gravity = player.GravityOn ? player.Gravity * dt : 0f;
            v.y = Mathf.MoveTowards(v.y, target - gravity, liftAcceleration * dt);
        }
        else
        {
            float target = along * Mathf.Sign(axis.x);
            v.x = Mathf.MoveTowards(v.x, target, liftAcceleration * dt);
            // 옆 광선 안에서는 높이를 유지한다(광선 가운데로 천천히 당김).
            float gravity = player.GravityOn ? player.Gravity * dt : 0f;
            float toCenter = -local.x * Mathf.Sign(axis.x) * 4f;
            v.y = Mathf.MoveTowards(v.y, toCenter - gravity, liftAcceleration * dt);
        }
        player.Velocity = v;
    }

    private void Update()
    {
        clock += Time.deltaTime;
        carryGlow = Mathf.MoveTowards(carryGlow, carrying ? 1f : 0f, Time.deltaTime * 4f);
        // 탑승·이탈 소리·진동(짧게 드나들 때 쌓이지 않게 0.25초 간격).
        if (carrying != wasCarrying)
        {
            wasCarrying = carrying;
            if (clock - lastCarryFx >= .25f)
            {
                lastCarryFx = clock;
                var p = GameManager.Instance != null ? GameManager.Instance.Player : null;
                LabFeedback.Play(carrying ? enterFeedback : exitFeedback, p != null ? p.transform.position : transform.position);
            }
            SetFlowRate();
        }
        // 화살 무늬: 실어 나르는 속도의 절반으로 광선 방향을 따라 흐른다.
        float spacing = chevrons.Length > 0 ? Mathf.Max(1.2f, length / chevrons.Length) : 1f;
        for (int i = 0; i < chevrons.Length; i++)
        {
            if (chevrons[i] == null) continue;
            float y = Mathf.Repeat(clock * speed * .5f + i * spacing, Mathf.Max(1f, length));
            chevrons[i].localPosition = new Vector3(0f, Start + y, chevrons[i].localPosition.z);
        }
        var fc = LabColors.Function;
        LabPropSettings.Tint(chevronRenderers, new Color(fc.r, fc.g, fc.b, .45f + carryGlow * .3f), 1.8f + carryGlow * 1.2f);
        loop.Tick(loopSound, true, BeamCenter, 14f, .35f + carryGlow * .65f);
        // 고리가 광선 방향으로 흐른다(실어 나를 때 빠르게 — 5차: 속도를 시각에 곱하지 않고 쌓아 탑승·이탈 순간 고리가 튀지 않게).
        ringTravel += (1.2f + carryGlow * 2.5f) * Time.deltaTime;
        float flow = ringTravel;
        for (int i = 0; i < rings.Length; i++)
        {
            if (rings[i] == null) continue;
            float t = Mathf.Repeat(flow / Mathf.Max(1f, length) + i / (float)Mathf.Max(1, rings.Length), 1f);
            rings[i].localPosition = new Vector3(0f, Start + t * length, 0f);
        }
        var c = LabColors.Function;
        // 3차 발광: 렌즈는 HDR(Bloom 문턱 1.2 위), 후광은 옅게 겹친다. 탑승 중 더 밝다.
        // 5차: 깔때기 관이 몸통(테 HDR 약 2.5 → 탑승 3.4), 넓은 빛·코어는 옅게(사각형 기둥 느낌을 줄임), 고리는 관을 감는 테.
        LabPropSettings.Tint(funnelRenderers, new Color(c.r, c.g, c.b, .9f), 1.4f + carryGlow * .5f);
        LabPropSettings.Tint(core, new Color(c.r, c.g, c.b, .25f + carryGlow * .2f), 1.6f + carryGlow);
        LabPropSettings.Tint(glow, new Color(c.r, c.g, c.b, .06f + carryGlow * .06f), 1f + carryGlow * .6f);
        LabPropSettings.Tint(ringRenderers, new Color(c.r, c.g, c.b, .45f + carryGlow * .3f), 1.6f + carryGlow * 1.2f);
        LabPropSettings.Tint(lensRenderers, c, 2.4f + carryGlow + Mathf.Sin(clock * 4f) * .3f);
        if (halo != null) halo.Tint(c, .24f + carryGlow * .14f, 1.4f + carryGlow * .6f, .5f);
        // 레일(3차 발광 — 평소 HDR 2 → 탑승 3.4, Bloom이 번짐).
        LabPropSettings.Tint(railRenderers, new Color(c.r, c.g, c.b, .9f), Mathf.Lerp(2f, 3.4f, carryGlow));
    }

    // 소리 자리: 광선 가운데.
    private Vector3 BeamCenter => transform.TransformPoint(new Vector3(0f, Start + length * .5f, 0f));

    // 광선 길이: Beam 노드(길이 1칸 기준 Mesh)를 세로로 늘이고 끝 덮개를 끝으로 옮긴다(빛이라 Scale 허용).
    private void PoseBeam()
    {
        if (!cached) return;
        var coreNode = LabPropSettings.Find(transform, "Beam/Core");
        var glowNode = LabPropSettings.Find(transform, "Beam/Glow");
        if (coreNode != null) { coreNode.localPosition = new Vector3(0f, Start, 0f); coreNode.localScale = new Vector3(1f, length, 1f); }
        if (glowNode != null) { glowNode.localPosition = new Vector3(0f, Start, 0f); glowNode.localScale = new Vector3(1f, length, 1f); }
        var railNode = LabPropSettings.Find(transform, "Beam/Rails");
        if (railNode != null) { railNode.localPosition = new Vector3(0f, Start, 0f); railNode.localScale = new Vector3(1f, length, 1f); }
        var funnelNode = LabPropSettings.Find(transform, "Beam/Funnel");
        if (funnelNode != null) { funnelNode.localPosition = new Vector3(0f, Start, 0f); funnelNode.localScale = new Vector3(1f, length, 1f); }
        // 후광 기둥: Halo 노드는 그대로 두고 띠(Band0·Band1)마다 Core처럼 Start 높이·길이 배율(띠 Mesh는 길이 1칸 기준).
        var haloNode = LabPropSettings.Find(transform, "Beam/Halo");
        if (haloNode != null)
            for (int i = 0; i < haloNode.childCount; i++)
            {
                var band = haloNode.GetChild(i);
                band.localPosition = new Vector3(0f, Start, band.localPosition.z);
                band.localScale = new Vector3(1f, length, 1f);
            }
        if (end != null) end.localPosition = new Vector3(0f, Start + length, 0f);
        PoseFlow();
    }

    // 흐름 입자(5차 — Player 상승 속도와 다르게): 줄무늬는 이동 속도 × StreakSpeed로 앞질러 가고, 알갱이는 × MoteSpeed로 느리게 오른다(수명 = 길이 / 속도).
    // 모양 폭 = 광선 폭. 깔때기 관 띠 흐름(_FlowSpeed)도 여기서 맞춘다(속도가 바뀔 때만 — 매 프레임 바꾸면 띠 위상이 튄다).
    private void PoseFlow()
    {
        if (flow != null)
        {
            float streak = Mathf.Max(.1f, speed * StreakSpeed);
            var main = flow.main;
            main.startSpeed = streak;
            main.startLifetime = Mathf.Max(.2f, length / streak);
            var shape = flow.shape;
            if (shape.enabled) shape.scale = new Vector3(Width * .9f, shape.scale.y, shape.scale.z);
            flow.transform.localPosition = new Vector3(0f, Start, flow.transform.localPosition.z);
        }
        if (motes != null)
        {
            float drift = Mathf.Max(.1f, speed * MoteSpeed);
            var main = motes.main;
            main.startSpeed = drift;
            main.startLifetime = Mathf.Clamp(length / drift, .5f, 8f);
            var shape = motes.shape;
            if (shape.enabled) shape.scale = new Vector3(Width * .8f, shape.scale.y, shape.scale.z);
            motes.transform.localPosition = new Vector3(0f, Start, motes.transform.localPosition.z);
        }
        SetFunnelFlow(speed * FunnelFlow);
        SetFlowRate();
    }

    private void SetFlowRate()
    {
        // 길이에 비례해 광선 안 입자 밀도를 맞추고(12칸 기준), 실어 나를 때 줄무늬 2배·알갱이 1.5배.
        float scale = Mathf.Max(.5f, length / 12f);
        if (flow != null) { var emission = flow.emission; emission.rateOverTime = flowDensity * scale * (carrying ? 2f : 1f); }
        if (motes != null) { var emission = motes.emission; emission.rateOverTime = moteDensity * scale * (carrying ? 1.5f : 1f); }
    }

    // 깔때기 관 띠 흐름 속도(셰이더 _FlowSpeed, 칸/초 — 색칠과 같은 MaterialPropertyBlock에 얹는다).
    private void SetFunnelFlow(float value)
    {
        if (funnelRenderers == null) return;
        funnelBlock ??= new MaterialPropertyBlock();
        for (int i = 0; i < funnelRenderers.Length; i++)
        {
            var r = funnelRenderers[i];
            if (r == null) continue;
            r.GetPropertyBlock(funnelBlock);
            funnelBlock.SetFloat(FlowSpeedId, value);
            r.SetPropertyBlock(funnelBlock);
        }
    }
}
