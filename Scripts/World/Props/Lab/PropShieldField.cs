using UnityEngine;

/// <summary>
/// 방어 필드 발생기(연구소 2차, 2026-12-01 사용자 지적 3 — DESIGN_V2 §3.3. 1차 방어판(PropShieldPanel)을 대신한다).
/// 바닥 장치(2×1)를 상호작용(↑, 전투 중에도)하면 발사기 위 바닥 가운데를 중심으로 반구 돔이 expandTime에 펼쳐져 fieldHold초 서 있고
/// collapseTime에 저절로 접힌 뒤 fieldCooldown초 재사용 대기를 거쳐 다시 쓸 수 있다. 서 있는 동안·대기 중에는 ↑로 다시 펼 수 없다(키 안내 없음·거절음).
/// 돔 경계(Field/Blocker — EnemyShield 레이어 트리거)는 적 탄·적 레이저·포탑 탄의 충돌 마스크에만 들어 있다(Player·Player 탄·적 몸은 지나간다 — 충돌 행렬 무수정).
/// - 5차(2026-12-02 사용자 요청 — '예전처럼 일정 시간이 지나면 꺼지고 3초 정도 쿨타임 뒤 다시 켤 수 있게, 그걸 시각적으로 보여 줘'): 4차 토글을 되돌리고
///   재사용 대기 기본값을 3초로 했다. 시각 표시(실제 게임 크기에서 읽히게 — 흰 발광·기능 파랑, 주황 없음):
///   ① 장치 앞 게이지 8칸(Visual/Lights/Cell0~7): 유지 중 파랑 칸이 남은 시간만큼 줄고(끝나기 EndingWarning초 전부터 깜박임), 재사용 대기 중 흰 칸이 차오르며
///      (차는 칸은 맥동), 준비되면 흰 칸 가득 + 준비 순간 번쩍임.
///   ② 돔 둘레 흐르는 빛 띠(Field/Flow 조각 Seg00~)가 남은 시간만큼 양 끝(바닥)에서 꼭대기 쪽으로 줄어든다.
///   ③ 끝나기 EndingWarning초 전부터 돔 테·면·렌즈가 깜박인다. ④ 준비되는 순간 발사 렌즈 번쩍임 + 렌즈 자리에서 퍼지는 고리(Effects/Ready).
///   회귀용 읽기 전용 상태: CoolingDown·HoldRemaining01·Cooldown01·HoldSeconds·CooldownSeconds.
/// - 3차(2026-12-01 사용자 지적 — Bomber 폭탄·레이저 등 몇몇 공격을 못 막음): 적 공격 막 목록(EnemyAttackBarriers)에 등록해 모든 적 탄(ProjectileBase)·
///   적 레이저(LaserBeam — 경계에서 끊김)·Bomber 폭발(막 안 대상 보호)을 막는다. 막은 자리는 OnBarrierBlocked로 파문을 낸다.
/// - 막은 자리 파문: 적 탄이 막혀 사라지는 순간(ProjectileImpactEvents)이 돔 경계 근처면 그 자리에 파문 입자 + 작은 소리(rippleInterval 간격 제한).
/// - 돔·무늬는 빛(에너지 장)이라 Field 노드를 키운다(기계 본체는 움직이지 않음).
/// - 3차 발광(사용자 — '방어막 장치에 발광 추가', 이동 크레인 길처럼): 경계 레일은 HDR 세기 3으로 Bloom이 번지고, 바깥 후광(Field/Halo/Band0~)·
///   안쪽 가장자리 결(Field/Inner/Ring0~)을 겹쳐 옅어지게 칠한다(LabGlowBands — 없으면 건너뜀).
/// 자식: Visual/Base, Visual/Emitter, Visual/Lights(게이지 Cell0~), Field(배율 1 = 지름 FieldMeshSize칸), Field/Bubble, Field/Rim, Field/Hex, Field/Halo, Field/Inner,
/// Field/Flow(조각 Seg00~), Field/Blocker, Field/Ripples, Effects/Ready, Interact.
/// </summary>
[DisallowMultipleComponent]
public sealed class PropShieldField : MonoBehaviour, IDungeonPropSettings, IDungeonPropPart, IFacilityInteractTarget, IFacilityHighlightSource, IFacilityBusy, IEnemyAttackBarrier
{
    private enum State { Ready, Expanding, Holding, Collapsing, Cooldown }

    private static WaveDeviceParameter RadiusParameter => new WaveDeviceParameter("fieldRadius", "필드 반지름", "돔 반지름(칸).", "칸", 2.5f, 5f, .5f, 3.5f, true);
    private static WaveDeviceParameter HoldParameter => new WaveDeviceParameter("fieldHold", "유지 시간", "돔이 서 있는 시간(지나면 저절로 접힌다).", "초", 3f, 20f, .5f, 8f);
    private static WaveDeviceParameter CooldownParameter => new WaveDeviceParameter("fieldCooldown", "재사용 대기", "돔이 접힌 뒤 다시 펼 수 있을 때까지.", "초", 0f, 20f, .5f, 3f);

    /// <summary>Field 노드 배율 1일 때 돔 Mesh의 지름(칸). Field 배율 = 반지름 × 2 / 이 값.</summary>
    public const float FieldMeshSize = 1f;
    /// <summary>끝나기 전 깜박임을 시작하는 남은 유지 시간(초).</summary>
    public const float EndingWarning = 1.5f;

    [SerializeField, Min(.05f)] private float expandTime = .35f;
    [SerializeField, Min(.05f)] private float collapseTime = .3f;
    [SerializeField, Min(0f), Tooltip("막은 자리 파문·소리 사이 최소 간격(초)")] private float rippleInterval = .08f;
    [SerializeField, Min(.05f), Tooltip("준비되는 순간 게이지·렌즈 번쩍임이 사라지는 시간(초)")] private float readyFlashTime = .6f;
    [SerializeField, Tooltip("켤 때(LabShieldFieldOn)")] private FeedbackDataSO onFeedback;
    [SerializeField, Tooltip("탄을 막을 때(LabShieldFieldHit)")] private FeedbackDataSO hitFeedback;
    [SerializeField, Tooltip("꺼질 때(LabShieldFieldOff)")] private FeedbackDataSO offFeedback;
    [SerializeField, Tooltip("돔이 서 있는 동안 반복음(LabShieldFieldLoop)")] private SoundOptions loopSound;

    private float radius = 3.5f, hold = 8f, cooldown = 3f;
    private State state = State.Ready;
    private float timer, amount, clock, lastRipple = -10f, hitFlash, hexSpin, readyFlash;
    private Transform field, hex, ripplesNode;
    private Collider2D blocker;
    private ParticleSystem ripples, readyPulse;
    private Renderer[] bubble, rim, hexRenderers, emitterRenderers;
    private Renderer[] gauge = System.Array.Empty<Renderer>(), flowSegments = System.Array.Empty<Renderer>();
    private LabGlowBands halo, inner;
    private readonly LabLoopSound loop = new LabLoopSound();
    private bool subscribed, cached;

    /// <summary>돔이 반 넘게 펼쳐져 막는 중인지.</summary>
    public bool IsUp => amount > .5f;
    public float Radius => radius;
    /// <summary>파문을 낸 막음 수(검사용).</summary>
    public int Blocks { get; private set; }
    /// <summary>돔 중심(월드 — Field 노드 자리).</summary>
    public Vector2 Center { get { Cache(); return field != null ? (Vector2)field.position : (Vector2)transform.position; } }
    public bool FacilityReady => state == State.Ready && FacilityAccess.Allows(FacilityUse.Anytime);
    // ── 5차 읽기 전용 상태(회귀용) ──
    /// <summary>접힌 뒤 재사용 대기 중인지.</summary>
    public bool CoolingDown => state == State.Cooldown;
    /// <summary>펼쳐져 서 있는 동안 남은 유지 시간 비율(펼치는 중 1, 서 있는 동안 1 → 0, 그 밖 0).</summary>
    public float HoldRemaining01 => state == State.Expanding ? 1f : state == State.Holding ? Mathf.Clamp01(1f - timer / Mathf.Max(.01f, hold)) : 0f;
    /// <summary>재사용 대기 진행(대기 중 0 → 1, 준비되면 1, 펼침·유지·접힘 중 0).</summary>
    public float Cooldown01 => state == State.Ready ? 1f : state == State.Cooldown ? Mathf.Clamp01(timer / Mathf.Max(.01f, cooldown)) : 0f;
    /// <summary>지금 유지 시간 설정(초).</summary>
    public float HoldSeconds => hold;
    /// <summary>지금 재사용 대기 설정(초).</summary>
    public float CooldownSeconds => cooldown;
    // ── IEnemyAttackBarrier(3차) ──
    public bool BarrierUp => IsUp && isActiveAndEnabled;
    public Vector2 BarrierCenter => Center;
    /// <summary>지금 보이는 돔 반지름(펼침 정도에 따라).</summary>
    public float BarrierRadius => radius * amount * amount * (3f - 2f * amount);
    public void OnBarrierBlocked(Vector2 point) => Ripple(point);
    public bool FacilityBusy => state == State.Expanding;

    public WaveDeviceParameter[] PropParameters => new[] { RadiusParameter, HoldParameter, CooldownParameter };

    public void ApplyPropSettings(WaveDeviceSetting[] overrides)
    {
        radius = LabPropSettings.Read(overrides, RadiusParameter);
        hold = LabPropSettings.Read(overrides, HoldParameter);
        cooldown = LabPropSettings.Read(overrides, CooldownParameter);
        Pose();
    }

    public bool TryGetPropRange(WaveDeviceSetting[] overrides, out WaveDeviceRange range)
    {
        float r = LabPropSettings.Read(overrides, RadiusParameter);
        // 돔 중심 = 발사기(2×1) 아래 바닥면 가운데(배치 기준점에서 반 칸 아래).
        range = new WaveDeviceRange(WaveEnvironmentTool.RangeShape.Circle, new Vector2(0f, -.5f), Vector2.one * r, new Color(.25f, .66f, 1f, .55f));
        return true;
    }

    private void Awake() => Cache();

    private void Cache()
    {
        if (cached) return;
        cached = true;
        field = LabPropSettings.Find(transform, "Field");
        hex = LabPropSettings.Find(transform, "Field/Hex");
        var b = LabPropSettings.Find(transform, "Field/Blocker");
        blocker = b != null ? b.GetComponent<Collider2D>() : null;
        if (blocker != null)
        {
            int layer = LayerMask.NameToLayer("EnemyShield");
            if (layer >= 0) blocker.gameObject.layer = layer;
            blocker.isTrigger = true;
        }
        ripplesNode = LabPropSettings.Find(transform, "Field/Ripples");
        ripples = ripplesNode != null ? ripplesNode.GetComponent<ParticleSystem>() : null;
        var ready = LabPropSettings.Find(transform, "Effects/Ready");
        readyPulse = ready != null ? ready.GetComponent<ParticleSystem>() : null;
        bubble = LabPropSettings.Renderers(transform, "Field/Bubble");
        rim = LabPropSettings.Renderers(transform, "Field/Rim");
        hexRenderers = LabPropSettings.Renderers(transform, "Field/Hex");
        halo = new LabGlowBands(transform, "Field/Halo");
        inner = new LabGlowBands(transform, "Field/Inner");
        emitterRenderers = LabPropSettings.Renderers(transform, "Visual/Emitter");
        gauge = OrderedCells(LabPropSettings.Find(transform, "Visual/Lights"));
        flowSegments = OrderedCells(LabPropSettings.Find(transform, "Field/Flow"));
    }

    // root 바로 아래 자식(이름 순 — Cell0…·Seg00…)의 Renderer.
    private static Renderer[] OrderedCells(Transform root)
    {
        if (root == null) return System.Array.Empty<Renderer>();
        var children = new System.Collections.Generic.List<Transform>();
        for (int i = 0; i < root.childCount; i++) children.Add(root.GetChild(i));
        children.Sort((a, c) => string.CompareOrdinal(a.name, c.name));
        var cells = new System.Collections.Generic.List<Renderer>();
        foreach (var child in children)
        {
            var r = child.GetComponent<Renderer>();
            if (r != null) cells.Add(r);
        }
        return cells.ToArray();
    }

    private void OnEnable() => Subscribe(true);

    private void OnDisable()
    {
        Subscribe(false);
        loop.Stop();
    }

    private void Subscribe(bool on)
    {
        if (on == subscribed) return;
        subscribed = on;
        if (on)
        {
            ProjectileImpactEvents.EnemyShotStopped += OnEnemyShotStopped;
            EnemyAttackBarriers.Register(this);
        }
        else
        {
            ProjectileImpactEvents.EnemyShotStopped -= OnEnemyShotStopped;
            EnemyAttackBarriers.Unregister(this);
        }
    }

    public void OnPropSpawned(DungeonProp prop)
    {
        Cache();
        state = State.Ready;
        amount = timer = hitFlash = readyFlash = 0f;
        Blocks = 0;
        Pose();
    }

    public void OnPropReturning(DungeonProp prop)
    {
        state = State.Ready;
        amount = timer = readyFlash = 0f;
        loop.Stop();
        Pose();
    }

    public bool ShowFacilityHint(PlayerController player, FacilityInteractPoint point)
        => state == State.Ready && FacilityAccess.CanUse(player, FacilityUse.Anytime);

    public void FacilityInteract(PlayerController player, FacilityInteractPoint point)
    {
        if (state != State.Ready || !FacilityAccess.CanUse(player, FacilityUse.Anytime)) { point?.Reject(); return; }
        state = State.Expanding;
        timer = 0f;
        readyFlash = 0f;
        LabFeedback.Play(onFeedback, Center);
    }

    // 적 탄이 막혀 사라졌다: 돔 경계 근처(안팎 0.9칸)면 경계 위 그 방향 자리에 파문.
    private void OnEnemyShotStopped(Vector3 at)
    {
        if (!IsUp || !isActiveAndEnabled) return;
        var center = Center;
        var d = (Vector2)at - center;
        float distance = d.magnitude;
        if (Mathf.Abs(distance - radius) > .9f || d.y < -.6f) return;
        Ripple(center + (distance > .001f ? d / distance : Vector2.up) * radius);
    }

    private void Ripple(Vector2 point)
    {
        if (clock - lastRipple < rippleInterval) return;
        lastRipple = clock;
        Blocks++;
        hitFlash = 1f;
        if (ripples != null)
        {
            ripples.transform.position = new Vector3(point.x, point.y, ripples.transform.position.z);
            ripples.Emit(8);
        }
        LabFeedback.Play(hitFeedback, point, 24f);
    }

    private void Update()
    {
        if (!cached) return;
        float dt = Time.deltaTime;
        clock += dt;
        timer += dt;
        if (hitFlash > 0f) hitFlash = Mathf.Max(0f, hitFlash - dt * 5f);
        if (readyFlash > 0f) readyFlash = Mathf.Max(0f, readyFlash - dt / Mathf.Max(.05f, readyFlashTime));
        switch (state)
        {
            case State.Expanding:
                amount = Mathf.Clamp01(timer / expandTime);
                if (amount >= 1f) { state = State.Holding; timer = 0f; }
                break;
            case State.Holding:
                amount = 1f;
                if (timer >= hold)
                {
                    state = State.Collapsing;
                    timer = 0f;
                    LabFeedback.Play(offFeedback, Center);
                }
                break;
            case State.Collapsing:
                amount = 1f - Mathf.Clamp01(timer / collapseTime);
                if (amount <= 0f) { state = State.Cooldown; timer = 0f; }
                break;
            case State.Cooldown:
                amount = 0f;
                if (timer >= cooldown) BecomeReady();
                break;
        }
        hexSpin += dt * 8f;
        Pose();
        loop.Tick(loopSound, amount > .05f, Center, 18f);
    }

    // 재사용 대기가 끝났다: 게이지·렌즈 번쩍임 + 렌즈 자리에서 퍼지는 고리(준비 신호).
    private void BecomeReady()
    {
        state = State.Ready;
        timer = 0f;
        readyFlash = 1f;
        if (readyPulse != null) readyPulse.Emit(2);
    }

    private void Pose()
    {
        if (!cached) return;
        float eased = amount * amount * (3f - 2f * amount);
        float scale = Mathf.Max(.001f, eased * radius * 2f / FieldMeshSize);
        if (field != null) field.localScale = new Vector3(scale, scale, 1f);
        if (hex != null) hex.localRotation = Quaternion.Euler(0f, 0f, hexSpin);
        if (blocker != null) blocker.enabled = amount > .5f;
        bool visible = amount > .01f;
        LabPropSettings.Show(bubble, visible);
        LabPropSettings.Show(rim, visible);
        LabPropSettings.Show(hexRenderers, visible);
        halo.Show(visible);
        inner.Show(visible);
        var c = LabColors.Function;
        float remain = HoldRemaining01;
        // 끝나기 EndingWarning초 전부터 깜박여 곧 꺼짐을 알린다.
        bool ending = state == State.Holding && hold - timer < EndingWarning;
        bool blinkOff = ending && Mathf.Repeat(clock * 6f, 1f) < .4f;
        if (visible)
        {
            float a = blinkOff ? .45f : 1f;
            float pulse = Mathf.Sin(clock * 3f) * .25f;
            // 3차 발광: 면은 옅게, 경계 레일은 HDR(Bloom 문턱 1.2를 넘겨 번짐), 무늬·후광·안쪽 결은 겹쳐 옅어지게.
            LabPropSettings.Tint(bubble, new Color(c.r, c.g, c.b, (.1f + hitFlash * .12f) * a), 1.2f + hitFlash);
            LabPropSettings.Tint(rim, new Color(c.r, c.g, c.b, .95f * a), (3f + pulse + hitFlash * 2f) * (blinkOff ? .55f : 1f));
            LabPropSettings.Tint(hexRenderers, new Color(c.r, c.g, c.b, (.3f + hitFlash * .2f) * a), 1.6f + hitFlash);
            halo.Tint(c, (.45f + hitFlash * .25f) * a, 1.6f + hitFlash, .5f);
            inner.Tint(c, (.22f + hitFlash * .15f) * a, 1.3f + hitFlash * .6f, .5f);
        }
        // 돔 둘레 흐르는 빛 띠: 남은 유지 시간만큼(양 끝 바닥에서 꼭대기 쪽으로 줄어든다).
        int segments = flowSegments.Length;
        float middle = (segments - 1) * .5f, reach = remain * segments * .5f;
        for (int i = 0; i < segments; i++)
            if (flowSegments[i] != null) flowSegments[i].enabled = visible && Mathf.Abs(i - middle) < reach;
        // 발사 렌즈: 준비 = 기능색 맥동(+ 준비 순간 번쩍), 켜짐 = 밝게(끝나기 전 깜박임), 접는 중 = 어두워짐, 재사용 대기 = 꺼짐에서 서서히 차오름.
        Color lensColor = c;
        float lensGlow;
        switch (state)
        {
            case State.Ready: lensGlow = 1.3f + Mathf.Sin(clock * 3f) * .3f + readyFlash * 2f; break;
            case State.Expanding:
            case State.Holding: lensGlow = blinkOff ? 1.1f : 2.2f; break;
            case State.Collapsing: lensGlow = .2f + 2f * amount; break;
            default:
                lensColor = Color.Lerp(LabColors.Off, c, Cooldown01 * .6f);
                lensGlow = .2f + Cooldown01 * .6f;
                break;
        }
        LabPropSettings.Tint(emitterRenderers, lensColor, lensGlow);
        PoseGauge(remain, blinkOff);
    }

    // 게이지 칸: 준비 = 흰 칸 가득(준비 순간 번쩍), 펼치는 중 = 파랑이 차오름, 유지 = 남은 시간만큼 파랑(끝나기 전 깜박임), 접는 중 = 빈 칸,
    // 재사용 대기 = 흰 칸이 차오름(차는 중인 칸은 맥동). 빈 칸은 어두운 회색.
    private void PoseGauge(float remain, bool blinkOff)
    {
        int n = gauge.Length;
        if (n == 0) return;
        var function = LabColors.Function;
        float fill = Cooldown01 * n;
        int full = Mathf.FloorToInt(fill);
        for (int i = 0; i < n; i++)
        {
            var r = gauge[i];
            if (r == null) continue;
            Color color = LabColors.Off;
            float glow = .35f;
            switch (state)
            {
                case State.Ready:
                    color = LabColors.Glow;
                    glow = 1.1f + readyFlash * 1.9f;
                    break;
                case State.Expanding:
                    if (i < Mathf.CeilToInt(amount * n)) { color = function; glow = 1.8f; }
                    break;
                case State.Holding:
                    if (!blinkOff && i < Mathf.CeilToInt(remain * n - 1e-4f)) { color = function; glow = 1.8f; }
                    break;
                case State.Cooldown:
                    if (i < full) { color = LabColors.Glow; glow = .9f; }
                    else if (i == full) { color = LabColors.Glow; glow = .25f + .65f * (fill - full) * (.8f + .2f * Mathf.Sin(clock * 10f)); }
                    break;
            }
            LabPropSettings.Tint(r, color, glow);
        }
    }
}
