using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 폐광 광차(2026-12-08 광차 P2). 레일 위를 달리는 체력 있는 운반차로, 도크(PropMineCartDock)가 풀에서 내고 부서지면 다시 조립한다.
/// - 이동(AGENTS 물리 규칙): CharacterController2D. 매 물리 틱 CalculateVelocity가 '레일 위 목표 점 − 지금 자리' ÷ dt를 속도로 내고,
///   기존 FixedUpdate가 RaycastMotor2D.Move로 옮긴다(위치 직접 대입·Physics2D 직접 질의 없음 — 범퍼는 모터의 OverlapAttackBox).
/// - 상태: Docked(도크 대기) → Running(레일) ↔ Airborne(점프대·끊긴 레일의 포물선 — 레일에 위에서 내려앉으면 다시 Running)
///   → Parked(장치가 붙은 막다른 끝) / Destroyed. 던전 방 넘기기(P2 2단계): 출입구 포트 끝 = Transit(연출이 붙잡음),
///   다음 방 터널·되돌아온 방 = Waiting(Player가 들어오면 이어 달림). 하역을 마친 빈 광차는 하역 단말기 승강기가 Lowering으로 내려 거둔다
///   (사용자 결정 2026-12-08 '승강기로 내려 거둠' — 외형만 내려가고 탑승·적 조준·피해 대상에서 빠진다. 바닥에 닿으면 Retired를 알린다).
/// - 방 넘기기 순간이동(WarpTo)은 화면이 가려진 방 교체 순간에만 Transform을 한 번 옮긴다(PlayerController.ResetPlayerPosition·풀 생성과 같은 예외).
/// - 적의 조준점(AimPoint, 차체 가운데): 습격 적의 EnemyController.TargetOverride가 가리킨다. 부서지면 꺼서 EnemyTargeting.TargetOf가 Player로 돌아간다.
/// - 풀에서 나와 있는 광차 목록(Active): 던전 방 기록이 방을 떠날 때 남은 광차를 거두는 데 쓴다(새는 개체 방지).
/// - 폭발(사용자 요청 '플랫폼 같은 물체에 부딪히면 즉시 폭발'): 모터가 옆으로 막힘(OnWallHit), 공중에서 레일 아닌 곳에 내려앉음(OnLanded),
///   목표 자리보다 CrashTolerance칸 넘게 밀림(위·아래로 막힘 포함), 체력 0, 출발 높이보다 fallLimit칸 아래로 떨어짐.
/// - 속도(2026-12-09 2차 재설계 '지하 금고 광차' — 롤러코스터): 모터는 평지 순항 속도 maxSpeed(경로 크레인 24보다 느림)까지 accelTime초에 올리고,
///   레일 기울기 중력(slopeAccel × sin θ)이 내리막에서 topSpeed까지 더 가속·오르막에서 감속한다. 순항을 넘은 속도는 overspeedDrag로 순항으로 돌아오고,
///   오르막에서도 모터가 minRunSpeed는 지킨다(멈춰 뒤로 굴러가지 않는다). 갈림길에서는 탑승자의 ↑/↓(LaneInput)로 갈래를 고른다(MineRailNetwork).
/// - 방향 전환(사용자 결정 2026-12-09 '반대 방향키 유지' — 12-08 '후진·정지 불가'를 대체): 탑승자가 진행 반대쪽 방향키를 누르고 있으면(SteerInput —
///   MineCartRide가 짧은 누름은 거른다) reverseBrake로 멈춘 뒤 진행 부호를 뒤집어 반대로 출발한다. 떼면 원래 방향 순항으로 돌아간다.
/// - 적재(2차 재설계 '빈 광차로 왕복'): 적재 호퍼(PropMineCartDock 호퍼 역할)가 정차한 빈 광차에 화물을 싣는 동안(Loading) 출발하지 않고,
///   다 실으면 화물 출처(호퍼의 방·슬롯·진행 번호)와 함께 CargoLoaded를 알린다.
/// - 같은 레일 광차(사용자 결정 2026-12-08): 같은 방향이거나 서 있는 광차가 앞에 있으면 그 뒤 followGap에서 서도록 감속해 줄을 서고(Held — 상태는 Running,
///   길이 열리면 스스로 다시 달린다), 마주 달려오는 광차(Running — 줄 서서 멈춘 경우 포함)와는 contactGap 안에서 부딪혀 둘 다 폭발한다('정면 충돌').
/// - 체력: 자식 ServerHealth(Player 층 트리거 — 차체 전체, 레일 위 0.05~1.45) → IServerDamageSink. EnemyAttackTargets.Accepts가 ServerHealth를 받으므로
///   적의 탄·레이저·근접·몸통 접촉이 수정 없이 광차를 맞힌다. Player 무기는 Enemy 층만 때려 광차를 맞히지 않는다. 점프대 감지(Player 층)도 이 상자를 본다.
///   환경 함정(가시·톱날·피스톤·증기·낙석·분쇄 구덩이·환경 레이저)은 WaveTrapDamage.TargetOf로 이 상자를 찾아 피해량 × trapDamageScale을
///   같은 함정 기준 ServerHealth.ContactInterval마다 한 번 준다(P2 3단계).
/// - 모터 몸통(col): 피격 상자와 따로 둔 트리거(Ignore Raycast 층 — 다른 질의에 잡히지 않는다). 레일 위 0.45~1.3·폭 2.3이라
///   바닥 바로 위를 달려도 바닥에 닿지 않고, 완만한 경사로(약 20° 이하)는 아래 지형에 걸리지 않는다. 더 가파른 경사는 아래 1칸을 비운다(편집기 통과 띠).
/// - 파괴 Prop: 진행 방향 범퍼 상자 안의 DestructibleProp을 부순다(사용자 요청). 적은 들이받지 않는다.
/// - 외형은 구 로비 광차(MineCartTransitCar — 바퀴 회전·전조등·발광선·불꽃)를 그대로 쓴다. 차체는 레일 기울기로 돌기만 하고(늘이지 않는다),
///   진행 방향은 좌우 거울(±1)로 바꾼다(CharacterController2D의 facing과 같은 방식).
/// </summary>
[DisallowMultipleComponent]
[DefaultExecutionOrder(-60)]   // Player(0)보다 먼저 움직인다 — 탑승 구속 이동(MineCartRide, −55)이 같은 틱에 광차를 따라간다.
public sealed class MineCart : CharacterController2D, IDungeonPropPart, IServerDamageSink
{
    public enum State { Docked, Running, Airborne, Parked, Destroyed, Transit, Waiting, Lowering }

    /// <summary>레일 위에서 목표 자리와 실제 자리의 허용 차이(칸). 넘으면 무언가에 막힌 것으로 보고 폭발한다.</summary>
    public const float CrashTolerance = .08f;
    /// <summary>마주 달려오는 광차끼리 부딪힌 폭발 원인.</summary>
    public const string HeadOnReason = "정면 충돌";
    // 줄 서기로 줄인 속력이 이보다 낮으면 멈춰 선 것으로 본다(칸/초).
    private const float HoldSpeed = .05f;

    private static readonly List<MineCart> active = new List<MineCart>();
    /// <summary>풀에서 나와 있는 광차(잔해 포함 — 풀로 돌아가면 빠진다).</summary>
    public static IReadOnlyList<MineCart> Active => active;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetActive() => active.Clear();

    [Header("주행(2차 재설계 — 롤러코스터)")]
    [SerializeField, Min(1f), Tooltip("순항 속도(칸/초 — 평지에서 모터가 맞추는 속도). 경로 크레인 24보다 느리게(사용자 요청).")] private float maxSpeed = 18f;
    [SerializeField, Min(1f), Tooltip("최고 속도(칸/초 — 내리막 중력 가속의 상한).")] private float topSpeed = 32f;
    [SerializeField, Min(.1f), Tooltip("정지에서 순항 속도까지 모터만으로 걸리는 시간(초).")] private float accelTime = 2.5f;
    [SerializeField, Min(0f), Tooltip("출발 직후 속도(칸/초).")] private float departSpeed = 2.5f;
    [SerializeField, Min(0f), Tooltip("레일 기울기 중력(칸/초² × sin θ, 내리막 +·오르막 −) — 롤러코스터 가감속.")] private float slopeAccel = 28f;
    [SerializeField, Min(0f), Tooltip("순항 속도를 넘은 만큼을 초당 이 비율로 줄인다(내리막에서 붙은 속도가 평지에서 순항으로 돌아온다).")] private float overspeedDrag = .9f;
    [SerializeField, Min(0f), Tooltip("오르막에서도 모터가 지키는 최저 속도(칸/초 — 멈춰 뒤로 굴러가지 않는다).")] private float minRunSpeed = 8f;
    [SerializeField, Min(1f), Tooltip("방향 전환 제동(칸/초², 사용자 결정 '반대 방향키 유지'). 45° 내리막 중력(약 20)보다 커서 어느 기울기에서도 선다.")] private float reverseBrake = 40f;
    [SerializeField, Min(0f), Tooltip("갈림길을 지날 때 잃는 속도 비율.")] private float junctionDrag = .04f;
    [SerializeField, Min(0f), Tooltip("파괴 Prop을 들이받을 때 잃는 속도 비율.")] private float breakDrag = .12f;
    [SerializeField, Min(1f), Tooltip("도크·하역 단말기 앞 감속(칸/초²). 순항 18칸/초에서 약 1.2초(내리막에서 더 빠르면 더 일찍 줄인다).")] private float brakeDecel = 14f;
    [SerializeField, Min(0f), Tooltip("정차 자리에 닿을 때의 최저 속도(칸/초).")] private float arriveSpeed = 1.5f;

    [Header("같은 레일 광차(사용자 결정 2026-12-08)")]
    [SerializeField, Min(1f), Tooltip("앞 광차 뒤에서 서는 간격(칸 — 원점 사이 레일 거리). 차체 길이 약 3칸 + 여유 0.6칸.")] private float followGap = 3.6f;
    [SerializeField, Min(.5f), Tooltip("마주 달려오는 광차끼리 원점 사이가 이 안이면 부딪힌 것(둘 다 폭발). 차체 앞끝끼리 닿는 거리 3칸보다 조금 짧게.")] private float contactGap = 2.9f;

    [Header("공중")]
    [SerializeField, Tooltip("공중 중력(칸/초²). Player 점프 높은 중력(−55)과 같게 둬 점프대 높이 표시가 광차에도 맞다.")] private float airGravity = -55f;
    [SerializeField, Min(1f)] private float maxFallSpeed = 42f;
    [SerializeField, Min(5f), Tooltip("출발 높이보다 이만큼 아래로 떨어지면 폭발(방 밖으로 빠진 경우).")] private float fallLimit = 60f;

    [Header("체력")]
    [SerializeField, Min(1f)] private float maxHealth = 300f;
    [SerializeField, Tooltip("피격 상자(Player 층 트리거 — 차체 전체). 모터 몸통(col)은 따로 둔다(비면 이 상자를 쓴다).")] private ServerHealth hurtbox;
    [SerializeField, Min(0f), Tooltip("환경 함정(가시·톱날·피스톤·증기·낙석·분쇄 구덩이·환경 레이저) 피해 배율(판단값). 함정 피해량 × 이 값을 같은 함정 기준 0.45초마다 한 번 받는다. 0이면 함정에 맞지 않는다.")]
    private float trapDamageScale = 3f;
    [SerializeField, Tooltip("체력 막대(맞은 뒤 잠시 보임).")] private GameObject healthBar;
    [SerializeField, Tooltip("체력 막대 채움(가로 비율 표시 — 기계 몸체가 아닌 표시기).")] private Transform healthFill;
    [SerializeField, Min(.1f)] private float healthBarShowTime = 2.5f;
    [SerializeField, Tooltip("적이 노리는 점(차체 가운데 — 레일 위 0.75). 비면 실행할 때 만든다.")] private Transform aimPoint;

    [Header("범퍼(파괴 Prop)")]
    [SerializeField] private Vector2 bumperOffset = new Vector2(1.3f, .7f);
    [SerializeField] private Vector2 bumperSize = new Vector2(.7f, 1.1f);
    [SerializeField] private LayerMask breakMask;

    [Header("외형")]
    [SerializeField, Tooltip("구 로비 광차 외형(바퀴·전조등·발광선·불꽃).")] private MineCartTransitCar view;
    [SerializeField, Tooltip("레일 기울기로 도는 차체 기준점(원점 = 바퀴 바닥 가운데).")] private Transform tilt;
    [SerializeField, Tooltip("좌우 거울로 진행 방향을 바꾸는 기준점.")] private Transform facing;
    [SerializeField, Tooltip("적재물(붉은 발광 화물 상자).")] private GameObject cargo;
    [SerializeField, Tooltip("폭발 때 숨기는 외형 묶음.")] private GameObject bodyVisual;
    [SerializeField, Min(0f)] private float tiltSpeed = 360f;

    [Header("효과(기존 효과 재사용)")]
    [SerializeField] private FeedbackDataSO explodeFeedback;
    [SerializeField] private FeedbackDataSO hitFeedback;
    [SerializeField] private FeedbackDataSO launchFeedback;
    [SerializeField] private FeedbackDataSO landFeedback;
    [SerializeField] private FeedbackDataSO junctionFeedback;
    [SerializeField] private FeedbackDataSO breakFeedback;
    [SerializeField, Tooltip("방향 전환 제동을 시작할 때(불꽃과 함께).")] private FeedbackDataSO brakeFeedback;
    [SerializeField, Tooltip("멈춰 진행 방향을 뒤집는 순간.")] private FeedbackDataSO reverseFeedback;
    [SerializeField] private ParticleSystem explosion;
    [SerializeField, Min(0)] private int explosionParticles = 60;
    [SerializeField] private SoundOptions rollLoop;

    private readonly FacilityLoopSound loop = new FacilityLoopSound();
    private readonly Collider2D[] bumperHits = new Collider2D[12];
    private MineRailCursor cursor;
    private int railVersion = -1;
    private Vector2 airVelocity;
    private Vector2 expected;
    private bool checkExpected;
    private float speed;
    private MineRailNetwork.Track launchTrack;
    private float launchDistance, launchClock;
    private float startY;
    private float hitClock = -1f, sparkPulse;
    private float resumeSpeed;
    private bool live;
    private bool held;
    private bool subscribed;
    private Vector3 facingHome;

    public State Mode { get; private set; } = State.Docked;
    public float Health { get; private set; }
    public float MaxHealth => maxHealth;
    /// <summary>환경 함정 피해 배율(피격 상자 ServerHealth.TrapDamageScale에 넣는 값).</summary>
    public float TrapDamageScale => trapDamageScale;
    public float Speed => Mode == State.Running ? speed : Mode == State.Airborne ? airVelocity.magnitude : 0f;
    /// <summary>순항 속도(칸/초 — 평지 모터 목표).</summary>
    public float MaxSpeed => maxSpeed;
    /// <summary>최고 속도(칸/초 — 내리막 중력 가속의 상한).</summary>
    public float TopSpeed => topSpeed;
    public bool HasCargo { get; private set; }
    /// <summary>지금 레일 자리(Running·Docked·Parked일 때 유효).</summary>
    public MineRailCursor Cursor => cursor;
    /// <summary>탑승자의 ↑/↓(+1·−1·0). MineCartRide가 매 프레임 넣는다(무인 광차는 0 = 곧은 갈래).</summary>
    public int LaneInput { get; set; }
    /// <summary>
    /// 탑승자가 누르고 있는 가로 방향(월드 +1 오른쪽·−1 왼쪽·0 없음 — 짧은 누름은 MineCartRide가 거른다). 진행 방향의 반대면 제동 → 멈춤 → 반대로 출발한다
    /// (사용자 결정 2026-12-09 '반대 방향키 유지'). 뒤집은 뒤에는 같은 입력이 진행 방향과 같아 더 제동하지 않는다. 무인 광차는 0.
    /// </summary>
    public int SteerInput { get; set; }
    /// <summary>방향 전환 제동 중인지.</summary>
    public bool Braking { get; private set; }
    /// <summary>적재 호퍼가 화물을 싣는 중인지(그동안 출발하지 않는다).</summary>
    public bool Loading { get; private set; }
    /// <summary>실은 화물의 출처(적재 호퍼의 방·목표 슬롯·진행 번호 — 화물이 없거나 출처가 없으면 −1).</summary>
    public int CargoRoom { get; private set; } = -1;
    public int CargoSlot { get; private set; } = -1;
    public int CargoIndex { get; private set; } = -1;
    /// <summary>
    /// 진행 방향의 가로 부호(+1 오른쪽·−1 왼쪽). 거의 수직인 레일에서는 마지막으로 바라본 쪽(Facing). 정차·도크 대기면 레일 자리 방향(정차는 막다른 끝 쪽).
    /// </summary>
    public int TravelSign => SignOf(cursor.IsValid ? cursor.Heading : Vector2.right * Facing);
    /// <summary>이 광차를 낸 도크(재조립 자리).</summary>
    public PropMineCartDock Dock { get; private set; }
    /// <summary>탑승·붙기·적 조준·피해 대상이 될 수 있는지(부서지지 않았고 승강기로 거두는 중이 아님).</summary>
    public bool Usable => live && Mode != State.Destroyed && Mode != State.Lowering;
    /// <summary>하역 단말기 승강기가 외형을 내린 깊이(칸 — Lowering일 때만, 검사용).</summary>
    public float LowerDepth { get; private set; }
    /// <summary>Player가 서는 차체 안쪽 바닥(월드).</summary>
    public Vector2 Deck => view != null ? (Vector2)transform.position + Vector2.up * view.DeckHeight : (Vector2)transform.position + Vector2.up * .55f;
    /// <summary>지금 월드 속도(칸/초). 하차 때 Player가 일부를 이어받는다.</summary>
    public Vector2 WorldVelocity => Mode == State.Airborne ? airVelocity : Mode == State.Running ? cursor.Heading * speed : Vector2.zero;
    /// <summary>레일 위 속력(칸/초) — 방 넘기기·기록이 이어받는다(Transit 중에도 들어간 속력을 갖고 있다).</summary>
    public float RailSpeed => Mode == State.Waiting ? resumeSpeed : speed;
    /// <summary>적이 노리는 점(부서지면 꺼진다).</summary>
    public Transform AimPoint => aimPoint;
    /// <summary>탑승·붙기·출발 대상이 될 수 있는 상태(터널 통과·대기·공중·부서짐이 아님).</summary>
    public bool Boardable => Usable && (Mode == State.Docked || Mode == State.Running || Mode == State.Parked);
    /// <summary>레일 위 자리를 차지하는지(같은 레일 줄 서기·정면 충돌 대상): 달림·정차·도크 대기·터널 대기·승강기 하강. 공중·터널 속(Transit)·부서짐은 아니다.</summary>
    public bool OnRail => live && cursor.IsValid
        && (Mode == State.Running || Mode == State.Parked || Mode == State.Docked || Mode == State.Waiting || Mode == State.Lowering);
    /// <summary>같은 레일 앞 광차 때문에 멈춰 서 있는지(줄 서기 — 상태는 Running 그대로, 길이 열리면 스스로 다시 달린다).</summary>
    public bool Held => Mode == State.Running && held;
    /// <summary>앞 광차 간격 설정값(칸, 검사·편집기용).</summary>
    public float FollowGap => followGap;
    /// <summary>정면 충돌 거리 설정값(칸, 검사용).</summary>
    public float ContactGap => contactGap;

    /// <summary>폭발했다(원인 문자열 — 검사용).</summary>
    public event Action<MineCart, string> Exploded;
    /// <summary>장치 끝에 닿아 멈췄다.</summary>
    public event Action<MineCart, IMineRailStop> Arrived;
    /// <summary>하역 단말기가 적재물을 내렸다(Unload — 팔이 화물을 잡은 순간). 던전 기록이 화물 목표를 채운다(P2 3단계).</summary>
    public event Action<MineCart> CargoUnloaded;
    /// <summary>하역 단말기 승강기가 이 빈 광차를 바닥까지 내려 거뒀다(FinishLowering). 던전 기록이 '거둠'으로 적고 풀로 돌려보낸다.</summary>
    public event Action<MineCart> Retired;
    /// <summary>적재 호퍼가 화물을 다 실었다(출처는 CargoRoom·CargoSlot·CargoIndex). 던전 기록이 화물 출처를 적는다(2차 재설계).</summary>
    public event Action<MineCart> CargoLoaded;

    // 검사용 기록
    public string LastExplosion { get; private set; } = string.Empty;
    public int Junctions { get; private set; }
    public int Launches { get; private set; }
    public int Landings { get; private set; }
    public int PropsBroken { get; private set; }
    public int PortalsEntered { get; private set; }
    public float PeakSpeed { get; private set; }
    public float DamageTaken { get; private set; }
    /// <summary>방향을 뒤집은 횟수(검사용).</summary>
    public int Reversals { get; private set; }

    protected override void Awake()
    {
        if (facing != null) facingHome = facing.localPosition;
        LockFacing = true;               // facingModel 없음 — 진행 방향은 facing 기준점을 직접 거울로 둔다
        IgnoreExternalForces = true;     // 넉백·컨베이어 등 외부 힘으로 레일을 벗어나지 않는다
        floorDetectionSpeedControl = false;
        Faction = Faction.Player;
        if (col == null && hurtbox != null) col = hurtbox.GetComponent<Collider2D>();
        if (col == null)
        {
            Debug.LogWarning($"[MineCart] {name}: 모터 몸통(피격 상자 Collider)이 없어 끈다.", this);
            enabled = false;
            return;
        }
        base.Awake();
        motor.SupportsOneWayPlatforms = false;
        motor.SupportsMovingPlatforms = false;
        if (aimPoint == null)
        {
            aimPoint = new GameObject("AimPoint").transform;
            aimPoint.SetParent(transform, false);
            aimPoint.localPosition = new Vector3(0f, .75f, 0f);
        }
        Subscribe(true);
        enabled = false;                 // 풀에서 꺼낼 때(OnPropSpawned) 켠다
    }

    private void OnDestroy()
    {
        active.Remove(this);
        Subscribe(false);
        loop.Stop();
    }

    private void Subscribe(bool on)
    {
        if (subscribed == on) return;
        subscribed = on;
        if (on) { OnWallHit += HandleWallHit; OnLanded += HandleLanded; }
        else { OnWallHit -= HandleWallHit; OnLanded -= HandleLanded; }
    }

    // ── 수명 ─────────────────────────────

    public void OnPropSpawned(DungeonProp prop)
    {
        live = true;
        if (!active.Contains(this)) active.Add(this);
        Mode = State.Docked;
        Health = maxHealth;
        Velocity = Vector2.zero;
        externalForce = Vector2.zero;
        airVelocity = Vector2.zero;
        speed = 0f;
        checkExpected = false;
        cursor = default;
        railVersion = -1;
        Dock = null;
        LaneInput = 0;
        SteerInput = 0;
        Braking = false;
        Loading = false;
        HasCargo = false;
        ClearCargoSource();
        hitClock = -1f;
        sparkPulse = 0f;
        resumeSpeed = 0f;
        LastExplosion = string.Empty;
        Junctions = Launches = Landings = PropsBroken = PortalsEntered = Reversals = 0;
        PeakSpeed = DamageTaken = 0f;
        startY = transform.position.y;
        if (bodyVisual != null) bodyVisual.SetActive(true);
        if (cargo != null) cargo.SetActive(false);
        if (healthBar != null) healthBar.SetActive(false);
        if (aimPoint != null) aimPoint.gameObject.SetActive(true);
        LowerDepth = 0f;
        held = false;
        if (facing != null) facing.localPosition = facingHome;   // 승강기로 내려갔던 외형을 제자리로(풀 재사용)
        if (hurtbox != null)
        {
            hurtbox.Sink = this;
            hurtbox.TrapDamageScale = trapDamageScale;
            hurtbox.ResetContacts();
            if (hurtbox.TryGetComponent<Collider2D>(out var box)) box.enabled = true;
        }
        if (view != null) { view.SetPowered(true, 0f); view.SetBraking(false); view.SetBeacons(false); view.SetSparks(0f); }
        SetFacing(1);
        if (tilt != null) tilt.localRotation = Quaternion.identity;
        enabled = motor != null;
    }

    public void OnPropReturning(DungeonProp prop)
    {
        live = false;
        active.Remove(this);
        Velocity = Vector2.zero;
        airVelocity = Vector2.zero;
        checkExpected = false;
        Dock = null;
        loop.Stop();
        if (hurtbox != null) hurtbox.Sink = null;
        if (aimPoint != null) aimPoint.gameObject.SetActive(false);
        if (Application.isPlaying) enabled = false;
    }

    /// <summary>도크가 광차를 레일 자리 start에 세운다(Docked). cargoLoaded면 적재물을 싣는다.</summary>
    public void Place(PropMineCartDock dock, MineRailCursor start, bool cargoLoaded)
    {
        Dock = dock;
        cursor = start;
        railVersion = MineRailNetwork.Version;
        Mode = State.Docked;
        speed = 0f;
        Braking = false;
        Loading = false;
        HasCargo = cargoLoaded;
        ClearCargoSource();
        if (cargo != null) cargo.SetActive(cargoLoaded);
        SetFacing(Mathf.Abs(start.Heading.x) > .05f ? (start.Heading.x > 0f ? 1 : -1) : 1);
        startY = transform.position.y;
    }

    /// <summary>
    /// 도크·정차 자리에서 출발한다(탑승하면 부른다). 정차 중이면 반대 방향으로 나간다.
    /// 대기(Waiting — 다음 방 터널·되돌아온 방)면 그 방향 그대로 기다리기 전 속력으로 이어 달린다. 출발했으면 true.
    /// </summary>
    public bool Depart()
    {
        if (!Usable || Loading || !(Mode == State.Docked || Mode == State.Parked || Mode == State.Waiting)) return false;
        if (!cursor.IsValid)
        {
            if (!MineRailNetwork.TryFind(transform.position, Vector2.right * Facing, .5f, out cursor)) return false;
            railVersion = MineRailNetwork.Version;
        }
        // 기존 자리는 세운 때의 레일망 버전(railVersion)을 그대로 둔다. 기다리는 사이 레일망이 다시 계산됐으면(예: 광차 넘기기로 도착한 방의
        // 목표 호퍼가 완충기 방향을 정해 레일 끝에 붙음) 첫 주행 틱이 지금 망에서 자리를 다시 찾아 새 정차 장치를 본다. 여기서 버전을 덮으면
        // 옛 선로(정차 장치가 없던 끝)를 그대로 달려 호퍼 앞에서 날아가 폭발한다(2026-12-09 금고 왕복 회귀 V3 간헐 실패의 원인).
        if (Mode == State.Parked) cursor.Direction = -cursor.Direction;
        float start = Mode == State.Waiting ? Mathf.Max(departSpeed, resumeSpeed) : departSpeed;
        Mode = State.Running;
        speed = start;
        resumeSpeed = 0f;
        held = false;   // 줄 서기 표시는 다음 물리 틱이 다시 정한다
        Braking = false;
        if (view != null) view.SetBeacons(true);
        sparkPulse = 1f;
        return true;
    }

    /// <summary>방을 다시 세울 때 기록한 체력·적재물을 되돌린다(던전 광차 기록 — MineCartFleet).</summary>
    public void Restore(float health, bool cargoLoaded) => Restore(health, cargoLoaded, -1, -1, -1);

    /// <summary>Restore와 같고 화물 출처(적재 호퍼의 방·슬롯·진행 번호, 없으면 −1)도 되돌린다.</summary>
    public void Restore(float health, bool cargoLoaded, int cargoRoom, int cargoSlot, int cargoIndex)
    {
        Health = Mathf.Clamp(health, 0f, maxHealth);
        HasCargo = cargoLoaded;
        if (cargoLoaded) { CargoRoom = cargoRoom; CargoSlot = cargoSlot; CargoIndex = cargoIndex; }
        else ClearCargoSource();
        if (cargo != null) cargo.SetActive(cargoLoaded);
        UpdateHealthBar();
        if (Health <= 0f) Explode("체력 0");
    }

    // ── 적재(2차 재설계 '빈 광차로 왕복') ─────────────────────────────

    /// <summary>적재 호퍼가 정차한 빈 광차에 화물을 싣기 시작한다(그동안 Depart를 거절한다). 시작했으면 true.</summary>
    public bool BeginLoading()
    {
        if (!Usable || Loading || HasCargo || Mode != State.Parked) return false;
        Loading = true;
        sparkPulse = 1f;
        return true;
    }

    /// <summary>
    /// 적재를 마친다: 화물을 싣고 출처(호퍼의 방·목표 슬롯·진행 번호)를 적은 뒤 CargoLoaded를 알린다.
    /// 그 사이 부서졌거나 승강기로 거둬지면 싣지 않는다. 실었으면 true.
    /// </summary>
    public bool FinishLoading(int room, int slot, int index)
    {
        if (!Loading) return false;
        Loading = false;
        if (!Usable || HasCargo) return false;
        HasCargo = true;
        CargoRoom = room;
        CargoSlot = slot;
        CargoIndex = index;
        if (cargo != null) cargo.SetActive(true);
        sparkPulse = 1f;
        try { CargoLoaded?.Invoke(this); }
        catch (Exception e) { Debug.LogException(e, this); }
        return true;
    }

    /// <summary>적재를 그만둔다(호퍼가 풀로 돌아가는 등 — 화물은 싣지 않는다).</summary>
    public void CancelLoading() => Loading = false;

    private void ClearCargoSource()
    {
        CargoRoom = CargoSlot = CargoIndex = -1;
    }

    /// <summary>
    /// 방 넘기기: 광차를 다른 레일 자리 at으로 옮긴다(화면이 가려진 방 교체 순간 — 기존 순간이동처럼 Transform을 한 번 옮기고 모터 상태를 맞춘다).
    /// running이면 carrySpeed로 바로 이어 달리고, 아니면 그 자리에서 기다린다(Waiting — Depart가 carrySpeed로 출발).
    /// </summary>
    public void WarpTo(MineRailCursor at, float carrySpeed, bool running) => WarpTo(at, carrySpeed, running ? State.Running : State.Waiting);

    /// <summary>
    /// WarpTo와 같고 도착 상태를 고른다: Running(바로 이어 달림)·Waiting(그 방향으로 carrySpeed 출발 대기)·Parked(정차 — 타면 반대로 출발).
    /// 다른 상태는 Waiting으로 본다. 방 기록 복원(MineCartFleet)도 이 경로로 세운다.
    /// </summary>
    public void WarpTo(MineRailCursor at, float carrySpeed, State mode)
    {
        if (!at.IsValid || Mode == State.Destroyed) return;
        Vector2 p = at.Position;
        motor.ResetOneWayState();
        transform.position = new Vector3(p.x, p.y, transform.position.z);
        Physics2D.SyncTransforms();      // 모터가 다음 물리 틱에 옛 자리의 Collider 경계로 질의하지 않게(RaycastMotor2D.ConfineAroundBody 선례)
        cursor = at;
        railVersion = MineRailNetwork.Version;
        checkExpected = false;
        held = false;
        Braking = false;
        Loading = false;
        Velocity = Vector2.zero;
        externalForce = Vector2.zero;
        airVelocity = Vector2.zero;
        startY = p.y;
        Vector2 heading = at.Heading;
        if (Mathf.Abs(heading.x) > .05f) SetFacing(heading.x > 0f ? 1 : -1);
        if (tilt != null) tilt.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(heading.y, Mathf.Max(.01f, Mathf.Abs(heading.x))) * Mathf.Rad2Deg);
        if (mode == State.Running)
        {
            Mode = State.Running;
            speed = Mathf.Clamp(carrySpeed, departSpeed, topSpeed);
            resumeSpeed = 0f;
            if (view != null) view.SetBeacons(true);
        }
        else
        {
            Mode = mode == State.Parked ? State.Parked : State.Waiting;
            speed = 0f;
            resumeSpeed = Mode == State.Waiting ? Mathf.Max(0f, carrySpeed) : 0f;
            if (view != null) view.SetBeacons(false);
            loop.Stop();
        }
    }

    /// <summary>
    /// 지금 노선(탑승자 ↑/↓ 포함)대로 lookahead칸 안에 출입구 포트(방 넘기기)가 있으면 그 포트와 남은 거리. 달리는 중이 아니면 false.
    /// </summary>
    public bool TryPortalAhead(float lookahead, out IMineRailPortal portal, out float distance)
    {
        portal = null;
        distance = 0f;
        if (Mode != State.Running || !cursor.IsValid) return false;
        if (!MineRailNetwork.DistanceToStop(cursor, LaneInput, lookahead, out distance, out var stop)) return false;
        portal = stop as IMineRailPortal;
        return portal != null && portal.PortalOpen;
    }

    /// <summary>적재물을 내린다(하역 단말기). 내렸으면 true(CargoUnloaded를 알린다).</summary>
    public bool Unload()
    {
        if (!HasCargo) return false;
        HasCargo = false;
        if (cargo != null) cargo.SetActive(false);
        try { CargoUnloaded?.Invoke(this); }
        catch (Exception e) { Debug.LogException(e, this); }
        ClearCargoSource();   // 기록은 알림 안에서 출처를 읽는다
        return true;
    }

    // ── 승강기 회수(사용자 결정 2026-12-08 '승강기로 내려 거둠') ─────────────────────────────

    /// <summary>
    /// 하역 단말기 승강기가 하역을 마친 빈 광차를 거두기 시작한다(정차 중·부서지지 않음일 때만 — 탑승자는 단말기가 먼저 내린다).
    /// 이때부터 탑승·적 조준·피해·노선 대상에서 빠지고(Usable 거짓), 외형만 SetLowerDepth로 내려간다(모터 이동 없음 — 자리·충돌 몸통은 그대로 멈춤).
    /// 시작했으면 true.
    /// </summary>
    public bool BeginLowering()
    {
        if (!live || Mode != State.Parked) return false;
        Mode = State.Lowering;
        Braking = false;
        Loading = false;
        Velocity = Vector2.zero;
        externalForce = Vector2.zero;
        airVelocity = Vector2.zero;
        speed = 0f;
        resumeSpeed = 0f;
        checkExpected = false;
        LaneInput = 0;
        hitClock = -1f;
        loop.Stop();
        if (aimPoint != null) aimPoint.gameObject.SetActive(false);   // 노리던 적은 EnemyTargeting.TargetOf로 Player에게 돌아간다
        if (hurtbox != null && hurtbox.TryGetComponent<Collider2D>(out var box)) box.enabled = false;
        if (healthBar != null) healthBar.SetActive(false);
        if (view != null) { view.SetPowered(false, .4f); view.SetBeacons(false); view.SetSparks(0f); }
        SetLowerDepth(0f);
        return true;
    }

    /// <summary>승강기 깊이(칸, 0 이상)만큼 외형(facing 기준점)을 내린다 — 이동만(기계 몸체는 늘이지 않는다). Lowering이 아니면 무시.</summary>
    public void SetLowerDepth(float depth)
    {
        if (Mode != State.Lowering) return;
        LowerDepth = Mathf.Max(0f, depth);
        if (facing != null) facing.localPosition = facingHome + Vector3.down * LowerDepth;
    }

    /// <summary>승강기가 바닥까지 내렸다: Retired를 알린다(던전 기록이 받아 풀로 돌려보낸다 — 기록이 없으면 부른 쪽이 돌려보낸다).</summary>
    public void FinishLowering()
    {
        if (Mode != State.Lowering) return;
        try { Retired?.Invoke(this); }
        catch (Exception e) { Debug.LogException(e, this); }
    }

    // ── 이동 ─────────────────────────────

    protected override Vector2 CalculateVelocity()
    {
        float dt = Time.fixedDeltaTime;
        Vector2 position = transform.position;
        if (checkExpected && Mode != State.Destroyed && (position - expected).sqrMagnitude > CrashTolerance * CrashTolerance)
        {
            checkExpected = false;
            Explode(Mode == State.Airborne ? "공중 충돌" : "레일 위 막힘");
            return Vector2.zero;
        }
        checkExpected = false;
        Vector2 velocity;
        switch (Mode)
        {
            case State.Running: velocity = RunOnRail(position, dt); break;
            case State.Airborne: velocity = Fly(position, dt); break;
            default: velocity = Vector2.zero; break;
        }
        Velocity = velocity;
        return velocity;
    }

    private Vector2 RunOnRail(Vector2 position, float dt)
    {
        if (railVersion != MineRailNetwork.Version)
        {
            // 레일 망이 다시 계산됐다(방 세우기 등) — 지금 자리·진행 방향으로 다시 찾는다. 못 찾으면 공중으로.
            Vector2 heading = cursor.IsValid ? cursor.Heading : Vector2.right * Facing;
            var rail = cursor.IsValid ? cursor.Track.Rail : null;
            if (!MineRailNetwork.TryFind(position, heading, .35f, out cursor, rail)) { BeginAir(heading * speed, null, 0f); return Fly(position, dt); }
            railVersion = MineRailNetwork.Version;
        }
        Vector2 slope = cursor.Heading;
        if (SteerInput != 0 && SteerInput == -SignOf(slope)) Reverse(dt);
        else Drive(slope, dt);
        // 정차 자리(도크·하역 단말기·닫힌 출입구)가 앞에 있으면 v ≤ √(2·감속·거리)로 줄여 부드럽게 선다. 열린 출입구 포트(방 넘기기)는 속력 그대로 들어간다.
        // 내다보는 거리는 지금 속력(내리막에서 순항보다 빠를 수 있다)으로 잰다.
        float reach = Mathf.Max(speed, maxSpeed);
        float brakeReach = reach * reach / (2f * brakeDecel) + 1f;
        if (MineRailNetwork.DistanceToStop(cursor, LaneInput, brakeReach, out float toStop, out var ahead) && !(ahead is IMineRailPortal open && open.PortalOpen))
            speed = Mathf.Min(speed, Mathf.Max(arriveSpeed, Mathf.Sqrt(2f * brakeDecel * toStop)));
        // 같은 레일 앞 광차(사용자 결정 2026-12-08): 같은 방향이거나 서 있는 광차면 그 뒤 followGap에서 서도록 v ≤ √(앞 속력² + 2·감속·(거리 − 간격))으로
        // 줄여 줄을 선다(간격보다 가까우면 앞 속력보다 느리게 — 간격을 되찾는다). 마주 달려오는 광차와는 contactGap 안에서 부딪혀 둘 다 폭발한다.
        held = false;
        if (MineRailNetwork.CartAhead(this, cursor, LaneInput, brakeReach + followGap, out var other, out float toOther, out bool oncoming))
        {
            if (oncoming)
            {
                if (toOther <= contactGap)
                {
                    other.Explode(HeadOnReason);
                    Explode(HeadOnReason);
                    return Vector2.zero;
                }
            }
            else
            {
                float lead = other.Mode == State.Running ? other.speed : 0f;
                float room = toOther - followGap;
                float cap = room > 0f ? Mathf.Sqrt(lead * lead + 2f * brakeDecel * room) : lead * Mathf.Clamp01(toOther / followGap);
                speed = Mathf.Min(speed, cap);
                if (cap < HoldSpeed) { speed = 0f; held = true; }
            }
        }
        int switches = 0;
        var step = MineRailNetwork.Advance(ref cursor, speed * dt, LaneInput, out var stop, ref switches);
        if (switches > 0)
        {
            Junctions += switches;
            speed *= 1f - junctionDrag;
            sparkPulse = 1f;
            Play(junctionFeedback, transform.position);
        }
        Vector2 target = cursor.Position;
        Vector2 velocity = (target - position) / dt;
        expected = target;
        checkExpected = true;
        PeakSpeed = Mathf.Max(PeakSpeed, speed);
        if (step == MineRailStep.Stopped)
        {
            if (stop is IMineRailPortal portal && portal.PortalOpen) EnterPortal(portal);
            else Park(stop);
        }
        else if (step == MineRailStep.OpenEnd) BeginAir(cursor.Heading * speed, cursor.Track, cursor.Distance);
        BreakAhead(position, cursor.Heading);
        return velocity;
    }

    // 롤러코스터 주행(2차 재설계): 모터(순항 속도까지) + 레일 기울기 중력(내리막 +·오르막 −) − 순항 초과분 감쇠.
    // 오르막에서는 모터가 minRunSpeed까지는 끌어올린다(그보다 빠르면 중력대로 줄어든다 — 멈춰 뒤로 굴러가지 않는다).
    private void Drive(Vector2 slope, float dt)
    {
        Braking = false;
        float before = speed;
        float motor = speed < maxSpeed ? maxSpeed / Mathf.Max(.1f, accelTime) : 0f;
        speed += (motor - slope.y * slopeAccel) * dt;
        if (speed > maxSpeed) speed -= (speed - maxSpeed) * Mathf.Min(1f, overspeedDrag * dt);
        if (speed < minRunSpeed) speed = Mathf.Max(speed, Mathf.Min(before + motor * dt, minRunSpeed));
        speed = Mathf.Clamp(speed, 0f, topSpeed);
    }

    // 방향 전환(사용자 결정 2026-12-09 '반대 방향키 유지'): 제동으로 멈춘 뒤 진행 부호를 뒤집어 출발 속도로 반대로 나간다.
    // 제동 중에는 모터·중력을 쓰지 않는다(어느 기울기에서도 선다). 뒤집은 뒤 같은 입력은 진행 방향과 같아 더 제동하지 않는다.
    private void Reverse(float dt)
    {
        if (!Braking)
        {
            Braking = true;
            sparkPulse = 1f;
            Play(brakeFeedback, transform.position);
        }
        speed = Mathf.MoveTowards(speed, 0f, reverseBrake * dt);
        if (speed > HoldSpeed) return;
        cursor.Direction = -cursor.Direction;
        speed = departSpeed;
        Braking = false;
        held = false;
        Reversals++;
        sparkPulse = 1f;
        Play(reverseFeedback, transform.position);
    }

    // 진행 방향의 가로 부호. 거의 수직이면 마지막으로 바라본 쪽(Facing).
    private int SignOf(Vector2 heading) => Mathf.Abs(heading.x) > .15f ? (heading.x > 0f ? 1 : -1) : (Facing >= 0 ? 1 : -1);

    private void BeginAir(Vector2 velocity, MineRailNetwork.Track from, float distance)
    {
        Mode = State.Airborne;
        Braking = false;
        airVelocity = velocity;
        launchTrack = from;
        launchDistance = distance;
        launchClock = 0f;
        sparkPulse = 1f;
    }

    private Vector2 Fly(Vector2 position, float dt)
    {
        launchClock += dt;
        airVelocity.y = Mathf.Max(airVelocity.y + airGravity * dt, -maxFallSpeed);
        Vector2 move = airVelocity * dt;
        var ignore = launchClock < .25f ? launchTrack : null;
        if (MineRailNetwork.TryLand(position, position + move, airVelocity, ignore, launchDistance, out var landing, out _))
        {
            cursor = landing;
            railVersion = MineRailNetwork.Version;
            Mode = State.Running;
            float fall = Mathf.Max(0f, -airVelocity.y);
            speed = Mathf.Clamp(Mathf.Abs(Vector2.Dot(airVelocity, landing.Heading)), minRunSpeed, topSpeed);
            Landings++;
            sparkPulse = 1f;
            Play(landFeedback, landing.Position, Mathf.Clamp01(fall / 20f) + .4f);
            Vector2 target = landing.Position;
            expected = target;
            checkExpected = true;
            return (target - position) / dt;
        }
        if (position.y < startY - fallLimit) { Explode("추락"); return Vector2.zero; }
        expected = position + move;
        checkExpected = true;
        BreakAhead(position, airVelocity.sqrMagnitude > 1e-4f ? airVelocity.normalized : Vector2.right * Facing);
        return airVelocity;
    }

    private void Park(IMineRailStop stop)
    {
        Mode = State.Parked;
        speed = 0f;
        sparkPulse = 1f;
        if (view != null) view.SetBeacons(false);
        Arrived?.Invoke(this, stop);
        try { stop?.CartArrived(this); }
        catch (Exception e) { Debug.LogException(e, this); }
    }

    // 출입구 포트 끝(터널 입구)에 닿았다: 속력은 그대로 들고 멈춰 서서(Transit) 방 넘기기가 옮겨 주기를 기다린다.
    private void EnterPortal(IMineRailPortal portal)
    {
        Mode = State.Transit;
        loop.Stop();
        PortalsEntered++;
        try { portal.CartArrived(this); }
        catch (Exception e) { Debug.LogException(e, this); }
    }

    private void HandleWallHit()
    {
        if (Mode == State.Running || Mode == State.Airborne) Explode("벽 충돌");
    }

    private void HandleLanded()
    {
        if (Mode == State.Airborne) Explode("지형 착지");
    }

    // 진행 방향 범퍼 상자 안의 파괴 Prop을 부순다(모터의 공격 질의 재사용 — Enemy 층 hurtbox).
    private void BreakAhead(Vector2 position, Vector2 heading)
    {
        if (motor == null || breakMask.value == 0) return;
        Vector2 up = new Vector2(-heading.y, heading.x);
        if (up.y < 0f) up = -up;
        Vector2 center = position + heading * bumperOffset.x + up * bumperOffset.y;
        float angle = Mathf.Atan2(heading.y, heading.x) * Mathf.Rad2Deg;
        int count = motor.OverlapAttackBox(center, bumperSize, angle, bumperHits, breakMask);
        for (int i = 0; i < count; i++)
        {
            var hit = bumperHits[i];
            if (hit == null) continue;
            var prop = hit.GetComponentInParent<DestructibleProp>();
            if (prop == null || prop.IsBroken) continue;
            prop.Break(hit.bounds.center);
            PropsBroken++;
            speed *= 1f - breakDrag;
            sparkPulse = 1f;
            Play(breakFeedback, hit.bounds.center);
        }
    }

    // ── 점프대 ─────────────────────────────

    /// <summary>점프대가 쏠 수 있는지: 레일 위를 달리는 중이고 차체 가운데가 점프대 폭 안(halfWidth)에 있다.</summary>
    public bool CanLaunchFrom(Vector2 padCenter, float halfWidth)
        => Mode == State.Running && Mathf.Abs(transform.position.x - padCenter.x) <= halfWidth;

    /// <summary>점프대 발사: 레일 속도는 그대로 두고 위로 height칸 오를 세로 속도를 더한다(공중 중력 기준 — 고정 틱 적분 보정 포함).</summary>
    public void Launch(float height)
    {
        if (Mode != State.Running) return;
        float g = Mathf.Abs(airGravity), dt = Time.fixedDeltaTime;
        float half = g * dt * .5f;
        float vy = half + Mathf.Sqrt(half * half + 2f * g * Mathf.Max(0f, height));
        var v = cursor.Heading * speed;
        v.y = Mathf.Max(v.y, 0f) + vy;
        BeginAir(v, cursor.Track, cursor.Distance);
        Launches++;
        Play(launchFeedback, transform.position);
    }

    // ── 체력 ─────────────────────────────

    public void ApplyServerDamage(float amount, Vector3 point)
    {
        if (!Usable || amount <= 0f) return;
        Health = Mathf.Max(0f, Health - amount);
        DamageTaken += amount;
        hitClock = 0f;
        if (healthBar != null) healthBar.SetActive(true);
        UpdateHealthBar();
        Play(hitFeedback, point);
        if (Health <= 0f) Explode("체력 0");
    }

    /// <summary>지금 자리에서 폭발한다(원인은 검사용 문자열). 이미 부서졌으면 무시한다.</summary>
    public void Explode(string reason)
    {
        if (Mode == State.Destroyed) return;
        Mode = State.Destroyed;
        LastExplosion = reason ?? string.Empty;
        Velocity = Vector2.zero;
        airVelocity = Vector2.zero;
        speed = 0f;
        checkExpected = false;
        Braking = false;
        Loading = false;
        HasCargo = false;   // 실었던 화물의 출처는 기록이 자기 기록에서 읽어 호퍼로 되돌린다(CargoSlot 등은 알림 뒤에도 남겨 둔다)
        loop.Stop();
        if (aimPoint != null) aimPoint.gameObject.SetActive(false);
        if (hurtbox != null && hurtbox.TryGetComponent<Collider2D>(out var box)) box.enabled = false;
        if (view != null) { view.SetPowered(false, .1f); view.SetBeacons(false); view.SetSparks(0f); }
        if (bodyVisual != null) bodyVisual.SetActive(false);
        if (healthBar != null) healthBar.SetActive(false);
        FacilityFeedback.Burst(explosion, explosionParticles);
        Play(explodeFeedback, transform.position + Vector3.up * .6f);
        try { Exploded?.Invoke(this, LastExplosion); }
        catch (Exception e) { Debug.LogException(e, this); }
    }

    // ── 표시 ─────────────────────────────

    private void Update()
    {
        if (!live) return;
        float dt = Time.deltaTime;
        bool moving = Mode == State.Running || Mode == State.Airborne;
        bool rolling = moving && !Held;   // 줄 서서 멈춘 광차는 구르는 소리·가속 불꽃이 없다
        Vector2 heading = Mode == State.Airborne ? airVelocity : cursor.IsValid ? cursor.Heading : Vector2.right * Facing;
        if (moving && Mathf.Abs(heading.x) > .05f) SetFacing(heading.x > 0f ? 1 : -1);
        if (tilt != null && Mode != State.Destroyed)
        {
            // 레일 기울기로만 돈다. tilt는 거울 기준점(facing) 안쪽이라 앞쪽이 늘 로컬 +x — 진행 방향의 가로 크기만 쓰면 좌우 모두 맞다.
            float want = Mode == State.Airborne
                ? Mathf.Clamp(Mathf.Atan2(airVelocity.y, Mathf.Abs(airVelocity.x) + .01f) * Mathf.Rad2Deg, -35f, 35f)
                : Mathf.Atan2(heading.y, Mathf.Max(.01f, Mathf.Abs(heading.x))) * Mathf.Rad2Deg;
            float current = tilt.localEulerAngles.z;
            if (current > 180f) current -= 360f;
            tilt.localRotation = Quaternion.Euler(0f, 0f, Mathf.MoveTowards(current, want, tiltSpeed * dt));
        }
        if (view != null)
        {
            if (moving) view.AddTravel(Speed * dt);
            sparkPulse = Mathf.MoveTowards(sparkPulse, 0f, dt * 2.5f);
            float accelSparks = Mode == State.Running && rolling && speed < maxSpeed * .7f ? .35f : 0f;
            // 제동·내리막 과속(순항보다 25% 넘게 빠름)은 바퀴 불꽃을 더 세게 낸다(롤러코스터 느낌).
            float rushSparks = Mode == State.Running && rolling && speed > maxSpeed * 1.25f ? Mathf.InverseLerp(maxSpeed * 1.25f, topSpeed, speed) * .8f : 0f;
            float brakeSparks = Braking ? .9f : 0f;
            view.SetSparks(Mode == State.Destroyed ? 0f : Mathf.Max(Mathf.Max(sparkPulse, accelSparks), Mathf.Max(rushSparks, brakeSparks)));
            // 2차 재설계 R3: 방향 전환 제동 중에는 붉은 경고등이 깜박임 대신 더 밝게 꾸준히 켜진다(어둠 속 제동 표시).
            view.SetBraking(Braking && Mode == State.Running);
        }
        loop.Update(rollLoop, transform.position, rolling, Mathf.Clamp01(Speed / Mathf.Max(1f, maxSpeed)));
        if (hitClock >= 0f)
        {
            hitClock += dt;
            if (hitClock > healthBarShowTime) { hitClock = -1f; if (healthBar != null) healthBar.SetActive(false); }
        }
    }

    private void SetFacing(int sign)
    {
        sign = sign >= 0 ? 1 : -1;
        Facing = sign;   // CharacterController2D.Facing(+1 오른쪽·−1 왼쪽) — 외형 거울 기준
        if (facing != null) facing.localScale = new Vector3(sign, 1f, 1f);
    }

    private void UpdateHealthBar()
    {
        if (healthFill == null) return;
        float ratio = maxHealth > 0f ? Mathf.Clamp01(Health / maxHealth) : 0f;
        healthFill.localScale = new Vector3(ratio, 1f, 1f);
    }

    private static void Play(FeedbackDataSO data, Vector3 position, float shake = 1f)
    {
        if (data != null) DungeonPropFeedback.Play(data, position, Quaternion.identity, shake);
    }
}
