using UnityEngine;

/// <summary>
/// 서버 코어(연구소 서버 홀, 2026-11-30 · 2차 2026-12-01 — DESIGN_V2 §3.2). 2차부터 출구 문 Variant(LabServerGate.prefab) 루트에
/// PropExitGate·LabServerGate와 함께 붙는다: 기본은 서버, 모든 전투 구역을 제압하면 LabServerGate가 문으로 변신시킨다. 상호작용은 없다(샘플 반납 삭제).
/// - 쉴드·본체 값은 습격 진행(DungeonServerSiege — IServerDamageSink)이 갖고, 여기는 받은 상태를 모습으로 보인다
///   (ShowState: 돔 알파 = 쉴드 비율·표시등 = 단계, ShowProgress: 구역 제압 칸)와 피격 연출(PlayShieldHit·PlayBodyHit·PlayCritical·PlayDestroyed).
/// - 피격 대상: Hurtbox(Player 레이어 CircleCollider2D 트리거 = 돔 크기)에 ServerHealth를 붙여 적의 탄·레이저·몸통 접촉을 받는다. AimPoint = 습격 적의 조준점.
///   연결 전·은퇴(문으로 변신)·파괴·도착 모드에서는 Hurtbox를 끈다(적이 노리거나 맞힐 것이 없다).
/// - 소리·진동은 Player가 서버 가까이 있을 때만(LabFeedback — 홀 밖 습격 중 다른 방까지 들리거나 흔들리지 않게), 조용한 험 반복음도 같다.
/// - 3차 발광(사용자 — '서버실 방어막에 발광 추가'): 돔을 층별로 칠한다 — 면(Face) 옅게, 림 띠(Band)·침목(Ties) 중간, 레일(Rails)·관절(Joints)은 HDR로
///   Bloom이 번지고, 바깥 후광(Halo/Band0~)·안쪽 결(Inner/Ring0~)은 겹쳐 옅어진다. 층 이름 묶음이 없는 옛 Prefab이면 돔 전체를 한 색으로 칠한다.
/// 자식: Server/Core(Ring0~2), Server/Lights, Server/Dome(Face·Band·Rails·Ties·Joints·Halo·Inner), Server/Progress(칸 Renderer들 — 이름 순), Hurtbox, AimPoint, Effects/Sparks·Smoke(있으면).
/// </summary>
[DisallowMultipleComponent]
public sealed class PropServerCore : MonoBehaviour, IDungeonPropPart
{
    [SerializeField, Tooltip("쉴드 피격(LabServerShieldHit)")] private FeedbackDataSO shieldHitFeedback;
    [SerializeField, Tooltip("쉴드 꺼짐(LabServerShieldDown)")] private FeedbackDataSO shieldDownFeedback;
    [SerializeField, Tooltip("본체 피격(LabServerBodyHit)")] private FeedbackDataSO bodyHitFeedback;
    [SerializeField, Tooltip("위험 경보(LabServerCritical)")] private FeedbackDataSO criticalFeedback;
    [SerializeField, Tooltip("파괴(LabServerDestroyed)")] private FeedbackDataSO destroyedFeedback;
    [SerializeField, Tooltip("조용한 험 반복음(LabServerHumLoop)")] private SoundOptions humLoop;
    [SerializeField, Min(0f), Tooltip("같은 종류 피격 Feedback 사이 최소 간격(초 — 연발 탄이 소리를 쌓지 않게)")] private float hitInterval = .14f;
    [SerializeField, Min(1f), Tooltip("소리·진동이 닿는 거리(칸)")] private float audibleRange = 34f;

    private Transform core, aim, hurt;
    private Transform[] rings = System.Array.Empty<Transform>();
    private Renderer[] coreRenderers, lights, dome, progress;
    // 3차 돔 층(없으면 null — dome 전체를 한 색으로)
    private Renderer[] domeFace, domeBand, domeRails, domeTies, domeJoints;
    private LabGlowBands domeHalo, domeInner;
    private bool domeLayered;
    private ParticleSystem sparks, smoke;
    private Collider2D hurtCollider;
    private ServerHealth health;
    private IServerDamageSink sink;
    private readonly LabLoopSound hum = new LabLoopSound();
    private float shield = 1f, body = 1f, domeFlash, bodyFlash, clock, lastShieldFx = -10f, lastBodyFx = -10f, ringSpin, coreFade = 1f;
    private DungeonSiegePhase phase = DungeonSiegePhase.Dormant;
    private bool destroyed, retired, transforming, cached;
    private int progressDone, progressTotal;

    public Transform AimPoint { get { Cache(); return aim; } }
    public ServerHealth Health { get { Cache(); return health; } }
    /// <summary>문으로 변했거나(모든 구역 제압) 도착 모드라 더 서버로 동작하지 않는지.</summary>
    public bool Retired => retired;
    public bool Destroyed => destroyed;
    /// <summary>피격 판정이 켜져 있는지(검사용).</summary>
    public bool HurtboxLive => hurtCollider != null && hurtCollider.enabled;
    public int ProgressDone => progressDone;
    public int ProgressTotal => progressTotal;

    private void Awake() => Cache();

    private void Cache()
    {
        if (cached) return;
        cached = true;
        core = LabPropSettings.Find(transform, "Server/Core");
        var ringList = new System.Collections.Generic.List<Transform>();
        for (int i = 0; i < 6; i++)
        {
            var ring = LabPropSettings.Find(transform, "Server/Core/Ring" + i);
            if (ring != null) ringList.Add(ring);
        }
        rings = ringList.ToArray();
        coreRenderers = LabPropSettings.Renderers(transform, "Server/Core");
        lights = LabPropSettings.Renderers(transform, "Server/Lights");
        dome = LabPropSettings.Renderers(transform, "Server/Dome");
        domeFace = LabPropSettings.Renderers(transform, "Server/Dome/Face");
        domeBand = LabPropSettings.Renderers(transform, "Server/Dome/Band");
        domeRails = LabPropSettings.Renderers(transform, "Server/Dome/Rails");
        domeTies = LabPropSettings.Renderers(transform, "Server/Dome/Ties");
        domeJoints = LabPropSettings.Renderers(transform, "Server/Dome/Joints");
        domeHalo = new LabGlowBands(transform, "Server/Dome/Halo");
        domeInner = new LabGlowBands(transform, "Server/Dome/Inner");
        domeLayered = domeRails.Length > 0 || domeFace.Length > 0;
        progress = ProgressCells(LabPropSettings.Find(transform, "Server/Progress"));
        var s = LabPropSettings.Find(transform, "Effects/Sparks");
        sparks = s != null ? s.GetComponent<ParticleSystem>() : null;
        var m = LabPropSettings.Find(transform, "Effects/Smoke");
        smoke = m != null ? m.GetComponent<ParticleSystem>() : null;
        hurt = LabPropSettings.Find(transform, "Hurtbox");
        if (hurt != null)
        {
            int playerLayer = LayerMask.NameToLayer("Player");
            if (playerLayer >= 0) hurt.gameObject.layer = playerLayer;
            hurtCollider = hurt.GetComponent<Collider2D>();
            if (hurtCollider != null) hurtCollider.isTrigger = true;
            health = hurt.GetComponent<ServerHealth>();
            if (health == null) health = hurt.gameObject.AddComponent<ServerHealth>();
            health.maxHP = health.currentHP = 1f;
        }
        aim = LabPropSettings.Find(transform, "AimPoint");
        if (aim == null && hurt != null) aim = hurt.Find("AimPoint");
        if (aim == null && hurt != null)
        {
            aim = new GameObject("AimPoint").transform;
            aim.SetParent(hurt, false);
            var circle = hurt.GetComponent<CircleCollider2D>();
            aim.localPosition = circle != null ? (Vector3)circle.offset : Vector3.zero;
        }
        if (aim == null) aim = transform;
    }

    // 진행 칸: Server/Progress 바로 아래 자식들(이름 순 — Cell00, Cell01 …)의 Renderer.
    private static Renderer[] ProgressCells(Transform root)
    {
        if (root == null) return System.Array.Empty<Renderer>();
        var children = new System.Collections.Generic.List<Transform>();
        for (int i = 0; i < root.childCount; i++) children.Add(root.GetChild(i));
        children.Sort((a, b) => string.CompareOrdinal(a.name, b.name));
        var cells = new System.Collections.Generic.List<Renderer>();
        foreach (var child in children)
        {
            var r = child.GetComponent<Renderer>();
            if (r != null) cells.Add(r);
        }
        return cells.ToArray();
    }

    public void OnPropSpawned(DungeonProp prop)
    {
        Cache();
        sink = null;
        if (health != null) { health.Sink = null; health.ResetContacts(); }
        shield = body = 1f;
        domeFlash = bodyFlash = 0f;
        phase = DungeonSiegePhase.Dormant;
        destroyed = retired = transforming = false;
        progressDone = progressTotal = 0;
        coreFade = 1f;
        lastShieldFx = lastBodyFx = -10f;
        if (sparks != null) sparks.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        if (smoke != null) smoke.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        ApplyHurtbox();
        Apply();
    }

    public void OnPropReturning(DungeonProp prop)
    {
        BindSink(null);
        hum.Stop();
    }

    private void OnDisable() => hum.Stop();

    /// <summary>피해를 넘길 곳을 연결한다(습격 진행 — 던전 시작 때, 끝나면 null).</summary>
    public void BindSink(IServerDamageSink damageSink)
    {
        Cache();
        sink = damageSink;
        if (health != null)
        {
            health.Sink = damageSink;
            health.ResetContacts();
        }
        ApplyHurtbox();
    }

    private void ApplyHurtbox()
    {
        if (hurtCollider != null) hurtCollider.enabled = sink != null && !retired && !destroyed;
    }

    /// <summary>쉴드·본체 비율·단계를 보인다(습격 진행이 바뀔 때마다 부른다).</summary>
    public void ShowState(float shield01, float body01, DungeonSiegePhase siegePhase, bool isDestroyed, bool instant)
    {
        Cache();
        shield = Mathf.Clamp01(shield01);
        body = Mathf.Clamp01(body01);
        phase = siegePhase;
        if (isDestroyed && !destroyed)
        {
            destroyed = true;
            ApplyHurtbox();
        }
        if (instant) domeFlash = bodyFlash = 0f;
        Apply();
    }

    /// <summary>구역 제압 진행(done/total)을 진행 칸으로 보인다(칸 수보다 많으면 비율로).</summary>
    public void ShowProgress(int done, int total)
    {
        Cache();
        progressDone = Mathf.Max(0, done);
        progressTotal = Mathf.Max(0, total);
        Apply();
    }

    public void PlayShieldHit(Vector3 point, bool broke)
    {
        Cache();
        domeFlash = broke ? 1.6f : 1f;
        if (broke) LabFeedback.Play(shieldDownFeedback != null ? shieldDownFeedback : shieldHitFeedback, point, audibleRange);
        else if (clock - lastShieldFx >= hitInterval)
        {
            lastShieldFx = clock;
            LabFeedback.Play(shieldHitFeedback, point, audibleRange);
        }
    }

    public void PlayBodyHit(Vector3 point)
    {
        Cache();
        bodyFlash = 1f;
        if (sparks != null && LabFeedback.Near(point, audibleRange))
        {
            sparks.transform.position = point;
            sparks.Emit(5);
        }
        if (clock - lastBodyFx < hitInterval) return;
        lastBodyFx = clock;
        LabFeedback.Play(bodyHitFeedback, point, audibleRange);
    }

    /// <summary>본체가 위험 구간에 들어섰다(경보 — 습격 진행이 한 번 부른다).</summary>
    public void PlayCritical()
    {
        Cache();
        bodyFlash = 1.4f;
        LabFeedback.Play(criticalFeedback, aim != null ? aim.position : transform.position, audibleRange);
    }

    public void PlayDestroyed()
    {
        Cache();
        destroyed = true;
        ApplyHurtbox();
        bodyFlash = 2f;
        LabFeedback.Play(destroyedFeedback, aim != null ? aim.position : transform.position, audibleRange * 2f);
        if (smoke != null) smoke.Play(true);
        if (sparks != null) sparks.Play(true);
        Apply();
    }

    /// <summary>
    /// 서버 역할을 끝낸다(모든 구역 제압 → 문으로 변신, 또는 도착 모드·열린 문). 판정·돔·험이 꺼진다. instant가 아니면 돔이 접히고(약 0.3초)
    /// 표시등은 변신 동안 주황으로 깜박인 뒤 준비(초록)가 된다(<see cref="SetTransforming"/>).
    /// </summary>
    public void Retire(bool instant)
    {
        Cache();
        if (retired) { if (instant) Apply(); return; }
        retired = true;
        ApplyHurtbox();
        if (instant) { domeFlash = 0f; shield = 0f; }
        if (sparks != null) sparks.Stop(true, ParticleSystemStopBehavior.StopEmitting);
        Apply();
    }

    /// <summary>LabServerGate가 변신 중임을 알린다(표시등 주황 깜박임). coreLight = 코어 밝기(가라앉으며 0으로).</summary>
    public void SetTransforming(bool on, float coreLight)
    {
        transforming = on;
        coreFade = Mathf.Clamp01(coreLight);
    }

    private void Update()
    {
        if (!cached) return;
        float dt = Time.deltaTime;
        clock += dt;
        if (domeFlash > 0f) domeFlash = Mathf.Max(0f, domeFlash - dt * 4f);
        if (bodyFlash > 0f) bodyFlash = Mathf.Max(0f, bodyFlash - dt * 3f);
        // 코어 링: 평시 천천히, 예고·습격 빠르게, 위험이면 더 빠르게, 파괴·은퇴면 멈춘다(회전만).
        float speed = destroyed ? 0f : retired ? 0f : phase == DungeonSiegePhase.Raid || phase == DungeonSiegePhase.Warning ? 70f : 24f;
        if (!destroyed && body < .35f) speed *= 1.6f;
        ringSpin += speed * dt * coreFade;
        for (int i = 0; i < rings.Length; i++)
            if (rings[i] != null) rings[i].localRotation = Quaternion.Euler(0f, 0f, ringSpin * (i % 2 == 0 ? 1f : -1.35f) * (1f + i * .25f));
        Apply();
        hum.Tick(humLoop, !destroyed && !retired, aim != null ? aim.position : transform.position, 20f, .7f);
    }

    private void Apply()
    {
        if (!cached) return;
        // 쉴드 돔: 알파 = 쉴드 비율(얇은 빛 막), 맞으면 번쩍, 4분의 1 아래면 깜박임. 은퇴·파괴·0이면 숨김.
        bool domeOn = !retired && !destroyed && (shield > .001f || domeFlash > .05f);
        LabPropSettings.Show(dome, domeOn);
        if (domeOn)
        {
            bool flicker = shield < .25f && Mathf.Repeat(clock * 9f, 1f) < .3f;
            var c = LabColors.Function;
            float alpha = Mathf.Clamp01(Mathf.Lerp(.08f, .24f, shield) * (flicker ? .4f : 1f) + domeFlash * .3f);
            if (!domeLayered) LabPropSettings.Tint(dome, new Color(c.r, c.g, c.b, alpha), 1f + domeFlash * 1.6f);
            else
            {
                // 쉴드가 줄수록 선·후광도 함께 약해지고(0.35배까지), 맞으면 번쩍인다. 깜박임은 선에도 걸린다.
                float strength = Mathf.Lerp(.35f, 1f, shield) * (flicker ? .45f : 1f);
                float pulse = Mathf.Sin(clock * 2.4f) * .2f;
                LabPropSettings.Tint(domeFace, new Color(c.r, c.g, c.b, alpha * .85f), 1f + domeFlash);
                LabPropSettings.Tint(domeBand, new Color(c.r, c.g, c.b, Mathf.Clamp01(.25f * strength + domeFlash * .25f)), 1.3f + domeFlash);
                LabPropSettings.Tint(domeTies, new Color(c.r, c.g, c.b, Mathf.Clamp01(.4f * strength + domeFlash * .3f)), 1.6f + domeFlash);
                LabPropSettings.Tint(domeRails, new Color(c.r, c.g, c.b, Mathf.Clamp01(.95f * strength + domeFlash * .1f)), (2.8f + pulse) * strength + domeFlash * 2f);
                LabPropSettings.Tint(domeJoints, new Color(c.r, c.g, c.b, Mathf.Clamp01(strength + domeFlash)), (3.2f + pulse) * strength + domeFlash * 2f);
                domeHalo.Tint(c, .45f * strength + domeFlash * .25f, 1.6f + domeFlash, .5f);
                domeInner.Tint(c, .22f * strength + domeFlash * .15f, 1.3f + domeFlash * .6f, .5f);
            }
        }
        // 표시등(3차 색 규칙 — 주황은 장식만): 평시 파랑(기능), 예고 빨강 느린 깜박임·습격 빨강 깜박임·위험 빨강 빠른 깜박임, 변신 흰 깜박임, 은퇴 흰색, 파괴 꺼짐.
        Color lightColor;
        float lightGlow;
        if (destroyed) { lightColor = LabColors.Off; lightGlow = 0f; }
        else if (transforming) { bool on = Mathf.Repeat(clock * 3f, 1f) < .55f; lightColor = on ? LabColors.Glow : LabColors.Off; lightGlow = on ? 1.4f : .2f; }
        else if (retired) { lightColor = LabColors.Glow; lightGlow = 1.1f; }
        else if (body < .35f) { bool on = Mathf.Repeat(clock * 4f, 1f) < .5f; lightColor = on ? LabColors.Hazard : LabColors.Off; lightGlow = on ? 2.4f : .3f; }
        else if (phase == DungeonSiegePhase.Warning) { bool on = Mathf.Repeat(clock * 1.2f, 1f) < .5f; lightColor = on ? LabColors.Hazard : LabColors.Off; lightGlow = on ? 1.6f : .3f; }
        else if (phase == DungeonSiegePhase.Raid) { bool on = Mathf.Repeat(clock * 2.5f, 1f) < .6f; lightColor = on ? LabColors.Hazard : LabColors.Off; lightGlow = on ? 1.8f : .4f; }
        else { lightColor = LabColors.Function; lightGlow = 1.2f + Mathf.Sin(clock * 1.6f) * .15f; }
        LabPropSettings.Tint(lights, lightColor, lightGlow);
        // 코어: 본체 비율로 청록 → 빨강, 맞으면 밝게, 가라앉을 때 꺼짐.
        var coreColor = destroyed ? LabColors.Off : Color.Lerp(LabColors.Hazard, LabColors.Function, Mathf.Clamp01((body - .2f) / .6f));
        float coreGlow = destroyed ? 0f : (1.5f + bodyFlash * 1.4f + Mathf.Sin(clock * 2.2f) * .15f) * coreFade;
        LabPropSettings.Tint(coreRenderers, coreColor, coreGlow);
        // 구역 제압 진행 칸(3차): 켠 칸 = 흰 발광, 남은 칸 = 꺼짐. 은퇴(모두 제압) 뒤에는 모두 흰색.
        int cells = progress.Length;
        if (cells > 0)
        {
            int lit = progressTotal <= 0 ? 0 : progressTotal <= cells ? progressDone : Mathf.FloorToInt(cells * progressDone / (float)progressTotal);
            int shown = progressTotal <= 0 ? cells : Mathf.Min(cells, progressTotal);
            for (int i = 0; i < cells; i++)
            {
                var r = progress[i];
                if (r == null) continue;
                bool visible = i < shown;
                if (r.enabled != visible) r.enabled = visible;
                if (!visible) continue;
                if (retired) LabPropSettings.Tint(r, LabColors.Glow, 1.1f);
                else if (i < lit) LabPropSettings.Tint(r, LabColors.Glow, 1.3f);
                else LabPropSettings.Tint(r, LabColors.Off, .15f);
            }
        }
        if (smoke != null && !destroyed && !retired)
        {
            bool smoking = body < .3f;
            if (smoking && !smoke.isEmitting) smoke.Play(true);
            else if (!smoking && smoke.isEmitting) smoke.Stop(true, ParticleSystemStopBehavior.StopEmitting);
        }
    }
}
