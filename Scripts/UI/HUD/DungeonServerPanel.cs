using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.Serialization;

/// <summary>
/// 연구소 서버 상태 판(2026-11-30, optical-lab DESIGN §6-1). DungeonRoomStatus Prefab 안 부품(ServerPanel)이다.
/// 원본 연결·보임·보스 바 이동은 부모 <see cref="DungeonRoomStatus"/>가 넘기고(Bind·Unbind, LateUpdate → <see cref="Advance"/>),
/// 값은 매 Advance에 원본에서 읽어 바뀐 것만 다시 그린다(이벤트 없이 정수 비교 — 습격까지 남은 시간·재생 쉴드도 같은 방식).
/// - 자리: 오른쪽 HUD 열 미니맵 바로 아래(anchor·pivot (1,1), 미니맵 (−28,−28) 300×210 아래 12px = (−28,−250), 300×132) — 난이도 상승 계기 (−28,−470)보다 위.
///   보스 바가 보이면 미니맵과 같은 거리만큼 내려간다(<see cref="HudPosition"/> — DungeonMinimap.HudPosition 기준).
/// - 구성(위 → 아래): 머리줄(서버 육각 아이콘 + 'SERVER CORE') · SHIELD 막대(20칸 비스듬한 칸, 쉴드 파랑 #3FA9FF) + 값 ·
///   CORE 막대(청록 → 50% 이하 앰버 → 25% 이하 빨강, 50%·25% 자리 눈금) + 값 · 상태 줄 · 구역 줄('SECTORS n/m' + 제압 칸 막대).
///   연구소 2차(2026-12-01, DESIGN_V2 §6): 샘플 기믹 삭제 — 1차 샘플 줄·운반 칩을 지우고 그 줄을 구역 제압 진행(IDungeonServerSource.RoomsCleared/RoomsTotal —
///   다 채우면 서버가 출구 문으로 변한다)으로 바꿨다. 구역 칸은 앰버, 다 채우면 녹색. 제압할 구역이 없으면(RoomsTotal 0) 줄을 숨긴다.
///   상태 줄: Dormant = 'RAID IN n ROOMS'(남은 클리어 수, 0이면 'STANDBY'), Calm = 'NEXT RAID m:ss', Warning = 'RAID INCOMING m:ss'(빨강 깜박임),
///   Raid = 'RAID xN'(살아 있는 습격 적 수, 빨강), Secured = 'SECURED'(녹색). 판 테두리: 예고·습격 = 빨강, 완료 = 녹색, 그 밖 = 중립 청록.
/// - 피격: 쉴드·본체가 줄면 그 막대 색이 0.25초 흰빛 쪽으로 번쩍인다. 본체 25% 이하에서는 CORE 막대가 천천히 맥동한다(알파만).
/// - 보임: 서버가 있음(HasServer) && 부모가 준 show(던전 HUD 판정·패배 정지 아님). 서버가 없는 던전(전투훈련)에서는 알파 0 그대로다.
/// - 할당 0: 값은 표시 단위 정수로 비교해 바뀔 때만 막대(DungeonTerminalGaugeGraphic.SetCells — 같으면 무시)·글자(StringBuilder → TMP SetText, 숫자는
///   <see cref="DungeonUiText.AppendNumber"/>로 직접 기록)를 바꾼다. 깜박임·맥동은 CanvasRenderer·CanvasGroup 알파만 바꾼다.
/// 시간: 실제 시간(부모가 Time.unscaledDeltaTime을 넘긴다). Prefab 부품은 tools/Unity/DungeonRoomStatusSetup.cs가 만든다.
/// </summary>
[DisallowMultipleComponent]
public sealed class DungeonServerPanel : MonoBehaviour
{
    /// <summary>판 크기(1080p 기준 px).</summary>
    public static readonly Vector2 PanelSize = new Vector2(300f, 132f);
    /// <summary>미니맵 아래 끝과의 간격(px).</summary>
    public const float MinimapGap = 12f;

    /// <summary>판 자리(anchor·pivot (1,1)) = 미니맵 자리 − (미니맵 높이 + 간격). 보스 바가 보이면 미니맵과 함께 내려간다.</summary>
    public static Vector2 HudPosition(bool bossBarVisible) => DungeonMinimap.HudPosition(bossBarVisible) - new Vector2(0f, DungeonMinimap.HudSize.y + MinimapGap);

    [Header("Parts")]
    [Tooltip("부품 루트 CanvasGroup(ignoreParentGroups — 띠 페이드와 독립, 알파 1)")]
    [SerializeField] private CanvasGroup group;
    [SerializeField] private RectTransform panel;
    [SerializeField] private CanvasGroup panelGroup;
    [SerializeField] private DungeonTerminalGaugeGraphic plate;
    [SerializeField] private DungeonTerminalGaugeGraphic icon;
    [SerializeField] private TMP_Text titleText;
    [SerializeField] private TMP_Text shieldLabel;
    [SerializeField] private DungeonTerminalGaugeGraphic shieldBar;
    [SerializeField] private TMP_Text shieldValue;
    [SerializeField] private TMP_Text coreLabel;
    [SerializeField] private DungeonTerminalGaugeGraphic coreBar;
    [SerializeField] private TMP_Text coreValue;
    [SerializeField] private TMP_Text statusText;
    [Tooltip("연구소 2차: 구역 제압 줄(1차 샘플 줄 자리)")]
    [FormerlySerializedAs("sampleGroup"), SerializeField] private CanvasGroup sectorGroup;
    [FormerlySerializedAs("sampleText"), SerializeField] private TMP_Text sectorText;
    [Tooltip("구역 제압 칸 막대(CellBar — 칸 수 = RoomsTotal, 켬 = RoomsCleared)")]
    [SerializeField] private DungeonTerminalGaugeGraphic sectorBar;

    [Header("Text (정적 글꼴 — 영문 대문자·숫자, 공백은 여백 태그)")]
    [SerializeField] private string titleLabel = "SERVER CORE";
    [SerializeField] private string shieldCaption = "SHIELD";
    [SerializeField] private string coreCaption = "CORE";
    [Tooltip("Dormant: 'RAID IN n ROOMS'의 앞 글자")]
    [SerializeField] private string roomsPrefix = "RAID IN";
    [SerializeField] private string roomsSuffix = "ROOMS";
    [SerializeField] private string roomSuffix = "ROOM";
    [Tooltip("Dormant이고 남은 클리어 수가 0일 때")]
    [SerializeField] private string standbyLabel = "STANDBY";
    [SerializeField] private string nextRaidLabel = "NEXT RAID";
    [SerializeField] private string incomingLabel = "RAID INCOMING";
    [Tooltip("Raid: 'RAID xN'의 앞 글자(N = 살아 있는 습격 적 수)")]
    [SerializeField] private string raidLabel = "RAID";
    [SerializeField] private string securedLabel = "SECURED";
    [Tooltip("연구소 2차: 구역 제압 줄 'SECTORS n/m'의 앞 글자")]
    [SerializeField] private string sectorCaption = "SECTORS";

    [Header("Colors")]
    [Tooltip("쉴드 파랑(DESIGN §1 중립 기능 #3FA9FF)")]
    [SerializeField] private Color shieldColor = new Color32(63, 169, 255, 255);
    [Tooltip("본체 평소(청록)")]
    [SerializeField] private Color coreColor = new Color32(102, 246, 255, 255);
    [Tooltip("본체 coreWarnAt 이하(목표 앰버 #FFB021)")]
    [SerializeField] private Color coreWarnColor = new Color32(255, 176, 33, 255);
    [Tooltip("본체 coreDangerAt 이하·습격 예고·습격 중(위험 빨강 #FF5A3C)")]
    [SerializeField] private Color dangerColor = new Color32(255, 90, 60, 255);
    [Tooltip("분석 완료(녹색 #33F259)")]
    [SerializeField] private Color securedColor = new Color32(51, 242, 89, 255);
    [Tooltip("다음 습격 대기 글자")]
    [SerializeField] private Color calmColor = new Color32(211, 235, 242, 255);
    [SerializeField] private Color dimColor = new Color32(126, 167, 181, 255);
    [Tooltip("구역 제압 칸·글자(목표 앰버 — 다 채우면 securedColor)")]
    [SerializeField] private Color sectorColor = new Color32(255, 176, 33, 255);
    [SerializeField, Range(0f, 1f)] private float coreWarnAt = .5f;
    [SerializeField, Range(0f, 1f)] private float coreDangerAt = .25f;

    [Header("Layout")]
    [SerializeField, Range(4, 40)] private int barCells = 20;

    [Header("Motion (실제 시간, 초)")]
    [SerializeField, Min(.01f)] private float fadeInTime = .2f;
    [SerializeField, Min(.01f)] private float fadeOutTime = .25f;
    [Tooltip("RAID INCOMING 깜박임 주기")]
    [SerializeField, Min(.1f)] private float blinkPeriod = .5f;
    [Tooltip("피격 번쩍임 길이")]
    [SerializeField, Min(.01f)] private float hitFlashTime = .25f;
    [SerializeField, Range(0f, 1f)] private float hitFlashWhite = .55f;
    [Tooltip("본체 위험(25% 이하) 맥동 주기")]
    [SerializeField, Min(.1f)] private float dangerPeriod = .8f;

    private IDungeonServerSource source;
    private bool initialized, hadServer;
    private float clock, alpha;
    private readonly StringBuilder builder = new StringBuilder(64);
    // 표시 값(정수 — 바뀔 때만 글자·막대를 바꾼다)
    private int shownShield = -1, shownShieldMax = -1, shownHealth = -1, shownHealthMax = -1, shownCoreTone = -1;
    private int shownSeconds = int.MinValue, shownRaiders = int.MinValue, shownRooms = int.MinValue, shownCleared = -1, shownTotal = -1;
    private int shownPhase = -1;
    private int shieldLit, coreLit;
    private float lastShield = -1f, lastHealth = -1f;
    private float shieldHitAt = -100f, coreHitAt = -100f;
    private int shieldFlashStep = -1, coreFlashStep = -1;

    // ===== 검증이 읽는 값 =====
    public IDungeonServerSource Source => source;
    public bool HasServer => SourceAlive() && source.HasServer;
    public float Alpha => alpha;
    public float PanelAlpha => panelGroup != null ? panelGroup.alpha : 0f;
    /// <summary>연구소 2차: 구역 제압 줄 알파(제압할 구역이 있을 때 1).</summary>
    public float SectorAlpha => sectorGroup != null ? sectorGroup.alpha : 0f;
    public DungeonSiegePhase ShownPhase => (DungeonSiegePhase)Mathf.Max(0, shownPhase);
    /// <summary>쉴드·본체 막대의 켜진 칸 수와 칸 수.</summary>
    public int ShieldCellsLit => shieldLit;
    public int CoreCellsLit => coreLit;
    public int BarCells => barCells;
    /// <summary>본체 막대 색 단계(0 청록·1 앰버·2 빨강).</summary>
    public int CoreTone => Mathf.Max(0, shownCoreTone);
    public Color ShieldColor => shieldColor;
    public Color CoreColorFor(int tone) => tone >= 2 ? dangerColor : tone == 1 ? coreWarnColor : coreColor;
    public Color DangerColor => dangerColor;
    public Color SecuredColor => securedColor;
    public float CoreWarnAt => coreWarnAt;
    public float CoreDangerAt => coreDangerAt;
    /// <summary>상태 줄 글자의 CanvasRenderer 알파(RAID INCOMING 깜박임 확인용).</summary>
    public float StatusBlinkAlpha => statusText != null ? statusText.canvasRenderer.GetAlpha() : 0f;
    public bool ShieldFlashing => clock - shieldHitAt < hitFlashTime;
    public bool CoreFlashing => clock - coreHitAt < hitFlashTime;
    public RectTransform Panel => panel;
    public CanvasGroup Group => group;
    public DungeonTerminalGaugeGraphic Plate => plate;
    public DungeonTerminalGaugeGraphic Icon => icon;
    public DungeonTerminalGaugeGraphic ShieldBar => shieldBar;
    public DungeonTerminalGaugeGraphic CoreBar => coreBar;
    public DungeonTerminalGaugeGraphic SectorBar => sectorBar;
    public TMP_Text TitleText => titleText;
    public TMP_Text ShieldLabel => shieldLabel;
    public TMP_Text ShieldValue => shieldValue;
    public TMP_Text CoreLabel => coreLabel;
    public TMP_Text CoreValue => coreValue;
    public TMP_Text StatusText => statusText;
    public TMP_Text SectorText => sectorText;
    public Color SectorColor => sectorColor;

    private void Awake() => EnsureInit();

    /// <summary>부품을 초기 상태(안 보임)로 둔다. 부모가 먼저 불러도 된다.</summary>
    public void EnsureInit()
    {
        if (initialized) return;
        initialized = true;
        if (group == null) group = GetComponent<CanvasGroup>();
        if (group != null)
        {
            group.alpha = 1f;
            group.ignoreParentGroups = true;
            group.interactable = false;
            group.blocksRaycasts = false;
        }
        alpha = 0f;
        SetAlpha(panelGroup, 0f);
        SetAlpha(sectorGroup, 0f);
        if (titleText != null) titleText.text = DungeonUiText.Static(titleLabel);
        if (shieldLabel != null) shieldLabel.text = DungeonUiText.Static(shieldCaption);
        if (coreLabel != null) coreLabel.text = DungeonUiText.Static(coreCaption);
        if (icon != null) icon.SetIconColor((Color32)shieldColor);
        if (panel != null) panel.anchoredPosition = HudPosition(false);
        ResetShown();
    }

    private void OnDestroy() => Unbind();

    /// <summary>서버 원본을 연결한다(같은 원본이면 그대로). 다음 Advance에서 모든 값을 다시 그린다.</summary>
    public void Bind(IDungeonServerSource server)
    {
        EnsureInit();
        if (ReferenceEquals(source, server)) { ResetShown(); return; }
        Unbind();
        source = server;
        ResetShown();
    }

    /// <summary>연결을 끊고 숨긴다(알파는 Advance에서 0으로 줄어든다).</summary>
    public void Unbind()
    {
        source = null;
        hadServer = false;
        ResetShown();
    }

    // 다음 갱신에서 모든 값을 다시 쓰게 한다(피격 번쩍임 기준값도 버린다).
    private void ResetShown()
    {
        shownShield = shownShieldMax = shownHealth = shownHealthMax = shownCoreTone = -1;
        shownSeconds = shownRaiders = shownRooms = int.MinValue;
        shownCleared = shownTotal = -1;
        shownPhase = -1;
        lastShield = lastHealth = -1f;
        shieldHitAt = coreHitAt = -100f;
        shieldFlashStep = coreFlashStep = -1;
    }

    /// <summary>
    /// 실제 시간 dt만큼 진행한다. show = 던전 HUD를 보여도 되는지(부모 — HUD 보임·가리는 화면 없음·패배 정지 아님), bossBarVisible = 보스 바가 보이는지(자리).
    /// 할당하지 않는다.
    /// </summary>
    public void Advance(float deltaTime, bool show, bool bossBarVisible)
    {
        EnsureInit();
        deltaTime = Mathf.Max(0f, deltaTime);
        clock += deltaTime;
        bool has = SourceAlive() && source.HasServer;
        if (has && !hadServer) ResetShown();
        hadServer = has;
        if (has) Poll();

        bool visible = has && show;
        alpha = Mathf.MoveTowards(alpha, visible ? 1f : 0f, deltaTime / (visible ? fadeInTime : fadeOutTime));
        SetAlpha(panelGroup, alpha);
        if (panel != null)
        {
            var position = HudPosition(bossBarVisible);
            if (panel.anchoredPosition != position) panel.anchoredPosition = position;
        }
        Animate(has);
    }

    // 원본 값을 읽어 바뀐 것만 다시 그린다(이벤트가 오지 않아도 매 프레임 정수 비교 — 남은 시간·재생 쉴드).
    private void Poll()
    {
        float shield = Mathf.Max(0f, source.ShieldCurrent), shieldMax = Mathf.Max(0f, source.ShieldMax);
        float health = Mathf.Max(0f, source.HealthCurrent), healthMax = Mathf.Max(0f, source.HealthMax);
        if (lastShield >= 0f && shield < lastShield - .01f) shieldHitAt = clock;
        if (lastHealth >= 0f && health < lastHealth - .01f) coreHitAt = clock;
        lastShield = shield;
        lastHealth = health;

        int sv = Mathf.CeilToInt(shield - .0001f), sm = Mathf.RoundToInt(shieldMax);
        if (sv != shownShield || sm != shownShieldMax)
        {
            shownShield = sv;
            shownShieldMax = sm;
            shieldLit = Lit(shield, shieldMax);
            shieldFlashStep = -1;   // 다음 Animate가 막대 색을 다시 칠한다
            SetNumber(shieldValue, sv);
        }

        float ratio = healthMax > 0f ? health / healthMax : 0f;
        int tone = ratio <= coreDangerAt ? 2 : ratio <= coreWarnAt ? 1 : 0;
        int hv = Mathf.CeilToInt(health - .0001f), hm = Mathf.RoundToInt(healthMax);
        if (hv != shownHealth || hm != shownHealthMax || tone != shownCoreTone)
        {
            shownHealth = hv;
            shownHealthMax = hm;
            shownCoreTone = tone;
            coreLit = Lit(health, healthMax);
            coreFlashStep = -1;
            SetNumber(coreValue, hv);
            if (coreValue != null)
            {
                Color c = tone == 0 ? (Color)calmColor : CoreColorFor(tone);
                if (coreValue.color != c) coreValue.color = c;
            }
        }

        var phase = source.SiegePhase;
        float remaining = source.PhaseTimeRemaining;
        int seconds = phase == DungeonSiegePhase.Calm || phase == DungeonSiegePhase.Warning ? Mathf.Max(0, Mathf.CeilToInt(remaining - .0001f)) : -1;
        var raiders = source.Raiders;
        int raiderCount = phase == DungeonSiegePhase.Raid ? (raiders != null ? raiders.Count : 0) : -1;
        int rooms = phase == DungeonSiegePhase.Dormant ? Mathf.Max(0, source.RoomsUntilSiege) : -1;
        if ((int)phase != shownPhase || seconds != shownSeconds || raiderCount != shownRaiders || rooms != shownRooms)
        {
            bool phaseChanged = (int)phase != shownPhase;
            shownPhase = (int)phase;
            shownSeconds = seconds;
            shownRaiders = raiderCount;
            shownRooms = rooms;
            WriteStatus(phase, remaining, raiderCount, rooms);
            if (phaseChanged) ApplyPhaseLook(phase);
        }

        // 연구소 2차: 구역 제압 진행(다 채우면 서버가 출구 문으로 변한다).
        int total = Mathf.Max(0, source.RoomsTotal), cleared = Mathf.Clamp(source.RoomsCleared, 0, total);
        if (cleared != shownCleared || total != shownTotal)
        {
            shownCleared = cleared;
            shownTotal = total;
            SetAlpha(sectorGroup, total > 0 ? 1f : 0f);
            Color tint = total > 0 && cleared >= total ? securedColor : sectorColor;
            if (sectorText != null)
            {
                builder.Clear();
                builder.AppendStatic(sectorCaption).Append(DungeonUiText.SpaceTag).AppendNumber(cleared).Append('/').AppendNumber(total);
                sectorText.SetText(builder);
                if (sectorText.color != tint) sectorText.color = tint;
            }
            if (sectorBar != null) sectorBar.SetCells(total, cleared, total, (Color32)tint, -1, default, -1, default);
        }
    }

    // 상태 줄 글자(바뀔 때만 — 남은 시간은 정수 초가 바뀔 때만).
    private void WriteStatus(DungeonSiegePhase phase, float remaining, int raiderCount, int rooms)
    {
        if (statusText == null) return;
        builder.Clear();
        Color color;
        switch (phase)
        {
            case DungeonSiegePhase.Dormant:
                if (rooms > 0)
                    builder.AppendStatic(roomsPrefix).Append(DungeonUiText.SpaceTag).AppendNumber(rooms).Append(DungeonUiText.SpaceTag).AppendStatic(rooms == 1 ? roomSuffix : roomsSuffix);
                else builder.AppendStatic(standbyLabel);
                color = dimColor;
                break;
            case DungeonSiegePhase.Calm:
                builder.AppendStatic(nextRaidLabel).Append(DungeonUiText.SpaceTag).AppendCountdown(remaining);
                color = calmColor;
                break;
            case DungeonSiegePhase.Warning:
                builder.AppendStatic(incomingLabel).Append(DungeonUiText.SpaceTag).AppendCountdown(remaining);
                color = dangerColor;
                break;
            case DungeonSiegePhase.Raid:
                builder.AppendStatic(raidLabel).Append(DungeonUiText.SpaceTag).Append('x').AppendNumber(Mathf.Max(0, raiderCount));
                color = dangerColor;
                break;
            default:
                builder.AppendStatic(securedLabel);
                color = securedColor;
                break;
        }
        statusText.SetText(builder);
        if (statusText.color != color) statusText.color = color;
    }

    // 단계가 바뀔 때만: 판 테두리(예고·습격 = 빨강, 완료 = 녹색, 그 밖 = 중립 청록)·아이콘 색.
    private void ApplyPhaseLook(DungeonSiegePhase phase)
    {
        bool danger = phase == DungeonSiegePhase.Warning || phase == DungeonSiegePhase.Raid;
        bool secured = phase == DungeonSiegePhase.Secured;
        if (plate != null) plate.SetChip(danger ? (Color32)dangerColor : secured ? (Color32)securedColor : (Color32)shieldColor, !danger && !secured);
        if (icon != null) icon.SetIconColor(danger ? (Color32)dangerColor : secured ? (Color32)securedColor : (Color32)shieldColor);
    }

    // 막대 색(피격 번쩍임 — 정수 단계로만 바꿔 Mesh 재생성을 줄인다)·깜박임. 알파·색만.
    private void Animate(bool has)
    {
        // 피격 번쩍임: 0.25초 동안 흰빛 쪽으로(4단계).
        int sStep = FlashStep(shieldHitAt), cStep = FlashStep(coreHitAt);
        if (shieldBar != null && sStep != shieldFlashStep)
        {
            shieldFlashStep = sStep;
            shieldBar.SetCells(barCells, shieldLit, barCells, (Color32)Color.Lerp(shieldColor, Color.white, hitFlashWhite * sStep / 4f), -1, default, -1, default);
        }
        if (coreBar != null && cStep != coreFlashStep)
        {
            coreFlashStep = cStep;
            var baseColor = CoreColorFor(Mathf.Max(0, shownCoreTone));
            int warnMark = Mathf.RoundToInt(barCells * coreWarnAt), dangerMark = Mathf.RoundToInt(barCells * coreDangerAt);
            Color32 mark = new Color32(126, 167, 181, 160);
            coreBar.SetCells(barCells, coreLit, barCells, (Color32)Color.Lerp(baseColor, Color.white, hitFlashWhite * cStep / 4f), warnMark, mark, dangerMark, mark);
        }
        if (coreBar != null)
        {
            float a = has && shownCoreTone >= 2 ? .6f + .4f * (.5f + .5f * Mathf.Cos(clock * Mathf.PI * 2f / dangerPeriod)) : 1f;
            coreBar.canvasRenderer.SetAlpha(a);
        }
        if (statusText != null)
        {
            float blink = shownPhase == (int)DungeonSiegePhase.Warning ? .3f + .7f * (.5f + .5f * Mathf.Cos(clock * Mathf.PI * 2f / blinkPeriod)) : 1f;
            statusText.canvasRenderer.SetAlpha(blink);
        }
    }

    // 피격 뒤 경과 시간 → 번쩍임 단계(4 = 막 맞음 … 0 = 끝).
    private int FlashStep(float hitAt)
    {
        float t = clock - hitAt;
        if (t < 0f || t >= hitFlashTime) return 0;
        return Mathf.Clamp(4 - Mathf.FloorToInt(t / hitFlashTime * 4f), 1, 4);
    }

    private int Lit(float value, float max) => max > 0f ? Mathf.Clamp(Mathf.CeilToInt(value / max * barCells - .0001f), 0, barCells) : 0;

    private void SetNumber(TMP_Text text, int value)
    {
        if (text == null) return;
        builder.Clear();
        builder.AppendNumber(Mathf.Max(0, value));
        text.SetText(builder);
    }

    private static void SetAlpha(CanvasGroup g, float a)
    {
        if (g != null && !Mathf.Approximately(g.alpha, a)) g.alpha = a;
    }

    private bool SourceAlive()
    {
        if (source == null) return false;
        if (source is Object unityObject && unityObject == null)
        {
            source = null;
            return false;
        }
        return true;
    }
}
