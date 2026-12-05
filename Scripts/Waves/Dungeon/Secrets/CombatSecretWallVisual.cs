using System;
using UnityEngine;

/// <summary>
/// 비밀 벽 틈에서 은은한 푸른 홀로그램 빛이 새어 나오는 연출과 봉인 상태(Stomper 전투 중 잠금)를 관리한다.
/// - 파괴 전: 벽면 틈(crackLeakRoot / seamRenderers)에서 은은한 푸른 빛과 입자가 새어 나온다.
/// - 파괴 후 및 재입장: 균열 판과 벽면 틈 빛은 끄고, 파인 3칸 통로의 실제 입구(passageLeakRoot / passageMotes)에서
///   푸른 홀로그램 빛이 문 앞 통로를 거쳐 방 안으로 쏟아져 나오도록 전환한다.
/// </summary>
[DisallowMultipleComponent]
public sealed class CombatSecretWallVisual : MonoBehaviour, IDungeonPropPart
{
    private static readonly int ColorId = Shader.PropertyToID("_Color");
    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    private static readonly int IntensityId = Shader.PropertyToID("_Intensity");

    [Header("파괴 전 벽 틈 누광")]
    [SerializeField] private GameObject crackLeakRoot;
    [SerializeField] private Renderer[] leakRenderers = Array.Empty<Renderer>();
    [SerializeField] private Renderer[] seamRenderers = Array.Empty<Renderer>();
    [SerializeField] private ParticleSystem leakMotes;

    [Header("파괴 후 열린 입구 누광(3칸 통로 안쪽 문 입구 기준)")]
    [SerializeField] private GameObject passageLeakRoot;
    [SerializeField] private Renderer[] passageLeakRenderers = Array.Empty<Renderer>();
    [SerializeField] private ParticleSystem passageMotes;

    [Header("호흡·봉인·파괴 후 잔광 연출")]
    [SerializeField, Min(0.1f)] private float pulseSpeed = 1.8f;
    [SerializeField, Range(0f, 1.5f)] private float pulseMin = 0.76f;
    [SerializeField, Range(0f, 1.5f)] private float pulseMax = 1.0f;
    [SerializeField, Range(0f, 1f)] private float sealedBrightness = 0.24f;
    [SerializeField, Range(0.2f, 1.4f)] private float brokenBrightness = 1.0f;
    [SerializeField, Min(0.05f)] private float transitionSpeed = 2.6f;

    private struct Target
    {
        public Renderer renderer;
        public int mode; // 1=_Intensity, 2=_BaseColor, 3=_Color
        public Color baseColor;
        public float baseIntensity;
        public int group; // 0=seam, 1=crackLeak, 2=passageLeak
    }

    private DestructibleProp destructible;
    private Target[] targets = Array.Empty<Target>();
    private MaterialPropertyBlock block;
    private bool cached;
    private bool sealedState;
    private bool openPassageOnly;
    private bool appliedPassageMode;
    private float currentScale = 1f;
    private float flashBoost;

    public bool IsSealed => sealedState;
    public bool IsOpenPassage => openPassageOnly || (destructible != null && destructible.IsBroken);
    public GameObject PassageLeakRoot => passageLeakRoot;

    public bool HasActiveLeak
    {
        get
        {
            Cache();
            var list = IsOpenPassage && passageLeakRenderers != null && passageLeakRenderers.Length > 0
                ? passageLeakRenderers
                : leakRenderers;
            if (list == null) return false;
            for (int i = 0; i < list.Length; i++)
                if (list[i] != null && list[i].gameObject.activeInHierarchy && list[i].enabled)
                    return true;
            return false;
        }
    }

    public Vector3 ActiveLeakOriginWorld
    {
        get
        {
            if (IsOpenPassage && passageLeakRoot != null) return passageLeakRoot.transform.position;
            return crackLeakRoot != null ? crackLeakRoot.transform.position : transform.position;
        }
    }

    private void Awake() => Cache();

    private void Cache()
    {
        if (cached) return;
        cached = true;
        destructible = GetComponent<DestructibleProp>();
        block = new MaterialPropertyBlock();
        int total = (leakRenderers != null ? leakRenderers.Length : 0)
            + (seamRenderers != null ? seamRenderers.Length : 0)
            + (passageLeakRenderers != null ? passageLeakRenderers.Length : 0);
        targets = new Target[total];
        int index = 0;
        Collect(seamRenderers, 0, ref index);
        Collect(leakRenderers, 1, ref index);
        Collect(passageLeakRenderers, 2, ref index);
        ApplyLeakMode(IsOpenPassage);
    }

    private void Collect(Renderer[] list, int group, ref int index)
    {
        if (list == null) return;
        for (int i = 0; i < list.Length; i++)
        {
            var r = list[i];
            if (r == null) continue;
            var t = new Target { renderer = r, group = group };
            var mat = r.sharedMaterial;
            if (mat != null)
            {
                if (mat.HasProperty(IntensityId))
                {
                    t.mode = 1;
                    t.baseIntensity = mat.GetFloat(IntensityId);
                }
                else if (mat.HasProperty(BaseColorId))
                {
                    t.mode = 2;
                    t.baseColor = mat.GetColor(BaseColorId);
                }
                else if (mat.HasProperty(ColorId))
                {
                    t.mode = 3;
                    t.baseColor = mat.GetColor(ColorId);
                }
            }
            targets[index++] = t;
        }
    }

    public void OnPropSpawned(DungeonProp prop)
    {
        Cache();
        sealedState = false;
        openPassageOnly = false;
        currentScale = 1f;
        flashBoost = 0f;
        if (destructible != null) destructible.IsInvincible = false;
        ApplyLeakMode(false);
        SyncMotes(false);
        Apply(1f, false);
    }

    public void OnPropReturning(DungeonProp prop)
    {
        sealedState = false;
        openPassageOnly = false;
        flashBoost = 0f;
        if (destructible != null) destructible.IsInvincible = false;
        StopParticle(leakMotes);
        StopParticle(passageMotes);
        ClearBlocks();
    }

    /// <summary>
    /// true면 파괴 불가·은은한 대기 빛으로 봉인하고, false면 홀로그램 빛을 밝히며 파괴 가능하게 연다.
    /// </summary>
    public void SetSealed(bool value, bool instant = false)
    {
        Cache();
        bool wasSealed = sealedState;
        sealedState = value;
        if (destructible != null) destructible.IsInvincible = value;
        if (instant) currentScale = value ? sealedBrightness : 1f;
        else if (wasSealed && !value) flashBoost = 0.75f;
        bool broken = IsOpenPassage;
        ApplyLeakMode(broken);
        SyncMotes(broken);
        Apply(currentScale, broken);
    }

    /// <summary>
    /// 이미 파괴된 비밀 벽 자리에 재입장했을 때 균열 판과 충돌체를 끄고,
    /// 파괴된 벽의 실제 입구(PassageLeak)에서만 푸른 홀로그램 빛이 쏟아져 나오게 설정한다.
    /// </summary>
    public void ConfigureAsOpenPassage()
    {
        Cache();
        openPassageOnly = true;
        sealedState = false;
        currentScale = brokenBrightness;
        flashBoost = 0f;
        if (destructible != null) destructible.enabled = false;
        foreach (var col in GetComponentsInChildren<Collider2D>(true))
            if (col != null) col.enabled = false;
        var visual = transform.Find("Visual");
        if (visual != null) visual.gameObject.SetActive(false);
        if (seamRenderers != null)
            for (int i = 0; i < seamRenderers.Length; i++)
                if (seamRenderers[i] != null) seamRenderers[i].gameObject.SetActive(false);
        ApplyLeakMode(true);
        SyncMotes(true);
        Apply(brokenBrightness, true);
    }

    private void ApplyLeakMode(bool openPassage)
    {
        appliedPassageMode = openPassage;
        bool hasPassage = passageLeakRoot != null;
        if (crackLeakRoot != null) crackLeakRoot.SetActive(!openPassage || !hasPassage);
        if (passageLeakRoot != null) passageLeakRoot.SetActive(openPassage);
    }

    private void Update()
    {
        Cache();
        bool broken = IsOpenPassage;
        if (broken != appliedPassageMode)
        {
            ApplyLeakMode(broken);
            if (broken) flashBoost = 0.55f;
        }

        float dt = Time.deltaTime;
        float goal = broken ? brokenBrightness : (sealedState ? sealedBrightness : 1f);
        currentScale = Mathf.MoveTowards(currentScale, goal, dt * transitionSpeed);
        if (flashBoost > 0f) flashBoost = Mathf.Max(0f, flashBoost - dt * 1.4f);

        SyncMotes(broken);

        float t = Time.time;
        float breathe = Mathf.Lerp(pulseMin, pulseMax, 0.5f + 0.5f * Mathf.Sin(t * pulseSpeed));
        float shimmer = 1f + Mathf.Sin(t * 11.3f) * 0.035f + Mathf.Sin(t * 23.1f) * 0.018f;
        Apply(Mathf.Max(0.05f, (currentScale + flashBoost) * breathe * shimmer), broken);
    }

    private void SyncMotes(bool broken)
    {
        bool hasPassageMotes = passageMotes != null;
        SetParticle(leakMotes, (!broken || !hasPassageMotes) && (broken || !sealedState));
        if (hasPassageMotes) SetParticle(passageMotes, broken);
    }

    private static void SetParticle(ParticleSystem ps, bool emit)
    {
        if (ps == null) return;
        var emission = ps.emission;
        emission.enabled = emit;
        if (emit && !ps.isPlaying && ps.gameObject.activeInHierarchy) ps.Play();
        else if (!emit && ps.isPlaying) ps.Stop(true, ParticleSystemStopBehavior.StopEmitting);
    }

    private static void StopParticle(ParticleSystem ps)
    {
        if (ps == null) return;
        var emission = ps.emission;
        emission.enabled = false;
        if (ps.isPlaying) ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
    }

    private void Apply(float factor, bool broken)
    {
        if (targets == null || targets.Length == 0) return;
        bool hasPassage = passageLeakRoot != null;
        for (int i = 0; i < targets.Length; i++)
        {
            var t = targets[i];
            if (t.renderer == null || t.mode == 0) continue;
            if (broken)
            {
                if (t.group == 0) continue;
                if (hasPassage && t.group == 1) continue;
            }
            else if (t.group == 2) continue;

            t.renderer.GetPropertyBlock(block);
            switch (t.mode)
            {
                case 1:
                    block.SetFloat(IntensityId, t.baseIntensity * factor);
                    break;
                case 2:
                {
                    var c = t.baseColor;
                    c.a = Mathf.Clamp01(c.a * factor);
                    block.SetColor(BaseColorId, c);
                    break;
                }
                case 3:
                {
                    var c = t.baseColor;
                    c.a = Mathf.Clamp01(c.a * factor);
                    block.SetColor(ColorId, c);
                    break;
                }
            }
            t.renderer.SetPropertyBlock(block);
        }
    }

    private void ClearBlocks()
    {
        if (targets == null) return;
        for (int i = 0; i < targets.Length; i++)
            if (targets[i].renderer != null) targets[i].renderer.SetPropertyBlock(null);
    }
}
