using System;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.UI;

/// <summary>
/// 연구소 3차(2026-12-01, optical-lab DESIGN_V3 §3.3·§6) 원격 조종 화면 — 원격 콘솔(또는 서버 홀·일반 방 방어 장치 직접 조종)로 게틀링·레이저포를 다루는 동안 보인다.
/// 계약 <see cref="IDungeonRemoteDefenseSource"/>(DungeonManager)만 읽고 ESC로 EndRemote를 부른다(점프 키 나가기는 세션 — DungeonManager.Remote — 이 직접 읽는다).
/// 서버 판은 같은 원본의 <see cref="IDungeonServerSource"/>를 매 프레임 읽는다.
/// - 생성·연결: <see cref="Spawn"/>(Resources/UI/DungeonRemoteControl → 암전 바로 앞 자리 — DungeonRoomStatus가 원본을 받을 때 한 번 부른다) → <see cref="Bind"/>.
/// - 보임: RemoteActive가 켜지면 0.14초에 걸쳐 켜고 UIManager 입력 층(Gameplay)을 올린다. 세션이 따로 PushGameplayBlock을 하므로 이 층은 ESC가 일시정지 메뉴로
///   새지 않게 막는 용도다. 열린 동안 DungeonHudGate.RemoteViewOpen = true(던전 HUD 숨김 — 서버 경보 띠는 계속 보임). 꺼지면 층을 내리고 0.1초에 끈다(영상은 바로 끔).
/// - 원격 시야: 원격 콘솔이면 RemoteViewTexture(서버 홀 실시간 영상 — 화면과 같은 비율)를 화면 가득(늘여서) RawImage(Feed)로 깐다. Feed는 실행 중 UI Canvas 맨 아래로
///   옮겨 Player 체력 HUD·서버 경보 띠가 그 위에 보이게 한다. 직접 조종(RemoteIsLocal)이면 Feed를 끄고 게임 화면을 그대로 보인다. 원격인데 영상이 아직 없으면 검정 + 'NO SIGNAL'.
/// - 조준점: RemoteAimScreen(화면 픽셀 — 원격이면 영상을 화면 가득 깐 좌표, 직접이면 메인 카메라 화면 좌표)을 Canvas 좌표로 바꿔 매 프레임 자리만 옮긴다
///   (<see cref="DungeonRemoteControlGraphic"/> Reticle — 레이저 충전 호는 값이 바뀔 때만 다시 그린다). 화면 구도(7차 — 서버를 가운데로, 조종 장치도 함께)는
///   메인(DungeonServerCctv·DungeonManager.Remote)이 정하고, 이 화면은 영상을 그대로 깔고 받은 화면 좌표에 조준점을 둔다(장치가 화면 가운데라고 가정하지 않는다).
///   9차: 조준점은 판보다 위에 그린다(위쪽을 겨눠도 판에 가려지지 않게 — 생성 도구가 루트 마지막 자식으로 둔다).
/// - 9차(2026-12-03 사용자 — '방어시설 설명 HUD가 하단에서 전투를 가린다', 게틀링 탄창 7초분·재장전 3초, 레이저포 4초 연사 과열·과열 시 5초 발사 불가):
///   아래 가운데 판(660×128)과 오른쪽 아래 서버 판을 화면 위 오른쪽 띠로 옮기고 줄였다. 1920×1080 기준 위에서 40px — 장치 판 360×84(x 1268~1628)와
///   그 오른쪽 모서리 서버 판 240×84(x 1640~1880), 모두 y 956~1040. 화면 가운데 영역(가로 15~85%·세로 12~88%)과 겹치지 않아 바닥 전투·서버 둘레를 가리지 않고,
///   왼쪽 위 Player HUD·위 가운데 서버 경보 띠와도 떨어진다(원격 조종 중에는 미니맵·서버 상태 판이 숨어 위 오른쪽이 빈다). 직접 조종(서버 홀·일반 방)도 같은 화면·같은 자리다.
///   장치 판 세 줄: ① 연결 점 + 장치 이름(RemoteDeviceLabel — 예: '1층 게틀링', 비면 종류 이름) + 상태 글자(오른쪽) ② 계기 막대(20칸) + 값 ③ 키 안내.
///   · 게틀링: AMMO 막대 + '남은 탄/탄창'(탄창의 25% 이하면 앰버), 상태 'READY'/'FIRING'(공격 키를 누르고 있으면).
///     재장전 중이면 막대가 재장전 진행(0 → 1)으로 차오르고(앰버) 상태 '재장전'(앰버).
///   · 레이저포: HEAT 막대 + '과열 %'(70% 이상이면 막대·값 앰버 경고), 상태 'READY'/'CHARGING'(충전은 조준점 호로도 보인다).
///     과열 잠금이면 막대가 남은 잠금(1 → 0)으로 줄고(빨강) 상태 '과열'(빨강), 값은 비운다.
///   머리줄('REMOTE LINK'·'LOCAL CONTROL')·영문 장치 코드·장치 번호('1/2')·레이저 CHARGE 막대·'장치 전환' 안내는 지웠다(장치 이름이 층까지 알려 주고, 콘솔은 장치 하나에 묶인다).
///   키 안내(실제 키 이름 — InputBindingDisplay): 2026-12-04 사용자('공격 키로 공격, 점프 키로 취소')로 나가기 키를 점프 키로 바꿨다 —
///   키보드 프로필 '[방향키] 조준  [X] 발사  [Z] 나가기', 마우스 조준 프로필(InputManager.MouseAim) '[마우스] 조준  [좌클릭] 발사  [SPACE] 나가기'.
///   글꼴(정적 아틀라스)에 없는 글자가 섞인 키 이름은 낱말(방향키·공격·점프)로 대신하고, 점프 키가 없으면(미할당) ESC를 안내한다.
///   서버 판(2026-12-04 사용자 — '서버실 상태는 숫자 대신 아이콘으로, 한국어로'): HUD 서버 판과 같은 줄 그리기(<see cref="DungeonServerStatusRows"/>)로
///   방패·서버 아이콘 + 칸 막대, 습격 줄(고리 타이머·경고 삼각·체크 + 습격 적 표지·남은 방 점) + 상태 낱말. 숫자 글자 없음, 매 프레임 정수 비교로 바뀐 것만 다시 그린다.
/// - 2026-12-04 사용자('원격 방어 시설을 이용할 때 CCTV 화면처럼(화면 효과 포함)'): 원격일 때만 Feed 자식 CCTV 효과(Cctv)를 켠다 — 영상 색감(RawImage 곱 videoTint)·
///   색감 막·주사선·가장자리 어둡게(DungeonRemoteControlGraphic CctvScreen)·흐르는 잡음(실행 중 만든 64×64 잡음, uvRect를 noiseStep마다 옮김)·위에서 아래로 흐르는
///   간섭 띠(Interference)·깜박이는 REC 빨간 점·카메라 이름 'CAM-01 서버실'·시각(켤 때의 벽시계 + 흐른 실제 시간, 초가 바뀔 때만 글자).
///   Feed는 실행 중 UI Canvas 맨 아래에 깔리므로 조준점·장치 판·키 안내·서버 판·Player HUD는 효과 위에 또렷하게 그려진다. 직접 조종이면 효과를 끈다(게임 화면 그대로).
/// - 7차(2026-12-02 사용자 — 전격 수류탄 방어 시설 삭제): 장치 종류 값 2는 삭제된 종류라 이름이 빈 칸이고 계기·상태를 숨긴다(값 3·4 — 방어막 재생성·서버 회복 — 는 그대로).
/// - 종료 입력: 이번 프레임 ESC(Player.Escape 또는 키보드 Esc)면 EndRemote. UIManager 메뉴 취소(UI.Cancel)는 지금 키 설정에서 공격 키 X와 겹치므로, 취소가 들어와도
///   ESC가 아니고 그 취소 컨트롤이 공격 키에도 묶여 있으면 무시한다(공격 키를 바꿔 겹치지 않게 되면 취소 키도 허용 — 사용자 결정).
///   방향키 반복이 UIManager 입력 잠금을 이어 걸어 ESC가 삼켜질 수 있어 이 화면이 맨 위 입력이면 ESC를 직접도 읽는다(같은 프레임에 두 번 부르지 않는다).
///   2026-12-04: 점프 키(Z — 메뉴 확인과 같은 키)는 세션(DungeonManager.Remote.TickRemote)이 읽어 끝낸다. 이 화면의 메뉴 확인(OnConfirm)은 아무것도 하지 않으므로
///   같은 Z가 두 번 처리되지 않는다.
/// - 할당 0(보이는 동안): 글자는 보이는 값이 바뀔 때만 StringBuilder → TMP SetText, 막대는 칸 수·색이 바뀔 때만 다시 그린다.
///   장치 이름은 장치 종류가 바뀌거나 RemoteChanged가 올 때만 읽는다. 키 안내는 열 때·키 설정이 바뀔 때만 만든다.
/// Prefab은 tools/Unity/DungeonRemoteControlSetup.cs가 만든다.
/// </summary>
[DisallowMultipleComponent]
public sealed class DungeonRemoteControlView : MonoBehaviour, IUIInputReceiver
{
    public const string ResourcePath = "UI/DungeonRemoteControl";
    /// <summary>장치 이름 칸 수(LabDefenseKind 정수 0~4 — 7차에 2(전격 수류탄)는 삭제된 빈 칸, 3·4는 값 그대로).</summary>
    public const int Kinds = 5;

    // 상태 글자 key(보이는 값이 바뀔 때만 다시 쓴다)
    private const int StatusReady = 1, StatusFiring = 2, StatusReload = 3, StatusCharging = 4, StatusOverheat = 5;
    // 계기 값 글자 형식: 빈 칸·'남은/최대'·'n%'
    private const int AmountNone = 0, AmountRatio = 1, AmountPercent = 2;

    /// <summary>
    /// 장치 이름 기본값(LabDefenseKind 정수 순서: 0 게틀링·1 레이저포·2 빈 칸·3 방어막 재생성·4 서버 회복). 부를 때마다 새 배열.
    /// 9차부터 화면은 RemoteDeviceLabel('1층 게틀링')을 쓰고 이 이름은 그것이 비었을 때 대신 쓴다. 생성 도구(DungeonRemoteControlSetup)가 Prefab 값을 이것으로 맞춘다.
    /// </summary>
    public static string[] DefaultDeviceNames() => new[] { "게틀링", "레이저포", "", "방어막 재생성", "서버 회복" };

    [Header("Parts")]
    [Tooltip("루트 CanvasGroup(알파 — 테두리·조준점·판). 입력 차단 없음")]
    [SerializeField] private CanvasGroup group;
    [Tooltip("원격 영상 판(화면 가득 — 실행 중 UI Canvas 맨 아래로 옮긴다)")]
    [SerializeField] private RectTransform feedRoot;
    [SerializeField] private CanvasGroup feedGroup;
    [SerializeField] private RawImage feed;
    [SerializeField] private TMP_Text noSignalText;
    [SerializeField] private DungeonRemoteControlGraphic frame;
    [SerializeField] private RectTransform reticle;
    [SerializeField] private DungeonRemoteControlGraphic reticleGraphic;

    [Header("위 오른쪽 장치 판(장치 이름·상태·계기·키 안내 — 9차)")]
    [SerializeField] private RectTransform consoleRoot;
    [SerializeField] private DungeonTerminalGaugeGraphic linkDot;
    [Tooltip("장치 이름(RemoteDeviceLabel — 비면 종류 이름)")]
    [SerializeField] private TMP_Text deviceText;
    [Tooltip("상태 글자(READY·FIRING·재장전·CHARGING·과열 — 오른쪽 정렬)")]
    [SerializeField] private TMP_Text statusText;
    [SerializeField] private TMP_Text gaugeLabel;
    [Tooltip("계기 막대: 게틀링 = 남은 탄(재장전 중이면 재장전 진행), 레이저포 = 과열 게이지(과열 잠금이면 남은 잠금)")]
    [SerializeField] private DungeonTerminalGaugeGraphic gaugeBar;
    [Tooltip("계기 값: 게틀링 '남은 탄/탄창', 레이저포 '과열 %'(과열 잠금이면 빈 칸)")]
    [SerializeField] private TMP_Text gaugeValue;
    [SerializeField] private TMP_Text keysText;

    [Header("위 오른쪽 서버 판")]
    [SerializeField] private RectTransform serverRoot;
    [Tooltip("2026-12-04: 서버 상태 줄(방어막·본체·습격 — HUD 서버 판과 같은 그리기, 숫자 없음)")]
    [SerializeField] private DungeonServerStatusRows serverRows = new DungeonServerStatusRows();

    [Header("원격 CCTV 효과(2026-12-04 — 원격일 때만, Feed 자식)")]
    [Tooltip("CCTV 효과 루트(Feed 자식 — 원격일 때만 켠다, Prefab에서는 꺼 둠)")]
    [SerializeField] private GameObject cctvRoot;
    [Tooltip("흐르는 잡음(실행 중 만든 64×64 회색 잡음 — uvRect를 noiseStep마다 옮긴다)")]
    [SerializeField] private RawImage cctvNoise;
    [Tooltip("색감 막·주사선·가장자리 어둡게")]
    [SerializeField] private DungeonRemoteControlGraphic cctvScreen;
    [Tooltip("위에서 아래로 흐르는 간섭 띠(자리만 옮긴다)")]
    [SerializeField] private DungeonRemoteControlGraphic cctvBand;
    [SerializeField] private DungeonTerminalGaugeGraphic recDot;
    [SerializeField] private TMP_Text recText;
    [SerializeField] private TMP_Text cameraText;
    [SerializeField] private TMP_Text clockText;

    [Header("Text (정적 글꼴 — DungeonUiText.Glyphs 안, 공백은 여백 태그)")]
    [Tooltip("장치 이름(LabDefenseKind 정수 순서: 게틀링·레이저포·(2 삭제 — 빈 칸)·방어막 재생성·서버 회복) — RemoteDeviceLabel이 비었을 때")]
    [SerializeField] private string[] deviceNames = DefaultDeviceNames();
    [SerializeField] private string ammoCaption = "AMMO";
    [SerializeField] private string heatCaption = "HEAT";
    [SerializeField] private string readyCaption = "READY";
    [SerializeField] private string firingCaption = "FIRING";
    [SerializeField] private string chargingCaption = "CHARGING";
    [SerializeField] private string reloadCaption = "재장전";
    [SerializeField] private string overheatCaption = "과열";
    [SerializeField] private string noSignalCaption = "NO SIGNAL";
    [Tooltip("키 안내 낱말: 조준·발사·나가기, 키 이름 대신 쓰는 말(방향키·마우스·공격·점프)")]
    [SerializeField] private string aimCaption = "조준";
    [SerializeField] private string fireCaption = "발사";
    [Tooltip("2026-12-04: 나가기(점프 키) — 옛 '종료'(ESC) 대신")]
    [SerializeField] private string leaveCaption = "나가기";
    [SerializeField] private string arrowKeysWord = "방향키";
    [SerializeField] private string mouseWord = "마우스";
    [SerializeField] private string attackWord = "공격";
    [Tooltip("2026-12-04: 점프 키 이름이 글꼴에 없을 때 대신 쓰는 말")]
    [SerializeField] private string jumpWord = "점프";
    [SerializeField] private string escapeWord = "ESC";
    [Tooltip("2026-12-04 CCTV: 녹화 표시·카메라 이름")]
    [SerializeField] private string recCaption = "REC";
    [SerializeField] private string cameraCaption = "CAM-01 서버실";

    [Header("Colors")]
    [SerializeField] private Color textColor = new Color32(244, 248, 255, 255);
    [SerializeField] private Color coolColor = new Color32(214, 240, 255, 255);
    [SerializeField] private Color warnColor = new Color32(255, 176, 33, 255);
    [SerializeField] private Color dangerColor = new Color32(255, 90, 60, 255);
    [SerializeField] private Color chargeColor = new Color32(63, 169, 255, 255);
    [Tooltip("9차: 게틀링 남은 탄이 탄창의 이 비율 이하면 막대·값 앰버")]
    [SerializeField, Range(0f, 1f)] private float ammoWarnAt = .25f;
    [Tooltip("9차: 레이저포 과열 게이지가 이 비율 이상이면 막대·값 앰버 경고(가득 차면 과열 잠금 — 빨강)")]
    [SerializeField, Range(0f, 1f)] private float heatWarnAt = .7f;
    [SerializeField, Range(4, 40)] private int barCells = 20;
    [Tooltip("2026-12-04 CCTV: 원격 영상 색감(RawImage 곱 — 붉은 기를 줄인 감시 카메라 톤)")]
    [SerializeField] private Color videoTint = new Color(.8f, .95f, 1f, 1f);
    [Tooltip("CCTV 잡음 알파(영상 있음·신호 없음)")]
    [SerializeField, Range(0f, 1f)] private float noiseAlpha = .08f;
    [SerializeField, Range(0f, 1f)] private float noSignalNoiseAlpha = .5f;
    [Tooltip("CCTV 잡음 한 칸 크기(px)")]
    [SerializeField, Min(1f)] private float noisePixel = 2f;

    [Header("Motion (실제 시간, 초)")]
    [SerializeField, Min(.01f)] private float fadeIn = .14f;
    [SerializeField, Min(.01f)] private float fadeOut = .1f;
    [SerializeField, Min(.1f)] private float linkPeriod = 1f;
    [Tooltip("CCTV 잡음 자리를 옮기는 간격")]
    [SerializeField, Min(.01f)] private float noiseStep = .06f;
    [Tooltip("CCTV 간섭 띠가 위에서 아래로 한 번 지나는 시간")]
    [SerializeField, Min(.1f)] private float bandPeriod = 3.2f;
    [Tooltip("CCTV REC 점 깜박임 주기")]
    [SerializeField, Min(.1f)] private float recPeriod = 1f;

    private const int NoiseSize = 64;
    private IDungeonRemoteDefenseSource source;
    private IDungeonServerSource server;
    private bool initialized, shown, pushed, endRequested, feedMoved, keysDirty = true, hadServer, cctvOn;
    private float alpha, clock, cctvClock, noiseClock;
    private Texture2D noiseTexture;
    private uint noiseSeed = 2463534242u;
    private double wallBase;
    private int wallYear, wallMonth, wallDay, shownWallSecond = -1;
    private int shownKind = -1, statusKey = int.MinValue, endFrame = -1;
    private int amountMode = -1, amountA, amountB, amountTone = -1;
    private Canvas canvas;
    private Camera canvasCamera;
    private InputAction escapeAction, cancelAction, attackAction;
    private readonly StringBuilder builder = new StringBuilder(160);

    // ===== 검증이 읽는 값 =====
    public IDungeonRemoteDefenseSource Source => source;
    public IDungeonServerSource Server => server;
    public bool IsShown => shown;
    public float Alpha => alpha;
    /// <summary>EndRemote를 부른 횟수와 공격 키와 겹쳐 무시한 메뉴 취소 수.</summary>
    public int EndRequests { get; private set; }
    public int IgnoredCancels { get; private set; }
    public bool FeedMoved => feedMoved;
    public CanvasGroup Group => group;
    public RectTransform FeedRoot => feedRoot;
    public CanvasGroup FeedGroup => feedGroup;
    public RawImage Feed => feed;
    public TMP_Text NoSignalText => noSignalText;
    public DungeonRemoteControlGraphic Frame => frame;
    public RectTransform Reticle => reticle;
    public DungeonRemoteControlGraphic ReticleGraphic => reticleGraphic;
    public RectTransform ConsoleRoot => consoleRoot;
    public DungeonTerminalGaugeGraphic LinkDot => linkDot;
    public TMP_Text DeviceText => deviceText;
    public TMP_Text StatusText => statusText;
    public TMP_Text GaugeLabel => gaugeLabel;
    public DungeonTerminalGaugeGraphic GaugeBar => gaugeBar;
    public TMP_Text GaugeValue => gaugeValue;
    public TMP_Text KeysText => keysText;
    /// <summary>게틀링 'FIRING' 판단을 직접 지정한다(검증용 — null이면 공격 키(Player.Attack)를 누르고 있는지).</summary>
    public bool? FiringOverride { get; set; }
    public RectTransform ServerRoot => serverRoot;
    /// <summary>2026-12-04: 서버 상태 줄(HUD 서버 판과 같은 그리기 — 아이콘·칸 막대·고리·적 표지·상태 낱말).</summary>
    public DungeonServerStatusRows ServerRows => serverRows;
    public DungeonTerminalGaugeGraphic ShieldBar => serverRows.ShieldBar;
    public DungeonTerminalGaugeGraphic CoreBar => serverRows.CoreBar;
    public int BarCells => barCells;
    public int ServerCells => serverRows.BarCells;
    public Color TextColor => textColor;
    public Color CoolColor => coolColor;
    public Color DangerColor => dangerColor;
    public Color WarnColor => warnColor;
    public Color ChargeColor => chargeColor;
    public Color ShieldColor => serverRows.ShieldColor;
    // 2026-12-04 원격 CCTV 효과(검증용)
    public GameObject CctvRoot => cctvRoot;
    /// <summary>CCTV 효과가 켜져 있는지(원격 + 보이는 동안).</summary>
    public bool CctvOn => cctvOn;
    public RawImage CctvNoise => cctvNoise;
    public DungeonRemoteControlGraphic CctvScreen => cctvScreen;
    public DungeonRemoteControlGraphic CctvBand => cctvBand;
    public DungeonTerminalGaugeGraphic RecDot => recDot;
    public TMP_Text RecText => recText;
    public TMP_Text CameraText => cameraText;
    public TMP_Text ClockText => clockText;
    /// <summary>실행 중 만든 잡음 텍스처(편집 모드 검증은 OnDestroy가 불리지 않아 직접 지운다).</summary>
    public Texture2D NoiseTexture => noiseTexture;
    public Color VideoTint => videoTint;
    public float NoiseAlpha => noiseAlpha;
    public float NoSignalNoiseAlpha => noSignalNoiseAlpha;
    /// <summary>CCTV 시각의 초 안 위치(0~1 — 검증이 초 경계를 피해 할당을 잰다. 시각 기준은 정수 초다).</summary>
    public float CctvSecondPhase => Mathf.Repeat(cctvClock, 1f);
    public float AmmoWarnAt => ammoWarnAt;
    public float HeatWarnAt => heatWarnAt;
    public string NameFor(int kind) => deviceNames != null && kind >= 0 && kind < deviceNames.Length ? deviceNames[kind] : "";

    /// <summary>
    /// 원격 조종 화면을 만들어 원본에 연결한다(Resources/UI/DungeonRemoteControl → UI Canvas 암전 바로 앞 자리). 만들 수 없으면(Prefab·UI Canvas 없음) null.
    /// 실행 중에만 만든다(편집 모드에서 열린 장면의 UI Canvas를 고치지 않게 — 검증은 Prefab을 직접 만들어 Bind한다).
    /// </summary>
    public static DungeonRemoteControlView Spawn(IDungeonRemoteDefenseSource remote)
    {
        if (remote == null || !Application.isPlaying) return null;
        var prefab = Resources.Load<GameObject>(ResourcePath);
        if (prefab == null) return null;
        var go = DungeonUiPlacement.Instantiate(prefab, DungeonUiPlacement.Slot.BeforeFade);
        if (go == null) return null;
        var view = go.GetComponent<DungeonRemoteControlView>();
        if (view == null)
        {
            Destroy(go);
            return null;
        }
        view.Bind(remote);
        return view;
    }

    private void Awake() => EnsureInit();

    /// <summary>부품을 초기 상태(안 보임)로 둔다. 생성 직후·검증이 먼저 불러도 된다.</summary>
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
        if (feedGroup != null)
        {
            feedGroup.interactable = false;
            feedGroup.blocksRaycasts = false;
        }
        alpha = 0f;
        ApplyAlpha();
        if (feed != null) feed.enabled = false;
        if (noSignalText != null)
        {
            noSignalText.text = DungeonUiText.Static(noSignalCaption);
            noSignalText.enabled = false;
        }
        if (serverRows == null) serverRows = new DungeonServerStatusRows();
        serverRows.Init();
        if (linkDot != null) linkDot.SetIconColor((Color32)coolColor);
        if (recText != null) recText.text = DungeonUiText.Static(recCaption);
        if (cameraText != null) cameraText.text = DungeonUiText.Static(cameraCaption);
        if (recDot != null) recDot.SetIconColor((Color32)dangerColor);
        cctvOn = false;
        SetCctvActive(false);
    }

    private void OnDisable()
    {
        if (!initialized) return;
        if (shown) Hide();
        alpha = 0f;
        ApplyAlpha();
    }

    private void OnDestroy()
    {
        Unbind();
        if (feedMoved && feedRoot != null)
        {
            if (Application.isPlaying) Destroy(feedRoot.gameObject);
            else DestroyImmediate(feedRoot.gameObject);
        }
        if (noiseTexture != null)
        {
            if (Application.isPlaying) Destroy(noiseTexture);
            else DestroyImmediate(noiseTexture);
            noiseTexture = null;
        }
    }

    // ===== 연결 =====

    /// <summary>
    /// 원격 방어 원본을 연결한다(같은 원본이면 그대로). 원본이 IDungeonServerSource도 구현하면 서버 판도 읽는다
    /// (2026-12-04: 서버 판은 매 프레임 값을 읽어 비교하므로 ServerChanged를 구독하지 않는다 — 남은 시간·재생 방어막처럼 이벤트 없는 변화도 보인다).
    /// </summary>
    public void Bind(IDungeonRemoteDefenseSource remote)
    {
        EnsureInit();
        if (ReferenceEquals(source, remote)) return;
        Unbind();
        source = remote;
        if (source == null) return;
        source.RemoteChanged += OnRemoteChanged;
        server = remote as IDungeonServerSource;
        keysDirty = true;
        hadServer = false;
        serverRows.ResetShown();
        shownKind = -1;
    }

    /// <summary>연결을 끊고 바로 끈다(입력 층·HUD 숨김도 돌려준다).</summary>
    public void Unbind()
    {
        if (source != null) source.RemoteChanged -= OnRemoteChanged;
        source = null;
        server = null;
        if (!initialized) return;
        if (shown) Hide();
        alpha = 0f;
        ApplyAlpha();
    }

    private void OnRemoteChanged()
    {
        // 시작·종료·소진·장치 변경 — 장치 이름·계기 보임을 다시 쓰고(이름은 이때만 읽는다), 끝났으면 바로 입력 층을 내린다.
        shownKind = -1;
        keysDirty = true;
        if (shown && !(SourceAlive() && source.RemoteActive)) Hide();
    }

    private void OnBindingsChanged() => keysDirty = true;

    // ===== 진행 =====

    private void Update() => Tick(Time.unscaledDeltaTime);

    /// <summary>실제 시간 dt만큼 진행한다(Update가 부른다. 검증은 직접 부른다). 보이는 동안 할당하지 않는다.</summary>
    public void Tick(float deltaTime)
    {
        EnsureInit();
        deltaTime = Mathf.Max(0f, deltaTime);
        // 같은 프레임 중복 막기: 실행 중에는 프레임 번호로 푼다(UIManager·이 Update 순서와 무관), 편집 모드(검증 — 프레임이 흐르지 않음)는 Tick마다 푼다.
        if (!Application.isPlaying) endRequested = false;
        bool want = SourceAlive() && source.RemoteActive;
        if (want != shown)
        {
            if (want) Show();
            else Hide();
        }
        float target = shown ? 1f : 0f;
        if (alpha != target)
        {
            alpha = Mathf.MoveTowards(alpha, target, deltaTime / (shown ? fadeIn : fadeOut));
            ApplyAlpha();
        }
        if (!shown) return;
        clock += deltaTime;
        if (IsTopInput) PollEscape();
        if (!shown || !SourceAlive()) return;
        UpdateLive(false, deltaTime);
    }

    private bool IsTopInput => UIManager.Instance == null || UIManager.Instance.IsCurrentInputTarget(this);

    private void Show()
    {
        shown = true;
        clock = 0f;
        DungeonHudGate.RemoteViewOpen = true;
        EnsurePlacement();
        CacheActions();
        var ui = UIManager.Instance;
        if (ui != null)
        {
            ui.PushInputTarget(this, UIInputLayer.Gameplay);
            pushed = true;
        }
        InputManager.BindingsChanged -= OnBindingsChanged;
        InputManager.BindingsChanged += OnBindingsChanged;
        shownKind = -1;
        keysDirty = true;
        hadServer = false;
        serverRows.ResetShown();
        if (SourceAlive()) UpdateLive(true, 0f);
    }

    private void Hide()
    {
        shown = false;
        DungeonHudGate.RemoteViewOpen = false;
        InputManager.BindingsChanged -= OnBindingsChanged;
        if (pushed)
        {
            pushed = false;
            var ui = UIManager.Instance;
            if (ui != null) ui.RemoveInputTarget(this);
        }
        // 영상은 바로 끈다(세션이 끝나면 카메라도 바로 바뀐다) — 테두리·판만 짧게 사라진다.
        if (feed != null)
        {
            feed.texture = null;
            feed.enabled = false;
        }
        if (noSignalText != null) noSignalText.enabled = false;
        cctvOn = false;
        SetCctvActive(false);
        ApplyAlpha();
    }

    private void ApplyAlpha()
    {
        if (group != null && group.alpha != alpha) group.alpha = alpha;
        float feedAlpha = shown ? alpha : 0f;
        if (feedGroup != null && feedGroup.alpha != feedAlpha) feedGroup.alpha = feedAlpha;
    }

    // 원격 영상은 HUD(Player 체력·서버 경보 띠) 아래에 깔려야 한다 — 실행 중 처음 열 때 Feed를 UI Canvas 맨 아래(첫 자식)로 옮긴다. Canvas 카메라도 여기서 잡는다.
    private void EnsurePlacement()
    {
        if (canvas == null) canvas = GetComponentInParent<Canvas>();
        var root = canvas != null ? canvas.rootCanvas : null;
        canvasCamera = root != null && root.renderMode != RenderMode.ScreenSpaceOverlay ? root.worldCamera : null;
        if (feedMoved || feedRoot == null || root == null || !Application.isPlaying || transform.parent == null || feedRoot.parent != transform) return;
        feedRoot.SetParent(transform.parent, false);
        feedRoot.SetAsFirstSibling();
        feedMoved = true;
    }

    private void CacheActions()
    {
        var im = InputManager.Instance;
        var actions = im != null ? im.Actions : null;
        escapeAction = actions != null ? actions.FindAction("Player/Escape") : null;
        cancelAction = actions != null ? actions.FindAction("UI/Cancel") : null;
        attackAction = actions != null ? actions.FindAction("Player/Attack") : null;
    }

    private void UpdateLive(bool force, float deltaTime)
    {
        int kind = (int)source.RemoteKind;
        if (force || kind != shownKind)
        {
            shownKind = kind;
            WriteDevice(kind);
        }
        if (keysDirty) WriteKeys();
        UpdateFeed(source.RemoteIsLocal);
        if (cctvOn) TickCctv(deltaTime);
        UpdateReticle(kind);
        UpdateGauges(kind);
        if (linkDot != null) linkDot.canvasRenderer.SetAlpha(Mathf.Repeat(clock, linkPeriod) < linkPeriod * .6f ? 1f : .2f);
        UpdateServer(deltaTime);
    }

    // 장치 이름과 장치별 계기 보임(장치 종류가 바뀌거나 RemoteChanged가 올 때만 — 장치 이름은 이때만 읽는다).
    private void WriteDevice(int kind)
    {
        if (deviceText != null)
        {
            string label = source.RemoteDeviceLabel;
            builder.Clear();
            builder.AppendStatic(string.IsNullOrEmpty(label) ? NameFor(kind) : label);
            deviceText.SetText(builder);
        }
        // 9차: 게틀링 = AMMO(탄창·재장전), 레이저포 = HEAT(과열·과열 잠금). 7차: 그 밖의 값(삭제된 종류 2 포함)은 계기·상태를 숨긴다.
        bool laser = kind == (int)LabDefenseKind.LaserCannon, weapon = laser || kind == (int)LabDefenseKind.Gatling;
        if (gaugeLabel != null)
        {
            builder.Clear();
            builder.AppendStatic(laser ? heatCaption : weapon ? ammoCaption : "");
            gaugeLabel.SetText(builder);
            gaugeLabel.enabled = weapon;
        }
        if (gaugeBar != null) gaugeBar.enabled = weapon;
        if (gaugeValue != null) gaugeValue.enabled = weapon;
        if (statusText != null) statusText.enabled = weapon;
        statusKey = int.MinValue;
        amountMode = -1;
    }

    private void UpdateFeed(bool local)
    {
        var tex = local ? null : source.RemoteViewTexture;
        bool on = !local;
        if (feed != null)
        {
            if (feed.texture != tex) feed.texture = tex;
            // 2026-12-04 CCTV: 영상 색감(붉은 기를 줄인 감시 카메라 톤 — RawImage 곱). 영상이 없으면 검정.
            var color = tex != null ? videoTint : Color.black;
            if (feed.color != color) feed.color = color;
            if (feed.enabled != on) feed.enabled = on;
        }
        bool noSignal = on && tex == null;
        if (noSignalText != null && noSignalText.enabled != noSignal) noSignalText.enabled = noSignal;
        SetCctv(on, !noSignal);
    }

    // ===== 2026-12-04: 원격 CCTV 효과 =====

    // 원격이면 CCTV 효과를 켠다(직접 조종이면 끈다 — 게임 화면 그대로). 켤 때 잡음 텍스처(한 번만)·시각 기준(켤 때의 벽시계, 정수 초)을 잡는다.
    private void SetCctv(bool on, bool signal)
    {
        SetCctvActive(on);
        if (on && !cctvOn)
        {
            EnsureNoise();
            cctvClock = noiseClock = 0f;
            var now = DateTime.Now;
            wallYear = now.Year;
            wallMonth = now.Month;
            wallDay = now.Day;
            wallBase = Math.Floor(now.TimeOfDay.TotalSeconds);
            shownWallSecond = -1;
        }
        cctvOn = on;
        if (!on || cctvNoise == null) return;
        var c = new Color(1f, 1f, 1f, signal ? noiseAlpha : noSignalNoiseAlpha);
        if (cctvNoise.color != c) cctvNoise.color = c;
    }

    // CCTV 루트 켜고 끄기. 부모가 켜지거나 꺼지는 도중(OnDisable 안 등 — 부모가 꺼져 있음)에는 바꾸지 않는다(다음에 보일 때 맞춘다).
    private void SetCctvActive(bool on)
    {
        if (cctvRoot == null || cctvRoot.activeSelf == on) return;
        var parent = cctvRoot.transform.parent;
        if (parent != null && !parent.gameObject.activeInHierarchy) return;
        cctvRoot.SetActive(on);
    }

    // 보이는 동안 매 프레임(할당 없음): 잡음 uvRect(noiseStep마다 임의 자리)·간섭 띠(위 → 아래)·REC 점 깜박임·시각(초가 바뀔 때만 글자).
    private void TickCctv(float deltaTime)
    {
        cctvClock += deltaTime;
        noiseClock += deltaTime;
        if (cctvNoise != null && (noiseClock >= noiseStep || deltaTime == 0f))
        {
            noiseClock = 0f;
            var size = cctvNoise.rectTransform.rect.size;
            float uw = size.x / (NoiseSize * noisePixel), uh = size.y / (NoiseSize * noisePixel);
            var uv = new Rect(NextRandom(), NextRandom(), Mathf.Max(.01f, uw), Mathf.Max(.01f, uh));
            if (cctvNoise.uvRect != uv) cctvNoise.uvRect = uv;
        }
        if (cctvBand != null && cctvBand.rectTransform.parent is RectTransform space)
        {
            // 띠가 화면 위 밖에서 들어와 아래 밖으로 나간다(bandPeriod마다 한 번).
            var band = cctvBand.rectTransform;
            float edge = (space.rect.height + band.rect.height) * .5f;
            var p = new Vector2(0f, Mathf.Lerp(edge, -edge, Mathf.Repeat(cctvClock / bandPeriod, 1f)));
            if (band.anchoredPosition != p) band.anchoredPosition = p;
        }
        if (recDot != null) recDot.canvasRenderer.SetAlpha(Mathf.Repeat(cctvClock, recPeriod) < recPeriod * .6f ? 1f : .15f);
        // 시각: 켤 때의 벽시계(정수 초) + 흐른 실제 시간(초가 바뀔 때만 글자 — 'yyyy-MM-dd HH:mm:ss').
        int second = (int)Math.Floor(wallBase + cctvClock);
        if (second != shownWallSecond && clockText != null)
        {
            shownWallSecond = second;
            int s = second % 86400;
            builder.Clear();
            builder.AppendNumber(wallYear).Append('-').AppendTwoDigits(wallMonth).Append('-').AppendTwoDigits(wallDay)
                   .Append(DungeonUiText.SpaceTag).AppendTwoDigits(s / 3600).Append(':').AppendTwoDigits(s / 60 % 60).Append(':').AppendTwoDigits(s % 60);
            clockText.SetText(builder);
        }
    }

    private void EnsureNoise()
    {
        if (cctvNoise == null) return;
        if (noiseTexture == null) noiseTexture = BuildNoise();
        if (cctvNoise.texture != noiseTexture) cctvNoise.texture = noiseTexture;
    }

    // 64×64 회색 잡음(한 번만 — 점 필터·반복). 실행 중 만든 텍스처라 에셋을 더하지 않는다(현장 단말기 CCTV와 같은 방식).
    private static Texture2D BuildNoise()
    {
        var tex = new Texture2D(NoiseSize, NoiseSize, TextureFormat.RGBA32, false)
        {
            name = "DungeonRemoteCctvNoise", hideFlags = HideFlags.DontSave, filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Repeat,
        };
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

    // xorshift 난수(0~1, 할당 없음).
    private float NextRandom()
    {
        noiseSeed ^= noiseSeed << 13;
        noiseSeed ^= noiseSeed >> 17;
        noiseSeed ^= noiseSeed << 5;
        return (noiseSeed & 0xFFFF) / 65536f;
    }

    private void UpdateReticle(int kind)
    {
        if (reticle != null && reticle.parent is RectTransform space
            && RectTransformUtility.ScreenPointToLocalPointInRectangle(space, source.RemoteAimScreen, canvasCamera, out var local))
        {
            // 조준점 anchor = 부모 가운데 — anchoredPosition = (부모 로컬 점) − (부모 사각형 가운데)
            var p = local - space.rect.center;
            if ((reticle.anchoredPosition - p).sqrMagnitude > 1e-4f) reticle.anchoredPosition = p;
        }
        if (reticleGraphic == null) return;
        reticleGraphic.SetReticle(kind, kind == (int)LabDefenseKind.LaserCannon ? source.RemoteCharge01 : 0f);
    }

    // 장치별 계기(막대는 칸 수·색이 바뀔 때만 다시 그리고, 글자는 보이는 값이 바뀔 때만 다시 쓴다). 9차: 게틀링 탄창·재장전, 레이저포 과열·과열 잠금.
    private void UpdateGauges(int kind)
    {
        if (kind == (int)LabDefenseKind.Gatling)
        {
            int ammo = Mathf.Max(0, source.RemoteAmmo), max = Mathf.Max(0, source.RemoteAmmoMax);
            bool low = max > 0 && ammo <= max * ammoWarnAt;
            if (source.RemoteReloading)
            {
                // 재장전: 막대가 진행(0 → 1)으로 차오른다(앰버) — 끝나면 탄창이 가득 찬 흰 막대가 된다.
                SetBar(Lit(Mathf.Clamp01(source.RemoteReload01), 1f, barCells), warnColor);
                SetStatus(StatusReload, reloadCaption, warnColor);
                SetAmount(AmountRatio, ammo, max, true);
                return;
            }
            SetBar(Lit(ammo, max, barCells), low ? warnColor : textColor);
            bool firing = (max <= 0 || ammo > 0) && (FiringOverride ?? (attackAction != null && attackAction.IsPressed()));
            SetStatus(firing ? StatusFiring : StatusReady, firing ? firingCaption : readyCaption, firing ? coolColor : textColor);
            SetAmount(AmountRatio, ammo, max, low);
        }
        else if (kind == (int)LabDefenseKind.LaserCannon)
        {
            if (source.RemoteOverheated)
            {
                // 과열 잠금: 막대가 남은 잠금(1 → 0)으로 줄어든다(빨강). 값은 비운다(남은 초는 계약에 없어 지어내지 않는다).
                SetBar(Lit(Mathf.Clamp01(source.RemoteOverheat01), 1f, barCells), dangerColor);
                SetStatus(StatusOverheat, overheatCaption, dangerColor);
                SetAmount(AmountNone, 0, 0, false);
                return;
            }
            float heat = Mathf.Clamp01(source.RemoteHeat01);
            bool warn = heat >= heatWarnAt;
            SetBar(Lit(heat, 1f, barCells), warn ? warnColor : coolColor);
            bool charging = source.RemoteCharge01 > 0f;
            SetStatus(charging ? StatusCharging : StatusReady, charging ? chargingCaption : readyCaption, charging ? chargeColor : textColor);
            SetAmount(AmountPercent, Mathf.FloorToInt(heat * 100f + .01f), 0, warn);
        }
    }

    private void SetBar(int lit, Color color)
    {
        if (gaugeBar != null) gaugeBar.SetCells(barCells, lit, barCells, (Color32)color, -1, default, -1, default);
    }

    // 상태 글자(보이는 값이 바뀔 때만 — key로 비교).
    private void SetStatus(int key, string caption, Color color)
    {
        if (key == statusKey || statusText == null) return;
        statusKey = key;
        builder.Clear();
        builder.AppendStatic(caption);
        statusText.SetText(builder);
        statusText.color = color;
    }

    // 계기 값 글자(형식·숫자·경고가 바뀔 때만): AmountRatio = 'a/b', AmountPercent = 'a%', AmountNone = 빈 칸. 경고면 앰버.
    private void SetAmount(int mode, int a, int b, bool warn)
    {
        int tone = warn ? 1 : 0;
        if (gaugeValue == null || (mode == amountMode && a == amountA && b == amountB && tone == amountTone)) return;
        amountMode = mode;
        amountA = a;
        amountB = b;
        amountTone = tone;
        builder.Clear();
        if (mode == AmountRatio) builder.AppendNumber(a).Append('/').AppendNumber(b);
        else if (mode == AmountPercent) builder.AppendNumber(a).Append('%');
        gaugeValue.SetText(builder);
        gaugeValue.color = warn ? warnColor : textColor;
    }

    // 위 오른쪽 서버 판(2026-12-04 — 매 프레임 정수 비교로 바뀐 것만 다시 그린다, 숫자 없음). 서버가 없으면 판을 숨긴다.
    private void UpdateServer(float deltaTime)
    {
        bool has = ServerAlive() && server.HasServer;
        if (serverRoot != null && serverRoot.gameObject.activeSelf != has && gameObject.activeInHierarchy) serverRoot.gameObject.SetActive(has);
        if (has && !hadServer) serverRows.ResetShown();
        hadServer = has;
        serverRows.Tick(has ? server : null, deltaTime);
    }

    private static int Lit(float value, float max, int cells) => max > 0f ? Mathf.Clamp(Mathf.CeilToInt(value / max * cells - .0001f), 0, cells) : 0;

    // ===== 키 안내(열 때·키 설정이 바뀔 때만 — 할당 있음) =====

    // 9차: 콘솔은 장치 하나에 묶여 무기 교체 키로 장치를 바꾸지 않는다 — '장치 전환' 안내를 지웠다.
    // 2026-12-04 사용자('공격 키로 공격, 점프 키로 취소'): 나가기 키 = 점프 키('[Z] 나가기'). ESC로도 끝나지만 안내는 점프 키만 보인다.
    private void WriteKeys()
    {
        keysDirty = false;
        if (keysText == null) return;
        var font = keysText.font;
        var im = InputManager.Instance;
        bool mouse = im != null && im.MouseAim;
        string aim = mouse ? mouseWord : MoveKeys(font);
        string fire = KeyText(InputBindingDisplay.Get("Attack"), font) ?? attackWord;
        string leave = LeaveKey(font);
        builder.Clear();
        AppendKey(aim, aimCaption);
        AppendGap();
        AppendKey(fire, fireCaption);
        AppendGap();
        AppendKey(leave, leaveCaption);
        keysText.SetText(builder);
    }

    // 나가기 키 이름: 점프 키(세션이 점프 눌림으로 끝낸다). 점프에 키보드 키가 없으면(미할당) ESC를, 글꼴에 없는 글자가 섞인 키 이름이면 '점프'를 안내한다.
    private string LeaveKey(TMP_FontAsset font)
    {
        string raw = InputBindingDisplay.Get("Jump");
        if (string.IsNullOrEmpty(raw) || raw == "미할당") return KeyText(InputBindingDisplay.Get("Escape"), font) ?? escapeWord;
        return KeyText(raw, font) ?? jumpWord;
    }

    private void AppendKey(string key, string caption) => builder.Append('[').AppendStatic(key).Append(']').Append(DungeonUiText.SpaceTag).AppendStatic(caption);

    private void AppendGap() => builder.Append(DungeonUiText.SpaceTag).Append(DungeonUiText.SpaceTag);

    // 키보드 조준 키: 이동 키가 모두 방향키면 '방향키', 아니면 실제 키(한 글자씩이면 'WASD'처럼 붙이고 아니면 '/'로).
    private string MoveKeys(TMP_FontAsset font)
    {
        string up = InputBindingDisplay.Get("Move", "up"), left = InputBindingDisplay.Get("Move", "left");
        string down = InputBindingDisplay.Get("Move", "down"), right = InputBindingDisplay.Get("Move", "right");
        if (IsArrow(up) && IsArrow(left) && IsArrow(down) && IsArrow(right)) return arrowKeysWord;
        string u = KeyText(up, font), l = KeyText(left, font), d = KeyText(down, font), r = KeyText(right, font);
        if (u == null || l == null || d == null || r == null) return arrowKeysWord;
        return u.Length == 1 && l.Length == 1 && d.Length == 1 && r.Length == 1 ? u + l + d + r : u + "/" + l + "/" + d + "/" + r;
    }

    private static bool IsArrow(string label) => label == "↑" || label == "↓" || label == "←" || label == "→";

    /// <summary>키 이름을 화면 글자로(영문 소문자 → 대문자). 글꼴에 없는 글자가 섞였거나 비었으면 null(부르는 쪽이 낱말로 대신한다).</summary>
    public static string KeyText(string raw, TMP_FontAsset font)
    {
        if (string.IsNullOrEmpty(raw)) return null;
        var sb = new StringBuilder(raw.Length);
        foreach (char ch in raw)
        {
            char c = ch >= 'a' && ch <= 'z' ? (char)(ch - 32) : ch;
            if (c != ' ' && font != null && !font.HasCharacter(c, true)) return null;
            sb.Append(c);
        }
        string text = sb.ToString().Trim();
        return text.Length > 0 ? text : null;
    }

    // ===== 종료 입력 =====

    // IUIInputReceiver — UIManager가 맨 위 입력에게 넘긴다(ESC = HandleEscapeInput, 메뉴 취소 X = HandleUIInput).
    public bool IsActive => shown;
    public void OnMove(Vector2 dir) { }     // 조준은 세션이 InputManager에서 직접 읽는다
    // 2026-12-04: 메뉴 확인(Z)은 점프 키와 같은 키다 — 나가기는 세션(DungeonManager.Remote)이 점프 눌림으로 처리하므로 여기서는 아무것도 하지 않는다(두 번 처리 방지).
    public void OnConfirm() { }

    public void OnCancel()
    {
        if (!shown) return;
        TryCancel(EscapePressedThisFrame(), CancelPressIsAttack());
    }

    /// <summary>
    /// 취소 입력 처리(OnCancel·검증이 부른다): escape = 이번 프레임 ESC, cancelIsAttack = 이번 취소 컨트롤이 공격 키에도 묶여 있음.
    /// ESC면 EndRemote, ESC가 아니고 공격 키와 겹치는 취소면 무시(지금 키 설정의 X), 겹치지 않는 취소 키면 EndRemote. EndRemote를 불렀으면 true.
    /// </summary>
    public bool TryCancel(bool escape, bool cancelIsAttack)
    {
        if (!shown || !SourceAlive()) return false;
        if (!escape && cancelIsAttack)
        {
            IgnoredCancels++;
            return false;
        }
        return RequestEnd();
    }

    private void PollEscape()
    {
        if (EscapePressedThisFrame()) RequestEnd();
    }

    private bool RequestEnd()
    {
        if (EndGuarded || !SourceAlive()) return false;
        endRequested = true;   // 같은 프레임에 OnCancel·직접 읽기가 함께 와도 한 번만
        endFrame = Time.frameCount;
        EndRequests++;
        try { source.EndRemote(); }
        catch (Exception e) { Debug.LogException(e, this); }
        return true;
    }

    // 이번 프레임에 이미 EndRemote를 불렀는지(실행 중 = 같은 프레임 번호, 편집 모드 = 다음 Tick 전까지).
    private bool EndGuarded => endRequested && (!Application.isPlaying || endFrame == Time.frameCount);

    private bool EscapePressedThisFrame()
    {
        if (escapeAction != null && escapeAction.WasPressedThisFrame()) return true;
        var keyboard = Keyboard.current;
        return keyboard != null && keyboard.escapeKey.wasPressedThisFrame;
    }

    // 이번 취소가 공격 키 컨트롤에서 왔는지(액션을 모르면 겹친다고 본다 — 지금 키 설정 X).
    private bool CancelPressIsAttack() => cancelAction == null || attackAction == null || CancelControlIsAttack(cancelAction, attackAction);

    /// <summary>
    /// 이번 프레임 취소(cancel)를 누른 컨트롤이 모두 공격(attack)에도 묶인 컨트롤인지. 공격 키가 아닌 취소 컨트롤을 눌렀으면 false(종료 허용).
    /// 누른 컨트롤을 찾지 못하면 묶음 경로가 겹치는지(<see cref="BindingsOverlap"/>)로 판단한다.
    /// </summary>
    public static bool CancelControlIsAttack(InputAction cancel, InputAction attack)
    {
        if (cancel == null || attack == null) return true;
        bool found = false;
        var controls = cancel.controls;
        for (int i = 0; i < controls.Count; i++)
        {
            if (!(controls[i] is ButtonControl button) || !button.wasPressedThisFrame) continue;
            found = true;
            bool shared = false;
            var attackControls = attack.controls;
            for (int k = 0; k < attackControls.Count && !shared; k++) shared = attackControls[k] == button;
            if (!shared) return false;
        }
        return found || BindingsOverlap(cancel, attack);
    }

    /// <summary>두 액션이 같은 실제 경로(effectivePath, 대소문자 무시)의 묶음을 하나라도 함께 갖는지(합성 묶음 머리는 뺀다).</summary>
    public static bool BindingsOverlap(InputAction a, InputAction b)
    {
        if (a == null || b == null) return false;
        var ab = a.bindings;
        var bb = b.bindings;
        for (int i = 0; i < ab.Count; i++)
        {
            string p = ab[i].effectivePath;
            if (ab[i].isComposite || string.IsNullOrEmpty(p)) continue;
            for (int k = 0; k < bb.Count; k++)
            {
                if (bb[k].isComposite) continue;
                if (string.Equals(p, bb[k].effectivePath, StringComparison.OrdinalIgnoreCase)) return true;
            }
        }
        return false;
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

    private bool ServerAlive()
    {
        if (server == null) return false;
        if (server is UnityEngine.Object unityObject && unityObject == null)
        {
            server = null;
            return false;
        }
        return true;
    }
}
