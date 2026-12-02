using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 연구소 서버 경보 띠(2026-11-30, optical-lab DESIGN §6-2). DungeonRoomStatus Prefab 안 부품(ServerAlert)이다.
/// 원본 이벤트 Alert(<see cref="DungeonSiegeAlert"/>)는 이 부품이 스스로 구독해 대기열에 넣고, 보임·시간표 멈춤·보스 바 가로 이동은 부모 <see cref="DungeonRoomStatus"/>가
/// LateUpdate마다 <see cref="Advance"/>로 넘긴다(새 던전·연결 해제 = <see cref="Clear"/>).
/// - 자리: 위 가운데 방 상태 띠(0,−6) 420×34·'잠금 해제!' 문구(0,−50) 360×56 아래(anchor·pivot (0.5,1), (0,−114), 460×44) — 등급 알림(화면 가운데 위 +300)보다 위.
///   띠가 보스 바 쪽으로 옮겨 가면 같은 x만큼 따라간다.
/// - 모양: 판(DungeonStatusPlateGraphic — 위험 = Hostile 빨강, 안내 = Exit 앰버, 완료 = Threat 톤 녹색 강조) + 빛줄(TrainingBeam) + 왼쪽 아이콘(서버 육각·경고 삼각·
///   방패) + 글자. 0.18초 가로로 열림(OutBack, 세로 불변) → 유지 → 0.35초 사라짐(전체 2.2초). 위급(SERVER CRITICAL·RAID INCOMING)은 글자가 깜박인다.
/// - 글자(정적 글꼴 — 영문 대문자·숫자, 공백은 여백 태그): SiegeArmed 'DEFEND THE SERVER' · RaidIncoming 'RAID INCOMING' · RaidStarted 'SERVER UNDER ATTACK' ·
///   ShieldDown 'SHIELD DOWN' · ServerCritical 'SERVER CRITICAL' · RaidRepelled 'RAID REPELLED' · SectorSecured 'ALL SECTORS SECURED'(녹색 — 모든 전투 구역 제압,
///   습격이 끝나고 서버가 출구 문으로 변한다) · ServerDestroyed 'SERVER DESTROYED'.
///   연구소 2차(2026-12-01, DESIGN_V2 §6): 샘플 기믹 삭제로 1차 샘플 경보(반납·집음·운반 거절)를 지웠다. 경보 값 6·9·10은 비어 있다(글자가 없어 대기열에 넣지 않는다).
///   연구소 3차(2026-12-01, DESIGN_V3 §3.3·§6): 원격 콘솔 지원 경보 ShieldRestored 'SHIELD RESTORED'(파랑 판·방패 아이콘)·ServerRepaired 'SERVER REPAIRED'(녹색 판·서버 육각).
///   두 경보는 무음이다(콘솔·방어막이 LabShieldRestore·LabServerRepair 소리를 따로 낸다 — 겹치지 않게, 판단값).
/// - 대기열(최대 8): 같은 종류가 이미 기다리거나 막 보이기 시작했으면(0.4초 안) 버린다. 기다리는 경보가 있으면 지금 경보를 0.9초 보인 뒤 넘긴다.
///   위급 경보(ServerCritical·ServerDestroyed)는 대기열 맨 앞에 서고, 위급이 아닌 경보를 0.3초 뒤 바로 밀어낸다.
/// - 시간표: 실제 시간. 컷씬·HUD 숨김·일시정지(현장 단말기 포함) 동안은 부모가 paused로 멈춘다 — 그동안 온 경보는 기다렸다가 이어서 보인다.
/// - 소리: 기존 효과음 재사용(경보 종류별 FeedbackDataSO — 비어 있으면 무음, 새 음원 없음). 경보가 보이기 시작할 때 한 번.
/// - 할당 0: 글자는 경보가 바뀔 때만 StringBuilder → TMP SetText. 매 프레임은 알파·자리·가로 배율·색만.
/// Prefab 부품은 tools/Unity/DungeonRoomStatusSetup.cs가 만든다.
/// </summary>
[DisallowMultipleComponent]
public sealed class DungeonServerAlert : MonoBehaviour
{
    /// <summary>경보 소리 배열 길이(DungeonSiegeAlert 값 0~12 — 가장 큰 값 ServerRepaired 12 + 1. 6·9·10은 비운 값이라 그 칸은 쓰지 않는다).</summary>
    public const int AlertKinds = 13;
    public static readonly Vector2 BannerPosition = new Vector2(0f, -114f);
    public static readonly Vector2 BannerSize = new Vector2(460f, 44f);
    private const int QueueSize = 8;

    [Header("Parts")]
    [Tooltip("부품 루트 CanvasGroup(ignoreParentGroups — 띠 페이드와 독립, 알파 1)")]
    [SerializeField] private CanvasGroup group;
    [SerializeField] private RectTransform banner;
    [SerializeField] private CanvasGroup bannerGroup;
    [SerializeField] private DungeonStatusPlateGraphic plate;
    [Tooltip("빛줄(TrainingBeam + TrainingBoardGlow)")]
    [SerializeField] private Image sweep;
    [SerializeField] private DungeonTerminalGaugeGraphic icon;
    [SerializeField] private TMP_Text label;

    [Header("Text (정적 글꼴 — 영문 대문자·숫자, 공백은 여백 태그)")]
    [SerializeField] private string siegeArmedLabel = "DEFEND THE SERVER";
    [SerializeField] private string raidIncomingLabel = "RAID INCOMING";
    [SerializeField] private string raidStartedLabel = "SERVER UNDER ATTACK";
    [SerializeField] private string shieldDownLabel = "SHIELD DOWN";
    [SerializeField] private string criticalLabel = "SERVER CRITICAL";
    [SerializeField] private string repelledLabel = "RAID REPELLED";
    [Tooltip("SectorSecured: 모든 전투 구역 제압(습격 끝 — 서버가 출구 문으로 변한다). 21pt 띠 글자 폭 약 284px(띠 안쪽 380px 안)")]
    [SerializeField] private string sectorSecuredLabel = "ALL SECTORS SECURED";
    [SerializeField] private string destroyedLabel = "SERVER DESTROYED";
    [Tooltip("3차: 원격 콘솔로 서버 방어막을 즉시 재생성(파랑)")]
    [SerializeField] private string shieldRestoredLabel = "SHIELD RESTORED";
    [Tooltip("3차: 원격 콘솔로 서버 본체를 회복(녹색)")]
    [SerializeField] private string serverRepairedLabel = "SERVER REPAIRED";

    [Header("Colors")]
    [SerializeField] private Color dangerColor = new Color32(255, 90, 60, 255);
    [SerializeField] private Color objectiveColor = new Color32(255, 176, 33, 255);
    [SerializeField] private Color successColor = new Color32(51, 242, 89, 255);
    [SerializeField] private Color shieldColor = new Color32(63, 169, 255, 255);

    [Header("Sound (기존 효과음 재사용 — 인덱스 = DungeonSiegeAlert, 비면 무음)")]
    [SerializeField] private FeedbackDataSO[] sounds = new FeedbackDataSO[AlertKinds];

    [Header("시간표(실제 시간, 초)")]
    [SerializeField, Min(.01f)] private float openTime = .18f;
    [Tooltip("경보 하나의 전체 길이(사라짐 포함)")]
    [SerializeField, Min(.3f)] private float duration = 2.2f;
    [SerializeField, Min(.01f)] private float fadeTime = .35f;
    [Tooltip("기다리는 경보가 있을 때 지금 경보를 보이는 최소 시간")]
    [SerializeField, Min(.1f)] private float minShow = .9f;
    [Tooltip("위급 경보가 위급이 아닌 경보를 밀어내기 전 최소 시간")]
    [SerializeField, Min(0f)] private float preemptAfter = .3f;
    [Tooltip("같은 경보가 막 보이기 시작했을 때 다시 오면 버리는 시간")]
    [SerializeField, Min(0f)] private float repeatGuard = .4f;
    [SerializeField, Min(.01f)] private float sweepTime = .45f;
    [Tooltip("위급 경보 글자 깜박임 주기")]
    [SerializeField, Min(.1f)] private float blinkPeriod = .45f;
    [Tooltip("보임·숨김 전환 시간")]
    [SerializeField, Min(.01f)] private float visibilityFade = .08f;

    private IDungeonServerSource source;
    private bool initialized, playing;
    private float time, visibility, shift;
    private DungeonSiegeAlert current;
    private Color tone = Color.white;
    private bool blinking;
    private Vector2 bannerBase;
    private readonly int[] queue = new int[QueueSize];
    private int queueHead, queueCount;
    private readonly StringBuilder builder = new StringBuilder(64);

    // ===== 검증이 읽는 값 =====
    public IDungeonServerSource Source => source;
    public bool IsPlaying => playing;
    public DungeonSiegeAlert Current => current;
    public float PlayTime => time;
    public float Duration => duration;
    public float MinShow => minShow;
    public int QueueCount => queueCount;
    public float Visibility => visibility;
    public float BannerAlpha => bannerGroup != null ? bannerGroup.alpha : 0f;
    public Color Tone => tone;
    /// <summary>보이기 시작한 경보 수와 소리를 낸(낼 차례가 된) 수.</summary>
    public int Shown { get; private set; }
    public int Sounds { get; private set; }
    public RectTransform Banner => banner;
    public CanvasGroup Group => group;
    public CanvasGroup BannerGroup => bannerGroup;
    public DungeonStatusPlateGraphic Plate => plate;
    public Image Sweep => sweep;
    public DungeonTerminalGaugeGraphic Icon => icon;
    public TMP_Text Label => label;
    public Vector2 BannerBasePosition => bannerBase;
    public FeedbackDataSO SoundFor(DungeonSiegeAlert alert) => sounds != null && (int)alert >= 0 && (int)alert < sounds.Length ? sounds[(int)alert] : null;

    /// <summary>경보 종류의 고정 글자(비운 값이면 빈 글자). 생성 도구 글자 검사가 쓴다.</summary>
    public string LabelFor(DungeonSiegeAlert alert)
    {
        switch (alert)
        {
            case DungeonSiegeAlert.SiegeArmed: return siegeArmedLabel;
            case DungeonSiegeAlert.RaidIncoming: return raidIncomingLabel;
            case DungeonSiegeAlert.RaidStarted: return raidStartedLabel;
            case DungeonSiegeAlert.ShieldDown: return shieldDownLabel;
            case DungeonSiegeAlert.ServerCritical: return criticalLabel;
            case DungeonSiegeAlert.RaidRepelled: return repelledLabel;
            case DungeonSiegeAlert.SectorSecured: return sectorSecuredLabel;
            case DungeonSiegeAlert.ServerDestroyed: return destroyedLabel;
            case DungeonSiegeAlert.ShieldRestored: return shieldRestoredLabel;
            case DungeonSiegeAlert.ServerRepaired: return serverRepairedLabel;
            default: return "";
        }
    }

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
        if (banner != null) bannerBase = banner.anchoredPosition;
        Draw();
    }

    private void OnDestroy() => Unbind();

    /// <summary>서버 원본을 연결한다(같은 원본이면 그대로). 경보는 연결 뒤에 온 것부터 보인다.</summary>
    public void Bind(IDungeonServerSource server)
    {
        EnsureInit();
        if (ReferenceEquals(source, server)) return;
        Unbind();
        source = server;
        if (source != null) source.Alert += Enqueue;
    }

    /// <summary>연결을 끊고 바로 끈다.</summary>
    public void Unbind()
    {
        if (source != null) source.Alert -= Enqueue;
        source = null;
        if (initialized) Clear();
    }

    /// <summary>대기열을 비우고 바로 끈다(새 던전·재도전·연결 해제).</summary>
    public void Clear()
    {
        EnsureInit();
        queueHead = queueCount = 0;
        playing = false;
        time = 0f;
        visibility = 0f;
        Draw();
    }

    /// <summary>경보를 대기열에 넣는다(원본 Alert 이벤트 — 검증은 직접 부른다). 글자가 없는 값(비운 값)은 버린다. 할당 없음.</summary>
    public void Enqueue(DungeonSiegeAlert alert)
    {
        EnsureInit();
        if ((int)alert < 0 || (int)alert >= AlertKinds || string.IsNullOrEmpty(LabelFor(alert))) return;
        if (playing && current == alert && time < repeatGuard) return;
        for (int i = 0; i < queueCount; i++)
            if (queue[(queueHead + i) % QueueSize] == (int)alert) return;
        if (Critical(alert))
        {
            // 위급 경보는 맨 앞에 선다(가득 차면 맨 뒤를 버린다).
            if (queueCount >= QueueSize) queueCount--;
            queueHead = (queueHead + QueueSize - 1) % QueueSize;
            queue[queueHead] = (int)alert;
            queueCount++;
            return;
        }
        if (queueCount >= QueueSize) return;
        queue[(queueHead + queueCount) % QueueSize] = (int)alert;
        queueCount++;
    }

    private static bool Critical(DungeonSiegeAlert alert) => alert == DungeonSiegeAlert.ServerCritical || alert == DungeonSiegeAlert.ServerDestroyed;

    /// <summary>
    /// 실제 시간 dt만큼 진행한다. show = 던전 HUD를 보여도 되는지, paused = 시간표를 멈출지(컷씬·HUD 숨김·일시정지·현장 단말기 — 다시 풀리면 이어서),
    /// shiftX = 띠의 보스 바 쪽 가로 이동(px). 할당하지 않는다.
    /// </summary>
    public void Advance(float deltaTime, bool show, bool paused, float shiftX)
    {
        EnsureInit();
        deltaTime = Mathf.Max(0f, deltaTime);
        shift = shiftX;
        if (!paused)
        {
            if (playing)
            {
                time += deltaTime;
                bool waiting = queueCount > 0;
                bool preempt = waiting && Critical((DungeonSiegeAlert)queue[queueHead]) && !Critical(current) && time >= preemptAfter;
                if (preempt || time >= duration || (waiting && time >= minShow)) Next();
            }
            else if (queueCount > 0) Next();
        }
        visibility = Mathf.MoveTowards(visibility, show && playing ? 1f : 0f, deltaTime / visibilityFade);
        Draw();
    }

    // 대기열 앞 경보를 처음부터 보인다(없으면 끈다). 글자·판·아이콘·소리는 여기서만 바꾼다.
    private void Next()
    {
        if (queueCount <= 0)
        {
            playing = false;
            time = 0f;
            return;
        }
        current = (DungeonSiegeAlert)queue[queueHead];
        queueHead = (queueHead + 1) % QueueSize;
        queueCount--;
        playing = true;
        time = 0f;
        Shown++;
        Begin(current);
        Sounds++;
        var sound = SoundFor(current);
        if (sound != null && FeedbackPlayer.Instance != null) FeedbackPlayer.Instance.Play(sound, transform);
    }

    private void Begin(DungeonSiegeAlert alert)
    {
        var tonePlate = DungeonStatusPlateGraphic.Tone.Hostile;
        var part = DungeonTerminalGaugeGraphic.Part.IconThreat;
        tone = dangerColor;
        blinking = false;
        switch (alert)
        {
            case DungeonSiegeAlert.SiegeArmed:
                tonePlate = DungeonStatusPlateGraphic.Tone.Exit; tone = objectiveColor; part = DungeonTerminalGaugeGraphic.Part.IconServer;
                break;
            case DungeonSiegeAlert.RaidIncoming:
                blinking = true;
                break;
            case DungeonSiegeAlert.ShieldDown:
                part = DungeonTerminalGaugeGraphic.Part.IconShield;
                break;
            case DungeonSiegeAlert.ServerCritical:
                blinking = true;
                break;
            case DungeonSiegeAlert.RaidRepelled:
            case DungeonSiegeAlert.SectorSecured:
            case DungeonSiegeAlert.ServerRepaired:
                tonePlate = DungeonStatusPlateGraphic.Tone.Threat; tone = successColor; part = DungeonTerminalGaugeGraphic.Part.IconServer;
                break;
            case DungeonSiegeAlert.ShieldRestored:
                tonePlate = DungeonStatusPlateGraphic.Tone.Clear; tone = shieldColor; part = DungeonTerminalGaugeGraphic.Part.IconShield;
                break;
        }
        if (plate != null)
        {
            plate.Accent = (Color32)tone;
            plate.RiseGlyph = false;
            plate.CurrentTone = tonePlate;
        }
        if (icon != null)
        {
            icon.DrawPart = part;
            icon.SetIconColor((Color32)tone);
        }
        if (label != null)
        {
            builder.Clear();
            builder.AppendStatic(LabelFor(alert));
            label.SetText(builder);
        }
    }

    private void Draw()
    {
        float t = time;
        float envelope = playing ? TrainingBoardMotion.Seg(t, 0f, .06f) * (1f - TrainingBoardMotion.Seg(t, duration - fadeTime, duration)) : 0f;
        float a = envelope * visibility;
        if (bannerGroup != null && !Mathf.Approximately(bannerGroup.alpha, a)) bannerGroup.alpha = a;
        if (banner != null)
        {
            // 세로로는 늘이지 않는다(띠 규칙) — 가로로 열림만.
            float sx = playing ? Mathf.Lerp(.55f, 1f, TrainingBoardMotion.OutBack(TrainingBoardMotion.Seg(t, 0f, openTime))) : 1f;
            var scale = new Vector3(sx, 1f, 1f);
            if (banner.localScale != scale) banner.localScale = scale;
            var position = bannerBase + new Vector2(shift, 0f);
            if (banner.anchoredPosition != position) banner.anchoredPosition = position;
        }
        float flash = playing ? TrainingBoardMotion.Seg(t, 0f, .04f) * (1f - TrainingBoardMotion.Seg(t, .06f, sweepTime)) : 0f;
        if (sweep != null)
        {
            Color s = tone;
            s.a = .9f * flash;
            if (sweep.color != s) sweep.color = s;
        }
        if (label != null)
        {
            Color c = Color.Lerp(tone, Color.white, .55f * flash);
            if (label.color != c) label.color = c;
            float blink = playing && blinking ? .4f + .6f * (.5f + .5f * Mathf.Cos(t * Mathf.PI * 2f / blinkPeriod)) : 1f;
            label.canvasRenderer.SetAlpha(blink);
        }
    }
}
