using System;
using UnityEngine;

/// <summary>
/// 파이오니어 2페이즈 환경 패턴으로 주기적으로 떨어지는 Player 크기만한 낙석(10차).
/// - 커다란 압착 스크랩 플랫폼과 달리 바닥에 닿으면 즉시 부서진다(발판으로 남지 않음).
/// - 물리 질의는 모두 보스의 RaycastMotor2D(RaycastFloorBelow·OverlapAttackBox)만 사용한다.
/// </summary>
[DisallowMultipleComponent]
public sealed class PioneerFallingRockHazard : MonoBehaviour
{
    public enum State { Warning, Falling, Shattered }

    [Header("참조")]
    [SerializeField] private Transform visualRoot;
    [SerializeField] private Transform spinRoot;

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
    private const float InitialFallSpeed = 2.5f;

    private readonly Collider2D[] hits = new Collider2D[6];
    private EnemyController owner;
    private PioneerPhase2ScrapRainDataSO settings;
    private Action<PioneerFallingRockHazard> onShattered;
    private State state = State.Warning;
    private float stateStart;
    private float floorY;
    private float spawnY;
    private float fallSpeed;
    private float spinRate;
    private float warningDurationCache = 0.72f;
    private float fallDurationFromTop = 0.9f;
    private float warningAge;
    private float warningPhase;
    private Vector2 size = new(1.25f, 1.35f);
    private Vector3 warningBaseScale = Vector3.one;
    private Vector3 columnBaseScale = Vector3.one;
    private bool baseScalesCached;
    private MaterialPropertyBlock warningBlock;
    private float[] warningBaseIntensity;
    private Color[] warningBaseColor;
    private LayerMask playerLayer;
    private bool hitPlayer;

    public State CurrentState => state;
    public bool IsAlive => state != State.Shattered && isActiveAndEnabled;
    public Vector2 Size => size;
    public Transform WarningTransform => warning;
    public Transform WarningColumnTransform => warningColumn;
    public float RemainingFallTime { get; private set; }
    public float TotalFallTime { get; private set; }
    public float WarningIntensity { get; private set; }
    public float WarningPulseHz { get; private set; }
    public float WarningFlash { get; private set; }

    private void Awake()
    {
        ResolveReferences();
    }

    private void ResolveReferences()
    {
        if (visualRoot == null) visualRoot = transform.Find("Visual");
        if (spinRoot == null && visualRoot != null) spinRoot = visualRoot.Find("SpinBody");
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
        Vector2 landingPoint, float startHeight, Action<PioneerFallingRockHazard> shatteredCallback, float minStartHeight = 4f)
    {
        ResolveReferences();
        owner = boss;
        settings = data;
        onShattered = shatteredCallback;
        floorY = landingPoint.y;
        spawnY = landingPoint.y + Mathf.Max(minStartHeight, startHeight);   // 집게 크레인은 쥔 스크랩 자리에서 떨어뜨린다(더 낮은 최소값)
        fallSpeed = 0f;
        spinRate = (Mathf.Abs(Mathf.RoundToInt(landingPoint.x)) % 2 == 0 ? 1f : -1f) * 145f;
        size = data != null && data.rockSize.x > 0.3f && data.rockSize.y > 0.3f ? data.rockSize : new Vector2(1.25f, 1.35f);
        playerLayer = LayerMask.GetMask("Player");
        hitPlayer = false;

        transform.position = new Vector3(landingPoint.x, floorY, 0f);
        transform.rotation = Quaternion.identity;

        if (visualRoot != null)
        {
            visualRoot.gameObject.SetActive(false);
            visualRoot.localPosition = new Vector3(0f, spawnY - floorY, 0f);
            visualRoot.localRotation = Quaternion.identity;
        }
        if (spinRoot != null) spinRoot.localRotation = Quaternion.identity;

        warningDurationCache = settings != null ? Mathf.Max(0.15f, settings.rockWarningDuration) : 0.72f;
        float g = settings != null ? settings.rockFallGravity : 30f;
        float maxV = settings != null ? settings.rockMaxFallSpeed : 26f;
        fallDurationFromTop = FallTime(Mathf.Max(0f, spawnY - floorY), InitialFallSpeed, g, maxV);
        TotalFallTime = warningDurationCache + fallDurationFromTop;
        RemainingFallTime = TotalFallTime;
        warningAge = 0f;
        warningPhase = 0f;

        state = State.Warning;
        stateStart = Time.time;
        SetWarningVisible(true);
        UpdateWarningPresentation(0f);
    }

    private void OnDisable()
    {
        SetWarningVisible(false);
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

        float g = settings != null ? settings.rockFallGravity : 30f;
        float maxV = settings != null ? settings.rockMaxFallSpeed : 26f;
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

        float pop = Mathf.Lerp(warningAppearScale, 1f, EaseOut(Mathf.Clamp01(warningAge / warningAppearDuration)));
        warning.localPosition = Vector3.zero;
        warning.localRotation = Quaternion.identity;
        warning.localScale = warningBaseScale * (Mathf.Lerp(warningMinScale, 1f, progress) * pop);

        if (warningColumn != null)
        {
            float grow = EaseOut(Mathf.Clamp01(warningAge / warningColumnGrowDuration));
            warningColumn.localScale = new Vector3(columnBaseScale.x, columnBaseScale.y * Mathf.Lerp(0.2f, 1f, grow), columnBaseScale.z);
        }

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
        if (state == State.Shattered) return;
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
            float g = settings != null ? settings.rockFallGravity : 30f;
            float maxV = settings != null ? settings.rockMaxFallSpeed : 26f;
            float prevLocalY = visualRoot != null ? visualRoot.localPosition.y : 0f;
            fallSpeed = Mathf.Min(maxV, fallSpeed + g * Time.fixedDeltaTime);
            float nextLocalY = prevLocalY - fallSpeed * Time.fixedDeltaTime;

            CheckPlayerHit(floorY + Mathf.Max(0f, nextLocalY), floorY + prevLocalY);

            if (nextLocalY <= 0f)
            {
                ShatterOnFloor();
            }
            else if (visualRoot != null)
            {
                visualRoot.localPosition = new Vector3(0f, nextLocalY, 0f);
                var rotator = spinRoot != null ? spinRoot : visualRoot;
                rotator.Rotate(0f, 0f, spinRate * Time.fixedDeltaTime);
            }
        }
    }

    private void CheckPlayerHit(float lowBottomY, float highBottomY)
    {
        if (hitPlayer || owner == null || owner.Motor == null || settings == null) return;
        float damage = settings.rockDamageInfo.damage;
        if (damage <= 0f) return;

        float minY = lowBottomY;
        float maxY = highBottomY + size.y;
        var center = new Vector2(transform.position.x, (minY + maxY) * 0.5f);
        var boxSize = new Vector2(size.x * 0.92f, Mathf.Max(size.y, maxY - minY));
        int count = owner.Motor.OverlapAttackBox(center, boxSize, 0f, hits, playerLayer);
        for (int i = 0; i < count; i++)
        {
            // Player 또는 ServerHealth(폐광 적재 광차·서버 코어 — 집게 크레인 스크랩이 광차를 노릴 때, 2026-12-19)
            var health = EnemyAttackTargets.Of(hits[i]);
            if (health == null || health is PlayerHealth player && player.IsDead) continue;
            hitPlayer = true;
            health.TakeDamage(EnemyEliteAffix.Scaled(owner, settings.rockDamageInfo), center);
            break;
        }
    }

    private void ShatterOnFloor()
    {
        if (state == State.Shattered) return;
        state = State.Shattered;
        SetWarningVisible(false);
        if (visualRoot != null) visualRoot.gameObject.SetActive(false);

        var fb = settings != null ? (settings.rockBreakFeedback != null ? settings.rockBreakFeedback : settings.playerBreakFeedback) : null;
        if (fb != null && FeedbackPlayer.Instance != null)
            FeedbackPlayer.Instance.Play(fb, new Vector2(transform.position.x, floorY + size.y * 0.35f));

        onShattered?.Invoke(this);
        Destroy(gameObject);
    }

    public void ForceCleanup()
    {
        if (state == State.Shattered) return;
        state = State.Shattered;
        SetWarningVisible(false);
        Destroy(gameObject);
    }
}
