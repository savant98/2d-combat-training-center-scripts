using System;
using System.Runtime.CompilerServices;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 2026-12-04 사용자('광학병기훈련 서버실 상태(실시간 전투 중 UI)는 숫자로 표기하지 말고 아이콘으로 한눈에 보기 쉽게, 한국어로'):
/// HUD 서버 판(<see cref="DungeonServerPanel"/>)과 원격 조종 화면 서버 판(<see cref="DungeonRemoteControlView"/>)이 함께 쓰는 서버 상태 줄 그리기.
/// 값은 <see cref="IDungeonServerSource"/>에서만 매 프레임 읽고(이벤트 없이 정수 비교), 바뀐 것만 다시 그린다. 숫자 글자는 쓰지 않는다.
/// - 방어막 줄: 방패 아이콘(IconShield, 파랑) + 칸 막대(20칸). 다 깎이면(켠 칸 0) 흐린 깨진 방패(IconShieldBroken)로 바뀐다.
/// - 본체 줄: 서버 아이콘(IconServer) + 칸 막대(50%·25% 자리 눈금). 청록 → warnAt 이하 앰버 → dangerAt 이하 빨강(아이콘도 같은 색),
///   빨강 구간에서는 아이콘·막대가 깜박인다(알파만).
/// - 습격 줄: 왼쪽 아이콘 + 오른쪽 점 줄 + 상태 낱말.
///   · 무장 전(Dormant): 흐린 경고 삼각(IconThreat) + 남은 방 수만큼 앰버 점(Pips, 최대 10) + '대기'.
///   · 남은 시간이 있으면(Calm·Raid = 다음 습격까지, Warning = 습격까지): 줄어드는 고리 타이머(RingTimer). Warning이면 고리가 빨강이고
///     고리·상태 낱말 '습격 임박'이 깜박인다. Calm = '다음 습격', Raid = '습격 중'.
///   · 습격·예고인데 남은 시간이 없으면 빨간 경고 삼각. 확보 완료(Secured) = 녹색 고리 + 체크(IconSecured) + '확보 완료'.
///   · 살아 있는 습격 적이 있으면 그 수만큼 빨간 적 표지(RaiderPips — 칸이 모자라면 마지막 자리에 '+')를 보인다. 남은 시간과 살아 있는 습격 적은
///     단계와 무관하게 함께 보인다(고리 + 적 표지 — 습격 규칙이 바뀌어도 그대로).
/// - 구역 줄(부품이 있을 때만 — HUD 판): 구역 아이콘(IconSector) + 칸 막대(칸 수 = 제압할 구역, 켬 = 제압한 구역 — 앰버, 다 채우면 녹색). 제압할 구역이 없으면 숨긴다.
/// - 피격: 방어막·본체가 줄면 그 막대가 0.25초 흰빛 쪽으로 번쩍인다(4단계 — 단계가 바뀔 때만 다시 그린다).
/// 고리 전체 길이: 계약에 단계 전체 시간이 없어 <see cref="Countdown"/>이 추정한다(남은 시간이 처음 보인 값 — 판단값).
/// 할당 0: 상태 낱말은 단계가 바뀔 때만 미리 만든 문자열(여백 태그)을 넣고, 깜박임은 CanvasRenderer 알파만 바꾼다.
/// 부품·낱말·색은 생성 도구(DungeonRoomStatusSetup·DungeonRemoteControlSetup)가 SerializedObject 경로('rows.shieldIcon' 등)로 연결한다.
/// </summary>
[Serializable]
public sealed class DungeonServerStatusRows
{
    /// <summary>습격 줄 왼쪽 아이콘 모양(검증용).</summary>
    public enum RaidLook
    {
        /// <summary>무장 전(Dormant) — 흐린 경고 삼각.</summary>
        Standby = 0,
        /// <summary>남은 시간이 있음 — 줄어드는 고리 타이머(Warning이면 빨강).</summary>
        Timer = 1,
        /// <summary>습격·예고인데 남은 시간이 없음 — 빨간 경고 삼각.</summary>
        Threat = 2,
        /// <summary>확보 완료 — 녹색 고리 + 체크.</summary>
        Secured = 3,
    }

    /// <summary>무장 전 남은 방 점 상한(Pips 부품 상한과 같다).</summary>
    public const int MaxRoomPips = 10;
    private static readonly Color32 MarkColor = new Color32(126, 167, 181, 160);

    [Header("부품(생성 도구가 연결 — 없는 부품의 줄은 건너뛴다)")]
    [SerializeField] private DungeonTerminalGaugeGraphic shieldIcon;
    [SerializeField] private DungeonTerminalGaugeGraphic shieldBar;
    [SerializeField] private DungeonTerminalGaugeGraphic coreIcon;
    [SerializeField] private DungeonTerminalGaugeGraphic coreBar;
    [Tooltip("습격 줄 아이콘(IconThreat·RingTimer·IconSecured를 오간다)")]
    [SerializeField] private DungeonTerminalGaugeGraphic raidIcon;
    [Tooltip("살아 있는 습격 적 표지(RaiderPips)")]
    [SerializeField] private DungeonTerminalGaugeGraphic raiderPips;
    [Tooltip("무장 전 남은 방 점(Pips)")]
    [SerializeField] private DungeonTerminalGaugeGraphic roomPips;
    [Tooltip("구역 줄 CanvasGroup(제압할 구역이 있을 때 알파 1)")]
    [SerializeField] private CanvasGroup sectorGroup;
    [SerializeField] private DungeonTerminalGaugeGraphic sectorIcon;
    [Tooltip("구역 칸 막대(CellBar — 칸 수 = RoomsTotal, 켬 = RoomsCleared)")]
    [SerializeField] private DungeonTerminalGaugeGraphic sectorBar;
    [SerializeField] private TMP_Text shieldLabel;
    [SerializeField] private TMP_Text coreLabel;
    [SerializeField] private TMP_Text raidLabel;
    [SerializeField] private TMP_Text sectorLabel;
    [Tooltip("상태 낱말(대기·다음 습격·습격 임박·습격 중·확보 완료)")]
    [SerializeField] private TMP_Text statusText;

    [Header("낱말(정적 글꼴 — DungeonUiText.Glyphs 안, 공백은 여백 태그)")]
    [SerializeField] private string shieldWord = "방어막";
    [SerializeField] private string coreWord = "본체";
    [SerializeField] private string raidWord = "습격";
    [SerializeField] private string sectorWord = "구역";
    [SerializeField] private string standbyWord = "대기";
    [SerializeField] private string nextRaidWord = "다음 습격";
    [SerializeField] private string incomingWord = "습격 임박";
    [SerializeField] private string raidingWord = "습격 중";
    [SerializeField] private string securedWord = "확보 완료";

    [Header("색")]
    [Tooltip("방어막 파랑(#3FA9FF)")]
    [SerializeField] private Color shieldColor = new Color32(63, 169, 255, 255);
    [Tooltip("본체 평소(청록)")]
    [SerializeField] private Color coreColor = new Color32(102, 246, 255, 255);
    [Tooltip("본체 warnAt 이하(앰버 #FFB021)")]
    [SerializeField] private Color warnColor = new Color32(255, 176, 33, 255);
    [Tooltip("본체 dangerAt 이하·습격 임박·습격 중·습격 적 표지(빨강 #FF5A3C)")]
    [SerializeField] private Color dangerColor = new Color32(255, 90, 60, 255);
    [Tooltip("확보 완료·구역을 다 제압함(녹색 #33F259)")]
    [SerializeField] private Color securedColor = new Color32(51, 242, 89, 255);
    [Tooltip("다음 습격 고리·낱말")]
    [SerializeField] private Color calmColor = new Color32(211, 235, 242, 255);
    [Tooltip("무장 전·깨진 방패")]
    [SerializeField] private Color dimColor = new Color32(126, 167, 181, 255);
    [Tooltip("구역 칸·아이콘(앰버 — 다 채우면 securedColor)")]
    [SerializeField] private Color sectorColor = new Color32(255, 176, 33, 255);
    [Tooltip("무장 전 남은 방 점")]
    [SerializeField] private Color roomColor = new Color32(255, 176, 33, 255);
    [SerializeField, Range(0f, 1f)] private float warnAt = .5f;
    [SerializeField, Range(0f, 1f)] private float dangerAt = .25f;

    [Header("모양·움직임(실제 시간, 초)")]
    [SerializeField, Range(4, 40)] private int barCells = 20;
    [Tooltip("습격 임박 깜박임 주기")]
    [SerializeField, Min(.1f)] private float blinkPeriod = .5f;
    [Tooltip("피격 번쩍임 길이")]
    [SerializeField, Min(.01f)] private float hitFlashTime = .25f;
    [SerializeField, Range(0f, 1f)] private float hitFlashWhite = .55f;
    [Tooltip("본체 위험(dangerAt 이하) 깜박임 주기")]
    [SerializeField, Min(.1f)] private float dangerPeriod = .8f;

    // 실행 상태(직렬화하지 않는다 — Init·ResetShown이 정한다)
    [NonSerialized] private string[] statusWords;
    [NonSerialized] private float clock, ringFraction;
    [NonSerialized] private int shownShieldLit, shownCoreLit, shownCoreTone, shownBroken, shownLook, shownLookKind, shownPhase;
    [NonSerialized] private int shownRaiders, shownRooms, shownCleared, shownTotal, shieldFlashStep, coreFlashStep;
    [NonSerialized] private float lastShield, lastHealth, shieldHitAt, coreHitAt;

    // ===== 검증이 읽는 값 =====
    public int BarCells => barCells;
    /// <summary>방어막·본체 막대의 켠 칸 수.</summary>
    public int ShieldCellsLit => Mathf.Max(0, shownShieldLit);
    public int CoreCellsLit => Mathf.Max(0, shownCoreLit);
    /// <summary>본체 색 단계(0 청록·1 앰버·2 빨강).</summary>
    public int CoreTone => Mathf.Max(0, shownCoreTone);
    /// <summary>방어막이 다 깎여 깨진 방패를 보이는지.</summary>
    public bool ShieldBroken => shownBroken == 1;
    /// <summary>마지막으로 읽은 습격 단계(아직 읽지 않았으면 Dormant).</summary>
    public DungeonSiegePhase ShownPhase => (DungeonSiegePhase)Mathf.Max(0, shownPhase);
    public RaidLook Look => (RaidLook)Mathf.Max(0, shownLookKind);
    /// <summary>고리 타이머의 남은 비율(0~1 — 고리가 아니면 0).</summary>
    public float RingFraction => ringFraction;
    /// <summary>읽은 살아 있는 습격 적 수·무장 전 남은 방 수(점으로 보인 수가 아니라 원본 값).</summary>
    public int RaidersShown => Mathf.Max(0, shownRaiders);
    public int RoomsShown => Mathf.Max(0, shownRooms);
    public bool ShieldFlashing => clock - shieldHitAt < hitFlashTime;
    public bool CoreFlashing => clock - coreHitAt < hitFlashTime;
    /// <summary>상태 낱말·습격 아이콘·본체 막대의 CanvasRenderer 알파(깜박임 확인용).</summary>
    public float StatusAlpha => statusText != null ? statusText.canvasRenderer.GetAlpha() : 0f;
    public float RaidIconAlpha => raidIcon != null ? raidIcon.canvasRenderer.GetAlpha() : 0f;
    public float CoreAlpha => coreBar != null ? coreBar.canvasRenderer.GetAlpha() : 0f;
    public float SectorAlpha => sectorGroup != null ? sectorGroup.alpha : 0f;
    public Color ShieldColor => shieldColor;
    public Color CoreColorFor(int tone) => tone >= 2 ? dangerColor : tone == 1 ? warnColor : coreColor;
    public Color DangerColor => dangerColor;
    public Color SecuredColor => securedColor;
    public Color CalmColor => calmColor;
    public Color DimColor => dimColor;
    public Color SectorColor => sectorColor;
    public Color RoomColor => roomColor;
    public float WarnAt => warnAt;
    public float DangerAt => dangerAt;
    public DungeonTerminalGaugeGraphic ShieldIcon => shieldIcon;
    public DungeonTerminalGaugeGraphic ShieldBar => shieldBar;
    public DungeonTerminalGaugeGraphic CoreIcon => coreIcon;
    public DungeonTerminalGaugeGraphic CoreBar => coreBar;
    public DungeonTerminalGaugeGraphic RaidIcon => raidIcon;
    public DungeonTerminalGaugeGraphic RaiderPips => raiderPips;
    public DungeonTerminalGaugeGraphic RoomPips => roomPips;
    public CanvasGroup SectorGroup => sectorGroup;
    public DungeonTerminalGaugeGraphic SectorIcon => sectorIcon;
    public DungeonTerminalGaugeGraphic SectorBar => sectorBar;
    public TMP_Text ShieldLabel => shieldLabel;
    public TMP_Text CoreLabel => coreLabel;
    public TMP_Text RaidLabel => raidLabel;
    public TMP_Text SectorLabel => sectorLabel;
    public TMP_Text StatusText => statusText;

    /// <summary>단계별 상태 낱말(공백 그대로 — 검증용).</summary>
    public string WordFor(DungeonSiegePhase phase)
    {
        switch (phase)
        {
            case DungeonSiegePhase.Dormant: return standbyWord;
            case DungeonSiegePhase.Calm: return nextRaidWord;
            case DungeonSiegePhase.Warning: return incomingWord;
            case DungeonSiegePhase.Raid: return raidingWord;
            default: return securedWord;
        }
    }

    /// <summary>이 줄이 쓰는 모든 낱말(생성 도구 글자 검사용 — 부를 때마다 새 배열).</summary>
    public string[] AllWords() => new[] { shieldWord, coreWord, raidWord, sectorWord, standbyWord, nextRaidWord, incomingWord, raidingWord, securedWord };

    /// <summary>줄 라벨·고정 색을 넣고 표시 값을 비운다(여러 번 불러도 된다 — 상태 낱말 문자열은 처음 한 번만 만든다).</summary>
    public void Init()
    {
        SetWord(shieldLabel, shieldWord);
        SetWord(coreLabel, coreWord);
        SetWord(raidLabel, raidWord);
        SetWord(sectorLabel, sectorWord);
        if (statusWords == null || statusWords.Length != 5)
            statusWords = new[]
            {
                DungeonUiText.Static(standbyWord), DungeonUiText.Static(nextRaidWord), DungeonUiText.Static(incomingWord),
                DungeonUiText.Static(raidingWord), DungeonUiText.Static(securedWord),
            };
        if (raiderPips != null) raiderPips.SetIconColor((Color32)dangerColor);
        ResetShown();
    }

    /// <summary>다음 Tick에서 모든 값을 다시 쓰게 한다(피격 번쩍임 기준값도 버린다).</summary>
    public void ResetShown()
    {
        shownShieldLit = shownCoreLit = shownCoreTone = shownBroken = shownLook = shownLookKind = shownPhase = -1;
        shownRaiders = shownRooms = shownCleared = shownTotal = -1;
        shieldFlashStep = coreFlashStep = -1;
        lastShield = lastHealth = -1f;
        shieldHitAt = coreHitAt = -100f;
        ringFraction = 0f;
    }

    /// <summary>
    /// 실제 시간 dt만큼 진행한다. source가 있으면(부르는 쪽이 살아 있고 HasServer인지 확인한다) 값을 읽어 바뀐 것만 다시 그리고,
    /// 깜박임·피격 번쩍임을 알파·색으로 움직인다. 할당하지 않는다.
    /// </summary>
    public void Tick(IDungeonServerSource source, float deltaTime)
    {
        clock += Mathf.Max(0f, deltaTime);
        if (source != null) Poll(source);
        Animate(source != null);
    }

    private void Poll(IDungeonServerSource source)
    {
        // 방어막·본체(켠 칸 수로 비교 — 재생 중 작은 변화로는 다시 그리지 않는다)
        float shield = Mathf.Max(0f, source.ShieldCurrent), shieldMax = Mathf.Max(0f, source.ShieldMax);
        float health = Mathf.Max(0f, source.HealthCurrent), healthMax = Mathf.Max(0f, source.HealthMax);
        if (lastShield >= 0f && shield < lastShield - .01f) shieldHitAt = clock;
        if (lastHealth >= 0f && health < lastHealth - .01f) coreHitAt = clock;
        lastShield = shield;
        lastHealth = health;

        int shieldLit = Lit(shield, shieldMax);
        if (shieldLit != shownShieldLit)
        {
            shownShieldLit = shieldLit;
            shieldFlashStep = -1;   // 다음 Animate가 막대를 다시 칠한다
        }
        int broken = shieldLit == 0 ? 1 : 0;
        if (broken != shownBroken)
        {
            shownBroken = broken;
            if (shieldIcon != null)
            {
                shieldIcon.DrawPart = broken == 1 ? DungeonTerminalGaugeGraphic.Part.IconShieldBroken : DungeonTerminalGaugeGraphic.Part.IconShield;
                shieldIcon.SetIconColor((Color32)(broken == 1 ? dimColor : shieldColor));
            }
        }

        float ratio = healthMax > 0f ? health / healthMax : 0f;
        int tone = ratio <= dangerAt ? 2 : ratio <= warnAt ? 1 : 0;
        int coreLit = Lit(health, healthMax);
        if (coreLit != shownCoreLit || tone != shownCoreTone)
        {
            if (tone != shownCoreTone && coreIcon != null) coreIcon.SetIconColor((Color32)CoreColorFor(tone));
            shownCoreLit = coreLit;
            shownCoreTone = tone;
            coreFlashStep = -1;
        }

        // 습격 줄: 아이콘(단계·남은 시간)·고리·적 표지·남은 방 점·상태 낱말
        var phase = source.SiegePhase;
        float remaining = Mathf.Max(0f, source.PhaseTimeRemaining);
        bool timed = remaining > 0f && phase != DungeonSiegePhase.Dormant && phase != DungeonSiegePhase.Secured;
        var look = phase == DungeonSiegePhase.Secured ? RaidLook.Secured
            : timed ? RaidLook.Timer
            : phase == DungeonSiegePhase.Raid || phase == DungeonSiegePhase.Warning ? RaidLook.Threat
            : RaidLook.Standby;
        int lookCode = (int)look * 8 + (int)phase;   // 같은 모양이어도 단계가 바뀌면 색이 바뀐다(Warning 고리 = 빨강)
        if (lookCode != shownLook)
        {
            shownLook = lookCode;
            shownLookKind = (int)look;
            if (raidIcon != null)
            {
                switch (look)
                {
                    case RaidLook.Timer:
                        raidIcon.DrawPart = DungeonTerminalGaugeGraphic.Part.RingTimer;
                        raidIcon.SetIconColor((Color32)(phase == DungeonSiegePhase.Warning ? dangerColor : calmColor));
                        break;
                    case RaidLook.Threat:
                        raidIcon.DrawPart = DungeonTerminalGaugeGraphic.Part.IconThreat;
                        raidIcon.SetIconColor((Color32)dangerColor);
                        break;
                    case RaidLook.Secured:
                        raidIcon.DrawPart = DungeonTerminalGaugeGraphic.Part.IconSecured;
                        raidIcon.SetIconColor((Color32)securedColor);
                        break;
                    default:
                        raidIcon.DrawPart = DungeonTerminalGaugeGraphic.Part.IconThreat;
                        raidIcon.SetIconColor((Color32)dimColor);
                        break;
                }
            }
        }
        // 고리 비율(추정 전체 길이 — 고리가 아니어도 불러 추정기가 다음 카운트다운을 새로 잡게 한다)
        float fraction = Countdown.Fraction(source, phase, timed ? remaining : 0f);
        ringFraction = timed ? fraction : 0f;
        if (timed && raidIcon != null) raidIcon.SetRing(fraction);

        var raiders = source.Raiders;
        int alive = raiders != null ? raiders.Count : 0;
        int rooms = phase == DungeonSiegePhase.Dormant ? Mathf.Max(0, source.RoomsUntilSiege) : 0;
        if (alive != shownRaiders || rooms != shownRooms)
        {
            shownRaiders = alive;
            shownRooms = rooms;
            if (raiderPips != null) raiderPips.SetRaiders(alive);
            int pips = alive > 0 ? 0 : Mathf.Min(rooms, MaxRoomPips);
            if (roomPips != null) roomPips.SetPips(pips, pips, (Color32)roomColor);
        }

        if ((int)phase != shownPhase)
        {
            shownPhase = (int)phase;
            if (statusText != null)
            {
                int index = Mathf.Clamp((int)phase, 0, 4);
                if (statusWords != null && index < statusWords.Length) statusText.text = statusWords[index];
                Color color = phase == DungeonSiegePhase.Dormant ? dimColor
                    : phase == DungeonSiegePhase.Calm ? calmColor
                    : phase == DungeonSiegePhase.Secured ? securedColor
                    : dangerColor;
                if (statusText.color != color) statusText.color = color;
            }
        }

        // 구역 제압(다 채우면 서버가 출구 문으로 변한다 — 제압할 구역이 없으면 줄을 숨긴다)
        if (sectorBar == null && sectorGroup == null && sectorIcon == null) return;
        int total = Mathf.Max(0, source.RoomsTotal), cleared = Mathf.Clamp(source.RoomsCleared, 0, total);
        if (cleared != shownCleared || total != shownTotal)
        {
            shownCleared = cleared;
            shownTotal = total;
            if (sectorGroup != null)
            {
                float a = total > 0 ? 1f : 0f;
                if (!Mathf.Approximately(sectorGroup.alpha, a)) sectorGroup.alpha = a;
            }
            Color tint = total > 0 && cleared >= total ? securedColor : sectorColor;
            if (sectorIcon != null) sectorIcon.SetIconColor((Color32)tint);
            if (sectorBar != null) sectorBar.SetCells(total, cleared, total, (Color32)tint, -1, default, -1, default);
        }
    }

    // 막대 색(피격 번쩍임 — 정수 단계로만 바꿔 Mesh 재생성을 줄인다)·본체 위험 깜박임·습격 임박 깜박임. 알파·색만.
    private void Animate(bool has)
    {
        int shieldStep = FlashStep(shieldHitAt), coreStep = FlashStep(coreHitAt);
        if (shieldBar != null && shieldStep != shieldFlashStep)
        {
            shieldFlashStep = shieldStep;
            shieldBar.SetCells(barCells, Mathf.Max(0, shownShieldLit), barCells, (Color32)Color.Lerp(shieldColor, Color.white, hitFlashWhite * shieldStep / 4f), -1, default, -1, default);
        }
        if (coreBar != null && coreStep != coreFlashStep)
        {
            coreFlashStep = coreStep;
            int warnMark = Mathf.RoundToInt(barCells * warnAt), dangerMark = Mathf.RoundToInt(barCells * dangerAt);
            coreBar.SetCells(barCells, Mathf.Max(0, shownCoreLit), barCells, (Color32)Color.Lerp(CoreColorFor(CoreTone), Color.white, hitFlashWhite * coreStep / 4f),
                warnMark, MarkColor, dangerMark, MarkColor);
        }
        float core = has && shownCoreTone >= 2 ? .35f + .65f * Wave(dangerPeriod) : 1f;
        SetAlpha(coreBar, core);
        SetAlpha(coreIcon, core);
        float blink = has && shownPhase == (int)DungeonSiegePhase.Warning ? .3f + .7f * Wave(blinkPeriod) : 1f;
        SetAlpha(raidIcon, blink);
        SetAlpha(statusText, blink);
    }

    private float Wave(float period) => .5f + .5f * Mathf.Cos(clock * Mathf.PI * 2f / period);

    // 피격 뒤 경과 시간 → 번쩍임 단계(4 = 막 맞음 … 0 = 끝).
    private int FlashStep(float hitAt)
    {
        float t = clock - hitAt;
        if (t < 0f || t >= hitFlashTime) return 0;
        return Mathf.Clamp(4 - Mathf.FloorToInt(t / hitFlashTime * 4f), 1, 4);
    }

    private int Lit(float value, float max) => max > 0f ? Mathf.Clamp(Mathf.CeilToInt(value / max * barCells - .0001f), 0, barCells) : 0;

    private static void SetWord(TMP_Text text, string word)
    {
        if (text != null) text.text = DungeonUiText.Static(word);
    }

    private static void SetAlpha(Graphic graphic, float alpha)
    {
        if (graphic == null) return;
        var cr = graphic.canvasRenderer;
        if (Mathf.Abs(cr.GetAlpha() - alpha) > .001f) cr.SetAlpha(alpha);
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() => Countdown.Reset();

    /// <summary>
    /// 고리 타이머 전체 길이 추정(계약 IDungeonServerSource에 단계 전체 시간이 없어서 — 판단값). 같은 원본·같은 카운트다운 종류에서 남은 시간이 처음 보인 값을 전체로 보고,
    /// 남은 시간이 0.25초 넘게 늘면(새 카운트다운) 그 값을 새 전체로 본다. Calm과 Raid는 같은 '다음 예고까지' 카운트다운을 이어 쓰므로(습격을 막아 Raid → Calm이 돼도)
    /// 같은 종류로 보고, Warning(습격까지)은 다른 종류다. 정적이라 HUD 서버 판(매 프레임)과 원격 조종 화면 서버 판이 같은 비율을 본다. 할당 없음.
    /// </summary>
    public static class Countdown
    {
        private static int sourceKey, kind = -1;
        private static float total, last;

        /// <summary>지금 추정한 전체 길이(초 — 검증용).</summary>
        public static float Total => total;

        /// <summary>남은 비율(0~1). remaining ≤ 0이면 0(다음 카운트다운을 새로 잡는다).</summary>
        public static float Fraction(IDungeonServerSource source, DungeonSiegePhase phase, float remaining)
        {
            int key = source != null ? RuntimeHelpers.GetHashCode(source) : 0;
            int k = phase == DungeonSiegePhase.Warning ? 2 : phase == DungeonSiegePhase.Calm || phase == DungeonSiegePhase.Raid ? 1 : 0;
            remaining = Mathf.Max(0f, remaining);
            if (key != sourceKey || k != kind || remaining > last + .25f) total = remaining;
            else if (remaining > total) total = remaining;
            sourceKey = key;
            kind = k;
            last = remaining;
            return total > 0f ? Mathf.Clamp01(remaining / total) : 0f;
        }

        /// <summary>추정을 버린다(새 실행·검증 시작).</summary>
        public static void Reset()
        {
            sourceKey = 0;
            kind = -1;
            total = last = 0f;
        }
    }
}
