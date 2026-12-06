using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 파이오니어 2페이즈에서 하늘에서 떨어지는 대형 고철 덩어리(10차 압착 스크랩 → 11차 2026-12-06 고철 덩어리).
/// - 낙하 중: RaycastMotor2D 바닥 질의로 구한 착지점까지 중력 가속 낙하하며 바닥에 닿아도 부서지지 않는다.
/// - 착지 후: 2026-12-06 사용자 요청으로 더 이상 발판이 아니다. 서거나 막히는 충돌체가 없고(Player·보스 모두 통과), Player 공격을 받는 Hurtbox만 켠다.
/// - Player 공격: DestructibleProp(EnemyHealth + Layer 10 Hurtbox)을 통해 피해·파괴 가능(추가 적 탄막 없음).
/// - Pioneer 접촉: 보스가 어떤 방식으로 움직이든(돌진·후방 돌진·땅속 습격·회전) 몸이 닿으면 보스를 멈추지 않고 그 자리에서 부서진다
///   (PioneerPhase2ScrapRain이 매 프레임 보스 몸 윤곽과 비교한다 — Physics2D 질의 없이 등록 목록만 본다).
/// 클래스 이름은 직렬화 참조(PioneerPhase2ScrapRainDataSO.pilePrefab)를 지키려고 그대로 둔다.
/// </summary>
[DisallowMultipleComponent]
public sealed class PioneerFallingScrapPlatform : MonoBehaviour
{
    public enum State { Warning, Falling, Landed, Broken }

    private static readonly List<PioneerFallingScrapPlatform> activePiles = new();
    public static IReadOnlyList<PioneerFallingScrapPlatform> ActivePiles => activePiles;

    [Header("참조")]
    [SerializeField] private DestructibleProp destructible;
    [SerializeField] private BoxCollider2D hurtboxCollider;
    [SerializeField] private Transform visualRoot;
    [SerializeField] private Renderer bodyRenderer;
    [SerializeField] private Renderer detailRenderer;

    [Header("바닥 경고(Admin 낙하 큐브 양식)")]
    [SerializeField] private Transform warning;
    [Tooltip("떨어질 자리 위로 이어지는 낙하 경로 기둥(경고의 자식, 나타날 때 위로 자라난다)")]
    [SerializeField] private Transform warningColumn;
    [SerializeField] private SpriteRenderer[] warningRenderers;
    [Tooltip("생성 직후 경고 크기(착지 순간 1)")]
    [SerializeField, Range(0.1f, 1f)] private float warningMinScale = 0.85f;
    [Tooltip("생성 직후 경고 밝기(착지 순간 1)")]
    [SerializeField, Range(0f, 1f)] private float warningMinIntensity = 0.6f;
    [Tooltip("나타날 때 이 배율로 크게 시작해 warningAppearDuration 동안 줄어든다")]
    [SerializeField, Min(1f)] private float warningAppearScale = 1.3f;
    [SerializeField, Min(0.01f)] private float warningAppearDuration = 0.12f;
    [Tooltip("낙하 경로 기둥이 위로 자라나는 시간(초)")]
    [SerializeField, Min(0.01f)] private float warningColumnGrowDuration = 0.25f;
    [Tooltip("맥동 횟수(Hz): 생성 직후(x) → 착지 직전(y). 착지가 가까울수록 빨라진다")]
    [SerializeField] private Vector2 warningPulseRate = new(3f, 12f);
    [Tooltip("맥동으로 어두워지는 깊이(0이면 맥동 없음)")]
    [SerializeField, Range(0f, 1f)] private float warningPulseDepth = 0.45f;
    [Tooltip("착지 이 시간(초) 전부터 흰빛으로 번쩍인다")]
    [SerializeField, Min(0f)] private float warningFlashTime = 0.15f;
    [SerializeField] private Color warningFlashColor = Color.white;
    [Tooltip("번쩍일 때 흰빛으로 바뀌는 정도")]
    [SerializeField, Range(0f, 1f)] private float warningFlashAmount = 0.7f;

    private static readonly int IntensityId = Shader.PropertyToID("_Intensity");
    private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");
    private const float InitialFallSpeed = 2f;

    private EnemyController owner;
    private PioneerPhase2ScrapRainDataSO settings;
    private Action<PioneerFallingScrapPlatform, bool> onRemoved;
    private State state = State.Warning;
    private float stateStart;
    private float floorY;
    private float spawnY;
    private float fallSpeed;
    private float warningDurationCache = 0.65f;
    private float fallDurationFromTop = 0.9f;
    private float warningAge;
    private float warningPhase;
    private Vector2 size = new(4.2f, 3.4f);
    private Vector3 warningBaseScale = Vector3.one;
    private Vector3 columnBaseScale = Vector3.one;
    private bool baseScalesCached;
    private MaterialPropertyBlock warningBlock;
    private float[] warningBaseIntensity;
    private Color[] warningBaseColor;
    private bool registered;

    public State CurrentState => state;
    public bool IsLanded => state == State.Landed;
    public bool IsAlive => state != State.Broken && isActiveAndEnabled;
    public EnemyController Owner => owner;
    public Vector2 Size => size;
    public Transform WarningTransform => warning;
    public Transform WarningColumnTransform => warningColumn;
    public float RemainingFallTime { get; private set; }
    public float TotalFallTime { get; private set; }
    public float WarningIntensity { get; private set; }
    public float WarningPulseHz { get; private set; }
    public float WarningFlash { get; private set; }
    /// <summary>착지 자리의 범위(바닥 가운데 원점, 월드).</summary>
    public Bounds WorldBounds => new(new Vector3(transform.position.x, transform.position.y + size.y * 0.5f, 0f),
        new Vector3(size.x, size.y, 1f));
    /// <summary>지금 보이는 덩어리의 범위(월드). 떨어지는 중에는 그림이 있는 높이를 쓴다.</summary>
    public Bounds CurrentBounds
    {
        get
        {
            float lift = state == State.Falling && visualRoot != null ? Mathf.Max(0f, visualRoot.localPosition.y) : 0f;
            return new Bounds(new Vector3(transform.position.x, transform.position.y + lift + size.y * 0.5f, 0f), new Vector3(size.x, size.y, 1f));
        }
    }
    public BoxCollider2D HurtboxCollider => hurtboxCollider;
    public DestructibleProp Destructible => destructible;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() => activePiles.Clear();

    private void Awake()
    {
        ResolveReferences();
    }

    private void ResolveReferences()
    {
        if (destructible == null) destructible = GetComponent<DestructibleProp>();
        if (hurtboxCollider == null)
        {
            var hb = transform.Find("Hurtbox");
            if (hb != null) hurtboxCollider = hb.GetComponent<BoxCollider2D>();
        }
        if (visualRoot == null) visualRoot = transform.Find("Visual");
        if (warning == null) warning = transform.Find("Warning");
        if (warningColumn == null && warning != null) warningColumn = warning.Find("Column");
        if ((warningRenderers == null || warningRenderers.Length == 0) && warning != null)
            warningRenderers = warning.GetComponentsInChildren<SpriteRenderer>(true);
        if (!baseScalesCached)
        {
            if (warning != null) warningBaseScale = warning.localScale;
            if (warningColumn != null) columnBaseScale = warningColumn.localScale;
            baseScalesCached = true;
        }
        CacheWarningMaterials();
    }

    private void CacheWarningMaterials()
    {
        if (warningBlock == null) warningBlock = new MaterialPropertyBlock();
        int count = warningRenderers != null ? warningRenderers.Length : 0;
        if (warningBaseIntensity != null && warningBaseIntensity.Length == count) return;
        warningBaseIntensity = new float[count];
        warningBaseColor = new Color[count];
        for (int i = 0; i < count; i++)
        {
            var mat = warningRenderers[i] != null ? warningRenderers[i].sharedMaterial : null;
            warningBaseIntensity[i] = mat != null && mat.HasProperty(IntensityId) ? mat.GetFloat(IntensityId) : 1f;
            warningBaseColor[i] = mat != null && mat.HasProperty(EmissionColorId) ? mat.GetColor(EmissionColorId) : Color.white;
        }
    }

    public void Initialize(EnemyController boss, PioneerPhase2ScrapRainDataSO data,
        Vector2 landingPoint, float startHeight, Action<PioneerFallingScrapPlatform, bool> removedCallback)
    {
        ResolveReferences();
        owner = boss;
        settings = data;
        onRemoved = removedCallback;
        floorY = landingPoint.y;
        spawnY = landingPoint.y + Mathf.Max(4f, startHeight);
        fallSpeed = 0f;
        size = data != null && data.pileSize.x > 0.5f && data.pileSize.y > 0.5f ? data.pileSize : new Vector2(4.2f, 3.4f);

        transform.position = new Vector3(landingPoint.x, floorY, 0f);
        transform.rotation = Quaternion.identity;

        ConfigureColliders(false);

        if (destructible != null)
        {
            destructible.maxHP = data != null ? Mathf.Max(1f, data.pileMaxHealth) : 120f;
            destructible.ResetHealth();
            destructible.Broken -= HandlePlayerBroken;
            destructible.Broken += HandlePlayerBroken;
        }

        if (visualRoot != null)
        {
            visualRoot.gameObject.SetActive(false);
            visualRoot.localPosition = new Vector3(0f, spawnY - floorY, 0f);
        }

        warningDurationCache = settings != null ? Mathf.Max(0.15f, settings.warningDuration) : 0.65f;
        float g = settings != null ? settings.fallGravity : 34f;
        float maxV = settings != null ? settings.maxFallSpeed : 32f;
        fallDurationFromTop = FallTime(Mathf.Max(0f, spawnY - floorY), InitialFallSpeed, g, maxV);
        TotalFallTime = warningDurationCache + fallDurationFromTop;
        RemainingFallTime = TotalFallTime;
        warningAge = 0f;
        warningPhase = 0f;

        state = State.Warning;
        stateStart = Time.time;
        SetWarningVisible(true);
        UpdateWarningPresentation(0f);
        Register();
    }

    private void Register()
    {
        if (!registered)
        {
            activePiles.Add(this);
            registered = true;
        }
    }

    private void Unregister()
    {
        if (registered)
        {
            activePiles.Remove(this);
            registered = false;
        }
    }

    private void OnDisable()
    {
        Unregister();
        if (destructible != null) destructible.Broken -= HandlePlayerBroken;
        ConfigureColliders(false);
        SetWarningVisible(false);
    }

    // 착지한 덩어리에는 Player 공격을 받는 Hurtbox(Enemy 레이어 트리거)만 켠다. 서거나 막히는 충돌체는 없다(2026-12-06).
    private void ConfigureColliders(bool active)
    {
        if (hurtboxCollider == null) return;
        hurtboxCollider.size = size + new Vector2(0.12f, 0.12f);
        hurtboxCollider.offset = new Vector2(0f, size.y * 0.5f);
        hurtboxCollider.enabled = active;
        Physics2D.SyncTransforms();
        RaycastMotor2D.InvalidateAttackQuerySync();
    }

    private void SetWarningVisible(bool visible)
    {
        if (warningRenderers == null) return;
        for (int i = 0; i < warningRenderers.Length; i++)
            if (warningRenderers[i] != null) warningRenderers[i].enabled = visible;
    }

    private void UpdateWarningPresentation(float dt)
    {
        if (warning == null) return;
        warningAge += dt;

        // 착지까지 남은 시간: 예고 구간 남은 시간 + 위에서 바닥까지 낙하 시간(낙하 중에는 현재 높이·속도 기준)
        float g = settings != null ? settings.fallGravity : 34f;
        float maxV = settings != null ? settings.maxFallSpeed : 32f;
        if (state == State.Warning)
        {
            float remainWarn = Mathf.Max(0f, warningDurationCache - (Time.time - stateStart));
            RemainingFallTime = remainWarn + fallDurationFromTop;
        }
        else if (state == State.Falling)
        {
            float h = visualRoot != null ? Mathf.Max(0f, visualRoot.localPosition.y) : 0f;
            RemainingFallTime = FallTime(h, fallSpeed, g, maxV);
        }
        else
        {
            RemainingFallTime = 0f;
        }

        float progress = TotalFallTime > 0.0001f ? 1f - Mathf.Clamp01(RemainingFallTime / TotalFallTime) : 1f;

        // 크기: 나타날 때 크게 시작해 줄어든 뒤, 착지가 가까울수록 제 크기(1)로 커진다(AdminFallingCube 동일 양식).
        float pop = Mathf.Lerp(warningAppearScale, 1f, EaseOut(Mathf.Clamp01(warningAge / warningAppearDuration)));
        warning.localPosition = Vector3.zero;
        warning.localRotation = Quaternion.identity;
        warning.localScale = warningBaseScale * (Mathf.Lerp(warningMinScale, 1f, progress) * pop);

        // 낙하 경로 기둥: 바닥에서 위로 자라난다.
        if (warningColumn != null)
        {
            float grow = EaseOut(Mathf.Clamp01(warningAge / warningColumnGrowDuration));
            warningColumn.localScale = new Vector3(columnBaseScale.x, columnBaseScale.y * Mathf.Lerp(0.2f, 1f, grow), columnBaseScale.z);
        }

        // 밝기·맥동·직전 흰빛 번쩍임
        WarningPulseHz = Mathf.Lerp(warningPulseRate.x, warningPulseRate.y, progress * progress);
        warningPhase = Mathf.Repeat(warningPhase + WarningPulseHz * dt, 1f);
        float pulse = 1f - warningPulseDepth * (0.5f - 0.5f * Mathf.Cos(warningPhase * 2f * Mathf.PI));
        WarningFlash = warningFlashTime > 0f ? Mathf.Clamp01(1f - RemainingFallTime / warningFlashTime) : 0f;
        WarningIntensity = Mathf.Lerp(warningMinIntensity, 1f, progress) * Mathf.Lerp(pulse, 1f, WarningFlash);

        if (warningRenderers == null || warningBaseIntensity == null) return;
        for (int i = 0; i < warningBaseIntensity.Length; i++)
        {
            var r = warningRenderers[i];
            if (r == null) continue;
            r.GetPropertyBlock(warningBlock);
            warningBlock.SetFloat(IntensityId, warningBaseIntensity[i] * WarningIntensity);
            warningBlock.SetColor(EmissionColorId, Color.Lerp(warningBaseColor[i], warningFlashColor, WarningFlash * warningFlashAmount));
            r.SetPropertyBlock(warningBlock);
        }
    }

    private static float FallTime(float h, float v, float gravity, float maxSpeed)
    {
        if (h <= 0f) return 0f;
        float g = Mathf.Max(0.1f, gravity);
        float vMax = Mathf.Max(0.1f, maxSpeed);
        v = Mathf.Clamp(v, 0f, vMax);
        float accelTime = (vMax - v) / g;
        float accelDistance = v * accelTime + 0.5f * g * accelTime * accelTime;
        if (h <= accelDistance)
            return (Mathf.Sqrt(v * v + 2f * g * h) - v) / g;
        return accelTime + (h - accelDistance) / vMax;
    }

    private static float EaseOut(float t) => 1f - (1f - t) * (1f - t);

    private void LateUpdate()
    {
        if (state == State.Warning || state == State.Falling)
            UpdateWarningPresentation(Time.deltaTime);
    }

    private void FixedUpdate()
    {
        if (state == State.Broken) return;
        float elapsed = Time.time - stateStart;

        if (state == State.Warning)
        {
            float warnDur = warningDurationCache;
            if (elapsed >= warnDur)
            {
                state = State.Falling;
                stateStart = Time.time;
                fallSpeed = InitialFallSpeed;
                if (visualRoot != null)
                {
                    visualRoot.gameObject.SetActive(true);
                    visualRoot.localPosition = new Vector3(0f, spawnY - floorY, 0f);
                }
            }
            return;
        }

        if (state == State.Falling)
        {
            float g = settings != null ? settings.fallGravity : 34f;
            float maxV = settings != null ? settings.maxFallSpeed : 32f;
            fallSpeed = Mathf.Min(maxV, fallSpeed + g * Time.fixedDeltaTime);
            float y = visualRoot != null ? visualRoot.localPosition.y - fallSpeed * Time.fixedDeltaTime : 0f;
            if (y <= 0f)
            {
                Land();
            }
            else if (visualRoot != null)
            {
                visualRoot.localPosition = new Vector3(0f, y, 0f);
            }
        }
    }

    private void Land()
    {
        state = State.Landed;
        stateStart = Time.time;
        fallSpeed = 0f;
        if (visualRoot != null)
        {
            visualRoot.gameObject.SetActive(true);
            visualRoot.localPosition = Vector3.zero;
        }
        SetWarningVisible(false);
        ConfigureColliders(true);
        PlayFeedback(settings != null ? settings.landFeedback : null, new Vector2(transform.position.x, floorY));
    }

    private void HandlePlayerBroken(IDungeonBreakable _)
    {
        if (state == State.Broken) return;
        state = State.Broken;
        Unregister();
        ConfigureColliders(false);
        SetWarningVisible(false);
        if (visualRoot != null) visualRoot.gameObject.SetActive(false);
        PlayFeedback(settings != null ? settings.playerBreakFeedback : null, WorldBounds.center);
        onRemoved?.Invoke(this, false);
        Destroy(gameObject);
    }

    /// <summary>
    /// 파이오니어의 몸·드릴·습격에 닿아 부서질 때 호출된다(추가 스크랩 탄막 없음). 보스는 멈추지 않는다.
    /// 떨어지는 중에 닿으면 지금 그림이 있는 자리에서 부서진다.
    /// </summary>
    public bool BreakByBoss(EnemyController boss)
    {
        if (state == State.Broken || state == State.Warning) return false;
        Vector2 center = CurrentBounds.center;
        state = State.Broken;
        Unregister();
        if (destructible != null) destructible.Broken -= HandlePlayerBroken;
        ConfigureColliders(false);
        SetWarningVisible(false);
        if (visualRoot != null) visualRoot.gameObject.SetActive(false);

        PlayFeedback(settings != null ? settings.bossShatterFeedback : null, center);
        onRemoved?.Invoke(this, true);
        Destroy(gameObject);
        return true;
    }

    public bool ShatterByBoss(EnemyController boss, Vector2 impulseDir) => BreakByBoss(boss);

    public void ForceCleanup()
    {
        if (state == State.Broken) return;
        state = State.Broken;
        Unregister();
        if (destructible != null) destructible.Broken -= HandlePlayerBroken;
        ConfigureColliders(false);
        SetWarningVisible(false);
        Destroy(gameObject);
    }

    /// <summary>
    /// 보스 공격 범위(AABB)와 겹치는 낙하·착지 덩어리를 즉시 부순다(예고 중인 것은 제외).
    /// Physics2D 질의 없이 등록된 활성 목록의 지금 범위(CurrentBounds)만 비교한다.
    /// </summary>
    public static int TryShatterInBounds(EnemyController boss, Bounds attackBounds, Vector2 impulseDir)
    {
        if (activePiles.Count == 0) return 0;
        int shattered = 0;
        for (int i = activePiles.Count - 1; i >= 0; i--)
        {
            var pile = activePiles[i];
            if (!IsBreakableBy(pile, boss)) continue;
            var b = pile.CurrentBounds;
            b.center = new Vector3(b.center.x, b.center.y, attackBounds.center.z);
            if (b.Intersects(attackBounds) && pile.ShatterByBoss(boss, impulseDir)) shattered++;
        }
        return shattered;
    }

    /// <summary>
    /// 보스 몸 윤곽(월드 다각형 hull[0..count))이나 드릴(밑동 → 끝, 굵기 drillRadius)에 닿은 낙하·착지 덩어리를 부순다(2026-12-06).
    /// 어떤 이동이든 보스 몸이 덩어리에 닿으면 부서진다 — PioneerPhase2ScrapRain이 매 프레임 부른다.
    /// </summary>
    public static int ShatterTouching(EnemyController boss, Vector2[] hull, int count, Vector2 drillBase, Vector2 drillTip, float drillRadius, Vector2 impulseDir)
    {
        if (activePiles.Count == 0) return 0;
        int shattered = 0;
        for (int i = activePiles.Count - 1; i >= 0; i--)
        {
            var pile = activePiles[i];
            if (!IsBreakableBy(pile, boss)) continue;
            var b = pile.CurrentBounds;
            Rect rect = Rect.MinMaxRect(b.min.x, b.min.y, b.max.x, b.max.y);
            bool touched = PolygonTouchesRect(hull, count, rect)
                || SegmentTouchesRect(drillBase, drillTip, Rect.MinMaxRect(rect.xMin - drillRadius, rect.yMin - drillRadius, rect.xMax + drillRadius, rect.yMax + drillRadius));
            if (touched && pile.ShatterByBoss(boss, impulseDir)) shattered++;
        }
        return shattered;
    }

    private static bool IsBreakableBy(PioneerFallingScrapPlatform pile, EnemyController boss)
    {
        if (pile == null || !pile.IsAlive || pile.state == State.Warning) return false;
        return boss == null || pile.owner == null || pile.owner == boss;
    }

    // 다각형(볼록이 아니어도 된다)과 사각형이 겹치는지: 변이 사각형을 지나거나, 꼭짓점이 사각형 안이거나, 사각형이 다각형 안에 있다.
    private static bool PolygonTouchesRect(Vector2[] poly, int count, Rect rect)
    {
        if (poly == null || count < 3) return false;
        for (int i = 0; i < count; i++)
        {
            Vector2 a = poly[i], b = poly[(i + 1) % count];
            if (SegmentTouchesRect(a, b, rect)) return true;
        }
        return PointInPolygon(rect.center, poly, count);
    }

    private static bool PointInPolygon(Vector2 p, Vector2[] poly, int count)
    {
        bool inside = false;
        for (int i = 0, j = count - 1; i < count; j = i++)
        {
            Vector2 a = poly[i], b = poly[j];
            if ((a.y > p.y) != (b.y > p.y) && p.x < (b.x - a.x) * (p.y - a.y) / (b.y - a.y) + a.x) inside = !inside;
        }
        return inside;
    }

    // 선분과 사각형: 끝점이 안에 있거나, 선분을 사각형으로 잘랐을 때 남는 구간이 있다(Liang–Barsky).
    private static bool SegmentTouchesRect(Vector2 a, Vector2 b, Rect rect)
    {
        if (rect.Contains(a) || rect.Contains(b)) return true;
        float t0 = 0f, t1 = 1f;
        Vector2 d = b - a;
        if (!Clip(-d.x, a.x - rect.xMin, ref t0, ref t1)) return false;
        if (!Clip(d.x, rect.xMax - a.x, ref t0, ref t1)) return false;
        if (!Clip(-d.y, a.y - rect.yMin, ref t0, ref t1)) return false;
        if (!Clip(d.y, rect.yMax - a.y, ref t0, ref t1)) return false;
        return t0 <= t1;
    }

    private static bool Clip(float p, float q, ref float t0, ref float t1)
    {
        if (Mathf.Approximately(p, 0f)) return q >= 0f;
        float r = q / p;
        if (p < 0f) { if (r > t1) return false; if (r > t0) t0 = r; }
        else { if (r < t0) return false; if (r < t1) t1 = r; }
        return true;
    }

    private static void PlayFeedback(FeedbackDataSO feedback, Vector2 at)
    {
        if (feedback != null && FeedbackPlayer.Instance != null)
            FeedbackPlayer.Instance.Play(feedback, at);
    }
}
