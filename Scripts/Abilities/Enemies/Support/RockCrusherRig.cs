using UnityEngine;
using UnityEngine.Rendering;

// 쇄석 크러셔(RockCrusher) 차체·붐·드릴 자세와 표시 효과(2026-12-19 광산 새 적 — Bulwark 자리 강적).
// - Body(차체, Body 기준 y 0 = 바닥): 무한궤도 마디 그림 4장·보기륜·구동 톱니·유동륜은 이동 거리만큼, 기어실 톱니 2는 엔진 회전으로 돈다.
// - 붐(선회대 축) → 스틱 → 드릴 머리 → 날(드릴 축을 따라 미끄러짐): 패턴이 Pose(붐·스틱·드릴의 차체 기준 절대각, 날 밀기, 회전 속도)로
//   매 프레임 자세를 정하고, 정하지 않으면 쉬는 자세로 부드럽게 돌아간다. 브레이크·강경직 동안에는 드릴을 바닥 쪽으로 떨군다.
//   각은 감지 않은 값(펼친 각)으로 다룬다(보간은 Mathf.Lerp — 최단 경로로 돌아 차체 앞을 휩쓸지 않게).
//   붐 실린더(통 + 막대)는 차체 받침과 붐 귀를 잇는다(길이는 그대로 — 미끄러지며 늘어난다).
// - 날 밀기는 유압 텔레스코프(3차 검수): 막대가 날과 함께, 바깥 통은 날 밀기의 SleeveRatio만큼만 나가 막대를 덮는다(Scale 없음).
// - 관성 흔들림(3차 검수 '이동할 때 드릴 부분이 자연스럽게 흔들려야'): 이동 명령 속도의 가속도로 팔·드릴이 늦게 따라오고 출렁인다
//   (EnemyInertiaSpring). 바닥을 기어가는 동안은 간 거리만큼 덜컹인다. 흔들림은 보이는 각에만 더하고, 판정·기하(Boom·Stick·Drill·TipWorld)는 논리 각이다.
// - 날 그림 8장(나선 날 한 칸 = 1/4바퀴를 나눈 위상)을 회전수 × 날 수 × 장 수만큼 넘긴다. 원뿔·원뿔 실루엣·피격 깜빡임·나선 띠를 같은 번호로 바꾼다.
// - 착암 Mask: 바닥 아래로 박힌 날을 가린다(BeginBoreMask/EndBoreMask — 굴착 휠 땅파기 Mask와 같은 방식).
// - 효과: 나팔 발광 2(후진 돌진 예고), 배토판 내림, 차체 숙임·떨림, 대기 중 굴뚝 연기.
// - 운반 자세(3차 검수 '돌진할 때 드릴 장치를 접어서'): 드릴을 지붕 위에 뒤로 눕힌 자세(Stow* const — 상부 회전 그림과 같다).
//   StowPose가 쉬는 자세 ↔ 운반 자세를 한 경로(펼친 각, 관절마다 다른 가감속 — 스틱이 위로 넘어가 차체 앞을 휩쓸지 않음)로 잇는다.
// - 상부 선회(RockCrusherRig.Turn.cs): 무한궤도(Body/Chassis)는 월드 모습을 그대로 두고 상부만 Pioneer처럼 회전 그림으로 돈다.
// 기계 몸체는 Scale을 바꾸지 않는다(Chassis의 x ±1은 FacingUpdate와 같은 거울). Animator(재질 밝기·경직 때 Body.x)보다 뒤에 쓴다.
[DefaultExecutionOrder(250)]
public partial class RockCrusherRig : MonoBehaviour
{
    // 그림 기준값(tools/Art/MineEnemySprites.py의 K_*와 같다, 차체 기준)
    public static readonly Vector2 BoomRoot = new(.32f, 2.66f);
    public const float BoomLength = 1.75f;
    public const float StickLength = 1.45f;
    public const float BitBase = .80f;          // 스틱 끝 관절 → 날 뿌리
    public const float BitLength = 2.45f;       // 날 뿌리 → 날 끝
    public const float MinFeed = -.30f, MaxFeed = 1.60f;
    public const float RodLength = .84f;        // 날 뿌리 → 막대 뒤끝(K_ROD)
    public const float SleeveLength = .95f;     // 바깥 통 앞끝 → 뒤끝(K_SLEEVE)
    public const float SleeveRatio = .55f;      // 날 밀기 대비 바깥 통이 나가는 비율(K_SLEEVE_RATIO)
    public const int BitFlutes = 4;             // 나선 날 수(K_FLUTES) — 그림 장 수 × 날 수 = 한 바퀴
    public const float BodyHalfHeight = 1.35f;  // 모터 상자 높이 2.7칸의 반(Model 원점 = 상자 가운데)
    static readonly Vector2 CylinderBase = new(.78f, 2.10f);
    static readonly Vector2 CylinderLug = new(.85f, -.16f);
    static readonly Vector2[] HornMouths = { new(-2.80f, 1.40f), new(-2.80f, 1.82f) };
    static readonly Vector2 StackTop = new(-1.70f, 2.86f);
    const float TreadStep = .045f;
    // 운반 자세(차체 기준 절대각, 날 밀기) — tools/Art/MineEnemySprites.py의 K_STOW·K_STOW_FEED와 같다(회전 그림에 구워짐).
    //   붐을 낮추고(20) 스틱을 위로 넘겨 뒤로 눕히면(192) 드릴(175)이 굴뚝 위를 지나 지붕에 얹힌다(관절 (.55, 2.96)·날 끝 (-2.39, 3.21)).
    public const float StowBoom = 20f, StowStick = 192f, StowDrill = 175f, StowFeed = MinFeed;
    const float RoadRadius = .20f, SprocketRadius = .34f, IdlerRadius = .30f;

    [SerializeField] private EnemyController controller;
    [SerializeField] private Transform body;
    [SerializeField] private Transform plow;
    [SerializeField] private Transform boom;
    [SerializeField] private Transform stick;
    [SerializeField] private Transform drill;
    [SerializeField] private Transform bit;
    [SerializeField] private Transform bitSleeve;
    [SerializeField] private Transform cylinderBarrel;
    [SerializeField] private Transform cylinderRod;
    [Tooltip("날 원뿔·그 실루엣·피격 깜빡임·나선 띠(같은 번호로 바꿔 끼운다)")]
    [SerializeField] private SpriteRenderer bitCone;
    [SerializeField] private SpriteRenderer bitConeSil;
    [SerializeField] private SpriteRenderer bitFlash;
    [SerializeField] private SpriteRenderer flutes;
    [SerializeField] private Sprite[] bitFrames;
    [SerializeField] private Sprite[] bitSilFrames;
    [SerializeField] private Sprite[] fluteFrames;
    [Tooltip("회전이 빨라도 한 프레임에 넘기는 최대 장 수(PioneerRig와 같은 3)")]
    [SerializeField, Min(.5f)] private float maxBitFramesPerStep = 3f;
    [SerializeField] private SpriteRenderer tread;
    [SerializeField] private Sprite[] treadFrames;
    [SerializeField] private Transform sprocket;
    [SerializeField] private Transform idler;
    [SerializeField] private Transform[] roadWheels;
    [SerializeField] private Transform gearBig;
    [SerializeField] private Transform gearSmall;
    [SerializeField] private SpriteRenderer[] exhaust;
    [SerializeField] private FeedbackDataSO idlePuff;
    [Header("Bore Mask")]
    [SerializeField] private SpriteMask boreMask;
    [Tooltip("바닥 아래를 가릴 날 부품(막대·통·원뿔·나선·끝과 그 실루엣·날 깜빡임)")]
    [SerializeField] private SpriteRenderer[] boreMasked;
    [SerializeField, Min(1f)] private float boreMaskSize = 7f;

    [Header("Rest")]
    [SerializeField] private float restBoom = 58f;
    [SerializeField] private float restStick = -28f;
    [SerializeField] private float restDrill = -8f;
    [Tooltip("쉬는 동안 드릴 회전(초당 바퀴)")]
    [SerializeField, Min(0f)] private float restSpin = .45f;
    [SerializeField, Min(.1f)] private float returnRate = 5f;
    [Tooltip("브레이크·강경직 동안 드릴을 떨군 자세(차체 기준 절대각)")]
    [SerializeField] private float downBoom = 18f;
    [SerializeField] private float downStick = -60f;
    [SerializeField] private float downDrill = -30f;
    [Tooltip("대기 중 굴뚝 연기 간격(초, 최소~최대)")]
    [SerializeField] private Vector2 puffInterval = new(1.1f, 1.8f);

    [Header("Sway (3차 검수 — 이동 관성)")]
    [Tooltip("팔 전체(붐 뿌리 둘레, 도). 앞으로 가속하면 + = 뒤로 처진다. 스틱·드릴은 이 값의 1.3배")]
    [SerializeField] private EnemyInertiaSpring armSway = new(.4f, 1.1f, .3f, 4f);
    [Tooltip("드릴(스틱 끝 관절 둘레, 도). 무거운 드릴 머리가 팔보다 크게 늦게 따라온다")]
    [SerializeField] private EnemyInertiaSpring drillSway = new(.6f, 1.7f, .25f, 9f);
    [Tooltip("이동 명령 속도에서 가속도를 재는 측정기(부드럽게 따라가는 빠르기)")]
    [SerializeField] private EnemyInertiaSpring.Meter accelerationMeter = new(12f);
    [Tooltip("바닥을 기어가는 동안 덜컹임 폭(도) — 팔·드릴")]
    [SerializeField, Min(0f)] private float rumbleArm = .6f;
    [SerializeField, Min(0f)] private float rumbleDrill = 1.2f;
    [Tooltip("덜컹임이 가득 차는 속도(칸/초, 순찰 기어가기 속도)")]
    [SerializeField, Min(.1f)] private float rumbleFullSpeed = 2.6f;

    private float boomAngle, stickAngle, drillAngle, feed, spin;
    private float poseBoom, poseStick, poseDrill, poseFeed, poseSpin;
    private int poseFrame = -10, exhaustFrame = -10, plowFrame = -10, leanFrame = -10, boostFrame = -10, holdFrame = -10;
    private float exhaustTarget, plowTarget, leanTarget, boostTarget, holdTarget = 1f;
    private float exhaustK, plowK, lean, boost, swayHold = 1f;
    private float treadDistance, travel, rumbleK, bitPhase, gearAngle, shake, nextPuff;
    private float swayArm, swayDrill;
    private int lastFacing;
    private bool maskActive, isolationOwned;
    private float maskGroundY;
    private SortingGroup isolation;
    private SpriteMaskInteraction[] savedInteractions;
    private FixedMotionBody motionBody;
    private MaterialPropertyBlock block;
    private static readonly int IntensityId = Shader.PropertyToID("_Intensity");

    public float Boom => boomAngle;
    public float Stick => stickAngle;
    public float Drill => drillAngle;
    public float Feed => feed;
    public float Spin => spin;
    public float PlowDrop => plowK;
    /// <summary>지금 차체 숙임(도, 음수 = 앞을 숙임). 드릴을 월드 수직으로 세울 때 뺀다.</summary>
    public float LeanAngle => lean;
    public float RestBoom => restBoom;
    public float RestStick => restStick;
    public float RestDrill => restDrill;
    public float RestSpin => restSpin;
    public bool Controlled => Time.frameCount - poseFrame <= 1;
    public bool ExhaustShown => exhaust != null && exhaust.Length > 0 && exhaust[0] != null && exhaust[0].enabled;
    /// <summary>보이는 팔 흔들림(도, 관성 + 덜컹임 × 붙잡기)</summary>
    public float SwayArm => swayArm;
    /// <summary>보이는 드릴 흔들림(도, 팔 흔들림과 별도로 드릴 관절에 더한다)</summary>
    public float SwayDrill => swayDrill;
    public int BitFrame { get; private set; }
    public int FluteFrame => BitFrame;
    /// <summary>이번 프레임에 넘긴 날 그림 장 수(부호 포함, 한도 maxBitFramesPerStep)</summary>
    public float LastBitStep { get; private set; }
    public int TreadFrame { get; private set; }
    public bool BoreMaskActive => maskActive;
    public Transform Body => body;

    /// <summary>이번 프레임 붐·스틱·드릴(차체 기준 절대각, 도)·날 밀기(칸)·회전(초당 바퀴)을 정한다. 부르지 않으면 쉬는 자세로 돌아간다.</summary>
    public void Pose(float boomDegrees, float stickDegrees, float drillDegrees, float bitFeed, float spinTurnsPerSecond)
    {
        poseBoom = boomDegrees; poseStick = stickDegrees; poseDrill = drillDegrees;
        poseFeed = Mathf.Clamp(bitFeed, MinFeed, MaxFeed);
        poseSpin = spinTurnsPerSecond;
        poseFrame = Time.frameCount;
    }

    public void Exhaust(float k) { exhaustTarget = k; exhaustFrame = Time.frameCount; }
    public void LowerPlow(float k) { plowTarget = k; plowFrame = Time.frameCount; }
    /// <summary>차체 숙임(도, 음수 = 앞을 숙임)</summary>
    public void Lean(float degrees) { leanTarget = degrees; leanFrame = Time.frameCount; }
    /// <summary>엔진 힘(0~1): 기어실 톱니가 빨리 돌고 차체가 떤다.</summary>
    public void Boost(float k) { boostTarget = k; boostFrame = Time.frameCount; }
    /// <summary>이번 프레임 흔들림을 k배로 붙잡는다(날이 바닥에 박힌 동안 등). 부르지 않으면 1로 돌아간다.</summary>
    public void HoldSway(float k) { holdTarget = Mathf.Clamp01(k); holdFrame = Time.frameCount; }
    /// <summary>팔·드릴 흔들림에 충격(도/초)을 준다(내리꽂기·부딪힘).</summary>
    public void Kick(float armDegreesPerSecond, float drillDegreesPerSecond)
    {
        armSway.Kick(armDegreesPerSecond);
        drillSway.Kick(drillDegreesPerSecond);
    }

    // ----- 기하(차체 기준 → 월드). 차체 기준은 바라보는 쪽이 +x다.
    public Vector2 BodyToWorld(Vector2 local) => body != null ? (Vector2)body.TransformPoint(local) : (Vector2)transform.position + local;
    public Vector2 WorldToBody(Vector2 world) => body != null ? (Vector2)body.InverseTransformPoint(world) : world - (Vector2)transform.position;
    public static Vector2 Dir(float degrees) => new(Mathf.Cos(degrees * Mathf.Deg2Rad), Mathf.Sin(degrees * Mathf.Deg2Rad));
    /// <summary>붐·스틱 각에서 스틱 끝 관절(드릴 축 뿌리, 차체 기준)</summary>
    public static Vector2 HingeAt(float boomDegrees, float stickDegrees) => BoomRoot + Dir(boomDegrees) * BoomLength + Dir(stickDegrees) * StickLength;
    public static Vector2 TipAt(float boomDegrees, float stickDegrees, float drillDegrees, float bitFeed)
        => HingeAt(boomDegrees, stickDegrees) + Dir(drillDegrees) * (BitBase + bitFeed + BitLength);
    /// <summary>바깥 통 앞끝이 관절에서 떨어진 거리(날 밀기 기준)</summary>
    public static float SleeveFront(float bitFeed) => BitBase + SleeveRatio * bitFeed;

    /// <summary>
    /// 시작 자세(펼친 각) → 운반 자세를 k(0~1)로 잇는 경로. 붐은 먼저 내려오고(1-(1-s)²) 드릴은 가장 먼저 뒤로 젖혀(1-(1-s)³)
    /// 날 끝이 가장 낮게 지붕 위를 넘어간다(쉬는 자세에서 날 끝 최고 약 7.2칸). 펼 때는 같은 경로를 1-k로 되짚는다.
    /// </summary>
    public static void StowPose(float k, float fromBoom, float fromStick, float fromDrill, float fromFeed,
        out float boomDegrees, out float stickDegrees, out float drillDegrees, out float bitFeed)
    {
        float s = Mathf.Clamp01(k);
        s = s * s * (3f - 2f * s);
        float early = 1f - (1f - s) * (1f - s), earliest = 1f - (1f - s) * (1f - s) * (1f - s);
        boomDegrees = Mathf.Lerp(fromBoom, StowBoom, early);
        stickDegrees = Mathf.Lerp(fromStick, StowStick, s);
        drillDegrees = Mathf.Lerp(fromDrill, StowDrill, earliest);
        bitFeed = Mathf.Lerp(fromFeed, StowFeed, s);
    }

    /// <summary>이번 프레임 자세를 운반 경로 위 k(0 = 시작 자세, 1 = 운반 자세)로 정한다.</summary>
    public void PoseStowed(float k, float fromBoom, float fromStick, float fromDrill, float fromFeed, float spinTurnsPerSecond)
    {
        StowPose(k, fromBoom, fromStick, fromDrill, fromFeed, out float b, out float st, out float d, out float f);
        Pose(b, st, d, f, spinTurnsPerSecond);
    }

    /// <summary>스틱 끝 관절을 차체 기준 점에 두는 붐·스틱 각(팔꿈치는 아래 — 쉬는 자세와 같은 꺾임). 닿지 않으면 그 쪽으로 가장 멀리 뻗는다.</summary>
    public static void SolveArm(Vector2 hinge, out float boomDegrees, out float stickDegrees)
    {
        Vector2 d = hinge - BoomRoot;
        float reach = Mathf.Clamp(d.magnitude, Mathf.Abs(BoomLength - StickLength) + .001f, BoomLength + StickLength - .001f);
        float cosElbow = Mathf.Clamp((reach * reach - BoomLength * BoomLength - StickLength * StickLength) / (2f * BoomLength * StickLength), -1f, 1f);
        float elbow = Mathf.Acos(cosElbow);
        float b = Mathf.Atan2(d.y, d.x) + Mathf.Atan2(StickLength * Mathf.Sin(elbow), BoomLength + StickLength * cosElbow);
        boomDegrees = b * Mathf.Rad2Deg;
        stickDegrees = (b - elbow) * Mathf.Rad2Deg;
    }

    public Vector2 HingeWorld => BodyToWorld(HingeAt(boomAngle, stickAngle));
    public Vector2 BitBaseWorld => BodyToWorld(HingeAt(boomAngle, stickAngle) + Dir(drillAngle) * (BitBase + feed));
    public Vector2 TipWorld => BodyToWorld(TipAt(boomAngle, stickAngle, drillAngle, feed));
    /// <summary>흔들림을 더한 보이는 날 끝(화면)</summary>
    public Vector2 ShownTipWorld => BodyToWorld(TipAt(boomAngle + swayArm, stickAngle + swayArm * 1.3f, drillAngle + swayArm * 1.3f + swayDrill, feed));
    public Vector2 FloorWorld => BodyToWorld(Vector2.zero);
    public Vector2 StackTopWorld => BodyToWorld(StackTop);
    public Vector2 HornWorld(int index) => BodyToWorld(HornMouths[Mathf.Clamp(index, 0, HornMouths.Length - 1)]);
    public int HornCount => HornMouths.Length;
    /// <summary>지금 드릴 축의 월드 각(도)</summary>
    public float DrillWorldAngle
    {
        get
        {
            Vector2 a = BodyToWorld(HingeAt(boomAngle, stickAngle)), b = BodyToWorld(HingeAt(boomAngle, stickAngle) + Dir(drillAngle));
            return Mathf.Atan2(b.y - a.y, b.x - a.x) * Mathf.Rad2Deg;
        }
    }

    /// <summary>붐·스틱 각에서 월드 점을 겨누는 드릴 각(차체 기준, 도)</summary>
    public float AimDrill(float boomDegrees, float stickDegrees, Vector2 worldPoint)
    {
        Vector2 hinge = HingeAt(boomDegrees, stickDegrees), to = WorldToBody(worldPoint) - hinge;
        return Mathf.Atan2(to.y, to.x) * Mathf.Rad2Deg;
    }

    private void Awake()
    {
        if (controller == null) controller = GetComponent<EnemyController>();
        if (boreMask != null) boreMask.enabled = false;
    }

    private void OnEnable() => ResetPose();
    private void OnDisable() => ResetPose();

    public void ResetPose()
    {
        EndBoreMask();
        ResetTurn();
        boomAngle = restBoom; stickAngle = restStick; drillAngle = restDrill; feed = 0f; spin = restSpin;
        poseFrame = exhaustFrame = plowFrame = leanFrame = boostFrame = holdFrame = -10;
        exhaustK = plowK = lean = boost = shake = 0f;
        swayHold = holdTarget = 1f;
        armSway.Reset(); drillSway.Reset(); accelerationMeter.Reset();
        swayArm = swayDrill = rumbleK = 0f;
        lastFacing = controller != null && controller.Facing < 0 ? -1 : 1;
        nextPuff = Time.time + Random.Range(puffInterval.x, puffInterval.y);
        Apply(0f);
    }

    private void LateUpdate()
    {
        float dt = Time.deltaTime;
        // 패턴이 자세를 정하거나 다른 패턴이 돌기 시작하거나(공격이 시작됨) 브레이크·강경직이 걸리면 선회를 그 프레임에 멈추고 옆모습으로 돌아간다.
        if (IsTurning && TurnInterrupted()) AbortTurn();
        if (IsTurning) UpdateTurn(dt);
        else if (Controlled)
        {
            boomAngle = poseBoom; stickAngle = poseStick; drillAngle = poseDrill; feed = poseFeed; spin = poseSpin;
        }
        else
        {
            bool down = controller != null && (controller.IsKnockedDown || controller.IsBreakFalling);
            float k = 1f - Mathf.Exp(-returnRate * dt);
            boomAngle = Mathf.Lerp(boomAngle, down ? downBoom : restBoom, k);
            stickAngle = Mathf.Lerp(stickAngle, down ? downStick : restStick, k);
            drillAngle = Mathf.Lerp(drillAngle, down ? downDrill : restDrill, k);
            feed = Mathf.Lerp(feed, 0f, k);
            spin = Mathf.Lerp(spin, down ? 0f : restSpin, k);
        }
        Follow(ref exhaustK, exhaustFrame, exhaustTarget, 10f, dt);
        Follow(ref plowK, plowFrame, plowTarget, 9f, dt);
        Follow(ref lean, leanFrame, leanTarget, 8f, dt);
        Follow(ref boost, boostFrame, boostTarget, 6f, dt);
        swayHold = Mathf.Lerp(swayHold, Time.frameCount - holdFrame <= 1 ? holdTarget : 1f, 1f - Mathf.Exp(-10f * dt));
        Apply(dt);
        // 박힌 채 패턴이 끊기면(브레이크·강경직) 날이 바닥 위로 나온 뒤 Mask를 끈다.
        if (maskActive && !Controlled && TipWorld.y > maskGroundY + .05f) EndBoreMask();
        HoldBoreMask();
        IdleSmoke();
    }

    // 이번 프레임에 정한 값은 그 값으로, 정하지 않으면 0으로 rate만큼 따라간다.
    private static void Follow(ref float value, int frame, float target, float rate, float dt)
    {
        float goal = Time.frameCount - frame <= 1 ? target : 0f;
        value = Mathf.Lerp(value, goal, 1f - Mathf.Exp(-rate * dt));
    }

    // 관성 흔들림: 바라보는 쪽 기준 명령 속도(공중이면 0)의 가속도로 스프링을 밀고, 기어가는 동안은 간 거리만큼 덜컹인다.
    private void UpdateSway(float dt, float vx, bool grounded)
    {
        if (dt <= 0f) return;
        int facing = controller != null && controller.Facing < 0 ? -1 : 1;
        if (facing != lastFacing)
        {
            // 돌아선 프레임은 바라보는 쪽 기준 속도의 부호가 바뀐다 — 가짜 가속으로 튀지 않게 기준을 다시 잡는다.
            accelerationMeter.Reset(true);
            lastFacing = facing;
        }
        float acceleration = accelerationMeter.Sample(vx, dt);
        armSway.Step(acceleration, dt);
        drillSway.Step(acceleration, dt);
        if (grounded) travel += Mathf.Abs(vx) * dt;
        float speedK = grounded ? Mathf.Clamp01(Mathf.Abs(vx) / rumbleFullSpeed) : 0f;
        rumbleK = Mathf.Lerp(rumbleK, speedK, 1f - Mathf.Exp(-6f * dt));
        float a = travel * 2.2f, b = travel * 5.1f;
        float rumbleA = rumbleArm * rumbleK * (.65f * Mathf.Sin(a) + .35f * Mathf.Sin(b + 1.3f));
        float rumbleD = rumbleDrill * rumbleK * (.55f * Mathf.Sin(a + .8f) + .45f * Mathf.Sin(b + 2.1f));
        swayArm = (armSway.Value + rumbleA) * swayHold;
        swayDrill = (drillSway.Value + rumbleD) * swayHold;
    }

    private void Apply(float dt)
    {
        float vx = controller != null ? controller.Velocity.x * (controller.Facing < 0 ? -1f : 1f) : 0f;
        bool grounded = controller == null || controller.IsGrounded;
        if (!grounded) vx = 0f;
        UpdateSway(dt, vx, grounded);

        // 차체: 숙임 + 엔진 떨림(Body.x는 경직 Animation이 쓰므로 y·회전만)
        shake += dt * (18f + 30f * boost);
        if (body != null)
        {
            Vector3 p = body.localPosition;
            p.y = -BodyHalfHeight + Mathf.Sin(shake * 2f * Mathf.PI) * (.006f + .022f * boost + .004f * Mathf.Min(1f, Mathf.Abs(vx)));
            body.localPosition = p;
            body.localRotation = Quaternion.Euler(0f, 0f, lean);
        }
        if (plow != null) plow.localPosition = new Vector3(0f, -.08f * plowK, 0f);

        // 무한궤도: 이동 거리만큼 마디 그림을 넘기고 바퀴를 굴린다(앞으로 가면 바퀴는 시계 방향 = 음의 각).
        //   선회 뒤 Chassis가 상부와 반대로 놓이면(ChassisSign -1) 궤도 기준 앞이 반대다.
        treadDistance += vx * ChassisSign * dt;
        if (tread != null && treadFrames != null && treadFrames.Length > 0)
        {
            int frame = Mathf.FloorToInt(treadDistance / TreadStep) % treadFrames.Length;
            if (frame < 0) frame += treadFrames.Length;
            TreadFrame = frame;
            if (tread.sprite != treadFrames[frame]) tread.sprite = treadFrames[frame];
        }
        float roll = -treadDistance * Mathf.Rad2Deg;
        if (roadWheels != null)
            foreach (var w in roadWheels) if (w != null) w.localRotation = Quaternion.Euler(0f, 0f, roll / RoadRadius);
        if (sprocket != null) sprocket.localRotation = Quaternion.Euler(0f, 0f, roll / SprocketRadius);
        if (idler != null) idler.localRotation = Quaternion.Euler(0f, 0f, roll / IdlerRadius);
        gearAngle += dt * (35f + 420f * boost + 60f * Mathf.Abs(vx));
        if (gearBig != null) gearBig.localRotation = Quaternion.Euler(0f, 0f, -gearAngle);
        if (gearSmall != null) gearSmall.localRotation = Quaternion.Euler(0f, 0f, gearAngle * (16f / 11f));

        // 붐 · 스틱 · 드릴 · 날(자식 기준이므로 상대각). 보이는 각 = 논리 각 + 흔들림.
        float shownBoom = boomAngle + swayArm, shownStick = stickAngle + swayArm * 1.3f, shownDrill = drillAngle + swayArm * 1.3f + swayDrill;
        if (boom != null) boom.SetLocalPositionAndRotation(BoomRoot, Quaternion.Euler(0f, 0f, shownBoom));
        if (stick != null) stick.SetLocalPositionAndRotation(new Vector3(BoomLength, 0f, 0f), Quaternion.Euler(0f, 0f, shownStick - shownBoom));
        if (drill != null) drill.SetLocalPositionAndRotation(new Vector3(StickLength, 0f, 0f), Quaternion.Euler(0f, 0f, shownDrill - shownStick));
        if (bit != null) bit.SetLocalPositionAndRotation(new Vector3(BitBase + feed, 0f, 0f), Quaternion.identity);
        if (bitSleeve != null) bitSleeve.SetLocalPositionAndRotation(new Vector3(SleeveFront(feed), 0f, 0f), Quaternion.identity);
        PlaceCylinder(shownBoom);
        AdvanceDrill(dt);

        // 효과(선회 그림이 보이는 동안 나팔은 상부와 함께 숨긴다)
        if (exhaust != null && !turnShown)
            for (int i = 0; i < exhaust.Length; i++)
                if (exhaust[i] != null) SetGlow(exhaust[i], exhaustK > .02f, exhaustK * (.75f + .25f * Mathf.Sin(Time.time * 47f + i * 2.1f)));
    }

    // 날 그림: 나선 날 한 칸(360/날 수 도)마다 그림 전체 장 수. 한 프레임에 maxBitFramesPerStep장까지만 넘긴다(PioneerRig.AdvanceDrill과 같은 방식).
    private void AdvanceDrill(float dt)
    {
        int count = bitFrames != null && bitFrames.Length > 0 ? bitFrames.Length : fluteFrames != null ? fluteFrames.Length : 0;
        if (count == 0) return;
        float step = Mathf.Clamp(spin * dt * BitFlutes * count, -maxBitFramesPerStep, maxBitFramesPerStep);
        LastBitStep = step;
        bitPhase = Mathf.Repeat(bitPhase + step, count);
        int index = Mathf.Clamp(Mathf.FloorToInt(bitPhase), 0, count - 1);
        BitFrame = index;
        Swap(bitCone, bitFrames, index);
        Swap(bitConeSil, bitSilFrames, index);
        Swap(bitFlash, bitSilFrames, index);
        Swap(flutes, fluteFrames, index);
    }

    private static void Swap(SpriteRenderer r, Sprite[] frames, int index)
    {
        if (r == null || frames == null || index >= frames.Length || frames[index] == null) return;
        if (r.sprite != frames[index]) r.sprite = frames[index];
    }

    private void PlaceCylinder(float boomDegrees)
    {
        Vector2 lug = BoomRoot + Rotate(CylinderLug, boomDegrees);
        Vector2 d = lug - CylinderBase;
        float a = Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg;
        if (cylinderBarrel != null) cylinderBarrel.SetLocalPositionAndRotation(CylinderBase, Quaternion.Euler(0f, 0f, a));
        if (cylinderRod != null) cylinderRod.SetLocalPositionAndRotation(lug, Quaternion.Euler(0f, 0f, a + 180f));
    }

    private static Vector2 Rotate(Vector2 v, float degrees)
    {
        float c = Mathf.Cos(degrees * Mathf.Deg2Rad), s = Mathf.Sin(degrees * Mathf.Deg2Rad);
        return new Vector2(v.x * c - v.y * s, v.x * s + v.y * c);
    }

    // ----- 착암 Mask: 월드 바닥선(groundY) 위만 보이게 날 부품을 가린다. 같은 자리의 다른 적에 Mask가 섞이지 않도록 이 적을 Sorting Group으로 묶는다.
    public void BeginBoreMask(float groundY)
    {
        maskGroundY = groundY;
        if (maskActive || boreMask == null) { HoldBoreMask(); return; }
        maskActive = true;
        if (isolation == null)
        {
            isolation = GetComponent<SortingGroup>();
            if (isolation == null)
            {
                isolation = gameObject.AddComponent<SortingGroup>();
                isolation.enabled = false;
            }
        }
        isolationOwned = !isolation.enabled;
        if (isolationOwned)
        {
            FollowIsolationOrder();
            isolation.enabled = true;
        }
        int count = boreMasked != null ? boreMasked.Length : 0;
        if (savedInteractions == null || savedInteractions.Length != count) savedInteractions = new SpriteMaskInteraction[count];
        for (int i = 0; i < count; i++)
        {
            if (boreMasked[i] == null) continue;
            savedInteractions[i] = boreMasked[i].maskInteraction;
            boreMasked[i].maskInteraction = SpriteMaskInteraction.VisibleInsideMask;
        }
        boreMask.enabled = true;
        HoldBoreMask();
    }

    public void EndBoreMask()
    {
        if (!maskActive) return;
        maskActive = false;
        if (boreMask != null) boreMask.enabled = false;
        int count = boreMasked != null ? boreMasked.Length : 0;
        for (int i = 0; i < count && savedInteractions != null && i < savedInteractions.Length; i++)
            if (boreMasked[i] != null) boreMasked[i].maskInteraction = savedInteractions[i];
        if (isolation != null && isolationOwned) isolation.enabled = false;
        isolationOwned = false;
    }

    // 묶음은 본체가 지금 그려지는 순서를 따른다.
    private void FollowIsolationOrder()
    {
        if (isolation == null || !isolationOwned || boreMasked == null || boreMasked.Length == 0 || boreMasked[0] == null) return;
        var reference = boreMasked[0];
        if (isolation.sortingLayerID != reference.sortingLayerID) isolation.sortingLayerID = reference.sortingLayerID;
        if (isolation.sortingOrder != reference.sortingOrder) isolation.sortingOrder = reference.sortingOrder;
    }

    // Mask 아래 변을 바닥선에, 가로 가운데를 날 뿌리에 둔다. 화면 보간(FixedMotionBody)이 렌더 때 루트 차이만큼 옮기므로 그만큼 미리 뺀다.
    private void HoldBoreMask()
    {
        if (!maskActive || boreMask == null) return;
        FollowIsolationOrder();
        if (motionBody == null) motionBody = GetComponent<FixedMotionBody>();
        Vector2 shift = motionBody != null && motionBody.isActiveAndEnabled ? (Vector2)motionBody.PresentationPosition - (Vector2)transform.position : Vector2.zero;
        Vector2 center = new Vector2(BitBaseWorld.x, maskGroundY + boreMaskSize * .5f) - shift;
        var t = boreMask.transform;
        t.SetPositionAndRotation(new Vector3(center.x, center.y, t.position.z), Quaternion.identity);
    }

    // 쉬는 동안 굴뚝에서 작은 연기(브레이크·강경직 중에는 멈춤).
    private void IdleSmoke()
    {
        if (idlePuff == null || controller == null || turnShown || Time.time < nextPuff) return;
        nextPuff = Time.time + Random.Range(puffInterval.x, puffInterval.y) / (1f + 2f * boost);
        if (controller.IsKnockedDown || !controller.isActiveAndEnabled) return;
        var player = FeedbackPlayer.Instance;
        if (player != null) player.PlayExact(idlePuff, StackTopWorld, Quaternion.identity, controller);
    }

    private void SetGlow(SpriteRenderer r, bool on, float k)
    {
        bool show = on && k > .001f;
        if (r.enabled != show) r.enabled = show;
        if (!show) return;
        Material m = r.sharedMaterial;
        if (m == null || !m.HasProperty(IntensityId)) return;
        block ??= new MaterialPropertyBlock();
        r.GetPropertyBlock(block);
        block.SetFloat(IntensityId, m.GetFloat(IntensityId) * k);
        r.SetPropertyBlock(block);
    }
}
