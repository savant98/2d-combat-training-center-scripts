using System;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.Serialization;
using UnityEngine.UI;

/// <summary>
/// 연구소 현장 단말기 CCTV 화면(2026-11-30, optical-lab DESIGN §6-3). 현장 단말기 MapPanel 안 부품(CctvView)이고, 지도 판 자리(머리줄 아래 — 지도·범례 위)를 덮는다.
/// - 연결·전환은 <see cref="DungeonFieldTerminal"/>이 한다: 원본이 IDungeonServerSource이면 <see cref="Bind"/>, CCTV 상태에 들어가면 <see cref="Show"/>(그 전에 단말기가
///   <see cref="RequestFrame"/> — 게임이 멈춘 동안이라 영상은 그 순간 장면), 나오면 <see cref="Hide"/>, 열려 있는 동안 <see cref="Advance"/>(실제 시간).
/// - 영상: RawImage(원본 CctvTexture)를 화면 자리 전체에 꽉 채운다. 4차(2026-12-02, 사용자 'CCTV 화면이 잘리는 것(검은 화면) 방지'): 요청할 때 화면 자리 비율을 넘겨
///   (<see cref="RequestFrame"/> → IDungeonServerSource.RequestCctvFrame(aspect)) 원본이 그 비율의 RenderTexture에 홀 전체와 배경을 빈틈없이 그리므로 늘어나지 않고
///   검은 여백도 없다(3차까지는 960×540 영상을 비율 맞춰 넣어 남는 자리가 검게 보였다). 자리 크기가 바뀌면(창 크기) 다시 요청한다. 영상이 없으면 'NO SIGNAL' + 짙은 잡음.
/// - 감시 화면 질감: 주사선·가장자리 어둡게·모서리 꺾쇠·가운데 십자(DungeonTerminalGaugeGraphic CctvScreen — 크기가 바뀔 때만 Mesh), 잡음(실행 중 만든 64×64 회색 잡음 텍스처를
///   RawImage uvRect로 0.06초마다 옮김), 위에서 아래로 흐르는 옅은 간섭 띠(TrainingBeam + TrainingBoardGlow, 자리만), 'CAM-01 SERVER HALL'(왼쪽 위)·REC + 빨간 점(1초 깜박임 —
///   오른쪽 위)·시각 'yyyy-MM-dd HH:mm:ss'(오른쪽 아래 — 화면을 연 순간의 벽시계 + 열린 뒤 흐른 실제 시간).
/// - 오버레이: 습격 적 표시 상자(Raiders[i].local을 CctvLocalRect로 정규화한 영상 자리 — 빨강 꺾쇠·체력 막대·공중 = 위 삼각형, DungeonTerminalGaugeGraphic CctvTargets)와
///   상자 위 종류 이름(앞 <see cref="MaxLabels"/>개 — Prefab 이름의 영문·숫자를 대문자로), 왼쪽 아래 서버 판(SHIELD·CORE 막대와 값, 습격 상태 줄 'NEXT RAID m:ss'·
///   'RAID INCOMING m:ss'·'RAID xN'·'SECURED'·'RAID IN n ROOMS', 구역 제압 'SECTORS n/m' — 연구소 2차: 1차 'SAMPLE n/m' 자리). 값은 <see cref="Refresh"/>(보일 때·원본 ServerChanged 뒤)에서만 다시 쓴다.
/// - 연구소 3차(2026-12-01, DESIGN_V3 §6 — 사용자 3차 지적 6 '버튼 위치 찾기가 힘들어'): 전환 버튼은 지도 머리줄 칩에서 정보 판 아래 재시작·포기 줄로 옮겼다
///   (단말기 cctvButton* — 같은 ActionButton 모양, 포인터는 DungeonFieldTerminalPointer Role.Cctv). 이 부품은 화면만 그린다.
/// - 레이 판정 없음(영상·글자·Mesh 모두 끔). 게임 상태를 바꾸지 않고 DungeonManager를 참조하지 않는다.
/// - 할당 0(보이는 동안): 매 프레임은 uvRect·자리·알파만, 시각 글자는 초가 바뀔 때 StringBuilder → TMP SetText(숫자 직접 기록).
/// Prefab 부품은 tools/Unity/DungeonFieldTerminalSetup.cs가 만든다.
/// </summary>
[DisallowMultipleComponent]
public sealed class DungeonCctvView : MonoBehaviour
{
    /// <summary>종류 이름을 붙이는 표시 상자 수(상자는 DungeonTerminalGaugeGraphic.MaxTargets까지).</summary>
    public const int MaxLabels = 12;
    private const int NoiseSize = 64;

    [Header("화면(CCTV 상태에서만 켬)")]
    [SerializeField] private GameObject screenRoot;
    [Tooltip("영상을 맞출 자리(화면 전체 — 이 사각형 안 16:9)")]
    [SerializeField] private RectTransform frame;
    [SerializeField] private RawImage video;
    [SerializeField] private RawImage noise;
    [SerializeField] private DungeonTerminalGaugeGraphic screenFx;
    [SerializeField] private DungeonTerminalGaugeGraphic targets;
    [SerializeField] private TMP_Text[] targetLabels = new TMP_Text[0];
    [SerializeField] private RectTransform scanBand;
    [SerializeField] private Image scanBandImage;
    [SerializeField] private TMP_Text camLabel;
    [SerializeField] private DungeonTerminalGaugeGraphic recDot;
    [SerializeField] private TMP_Text recLabel;
    [SerializeField] private TMP_Text clockLabel;
    [SerializeField] private TMP_Text noSignalLabel;

    [Header("오버레이 서버 판")]
    [SerializeField] private TMP_Text shieldLabel;
    [SerializeField] private DungeonTerminalGaugeGraphic shieldBar;
    [SerializeField] private TMP_Text shieldValue;
    [SerializeField] private TMP_Text coreLabel;
    [SerializeField] private DungeonTerminalGaugeGraphic coreBar;
    [SerializeField] private TMP_Text coreValue;
    [SerializeField] private TMP_Text raidText;
    [Tooltip("연구소 2차: 구역 제압 'SECTORS n/m'(1차 샘플 글자 자리)")]
    [FormerlySerializedAs("sampleText"), SerializeField] private TMP_Text sectorText;

    [Header("Text (정적 글꼴 — 영문 대문자·숫자·한글은 DungeonUiText.Glyphs 안)")]
    [SerializeField] private string cameraName = "CAM-01 SERVER HALL";
    [SerializeField] private string recCaption = "REC";
    [SerializeField] private string noSignalCaption = "NO SIGNAL";
    [SerializeField] private string shieldCaption = "SHIELD";
    [SerializeField] private string coreCaption = "CORE";
    [SerializeField] private string roomsPrefix = "RAID IN";
    [SerializeField] private string roomsSuffix = "ROOMS";
    [SerializeField] private string roomSuffix = "ROOM";
    [SerializeField] private string standbyLabel = "STANDBY";
    [SerializeField] private string nextRaidLabel = "NEXT RAID";
    [SerializeField] private string incomingLabel = "RAID INCOMING";
    [SerializeField] private string raidLabel = "RAID";
    [SerializeField] private string securedLabel = "SECURED";
    [SerializeField] private string sectorCaption = "SECTORS";

    [Header("Look")]
    [Tooltip("영상 색(감시 화면 — 살짝 차가운 색)")]
    [SerializeField] private Color videoTint = new Color(.84f, .97f, 1f, 1f);
    [SerializeField, Range(0f, 1f)] private float noiseAlpha = .1f;
    [SerializeField, Range(0f, 1f)] private float noSignalNoiseAlpha = .55f;
    [Tooltip("잡음 한 칸이 화면에서 차지하는 px")]
    [SerializeField, Min(1f)] private float noisePixel = 2f;
    [Tooltip("표시 상자 반폭 = 방 1칸 px × 이 값(최소·최대 px로 자른다)")]
    [SerializeField, Min(.1f)] private float targetCells = .95f;
    [SerializeField, Min(2f)] private float targetMin = 9f;
    [SerializeField, Min(2f)] private float targetMax = 30f;
    [SerializeField] private Color shieldColor = new Color32(63, 169, 255, 255);
    [SerializeField] private Color coreColor = new Color32(102, 246, 255, 255);
    [SerializeField] private Color coreWarnColor = new Color32(255, 176, 33, 255);
    [SerializeField] private Color dangerColor = new Color32(255, 90, 60, 255);
    [SerializeField] private Color securedColor = new Color32(51, 242, 89, 255);
    [SerializeField] private Color calmColor = new Color32(211, 235, 242, 255);
    [SerializeField] private Color dimColor = new Color32(126, 167, 181, 255);
    [SerializeField, Range(0f, 1f)] private float coreWarnAt = .5f;
    [SerializeField, Range(0f, 1f)] private float coreDangerAt = .25f;
    [SerializeField, Range(4, 40)] private int barCells = 16;

    [Header("Motion (실제 시간, 초)")]
    [SerializeField, Min(.01f)] private float noiseStep = .06f;
    [SerializeField, Min(.1f)] private float scanPeriod = 3.2f;
    [SerializeField, Min(.1f)] private float recPeriod = 1f;

    private IDungeonServerSource source;
    private bool initialized, dirty = true, shown;
    private float clock, noiseClock;
    private Texture2D noiseTexture;
    private uint noiseSeed = 2463534242u;
    private Vector2 lastFrameSize = new Vector2(-1f, -1f);
    private Rect videoRect;
    private float requestedAspect;
    private double wallBase;
    private int wallDay, wallMonth, wallYear, shownWallSecond = -1;
    private readonly StringBuilder builder = new StringBuilder(64);

    // ===== 검증이 읽는 값 =====
    public IDungeonServerSource Source => source;
    public bool IsShown => shown;
    public int FrameRequests { get; private set; }
    public int RefreshCount { get; private set; }
    public bool HasSignal => video != null && video.enabled && video.texture != null;
    /// <summary>영상이 놓인 사각형(화면 자리 기준 — 4차: 화면 자리 전체).</summary>
    public Rect VideoRect => videoRect;
    /// <summary>4차: 마지막으로 원본에 요청한 영상 비율(가로/세로 — 화면 자리 비율, 아직 없으면 0).</summary>
    public float RequestedAspect => requestedAspect;
    /// <summary>4차: 지금 화면 자리 비율(가로/세로). 자리가 아직 없으면 16:9.</summary>
    public float AreaAspect
    {
        get
        {
            var size = frame != null ? frame.rect.size : Vector2.zero;
            return size.x > 1f && size.y > 1f ? size.x / size.y : 16f / 9f;
        }
    }
    public int TargetCount => targets != null ? targets.TargetCount : 0;
    public int LabelCount
    {
        get
        {
            int n = 0;
            if (targetLabels != null) foreach (var l in targetLabels) if (l != null && l.enabled) n++;
            return n;
        }
    }
    public GameObject ScreenRoot => screenRoot;
    public RectTransform Frame => frame;
    public RawImage Video => video;
    public RawImage Noise => noise;
    public DungeonTerminalGaugeGraphic ScreenFx => screenFx;
    public DungeonTerminalGaugeGraphic Targets => targets;
    public TMP_Text[] TargetLabels => targetLabels;
    public RectTransform ScanBand => scanBand;
    public TMP_Text CamLabel => camLabel;
    public DungeonTerminalGaugeGraphic RecDot => recDot;
    public TMP_Text RecLabel => recLabel;
    public TMP_Text ClockLabel => clockLabel;
    public TMP_Text NoSignalLabel => noSignalLabel;
    public TMP_Text ShieldValue => shieldValue;
    public TMP_Text CoreValue => coreValue;
    public TMP_Text RaidText => raidText;
    public TMP_Text SectorText => sectorText;
    public DungeonTerminalGaugeGraphic ShieldBar => shieldBar;
    public DungeonTerminalGaugeGraphic CoreBar => coreBar;
    public string CameraName => cameraName;
    public Texture2D NoiseTexture => noiseTexture;
    /// <summary>지금 화면 시각(하루 안 초 — 연 순간의 벽시계 + 흐른 실제 시간, 검증용).</summary>
    public double WallClock => wallBase + clock;

    private void Awake() => EnsureInit();

    /// <summary>부품을 초기 상태(화면 꺼짐)로 둔다. 단말기가 먼저 불러도 된다.</summary>
    public void EnsureInit()
    {
        if (initialized) return;
        initialized = true;
        if (camLabel != null) camLabel.text = DungeonUiText.Static(cameraName);
        if (recLabel != null) recLabel.text = DungeonUiText.Static(recCaption);
        if (noSignalLabel != null) noSignalLabel.text = DungeonUiText.Static(noSignalCaption);
        if (shieldLabel != null) shieldLabel.text = DungeonUiText.Static(shieldCaption);
        if (coreLabel != null) coreLabel.text = DungeonUiText.Static(coreCaption);
        if (recDot != null) recDot.SetIconColor((Color32)dangerColor);
        if (screenRoot != null && screenRoot.activeSelf) screenRoot.SetActive(false);
        shown = false;
    }

    // 잡음 텍스처는 처음 보일 때 한 번 만든다(그때는 화면이 켜져 있어 OnDestroy가 반드시 지운다 — 한 번도 열지 않은 단말기는 만들지 않는다).
    private void EnsureNoise()
    {
        if (noise == null || noiseTexture != null) return;
        noiseTexture = BuildNoise();
        noise.texture = noiseTexture;
    }

    private void OnDestroy()
    {
        Unbind();
        if (noiseTexture != null)
        {
            if (Application.isPlaying) Destroy(noiseTexture);
            else DestroyImmediate(noiseTexture);
            noiseTexture = null;
        }
    }

    // 64×64 회색 잡음(한 번만 — 점 필터·반복). 실행 중 만든 텍스처라 에셋을 더하지 않는다.
    private Texture2D BuildNoise()
    {
        var tex = new Texture2D(NoiseSize, NoiseSize, TextureFormat.RGBA32, false) { name = "DungeonCctvNoise", hideFlags = HideFlags.DontSave, filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Repeat };
        var pixels = new Color32[NoiseSize * NoiseSize];
        uint s = 0x9E3779B9u;
        for (int i = 0; i < pixels.Length; i++)
        {
            s ^= s << 13; s ^= s >> 17; s ^= s << 5;
            byte v = (byte)(s & 0xFF);
            pixels[i] = new Color32(v, v, v, 255);
        }
        tex.SetPixels32(pixels);
        tex.Apply(false, false);
        return tex;
    }

    /// <summary>서버 원본을 연결한다(같은 원본이면 그대로).</summary>
    public void Bind(IDungeonServerSource server)
    {
        EnsureInit();
        if (ReferenceEquals(source, server)) return;
        Unbind();
        source = server;
        if (source != null) source.ServerChanged += OnServerChanged;
        dirty = true;
    }

    public void Unbind()
    {
        if (source != null) source.ServerChanged -= OnServerChanged;
        source = null;
        dirty = true;
    }

    private void OnServerChanged() => dirty = true;

    /// <summary>
    /// 원본 RequestCctvFrame을 한 번 부른다(단말기를 열 때·CCTV로 바꿀 때 — 단말기가 부른다. 화면 자리 크기가 바뀌면 이 부품이 다시 부른다). 그렸으면 true.
    /// 4차: 화면 자리 비율(<see cref="AreaAspect"/>)을 넘겨 그 비율로 그리게 한다(꽉 채워도 늘어나지 않게).
    /// </summary>
    public bool RequestFrame()
    {
        FrameRequests++;
        dirty = true;
        if (!SourceAlive() || !source.HasServer) return false;
        requestedAspect = AreaAspect;
        try { return source.RequestCctvFrame(requestedAspect); }
        catch (Exception e) { Debug.LogException(e, this); return false; }
    }

    /// <summary>화면을 켜고 값을 다시 읽는다(CCTV 상태에 들어갈 때). 벽시계는 이 순간을 기준으로 실제 시간만큼 흐른다.</summary>
    public void Show()
    {
        EnsureInit();
        EnsureNoise();
        if (screenRoot != null && !screenRoot.activeSelf) screenRoot.SetActive(true);
        shown = true;
        clock = noiseClock = 0f;
        var now = DateTime.Now;
        wallYear = now.Year;
        wallMonth = now.Month;
        wallDay = now.Day;
        wallBase = now.TimeOfDay.TotalSeconds;
        shownWallSecond = -1;
        lastFrameSize = new Vector2(-1f, -1f);
        dirty = true;
        Refresh();
        Advance(0f);
    }

    /// <summary>화면을 끈다(CCTV 상태에서 나올 때·단말기를 닫을 때). allowDeactivate가 거짓이면(비활성·파괴 중) 활성 상태는 그대로 둔다.</summary>
    public void Hide(bool allowDeactivate = true)
    {
        shown = false;
        if (allowDeactivate && screenRoot != null && screenRoot.activeSelf && gameObject.activeInHierarchy) screenRoot.SetActive(false);
    }

    /// <summary>원본 값을 읽어 영상·표시 상자·서버 판 글자를 다시 쓴다(보일 때·원본이 바뀐 뒤 — 매 프레임 아님).</summary>
    public void Refresh()
    {
        EnsureInit();
        dirty = false;
        RefreshCount++;
        bool alive = SourceAlive() && source.HasServer;
        var texture = alive ? source.CctvTexture : null;
        bool signal = texture != null;
        if (video != null)
        {
            if (video.texture != texture) video.texture = texture;
            if (video.enabled != signal) video.enabled = signal;
            if (video.color != videoTint) video.color = videoTint;
        }
        if (noSignalLabel != null && noSignalLabel.enabled == signal) noSignalLabel.enabled = !signal;
        if (noise != null)
        {
            var c = new Color(1f, 1f, 1f, signal ? noiseAlpha : noSignalNoiseAlpha);
            if (noise.color != c) noise.color = c;
        }
        Layout();
        WriteTargets(alive, signal);
        WriteOverlay(alive);
    }

    // 영상 자리: 화면 자리(frame) 전체(4차 — 원본이 이 자리 비율로 그리므로 꽉 채워도 늘어나지 않는다, 검은 여백 없음).
    private void Layout()
    {
        if (frame == null || video == null) return;
        var area = frame.rect;
        lastFrameSize = area.size;
        var rt = video.rectTransform;
        var size = new Vector2(Mathf.Max(1f, area.width), Mathf.Max(1f, area.height));
        if (rt.sizeDelta != size) rt.sizeDelta = size;
        if (rt.anchoredPosition != Vector2.zero) rt.anchoredPosition = Vector2.zero;
        videoRect = new Rect(area.center - size * .5f, size);
        if (noise != null)
        {
            var nrt = noise.rectTransform;
            if (nrt.sizeDelta != size && nrt.anchorMin == nrt.anchorMax) nrt.sizeDelta = size;
        }
        if (screenFx != null) screenFx.SetVerticesDirty();
    }

    // 습격 적 표시 상자(영상 사각형 기준 — Raiders[i].local을 CctvLocalRect로 정규화)와 종류 이름.
    private void WriteTargets(bool alive, bool signal)
    {
        if (targets == null) return;
        targets.TargetsClear();
        int labelUsed = 0;
        if (alive && signal)
        {
            var local = source.CctvLocalRect;
            var raiders = source.Raiders;
            var r = targets.rectTransform.rect;
            if (raiders != null && local.width > .01f && local.height > .01f && r.width > 1f && r.height > 1f)
            {
                float cell = r.width / local.width;
                float half = Mathf.Clamp(cell * targetCells, targetMin, targetMax);
                for (int i = 0; i < raiders.Count && targets.TargetCount < DungeonTerminalGaugeGraphic.MaxTargets; i++)
                {
                    var info = raiders[i];
                    var n = new Vector2((info.local.x - local.xMin) / local.width, (info.local.y - local.yMin) / local.height);
                    if (n.x < -.05f || n.x > 1.05f || n.y < -.05f || n.y > 1.05f) continue;
                    var p = new Vector2(r.xMin + n.x * r.width, r.yMin + n.y * r.height);
                    targets.TargetAdd(p, half, info.health01, info.flying);
                    if (targetLabels != null && labelUsed < targetLabels.Length && targetLabels[labelUsed] != null)
                    {
                        var label = targetLabels[labelUsed++];
                        builder.Clear();
                        AppendKind(builder, info.kind);
                        label.SetText(builder);
                        // 글자는 표시 상자 위 왼쪽(부모 = 표시 상자 층, anchor 가운데 — 부모 사각형 가운데 기준)
                        var at = new Vector2(p.x - half, p.y + half + 3f) - r.center;
                        var lrt = label.rectTransform;
                        if (lrt.anchoredPosition != at) lrt.anchoredPosition = at;
                        if (!label.enabled) label.enabled = true;
                    }
                }
            }
        }
        if (targetLabels != null)
            for (int i = labelUsed; i < targetLabels.Length; i++)
                if (targetLabels[i] != null && targetLabels[i].enabled) targetLabels[i].enabled = false;
        targets.TargetsCommit();
    }

    // 종류 이름: 영문·숫자만 대문자로(괄호·공백 등은 끊음, 최대 12자 — 'Roller(Clone)' → 'ROLLER'). 비면 'HOSTILE'.
    private static void AppendKind(StringBuilder b, string kind)
    {
        int start = b.Length;
        if (!string.IsNullOrEmpty(kind))
            for (int i = 0; i < kind.Length && b.Length - start < 12; i++)
            {
                char c = kind[i];
                if (c >= 'a' && c <= 'z') b.Append((char)(c - 32));
                else if ((c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9')) b.Append(c);
                else if (b.Length > start) break;
            }
        if (b.Length == start) b.Append("HOSTILE");
    }

    // 왼쪽 아래 서버 판(막대·값·습격 상태·구역 제압).
    private void WriteOverlay(bool alive)
    {
        float shield = alive ? Mathf.Max(0f, source.ShieldCurrent) : 0f, shieldMax = alive ? Mathf.Max(0f, source.ShieldMax) : 0f;
        float health = alive ? Mathf.Max(0f, source.HealthCurrent) : 0f, healthMax = alive ? Mathf.Max(0f, source.HealthMax) : 0f;
        float ratio = healthMax > 0f ? health / healthMax : 0f;
        Color coreTone = ratio <= coreDangerAt ? dangerColor : ratio <= coreWarnAt ? coreWarnColor : coreColor;
        if (shieldBar != null) shieldBar.SetCells(barCells, Lit(shield, shieldMax), barCells, (Color32)shieldColor, -1, default, -1, default);
        if (coreBar != null) coreBar.SetCells(barCells, Lit(health, healthMax), barCells, (Color32)coreTone, -1, default, -1, default);
        SetNumber(shieldValue, Mathf.CeilToInt(shield - .0001f));
        SetNumber(coreValue, Mathf.CeilToInt(health - .0001f));
        if (coreValue != null)
        {
            Color c = ratio <= coreWarnAt ? coreTone : calmColor;
            if (coreValue.color != c) coreValue.color = c;
        }
        if (raidText != null)
        {
            builder.Clear();
            Color color = dimColor;
            var phase = alive ? source.SiegePhase : DungeonSiegePhase.Dormant;
            switch (phase)
            {
                case DungeonSiegePhase.Dormant:
                    int rooms = alive ? Mathf.Max(0, source.RoomsUntilSiege) : 0;
                    if (rooms > 0) builder.AppendStatic(roomsPrefix).Append(DungeonUiText.SpaceTag).AppendNumber(rooms).Append(DungeonUiText.SpaceTag).AppendStatic(rooms == 1 ? roomSuffix : roomsSuffix);
                    else builder.AppendStatic(standbyLabel);
                    break;
                case DungeonSiegePhase.Calm:
                    builder.AppendStatic(nextRaidLabel).Append(DungeonUiText.SpaceTag).AppendCountdown(source.PhaseTimeRemaining);
                    color = calmColor;
                    break;
                case DungeonSiegePhase.Warning:
                    builder.AppendStatic(incomingLabel).Append(DungeonUiText.SpaceTag).AppendCountdown(source.PhaseTimeRemaining);
                    color = dangerColor;
                    break;
                case DungeonSiegePhase.Raid:
                    var raiders = source.Raiders;
                    builder.AppendStatic(raidLabel).Append(DungeonUiText.SpaceTag).Append('x').AppendNumber(raiders != null ? raiders.Count : 0);
                    color = dangerColor;
                    break;
                default:
                    builder.AppendStatic(securedLabel);
                    color = securedColor;
                    break;
            }
            raidText.SetText(builder);
            if (raidText.color != color) raidText.color = color;
        }
        if (sectorText != null)
        {
            int total = alive ? Mathf.Max(0, source.RoomsTotal) : 0;
            int cleared = alive ? Mathf.Clamp(source.RoomsCleared, 0, total) : 0;
            builder.Clear();
            if (total > 0) builder.AppendStatic(sectorCaption).Append(DungeonUiText.SpaceTag).AppendNumber(cleared).Append('/').AppendNumber(total);
            sectorText.SetText(builder);
            Color c = total > 0 && cleared >= total ? securedColor : coreWarnColor;
            if (sectorText.color != c) sectorText.color = c;
        }
    }

    /// <summary>실제 시간 dt만큼 잡음·간섭 띠·REC 깜박임·시각을 진행한다(단말기가 CCTV 상태에서 부른다). 할당하지 않는다.</summary>
    public void Advance(float deltaTime)
    {
        EnsureInit();
        if (!shown) return;
        deltaTime = Mathf.Max(0f, deltaTime);
        clock += deltaTime;
        if (!dirty && frame != null && frame.rect.size != lastFrameSize)
        {
            // 4차: 화면 자리 크기가 바뀌었다(창 크기) — 비율이 1% 넘게 달라졌으면 그 비율로 다시 그려 받는다(꽉 채움이 늘어나지 않게).
            if (Mathf.Abs(AreaAspect - requestedAspect) > requestedAspect * .01f) RequestFrame();
            else
            {
                Layout();
                WriteTargets(SourceAlive() && source.HasServer, HasSignal);
            }
        }
        if (dirty) Refresh();
        // 잡음: noiseStep마다 uvRect를 임의 자리로(한 칸 = noisePixel px).
        noiseClock += deltaTime;
        if (noise != null && (noiseClock >= noiseStep || deltaTime == 0f))
        {
            noiseClock = 0f;
            var size = videoRect.size;
            float uw = size.x / (NoiseSize * noisePixel), uh = size.y / (NoiseSize * noisePixel);
            var uv = new Rect(NextRandom(), NextRandom(), Mathf.Max(.01f, uw), Mathf.Max(.01f, uh));
            if (noise.uvRect != uv) noise.uvRect = uv;
        }
        // 간섭 띠: 위 → 아래(scanPeriod 주기 — 띠가 영상 사각형 밖으로 나가지 않게 띠 반높이만큼 안쪽)
        if (scanBand != null)
        {
            float k = Mathf.Repeat(clock / scanPeriod, 1f);
            float edge = Mathf.Max(0f, videoRect.height * .5f - scanBand.rect.height * .5f);
            float y = Mathf.Lerp(edge, -edge, k);
            var p = new Vector2(0f, y);
            if (scanBand.anchoredPosition != p) scanBand.anchoredPosition = p;
            if (scanBandImage != null) scanBandImage.canvasRenderer.SetAlpha(HasSignal ? 1f : .4f);
        }
        if (recDot != null) recDot.canvasRenderer.SetAlpha(Mathf.Repeat(clock, recPeriod) < recPeriod * .6f ? 1f : .15f);
        // 시각: 연 순간의 벽시계 + 흐른 실제 시간(초가 바뀔 때만 글자).
        int second = Mathf.FloorToInt((float)(wallBase + clock));
        if (second != shownWallSecond && clockLabel != null)
        {
            shownWallSecond = second;
            int s = second % 86400;
            builder.Clear();
            builder.AppendNumber(wallYear).Append('-').AppendTwoDigits(wallMonth).Append('-').AppendTwoDigits(wallDay)
                   .Append(DungeonUiText.SpaceTag).AppendTwoDigits(s / 3600).Append(':').AppendTwoDigits(s / 60 % 60).Append(':').AppendTwoDigits(s % 60);
            clockLabel.SetText(builder);
        }
    }

    // xorshift 난수(0~1, 할당 없음).
    private float NextRandom()
    {
        noiseSeed ^= noiseSeed << 13;
        noiseSeed ^= noiseSeed >> 17;
        noiseSeed ^= noiseSeed << 5;
        return (noiseSeed & 0xFFFF) / 65536f;
    }

    private int Lit(float value, float max) => max > 0f ? Mathf.Clamp(Mathf.CeilToInt(value / max * barCells - .0001f), 0, barCells) : 0;

    private void SetNumber(TMP_Text text, int value)
    {
        if (text == null) return;
        builder.Clear();
        builder.AppendNumber(Mathf.Max(0, value));
        text.SetText(builder);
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
