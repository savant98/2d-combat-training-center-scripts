using System;
using UnityEngine;

/// <summary>
/// 폐광 영구 전등(2026-12-09 폐광 2차 재설계 R3 — 사용자 요청 '상호작용 오브젝트로 영구적으로 켜는 전등'). 역(발판 섬)마다 둔다.
/// - 꺼져 있으면 스위치 상자의 붉은 대기 점이 천천히 깜박인다(발광 문턱 위라 어둠 속에서도 보인다). 상호작용 키(↑)로 켜면 낡은 등처럼
///   몇 번 깜박이다(igniteTime) 반경 13칸 어둠 광원(DarknessLight)·등 유리·아래로 퍼지는 빛 원뿔이 켜진다. 한 번 켜면 끄지 않는다(영구).
/// - 2026-12-11 어둠 개편(폐광 3차 누락 보완 — 승인 시안 빛 모델): 켠 전등은 주황(2700K → 1900K)·세기 1.35(웅덩이가 헬멧등보다 밝고 따뜻함),
///   꺼진 전등은 붉은 대기 점 자리의 작은 붉은 광원(standbyLight, 1.5칸)이 대기 점과 함께 깜박인다. 광원 값은 MineLightPalette.
/// - 던전에서는 방 기록(IDungeonPropMemory — DungeonRoomState.propMemory, 켬 = 1)에 남겨 다시 들어와도 켜진 채 선다.
///   던전 밖(기본 진행 Wave)에서는 기록 없이 동작한다. 배치 설정 lampLit = 처음부터 켜 둔다(하역장 등).
/// - 전투 중에도 켤 수 있다(FacilityUse.Anytime — 어둠 속 전투를 돕는 장치). 물리 질의 없음(거리 판정은 FacilityInteractPoint), 크기 변형 없음(밝기만).
/// - 소리는 기존 효과음 재사용(임시 — 새 음원은 청취 후보를 먼저 고른다).
/// </summary>
[DisallowMultipleComponent]
public sealed class PropMineLamp : MonoBehaviour, IDungeonPropPart, IDungeonPropSettings, IFacilityInteractTarget, IFacilityHighlightSource, IDungeonPropMemory
{
    public const string LitKey = "lampLit";
    private static readonly string[] LitOptions = { "꺼짐(상호작용으로 켬)", "켜짐" };

    [Header("빛")]
    [SerializeField, Min(1f), Tooltip("켜진 전등의 어둠 광원 반경(칸).")] private float radius = 13f;
    [SerializeField, Range(0f, DarknessLight.MaxIntensity), Tooltip("켜진 전등의 어둠 광원 세기(1을 넘으면 웅덩이가 원래보다 밝다).")] private float intensity = 1.35f;
    [SerializeField, Min(.05f), Tooltip("켜질 때 깜박이다 안정되는 시간(초).")] private float igniteTime = .55f;
    [SerializeField, Min(.2f), Tooltip("꺼져 있을 때 붉은 대기 점의 깜박임 주기(초).")] private float standbyPeriod = 1.6f;
    [SerializeField, Tooltip("배치 설정 lampLit의 기본값(처음부터 켜 둠).")] private bool startLit;

    [Header("구성(생성 도구가 연결)")]
    [SerializeField] private DarknessLight lampLight;
    [SerializeField, Tooltip("꺼져 있을 때 붉은 대기 점 자리에서 켜는 작은 붉은 광원(선택 — 비면 없음).")] private DarknessLight standbyLight;
    [SerializeField, Tooltip("광원 자리(등 유리 가운데, 루트 기준) — 격자 Tool 범위 원의 중심.")] private Vector2 lightLocal = new Vector2(0f, 1f);
    [SerializeField, Tooltip("켜지면 밝아지는 등 유리(흰 발광).")] private Renderer[] glass = Array.Empty<Renderer>();
    [SerializeField, Tooltip("켜지면 보이는 아래쪽 빛 원뿔.")] private Renderer[] beam = Array.Empty<Renderer>();
    [SerializeField, Tooltip("꺼져 있을 때 깜박이는 붉은 대기 점.")] private Renderer[] standby = Array.Empty<Renderer>();
    [SerializeField, Tooltip("켜지면 밝아지는 흰 발광 외곽(등갓·스위치 상자).")] private Renderer[] trim = Array.Empty<Renderer>();
    [SerializeField] private FacilityInteractPoint interactPoint;
    [SerializeField, Tooltip("최종 아트 몸체·발광 그림(0 꺼짐 · 1 켜짐 — 통째로 교체, 폐광 3차 B4). 발광 그림은 trim에 넣어 늘 최대 밝기. 비면 자리 표시 외형.")]
    private MineArtSprite[] stateArt = Array.Empty<MineArtSprite>();

    [Header("효과(기존 효과음 재사용)")]
    [SerializeField, Tooltip("스위치를 올리는 순간(흔들림 없이 소리만).")] private FeedbackDataSO switchFeedback;
    [SerializeField, Tooltip("깜박임이 끝나 불이 안정되는 순간.")] private FeedbackDataSO igniteFeedback;

    // 켜질 때 깜박임 단계(시작 뒤 초, 밝기) — 낡은 전등이 두어 번 끊겼다 붙는 느낌.
    private static readonly Vector2[] IgniteSteps =
    {
        new Vector2(0f, .85f), new Vector2(.07f, .1f), new Vector2(.13f, .7f), new Vector2(.2f, 0f),
        new Vector2(.3f, 1f), new Vector2(.36f, .35f), new Vector2(.42f, 1f),
    };

    private FacilityLights glassLights, beamLights, standbyLights, trimLights;
    private Action<float> write;
    private bool live;
    private bool lit;
    private float standbyIntensity = -1f;
    private bool settingLit;
    private float igniteClock = -1f;
    private float standbyClock;

    /// <summary>켜졌는지(깜박이는 중이어도 켜기로 정했으면 true).</summary>
    public bool Lit => lit;
    /// <summary>켜질 때 깜박이는 중인지.</summary>
    public bool Igniting => igniteClock >= 0f;
    /// <summary>방 기록에 묶였는지(던전 안 — 검사용).</summary>
    public bool Remembers => write != null;
    /// <summary>상호작용으로 켠 횟수(검사용).</summary>
    public int Switches { get; private set; }
    public float Radius => radius;
    public DarknessLight Light => lampLight;
    public DarknessLight StandbyLight => standbyLight;
    public FacilityInteractPoint InteractPoint => interactPoint;
    /// <summary>광원 자리(월드).</summary>
    public Vector2 LightPoint => transform.TransformPoint(lightLocal);

    // ── 배치별 설정 ─────────────────────────────

    private WaveDeviceParameter LitParameter => new WaveDeviceParameter(LitKey, "처음 상태",
        "켜짐이면 방을 세울 때부터 켜져 있습니다(하역장·시작 역 등). 꺼짐이면 Player가 상호작용 키로 켭니다. 한 번 켜면 다시 들어와도 켜진 채입니다.",
        LitOptions, startLit ? 1f : 0f);

    public WaveDeviceParameter[] PropParameters => new[] { LitParameter };

    public void ApplyPropSettings(WaveDeviceSetting[] overrides)
    {
        settingLit = Mathf.RoundToInt(WaveDeviceSettings.Value(overrides ?? WaveDeviceSettings.None, LitParameter)) == 1;
        // 생성한 쪽은 OnPropSpawned(기본값) 뒤에 배치값을 다시 적용한다 — 아직 아무도 켜지 않았으면 배치값 상태로 바로 맞춘다
        // (방 기록 BindMemory는 그 뒤에 와서 기록이 있으면 덮어쓴다). Edit Mode 미리보기에서는 외형을 건드리지 않는다.
        if (Application.isPlaying && live && Switches == 0 && igniteClock < 0f && lit != settingLit) SetLit(settingLit, true);
    }

    public bool TryGetPropRange(WaveDeviceSetting[] overrides, out WaveDeviceRange range)
    {
        range = new WaveDeviceRange(WaveEnvironmentTool.RangeShape.Circle, lightLocal, new Vector2(radius, radius), new Color(1f, .93f, .72f, .55f));
        return true;
    }

    // ── 수명 ─────────────────────────────

    public void OnPropSpawned(DungeonProp prop)
    {
        Cache();
        live = true;
        write = null;
        Switches = 0;
        standbyClock = 0f;
        SetLit(settingLit, true);
    }

    public void OnPropReturning(DungeonProp prop)
    {
        live = false;
        write = null;
        igniteClock = -1f;
        if (lampLight != null) lampLight.SetOn(false, 0f);
        if (standbyLight != null) standbyLight.SetOn(false, 0f);
        glassLights?.Restore();
        beamLights?.Restore();
        standbyLights?.Restore();
        trimLights?.Restore();
    }

    public void BindMemory(bool has, float value, Action<float> writer)
    {
        write = writer;
        if (has && value > .5f && !lit) SetLit(true, true);
        // 처음부터 켜 둔 전등도 기록에 남긴다(다음 입장 때 설정과 같은 결과 — 기록이 정답).
        else if (lit && !has) write?.Invoke(1f);
    }

    private void Cache()
    {
        glassLights ??= new FacilityLights(glass);
        beamLights ??= new FacilityLights(beam);
        standbyLights ??= new FacilityLights(standby);
        trimLights ??= new FacilityLights(trim);
        if (lampLight != null)
        {
            lampLight.Shape = DarknessLight.LightShape.Circle;
            lampLight.Radius = radius;
            lampLight.Intensity = intensity;
        }
        if (standbyLight != null && standbyIntensity < 0f) standbyIntensity = standbyLight.Intensity;
    }

    // ── 켜기 ─────────────────────────────

    public bool FacilityReady => live && !lit;

    public bool ShowFacilityHint(PlayerController player, FacilityInteractPoint point)
        => live && !lit && FacilityAccess.CanUse(player, FacilityUse.Anytime);

    public void FacilityInteract(PlayerController player, FacilityInteractPoint point)
    {
        if (!TryLight(player)) point?.Reject();
    }

    /// <summary>전등을 켠다(상호작용 키와 같은 경로 — 검사에서도 쓴다). 이미 켜졌거나 지금 쓸 수 없으면 false.</summary>
    public bool TryLight(PlayerController player)
    {
        if (!live || lit) return false;
        if (player != null && !FacilityAccess.CanUse(player, FacilityUse.Anytime)) return false;
        Switches++;
        SetLit(true, false);
        write?.Invoke(1f);
        if (switchFeedback != null) DungeonPropFeedback.Play(switchFeedback, transform.position, Quaternion.identity, 0f);
        return true;
    }

    // instant면 깜박임 없이 바로 그 상태로(방을 세울 때·기록 복원).
    private void SetLit(bool on, bool instant)
    {
        Cache();
        lit = on;
        if (!on)
        {
            igniteClock = -1f;
            if (lampLight != null) lampLight.SetOn(false, 0f);
            if (standbyLight != null) standbyLight.SetOn(true, 0f);
            Apply(0f, true);
            return;
        }
        if (standbyLight != null) standbyLight.SetOn(false, instant ? 0f : .1f);
        if (instant)
        {
            igniteClock = -1f;
            if (lampLight != null) { lampLight.Intensity = intensity; lampLight.SetOn(true, 0f); }
            Apply(1f, false);
            return;
        }
        igniteClock = 0f;
        if (lampLight != null) lampLight.SetOn(true, 0f);
        ApplyIgnite(0f);
    }

    private void Update()
    {
        if (!live) return;
        float dt = Time.deltaTime;
        if (igniteClock >= 0f)
        {
            igniteClock += dt;
            if (igniteClock >= igniteTime)
            {
                igniteClock = -1f;
                if (lampLight != null) lampLight.Intensity = intensity;
                Apply(1f, false);
                if (igniteFeedback != null) DungeonPropFeedback.Play(igniteFeedback, LightPoint, Quaternion.identity, 0f);
            }
            else ApplyIgnite(igniteClock);
            return;
        }
        if (lit) return;
        // 꺼져 있음: 붉은 대기 점이 주기의 앞 25% 동안 밝게, 나머지는 흐리게.
        standbyClock += dt;
        float phase = Mathf.Repeat(standbyClock, standbyPeriod) / standbyPeriod;
        float blink = phase < .25f ? 1f : .3f;
        standbyLights.Set(blink);
        if (standbyLight != null && standbyIntensity >= 0f) standbyLight.Intensity = standbyIntensity * blink;
    }

    private void ApplyIgnite(float t)
    {
        float level = 0f;
        float scaled = igniteTime > 0f ? t / igniteTime * .5f : .5f;   // 단계표는 0.5초 기준
        foreach (var step in IgniteSteps) if (scaled >= step.x) level = step.y;
        if (lampLight != null) lampLight.Intensity = intensity * level;
        glassLights.Set(Mathf.Lerp(.12f, 1f, level));
        beamLights.Set(level * .85f);
        standbyLights.Set(0f);
        trimLights.Set(FinalArt ? 1f : Mathf.Lerp(.45f, 1f, level));
        SetStateArt(level);
    }

    // level 1 = 켜짐(유리·원뿔·외곽 최대, 대기 점 끔), 0 = 꺼짐(유리 흐림·원뿔 끔·외곽 흐림·대기 점 깜박임은 Update가).
    private void Apply(float level, bool standbyOn)
    {
        glassLights.Set(Mathf.Lerp(.12f, 1f, level));
        beamLights.Set(level);
        standbyLights.Set(standbyOn ? 1f : 0f);
        trimLights.Set(FinalArt ? 1f : Mathf.Lerp(.45f, 1f, level));
        SetStateArt(level);
    }

    // 최종 아트(B4): 꺼짐·켜짐 그림을 통째로 바꾼다(켜질 때 깜박임 단계도 그림 교체로 보인다). 붉은 대기 점은 꺼짐 그림에 들어 있다.
    private bool FinalArt => stateArt.Length > 0;

    private void SetStateArt(float level)
    {
        int state = level >= .5f ? 1 : 0;
        for (int i = 0; i < stateArt.Length; i++) if (stateArt[i] != null) stateArt[i].State = state;
    }
}
