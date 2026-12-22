using System.Collections.Generic;
using UnityEngine;

// Supervisor 로켓 Thorn(2026-12-21 적 검수 1차). 각도 사격(AngleChargeShot)처럼 준비·예고선·발사하되
// - 준비 동안 커지며 나타나 한 바퀴 돌고(옛 Thorn 준비 회전 0.5초 360°·가운데가 0.32 → 1배 — 2026-12-22 검수 2차에서 되살림)
//   꼬리 노즐(공용 RocketExhaust)에 작은 점화 불꽃이 붙는다(옛 파랑 입자 없음). 발사 순간 분사가 치솟았다 가라앉고 로켓처럼 날아간다.
// - 몸은 보스 칼날과 같은 체인톱 부품(2026-12-22)이라 체인이 돈다(ChainBladeSpin — 준비·비행 속도, 박히거나 터지면 멈춤).
// - 지형·Player에 닿으면 맞은 지점에서 작은 범위 폭발(BomberFallingBomb와 같은 원형 판정·적 공격 막 처리). 직격 따로 피해 없음.
//   지형은 몸 가운데가 아니라 끝(발사 방향으로 tipDistance)에서 터진다. Player는 경로 판정이 준 접점에서 터진다.
// - 지형에 닿으면 끝이 조금 더 파고든 채 잠깐(embedTime) 달아오른 뒤 터진다. Player에 닿으면 바로 터진다.
// - 터진 뒤 몸이 갑자기 사라지지 않게 burnOutTime 동안 끝 쪽으로 줄며 흐려진다(폭발 섬광·파편이 덮는다).
//   몸 발광 그림(GlowMultiply)은 SpriteRenderer 색을 쓰지 않으므로 재질 속성 블록으로 발광색(_EmissionColor)·세기(_Intensity)를 바꾸고,
//   실루엣처럼 정점 색을 쓰는 그림만 SpriteRenderer 색으로 바꾼다.
public class RocketThornShot : AngleChargeShot
{
    private enum ImpactState
    {
        None,
        Embedded,
        Burning
    }

    [Header("Rocket")]
    [Tooltip("꼬리 노즐(공용 로켓 분사 장치)")]
    [SerializeField] private RocketExhaust exhaust;
    [Tooltip("준비 동안 점화 불꽃 세기")]
    [SerializeField, Range(0f, 1f)] private float pilotThrottle = .3f;
    [Tooltip("발사 순간 잠깐 치솟는 세기(그 뒤 1로 가라앉는다)")]
    [SerializeField, Min(1f)] private float igniteKick = 1.5f;
    [Tooltip("그림 뿌리(나타남·박힘·타 들어감을 움직인다)")]
    [SerializeField] private Transform visualRoot;
    [Tooltip("나타나는 시간(초) — 길이 방향으로 먼저 자라고 폭이 따라온다")]
    [SerializeField, Min(0.01f)] private float appearTime = .12f;
    [Tooltip("준비 동안 그림 뿌리가 도는 시간(초)·각도. 양 끝은 천천히(옛 Thorn 준비 Clip 0.5초 360°). 시간이 0이면 돌지 않는다")]
    [SerializeField, Min(0f)] private float prepareSpinTime = .5f;
    [SerializeField] private float prepareSpinDegrees = 360f;
    [Tooltip("준비 동안 커지는 가운데 부품(옛 코어처럼 prepareGrowFrom배 → 1배)")]
    [SerializeField] private Transform[] prepareGrow = System.Array.Empty<Transform>();
    [SerializeField, Range(0f, 1f)] private float prepareGrowFrom = .32f;
    [Tooltip("체인톱 칼날(있으면 준비·비행 속도로 돌리고, 박히거나 터지면 멈춘다)")]
    [SerializeField] private ChainBladeSpin chainSpin;
    [SerializeField, Min(0f)] private float prepareChainSpeed = 10f;
    [SerializeField, Min(0f)] private float flightChainSpeed = 14f;
    [Tooltip("발사 순간 꼬리 노즐에서 재생(분출·소리)")]
    [SerializeField] private FeedbackDataSO igniteFeedback;

    [Header("Blast")]
    [Tooltip("발사 방향으로 몸 가운데에서 끝까지(칸). 지형에 닿으면 이 자리에서 터진다.")]
    [SerializeField, Min(0f)] private float tipDistance = 1.85f;
    [Tooltip("폭발 반경(칸)")]
    [SerializeField, Min(0.1f)] private float explosionRadius = 1.3f;
    [SerializeField] private FeedbackDataSO explosionFeedback;
    [Tooltip("지형에 닿은 뒤 끝이 더 파고드는 깊이(칸, 그림만)")]
    [SerializeField, Min(0f)] private float embedDepth = .3f;
    [Tooltip("지형에 박힌 채 달아오르는 시간(초) — 끝나면 터진다")]
    [SerializeField, Min(0f)] private float embedTime = .08f;
    [Tooltip("터진 뒤 몸이 끝 쪽으로 줄며 흐려지는 시간(초)")]
    [SerializeField, Min(0.01f)] private float burnOutTime = .14f;
    [Tooltip("몸 반길이(칸, 그림). 타 들어갈 때 끝 자리를 지킨다.")]
    [SerializeField, Min(0.1f)] private float bodyHalfLength = 2f;
    [Tooltip("달아오름·흐려짐을 적용할 몸 그림")]
    [SerializeField] private SpriteRenderer[] bodySprites = System.Array.Empty<SpriteRenderer>();
    [Tooltip("달아오를 때 섞는 색(흰 열). 발광 그림은 원래 발광색의 가장 밝은 성분에 맞춘 밝기로 섞는다.")]
    [SerializeField] private Color heatColor = new(1f, .86f, .55f, 1f);

    private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");
    private static readonly int IntensityId = Shader.PropertyToID("_Intensity");

    private readonly List<Collider2D> blastHits = new(16);
    private readonly HashSet<HealthBase> damaged = new();
    private ContactFilter2D blastFilter;
    private MaterialPropertyBlock block;
    private Color[] baseColors = System.Array.Empty<Color>();
    private Color[] baseEmissions = System.Array.Empty<Color>();
    private float[] baseIntensities = System.Array.Empty<float>();
    private bool[] glows = System.Array.Empty<bool>();
    private Vector3 visualPosition, visualScale = Vector3.one;
    private Quaternion visualRotation = Quaternion.identity;
    private Vector3[] growScales = System.Array.Empty<Vector3>();
    private ImpactState impact;
    private float impactTime, spawnTime;
    private bool exploded, barrierBlast, embedded;
    private Vector2 blastPoint;

    public bool Exploded => exploded;
    public bool IsImpacted => impact != ImpactState.None;
    public Vector2 BlastPoint => blastPoint;
    public float ExplosionRadius => explosionRadius;
    public RocketExhaust Exhaust => exhaust;
    public ChainBladeSpin ChainSpin => chainSpin;
    public Transform VisualRoot => visualRoot;

    // 박히거나 터진 뒤에는 반사·경로 판정 대상이 아니다(직격 폭발이 피해를 주는 동안은 아직 None).
    public override bool CanBeCounterReflected => base.CanBeCounterReflected && impact == ImpactState.None;
    protected override bool UsesPathHitDetection => base.UsesPathHitDetection && impact == ImpactState.None;

    protected override void Awake()
    {
        base.Awake();
        if (visualRoot != null)
        {
            visualPosition = visualRoot.localPosition;
            visualScale = visualRoot.localScale;
            visualRotation = visualRoot.localRotation;
        }
        growScales = new Vector3[prepareGrow.Length];
        for (int i = 0; i < prepareGrow.Length; i++)
            growScales[i] = prepareGrow[i] != null ? prepareGrow[i].localScale : Vector3.one;
        int n = bodySprites.Length;
        baseColors = new Color[n];
        baseEmissions = new Color[n];
        baseIntensities = new float[n];
        glows = new bool[n];
        for (int i = 0; i < n; i++)
        {
            var r = bodySprites[i];
            baseColors[i] = r != null ? r.color : Color.white;
            var m = r != null ? r.sharedMaterial : null;
            glows[i] = m != null && m.HasProperty(IntensityId);
            if (!glows[i]) continue;
            baseIntensities[i] = m.GetFloat(IntensityId);
            baseEmissions[i] = m.HasProperty(EmissionColorId) ? m.GetColor(EmissionColorId) : Color.white;
        }
    }

    public override void OnSpawnedFromPool()
    {
        base.OnSpawnedFromPool();
        impact = ImpactState.None;
        exploded = barrierBlast = embedded = false;
        spawnTime = Time.time;
        ResetVisual();
        ApplyAppear(0f);
        ApplySpin(0f);
        if (chainSpin != null) chainSpin.Speed = prepareChainSpeed;
        if (exhaust != null) exhaust.Cut(true);
    }

    public override void Initialize(CharacterController2D owner, WeaponBaseSO.DamageInfo damageInfo, float speed, int count, LayerMask collideLayer)
    {
        base.Initialize(owner, damageInfo, speed, count, collideLayer);
        blastFilter = new ContactFilter2D();
        blastFilter.SetLayerMask(LayerMask.GetMask("Player"));
        blastFilter.useTriggers = true;
        spawnTime = Time.time;
        if (exhaust != null) exhaust.SetThrottle(pilotThrottle);
    }

    protected override void OnFired()
    {
        ApplyAppear(1f);
        ApplySpin(1f);
        if (chainSpin != null) chainSpin.Speed = flightChainSpeed;
        if (exhaust != null) exhaust.Ignite(igniteKick, 1f);
        if (igniteFeedback != null && FeedbackPlayer.Instance != null)
        {
            Vector2 back = -FireDirection;
            Vector3 at = exhaust != null ? exhaust.transform.position : transform.position + (Vector3)(back * bodyHalfLength);
            FeedbackPlayer.Instance.PlayExact(igniteFeedback, at, Quaternion.FromToRotation(Vector3.down, back));
        }
    }

    protected override void FixedUpdate()
    {
        if (isReturning) return;
        if (impact != ImpactState.None)
        {
            TickImpact();
            return;
        }
        base.FixedUpdate();
    }

    private void LateUpdate()
    {
        if (isReturning || impact != ImpactState.None || IsFired) return;
        float age = Time.time - spawnTime;
        ApplyAppear(age / appearTime);
        ApplySpin(prepareSpinTime > 0f ? age / prepareSpinTime : 1f);
    }

    // 지형(모터 충돌): 이번 이동 구간에서 먼저 닿은 Player를 처리한 뒤 끝에서 박힌다.
    protected override void OnHitSomething()
    {
        CheckMovementHits();
        if (isReturning || exploded || impact != ImpactState.None) return;
        BeginImpact((Vector2)transform.position + FireDirection * tipDistance, true);
    }

    protected override void HitTarget(HealthBase health, Vector2 hitPoint)
    {
        if (exploded || impact != ImpactState.None) return;
        BeginImpact(hitPoint, false);
    }

    // 적 공격 막 경계에서 터진다(막 안의 대상은 다치지 않는다).
    protected override void OnBlockedByBarrier(Vector2 point)
    {
        if (exploded || impact != ImpactState.None) return;
        barrierBlast = true;
        BeginImpact(point, false);
    }

    // 지형: 박힌 채 달아오른 뒤 터진다. 직격·막: 바로 터진다 — 피해를 주는 동안은 아직 날아가는 탄이라
    // 반격이 이 탄을 반사할 수 있다(속도도 그대로 남겨 반사 방향 계산에 쓴다).
    private void BeginImpact(Vector2 point, bool embed)
    {
        blastPoint = point;
        impactTime = Time.time;
        embedded = embed && embedTime > 0f;
        if (exhaust != null) exhaust.Cut(false);
        if (chainSpin != null) chainSpin.Speed = 0f;
        if (!embedded)
        {
            Explode();
            return;
        }
        velocity = Vector2.zero;
        impact = ImpactState.Embedded;
    }

    private void Explode()
    {
        if (exploded || isReturning) return;
        exploded = true;
        Vector3 at = new(blastPoint.x, blastPoint.y, transform.position.z);
        bool shieldInside = barrierBlast || (EnemyAttackBarriers.Any && !EnemyAttackBarriers.Inside(blastPoint));
        damaged.Clear();
        RaycastMotor2D.PrepareAttackQueries();
        motor.OverlapAttackCircle(at, explosionRadius, blastFilter, blastHits);
        foreach (var hit in blastHits)
        {
            if (hit == null) continue;
            var health = hit.GetComponentInParent<HealthBase>();
            if (!EnemyAttackTargets.Accepts(health) || !damaged.Add(health)) continue;
            if (shieldInside && EnemyAttackBarriers.Inside(hit.bounds.center)) continue;
            health.TakeDamage(damageInfo, at);
            // 반격이 이 탄을 거둬 갔으면(반사) 폭발 연출 없이 끝낸다.
            if (isReturning) return;
        }
        velocity = Vector2.zero;
        impact = ImpactState.Burning;
        impactTime = Time.time;
        if (FeedbackPlayer.Instance != null && explosionFeedback != null)
            FeedbackPlayer.Instance.PlayExact(explosionFeedback, at, Quaternion.identity);
        if (ownerFaction == Faction.Enemy) ProjectileImpactEvents.ReportEnemyStop(blastPoint);
    }

    private void TickImpact()
    {
        float t = Time.time - impactTime;
        if (impact == ImpactState.Embedded)
        {
            float k = Mathf.Clamp01(t / embedTime);
            ApplyEmbed(k);
            if (k >= 1f) Explode();
            return;
        }
        float b = Mathf.Clamp01(t / burnOutTime);
        ApplyBurnOut(b);
        if (b >= 1f) ReturnToPool();
    }

    // 나타남: 길이 방향으로 먼저 자라고 폭이 따라온다(회전은 ApplySpin).
    private void ApplyAppear(float k)
    {
        if (visualRoot == null) return;
        k = Mathf.Clamp01(k);
        float grow = 1f - Mathf.Pow(1f - k, 3f);
        visualRoot.localPosition = visualPosition;
        visualRoot.localScale = new Vector3(visualScale.x * Mathf.Lerp(.35f, 1f, grow), visualScale.y * Mathf.Lerp(.15f, 1f, grow), visualScale.z);
    }

    // 준비 회전 s 0~1: 그림 뿌리가 prepareSpinDegrees만큼 돌고(양 끝 천천히 — 옛 Clip의 기울기 0 키) 가운데 부품이 커진다. 1이면 발사 방향 그대로.
    private void ApplySpin(float s)
    {
        s = Mathf.Clamp01(s);
        float eased = s * s * (3f - 2f * s);
        if (visualRoot != null)
            visualRoot.localRotation = s >= 1f ? visualRotation : visualRotation * Quaternion.Euler(0f, 0f, prepareSpinDegrees * eased);
        float grow = Mathf.Lerp(prepareGrowFrom, 1f, eased);
        for (int i = 0; i < prepareGrow.Length; i++)
            if (prepareGrow[i] != null) prepareGrow[i].localScale = growScales[i] * grow;
    }

    // 박힘: 끝이 앞으로 파고들며 몸이 달아오른다.
    private void ApplyEmbed(float k)
    {
        if (visualRoot != null)
        {
            float push = 1f - Mathf.Pow(1f - Mathf.Clamp01(k * 1.6f), 2f);
            visualRoot.localPosition = visualPosition + Vector3.down * (embedDepth * push);
            visualRoot.localScale = visualScale;
        }
        Tint(k * .55f, 1f);
    }

    // 타 들어감: 끝 자리를 지키며 꼬리 쪽부터 줄고, 흰 열로 달아올랐다 흐려진다.
    private void ApplyBurnOut(float b)
    {
        if (visualRoot != null)
        {
            float sy = Mathf.Lerp(1f, .18f, b * b);
            float sx = Mathf.Lerp(1f, .55f, b);
            float shift = embedded ? embedDepth : 0f;
            visualRoot.localScale = new Vector3(visualScale.x * sx, visualScale.y * sy, visualScale.z);
            visualRoot.localPosition = visualPosition + Vector3.down * (shift + bodyHalfLength * (1f - sy));
        }
        Tint(Mathf.Lerp(.55f, 1f, Mathf.Clamp01(b * 2f)), 1f - b * b);
    }

    // heat 0~1: 흰 열로 섞는 정도, alpha 0~1: 남은 밝기(발광 그림은 가산이라 세기 0이면 보이지 않는다)
    private void Tint(float heat, float alpha)
    {
        heat = Mathf.Clamp01(heat);
        alpha = Mathf.Clamp01(alpha);
        for (int i = 0; i < bodySprites.Length; i++)
        {
            var r = bodySprites[i];
            if (r == null) continue;
            if (!glows[i])
            {
                Color c = Color.Lerp(baseColors[i], heatColor, heat);
                c.a = baseColors[i].a * alpha;
                r.color = c;
                continue;
            }
            Color e = baseEmissions[i];
            float peak = Mathf.Max(e.r, Mathf.Max(e.g, e.b));
            Color hot = new(heatColor.r * peak, heatColor.g * peak, heatColor.b * peak, e.a);
            SetGlow(r, Color.Lerp(e, hot, heat), baseIntensities[i] * alpha);
        }
    }

    private void SetGlow(SpriteRenderer r, Color emission, float intensity)
    {
        block ??= new MaterialPropertyBlock();
        r.GetPropertyBlock(block);
        block.SetColor(EmissionColorId, emission);
        block.SetFloat(IntensityId, intensity);
        r.SetPropertyBlock(block);
    }

    private void ResetVisual()
    {
        if (visualRoot != null)
        {
            visualRoot.localPosition = visualPosition;
            visualRoot.localScale = visualScale;
            visualRoot.localRotation = visualRotation;
        }
        for (int i = 0; i < prepareGrow.Length; i++)
            if (prepareGrow[i] != null) prepareGrow[i].localScale = growScales[i];
        for (int i = 0; i < bodySprites.Length; i++)
        {
            var r = bodySprites[i];
            if (r == null) continue;
            if (glows[i]) SetGlow(r, baseEmissions[i], baseIntensities[i]);
            else r.color = baseColors[i];
        }
    }

    protected override void ReturnToPool()
    {
        if (isReturning) return;
        if (exhaust != null) exhaust.Cut(false);
        base.ReturnToPool();
    }
}
