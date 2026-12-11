using UnityEngine;

/// <summary>
/// 광차 도크(2026-12-08 광차 P2) — 레일 막다른 끝의 차고. 방이 세워지면 그 끝에 광차를 내고(풀), 광차가 부서지면 '재조립' 상호작용을 연다.
/// - 자리: 완충기 쪽(배치 설정 dockSide: 0 = 완충기 왼쪽·오른쪽으로 출발, 1 = 반대)의 바닥선 = StopPoint. 레일의 막다른 끝을 이 점 0.75칸 안에 둔다.
///   광차 원점은 끝에서 StopGap(차체 반 길이)만큼 안쪽에 선다.
/// - 광차 생성은 레일 망에 이 끝이 잡힌 뒤(같은 방의 레일이 모두 세워진 다음 프레임)에 한다. 끝을 찾지 못하면 경고 후 기다린다.
/// - 재조립(사용자 요청 '부서지면 처음 자리에서 상호작용키로 재생산, 허공에서 조립'): 부서진 광차가 있으면 도크 상호작용 지점(↑)이 열린다.
///   누르면 rebuildTime초 동안 조립 연출(불꽃·소리·조립 틀 발광) 뒤 새 광차를 도크에 세운다. 부서진 잔해는 wreckTime초 뒤 풀로 돌려보낸다.
/// - 적재물: 배치 설정 dockCargo(기본 실음).
/// - 던전(P2 2단계): DungeonFacilityHost.Current가 IMineCartDockHost면 처음 낼 때 ClaimDock으로 묻는다(광차가 다른 방에 있거나 부서졌으면 내지 않음).
///   낸 광차의 폭발·방 사이 보관은 던전 기록(MineCartFleet)이 맡고, 도크는 재조립 상호작용과 표시만 한다(MarkWrecked·Adopt).
/// - 화물 목표(P2 3단계 — MineCargoObjectiveSO): 던전 목표 슬롯에 선 도크(IDungeonObjectivePoint, Index ≥ 0)는 배치 설정을 받지 않는다
///   (DungeonRoomStage.SpawnObjective는 표식 자리만 쓴다). 완충기 방향은 레일 막다른 끝이 닿는 쪽으로 스스로 고르고, 적재물은 '아직 운송 전이면 실음'이다.
///   화물을 하역하면 던전 기록이 목표를 채우고, 방을 다시 세울 때 완료 모습(SetCompleted)을 받는다.
/// - 운송을 마친 도크(사용자 결정 2026-12-08 '승강기로 내려 거둠'): 하역을 마친 빈 광차는 하역 단말기 승강기가 거두고, 이 도크는 새 광차를 내지도
///   재조립을 열지도 않는다(목표 도크·화물을 실은 일반 도크 모두 — 던전은 기록이, 던전 밖은 이 도크가 광차의 하역을 직접 받아 안다).
/// - 2차 재설계(사용자 결정 2026-12-09 '빈 광차로 왕복 — 하역장에서 빈 광차를 타고 도크로 나가 적재한 뒤 방향을 바꿔 하역장까지 호위'):
///   · 역할 '적재 호퍼'(role = Hopper — 던전 화물 목표 Prefab): 광차를 내지 않는다. 빈 광차가 끝에 서면 loadTime초 동안 슈트 문이 열려 광석이 쏟아지고
///     (회전·입자만) 광차에 화물과 출처(방·목표 슬롯·진행 번호)를 싣는다(MineCart.FinishLoading → 던전 기록). 실려 나간 화물은 그 광차가 부서지면
///     호퍼로 돌아온다(ReturnCargo — 다른 방이면 방을 다시 세울 때 기록이 CargoTaken으로 알려 준다). 운송을 마치면 완료 모습.
///   · 차고의 '자동 재출고'(배치 설정 dockRespawn — 하역장 출발대): 이 차고가 낸 빈 광차가 하역 단말기 승강기로 거둬지면 화물 목표가 남은 동안
///     respawnDelay초 뒤 상호작용 없이 새 빈 광차를 조립해 세운다. 부서진 광차는 예전처럼 상호작용으로 재조립한다(12-08 '처음 자리에서 상호작용키로 재생산').
/// - 폐광 3차 루프(G5b — 6차 사용자 결정 D14 '호출 → 조립'): 루프 목표(MineHaulObjectiveSO)의 소환 슬롯(진행 번호 0..count−1)에 선 도크는
///   실행 중에 역할 '소환'(DockRole.Summon)을 받는다(AssignSummon — Prefab 필드가 아니다, 광차 기록이 ClaimDock에서 정한다).
///   · 휴면(Dormant): 층 시작과 운송 전에 하역 단말기가 거둔 뒤(D73). 광차를 내지 않고 기존 상호작용 지점에서 '광차 호출'(TryCall)을 받는다(그 방에서만 — D70).
///   · 호출·재조립은 같은 조립 경로(StartAssembly·rebuildTime 1.2초·완료 불꽃·rebuildDoneFeedback — D69)를 쓴다. 검은 띠·카메라 전환·입력 잠금은 없다.
///     조립 시작·완료·취소는 IMineSummonHost.SummonStageChanged로 알리고, 조립 중 방을 떠나면 OnPropReturning이 조립을 지워 이전 단계(휴면·파손)로 남는다.
///   · 소환 도크가 내는 광차는 늘 빈 차다(화물은 경유지 호퍼에서 싣는다). 자동 재출고는 하지 않는다(AutoRespawn 늘 false).
///   · 하역을 마친 소환 지점은 퇴역(SetCompleted): 호출·재조립이 모두 닫히고(NeedsCall·NeedsRebuild 거짓) 표시등이 꺼진 장치 상태가 된다.
///   · 루프 경유지 호퍼(AssignLoopHopper)는 재고가 없다(D24): 배달하지 않은 소환 광차가 비어서 서면 매번 싣는다.
/// </summary>
[DisallowMultipleComponent]
public sealed class PropMineCartDock : MonoBehaviour, IDungeonPropPart, IDungeonPropSettings, IMineRailStop, IFacilityInteractTarget, IDungeonObjectivePoint
{
    public const string SideKey = "dockSide", CargoKey = "dockCargo", RespawnKey = "dockRespawn";
    private static readonly string[] SideOptions = { "완충기 왼쪽(오른쪽으로 출발)", "완충기 오른쪽(왼쪽으로 출발)" };
    private static readonly string[] CargoOptions = { "실음", "빈 차" };
    private static readonly string[] RespawnOptions = { "재조립 상호작용만", "자동 재출고(하역장 출발대)" };
    private const float RecheckInterval = .25f;

    /// <summary>
    /// 차고 = 광차를 내고 재조립한다. 적재 호퍼 = 광차를 내지 않고 도착한 빈 광차에 화물을 싣는다(2차 재설계).
    /// 소환 = 폐광 3차 루프 소환 지점(휴면 → 호출 → 조립 — 실행 중에 목표가 정한다, Prefab 필드로 쓰지 않는다). 직렬화 숫자는 바꾸지 않는다.
    /// </summary>
    public enum DockRole { Garage = 0, Hopper = 1, Summon = 2 }

    /// <summary>소환 도크의 단계(폐광 3차 — HUD·지도·회귀가 읽는다). 휴면·조립 중·광차 있음(정박·출발)·파손·퇴역(운송 완료).</summary>
    public enum SummonStage { Dormant, Assembling, Live, Wrecked, Delivered }

    [Header("역할(2차 재설계 — 빈 광차 왕복)")]
    [SerializeField, Tooltip("차고 = 광차를 내고 재조립(기존). 적재 호퍼 = 광차를 내지 않고, 빈 광차가 끝에 서면 화물을 싣는다(던전 화물 목표 도크).")]
    private DockRole role = DockRole.Garage;
    [SerializeField, Min(.2f), Tooltip("적재 시간(초) — 슈트 문이 열려 광석이 쏟아진다.")] private float loadTime = 1.5f;
    [SerializeField, Min(0f), Tooltip("자동 재출고: 빈 광차가 거둬진 뒤 새 광차를 조립하기 시작할 때까지(초).")] private float respawnDelay = 1.2f;
    [SerializeField] private int respawnDefault;
    [SerializeField, Tooltip("적재 호퍼 슈트 문(적재 중 열렸다 닫힌다 — 회전만).")] private Transform hopperGate;
    [SerializeField] private float hopperGateAngle = 58f;
    [SerializeField, Tooltip("슈트에서 쏟아지는 광석(적재 중).")] private ParticleSystem oreStream;
    [SerializeField, Tooltip("적재 호퍼 슈트 수레(목·슈트 문·광석 입자를 담음 — 가로로만 움직인다). 폐광 3차 G9: 조합 광차의 광석 통은 방향에 따라 핀 ±1.88에 서므로 " +
        "슈트 문이 열리는 동안 광석 통 입구(MineCart.CargoPoint) 위로 옮겨 가고 닫히는 동안 돌아온다. 비면 옮기지 않는다.")] private Transform hopperChute;
    [SerializeField, Tooltip("화물 표시등(화물 있음 = 밝음, 실려 나감 = 흐림, 운송 완료 = 꺼짐).")] private Renderer[] cargoLights = System.Array.Empty<Renderer>();
    [SerializeField] private FeedbackDataSO loadStartFeedback;
    [SerializeField] private FeedbackDataSO loadDoneFeedback;

    [Header("광차")]
    [SerializeField, Tooltip("세울 광차 Prefab(DungeonProp + MineCart).")] private DungeonProp cartPrefab;
    [SerializeField, Tooltip("완충기 바닥선(루트 기준, 완충기 왼쪽일 때 — 오른쪽이면 x를 뒤집는다).")] private Vector2 bufferLocal = new Vector2(-1.9f, -1.5f);
    [SerializeField, Min(0f), Tooltip("광차 원점이 끝에서 떨어져 서는 거리(칸 — 차체 반 길이 + 틈).")] private float stopGap = 1.4f;
    [SerializeField, Min(.2f)] private float rebuildTime = 1.2f;
    [SerializeField, Min(0f)] private float wreckTime = 2f;
    [SerializeField] private int sideDefault;
    [SerializeField] private int cargoDefault;

    [Header("외형(생성 도구가 연결)")]
    [SerializeField, Tooltip("완충기 방향으로 거울(±1)하는 외형 기준점.")] private Transform mirror;
    [SerializeField, Tooltip("조립 틀 발광선(재조립 중 밝아진다).")] private Renderer[] assemblyLights = System.Array.Empty<Renderer>();
    [SerializeField, Tooltip("상태 표시등(대기 흰색·부서짐 붉은 점멸).")] private Renderer[] statusLights = System.Array.Empty<Renderer>();
    [SerializeField] private ParticleSystem assemblySparks;
    [SerializeField] private FeedbackDataSO rebuildStartFeedback;
    [SerializeField] private FeedbackDataSO rebuildDoneFeedback;

    [Header("최종 아트(폐광 3차 B4 — 생성 도구가 연결, 비면 자리 표시 외형)")]
    [SerializeField, Tooltip("몸체·발광 그림(통째로 교체). 차고·소환 도크: 0 대기·운행·부서짐 · 1 조립(호출) · 2 퇴역. 적재 호퍼: 0 대기 · 1 적재 중.")]
    private MineArtSprite[] stageArt = System.Array.Empty<MineArtSprite>();
    [SerializeField, Tooltip("호출 신호(주황 — 조립 동안 2.5Hz 점멸, 그 밖에는 꺼짐).")]
    private Renderer[] callSignal = System.Array.Empty<Renderer>();
    [SerializeField, Tooltip("조립 틀 몸체(알파 = 조립 밝기 0 → 1 → 0). 발광은 assemblyLights가 같은 밝기로 따른다.")]
    private SpriteRenderer[] assemblyFrame = System.Array.Empty<SpriteRenderer>();
    [SerializeField, Tooltip("최종 아트 슈트 문(적재 호퍼 — 호퍼 몸체 뒤에서 가로로만 미끄러진다: 열림 = +gateSlide칸, 부모 좌표). 비면 쓰지 않는다.")]
    private Transform gateSlider;
    [SerializeField] private float gateSlide = .84f;

    private int side;
    private bool cargo = true;
    private bool live;
    private bool registered;
    private MineCart cart;
    private DungeonProp cartEntity;
    private uint cartLease;
    private MineCart wreck;
    private uint wreckLease;
    private float wreckClock;
    private float rebuildClock = -1f;
    private float warnClock;
    private FacilityLights assemblyLamp, statusLamp, signalLamp;
    private float clock;
    private IMineCartDockHost host;
    private bool awaitingRebuild;
    private bool delivered;
    private bool sideResolved;
    private bool respawn;
    private float respawnClock = -1f;
    private FacilityLights cargoLamp;
    // 적재 호퍼 상태
    private bool cargoTaken;
    private MineCart loadingCart;
    private WorldEntityBase loadingEntity;
    private uint loadingLease;
    private float loadClock = -1f;
    private float recheckClock;
    private Quaternion gateHome;
    private bool gateCached;
    private Vector3 chuteHome;
    private bool chuteCached;
    private Vector3 sliderHome;
    private bool sliderCached;
    private float chuteShift;   // 적재 중 슈트 수레가 광석 통 위로 옮겨 갈 가로 거리(수레 부모 좌표)
    private float gateOpen;
    // 폐광 3차 루프(G5b): 실행 중에 받은 역할(풀에서 꺼낼 때마다 Prefab 역할로 돌아간다)·휴면·호출 조립·무한 호퍼.
    private bool roleAssigned;
    private DockRole assignedRole;
    private bool dormant;
    private bool callAssembly;
    private bool loopHopper;
    private System.Func<MineCart, bool> loopAccepts;

    private IMineHopperHost HopperHost => host as IMineHopperHost;
    private IMineSummonHost SummonHost => host as IMineSummonHost;
    private DockRole Role => roleAssigned ? assignedRole : role;
    // 최종 아트(B4)면 조립 틀은 조립 동안만 0 → 1 → 0으로 보이고(ART_PLAN 1.3), 평소에는 꺼 둔다.
    private bool FinalArt => stageArt.Length > 0;
    private bool LoadingAlive => loadingCart != null && (loadingEntity != null
        ? loadingEntity.PoolLease == loadingLease && loadingEntity.gameObject.activeSelf
        : loadingCart.gameObject.activeSelf);

    /// <summary>지금 이 도크가 낸 광차(없거나 부서져 돌아갔으면 null).</summary>
    public MineCart Cart => CartAlive ? cart : null;
    /// <summary>재조립을 기다리는지(광차가 부서짐 — 운송을 마친 도크는 기다리지 않는다). 던전에서는 기록이 알려 준 상태(MarkWrecked)를 본다. 적재 호퍼는 늘 false.</summary>
    public bool NeedsRebuild => live && !IsHopper && rebuildClock < 0f && respawnClock < 0f && spawnedOnce && !delivered && (host != null ? awaitingRebuild : !CartAlive);
    /// <summary>적재 호퍼인지(광차를 내지 않고 도착한 빈 광차에 화물을 싣는다 — 2차 재설계).</summary>
    public bool IsHopper => Role == DockRole.Hopper;
    /// <summary>폐광 3차 루프 소환 도크인지(실행 중에 AssignSummon으로 받는다).</summary>
    public bool IsSummon => Role == DockRole.Summon;
    /// <summary>지금 역할(실행 중에 받은 역할이 있으면 그것, 아니면 Prefab 역할).</summary>
    public DockRole CurrentRole => Role;
    /// <summary>자동 재출고 차고(하역장 출발대)인지. 소환 도크는 늘 false(운송을 마친 소환 지점은 광차를 다시 만들지 않는다).</summary>
    public bool AutoRespawn => !IsHopper && !IsSummon && respawn;
    /// <summary>적재 호퍼: 실을 화물이 남아 있는지(운송 전이고 실려 나가지 않음). 루프 호퍼는 재고가 없어 늘 참이다(싣는 광차는 TryLoad가 가린다 — D24).</summary>
    public bool HasCargoToLoad => IsHopper && live && !delivered && (loopHopper || !cargoTaken);
    /// <summary>루프 경유지 호퍼(재고 없음 — 배달하지 않은 소환 광차에만 싣는다)인지.</summary>
    public bool LoopHopper => IsHopper && loopHopper;
    /// <summary>
    /// 소환 도크: '광차 호출'을 받을 수 있는지(휴면·조립 중 아님·퇴역 아님 — 6차 D14·D70). 소환 도크가 아니면 늘 false.
    /// 하역을 마친(퇴역) 소환 지점은 이 값과 NeedsRebuild가 모두 거짓이다.
    /// </summary>
    public bool NeedsCall => live && IsSummon && dormant && rebuildClock < 0f && !delivered;
    /// <summary>소환 단계(소환 도크가 아니어도 같은 규칙으로 계산한다 — 퇴역 > 조립 중 > 휴면 > 파손 > 광차 있음).</summary>
    public SummonStage Stage => delivered ? SummonStage.Delivered
        : rebuildClock >= 0f ? SummonStage.Assembling
        : dormant ? SummonStage.Dormant
        : (host != null ? awaitingRebuild : spawnedOnce && !CartAlive) ? SummonStage.Wrecked
        : SummonStage.Live;
    /// <summary>호출로 조립을 마쳐 광차를 낸 수(이번 대여 — 검사용). 재조립은 Rebuilds가 센다.</summary>
    public int Calls { get; private set; }
    /// <summary>지금(끝났으면 마지막) 조립이 '광차 호출'인지(검사용).</summary>
    public bool CallAssembly => callAssembly;
    /// <summary>적재 호퍼: 화물이 광차에 실려 나갔는지(그 광차가 부서지면 돌아온다).</summary>
    public bool CargoTaken => IsHopper && cargoTaken;
    /// <summary>적재 호퍼: 지금 싣고 있는 광차(없으면 null — 검사용).</summary>
    public MineCart LoadingCart => loadClock >= 0f ? loadingCart : null;
    /// <summary>이번 대여에서 실어 보낸 수(검사용).</summary>
    public int Loads { get; private set; }
    /// <summary>자동 재출고를 기다리는 중(검사용).</summary>
    public bool RespawnPending => respawnClock >= 0f;
    /// <summary>던전 광차 기록에 맡겨져 있는지(검사용).</summary>
    public bool FleetManaged => host != null;
    /// <summary>세우는 광차 Prefab(던전 기록이 다른 방에서 되살릴 때 쓴다).</summary>
    public DungeonProp CartPrefab => cartPrefab;
    public bool Rebuilding => rebuildClock >= 0f;
    public int Rebuilds { get; private set; }
    /// <summary>지금(끝났으면 마지막) 조립이 자동 재출고인지 — 던전 기록이 상호작용 재조립과 자동 재출고 수를 가른다(검사용).</summary>
    public bool AutoAssembly { get; private set; }
    public int Side => side;
    private bool spawnedOnce;

    private bool CartAlive => cart != null && cartEntity != null && cartEntity.PoolLease == cartLease && cartEntity.gameObject.activeSelf && cart.Mode != MineCart.State.Destroyed;

    // ── IMineRailStop ─────────────────────────────

    public Vector2 StopPoint => StopPointFor(side);
    public float StopGap => stopGap;

    // 적재 호퍼: 빈 광차가 서면 싣는다. 차고는 아무것도 하지 않는다(타면 반대로 나간다).
    public void CartArrived(MineCart arrived)
    {
        if (IsHopper) TryLoad(arrived);
    }

    private Vector2 StopPointFor(int s) => transform.TransformPoint(new Vector2(s == 0 ? bufferLocal.x : -bufferLocal.x, bufferLocal.y));

    // ── IDungeonObjectivePoint(화물 목표 — 세운 쪽 DungeonRoomStage가 채운다) ─────────────────────────────

    public int RoomId { get; set; } = -1;
    public int Slot { get; set; } = -1;
    public int Index { get; set; } = -1;
    /// <summary>이 도크의 화물을 운송했는지(던전 목표 완료는 방을 다시 세울 때 방 기록으로, 일반 도크는 기록·광차 하역으로 받는다).</summary>
    public bool IsCompleted => delivered;
    /// <summary>던전 화물 목표로 선 도크인지(진행 번호가 배정됨).</summary>
    public bool IsObjective => Index >= 0;
    /// <summary>지금 광차를 내면 화물을 싣는지(소환 도크는 늘 빈 차, 화물 목표면 운송 전일 때만, 아니면 배치 설정).</summary>
    public bool LoadsCargo => IsSummon ? false : IsObjective ? !delivered : cargo;

    // 완료 모습은 표시등이 맡는다(Update). 하역은 다른 방(시작 방 하역장)에서 일어나므로 따로 연출하지 않는다.
    // 완료면 재조립 대기도 접는다(운송을 마친 도크는 새 광차를 내지 않는다). 적재 호퍼는 화물이 다 나간 모습이 된다.
    // 소환 도크의 완료 = 퇴역: 조립 틀까지 꺼진 장치 상태로 둔다(7차 사용자 결정 '퇴역 소환 지점 = 꺼진 장치').
    public void SetCompleted(bool done, bool instant)
    {
        delivered = done;
        if (done) { awaitingRebuild = false; cargoTaken = true; }
        if (done && IsSummon) SetAssembly(0f);
    }

    /// <summary>적재 호퍼: 실어 보낸 화물이 돌아왔다(실은 광차가 부서짐 — 던전 기록이 부른다). 다시 실을 수 있다.</summary>
    public void ReturnCargo()
    {
        if (!IsHopper || delivered) return;
        cargoTaken = false;
    }

    // ── 배치별 설정 ─────────────────────────────

    private WaveDeviceParameter SideParameter => new WaveDeviceParameter(SideKey, "완충기 방향",
        "완충기(레일 막다른 끝)가 있는 쪽입니다. 광차는 반대쪽으로 출발합니다. 레일의 막다른 끝을 완충기 바닥에 맞춰 두세요.", SideOptions, sideDefault);
    private WaveDeviceParameter CargoParameter => new WaveDeviceParameter(CargoKey, "적재물",
        "도크에 서는 광차가 화물을 싣고 있는지입니다(하역 단말기에 닿으면 내립니다).", CargoOptions, cargoDefault);
    private WaveDeviceParameter RespawnParameter => new WaveDeviceParameter(RespawnKey, "재출고",
        "하역장 출발대면 '자동 재출고'로 둡니다. 이 도크가 낸 빈 광차가 하역 단말기 승강기로 거둬지면 화물 목표가 남은 동안 새 빈 광차를 저절로 조립합니다(부서진 광차는 상호작용으로 재조립).",
        RespawnOptions, respawnDefault);

    // 적재 호퍼는 던전 목표 슬롯에 서고 배치 설정을 받지 않는다(완충기 방향은 레일 끝을 보고 스스로 고른다).
    public WaveDeviceParameter[] PropParameters => IsHopper ? System.Array.Empty<WaveDeviceParameter>() : new[] { SideParameter, CargoParameter, RespawnParameter };

    public void ApplyPropSettings(WaveDeviceSetting[] overrides)
    {
        overrides ??= WaveDeviceSettings.None;
        side = Mathf.Clamp(Mathf.RoundToInt(WaveDeviceSettings.Value(overrides, SideParameter)), 0, 1);
        cargo = Mathf.RoundToInt(WaveDeviceSettings.Value(overrides, CargoParameter)) == 0;
        respawn = Mathf.RoundToInt(WaveDeviceSettings.Value(overrides, RespawnParameter)) == 1;
        if (mirror != null) mirror.localScale = new Vector3(side == 0 ? 1f : -1f, 1f, 1f);
        if (Application.isPlaying && registered) MineRailNetwork.MarkDirty();
    }

    public bool TryGetPropRange(WaveDeviceSetting[] overrides, out WaveDeviceRange range)
    {
        range = default;
        return false;
    }

    /// <summary>편집기·검사용: 이 설정의 완충기 바닥선(루트 기준 로컬)과 출발 방향(+1 오른쪽·−1 왼쪽). 실행 상태에 기대지 않는다.</summary>
    public Vector2 StopLocal(WaveDeviceSetting[] overrides, out int departDirection)
    {
        int s = Mathf.Clamp(Mathf.RoundToInt(WaveDeviceSettings.Value(overrides ?? WaveDeviceSettings.None, SideParameter)), 0, 1);
        departDirection = s == 0 ? 1 : -1;
        return new Vector2(s == 0 ? bufferLocal.x : -bufferLocal.x, bufferLocal.y);
    }

    // ── 수명 ─────────────────────────────

    public void OnPropSpawned(DungeonProp prop)
    {
        live = true;
        // 폐광 3차: 실행 중에 받은 역할·휴면·무한 호퍼는 대여마다 처음부터(목표가 다시 정한다).
        roleAssigned = false;
        dormant = false;
        callAssembly = false;
        loopHopper = false;
        loopAccepts = null;
        Calls = 0;
        spawnedOnce = false;
        rebuildClock = -1f;
        warnClock = 0f;
        Rebuilds = 0;
        cart = null;
        wreck = null;
        awaitingRebuild = false;
        // 목표 배정은 풀에서 꺼낸 뒤 세운 쪽이 채운다(던전 목표 슬롯이 아니면 −1 그대로).
        RoomId = Slot = Index = -1;
        delivered = false;
        sideResolved = false;
        respawnClock = -1f;
        cargoTaken = false;
        Loads = 0;
        recheckClock = 0f;
        ClearLoading();
        if (hopperGate != null && !gateCached) { gateHome = hopperGate.localRotation; gateCached = true; }
        if (hopperChute != null && !chuteCached) { chuteHome = hopperChute.localPosition; chuteCached = true; }
        if (gateSlider != null && !sliderCached) { sliderHome = gateSlider.localPosition; sliderCached = true; }
        chuteShift = 0f;
        SetGate(0f);
        if (oreStream != null) oreStream.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        host = DungeonFacilityHost.Current as IMineCartDockHost;
        assemblyLamp ??= new FacilityLights(assemblyLights);
        statusLamp ??= new FacilityLights(statusLights);
        cargoLamp ??= new FacilityLights(cargoLights);
        SetAssembly(FinalArt ? 0f : .15f);
        cargoLamp.Set(IsHopper ? .8f : 0f);
        signalLamp ??= new FacilityLights(callSignal);
        signalLamp.Set(0f);
        SetStageArt(0);
        Register();
    }

    public void OnPropReturning(DungeonProp prop)
    {
        live = false;
        Unregister();
        Watch(cart, false);
        cartEntity = null;
        // 싣던 광차가 아직 이 자리(풀 반납 전)에 있으면 적재만 거둔다(화물은 싣지 않는다 — 던전은 방을 떠날 때 기록이 광차를 먼저 보관한다).
        if (LoadingAlive) loadingCart.CancelLoading();
        ClearLoading();
        WatchCarrier(carrier, false);
        if (host == null)
        {
            ReturnCart(ref cart, cartLease);
            ReturnCart(ref wreck, wreckLease);
        }
        else { cart = null; wreck = null; }   // 던전: 광차·잔해는 기록(MineCartFleet)이 거둔다
        // 폐광 3차(D70): 조립 중에 방을 떠나면 조립을 지운다(광차를 내지 않는다 — 휴면·파손 그대로). 소환 도크면 기록에 취소를 알린다.
        bool cancelled = rebuildClock >= 0f && IsSummon;
        rebuildClock = -1f;
        callAssembly = false;
        if (cancelled) NotifySummonStage();
        loopAccepts = null;
        host = null;
        respawnClock = -1f;
    }

    /// <summary>던전 기록: 이 도크의 광차가 부서졌다(다른 방에서 부서졌다가 돌아온 경우 포함) — 재조립을 기다린다.</summary>
    public void MarkWrecked()
    {
        if (!live) return;
        cart = null;
        cartEntity = null;
        spawnedOnce = true;
        awaitingRebuild = true;
        dormant = false;
    }

    /// <summary>
    /// 던전 기록(폐광 3차 D73): 이 소환 도크의 빈 광차를 운송 전에 하역 단말기가 거뒀다 — 휴면으로 돌아가 '광차 호출'을 다시 기다린다.
    /// 소환 도크가 아니거나 퇴역(운송 완료)했으면 아무것도 하지 않는다.
    /// </summary>
    public void MarkDormant()
    {
        if (!live || !IsSummon || delivered) return;
        cart = null;
        cartEntity = null;
        spawnedOnce = true;
        awaitingRebuild = false;
        dormant = true;
    }

    /// <summary>
    /// 던전 기록(폐광 3차 — ClaimDock): 이 도크를 루프 소환 도크로 쓴다(역할은 목표가 놓을 때 정한다 — Prefab 필드가 아니다).
    /// 적재 호퍼에는 주지 않는다. 풀에서 다시 꺼내면 Prefab 역할로 돌아간다.
    /// </summary>
    public void AssignSummon()
    {
        if (!live || role == DockRole.Hopper) return;
        roleAssigned = true;
        assignedRole = DockRole.Summon;
        if (delivered) SetAssembly(0f);
    }

    /// <summary>
    /// 던전 기록(폐광 3차 — ClaimHopper): 이 호퍼를 루프 경유지로 쓴다(재고 없음 — D24). accepts는 서 있는 빈 광차에 실어도 되는지
    /// (배달하지 않은 소환 광차인지)를 답한다(null이면 모든 빈 광차). 적재 호퍼가 아니면 아무것도 하지 않는다.
    /// </summary>
    public void AssignLoopHopper(System.Func<MineCart, bool> accepts)
    {
        if (!live || !IsHopper) return;
        loopHopper = true;
        loopAccepts = accepts;
        cargoTaken = false;
    }

    /// <summary>던전 기록: 이 방에 되살린 이 도크의 광차를 표시·조회용으로 붙든다(폭발 처리는 기록이 한다).</summary>
    public void Adopt(MineCart restored)
    {
        if (!live || restored == null || !restored.TryGetComponent<WorldEntityBase>(out var entity)) return;
        cart = restored;
        cartEntity = entity as DungeonProp;
        cartLease = entity.PoolLease;
        spawnedOnce = true;
        awaitingRebuild = false;
        dormant = false;
    }

    private void OnDisable() => Unregister();

    private void Register()
    {
        if (registered) return;
        registered = true;
        MineRailNetwork.RegisterStop(this);
    }

    private void Unregister()
    {
        if (!registered) return;
        registered = false;
        MineRailNetwork.UnregisterStop(this);
    }

    private void Update()
    {
        if (!live) return;
        float dt = Time.deltaTime;
        clock += dt;
        // 목표 도크는 광차를 내든 안 내든(다른 방에 있음·부서짐) 먼저 완충기 방향을 정한다 — 정하지 않으면 레일 끝이 이 도크에 붙지 않아
        // 돌아오는 광차가 끊긴 끝처럼 날아간다. 적재 호퍼는 목표 슬롯이 아니어도(편집기 배치) 레일 끝을 보고 정한다(배치 설정이 없다).
        if ((IsObjective || IsHopper) && !sideResolved) ResolveObjectiveSide();
        if (IsHopper) { TickHopper(dt); return; }
        if (!spawnedOnce) ClaimOrSpawn();
        if (respawnClock >= 0f)
        {
            respawnClock += dt;
            SetAssembly(FinalArt ? 0f : Mathf.Lerp(.15f, .5f, Mathf.PingPong(respawnClock * 3f, 1f)));
            if (respawnClock >= respawnDelay)
            {
                respawnClock = -1f;
                StartAssembly(true);
            }
        }
        if (wreck != null)
        {
            wreckClock += dt;
            if (wreckClock >= wreckTime) ReturnCart(ref wreck, wreckLease);
        }
        if (rebuildClock >= 0f)
        {
            rebuildClock += dt;
            SetAssembly(FinalArt ? Mathf.Sin(Mathf.PI * Mathf.Clamp01(rebuildClock / rebuildTime)) : Mathf.Lerp(.3f, 1f, Mathf.PingPong(rebuildClock * 6f, 1f)));
            if (rebuildClock >= rebuildTime)
            {
                rebuildClock = -1f;
                bool called = callAssembly;
                if (TrySpawn(true))
                {
                    awaitingRebuild = false;
                    dormant = false;
                    // 폐광 3차: 호출로 낸 광차는 '처음 세움'(rebuilt false — 기록이 없으면 이때 새 기록), 재조립·자동 재출고는 기존처럼 true.
                    host?.DockSpawnedCart(this, cart, !called);
                    if (called) Calls++;
                    else Rebuilds++;
                    // 정박 효과(D69): 호출·재조립 모두 기존 완료 불꽃 묶음·완료 피드백을 그대로 쓴다(컷씬 요소 없음).
                    FacilityFeedback.Burst(assemblySparks, 24);
                    if (rebuildDoneFeedback != null) DungeonPropFeedback.Play(rebuildDoneFeedback, StopPoint + Vector2.up, Quaternion.identity);
                }
                SetAssembly(FinalArt ? 0f : .15f);
                // 조립이 끝났다(광차를 냈거나 레일 끝을 찾지 못해 이전 단계로 남음) — 소환 도크면 기록에 알린다.
                if (IsSummon) NotifySummonStage();
            }
        }
        // 상태 표시등: 대기 흰색, 부서짐 = 붉은 점멸 대신 밝기 맥동(색은 Prefab 재질 — 붉은 표시등).
        // 던전에서 광차가 다른 방에 나가 있으면 어둡게 두고, 운송을 마친 도크는 더 어둡게(할 일 끝) 둔다.
        // 폐광 3차 소환 도크: 퇴역 = 꺼진 장치(0), 휴면 = 느린 맥동(호출할 수 있음 — 판단값, 최종 표시는 아트 단계).
        bool away = host != null && spawnedOnce && !awaitingRebuild && !CartAlive;
        if (FinalArt)
        {
            // 최종 아트: 몸체 단계 교체(퇴역 > 조립 > 대기), 호출 신호는 조립 동안 2.5Hz 점멸. 소환 도크 상태등은 휴면(호출 대기)일 때만 × .35(운행·퇴역 끔).
            bool assembling = rebuildClock >= 0f;
            SetStageArt(delivered ? 2 : assembling ? 1 : 0);
            signalLamp?.Set(assembling ? (Mathf.Repeat(clock, .4f) < .2f ? 1f : .15f) : 0f);
        }
        if (FinalArt && IsSummon)
            statusLamp?.Set(NeedsCall ? .35f : 0f);
        else if (IsSummon && (delivered || NeedsCall))
            statusLamp?.Set(delivered ? 0f : Mathf.Lerp(.3f, .7f, Mathf.PingPong(clock * .8f, 1f)));
        else statusLamp?.Set(NeedsRebuild ? (Mathf.Repeat(clock, .6f) < .3f ? 1f : .2f) : delivered ? .1f : away ? .25f : .55f);
    }

    // 던전이면 기록에 먼저 묻는다(다른 곳에 있거나 부서졌으면 내지 않는다). 기록이 없거나 던전 밖이면 광차를 낸다.
    private void ClaimOrSpawn()
    {
        var claim = host != null ? host.ClaimDock(this) : MineDockClaim.Spawn;
        if (claim == MineDockClaim.Away) { spawnedOnce = true; awaitingRebuild = false; return; }
        if (claim == MineDockClaim.Wrecked) { spawnedOnce = true; awaitingRebuild = true; return; }
        // 폐광 3차(D14·D73): 소환 도크 휴면 — 광차를 내지 않고 '광차 호출'을 기다린다.
        if (claim == MineDockClaim.Dormant) { spawnedOnce = true; awaitingRebuild = false; dormant = true; return; }
        if (TrySpawn(false)) host?.DockSpawnedCart(this, cart, false);
    }

    // ── 자동 재출고(하역장 출발대 — 2차 재설계) ─────────────────────────────

    /// <summary>
    /// 자동 재출고 차고: 낸 빈 광차가 하역 단말기 승강기로 거둬졌다(던전은 기록이, 던전 밖은 이 도크가 광차의 Retired를 받아 부른다).
    /// 화물 목표가 남았으면 respawnDelay초 뒤 상호작용 없이 조립을 시작한다. 시작했으면 true(자동 재출고가 아니거나 낼 때가 아니면 false — 대기도 열지 않는다).
    /// </summary>
    public bool BeginAutoRespawn()
    {
        if (!live || !AutoRespawn || delivered || rebuildClock >= 0f || respawnClock >= 0f || CartAlive) return false;
        awaitingRebuild = false;
        spawnedOnce = true;
        cart = null;
        cartEntity = null;
        var hopperHost = HopperHost;
        if (hopperHost != null && !hopperHost.WantsEmptyCarts) return false;
        respawnClock = 0f;
        return true;
    }

    // 조립 연출을 시작한다(재조립 상호작용·자동 재출고·광차 호출 공통 — 끝나면 Update가 광차를 세운다). auto = 자동 재출고, call = 광차 호출(폐광 3차).
    private void StartAssembly(bool auto, bool call = false)
    {
        AutoAssembly = auto;
        callAssembly = call;
        ReturnCart(ref wreck, wreckLease);
        rebuildClock = 0f;
        FacilityFeedback.Burst(assemblySparks, 16);
        if (rebuildStartFeedback != null) DungeonPropFeedback.Play(rebuildStartFeedback, StopPoint + Vector2.up, Quaternion.identity);
        if (IsSummon) NotifySummonStage();
    }

    // 소환 도크 단계 변화를 던전에 알린다(IMineSummonHost — 던전 밖이면 접점이 없어 아무것도 하지 않는다). 구독자 예외는 도크 동작을 끊지 않는다.
    private void NotifySummonStage()
    {
        var summonHost = SummonHost;
        if (summonHost == null) return;
        try { summonHost.SummonStageChanged(this); }
        catch (System.Exception e) { Debug.LogException(e, this); }
    }

    // ── 적재 호퍼(2차 재설계) ─────────────────────────────

    private void TickHopper(float dt)
    {
        if (!spawnedOnce)
        {
            // 목표 배정(RoomId·Slot·Index·완료)은 풀에서 꺼낸 뒤 세운 쪽이 채우므로 첫 Update에서 묻는다.
            spawnedOnce = true;
            var hopperHost = HopperHost;
            if (hopperHost != null && hopperHost.ClaimHopper(this) && !delivered) cargoTaken = true;
        }
        if (loadClock >= 0f) TickLoading(dt);
        else if (HasCargoToLoad) RecheckParked(dt);
        // 화물 표시등: 화물 있음 = 밝음(적재 중 맥동), 실려 나감 = 흐림, 운송 완료 = 꺼짐. 상태 표시등은 차고와 같은 밝기 단계.
        // 루프 경유지 호퍼는 재고가 없어(D24) 실려 나감이 없다 — 늘 '화물 있음'(적재 중 맥동)으로 보인다.
        float cargoLevel = delivered ? 0f : cargoTaken ? .15f : loadClock >= 0f ? Mathf.Lerp(.55f, 1f, Mathf.PingPong(loadClock * 5f, 1f)) : .8f;
        cargoLamp?.Set(cargoLevel);
        statusLamp?.Set(delivered ? .1f : cargoTaken ? .25f : .55f);
        SetStageArt(loadClock >= 0f ? 1 : 0);
    }

    // 조립 발광(assemblyLights)과 최종 아트 조립 틀 몸체 알파(assemblyFrame)를 같은 밝기로 맞춘다.
    private void SetAssembly(float level)
    {
        assemblyLamp?.Set(level);
        for (int i = 0; i < assemblyFrame.Length; i++)
        {
            var frame = assemblyFrame[i];
            if (frame == null) continue;
            frame.enabled = level > .02f;
            var tint = frame.color;
            tint.a = Mathf.Clamp01(level);
            frame.color = tint;
        }
    }

    // 최종 아트 몸체·발광 그림 단계(MineArtSprite — 통째로 교체).
    private void SetStageArt(int state)
    {
        for (int i = 0; i < stageArt.Length; i++) if (stageArt[i] != null) stageArt[i].State = state;
    }

    // 빈 광차가 이 완충기 앞에 서면 싣기 시작한다(정차·빈 차·부서지지 않음).
    // 루프 경유지 호퍼는 기록이 넘긴 판정(배달하지 않은 소환 광차인지)을 통과한 광차에만 싣는다.
    private bool TryLoad(MineCart arrived)
    {
        if (!HasCargoToLoad || loadClock >= 0f || arrived == null || !arrived.Usable || arrived.HasCargo || arrived.Mode != MineCart.State.Parked) return false;
        if (loopHopper && loopAccepts != null && !loopAccepts(arrived)) return false;
        if (!arrived.BeginLoading()) return false;
        loadingCart = arrived;
        loadingEntity = arrived.GetComponent<WorldEntityBase>();
        loadingLease = loadingEntity != null ? loadingEntity.PoolLease : 0u;
        loadClock = 0f;
        // 슈트 수레가 갈 자리 = 광석 통 입구(방향 무관 — 설계 A3 3.3.5). 광석은 문이 다 열린 뒤(수레 도착) 쏟아진다(TickLoading).
        chuteShift = hopperChute != null && hopperChute.parent != null && chuteCached ? hopperChute.parent.InverseTransformPoint(arrived.CargoPoint).x - chuteHome.x : 0f;
        if (oreStream != null && hopperChute == null) oreStream.Play(true);
        if (loadStartFeedback != null) DungeonPropFeedback.Play(loadStartFeedback, arrived.CargoPoint, Quaternion.identity);   // 폐광 3차 G8: 광석 통 입구
        return true;
    }

    // 슈트 문: 앞 20% 열림 → 유지 → 뒤 25% 닫힘(회전만). 다 되면 화물을 싣는다. 그 사이 광차가 부서지거나 거둬지면 그만둔다(화물은 호퍼에 남는다).
    private void TickLoading(float dt)
    {
        if (!LoadingAlive || !loadingCart.Loading || loadingCart.Mode != MineCart.State.Parked)
        {
            if (LoadingAlive) loadingCart.CancelLoading();
            ClearLoading();
            return;
        }
        loadClock += dt;
        float t = Mathf.Clamp01(loadClock / loadTime);
        SetGate(t < .2f ? Mathf.SmoothStep(0f, 1f, t / .2f) : t > .75f ? Mathf.SmoothStep(1f, 0f, (t - .75f) / .25f) : 1f);
        // 슈트 수레가 있으면 문이 다 열린 동안(20~75%)만 광석을 쏟는다 — 옮겨 가는 동안 흘리지 않는다.
        if (hopperChute != null && oreStream != null)
        {
            bool pour = t >= .2f && t <= .75f;
            if (pour && !oreStream.isEmitting) oreStream.Play(true);
            else if (!pour && oreStream.isEmitting) oreStream.Stop(true, ParticleSystemStopBehavior.StopEmitting);
        }
        if (t < 1f) return;
        var target = loadingCart;
        ClearLoading();
        if (!target.FinishLoading(RoomId, Slot, Index)) return;
        if (!loopHopper) cargoTaken = true;   // 루프 경유지 호퍼는 재고가 없다(D24) — 다음 소환 광차에도 싣는다
        Loads++;
        if (host == null) WatchCarrier(target, true);   // 던전은 기록이 화물 출처를 적고 되돌린다
        if (loadDoneFeedback != null) DungeonPropFeedback.Play(loadDoneFeedback, target.CargoPoint, Quaternion.identity);
    }

    // 던전 밖(편집기 시험 배치): 실어 보낸 광차가 부서지면 화물이 돌아오고, 하역하면 운송 완료 모습이 된다(던전은 기록이 맡는다).
    // 풀에서 다시 쓰인 광차의 알림은 대여 번호로 걸러 낸다.
    private MineCart carrier;
    private WorldEntityBase carrierEntity;
    private uint carrierLease;

    private void WatchCarrier(MineCart target, bool on)
    {
        if (target == null) return;
        target.Exploded -= OnCarrierExploded;
        target.CargoUnloaded -= OnCarrierUnloaded;
        if (!on) { if (target == carrier) { carrier = null; carrierEntity = null; carrierLease = 0u; } return; }
        carrier = target;
        carrierEntity = target.GetComponent<WorldEntityBase>();
        carrierLease = carrierEntity != null ? carrierEntity.PoolLease : 0u;
        target.Exploded += OnCarrierExploded;
        target.CargoUnloaded += OnCarrierUnloaded;
    }

    private bool IsCarrier(MineCart target) => target != null && target == carrier && (carrierEntity == null || carrierEntity.PoolLease == carrierLease);

    private void OnCarrierExploded(MineCart target, string reason)
    {
        bool mine = IsCarrier(target);
        WatchCarrier(target, false);
        if (mine && live) ReturnCargo();
    }

    private void OnCarrierUnloaded(MineCart target)
    {
        bool mine = IsCarrier(target);
        WatchCarrier(target, false);
        if (mine && live) delivered = true;
    }

    private void ClearLoading()
    {
        loadingCart = null;
        loadingEntity = null;
        loadingLease = 0u;
        loadClock = -1f;
        SetGate(0f);
        if (oreStream != null && oreStream.isEmitting) oreStream.Stop(true, ParticleSystemStopBehavior.StopEmitting);
    }

    private void SetGate(float open)
    {
        gateOpen = Mathf.Clamp01(open);
        if (hopperGate != null && gateCached) hopperGate.localRotation = gateHome * Quaternion.Euler(0f, 0f, -hopperGateAngle * gateOpen);
        if (hopperChute != null && chuteCached) hopperChute.localPosition = chuteHome + Vector3.right * (chuteShift * gateOpen);   // 문과 함께 옮겨 감·돌아옴
        if (gateSlider != null && sliderCached) gateSlider.localPosition = sliderHome + Vector3.right * (gateSlide * gateOpen);
    }

    // 이 완충기 앞에 서 있는 빈 광차를 RecheckInterval초마다 찾는다(도착 알림이 다시 오지 않는 경우 — 방을 다시 세워 정차 자리에 되살린 광차,
    // 부서진 광차의 화물이 돌아와 다시 실을 수 있게 된 경우).
    private void RecheckParked(float dt)
    {
        recheckClock += dt;
        if (recheckClock < RecheckInterval) return;
        recheckClock = 0f;
        foreach (var parked in MineCart.Active)
        {
            if (parked == null || !parked.Usable || parked.Mode != MineCart.State.Parked || parked.HasCargo || parked.Loading) continue;
            if (!MineRailNetwork.DistanceToStop(parked.Cursor, 0, .5f, out _, out var stop) || !ReferenceEquals(stop, this)) continue;
            if (TryLoad(parked)) return;
        }
    }

    // 레일 망에서 이 도크의 끝을 찾아 광차를 세운다. 끝이 아직 없으면(같은 방 레일이 세워지기 전) 다음 프레임에 다시 본다.
    private bool TrySpawn(bool rebuilt)
    {
        if (cartPrefab == null || WorldEntityPool.Instance == null) return false;
        if (!TryFindStart(out var start))
        {
            warnClock += Time.deltaTime;
            if (warnClock > 1f && warnClock - Time.deltaTime <= 1f)
                Debug.LogWarning($"[PropMineCartDock] {name}: 완충기 자리 {StopPoint}에서 {MineRailNetwork.StopTolerance}칸 안에 레일 막다른 끝이 없어 광차를 세우지 못했습니다.", this);
            return false;
        }
        Vector2 at = start.Position;
        var entity = WorldEntityPool.Instance.Spawn(cartPrefab, new Vector3(at.x, at.y, transform.position.z), Quaternion.identity);
        if (entity == null || !entity.TryGetComponent<MineCart>(out var spawned))
        {
            if (entity != null) entity.ForceReturnToPool();
            return false;
        }
        cart = spawned;
        cartEntity = entity;
        cartLease = entity.PoolLease;
        cart.Place(this, start, LoadsCargo);
        if (host == null) Watch(cart, true);   // 던전이면 기록이 폭발·하역·회수를 받는다
        spawnedOnce = true;
        return true;
    }

    // 목표로 선 화물 도크는 배치 설정(dockSide)이 없다: 지금 방향 → 반대 방향 순서로 완충기 바닥선 StopTolerance 안에
    // 레일 막다른 끝이 있는 쪽을 완충기로 고른다. 어느 쪽에도 없으면(레일이 아직 서지 않음) 다음 프레임에 다시 본다(계속 없으면 TrySpawn이 경고한다).
    private void ResolveObjectiveSide()
    {
        for (int i = 0; i < 2; i++)
        {
            int candidate = i == 0 ? side : 1 - side;
            if (!MineRailNetwork.HasDeadEndNear(StopPointFor(candidate), MineRailNetwork.StopTolerance, this)) continue;
            sideResolved = true;
            if (candidate == side) return;
            side = candidate;
            if (mirror != null) mirror.localScale = new Vector3(side == 0 ? 1f : -1f, 1f, 1f);
            if (registered) MineRailNetwork.MarkDirty();
            return;
        }
    }

    // 이 도크의 막다른 끝(레일 망이 이 장치를 붙인 마디)에서 안쪽으로 StopGap 들어간 자리, 진행 방향 = 끝에서 멀어지는 쪽.
    private bool TryFindStart(out MineRailCursor start)
    {
        if (!MineRailNetwork.TryFindStop(this, out _, out start)) return false;
        start.Distance = Mathf.Clamp(start.Distance + start.Direction * stopGap, 0f, start.Track.Length);
        return true;
    }

    // 던전 밖: 이 도크가 낸 광차의 폭발·하역·승강기 회수를 직접 받는다(풀로 돌아간 광차에 구독을 남기지 않는다).
    private void Watch(MineCart target, bool on)
    {
        if (target == null) return;
        target.Exploded -= OnCartExploded;
        target.CargoUnloaded -= OnCartUnloaded;
        target.Retired -= OnCartRetired;
        if (!on) return;
        target.Exploded += OnCartExploded;
        target.CargoUnloaded += OnCartUnloaded;
        target.Retired += OnCartRetired;
    }

    private void OnCartUnloaded(MineCart unloaded)
    {
        // 운송을 마쳤다 — 새 광차를 내지 않는다. 자동 재출고 차고(하역장 출발대)는 호퍼에서 실은 화물을 나를 뿐이라 계속 낸다.
        if (unloaded == cart && !AutoRespawn) delivered = true;
    }

    // 하역 단말기 승강기가 이 광차를 거뒀다(풀 반납은 단말기가 한다). 자동 재출고 차고면 새 빈 광차를 조립한다.
    private void OnCartRetired(MineCart retired)
    {
        Watch(retired, false);
        if (retired != cart) return;
        cart = null;
        cartEntity = null;
        if (AutoRespawn) BeginAutoRespawn();
    }

    private void OnCartExploded(MineCart exploded, string reason)
    {
        Watch(exploded, false);
        if (exploded != cart) return;
        // 잔해는 폭발 연출이 끝난 뒤 풀로 돌려보낸다(다른 잔해가 남아 있으면 먼저 돌려보낸다).
        ReturnCart(ref wreck, wreckLease);
        wreck = cart;
        wreckLease = cartLease;
        wreckClock = 0f;
        cart = null;
        cartEntity = null;
    }

    private static void ReturnCart(ref MineCart target, uint lease)
    {
        var entity = target != null ? target.GetComponent<WorldEntityBase>() : null;
        target = null;
        if (entity != null && entity.PoolLease == lease && entity.gameObject.activeSelf) entity.ForceReturnToPool();
    }

    // ── 재조립·광차 호출(상호작용) ─────────────────────────────

    // 소환 도크는 같은 상호작용 지점으로 '광차 호출'(휴면)과 재조립(파손)을 받는다. 퇴역·조립 중이면 둘 다 닫힌다.
    public bool ShowFacilityHint(PlayerController player, FacilityInteractPoint point)
        => (NeedsCall || NeedsRebuild) && FacilityAccess.CanUse(player, FacilityUse.Anytime) && player.IsGrounded;

    public void FacilityInteract(PlayerController player, FacilityInteractPoint point)
    {
        bool ok = NeedsCall ? TryCall(player) : TryRebuild(player);
        if (!ok) point?.Reject();
    }

    /// <summary>
    /// 폐광 3차(6차 D14·D70): 휴면 소환 도크에서 '광차 호출'을 시작한다(상호작용 키와 같은 경로, 검사에서도 쓴다).
    /// rebuildTime초 제자리 조립 뒤 빈 광차를 세운다. 지금 할 수 없으면(휴면이 아님·조립 중·퇴역·소환 도크 아님) false.
    /// </summary>
    public bool TryCall(PlayerController player)
    {
        if (!NeedsCall) return false;
        if (player != null && !FacilityAccess.CanUse(player, FacilityUse.Anytime)) return false;
        StartAssembly(false, true);
        return true;
    }

    /// <summary>재조립을 시작한다(상호작용 키와 같은 경로, 검사에서도 쓴다). 지금 할 수 없으면 false.</summary>
    public bool TryRebuild(PlayerController player)
    {
        if (!NeedsRebuild) return false;
        if (player != null && !FacilityAccess.CanUse(player, FacilityUse.Anytime)) return false;
        StartAssembly(false);
        return true;
    }
}
