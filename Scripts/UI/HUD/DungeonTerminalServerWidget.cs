using System.Text;
using TMPro;
using UnityEngine;

/// <summary>
/// 연구소 2차(2026-12-01, optical-lab DESIGN_V2 §6 — 사용자 2차 지적 8 '서버 상황은 휴대용 단말기 오른쪽에'): 현장 단말기 오른쪽 계기판(InfoPanel)의 서버 상황 위젯.
/// 서버 방어 던전(원본 <see cref="IDungeonServerSource.HasServer"/>)이면 <see cref="DungeonTerminalStatusPanel"/>이 목표(레버·출구) 구역 자리를 접고 이 위젯을 보인다.
/// 전투훈련(서버 없음)에서는 알파 0 그대로다(계기판은 지금 모습).
/// - 구성(위 → 아래, InfoPanel 구분선 아래 512×172): 머리줄(서버 육각 아이콘 + 'SERVER CORE' + 오른쪽 상태 글자) · SHIELD 막대(20칸 비스듬한 칸, 쉴드 파랑) + 값 ·
///   CORE 막대(청록 → 50% 이하 앰버 → 25% 이하 빨강, 25% 이하 맥동) + 값 · RAIDERS 칩(습격 적 종류별 'ROLLER x3' — 많은 순 최대 3칸, 종류가 넘치면 셋째 칸 'OTHER xN',
///   없으면 'NONE') · SECTORS 막대(제압한 전투 구역 칸 — 앰버, 다 채우면 녹색) + 'done/total' · 안내 줄(해금 전 '모든 구역 제압 시 서버가 출구로 열림',
///   뒤 '서버 출구 개방 · 서버 홀로 돌아가기').
/// - 상태 글자(서버 HUD 판 DungeonServerPanel·CCTV 오버레이와 같은 문구·색): Dormant 'RAID IN n ROOMS'(0이면 'STANDBY') · Calm 'NEXT RAID m:ss' ·
///   Warning 'RAID INCOMING m:ss'(빨강 점멸) · Raid 'RAID xN'(살아 있는 습격 적 수, 빨강) · Secured 'SECURED'(녹색).
/// - 표시만 한다(게임 상태를 바꾸지 않고 DungeonManager를 참조하지 않는다). 값은 <see cref="Advance"/>마다 원본에서 읽어 표시 정수가 바뀐 것만 다시 쓴다
///   (이벤트 구독 없음 — 남은 시간·습격 적 수도 같은 방식). 단말기가 열린 동안만 불린다(단말기는 열면 일시정지 — 실제 시간).
/// - 할당 0: 글자는 StringBuilder → TMP SetText(숫자는 <see cref="DungeonUiText.AppendNumber"/>). 습격 적 종류는 고정 버퍼에 모아 셈하고(문자열을 만들지 않음),
///   점멸·맥동은 CanvasRenderer 알파만 바꾼다.
/// Prefab 부품은 tools/Unity/DungeonFieldTerminalSetup.cs가 만든다(InfoPanel 자식 ServerRoot).
/// </summary>
[DisallowMultipleComponent]
public sealed class DungeonTerminalServerWidget : MonoBehaviour
{
    /// <summary>습격 적 종류 칩 수.</summary>
    public const int MaxChips = 3;
    // 종류 모음 버퍼(이보다 많은 종류는 'OTHER'에 더한다).
    private const int MaxKinds = 8;

    [Header("Parts")]
    [Tooltip("위젯 루트 CanvasGroup(서버가 있을 때만 알파 > 0 — 입력 차단 없음)")]
    [SerializeField] private CanvasGroup group;
    [SerializeField] private DungeonTerminalGaugeGraphic icon;
    [SerializeField] private TMP_Text titleText;
    [SerializeField] private TMP_Text statusText;
    [SerializeField] private TMP_Text shieldLabel;
    [SerializeField] private DungeonTerminalGaugeGraphic shieldBar;
    [SerializeField] private TMP_Text shieldValue;
    [SerializeField] private TMP_Text coreLabel;
    [SerializeField] private DungeonTerminalGaugeGraphic coreBar;
    [SerializeField] private TMP_Text coreValue;
    [SerializeField] private TMP_Text raidersLabel;
    [Tooltip("습격 적 종류 칩 판(Chip, MaxChips개)")]
    [SerializeField] private DungeonTerminalGaugeGraphic[] chipPlates = new DungeonTerminalGaugeGraphic[0];
    [Tooltip("칩 글자('ROLLER x3', 판과 같은 순서)")]
    [SerializeField] private TMP_Text[] chipTexts = new TMP_Text[0];
    [SerializeField] private TMP_Text raidersNone;
    [SerializeField] private TMP_Text sectorLabel;
    [SerializeField] private DungeonTerminalGaugeGraphic sectorBar;
    [SerializeField] private TMP_Text sectorValue;
    [SerializeField] private TMP_Text exitText;

    [Header("Text (정적 글꼴 — 영문 대문자·숫자, 한글은 DungeonUiText.Glyphs 안, 공백은 여백 태그)")]
    [SerializeField] private string titleLabel = "SERVER CORE";
    [SerializeField] private string shieldCaption = "SHIELD";
    [SerializeField] private string coreCaption = "CORE";
    [SerializeField] private string raidersCaption = "RAIDERS";
    [SerializeField] private string sectorCaption = "SECTORS";
    [SerializeField] private string roomsPrefix = "RAID IN";
    [SerializeField] private string roomsSuffix = "ROOMS";
    [SerializeField] private string roomSuffix = "ROOM";
    [SerializeField] private string standbyLabel = "STANDBY";
    [SerializeField] private string nextRaidLabel = "NEXT RAID";
    [SerializeField] private string incomingLabel = "RAID INCOMING";
    [SerializeField] private string raidLabel = "RAID";
    [SerializeField] private string securedLabel = "SECURED";
    [SerializeField] private string noneLabel = "NONE";
    [SerializeField] private string otherLabel = "OTHER";
    [Tooltip("안내 줄 — 출구 해금 전")]
    [SerializeField] private string exitLockedText = "모든 구역 제압 시 서버가 출구로 열림";
    [Tooltip("안내 줄 — 출구 해금 뒤(가운뎃점 앞 / 뒤)")]
    [SerializeField] private string exitOpenText = "서버 출구 개방";
    [SerializeField] private string exitOpenHint = "서버 홀로 돌아가기";

    [Header("Colors")]
    [SerializeField] private Color shieldColor = new Color32(63, 169, 255, 255);
    [SerializeField] private Color coreColor = new Color32(102, 246, 255, 255);
    [SerializeField] private Color coreWarnColor = new Color32(255, 176, 33, 255);
    [SerializeField] private Color dangerColor = new Color32(255, 90, 60, 255);
    [SerializeField] private Color securedColor = new Color32(51, 242, 89, 255);
    [SerializeField] private Color calmColor = new Color32(211, 235, 242, 255);
    [SerializeField] private Color dimColor = new Color32(126, 167, 181, 255);
    [Tooltip("구역 제압 칸·안내 강조(목표 앰버)")]
    [SerializeField] private Color sectorColor = new Color32(255, 176, 33, 255);
    [Tooltip("습격 적 칩 글자(밝은 빨강)")]
    [SerializeField] private Color chipTextColor = new Color32(255, 214, 204, 255);
    [SerializeField, Range(0f, 1f)] private float coreWarnAt = .5f;
    [SerializeField, Range(0f, 1f)] private float coreDangerAt = .25f;

    [Header("Layout · Motion (실제 시간, 초)")]
    [SerializeField, Range(4, 40)] private int barCells = 20;
    [Tooltip("RAID INCOMING 점멸 주기")]
    [SerializeField, Min(.1f)] private float blinkPeriod = .5f;
    [Tooltip("본체 위험(25% 이하) 맥동 주기")]
    [SerializeField, Min(.1f)] private float dangerPeriod = .8f;

    private IDungeonServerSource source;
    private bool initialized, visible, exitOpen;
    private float clock, reveal = 1f;
    private readonly StringBuilder builder = new StringBuilder(96);
    // 표시 값(정수 — 바뀔 때만 글자·막대를 바꾼다)
    private int shownShield = -1, shownShieldMax = -1, shownHealth = -1, shownHealthMax = -1, shownTone = -1;
    private int shownPhase = -1, shownSeconds = int.MinValue, shownRaiders = int.MinValue, shownRooms = int.MinValue;
    private int shownCleared = -1, shownTotal = -1, shownExit = -1, shownChipCount = -1;
    private int shieldLit, coreLit;
    // 습격 적 종류(이번 프레임 모음 — 이름은 그 종류 첫 습격 적의 kind 참조, 수)
    private readonly string[] kindNames = new string[MaxKinds];
    private readonly int[] kindCounts = new int[MaxKinds];
    private int kindCount, otherCount;
    // 칩에 보인 값(이름 참조·수 — 같은 종류·같은 수면 다시 쓰지 않는다)
    private readonly string[] chipKinds = new string[MaxChips];
    private readonly int[] chipCounts = new int[MaxChips];
    private readonly bool[] chipOther = new bool[MaxChips];

    // ===== 검증이 읽는 값 =====
    public IDungeonServerSource Source => source;
    /// <summary>위젯이 보이는 중인지(서버 방어 던전 — 정보 판이 정한다).</summary>
    public bool Visible => visible;
    /// <summary>원본이 살아 있고 서버가 있는지(정보 판이 매 프레임 비교해 배치를 바꾼다).</summary>
    public bool HasServer => SourceAlive() && source.HasServer;
    public float Alpha => group != null ? group.alpha : 0f;
    public DungeonSiegePhase ShownPhase => (DungeonSiegePhase)Mathf.Max(0, shownPhase);
    public int ShieldCellsLit => shieldLit;
    public int CoreCellsLit => coreLit;
    public int BarCells => barCells;
    /// <summary>본체 막대 색 단계(0 청록·1 앰버·2 빨강).</summary>
    public int CoreTone => Mathf.Max(0, shownTone);
    /// <summary>보이는 습격 적 칩 수(0 = 'NONE').</summary>
    public int ChipCount => Mathf.Max(0, shownChipCount);
    public int SectorsCleared => Mathf.Max(0, shownCleared);
    public int SectorsTotal => Mathf.Max(0, shownTotal);
    public bool ExitOpen => shownExit == 1;
    public float StatusBlinkAlpha => statusText != null ? statusText.canvasRenderer.GetAlpha() : 0f;
    public Color ShieldColor => shieldColor;
    public Color DangerColor => dangerColor;
    public Color SecuredColor => securedColor;
    public Color SectorColor => sectorColor;
    public CanvasGroup Group => group;
    public DungeonTerminalGaugeGraphic Icon => icon;
    public TMP_Text TitleText => titleText;
    public TMP_Text StatusText => statusText;
    public DungeonTerminalGaugeGraphic ShieldBar => shieldBar;
    public TMP_Text ShieldValue => shieldValue;
    public DungeonTerminalGaugeGraphic CoreBar => coreBar;
    public TMP_Text CoreValue => coreValue;
    public DungeonTerminalGaugeGraphic[] ChipPlates => chipPlates;
    public TMP_Text[] ChipTexts => chipTexts;
    public TMP_Text RaidersNone => raidersNone;
    public DungeonTerminalGaugeGraphic SectorBar => sectorBar;
    public TMP_Text SectorValue => sectorValue;
    public TMP_Text ExitText => exitText;

    private void Awake() => EnsureInit();

    /// <summary>부품을 초기 상태(안 보임)로 둔다. 정보 판이 먼저 불러도 된다.</summary>
    public void EnsureInit()
    {
        if (initialized) return;
        initialized = true;
        if (group == null) group = GetComponent<CanvasGroup>();
        if (group != null)
        {
            group.interactable = false;
            group.blocksRaycasts = false;
        }
        visible = false;
        SetGroupAlpha(0f);
        if (titleText != null) titleText.text = DungeonUiText.Static(titleLabel);
        if (shieldLabel != null) shieldLabel.text = DungeonUiText.Static(shieldCaption);
        if (coreLabel != null) coreLabel.text = DungeonUiText.Static(coreCaption);
        if (raidersLabel != null) raidersLabel.text = DungeonUiText.Static(raidersCaption);
        if (sectorLabel != null) sectorLabel.text = DungeonUiText.Static(sectorCaption);
        if (raidersNone != null) raidersNone.text = DungeonUiText.Static(noneLabel);
        if (icon != null) icon.SetIconColor((Color32)shieldColor);
        if (chipPlates != null)
            foreach (var plate in chipPlates)
                if (plate != null) plate.SetChip((Color32)dangerColor, false);
        ResetShown();
    }

    /// <summary>
    /// 서버 원본으로 보인다(정보 판 Refresh — 서버 방어 던전일 때). open = 출구가 해금됐는지(정보 판이 IDungeonExitSource에서 읽은 값).
    /// 원본이 바뀌면 모든 값을 다시 쓴다. 바로 한 번 읽어 그린다.
    /// </summary>
    public void Show(IDungeonServerSource server, bool open)
    {
        EnsureInit();
        if (!ReferenceEquals(source, server))
        {
            source = server;
            ResetShown();
        }
        exitOpen = open;
        visible = true;
        Poll();
        Animate();
        SetGroupAlpha(reveal);
    }

    /// <summary>숨긴다(서버 없는 던전·원본 해제). 연결도 끊는다.</summary>
    public void Hide()
    {
        EnsureInit();
        visible = false;
        source = null;
        ResetShown();
        SetGroupAlpha(0f);
    }

    /// <summary>열림 연출 진행(0 → 1 — 정보 판 시간표가 정한다). 보일 때만 알파에 곱한다.</summary>
    public void SetReveal(float value)
    {
        reveal = Mathf.Clamp01(value);
        if (visible) SetGroupAlpha(reveal);
    }

    /// <summary>실제 시간 dt만큼 진행한다(값 읽기 + 점멸·맥동). 보이지 않으면 아무것도 하지 않는다. 할당하지 않는다.</summary>
    public void Advance(float deltaTime)
    {
        EnsureInit();
        if (!visible) return;
        clock += Mathf.Max(0f, deltaTime);
        if (SourceAlive() && source.HasServer) Poll();
        Animate();
    }

    // 다음 갱신에서 모든 값을 다시 쓰게 한다.
    private void ResetShown()
    {
        shownShield = shownShieldMax = shownHealth = shownHealthMax = shownTone = -1;
        shownPhase = -1;
        shownSeconds = shownRaiders = shownRooms = int.MinValue;
        shownCleared = shownTotal = shownExit = shownChipCount = -1;
        for (int i = 0; i < MaxChips; i++)
        {
            chipKinds[i] = null;
            chipCounts[i] = -1;
            chipOther[i] = false;
        }
    }

    // 원본 값을 읽어 바뀐 것만 다시 그린다.
    private void Poll()
    {
        if (!SourceAlive()) return;
        float shield = Mathf.Max(0f, source.ShieldCurrent), shieldMax = Mathf.Max(0f, source.ShieldMax);
        float health = Mathf.Max(0f, source.HealthCurrent), healthMax = Mathf.Max(0f, source.HealthMax);
        int sv = Mathf.CeilToInt(shield - .0001f), sm = Mathf.RoundToInt(shieldMax);
        if (sv != shownShield || sm != shownShieldMax)
        {
            shownShield = sv;
            shownShieldMax = sm;
            shieldLit = Lit(shield, shieldMax);
            if (shieldBar != null) shieldBar.SetCells(barCells, shieldLit, barCells, (Color32)shieldColor, -1, default, -1, default);
            SetNumber(shieldValue, sv);
        }

        float ratio = healthMax > 0f ? health / healthMax : 0f;
        int tone = ratio <= coreDangerAt ? 2 : ratio <= coreWarnAt ? 1 : 0;
        int hv = Mathf.CeilToInt(health - .0001f), hm = Mathf.RoundToInt(healthMax);
        if (hv != shownHealth || hm != shownHealthMax || tone != shownTone)
        {
            shownHealth = hv;
            shownHealthMax = hm;
            shownTone = tone;
            coreLit = Lit(health, healthMax);
            var baseColor = tone >= 2 ? dangerColor : tone == 1 ? coreWarnColor : coreColor;
            int warnMark = Mathf.RoundToInt(barCells * coreWarnAt), dangerMark = Mathf.RoundToInt(barCells * coreDangerAt);
            Color32 mark = new Color32(126, 167, 181, 160);
            if (coreBar != null) coreBar.SetCells(barCells, coreLit, barCells, (Color32)baseColor, warnMark, mark, dangerMark, mark);
            SetNumber(coreValue, hv);
            if (coreValue != null)
            {
                Color c = tone == 0 ? calmColor : baseColor;
                if (coreValue.color != c) coreValue.color = c;
            }
        }

        var phase = source.SiegePhase;
        float remaining = source.PhaseTimeRemaining;
        int seconds = phase == DungeonSiegePhase.Calm || phase == DungeonSiegePhase.Warning ? Mathf.Max(0, Mathf.CeilToInt(remaining - .0001f)) : -1;
        var raiders = source.Raiders;
        int alive = raiders != null ? raiders.Count : 0;
        int raiderCount = phase == DungeonSiegePhase.Raid ? alive : -1;
        int rooms = phase == DungeonSiegePhase.Dormant ? Mathf.Max(0, source.RoomsUntilSiege) : -1;
        if ((int)phase != shownPhase || seconds != shownSeconds || raiderCount != shownRaiders || rooms != shownRooms)
        {
            bool phaseChanged = (int)phase != shownPhase;
            shownPhase = (int)phase;
            shownSeconds = seconds;
            shownRaiders = raiderCount;
            shownRooms = rooms;
            WriteStatus(phase, remaining, raiderCount, rooms);
            if (phaseChanged && icon != null)
            {
                bool danger = phase == DungeonSiegePhase.Warning || phase == DungeonSiegePhase.Raid;
                icon.SetIconColor(danger ? (Color32)dangerColor : phase == DungeonSiegePhase.Secured ? (Color32)securedColor : (Color32)shieldColor);
            }
        }

        GatherKinds(raiders);
        WriteChips();

        int total = Mathf.Max(0, source.RoomsTotal), cleared = Mathf.Clamp(source.RoomsCleared, 0, total);
        int open = exitOpen || phase == DungeonSiegePhase.Secured ? 1 : 0;
        if (cleared != shownCleared || total != shownTotal || open != shownExit)
        {
            shownCleared = cleared;
            shownTotal = total;
            bool full = total > 0 && cleared >= total;
            Color tint = full ? securedColor : sectorColor;
            if (sectorBar != null) sectorBar.SetCells(total, cleared, total, (Color32)tint, -1, default, -1, default);
            if (sectorValue != null)
            {
                builder.Clear();
                builder.AppendNumber(cleared).Append('/').AppendNumber(total);
                sectorValue.SetText(builder);
                if (sectorValue.color != tint) sectorValue.color = tint;
            }
            if (open != shownExit)
            {
                shownExit = open;
                if (exitText != null)
                {
                    builder.Clear();
                    if (open == 1)
                        builder.AppendColorTag(sectorColor).AppendStatic(exitOpenText).Append("</color>").AppendSeparator().AppendStatic(exitOpenHint);
                    else builder.AppendColorTag(dimColor).AppendStatic(exitLockedText).Append("</color>");
                    exitText.SetText(builder);
                }
            }
        }
    }

    // 상태 글자(바뀔 때만 — 남은 시간은 정수 초가 바뀔 때만).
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

    // 습격 적을 종류별로 센다(이름 비교는 영문·숫자 앞부분 대소문자 무시 — 'Roller(Clone)' = 'roller'). 많은 순(같으면 먼저 나온 순)으로 정렬. 할당 없음.
    private void GatherKinds(System.Collections.Generic.IReadOnlyList<DungeonRaiderInfo> raiders)
    {
        kindCount = 0;
        otherCount = 0;
        if (raiders == null) return;
        for (int i = 0; i < raiders.Count; i++)
        {
            string kind = raiders[i].kind;
            int at = -1;
            for (int k = 0; k < kindCount; k++)
                if (SameKind(kindNames[k], kind)) { at = k; break; }
            if (at >= 0) { kindCounts[at]++; continue; }
            if (kindCount < MaxKinds)
            {
                kindNames[kindCount] = kind;
                kindCounts[kindCount] = 1;
                kindCount++;
            }
            else otherCount++;
        }
        // 많은 순 삽입 정렬(같은 수는 먼저 나온 순 유지)
        for (int i = 1; i < kindCount; i++)
        {
            string name = kindNames[i];
            int count = kindCounts[i], j = i - 1;
            while (j >= 0 && kindCounts[j] < count)
            {
                kindNames[j + 1] = kindNames[j];
                kindCounts[j + 1] = kindCounts[j];
                j--;
            }
            kindNames[j + 1] = name;
            kindCounts[j + 1] = count;
        }
    }

    // 칩: 종류가 MaxChips개 이하면 모두, 넘치면 앞 MaxChips − 1개 + 'OTHER x나머지'. 칩 내용이 바뀐 것만 다시 쓴다.
    private void WriteChips()
    {
        int chips = Mathf.Min(kindCount, MaxChips);
        bool overflow = kindCount > MaxChips || (otherCount > 0 && kindCount >= MaxChips);
        int rest = otherCount;
        if (overflow)
            for (int k = MaxChips - 1; k < kindCount; k++) rest += kindCounts[k];
        for (int i = 0; i < MaxChips; i++)
        {
            bool on = i < chips;
            bool other = on && overflow && i == MaxChips - 1;
            string name = on && !other ? kindNames[i] : null;
            int count = !on ? 0 : other ? rest : kindCounts[i];
            var plate = chipPlates != null && i < chipPlates.Length ? chipPlates[i] : null;
            var text = chipTexts != null && i < chipTexts.Length ? chipTexts[i] : null;
            if (plate != null && plate.enabled != on) plate.enabled = on;
            if (text != null && text.enabled != on) text.enabled = on;
            if (!on)
            {
                chipKinds[i] = null;
                chipCounts[i] = -1;
                chipOther[i] = false;
                continue;
            }
            if (chipCounts[i] == count && chipOther[i] == other && (other || SameKind(chipKinds[i], name))) continue;
            chipKinds[i] = name;
            chipCounts[i] = count;
            chipOther[i] = other;
            if (text == null) continue;
            builder.Clear();
            if (other) builder.AppendStatic(otherLabel);
            else AppendKind(builder, name);
            builder.Append(DungeonUiText.SpaceTag).Append('x').AppendNumber(count);
            text.SetText(builder);
            if (text.color != chipTextColor) text.color = chipTextColor;
        }
        if (chips != shownChipCount)
        {
            shownChipCount = chips;
            if (raidersNone != null && raidersNone.enabled != (chips == 0)) raidersNone.enabled = chips == 0;
        }
    }

    // 점멸(예고)·본체 위험 맥동 — 알파만.
    private void Animate()
    {
        if (statusText != null)
        {
            float blink = shownPhase == (int)DungeonSiegePhase.Warning ? .3f + .7f * (.5f + .5f * Mathf.Cos(clock * Mathf.PI * 2f / blinkPeriod)) : 1f;
            statusText.canvasRenderer.SetAlpha(blink);
        }
        if (coreBar != null)
        {
            float a = shownTone >= 2 ? .6f + .4f * (.5f + .5f * Mathf.Cos(clock * Mathf.PI * 2f / dangerPeriod)) : 1f;
            coreBar.canvasRenderer.SetAlpha(a);
        }
    }

    // 종류 이름: 영문·숫자만 대문자로(괄호·공백 등은 끊음, 최대 10자 — 'Roller(Clone)' → 'ROLLER'). 비면 'HOSTILE'(CCTV 이름표와 같은 규칙).
    private static void AppendKind(StringBuilder b, string kind)
    {
        int start = b.Length;
        if (!string.IsNullOrEmpty(kind))
            for (int i = 0; i < kind.Length && b.Length - start < 10; i++)
            {
                char c = kind[i];
                if (c >= 'a' && c <= 'z') b.Append((char)(c - 32));
                else if ((c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9')) b.Append(c);
                else if (b.Length > start) break;
            }
        if (b.Length == start) b.Append("HOSTILE");
    }

    // 같은 종류인지(영문·숫자 앞부분을 대소문자 무시로 비교 — AppendKind와 같은 규칙, 앞 10자). 할당 없음.
    private static bool SameKind(string a, string b)
    {
        if (ReferenceEquals(a, b)) return true;
        int ia = Skip(a, 0), ib = Skip(b, 0), n = 0;
        while (n < 10)
        {
            bool ea = a == null || ia >= a.Length || !AlphaNum(a[ia]);
            bool eb = b == null || ib >= b.Length || !AlphaNum(b[ib]);
            if (ea || eb) return ea && eb;
            if (Upper(a[ia]) != Upper(b[ib])) return false;
            ia++; ib++; n++;
        }
        return true;
    }

    // 앞쪽 영문·숫자가 아닌 글자를 건너뛴다(AppendKind는 첫 영문·숫자부터 센다).
    private static int Skip(string s, int i)
    {
        if (s == null) return 0;
        while (i < s.Length && !AlphaNum(s[i])) i++;
        return i;
    }

    private static bool AlphaNum(char c) => (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9');
    private static char Upper(char c) => c >= 'a' && c <= 'z' ? (char)(c - 32) : c;

    private int Lit(float value, float max) => max > 0f ? Mathf.Clamp(Mathf.CeilToInt(value / max * barCells - .0001f), 0, barCells) : 0;

    private void SetNumber(TMP_Text text, int value)
    {
        if (text == null) return;
        builder.Clear();
        builder.AppendNumber(Mathf.Max(0, value));
        text.SetText(builder);
    }

    private void SetGroupAlpha(float a)
    {
        if (group != null && !Mathf.Approximately(group.alpha, a)) group.alpha = a;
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
