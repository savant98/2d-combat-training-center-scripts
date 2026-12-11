using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 폐광 광차 판(2026-12-08 광차 P2 3단계, 사용자 결정 '시작 방 = 하역장'). DungeonRoomStatus Prefab 안 부품(MinePanel)이다.
/// 원본 연결·보임·보스 바 이동은 부모 <see cref="DungeonRoomStatus"/>가 넘기고(Bind·Unbind, LateUpdate → <see cref="Advance"/>),
/// 값은 매 Advance에 원본(<see cref="IDungeonMineSource"/> — DungeonManager)에서 읽어 바뀐 것만 다시 그린다(서버 판 <see cref="DungeonServerPanel"/>과 같은 방식).
/// - 자리: 서버 판과 같은 자리(미니맵 바로 아래). 폐광 던전에는 서버가 없고 연구소 던전에는 화물 목표가 없어 둘이 함께 보이지 않는다.
/// - 실시간 전투 UI 규칙(2026-12-04 사용자 '숫자로 표기하지 말고 아이콘으로 한눈에 보기 쉽게, 한국어로'): 숫자 없이 아이콘·칸 막대·점·짧은 한국어만 쓴다.
///   구성(위 → 아래): 머리줄('화물 운송' + 오른쪽 화물 점 — 운송한 수만큼 채움, 다 하면 초록) ·
///   광차 줄(화물 광차 하나당 한 줄 — 시작 방에서 가까운 도크부터): 광차 아이콘(상태·체력 색, 운송 완료면 확보 아이콘) +
///   체력 칸 막대(청록 → 앰버 → 빨강, 미확인·파괴·운송 완료면 숨김) + 상태 낱말(미확인·대기·운행·탑승·정차·파괴·운송 완료).
///   3차 리메이크(2026-12-10 G1): 상태가 10칸(잔해 정지 Blocked·조립 Assembling·휴면 Dormant 추가)이다. G7c(D46): 전용 낱말 '잔해 정지'·'조립'·'호출 대기'.
///   낱말 색은 잔해 정지 = 앰버(잔해를 부숴야 함)·조립 = 광차 청록(진행 중)·호출 대기 = 대기와 같은 색. 체력 막대는 잔해 정지만 있고, 운송 완료 수는 Delivered만 센다.
///   다른 방에 있는 광차 줄은 흐리게, 파괴된 광차 줄은 아이콘·낱말이 깜박이고, 맞으면 막대가 번쩍이며 판 테두리가 잠시 빨강이 된다.
///   판 높이는 광차 수에 맞춰 줄어든다(Prefab은 <see cref="MaxRows"/>줄 높이).
/// - 보임: 화물 목표가 있음(HasMine && CartCount > 0) && 부모가 준 show(던전 HUD 판정·패배 정지 아님).
/// - 할당 0: 원본 값은 구조체로 읽고 표시 단위 정수로 비교해 바뀔 때만 다시 그린다(DungeonTerminalGaugeGraphic 값 설정은 같으면 무시).
///   낱말은 미리 만든 문자열을 넣고, 깜박임은 CanvasRenderer·CanvasGroup 알파만 바꾼다.
/// 시간: 실제 시간(부모가 Time.unscaledDeltaTime을 넘긴다). Prefab 부품은 tools/Unity/DungeonRoomStatusSetup.cs가 만든다.
/// </summary>
[DisallowMultipleComponent]
public sealed class DungeonMinePanel : MonoBehaviour
{
    /// <summary>광차 줄 상한(넘는 광차는 앞 줄만 보인다).</summary>
    public const int MaxRows = 4;
    /// <summary>판 폭·머리줄 높이·줄 간격·아래 여백(1080p 기준 px).</summary>
    public const float PanelWidth = 300f, HeaderHeight = 30f, RowStep = 22f, BottomPad = 10f;
    /// <summary>머리줄·첫 광차 줄의 세로 가운데(판 위 끝 기준, 아래로 음수).</summary>
    public const float TitleY = -17f, FirstRowY = -41f;
    /// <summary>화물 점 한 칸 간격(DungeonTerminalGaugeGraphic Pips — 8px 칸 + 4px 틈)·화물 점 오른쪽 끝(판 왼쪽 기준).</summary>
    public const float PipPitch = 12f, PipsRight = 288f;

    /// <summary>광차 줄 rows개를 담는 판 높이(1~MaxRows줄).</summary>
    public static float PanelHeight(int rows) => HeaderHeight + Mathf.Clamp(rows, 1, MaxRows) * RowStep + BottomPad;
    /// <summary>row번째 광차 줄의 세로 가운데(판 위 끝 기준).</summary>
    public static float RowY(int row) => FirstRowY - row * RowStep;
    /// <summary>화물 점 count개를 담는 폭(첫 칸 앞 1px — 마지막 칸 뒤 1px).</summary>
    public static float PipsWidth(int count) => Mathf.Max(1, count) * PipPitch - 2f;
    /// <summary>판 자리(anchor·pivot (1,1)) = 서버 판과 같은 자리(미니맵 아래). 보스 바가 보이면 미니맵과 함께 내려간다.</summary>
    public static Vector2 HudPosition(bool bossBarVisible) => DungeonServerPanel.HudPosition(bossBarVisible);

    private static readonly Color32 MarkColor = new Color32(126, 167, 181, 160);
    private const int PlateNeutral = 0, PlateDanger = 1, PlateDelivered = 2;
    private const int StatusKinds = 10;   // DungeonMineCartStatus 값 수(0~9). 넘는 값은 마지막 칸으로 붙잡는다.

    [Header("Parts")]
    [Tooltip("부품 루트 CanvasGroup(ignoreParentGroups — 띠 페이드와 독립, 알파 1)")]
    [SerializeField] private CanvasGroup group;
    [SerializeField] private RectTransform panel;
    [SerializeField] private CanvasGroup panelGroup;
    [SerializeField] private DungeonTerminalGaugeGraphic plate;
    [SerializeField] private TMP_Text titleText;
    [Tooltip("화물 점(Pips — 칸 수 = 화물 수, 채움 = 운송한 수)")]
    [SerializeField] private DungeonTerminalGaugeGraphic cargoPips;
    [Tooltip("광차 줄(MaxRows개 — 줄마다 CanvasGroup·아이콘·체력 막대·상태 낱말)")]
    [SerializeField] private CanvasGroup[] rowGroups = new CanvasGroup[MaxRows];
    [SerializeField] private DungeonTerminalGaugeGraphic[] rowIcons = new DungeonTerminalGaugeGraphic[MaxRows];
    [SerializeField] private DungeonTerminalGaugeGraphic[] rowBars = new DungeonTerminalGaugeGraphic[MaxRows];
    [SerializeField] private TMP_Text[] rowWords = new TMP_Text[MaxRows];

    [Header("낱말(정적 글꼴 — DungeonUiText.Glyphs 안, 공백은 여백 태그)")]
    [SerializeField] private string titleWord = "화물 운송";
    [SerializeField] private string unknownWord = "미확인";
    [SerializeField] private string dockedWord = "대기";
    [SerializeField] private string runningWord = "운행";
    [SerializeField] private string ridingWord = "탑승";
    [SerializeField] private string stoppedWord = "정차";
    [SerializeField] private string destroyedWord = "파괴";
    [SerializeField] private string deliveredWord = "운송 완료";
    [Tooltip("폐광 3차(D46): 잔해 앞에서 멈춤(Blocked)")]
    [SerializeField] private string blockedWord = "잔해 정지";
    [Tooltip("폐광 3차(D46): 소환 도크가 광차를 조립하는 중(Assembling)")]
    [SerializeField] private string assemblingWord = "조립";
    [Tooltip("폐광 3차(D46): 소환 전 휴면 — 소환 지점에서 호출할 수 있음(Dormant)")]
    [SerializeField] private string dormantWord = "호출 대기";

    [Header("색")]
    [Tooltip("광차 평소(청록 — 서버 판 본체와 같다)·판 테두리 중립")]
    [SerializeField] private Color cartColor = new Color32(102, 246, 255, 255);
    [Tooltip("체력 warnAt 이하(앰버 #FFB021)")]
    [SerializeField] private Color warnColor = new Color32(255, 176, 33, 255);
    [Tooltip("체력 dangerAt 이하·파괴·피격 판 테두리(빨강 #FF5A3C)")]
    [SerializeField] private Color dangerColor = new Color32(255, 90, 60, 255);
    [Tooltip("운송 완료(녹색 #33F259)")]
    [SerializeField] private Color deliveredColor = new Color32(51, 242, 89, 255);
    [Tooltip("대기·정차 낱말")]
    [SerializeField] private Color calmColor = new Color32(211, 235, 242, 255);
    [Tooltip("탑승 아이콘·낱말(지금 탄 광차 — 흰색)")]
    [SerializeField] private Color ridingColor = new Color32(244, 248, 255, 255);
    [Tooltip("미확인")]
    [SerializeField] private Color dimColor = new Color32(126, 167, 181, 255);
    [Tooltip("화물 점(운송 중 — 다 하면 deliveredColor)")]
    [SerializeField] private Color cargoColor = new Color32(255, 176, 33, 255);
    [SerializeField, Range(0f, 1f)] private float warnAt = .5f;
    [SerializeField, Range(0f, 1f)] private float dangerAt = .25f;

    [Header("모양·움직임(실제 시간, 초)")]
    [SerializeField, Range(4, 40)] private int barCells = 20;
    [Tooltip("지금 방에 없는 광차 줄 알파(다른 방 보관·터널 대기·미확인)")]
    [SerializeField, Range(0f, 1f)] private float awayAlpha = .55f;
    [Tooltip("파괴 깜박임 주기")]
    [SerializeField, Min(.1f)] private float blinkPeriod = .6f;
    [Tooltip("체력 위험(dangerAt 이하) 깜박임 주기")]
    [SerializeField, Min(.1f)] private float dangerPeriod = .8f;
    [Tooltip("피격 막대 번쩍임 길이")]
    [SerializeField, Min(.01f)] private float hitFlashTime = .25f;
    [SerializeField, Range(0f, 1f)] private float hitFlashWhite = .55f;
    [Tooltip("피격·파괴 뒤 판 테두리가 빨강으로 있는 시간")]
    [SerializeField, Min(.01f)] private float hitPlateTime = 1.2f;
    [SerializeField, Min(.01f)] private float fadeInTime = .2f;
    [SerializeField, Min(.01f)] private float fadeOutTime = .25f;

    // 실행 상태(직렬화하지 않는다 — EnsureInit·ResetShown이 정한다)
    [NonSerialized] private IDungeonMineSource source;
    [NonSerialized] private bool initialized, hadMine;
    [NonSerialized] private float alpha, clock, plateHitAt;
    [NonSerialized] private int shownCount, shownDelivered, shownPlate;
    [NonSerialized] private string[] words;
    [NonSerialized] private int[] rowCode, rowLit, rowTone, rowFlash, rowIcon;
    [NonSerialized] private float[] rowHealth, rowHitAt;
    [NonSerialized] private bool[] rowHere;

    // ===== 검증이 읽는 값 =====
    public IDungeonMineSource Source => source;
    public bool HasMine => SourceAlive() && source.HasMine && source.CartCount > 0;
    public float Alpha => alpha;
    public float PanelAlpha => panelGroup != null ? panelGroup.alpha : 0f;
    public string TitleWord => titleWord;
    public RectTransform Panel => panel;
    public CanvasGroup Group => group;
    public DungeonTerminalGaugeGraphic Plate => plate;
    public TMP_Text TitleText => titleText;
    public DungeonTerminalGaugeGraphic CargoPips => cargoPips;
    /// <summary>보이는 광차 줄 수·채운 화물 점 수(아직 그리지 않았으면 0).</summary>
    public int ShownCount => Mathf.Max(0, shownCount);
    public int ShownDelivered => Mathf.Max(0, shownDelivered);
    public int BarCells => barCells;
    public float AwayAlpha => awayAlpha;
    public float WarnAt => warnAt;
    public float DangerAt => dangerAt;
    /// <summary>판 테두리: 피격 빨강·운송 완료 녹색(둘 다 아니면 중립 청록).</summary>
    public bool PlateDangerShown => shownPlate == PlateDanger;
    public bool PlateDeliveredShown => shownPlate == PlateDelivered;
    public Color CartColor => cartColor;
    public Color DangerColor => dangerColor;
    public Color DeliveredColor => deliveredColor;
    public Color RidingColor => ridingColor;
    public Color DimColor => dimColor;
    public Color CargoColor => cargoColor;
    /// <summary>체력 색 단계(0 청록·1 앰버·2 빨강)의 색.</summary>
    public Color ToneColor(int tone) => tone >= 2 ? dangerColor : tone == 1 ? warnColor : cartColor;
    public DungeonMineCartStatus StatusAt(int row) => InRow(row) && rowCode[row] >= 0 ? (DungeonMineCartStatus)rowCode[row] : DungeonMineCartStatus.Unknown;
    public int CellsLitAt(int row) => InRow(row) ? Mathf.Max(0, rowLit[row]) : 0;
    public int ToneAt(int row) => InRow(row) ? Mathf.Max(0, rowTone[row]) : 0;
    public bool FlashingAt(int row) => InRow(row) && clock - rowHitAt[row] < hitFlashTime;
    public float RowAlpha(int row) => row >= 0 && row < MaxRows && rowGroups != null && row < rowGroups.Length && rowGroups[row] != null ? rowGroups[row].alpha : 0f;
    public CanvasGroup RowGroup(int row) => Part(rowGroups, row);
    public DungeonTerminalGaugeGraphic RowIcon(int row) => Part(rowIcons, row);
    public DungeonTerminalGaugeGraphic RowBar(int row) => Part(rowBars, row);
    public TMP_Text RowWord(int row) => Part(rowWords, row);
    /// <summary>상태 낱말(원문 — 공백 그대로).</summary>
    public string WordFor(DungeonMineCartStatus status) => status switch
    {
        DungeonMineCartStatus.Docked => dockedWord,
        DungeonMineCartStatus.Running => runningWord,
        DungeonMineCartStatus.Riding => ridingWord,
        DungeonMineCartStatus.Stopped => stoppedWord,
        DungeonMineCartStatus.Destroyed => destroyedWord,
        DungeonMineCartStatus.Delivered => deliveredWord,
        // 폐광 3차 G7c(D46): 잔해 정지·조립·호출 대기 전용 낱말.
        DungeonMineCartStatus.Blocked => blockedWord,
        DungeonMineCartStatus.Assembling => assemblingWord,
        DungeonMineCartStatus.Dormant => dormantWord,
        _ => unknownWord,
    };
    /// <summary>판에 쓰는 모든 낱말(머리줄 + 상태 — 글꼴·글자 목록 검사용).</summary>
    public string[] AllWords() => new[] { titleWord, unknownWord, dockedWord, runningWord, ridingWord, stoppedWord, destroyedWord, deliveredWord,
                                          blockedWord, assemblingWord, dormantWord };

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
        rowCode = new int[MaxRows];
        rowLit = new int[MaxRows];
        rowTone = new int[MaxRows];
        rowFlash = new int[MaxRows];
        rowIcon = new int[MaxRows];
        rowHealth = new float[MaxRows];
        rowHitAt = new float[MaxRows];
        rowHere = new bool[MaxRows];
        words = new string[StatusKinds];
        for (int i = 0; i < StatusKinds; i++) words[i] = DungeonUiText.Static(WordFor((DungeonMineCartStatus)i));
        alpha = 0f;
        SetGroupAlpha(panelGroup, 0f);
        for (int i = 0; i < MaxRows; i++) SetGroupAlpha(RowGroup(i), 0f);
        if (titleText != null) titleText.text = DungeonUiText.Static(titleWord);
        if (panel != null) panel.anchoredPosition = HudPosition(false);
        ResetShown();
    }

    private void OnDestroy() => Unbind();

    /// <summary>광차 원본을 연결한다(같은 원본이면 그대로). 다음 Advance에서 모든 값을 다시 그린다.</summary>
    public void Bind(IDungeonMineSource mine)
    {
        EnsureInit();
        if (ReferenceEquals(source, mine)) { ResetShown(); return; }
        Unbind();
        source = mine;
        ResetShown();
    }

    /// <summary>연결을 끊고 숨긴다(알파는 Advance에서 0으로 줄어든다).</summary>
    public void Unbind()
    {
        source = null;
        hadMine = false;
        if (initialized) ResetShown();
    }

    // 다음 갱신에서 모든 값을 다시 쓰게 한다(피격 번쩍임 기준값도 버린다).
    private void ResetShown()
    {
        shownCount = shownDelivered = shownPlate = -1;
        plateHitAt = -100f;
        for (int i = 0; i < MaxRows; i++) ResetRow(i);
    }

    private void ResetRow(int i)
    {
        rowCode[i] = rowLit[i] = rowTone[i] = rowFlash[i] = rowIcon[i] = -1;
        rowHealth[i] = -1f;
        rowHitAt[i] = -100f;
        rowHere[i] = false;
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
        bool has = SourceAlive() && source.HasMine && source.CartCount > 0;
        if (has && !hadMine) ResetShown();
        hadMine = has;
        if (has) Poll();
        Animate(has);

        bool visible = has && show;
        alpha = Mathf.MoveTowards(alpha, visible ? 1f : 0f, deltaTime / (visible ? fadeInTime : fadeOutTime));
        SetGroupAlpha(panelGroup, alpha);
        if (panel != null)
        {
            var position = HudPosition(bossBarVisible);
            if (panel.anchoredPosition != position) panel.anchoredPosition = position;
        }
    }

    // 원본 값을 읽어 바뀐 것만 다시 그린다(정수 비교 — 체력은 켠 칸 수·색 단계로 본다).
    private void Poll()
    {
        int count = Mathf.Clamp(source.CartCount, 0, MaxRows);
        if (count != shownCount)
        {
            shownCount = count;
            shownDelivered = -1;
            for (int i = 0; i < MaxRows; i++) ResetRow(i);
            if (panel != null)
            {
                var size = new Vector2(PanelWidth, PanelHeight(count));
                if (panel.sizeDelta != size) panel.sizeDelta = size;
            }
            if (cargoPips != null)
            {
                var rt = cargoPips.rectTransform;
                float width = PipsWidth(count);
                if (!Mathf.Approximately(rt.sizeDelta.x, width)) rt.sizeDelta = new Vector2(width, rt.sizeDelta.y);
            }
        }

        int delivered = 0;
        for (int i = 0; i < count; i++)
        {
            var info = source.CartAt(i);
            var status = info.status;
            int code = Mathf.Clamp((int)status, 0, StatusKinds - 1);
            status = (DungeonMineCartStatus)code;
            if (status == DungeonMineCartStatus.Delivered) delivered++;
            // 체력이 음수면 막대를 숨긴다(2차 재설계 — 적재 호퍼에서 기다리는 화물은 실은 광차가 없어 '대기'만 쓴다).
            bool bar = HasBar(status) && info.health01 >= 0f;
            float health = bar ? Mathf.Clamp01(info.health01) : -1f;
            // 피격: 막대가 있는 같은 광차의 체력이 줄었다(보관·복원·재조립으로 늘거나 그대로면 아님). 파괴로 바뀐 순간도 판 테두리를 빨갛게 한다.
            if (health >= 0f && rowHealth[i] >= 0f && health < rowHealth[i] - .001f)
            {
                rowHitAt[i] = clock;
                plateHitAt = clock;
            }
            if (status == DungeonMineCartStatus.Destroyed && rowCode[i] >= 0 && rowCode[i] != code) plateHitAt = clock;
            rowHealth[i] = health;

            if (code != rowCode[i])
            {
                rowCode[i] = code;
                var word = Part(rowWords, i);
                if (word != null)
                {
                    word.text = words[code];
                    var color = WordColor(status);
                    if (word.color != color) word.color = color;
                }
                rowFlash[i] = rowIcon[i] = -1;
            }
            int lit = bar ? Lit(health) : 0;
            int tone = bar ? ToneFor(health) : 0;
            if (lit != rowLit[i] || tone != rowTone[i])
            {
                rowLit[i] = lit;
                rowTone[i] = tone;
                rowFlash[i] = -1;   // 다음 Animate가 막대를 다시 칠한다
            }
            int iconCode = code * 4 + tone;
            if (iconCode != rowIcon[i])
            {
                rowIcon[i] = iconCode;
                var icon = Part(rowIcons, i);
                if (icon != null)
                {
                    icon.DrawPart = status == DungeonMineCartStatus.Delivered ? DungeonTerminalGaugeGraphic.Part.IconSecured : DungeonTerminalGaugeGraphic.Part.IconMineCart;
                    icon.SetIconColor((Color32)IconColor(status, tone));
                }
            }
            rowHere[i] = info.here || status == DungeonMineCartStatus.Delivered;
        }

        if (delivered != shownDelivered)
        {
            shownDelivered = delivered;
            bool all = count > 0 && delivered >= count;
            if (cargoPips != null) cargoPips.SetPips(count, delivered, (Color32)(all ? deliveredColor : cargoColor));
        }
    }

    // 줄 알파(다른 방은 흐리게)·막대 색(피격 번쩍임 — 정수 단계로만 바꿔 Mesh 재생성을 줄인다)·파괴·위험 깜박임·판 테두리. 알파·색만.
    private void Animate(bool has)
    {
        for (int i = 0; i < MaxRows; i++)
        {
            bool on = has && i < shownCount && rowCode[i] >= 0;
            SetGroupAlpha(RowGroup(i), on ? (rowHere[i] ? 1f : awayAlpha) : 0f);
            if (!on) continue;
            var status = (DungeonMineCartStatus)rowCode[i];
            bool bar = HasBar(status) && rowHealth[i] >= 0f;
            int step = bar ? FlashStep(rowHitAt[i]) : 0;
            var barGraphic = Part(rowBars, i);
            if (barGraphic != null && step != rowFlash[i])
            {
                rowFlash[i] = step;
                if (!bar) barGraphic.SetCells(0, 0, 0, default, -1, default, -1, default);
                else
                {
                    int warnMark = Mathf.RoundToInt(barCells * warnAt), dangerMark = Mathf.RoundToInt(barCells * dangerAt);
                    barGraphic.SetCells(barCells, Mathf.Max(0, rowLit[i]), barCells, (Color32)Color.Lerp(ToneColor(rowTone[i]), Color.white, hitFlashWhite * step / 4f),
                        warnMark, MarkColor, dangerMark, MarkColor);
                }
            }
            bool destroyed = status == DungeonMineCartStatus.Destroyed;
            bool danger = bar && rowTone[i] >= 2;
            float blink = destroyed ? .3f + .7f * Wave(blinkPeriod) : danger ? .35f + .65f * Wave(dangerPeriod) : 1f;
            SetAlpha(Part(rowIcons, i), blink);
            SetAlpha(Part(rowWords, i), destroyed ? blink : 1f);
            SetAlpha(barGraphic, danger ? blink : 1f);
        }

        if (!has) return;
        int plateCode = shownCount > 0 && shownDelivered >= shownCount ? PlateDelivered : clock - plateHitAt < hitPlateTime ? PlateDanger : PlateNeutral;
        if (plateCode == shownPlate) return;
        shownPlate = plateCode;
        if (plate != null)
            plate.SetChip(plateCode == PlateDanger ? (Color32)dangerColor : plateCode == PlateDelivered ? (Color32)deliveredColor : (Color32)cartColor, plateCode == PlateNeutral);
    }

    // 체력 막대: 살아 있는 광차만(잔해 정지 포함). 조립·휴면은 아직 광차가 없어 막대가 없다.
    private static bool HasBar(DungeonMineCartStatus status)
        => status != DungeonMineCartStatus.Unknown && status != DungeonMineCartStatus.Destroyed && status != DungeonMineCartStatus.Delivered
           && status != DungeonMineCartStatus.Assembling && status != DungeonMineCartStatus.Dormant;

    private int Lit(float health01) => Mathf.Clamp(Mathf.CeilToInt(health01 * barCells - .0001f), 0, barCells);

    private int ToneFor(float health01) => health01 <= dangerAt ? 2 : health01 <= warnAt ? 1 : 0;

    private Color IconColor(DungeonMineCartStatus status, int tone) => status switch
    {
        DungeonMineCartStatus.Unknown => dimColor,
        DungeonMineCartStatus.Destroyed => dangerColor,
        DungeonMineCartStatus.Delivered => deliveredColor,
        DungeonMineCartStatus.Riding => ridingColor,
        // 잔해 정지 = 정차와 같은 체력 색, 조립·휴면 = 대기와 같은 색(막대가 없어 체력 단계 0 = 평소 청록).
        DungeonMineCartStatus.Blocked => ToneColor(tone),
        DungeonMineCartStatus.Assembling => ToneColor(tone),
        DungeonMineCartStatus.Dormant => ToneColor(tone),
        _ => ToneColor(tone),
    };

    private Color WordColor(DungeonMineCartStatus status) => status switch
    {
        DungeonMineCartStatus.Unknown => dimColor,
        DungeonMineCartStatus.Running => cartColor,
        DungeonMineCartStatus.Riding => ridingColor,
        DungeonMineCartStatus.Destroyed => dangerColor,
        DungeonMineCartStatus.Delivered => deliveredColor,
        // 폐광 3차 G7c: 잔해 정지 = 앰버(잔해를 부숴야 다시 달린다), 조립 = 광차 청록(진행 중), 호출 대기 = 대기 색.
        DungeonMineCartStatus.Blocked => warnColor,
        DungeonMineCartStatus.Assembling => cartColor,
        DungeonMineCartStatus.Dormant => calmColor,
        _ => calmColor,   // 대기·정차
    };

    private float Wave(float period) => .5f + .5f * Mathf.Cos(clock * Mathf.PI * 2f / period);

    // 피격 뒤 경과 시간 → 번쩍임 단계(4 = 막 맞음 … 0 = 끝).
    private int FlashStep(float hitAt)
    {
        float t = clock - hitAt;
        if (t < 0f || t >= hitFlashTime) return 0;
        return Mathf.Clamp(4 - Mathf.FloorToInt(t / hitFlashTime * 4f), 1, 4);
    }

    private bool InRow(int row) => initialized && row >= 0 && row < MaxRows;

    private static T Part<T>(T[] parts, int i) where T : class => parts != null && i >= 0 && i < parts.Length ? parts[i] : null;

    private static void SetGroupAlpha(CanvasGroup g, float a)
    {
        if (g != null && !Mathf.Approximately(g.alpha, a)) g.alpha = a;
    }

    private static void SetAlpha(Graphic graphic, float a)
    {
        if (graphic == null) return;
        var cr = graphic.canvasRenderer;
        if (Mathf.Abs(cr.GetAlpha() - a) > .001f) cr.SetAlpha(a);
    }

    private bool SourceAlive()
    {
        if (source == null) return false;
        if (source is UnityEngine.Object unityObject && unityObject == null)
        {
            source = null;
            return false;
        }
        return true;
    }
}
