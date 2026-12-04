using TMPro;
using UnityEngine;

/// <summary>
/// 연구소 서버 상태 판(2026-11-30, optical-lab DESIGN §6-1). DungeonRoomStatus Prefab 안 부품(ServerPanel)이다.
/// 원본 연결·보임·보스 바 이동은 부모 <see cref="DungeonRoomStatus"/>가 넘기고(Bind·Unbind, LateUpdate → <see cref="Advance"/>),
/// 값은 매 Advance에 원본에서 읽어 바뀐 것만 다시 그린다(이벤트 없이 정수 비교 — 습격까지 남은 시간·재생 방어막도 같은 방식).
/// - 자리: 오른쪽 HUD 열 미니맵 바로 아래(anchor·pivot (1,1), 미니맵 (−28,−28) 300×210 아래 12px = (−28,−250), 300×132) — 난이도 상승 계기 (−28,−470)보다 위.
///   보스 바가 보이면 미니맵과 같은 거리만큼 내려간다(<see cref="HudPosition"/> — DungeonMinimap.HudPosition 기준).
/// - 2026-12-04 사용자('서버실 상태(실시간 전투 중 UI)는 숫자로 표기하지 말고 아이콘으로 한눈에 보기 쉽게, 한국어로'): 숫자 표기(체력 값·m:ss·xN·n/m)와
///   영문 글자를 지우고 아이콘·칸 막대·고리·점과 짧은 한국어로 바꿨다. 줄 그리기는 원격 조종 화면 서버 판과 같은 <see cref="DungeonServerStatusRows"/>다.
///   구성(위 → 아래): 머리줄('서버실' + 오른쪽 상태 낱말 — 대기·다음 습격·습격 임박·습격 중·확보 완료) · 방어막 줄(방패 아이콘 + '방어막' + 20칸 막대, 0이면 깨진 방패) ·
///   본체 줄(서버 아이콘 + '본체' + 20칸 막대 — 청록 → 앰버 → 빨강, 빨강 구간 깜박임) · 습격 줄(고리 타이머 또는 경고 삼각·체크 + '습격' + 습격 적 표지 또는 남은 방 점) ·
///   구역 줄(구역 아이콘 + '구역' + 제압 칸 — 제압할 구역이 없으면 숨김). 판 테두리: 예고·습격 = 빨강, 완료 = 녹색, 그 밖 = 중립 청록.
/// - 보임: 서버가 있음(HasServer) && 부모가 준 show(던전 HUD 판정·패배 정지 아님). 서버가 없는 던전(전투훈련)에서는 알파 0 그대로다.
/// - 할당 0: 값은 표시 단위 정수로 비교해 바뀔 때만 다시 그리고(DungeonTerminalGaugeGraphic 값 설정은 같으면 무시), 낱말은 단계가 바뀔 때만 미리 만든 문자열을 넣는다.
///   깜박임은 CanvasRenderer·CanvasGroup 알파만 바꾼다.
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
    [SerializeField] private TMP_Text titleText;
    [Tooltip("2026-12-04: 서버 상태 줄(방어막·본체·습격·구역 — 원격 조종 화면 서버 판과 같은 그리기)")]
    [SerializeField] private DungeonServerStatusRows rows = new DungeonServerStatusRows();

    [Header("Text (정적 글꼴 — DungeonUiText.Glyphs 안, 공백은 여백 태그)")]
    [Tooltip("2026-12-04: 머리줄 낱말(옛 영문 'SERVER CORE' 대신)")]
    [SerializeField] private string titleWord = "서버실";

    [Header("Motion (실제 시간, 초)")]
    [SerializeField, Min(.01f)] private float fadeInTime = .2f;
    [SerializeField, Min(.01f)] private float fadeOutTime = .25f;

    private IDungeonServerSource source;
    private bool initialized, hadServer;
    private float alpha;
    private int shownPlate = -1;

    // ===== 검증이 읽는 값 =====
    public IDungeonServerSource Source => source;
    public bool HasServer => SourceAlive() && source.HasServer;
    public float Alpha => alpha;
    public float PanelAlpha => panelGroup != null ? panelGroup.alpha : 0f;
    public DungeonServerStatusRows Rows => rows;
    public string TitleWord => titleWord;
    public RectTransform Panel => panel;
    public CanvasGroup Group => group;
    public DungeonTerminalGaugeGraphic Plate => plate;
    public TMP_Text TitleText => titleText;
    // 아래는 줄 묶음(Rows) 값을 그대로 넘긴다(검증 편의).
    /// <summary>구역 줄 알파(제압할 구역이 있을 때 1).</summary>
    public float SectorAlpha => rows.SectorAlpha;
    public DungeonSiegePhase ShownPhase => rows.ShownPhase;
    /// <summary>방어막·본체 막대의 켜진 칸 수와 칸 수.</summary>
    public int ShieldCellsLit => rows.ShieldCellsLit;
    public int CoreCellsLit => rows.CoreCellsLit;
    public int BarCells => rows.BarCells;
    /// <summary>본체 막대 색 단계(0 청록·1 앰버·2 빨강).</summary>
    public int CoreTone => rows.CoreTone;
    public Color ShieldColor => rows.ShieldColor;
    public Color CoreColorFor(int tone) => rows.CoreColorFor(tone);
    public Color DangerColor => rows.DangerColor;
    public Color SecuredColor => rows.SecuredColor;
    public Color SectorColor => rows.SectorColor;
    public float CoreWarnAt => rows.WarnAt;
    public float CoreDangerAt => rows.DangerAt;
    /// <summary>상태 낱말의 CanvasRenderer 알파(습격 임박 깜박임 확인용).</summary>
    public float StatusBlinkAlpha => rows.StatusAlpha;
    public bool ShieldFlashing => rows.ShieldFlashing;
    public bool CoreFlashing => rows.CoreFlashing;
    public DungeonTerminalGaugeGraphic ShieldBar => rows.ShieldBar;
    public DungeonTerminalGaugeGraphic CoreBar => rows.CoreBar;
    public DungeonTerminalGaugeGraphic SectorBar => rows.SectorBar;
    public TMP_Text StatusText => rows.StatusText;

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
        if (rows == null) rows = new DungeonServerStatusRows();
        rows.Init();
        if (rows.SectorGroup != null) rows.SectorGroup.alpha = 0f;
        if (titleText != null) titleText.text = DungeonUiText.Static(titleWord);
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
        if (rows != null) rows.ResetShown();
        shownPlate = -1;
    }

    /// <summary>
    /// 실제 시간 dt만큼 진행한다. show = 던전 HUD를 보여도 되는지(부모 — HUD 보임·가리는 화면 없음·패배 정지 아님), bossBarVisible = 보스 바가 보이는지(자리).
    /// 할당하지 않는다.
    /// </summary>
    public void Advance(float deltaTime, bool show, bool bossBarVisible)
    {
        EnsureInit();
        deltaTime = Mathf.Max(0f, deltaTime);
        bool has = SourceAlive() && source.HasServer;
        if (has && !hadServer) ResetShown();
        hadServer = has;
        rows.Tick(has ? source : null, deltaTime);
        if (has) ApplyPlate(rows.ShownPhase);

        bool visible = has && show;
        alpha = Mathf.MoveTowards(alpha, visible ? 1f : 0f, deltaTime / (visible ? fadeInTime : fadeOutTime));
        SetAlpha(panelGroup, alpha);
        if (panel != null)
        {
            var position = HudPosition(bossBarVisible);
            if (panel.anchoredPosition != position) panel.anchoredPosition = position;
        }
    }

    // 단계가 바뀔 때만: 판 테두리(예고·습격 = 빨강, 완료 = 녹색, 그 밖 = 중립 청록).
    private void ApplyPlate(DungeonSiegePhase phase)
    {
        if ((int)phase == shownPlate) return;
        shownPlate = (int)phase;
        if (plate == null) return;
        bool danger = phase == DungeonSiegePhase.Warning || phase == DungeonSiegePhase.Raid;
        bool secured = phase == DungeonSiegePhase.Secured;
        plate.SetChip(danger ? (Color32)rows.DangerColor : secured ? (Color32)rows.SecuredColor : (Color32)rows.ShieldColor, !danger && !secured);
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
