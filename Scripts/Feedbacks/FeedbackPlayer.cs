using System.Collections;
using System.Collections.Generic;
using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

public class FeedbackPlayer : MonoBehaviour
{
    public static FeedbackPlayer Instance { get; private set; }

    [Header("Impulse Settings")]
    [SerializeField] private int initialImpulsePoolSize = 5;
    [SerializeField] private CinemachineImpulseSource shortImpulsePrefab;
    [SerializeField] private CinemachineImpulseSource continuousImpulsePrefab;

    [Header("Shake Limit")]
    [SerializeField] private float shakeWindow = 0.08f;
    [SerializeField] private float shakeCombineMultiplier = 0.35f;
    [SerializeField] private float maxShakePerWindow = 1.5f;
    [SerializeField] private float dominantShakeThreshold = 0.8f;
    [SerializeField] private float overrideThresholdMultiplier = 1.2f;

    [Header("Particle Pool")]
    [SerializeField] private int particlePoolPerPrefab = 5;

    [Header("Volume")]
    [SerializeField] private Volume globalVolume;

    private readonly List<CinemachineImpulseSource> shortImpulsePool = new();
    private readonly List<CinemachineImpulseSource> continuousImpulsePool = new();
    private readonly Dictionary<GameObject, Queue<GameObject>> particlePools = new();
    private readonly List<ParticleSystem> particleClearBuffer = new();
    private readonly Dictionary<GameObject, CharacterController2D> particleOwners = new();

    private Transform impulseRoot;
    private Transform particleRoot;
    private Transform inactiveParticleRoot;

    private Vignette vignette;
    private Bloom bloom;
    private ChromaticAberration chroma;
    private ColorAdjustments colorAdjust;

    private float defaultVignetteIntensity;
    private Color defaultVignetteColor;
    private float defaultSaturation;
    private float defaultBloomIntensity;
    private float bloomScale = 1f;
    private float flashScale = 1f;

    public void ApplyAccessibility(float bloomAmount, float flashAmount)
    {
        bloomScale = Mathf.Clamp01(bloomAmount);
        flashScale = Mathf.Clamp01(flashAmount);
        if (bloom != null) bloom.intensity.value = defaultBloomIntensity * bloomScale;
    }
    private float defaultChromatic;
    private Color defaultColorAdjust;

    // shake aggregation
    private float shakeTimer = 0f;
    private float pendingShakeIntensity = 0f;
    private float pendingShakeDuration = 0f;
    private Vector3 pendingShakePosition = Vector3.zero;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;

        // Impulse들을 담을 부모 오브젝트
        impulseRoot = new GameObject("ImpulsePool").transform;
        impulseRoot.SetParent(transform);

        particleRoot = new GameObject("ParticlePool").transform;
        particleRoot.SetParent(transform);

        var inactiveParticles = new GameObject("InactiveParticleCreation");
        inactiveParticles.SetActive(false);
        inactiveParticleRoot = inactiveParticles.transform;
        inactiveParticleRoot.SetParent(particleRoot, false);

        // 미리 여러 개 만들어두기
        for (int i = 0; i < initialImpulsePoolSize; i++)
        {
            if (shortImpulsePrefab != null)
                CreateImpulseSource(shortImpulsePrefab, shortImpulsePool);

            if (continuousImpulsePrefab != null)
                CreateImpulseSource(continuousImpulsePrefab, continuousImpulsePool);
        }

        // Volume Component 연결
        CacheVolumeComponents();

        // 임시코드
        var options = OptionSettingsService.Instance != null ? OptionSettingsService.Instance.Current : DataManager.Instance.Options;
        ApplyAccessibility(options.bloom, options.flash);
        OptionSettingsService.ApplyTiming(options);
    }
    private void OnDestroy()
    {
        if (Instance == this)
            Instance = null;
    }
    private void Update()
    {
        UpdateShakeWindow();
    }
    private void CacheVolumeComponents()
    {
        if (globalVolume == null || globalVolume.profile == null)
            return;

        if (globalVolume.profile.TryGet(out vignette))
        {
            defaultVignetteIntensity = vignette.intensity.value;
            defaultVignetteColor = vignette.color.value;
        }

        if (globalVolume.profile.TryGet(out bloom))
            defaultBloomIntensity = bloom.intensity.value;

        if (globalVolume.profile.TryGet(out chroma))
            defaultChromatic = chroma.intensity.value;

        if (globalVolume.profile.TryGet(out colorAdjust))
        {
            defaultColorAdjust = colorAdjust.colorFilter.value;
            defaultSaturation = colorAdjust.saturation.value;
        }
    }

    #region ImpulsePool
    private CinemachineImpulseSource CreateImpulseSource(CinemachineImpulseSource prefab, List<CinemachineImpulseSource> pool)
    {
        var src = Instantiate(prefab, impulseRoot);

        pool.Add(src);
        return src;
    }

    private CinemachineImpulseSource GetImpulse(bool isContinuous)
    {
        var pool = isContinuous ? continuousImpulsePool : shortImpulsePool;
        var prefab = isContinuous ? continuousImpulsePrefab : shortImpulsePrefab;

        if (pool.Count == 0)
            return CreateImpulseSource(prefab, pool);

        var src = pool[0];
        pool.RemoveAt(0);
        pool.Add(src);

        return src;
    }
    #endregion

    #region EffectPool
    private GameObject GetParticleObject(GameObject prefab)
    {
        if (!particlePools.ContainsKey(prefab))
            particlePools[prefab] = new Queue<GameObject>();

        var pool = particlePools[prefab];

        // pool에 남은게 없으면 새로 생성
        if (pool.Count == 0)
        {
            for (int i = 0; i < Mathf.Max(1, particlePoolPerPrefab); i++)
            {
                // 위치가 정해지기 전에 OnEnable과 Play On Awake가 실행되지 않도록 복제한다.
                var obj = Instantiate(prefab, inactiveParticleRoot);
                obj.SetActive(false);
                obj.transform.SetParent(particleRoot, false);
                pool.Enqueue(obj);
            }
        }

        return pool.Dequeue();
    }

    private void ReturnParticle(GameObject prefab, GameObject obj)
    {
        if (obj == null) return;
        obj.GetComponentsInChildren(true, particleClearBuffer);
        foreach (var particles in particleClearBuffer)
            particles.Clear(false);
        particleClearBuffer.Clear();
        particleOwners.Remove(obj);
        obj.SetActive(false);
        particlePools[prefab].Enqueue(obj);
    }
    #endregion

    // ─────────────────────────────────
    // 외부에서 호출하는 API
    // ─────────────────────────────────
    public void Play(FeedbackDataSO data, Transform spawnPoint, CharacterController2D owner = null)
    {
        if (data == null || spawnPoint == null) return;

        Vector3 pos = spawnPoint.TransformPoint(data.offset);
        PlayInternal(data, pos, spawnPoint.rotation, owner);
    }

    // Offset 적용
    public void Play(FeedbackDataSO data, Vector3 worldPos, CharacterController2D owner = null)
    {
        if (data == null) return;

        Vector3 pos = worldPos + data.offset;
        PlayInternal(data, pos, Quaternion.identity, owner);
    }

    // Offset 미적용시
    public void PlayExact(FeedbackDataSO data, Vector3 worldPos, Quaternion rot, CharacterController2D owner = null,
        SoundOptions soundOverride = null)
    {
        if (data == null) return;

        PlayInternal(data, worldPos, rot, owner, soundOverride);
    }
    internal void PromoteOwnedParticles(CharacterController2D owner, SwordFinisherCinematic cinematic)
    {
        foreach (var (effect, source) in particleOwners)
            if (source == owner && effect != null && effect.activeInHierarchy)
                cinematic.PromoteFeedback(effect);
    }

    internal void PlayNetwork(FeedbackDataSO data, Vector3 point, Quaternion rotation, bool personal, bool burst)
    {
        if (data == null) return;
        PlayInternal(data, point, rotation, null, null, replica: !personal && !burst, personal: personal, burst: burst);
    }

    private void PlayInternal(FeedbackDataSO data, Vector3 pos, Quaternion rot, CharacterController2D owner,
        SoundOptions soundOverride = null, bool replica = false, bool personal = false, bool burst = false)
    {
        if (!replica && !personal && !burst)
            CoopSession.Instance?.WorldEffect(data, pos, rot);
        // Particle
        foreach (var prefab in data.particlePrefabs)
        {
            GameObject obj = GetParticleObject(prefab);

            obj.transform.SetPositionAndRotation(pos, rot);
            if (owner != null)
            {
                particleOwners[obj] = owner;
                SwordFinisherCinematic.For(owner)?.PromoteFeedback(obj);
            }
            obj.SetActive(true);
            StartCoroutine(ReturnWhenFinished(prefab, obj, data.lifeTime));
        }

        // 9차(2026-12-03): 위치 기반 음소거 자리(Player가 보지 않는 연구소 서버 홀 등)면 소리와 화면 흔들림, 히트스톱, 화면 효과를 내지 않는다.
        bool worldMuted = SoundManager.IsWorldMuted(pos);

        // Sound
        var sound = soundOverride ?? data.sound;
        if (!replica && !worldMuted && sound != null && sound.clip != null)
            SoundManager.Instance?.PlaySound(sound, pos);

        if (burst) return;

        // Shake
        if (!worldMuted && data.shakeIntensity > 0f)
        {
            RequestShake(data.shakeIntensity, pos, data.shakeDuration);
        }

        // Time
        if (!replica && !personal && !worldMuted && data.useHitStop)
        {
            if (GameTimeController.Instance != null)
                GameTimeController.Instance.PlayHitStop(data.hitStopScale, data.hitStopDuration);
        }

        // PostProcessing
        if (!worldMuted && data.postFX != null)
        {
            StartCoroutine(PlayPostProcessing(data.postFX));
        }
    }
    // 끝나는 시점을 호출한 쪽이 정하는 지속 흔들림(레이저처럼 쏘는 동안 이어져야 하고 취소되면 함께 멈춰야 하는 경우).
    // 돌려받은 값을 EndHeldShake에 넘기면 그 순간부터 잦아든다. 시작한 쪽은 어떤 경로로 끝나든 반드시 EndHeldShake를 불러야 한다.
    public CinemachineImpulseManager.ImpulseEvent BeginHeldShake(float intensity, Vector3 position)
    {
        if (continuousImpulsePrefab == null || intensity <= 0f)
            return null;

        CinemachineImpulseSource source = GetImpulse(true);
        CinemachineImpulseDefinition definition = source.ImpulseDefinition;
        bool holdForever = definition.TimeEnvelope.HoldForever;
        definition.TimeEnvelope.HoldForever = true;
        CinemachineImpulseManager.ImpulseEvent impulse = definition.CreateAndReturnEvent(position, source.DefaultVelocity * intensity);
        definition.TimeEnvelope.HoldForever = holdForever;
        return impulse;
    }

    public void EndHeldShake(CinemachineImpulseManager.ImpulseEvent impulse)
    {
        impulse?.Cancel(CinemachineImpulseManager.Instance.CurrentTime, false);
    }

    private void RequestShake(float intensity, Vector3 pos, float duration)
    {
        float scaled = intensity * shakeCombineMultiplier;

        // 이미 강한 shake가 쌓여있으면 약한 건 무시
        if (pendingShakeIntensity >= dominantShakeThreshold && scaled < pendingShakeIntensity)
            return;

        // 더 강한 shake가 들어오면 기존 걸 덮어씀
        if (scaled > pendingShakeIntensity * overrideThresholdMultiplier)
        {
            pendingShakeIntensity = scaled;
            pendingShakePosition = pos;
            pendingShakeDuration = duration;
        }
        else
        {
            // 일반 누적
            pendingShakeIntensity += scaled;

            // 위치는 더 강한 쪽 기준으로 갱신
            if (scaled > pendingShakeIntensity * 0.5f)
                pendingShakePosition = pos;

            // 지속 시간은 겹친 것 중 가장 긴 시간을 유지
            pendingShakeDuration = Mathf.Max(pendingShakeDuration, duration);
        }

        if (shakeTimer <= 0f)
            shakeTimer = shakeWindow;
    }

    private void UpdateShakeWindow()
    {
        if (shakeTimer <= 0f)
            return;

        shakeTimer -= Time.unscaledDeltaTime;

        if (shakeTimer > 0f)
            return;

        EmitPendingShake();
    }

    private void EmitPendingShake()
    {
        if (pendingShakeIntensity <= 0f || (shortImpulsePrefab == null && continuousImpulsePrefab == null))
            return;

        float finalIntensity = Mathf.Min(pendingShakeIntensity, maxShakePerWindow);

        // 너무 작은 값은 아예 무시 (미세 떨림 제거)
        if (finalIntensity < 0.02f)
        {
            pendingShakeIntensity = 0f;
            pendingShakeDuration = 0f;
            return;
        }

        // duration이 0보다 크면 지속형, 아니면 단발형
        bool isContinuous = pendingShakeDuration > 0f;
        var src = GetImpulse(isContinuous);

        src.transform.position = pendingShakePosition;
        src.ImpulseDefinition.TimeEnvelope.SustainTime = pendingShakeDuration;

        if (isContinuous)
        {
            src.GenerateImpulse(finalIntensity);
        }
        else
        {
            src.GenerateImpulse(Vector2.up * finalIntensity);
        }
            
        pendingShakeIntensity = 0f;
        shakeTimer = 0f;
        pendingShakeDuration = 0f;
    }

    private IEnumerator ReturnWhenFinished(GameObject prefab, GameObject obj, float lifeTime)
    {
        yield return new WaitForSeconds(lifeTime);
        ReturnParticle(prefab, obj);
    }

    private IEnumerator PlayPostProcessing(PostProcessingOptions fx)
    {
        if (fx == null) yield break;

        StartCoroutine(Flash(fx));
        StartCoroutine(Chromatic(fx));
        StartCoroutine(BloomFX(fx));
        StartCoroutine(VignetteFX(fx));
        StartCoroutine(Saturation(fx));

        yield break;
    }

    private IEnumerator Flash(PostProcessingOptions fx)
    {
        if (!fx.useFlash || colorAdjust == null) yield break;

        float t = 0;
        while (t < fx.flashDuration)
        {
            t += Time.unscaledDeltaTime;
            colorAdjust.colorFilter.value = Color.Lerp(defaultColorAdjust, Color.Lerp(fx.flashColor * fx.flashIntensity, defaultColorAdjust, t / fx.flashDuration), flashScale);
            yield return null;
        }

        colorAdjust.colorFilter.value = defaultColorAdjust;
    }
    private IEnumerator Saturation(PostProcessingOptions fx)
    {
        if (!fx.useSaturation || colorAdjust == null) yield break;

        float t = 0;
        while (t < fx.saturationDuration)
        {
            t += Time.unscaledDeltaTime;
            colorAdjust.saturation.value = Mathf.Lerp(fx.saturationIntensity, defaultSaturation, t / fx.saturationDuration);
            yield return null;
        }

        colorAdjust.saturation.value = defaultSaturation;
    }
    private IEnumerator Chromatic(PostProcessingOptions fx)
    {
        if (!fx.useChromaticAberration) yield break;

        float t = 0;
        while (t < fx.chromaDuration)
        {
            t += Time.unscaledDeltaTime;
            chroma.intensity.value = Mathf.Lerp(fx.chromaIntensity, 0, t / fx.chromaDuration);
            yield return null;
        }

        chroma.intensity.value = defaultChromatic;
    }

    private IEnumerator BloomFX(PostProcessingOptions fx)
    {
        if (!fx.useBloom || bloom == null) yield break;

        float t = 0;
        while (t < fx.bloomDuration)
        {
            t += Time.unscaledDeltaTime;
            bloom.intensity.value = Mathf.Lerp(fx.bloomIntensity, defaultBloomIntensity, t / fx.bloomDuration) * bloomScale;
            yield return null;
        }

        bloom.intensity.value = defaultBloomIntensity * bloomScale;
    }

    private IEnumerator VignetteFX(PostProcessingOptions fx)
    {
        if (!fx.useVignette || vignette == null) yield break;

        vignette.color.value = fx.vignetteColor;

        float t = 0;
        while (t < fx.vignetteDuration)
        {
            t += Time.unscaledDeltaTime;
            vignette.intensity.value = Mathf.Lerp(fx.vignetteIntensity, defaultVignetteIntensity, t / fx.vignetteDuration);
            yield return null;
        }

        vignette.intensity.value = defaultVignetteIntensity;
        vignette.color.value = defaultVignetteColor;
    }
}