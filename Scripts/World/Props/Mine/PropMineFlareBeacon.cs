using System;
using UnityEngine;

/// <summary>
/// 폐광 조명탄 발사대(2026-12-09 폐광 2차 재설계 R3 — 사용자 요청 '상호작용 오브젝트로 일정 시간 플레이어 주위를 밝혀 주는 장치').
/// - 상호작용 키(↑)로 조명탄을 쏘아 올린다: 포신이 짧게 밀려 내려갔다 돌아오고(이동만) 조명탄이 flareHeight칸 위로 솟은 뒤 터져
///   Player 시야 반경을 sightMultiplier배로 넓힌다(DarknessSight.Boost — 기본 2배·20초 유지·3초에 걸쳐 원래대로).
///   터진 조명탄은 그 자리에서 천천히 내려오며 흔들리고, 자기 어둠 광원(반경 flareRadius)으로 주변을 비춘다.
/// - 재충전 rechargeTime초(기본 45 — 발사 순간부터). 앞면 고리 표시 12칸이 차례로 차고, 다 차면 흰 고리 + 붉은 준비 점 깜박임 + 강조 테두리.
/// - 던전에서는 방 기록(IDungeonPropMemory)에 '재충전이 끝나는 시각'을 남겨 방을 나갔다 와도 재충전이 이어진다(던전 밖 Wave에서는 기록 없이 동작).
/// - 전투 중에도 쓴다(FacilityUse.Anytime). 물리 질의·위치 직접 이동 없음(조명탄은 표시 Transform만 움직인다), 크기 변형 없음.
/// - 소리는 기존 효과음 재사용(임시 — 새 음원은 청취 후보를 먼저 고른다).
/// </summary>
[DisallowMultipleComponent]
public sealed class PropMineFlareBeacon : MonoBehaviour, IDungeonPropPart, IDungeonPropSettings, IFacilityInteractTarget, IFacilityHighlightSource, IDungeonPropMemory
{
    public const string HeightKey = "flareHeight";
    public const float MinHeight = 4f, MaxHeight = 16f;

    public enum Phase { Ready, Rising, Burning, Recharging }

    [Header("조명탄")]
    [SerializeField, Min(1f), Tooltip("Player 시야 반경 배수(DarknessSight.Boost).")] private float sightMultiplier = 2f;
    [SerializeField, Min(1f), Tooltip("시야가 넓은 채 유지되는 시간(초).")] private float duration = 20f;
    [SerializeField, Min(0f), Tooltip("유지가 끝난 뒤 원래 시야로 줄어드는 시간(초).")] private float fadeOut = 3f;
    [SerializeField, Min(5f), Tooltip("재충전 시간(초, 발사 순간부터).")] private float rechargeTime = 45f;
    [SerializeField, Min(.2f), Tooltip("조명탄이 솟아오르는 시간(초).")] private float riseTime = .85f;
    [SerializeField, Tooltip("배치 설정 flareHeight의 기본값(포구에서 터지는 높이, 칸).")] private float defaultHeight = 9f;
    [SerializeField, Min(0f), Tooltip("터진 뒤 유지 시간 동안 내려오는 거리(칸).")] private float driftDown = 1.6f;
    [SerializeField, Min(0f), Tooltip("내려오며 좌우로 흔들리는 폭(칸).")] private float swayWidth = .28f;
    [SerializeField, Min(1f), Tooltip("터진 조명탄 자체의 어둠 광원 반경(칸).")] private float flareRadius = 7f;

    [Header("구성(생성 도구가 연결)")]
    [SerializeField, Tooltip("포신(발사 반동 — 이동만).")] private Transform tube;
    [SerializeField, Min(0f)] private float recoil = .2f;
    [SerializeField, Tooltip("조명탄 표시(포구에서 솟아오름 — 이동만).")] private Transform flare;
    [SerializeField, Tooltip("포구 자리(루트 기준).")] private Vector2 muzzleLocal = new Vector2(0f, 1.2f);
    [SerializeField] private DarknessLight flareLight;
    [SerializeField, Tooltip("조명탄 몸체 빛(흰 핵·붉은 테).")] private Renderer[] flareGlow = Array.Empty<Renderer>();
    [SerializeField, Tooltip("재충전 고리 12칸(시계 방향, 위에서부터).")] private Renderer[] gauge = Array.Empty<Renderer>();
    [SerializeField, Tooltip("준비 점(붉은 발광 — 준비되면 깜박임).")] private Renderer[] readyLamp = Array.Empty<Renderer>();
    [SerializeField] private ParticleSystem muzzleFlash;
    [SerializeField] private ParticleSystem flareTrail;
    [SerializeField] private ParticleSystem igniteBurst;
    [SerializeField] private FacilityInteractPoint interactPoint;
    [SerializeField, Tooltip("최종 아트 포신 그림(0 닫힘 = 준비 · 1 열림 = 쏜 뒤 재충전 — 통째로 교체, 폐광 3차 B4). 비면 자리 표시 외형.")]
    private MineArtSprite[] tubeArt = Array.Empty<MineArtSprite>();

    [Header("효과(기존 효과음 재사용)")]
    [SerializeField] private FeedbackDataSO launchFeedback;
    [SerializeField] private FeedbackDataSO igniteFeedback;

    private FacilityLights flareLights, gaugeLights, readyLights;
    private Action<float> write;
    private bool live;
    private float height;
    private Phase phase;
    private float clock;            // 지금 단계 경과(초)
    private float readyAt;          // 재충전이 끝나는 시각(Time.time)
    private Vector3 tubeHome;
    private bool tubeCached;
    private float blink;
    private int gaugeKey = -1;      // 고리 표시를 마지막으로 칠한 진행 단계(같으면 다시 칠하지 않는다)

    public Phase State => phase;
    public bool Ready => live && phase == Phase.Ready;
    /// <summary>재충전 진행(0~1, 준비면 1).</summary>
    public float Charge => phase == Phase.Ready ? 1f : rechargeTime > 0f ? Mathf.Clamp01(1f - (readyAt - Time.time) / rechargeTime) : 1f;
    /// <summary>재충전이 끝나는 시각(Time.time, 준비면 지난 값).</summary>
    public float ReadyAt => readyAt;
    public float Height => height;
    public float SightMultiplier => sightMultiplier;
    public float Duration => duration;
    public float RechargeTime => rechargeTime;
    public float FlareRadius => flareRadius;
    public DarknessLight FlareLight => flareLight;
    public Transform Flare => flare;
    public FacilityInteractPoint InteractPoint => interactPoint;
    /// <summary>방 기록에 묶였는지(던전 안 — 검사용).</summary>
    public bool Remembers => write != null;
    /// <summary>쏜 횟수(검사용).</summary>
    public int Launches { get; private set; }
    /// <summary>터진 횟수(시야 부스트를 건 횟수 — 검사용).</summary>
    public int Ignitions { get; private set; }
    /// <summary>조명탄이 터지는 자리(루트 기준).</summary>
    public Vector2 BurstLocal => muzzleLocal + Vector2.up * height;

    // ── 배치별 설정 ─────────────────────────────

    private WaveDeviceParameter HeightParameter => new WaveDeviceParameter(HeightKey, "조명탄 높이",
        "포구에서 조명탄이 터지는 높이(칸)입니다. 천장 아래에서 터지게 맞추세요(조명탄 자체가 반경 " + flareRadius.ToString("0") + "칸을 비춥니다). Player 시야는 높이와 관계없이 넓어집니다.",
        "칸", MinHeight, MaxHeight, 1f, Mathf.Clamp(defaultHeight, MinHeight, MaxHeight), true);

    public WaveDeviceParameter[] PropParameters => new[] { HeightParameter };

    public void ApplyPropSettings(WaveDeviceSetting[] overrides)
    {
        height = WaveDeviceSettings.Value(overrides ?? WaveDeviceSettings.None, HeightParameter);
    }

    public bool TryGetPropRange(WaveDeviceSetting[] overrides, out WaveDeviceRange range)
    {
        float h = WaveDeviceSettings.Value(overrides ?? WaveDeviceSettings.None, HeightParameter);
        range = new WaveDeviceRange(WaveEnvironmentTool.RangeShape.Circle, muzzleLocal + Vector2.up * h, new Vector2(flareRadius, flareRadius), new Color(1f, .5f, .4f, .55f));
        return true;
    }

    // ── 수명 ─────────────────────────────

    public void OnPropSpawned(DungeonProp prop)
    {
        Cache();
        live = true;
        write = null;
        Launches = Ignitions = 0;
        blink = 0f;
        if (tube != null) tube.localPosition = tubeHome;
        EnterReady();
    }

    public void OnPropReturning(DungeonProp prop)
    {
        live = false;
        write = null;
        HideFlare();
        if (tube != null && tubeCached) tube.localPosition = tubeHome;
        if (muzzleFlash != null) muzzleFlash.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        if (igniteBurst != null) igniteBurst.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        flareLights?.Restore();
        gaugeLights?.Restore();
        readyLights?.Restore();
    }

    public void BindMemory(bool has, float value, Action<float> writer)
    {
        write = writer;
        if (!has || value <= Time.time || phase != Phase.Ready) return;
        // 재충전 중에 방을 나갔다 왔다: 남은 재충전을 이어 간다(조명탄은 이미 다 탔거나 이 방 밖 — 표시하지 않는다).
        readyAt = value;
        phase = Phase.Recharging;
        clock = 0f;
        HideFlare();
        ApplyGauge();
    }

    private void Cache()
    {
        flareLights ??= new FacilityLights(flareGlow);
        gaugeLights ??= new FacilityLights(gauge);
        readyLights ??= new FacilityLights(readyLamp);
        if (tube != null && !tubeCached) { tubeHome = tube.localPosition; tubeCached = true; }
        if (height <= 0f) height = Mathf.Clamp(defaultHeight, MinHeight, MaxHeight);
        if (flareLight != null)
        {
            flareLight.Shape = DarknessLight.LightShape.Circle;
            flareLight.Radius = flareRadius;
        }
    }

    // ── 발사 ─────────────────────────────

    public bool FacilityReady => Ready;

    public bool ShowFacilityHint(PlayerController player, FacilityInteractPoint point)
        => Ready && FacilityAccess.CanUse(player, FacilityUse.Anytime);

    public void FacilityInteract(PlayerController player, FacilityInteractPoint point)
    {
        if (!TryLaunch(player)) point?.Reject();
    }

    /// <summary>조명탄을 쏜다(상호작용 키와 같은 경로 — 검사에서도 쓴다). 재충전 중이거나 지금 쓸 수 없으면 false.</summary>
    public bool TryLaunch(PlayerController player)
    {
        if (!Ready) return false;
        if (player != null && !FacilityAccess.CanUse(player, FacilityUse.Anytime)) return false;
        Launches++;
        readyAt = Time.time + rechargeTime;
        write?.Invoke(readyAt);
        phase = Phase.Rising;
        clock = 0f;
        if (flare != null)
        {
            flare.gameObject.SetActive(true);
            flare.localPosition = muzzleLocal;
        }
        flareLights.Set(.8f);
        if (flareLight != null) flareLight.SetOn(false, 0f);
        if (flareTrail != null) { flareTrail.Clear(true); flareTrail.Play(true); }
        if (muzzleFlash != null) muzzleFlash.Play(true);
        if (launchFeedback != null) DungeonPropFeedback.Play(launchFeedback, transform.TransformPoint(muzzleLocal), Quaternion.identity, .35f);
        ApplyGauge();
        return true;
    }

    private void Update()
    {
        if (!live) return;
        float dt = Time.deltaTime;
        clock += dt;
        // 포신 반동: 쏜 뒤 0.08초에 recoil만큼 내려갔다가 0.35초에 걸쳐 돌아온다(이동만).
        if (tube != null && tubeCached)
        {
            float since = Launches > 0 && (phase == Phase.Rising) ? clock : 99f;
            float push = since < .08f ? since / .08f : Mathf.Clamp01(1f - (since - .08f) / .35f);
            tube.localPosition = tubeHome + Vector3.down * (recoil * push);
        }
        switch (phase)
        {
            case Phase.Rising:
                if (flare != null)
                {
                    float t = Mathf.Clamp01(clock / riseTime);
                    float ease = 1f - (1f - t) * (1f - t);
                    flare.localPosition = muzzleLocal + Vector2.up * (height * ease);
                }
                if (clock >= riseTime) Ignite();
                break;
            case Phase.Burning:
                TickBurning();
                break;
        }
        if (phase == Phase.Recharging && Time.time >= readyAt) EnterReady();
        ApplyGauge();
    }

    private void Ignite()
    {
        phase = Phase.Burning;
        clock = 0f;
        Ignitions++;
        DarknessSight.Boost(sightMultiplier, duration, fadeOut, .3f);
        if (flareLight != null) { flareLight.Intensity = .9f; flareLight.SetOn(true, .25f); }
        flareLights.Set(1.3f);
        if (igniteBurst != null) igniteBurst.Play(true);
        if (igniteFeedback != null) DungeonPropFeedback.Play(igniteFeedback, flare != null ? flare.position : transform.position, Quaternion.identity, 0f);
    }

    private void TickBurning()
    {
        float total = duration + fadeOut;
        float t = Mathf.Clamp01(clock / Mathf.Max(.01f, total));
        if (flare != null)
        {
            float sway = Mathf.Sin(clock * 1.7f) * swayWidth;
            flare.localPosition = muzzleLocal + new Vector2(sway, height - driftDown * t);
        }
        // 유지 동안은 밝게(약한 일렁임), 끝 fadeOut초 동안 꺼져 간다.
        float fade = clock <= duration ? 1f : Mathf.Clamp01(1f - (clock - duration) / Mathf.Max(.01f, fadeOut));
        float flicker = 1f + Mathf.Sin(clock * 23f) * .06f + Mathf.Sin(clock * 9.3f) * .05f;
        flareLights.Set(1.3f * fade * flicker);
        if (flareLight != null) flareLight.Intensity = .9f * fade;
        if (clock >= total)
        {
            HideFlare();
            phase = Time.time >= readyAt ? Phase.Ready : Phase.Recharging;
            clock = 0f;
            if (phase == Phase.Ready) EnterReady();
        }
    }

    private void EnterReady()
    {
        phase = Phase.Ready;
        clock = 0f;
        HideFlare();
        ApplyGauge();
    }

    private void HideFlare()
    {
        if (flareTrail != null) flareTrail.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        if (flareLight != null) flareLight.SetOn(false, 0f);
        flareLights?.Set(0f);
        if (flare != null)
        {
            flare.localPosition = muzzleLocal;
            flare.gameObject.SetActive(false);
        }
    }

    // 고리 12칸: 재충전 진행만큼 흰빛으로 차고(지금 차는 칸은 진행 비율만큼), 준비면 모두 밝게 + 붉은 준비 점 깜박임.
    private void ApplyGauge()
    {
        int tubeState = phase == Phase.Ready ? 0 : 1;
        for (int i = 0; i < tubeArt.Length; i++) if (tubeArt[i] != null) tubeArt[i].State = tubeState;
        if (gaugeLights == null) return;
        int count = gauge.Length;
        if (phase == Phase.Ready)
        {
            gaugeKey = -1;
            blink += Time.deltaTime;
            float pulse = Mathf.Repeat(blink, 1.1f) < .55f ? 1f : .45f;
            gaugeLights.Set(1f);
            readyLights.Set(pulse);
            return;
        }
        float charge = Charge;
        int key = Mathf.RoundToInt(charge * count * 16f);
        if (key == gaugeKey) return;
        gaugeKey = key;
        for (int i = 0; i < count; i++)
        {
            float cell = Mathf.Clamp01(charge * count - i);
            gaugeLights.SetOne(i, cell <= 0f ? .12f : Mathf.Lerp(.25f, .75f, cell));
        }
        readyLights.Set(.12f);
    }
}
