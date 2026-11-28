using System;
using UnityEngine;
using UnityEngine.Rendering;

// 파이오니어(드릴 기관차 보스)의 기계 자세와 구동부를 한곳에서 움직인다.
// 외형은 3D 모델을 Blender로 렌더링한 Sprite 부품이다(tools/Art/PioneerModel.py → PioneerSprites.py → PioneerEnemySetup).
// - 차체 자세: 앞뒤 기울기(Pitch)와 땅속 깊이(BurrowDepth). 회전 중심은 몸 가운데·앞바퀴 접지점·뒷바퀴 접지점 중 패턴이 고른다.
// - 바퀴 6개·잭샤프트: 실제로 움직인 거리만큼 굴러간다. 렌더링한 24장(15도 간격)에서 가까운 장을 고르고 남은 각도만 돌려 이어 붙인다
//   (조명이 Sprite에 구워져 있어 통째로 돌리면 빛 방향이 같이 돈다 — 남는 각도는 최대 15도라 티가 나지 않는다).
//   연결봉 두 개는 크랭크 핀을 따라 원을 그리며 평행 이동한다(회전하지 않는다).
// - 드릴: 경첩에서 꺾이고(DrillAngle) 유압 램이 뻗으며(Extension) 나선 홈 8장을 위상에 맞춰 바꿔 돈다.
//   램은 2단이다. 안쪽 램(드릴과 함께 이동)이 1.9칸, 더 뻗으면 바깥 단(drillSleeve, 같은 램 그림)이 경첩에서 나와 사이를 잇는다(찌르기 3.4칸).
// - 방향 전환(TurnTo): 실제 회전대 차량처럼 몸 가운데 아래 유압 잭이 내려와 몸을 들고, 수직축으로 180도 돌아 내려놓는다.
//   회전 모습은 3D 모델을 0~90도(7.5도 간격) 돌려 렌더링한 13장이고, 90~180도는 좌우가 대칭인 모델이라 같은 장을 거울로 되짚는다
//   (회전 각 180-θ의 모습 = θ의 거울). 90도(드릴이 화면 쪽)에서 Facing을 뒤집는다.
// - 추진기 불꽃(Thrust 0~1)·굴뚝 연기·반동(Kick)·쉴드 브레이크 동안의 주저앉음.
// - 굴착 Mask: 바닥선 위만 보이게 해 드릴과 차체가 땅속으로 들어가고 나오는 모습을 자른다.
// 본체·부품의 Scale은 바꾸지 않는다(기계형 적 규칙). 불꽃 Sprite는 효과라 길이만 늘인다.
// 패턴은 목표 값만 정하고 실제 Transform은 Animator 다음(LateUpdate)에 이 컴포넌트가 쓴다. 이동·충돌은 모터가 그대로 맡는다.
[DefaultExecutionOrder(250)]
public sealed class PioneerRig : MonoBehaviour
{
    public enum PosePivot { Center, FrontWheel, RearWheel }
    public enum TurnStage { None, Lift, Yaw, Drop }

    [Header("Parts")]
    [SerializeField] private EnemyController controller;
    [Tooltip("FacingObject 아래에서 몸 전체(Model)를 기울이고 내리는 노드입니다.")]
    [SerializeField] private Transform rig;
    [Tooltip("드릴 밑동 축 중심(경첩). 드릴은 이 노드의 +X 방향으로 뻗습니다.")]
    [SerializeField] private Transform drillHinge;
    [Tooltip("드릴 원뿔·콜러·램을 함께 옮기는 노드(Extension).")]
    [SerializeField] private Transform drill;
    [SerializeField] private SpriteRenderer drillCone;
    [Tooltip("나선 홈 위상 순서의 드릴 몸통 그림(홈 한 칸 = 8장, 빨강).")]
    [SerializeField] private Sprite[] drillFrames;
    [Tooltip("드릴 날 나선(주황). 몸통 그림과 같은 위상으로 바꾼다.")]
    [SerializeField] private SpriteRenderer drillFluteRenderer;
    [SerializeField] private Sprite[] fluteFrames;
    [Tooltip("드릴을 램 길이보다 더 뻗을 때 경첩에서 나오는 바깥 단(안쪽 램과 같은 그림, 경첩 아래).")]
    [SerializeField] private SpriteRenderer drillSleeve;
    [Tooltip("안쪽 램이 덮는 길이(칸). 이보다 더 뻗으면 바깥 단이 나온다.")]
    [SerializeField, Min(.1f)] private float sleeveLength = 1.75f;
    [SerializeField, Min(1)] private int drillFlutes = 4;

    [Tooltip("뒤에서 앞 순서의 바퀴입니다.")]
    [SerializeField] private SpriteRenderer[] wheels;
    [SerializeField] private SpriteRenderer jackshaft;
    [Tooltip("바퀴가 시계 방향으로 15도씩 돈 그림 24장.")]
    [SerializeField] private Sprite[] wheelFrames;
    [SerializeField] private Sprite[] jackshaftFrames;
    [Tooltip("두 연결봉(뒤·앞). 렌더링 자세는 크랭크 핀 각도 0(바퀴 중심 + 반지름 방향 앞)입니다.")]
    [SerializeField] private Transform[] rods;

    [Tooltip("추진기 노즐 끝(불꽃이 나오는 곳). 불꽃은 이 노드의 -X 방향으로 나간다.")]
    [SerializeField] private Transform[] thrusterPorts;
    [Tooltip("노즐마다 하나씩 있는 불꽃 원뿔 Sprite(효과)입니다. 길이(localScale.x)만 바꾼다.")]
    [SerializeField] private SpriteRenderer[] flameCones;
    [SerializeField] private ParticleSystem[] flameSparks;
    [SerializeField] private ParticleSystem stackSmoke;
    [SerializeField] private Transform stackPort;
    [Tooltip("땅속에 있는 동안 끄는 피격 Collider입니다(모터 Collider는 루트에 따로 있습니다).")]
    [SerializeField] private Collider2D hitBox;

    [Header("Turn (turntable)")]
    [Tooltip("옆모습 부품(몸체·바퀴·드릴·발광 등). 회전하는 동안 숨기고 회전 그림 한 장으로 대신한다.")]
    [SerializeField] private Renderer[] sideRenderers;
    [Tooltip("옆모습 피격 깜빡임 실루엣(회전 동안 숨긴다).")]
    [SerializeField] private SpriteRenderer[] sideOverlays;
    [SerializeField] private SpriteRenderer turnRenderer;
    [SerializeField] private SpriteRenderer turnOverlay;
    [Tooltip("회전 0도 → 90도 그림(드릴이 화면 쪽을 볼 때 끝).")]
    [SerializeField] private Sprite[] turnFrames;
    [SerializeField] private Sprite[] turnOverlayFrames;
    [Tooltip("몸 가운데 아래 회전대 잭 기둥(접힌 위치 = 몸 속).")]
    [SerializeField] private Transform jackColumn;
    [SerializeField, Min(0f)] private float jackStroke = .55f;
    [SerializeField, Min(0f)] private float liftHeight = .42f;
    [SerializeField, Min(.05f)] private float liftTime = .24f;
    [SerializeField, Min(.05f)] private float yawTime = .62f;
    [SerializeField, Min(.05f)] private float dropTime = .2f;
    [SerializeField] private FeedbackDataSO turnLiftFeedback;
    [SerializeField] private FeedbackDataSO turnLandFeedback;

    [Header("Burrow Mask")]
    [SerializeField] private SpriteMask burrowMask;
    [Tooltip("굴착 동안 바닥선 위만 보이게 자를 Renderer입니다(외형과 피격 깜빡임 실루엣).")]
    [SerializeField] private SpriteRenderer[] maskedRenderers;

    [Header("Geometry (root local, level, facing right)")]
    [SerializeField] private float feetY = -1.725f;
    [SerializeField] private Vector2 centerPivot = new(0f, 0f);
    [SerializeField] private Vector2 frontWheelPivot = new(3.05f, -1.725f);
    [SerializeField] private Vector2 rearWheelPivot = new(-2.45f, -1.725f);
    [Tooltip("바닥 맞춤과 벽 여유에 쓰는 차체 외곽 점입니다(드릴은 제외 — 드릴은 땅·벽에 박힐 수 있다).")]
    [SerializeField] private Vector2[] hull = Array.Empty<Vector2>();
    [SerializeField, Min(.1f)] private float drillLength = 5.25f;
    [SerializeField, Min(.05f)] private float wheelRadius = .36f;
    [SerializeField, Min(0f)] private float crankRadius = .14f;
    [Tooltip("크랭크 핀 원의 세로 축소(카메라가 내려다본 만큼)")]
    [SerializeField, Min(0f)] private float crankVerticalScale = .985f;
    [SerializeField, Min(0f)] private float wallMargin = .04f;
    [SerializeField, Min(0f)] private float maxExtension = 3.6f;

    [Header("Spin")]
    [SerializeField, Min(.1f)] private float spinResponse = 6f;
    [Tooltip("한 프레임에 넘기는 드릴 그림 수의 상한(거꾸로 도는 착시 방지).")]
    [SerializeField, Min(.5f)] private float maxDrillFramesPerStep = 3f;
    [SerializeField, Min(0f)] private float idleSpin = .5f;
    [SerializeField, Min(0f)] private float spinPerMoveSpeed = .12f;
    [Tooltip("공중·땅속에서 바퀴 회전이 줄어드는 정도(초당)입니다.")]
    [SerializeField, Min(0f)] private float freeWheelDamping = 1.6f;
    [Tooltip("한 프레임에 바퀴가 도는 각도의 상한(거꾸로 도는 착시 방지 — 바큇살 10개 = 36도 주기의 절반 아래).")]
    [SerializeField, Min(1f)] private float maxWheelStepDegrees = 16f;

    [Header("Thrusters")]
    [SerializeField, Min(0f)] private float flameLength = 2.4f;
    [SerializeField, Min(0f)] private float pilotFlameLength = .5f;
    [Tooltip("불꽃 원뿔 폭 배율(노즐 출구 지름에 맞춘다)")]
    [SerializeField, Min(.1f)] private float flameWidth = 1.7f;
    [SerializeField, Min(0f)] private float flameResponse = 14f;
    [SerializeField, Min(0f)] private float sparksPerSecond = 80f;

    [Header("Stack Smoke")]
    [SerializeField, Min(0f)] private float smokeIdleRate = 3f;
    [SerializeField, Min(0f)] private float smokePerSpeed = .7f;
    [SerializeField, Min(0f)] private float smokeBoostRate = 24f;

    [Header("Kick (recoil)")]
    [SerializeField, Min(0f)] private float kickDamping = 6.5f;
    [SerializeField, Min(0f)] private float kickFrequency = 15f;

    [Header("Shield Break")]
    [Tooltip("쉴드 브레이크 동안 앞으로 주저앉는 각도(도)입니다.")]
    [SerializeField] private float breakSlumpDegrees = -2.5f;
    [SerializeField, Min(.01f)] private float breakSlumpTime = .35f;
    [SerializeField] private FeedbackDataSO breakSparkFeedback;
    [SerializeField, Min(.05f)] private float breakSparkInterval = .55f;

    // 패턴이 정하는 목표 값. ResetMechanism으로 기본 자세(수평·접힘·순찰 회전·불꽃 꺼짐)로 돌아간다.
    public float Pitch { get; set; }
    public PosePivot Pivot { get; set; }
    public bool GroundSnap { get; set; } = true;
    public float BurrowDepth { get; set; }
    public float DrillAngle { get; set; }
    public float Extension { get; set; }
    // 0보다 작으면 대기 회전(이동 속도에 비례)을 쓴다.
    public float DrillSpinTarget { get; set; } = -1f;
    public float Thrust { get; set; }
    // NaN이면 실제 이동 거리로 굴린다. 값이 있으면 초당 회전수로 헛바퀴를 돈다(+ = 앞으로 구르는 방향).
    public float WheelSpinOverride { get; set; } = float.NaN;
    public float SmokeBoost { get; set; }

    public float DrillSpin { get; private set; }
    public float DrillLength => drillLength;
    public float FeetY => feetY;
    public float WheelRadius => wheelRadius;
    public float VisualHeight
    {
        get
        {
            float low = feetY, high = feetY;
            if (hull != null) foreach (var point in hull) { low = Mathf.Min(low, point.y); high = Mathf.Max(high, point.y); }
            return high - low;
        }
    }
    public bool IsMaskActive => maskActive;
    public bool IsHittable => hitBox == null || hitBox.enabled;
    public bool IsBreakSlumped => breakActive;
    public int GrooveFrame => drillFrames != null && drillFrames.Length > 0 ? Mathf.FloorToInt(drillFrame) : 0;
    public int WheelFrame => wheelFrameIndex;
    // 앞으로 구르면 늘어나는 바퀴 각도(도, 시계 방향)
    public float WheelAngle => wheelTurn;
    public float FlameLevel => flameLevel;
    public bool IsTurning => turnStage != TurnStage.None;
    public TurnStage CurrentTurnStage => turnStage;
    public int TurnFrameIndex { get; private set; } = -1;
    public float TurnYaw { get; private set; }
    public int TurnCount { get; private set; }
    public float TurnDuration => (liftTime + yawTime + dropTime) / Mathf.Max(.25f, turnSpeed);
    public float BaseTurnDuration => liftTime + yawTime + dropTime;
    // 검증용: 마지막으로 적용한 자세
    public float AppliedPitch { get; private set; }
    public Vector2 AppliedOffset { get; private set; }

    private float drillFrame;
    private float wheelTurn;
    private float wheelSpeed;
    private int wheelFrameIndex;
    private float flameLevel;
    private float lastRootX;
    private bool hasLastRoot;
    private float kickAmplitude, kickAge = 99f;
    private bool breakActive;
    private float breakBlend;
    private float nextBreakSpark;
    private EnemyShieldSystem shield;
    private Vector2[] wheelCenters;
    private Vector2 jackshaftCenter;
    private Vector3[] rodRest;
    private Vector3 jackRest;
    private Vector3 stackRest;
    private bool maskActive;
    private float maskGroundY;
    private SortingGroup isolation;
    private bool isolationOwned;
    private SpriteMaskInteraction[] savedInteractions;
    private FixedMotionBody motionBody;
    private float roomLeft = float.PositiveInfinity, roomRight = float.PositiveInfinity;
    private ParticleSystem.EmissionModule[] sparkEmission;
    private ParticleSystem.EmissionModule smokeEmission;
    private bool hasSmoke;
    private TurnStage turnStage;
    private float turnAge;
    private float turnSpeed = 1f;
    private int turnTarget;
    private bool turnFlipped;
    private float turnLift;
    private bool[] sideEnabled;

    private void Awake()
    {
        if (controller == null) controller = GetComponent<EnemyController>();
        int count = wheels != null ? wheels.Length : 0;
        wheelCenters = new Vector2[count];
        for (int i = 0; i < count; i++)
            if (wheels[i] != null) wheelCenters[i] = wheels[i].transform.localPosition;
        if (jackshaft != null) jackshaftCenter = jackshaft.transform.localPosition;
        rodRest = new Vector3[rods != null ? rods.Length : 0];
        for (int i = 0; i < rodRest.Length; i++)
            if (rods[i] != null) rodRest[i] = rods[i].localPosition;
        if (jackColumn != null) jackRest = jackColumn.localPosition;
        if (stackPort != null) stackRest = stackPort.localPosition;
        if (burrowMask != null) burrowMask.enabled = false;
        sparkEmission = new ParticleSystem.EmissionModule[flameSparks != null ? flameSparks.Length : 0];
        for (int i = 0; i < sparkEmission.Length; i++)
            if (flameSparks[i] != null) sparkEmission[i] = flameSparks[i].emission;
        if (stackSmoke != null) { smokeEmission = stackSmoke.emission; hasSmoke = true; }
        sideEnabled = new bool[sideRenderers != null ? sideRenderers.Length : 0];
    }

    private void OnEnable()
    {
        ResetMechanism();
        DrillSpin = idleSpin;
        flameLevel = 0f;
        hasLastRoot = false;
        kickAge = 99f;
        breakActive = false;
        breakBlend = 0f;
        SubscribeShield(true);
        AbortTurn();
        ApplyFlames(0f);
        ApplyPose();
    }

    private void OnDisable()
    {
        // Pool 반환·사망 때 Mask·피격 Collider·불꽃·회전 표시를 평소 상태로 되돌린다.
        SubscribeShield(false);
        EndBurrowMask();
        SetHittable(true);
        AbortTurn();
        ResetMechanism();
        flameLevel = 0f;
        ApplyFlames(0f);
        ApplyPose();
    }

    /// <summary>기본 자세(수평·드릴 접힘·대기 회전·불꽃 꺼짐·벽 여유 없음)로 돌아간다. Mask·피격·회전 상태는 바꾸지 않는다.</summary>
    public void ResetMechanism()
    {
        Pitch = 0f;
        Pivot = PosePivot.Center;
        GroundSnap = true;
        BurrowDepth = 0f;
        DrillAngle = 0f;
        Extension = 0f;
        DrillSpinTarget = -1f;
        Thrust = 0f;
        WheelSpinOverride = float.NaN;
        SmokeBoost = 0f;
        ClearSideRoom();
    }

    private void LateUpdate()
    {
        float dt = Time.deltaTime;
        int facing = controller != null && controller.Facing < 0 ? -1 : 1;
        float rootX = transform.position.x;
        float moved = hasLastRoot && dt > 0f ? (rootX - lastRootX) * facing / dt : 0f;
        lastRootX = rootX;
        hasLastRoot = true;
        moved = Mathf.Clamp(moved, -40f, 40f);

        // 드릴 회전: 목표가 있으면 그 값, 없으면 이동 속도에 비례하는 대기 회전
        float target = DrillSpinTarget >= 0f ? DrillSpinTarget : idleSpin + Mathf.Abs(moved) * spinPerMoveSpeed;
        DrillSpin = Mathf.Lerp(DrillSpin, target, 1f - Mathf.Exp(-spinResponse * dt));
        AdvanceDrill(DrillSpin * dt);

        // 바퀴: 헛바퀴 지정 → 그 회전수, 바닥에 있으면 실제 이동 거리, 공중·땅속이면 서서히 멈춘다. 회전대에 들린 동안은 멈춘다.
        bool grounded = controller != null && controller.IsGrounded && BurrowDepth <= .01f && !IsTurning;
        if (IsTurning) wheelSpeed = 0f;
        else if (!float.IsNaN(WheelSpinOverride)) wheelSpeed = WheelSpinOverride * 360f;
        else if (grounded) wheelSpeed = moved / Mathf.Max(.05f, wheelRadius) * Mathf.Rad2Deg;
        else wheelSpeed *= Mathf.Exp(-freeWheelDamping * dt);
        float step = Mathf.Clamp(wheelSpeed * dt, -maxWheelStepDegrees, maxWheelStepDegrees);
        wheelTurn = Mathf.Repeat(wheelTurn + step, 360f);

        // 불꽃은 빠르게 따라가고, 꺼질 때는 조금 더 빨리 줄인다.
        float flameTarget = IsTurning ? 0f : Mathf.Clamp01(Thrust);
        float response = flameTarget > flameLevel ? flameResponse : flameResponse * 1.6f;
        flameLevel = Mathf.Lerp(flameLevel, flameTarget, 1f - Mathf.Exp(-response * dt));
        if (flameLevel < .005f && flameTarget <= 0f) flameLevel = 0f;
        ApplyFlames(dt);
        ApplySmoke(Mathf.Abs(moved));

        kickAge += dt;
        UpdateBreak(dt);
        UpdateTurn(dt);
        ApplyPose();
        HoldMask();
        FollowIsolationOrder();
    }

    private void AdvanceDrill(float turns)
    {
        if (drillCone == null || drillFrames == null || drillFrames.Length == 0) return;
        int count = drillFrames.Length;
        // 홈 한 칸(360/홈 수 도)마다 그림 count장. 한 바퀴 = 홈 수 × count장.
        float step = Mathf.Clamp(turns * drillFlutes * count, -maxDrillFramesPerStep, maxDrillFramesPerStep);
        drillFrame = Mathf.Repeat(drillFrame + step, count);
        int index = Mathf.Clamp(Mathf.FloorToInt(drillFrame), 0, count - 1);
        if (drillCone.sprite != drillFrames[index]) drillCone.sprite = drillFrames[index];
        if (drillFluteRenderer != null && fluteFrames != null && index < fluteFrames.Length && drillFluteRenderer.sprite != fluteFrames[index])
            drillFluteRenderer.sprite = fluteFrames[index];
    }

    /// <summary>지금 목표 값으로 Transform을 바로 맞춘다. 패턴이 같은 프레임에 드릴 위치를 읽거나 몸통 판정을 쓰기 전에 부른다.</summary>
    public void ApplyPose()
    {
        if (rig == null) return;
        float kick = kickAge < 3f ? kickAmplitude * Mathf.Exp(-kickDamping * kickAge) * Mathf.Cos(kickFrequency * kickAge) : 0f;
        float angle = Pitch + kick + breakSlumpDegrees * breakBlend;
        Vector2 pivot = Pivot switch
        {
            PosePivot.FrontWheel => frontWheelPivot,
            PosePivot.RearWheel => rearWheelPivot,
            _ => centerPivot
        };
        // 주저앉음은 앞바퀴를 축으로 한다(지정한 축이 가운데일 때만).
        if (Pivot == PosePivot.Center && breakBlend > 0f && Mathf.Abs(Pitch) < .01f) pivot = frontWheelPivot;
        var rotation = Quaternion.Euler(0f, 0f, angle);
        Vector2 offset = pivot - (Vector2)(rotation * pivot);
        float lowest = float.PositiveInfinity, left = float.PositiveInfinity, right = float.NegativeInfinity;
        if (hull != null)
            foreach (var point in hull)
            {
                Vector2 p = (Vector2)(rotation * point) + offset;
                lowest = Mathf.Min(lowest, p.y);
                left = Mathf.Min(left, p.x);
                right = Mathf.Max(right, p.x);
            }
        if (wheelCenters != null)
            foreach (var center in wheelCenters)
            {
                Vector2 p = (Vector2)(rotation * center) + offset;
                lowest = Mathf.Min(lowest, p.y - wheelRadius);
                left = Mathf.Min(left, p.x - wheelRadius);
                right = Mathf.Max(right, p.x + wheelRadius);
            }
        if (!float.IsInfinity(lowest))
        {
            if (GroundSnap) offset.y += feetY - lowest;
            offset.x += SideShift(left, right);
        }
        offset.y -= Mathf.Max(0f, BurrowDepth);
        offset.y += turnLift;
        rig.localPosition = new Vector3(offset.x, offset.y, rig.localPosition.z);
        rig.localRotation = rotation;
        AppliedPitch = angle;
        AppliedOffset = offset;
        ApplyWheels();
        ApplyDrill();
    }

    private void ApplyWheels()
    {
        int count = wheelFrames != null ? wheelFrames.Length : 0;
        float stepDeg = count > 0 ? 360f / count : 360f;
        int index = count > 0 ? Mathf.FloorToInt(wheelTurn / stepDeg) % count : 0;
        float residual = wheelTurn - index * stepDeg;
        wheelFrameIndex = index;
        if (wheels != null)
            foreach (var wheel in wheels)
            {
                if (wheel == null) continue;
                if (count > 0 && wheel.sprite != wheelFrames[index]) wheel.sprite = wheelFrames[index];
                wheel.transform.localRotation = Quaternion.Euler(0f, 0f, -residual);
            }
        if (jackshaft != null)
        {
            int jc = jackshaftFrames != null ? jackshaftFrames.Length : 0;
            if (jc > 0)
            {
                float js = 360f / jc;
                int ji = Mathf.FloorToInt(wheelTurn / js) % jc;
                if (jackshaft.sprite != jackshaftFrames[ji]) jackshaft.sprite = jackshaftFrames[ji];
                jackshaft.transform.localRotation = Quaternion.Euler(0f, 0f, -(wheelTurn - ji * js));
            }
        }
        // 크랭크 핀은 시계 방향으로 돈다(화면 각도 = -바퀴 각도). 렌더링 자세(핀 각도 0)에서 벗어난 만큼 연결봉을 옮긴다.
        float a = -wheelTurn * Mathf.Deg2Rad;
        var shift = new Vector3((Mathf.Cos(a) - 1f) * crankRadius, Mathf.Sin(a) * crankRadius * crankVerticalScale, 0f);
        if (rods != null)
            for (int i = 0; i < rods.Length; i++)
                if (rods[i] != null) rods[i].localPosition = rodRest[i] + shift;
    }

    private void ApplyDrill()
    {
        if (drillHinge != null) drillHinge.localRotation = Quaternion.Euler(0f, 0f, DrillAngle);
        float extension = Mathf.Clamp(Extension, 0f, maxExtension);
        if (drill != null) drill.localPosition = new Vector3(extension, 0f, drill.localPosition.z);
        // 바깥 단: 안쪽 램이 덮지 못하는 만큼만 경첩에서 나온다(앞 끝 = 뻗은 길이 - 안쪽 램 길이, 경첩 안쪽에 남은 부분은 몸통이 가린 자리).
        if (drillSleeve != null)
        {
            float front = Mathf.Clamp(extension - sleeveLength, 0f, sleeveLength);
            bool show = extension > sleeveLength - .1f;
            if (drillSleeve.enabled != show) drillSleeve.enabled = show;
            drillSleeve.transform.localPosition = new Vector3(front, 0f, drillSleeve.transform.localPosition.z);
        }
    }

    // 불꽃 원뿔은 효과 Sprite라 길이(localScale.x)를 바꾼다. 같은 값으로 깜빡이지 않게 시간 기반 흔들림만 더한다.
    private void ApplyFlames(float dt)
    {
        float level = flameLevel;
        float t = Time.time;
        if (flameCones != null)
            for (int i = 0; i < flameCones.Length; i++)
            {
                var cone = flameCones[i];
                if (cone == null) continue;
                bool on = level > .02f;
                if (cone.enabled != on) cone.enabled = on;
                if (!on) continue;
                float flicker = 1f + .1f * Mathf.Sin(t * 41f + i * 1.7f) + .06f * Mathf.Sin(t * 67f + i * 2.9f);
                float length = Mathf.Lerp(pilotFlameLength, flameLength, Mathf.Clamp01((level - .15f) / .85f)) * flicker;
                float width = Mathf.Lerp(.55f, 1f, level) * flameWidth;
                cone.transform.localScale = new Vector3(length, width, 1f);
            }
        for (int i = 0; i < sparkEmission.Length; i++)
        {
            if (flameSparks[i] == null) continue;
            float rate = level > .25f ? sparksPerSecond * level : 0f;
            sparkEmission[i].rateOverTimeMultiplier = rate;
            if (rate > 0f && !flameSparks[i].isPlaying) flameSparks[i].Play(false);
        }
    }

    private void ApplySmoke(float speed)
    {
        if (!hasSmoke) return;
        float rate = BurrowDepth > .5f ? 0f : smokeIdleRate + speed * smokePerSpeed + SmokeBoost * smokeBoostRate + (breakActive ? smokeBoostRate * .5f : 0f);
        smokeEmission.rateOverTimeMultiplier = rate;
        if (rate > 0f && !stackSmoke.isPlaying) stackSmoke.Play(false);
    }

    /// <summary>굴뚝에서 연기 덩어리를 한 번에 내보낸다(포격 발사 등).</summary>
    public void PuffSmoke(int count)
    {
        if (stackSmoke == null || count <= 0) return;
        if (!stackSmoke.isPlaying) stackSmoke.Play(false);
        stackSmoke.Emit(count);
    }

    /// <summary>차체 반동. 양수면 앞이 들리고 음수면 앞이 숙여진다. 빠르게 흔들리며 가라앉는다.</summary>
    public void Kick(float degrees)
    {
        kickAmplitude = degrees;
        kickAge = 0f;
    }

    // ===================== 방향 전환(회전대)
    /// <summary>dir 쪽을 보도록 돈다. 이미 그쪽이면 아무것도 하지 않고 false. 도는 동안 패턴은 이동을 멈추고 IsTurning이 끝나기를 기다린다.
    /// speed는 회전대 세 단계(들기·돌기·내려놓기) 시간의 배속이다(분출 자리 잡기처럼 빠르게 이어야 할 때 1보다 크게).</summary>
    public bool TurnTo(int dir, float speed = 1f)
    {
        turnSpeed = Mathf.Clamp(speed, .25f, 4f);
        dir = dir < 0 ? -1 : 1;
        if (controller == null) return false;
        if (IsTurning) { turnTarget = dir; return true; }
        if (controller.Facing == dir) return false;
        if (turnFrames == null || turnFrames.Length < 2 || turnRenderer == null)
        {
            controller.FacingUpdate(dir);
            return false;
        }
        turnTarget = dir;
        turnFlipped = false;
        turnStage = TurnStage.Lift;
        turnAge = 0f;
        TurnCount++;
        Play(turnLiftFeedback, FeetPoint());
        return true;
    }

    /// <summary>목표 쪽(플레이어 등)의 x가 몸 앞에 있는지 보고 필요하면 돈다.</summary>
    public bool TurnToward(float worldX, float speed = 1f) => TurnTo(worldX >= transform.position.x ? 1 : -1, speed);

    private void UpdateTurn(float dt)
    {
        if (turnStage == TurnStage.None) return;
        turnAge += dt * turnSpeed;
        switch (turnStage)
        {
            case TurnStage.Lift:
            {
                float k = Mathf.Clamp01(turnAge / liftTime);
                float e = k * k * (3f - 2f * k);
                SetJack(e);
                turnLift = liftHeight * Mathf.Clamp01((e - .35f) / .65f);
                if (k >= 1f) { turnStage = TurnStage.Yaw; turnAge = 0f; ShowTurn(true); }
                break;
            }
            case TurnStage.Yaw:
            {
                float k = Mathf.Clamp01(turnAge / yawTime);
                // 무거운 몸: 천천히 출발해 가운데서 빠르고 끝에서 감속(0 → 180도)
                float yaw = 180f * (k * k * (3f - 2f * k));
                if (!turnFlipped && yaw >= 90f)
                {
                    turnFlipped = true;
                    controller.FacingUpdate(turnTarget);
                }
                float shown = yaw <= 90f ? yaw : 180f - yaw;
                SetTurnFrame(shown);
                turnLift = liftHeight * (1f + .04f * Mathf.Sin(k * Mathf.PI));
                if (k >= 1f)
                {
                    if (!turnFlipped) { turnFlipped = true; controller.FacingUpdate(turnTarget); }
                    ShowTurn(false);
                    turnStage = TurnStage.Drop;
                    turnAge = 0f;
                }
                break;
            }
            case TurnStage.Drop:
            {
                float k = Mathf.Clamp01(turnAge / dropTime);
                float e = k * k;
                turnLift = liftHeight * (1f - e);
                SetJack(1f - Mathf.Clamp01((k - .5f) / .5f));
                if (k >= 1f)
                {
                    turnLift = 0f;
                    SetJack(0f);
                    turnStage = TurnStage.None;
                    TurnFrameIndex = -1;
                    Kick(-1.2f);
                    Play(turnLandFeedback, FeetPoint());
                }
                break;
            }
        }
    }

    private void SetJack(float extend)
    {
        if (jackColumn == null) return;
        bool show = extend > .001f;
        if (jackColumn.gameObject.activeSelf != show) jackColumn.gameObject.SetActive(show);
        jackColumn.localPosition = jackRest + Vector3.down * (jackStroke * extend);
    }

    private void SetTurnFrame(float yaw)
    {
        TurnYaw = yaw;
        int last = turnFrames.Length - 1;
        int index = Mathf.Clamp(Mathf.RoundToInt(yaw / 90f * last), 0, last);
        TurnFrameIndex = index;
        if (turnRenderer.sprite != turnFrames[index]) turnRenderer.sprite = turnFrames[index];
        if (turnOverlay != null && turnOverlayFrames != null && index < turnOverlayFrames.Length && turnOverlay.sprite != turnOverlayFrames[index])
            turnOverlay.sprite = turnOverlayFrames[index];
        // 굴뚝 연기 출구도 회전을 따라 축 쪽으로 모였다 벌어진다.
        if (stackPort != null)
            stackPort.localPosition = new Vector3(stackRest.x * Mathf.Cos(yaw * Mathf.Deg2Rad), stackRest.y, stackRest.z);
    }

    private void ShowTurn(bool turning)
    {
        if (sideRenderers != null)
            for (int i = 0; i < sideRenderers.Length; i++)
            {
                var r = sideRenderers[i];
                if (r == null) continue;
                if (turning) { sideEnabled[i] = r.enabled; r.enabled = false; }
                else r.enabled = sideEnabled[i];
            }
        if (sideOverlays != null)
            foreach (var o in sideOverlays)
                if (o != null) o.enabled = !turning;
        if (turnRenderer != null) turnRenderer.enabled = turning;
        if (turnOverlay != null) turnOverlay.enabled = turning;
        if (!turning && stackPort != null) stackPort.localPosition = stackRest;
    }

    // 회전 중 끊기면(사망·풀 반환·패턴 강제 종료) 옆모습으로 바로 돌아간다. 반전이 아직이면 목표 쪽으로 바로 돌린다.
    public void AbortTurn()
    {
        if (turnStage == TurnStage.None)
        {
            if (turnRenderer != null && turnRenderer.enabled) ShowTurn(false);
            SetJack(0f);
            turnLift = 0f;
            return;
        }
        if (turnStage == TurnStage.Yaw) ShowTurn(false);
        if (!turnFlipped && controller != null && turnTarget != 0) controller.FacingUpdate(turnTarget);
        turnStage = TurnStage.None;
        TurnFrameIndex = -1;
        turnLift = 0f;
        SetJack(0f);
    }

    private Vector2 FeetPoint() => new(transform.position.x, transform.position.y + feetY);

    private void Play(FeedbackDataSO feedback, Vector2 position)
    {
        if (feedback == null) return;
        var player = FeedbackPlayer.Instance;
        if (player != null) player.PlayExact(feedback, position, Quaternion.identity, controller);
    }

    // 회전한 외형이 양옆 벽 안에 들도록 Rig를 옆으로 옮길 양(Facing 기준 로컬). 양쪽이 다 좁으면 가운데에 둔다.
    private float SideShift(float left, float right)
    {
        if (float.IsInfinity(roomLeft) && float.IsInfinity(roomRight)) return 0f;
        int facing = controller != null && controller.Facing < 0 ? -1 : 1;
        float back = facing > 0 ? roomLeft : roomRight;
        float front = facing > 0 ? roomRight : roomLeft;
        float low = -back + wallMargin, high = front - wallMargin;
        if (high - low < right - left) return (low + high) * .5f - (left + right) * .5f;
        if (right > high) return high - right;
        if (left < low) return low - left;
        return 0f;
    }

    /// <summary>모터 질의로 루트 중심 높이(와 추가 높이)에서 양옆 벽까지의 거리를 재서 자세가 벽을 넘지 않게 한다.</summary>
    public void MeasureSideRoom(float maxDistance, params float[] heightOffsets)
    {
        if (controller == null || controller.Motor == null) { ClearSideRoom(); return; }
        roomLeft = roomRight = float.PositiveInfinity;
        Vector2 root = transform.position;
        foreach (float height in heightOffsets)
        {
            Vector2 origin = root + Vector2.up * height;
            var left = controller.Motor.RaycastEnvironment(origin, Vector2.left, maxDistance);
            var right = controller.Motor.RaycastEnvironment(origin, Vector2.right, maxDistance);
            if (left.collider != null) roomLeft = Mathf.Min(roomLeft, left.distance);
            if (right.collider != null) roomRight = Mathf.Min(roomRight, right.distance);
        }
    }

    public void ClearSideRoom() => roomLeft = roomRight = float.PositiveInfinity;

    // 월드 좌표(ApplyPose 뒤에 읽는다)
    public Vector2 DrillBaseWorld => drill != null ? (Vector2)drill.position : (Vector2)transform.position;
    public Vector2 DrillDirectionWorld => drillHinge != null ? ((Vector2)drillHinge.TransformDirection(Vector3.right)).normalized : Vector2.right;
    public Vector2 DrillTipWorld => drill != null ? (Vector2)drill.TransformPoint(new Vector3(drillLength, 0f, 0f)) : (Vector2)transform.position;
    public Vector2 HingeWorld => drillHinge != null ? (Vector2)drillHinge.position : (Vector2)transform.position;
    // 쉬는 자세(수평·접힘)에서 루트부터 드릴 끝까지의 앞쪽 거리와 드릴 축 높이(루트 기준). 돌진이 드릴 끝으로 벽을 미리 본다.
    public float DrillReach => drillHinge != null ? drillHinge.localPosition.x + drillLength : drillLength;
    public float DrillAxisHeight => drillHinge != null ? drillHinge.localPosition.y : 0f;
    public float MaxExtension => maxExtension;
    public Vector2 StackPortWorld => stackPort != null ? (Vector2)stackPort.position : (Vector2)transform.position + Vector2.up * 3f;
    public Vector2 StackDirectionWorld => stackPort != null ? ((Vector2)stackPort.TransformDirection(Vector3.up)).normalized : Vector2.up;
    public int ThrusterCount => thrusterPorts != null ? thrusterPorts.Length : 0;
    public Vector2 ThrusterPortWorld(int index)
        => thrusterPorts != null && index >= 0 && index < thrusterPorts.Length && thrusterPorts[index] != null
            ? (Vector2)thrusterPorts[index].position : (Vector2)transform.position;
    public float FeetWorldY => transform.position.y + feetY;
    public int WheelCount => wheels != null ? wheels.Length : 0;

    /// <summary>index번 바퀴(뒤 → 앞 순서)가 바닥에 닿는 점(월드). 바퀴가 없으면 발밑 가운데.</summary>
    public Vector2 WheelContactWorld(int index)
    {
        if (wheels == null || wheels.Length == 0) return new Vector2(transform.position.x, FeetWorldY);
        var wheel = wheels[Mathf.Clamp(index, 0, wheels.Length - 1)];
        return wheel != null ? new Vector2(wheel.transform.position.x, FeetWorldY) : new Vector2(transform.position.x, FeetWorldY);
    }

    /// <summary>꼬리 끝(노즐 끝, 몸 가운데 높이)의 월드 점. 후방 돌진의 예고·충돌 위치에 쓴다.</summary>
    public Vector2 RearEndWorld
    {
        get
        {
            float rear = 0f;
            if (hull != null) foreach (var point in hull) rear = Mathf.Min(rear, point.x);
            int facing = controller != null && controller.Facing < 0 ? -1 : 1;
            return new Vector2(transform.position.x + facing * rear, FeetWorldY + 1.4f);
        }
    }

    // 검증용: 지금 자세의 외형 외곽 점(월드)
    public Vector2[] HullWorld()
    {
        if (hull == null || rig == null) return Array.Empty<Vector2>();
        var points = new Vector2[hull.Length];
        for (int i = 0; i < hull.Length; i++) points[i] = rig.TransformPoint(hull[i]);
        return points;
    }

    /// <summary>지금 자세에서 차체 외곽·바퀴 중 가장 낮은 점의 월드 높이(드릴 제외). 몸 전체가 바닥 위로 나왔는지 볼 때 쓴다.</summary>
    public float LowestVisualWorldY()
    {
        float lowest = LowestWheelWorldY();
        if (hull != null && rig != null)
            foreach (var point in hull) lowest = Mathf.Min(lowest, rig.TransformPoint(point).y);
        return lowest;
    }

    // 검증용: 바퀴 아래 끝(월드)의 가장 낮은 높이
    public float LowestWheelWorldY()
    {
        float lowest = float.PositiveInfinity;
        if (wheels != null)
            foreach (var wheel in wheels)
                if (wheel != null) lowest = Mathf.Min(lowest, wheel.transform.position.y - wheelRadius);
        return lowest;
    }

    public void SetHittable(bool value)
    {
        if (hitBox != null && hitBox.enabled != value) hitBox.enabled = value;
    }

    // ===================== Shield Break: 앞으로 주저앉고 연기·불꽃을 튄다(AI는 정지 상태)
    private void SubscribeShield(bool value)
    {
        if (value)
        {
            if (shield == null && controller != null && controller.Health != null) shield = controller.Health.enemyShieldSystem;
            if (shield != null) { shield.OnBreak -= HandleBreak; shield.OnBreakEnd -= HandleBreakEnd; shield.OnBreak += HandleBreak; shield.OnBreakEnd += HandleBreakEnd; }
        }
        else if (shield != null)
        {
            shield.OnBreak -= HandleBreak;
            shield.OnBreakEnd -= HandleBreakEnd;
        }
    }

    private void HandleBreak()
    {
        breakActive = true;
        nextBreakSpark = Time.time + .15f;
        // 브레이크로 AI가 멈추면 회전도 그 자리에서 끝낸다(공중에 뜬 채 멈추지 않게).
        if (IsTurning) AbortTurn();
    }

    private void HandleBreakEnd() => breakActive = false;

    private void UpdateBreak(float dt)
    {
        float target = breakActive ? 1f : 0f;
        breakBlend = Mathf.MoveTowards(breakBlend, target, dt / breakSlumpTime);
        if (!breakActive || breakSparkFeedback == null || Time.time < nextBreakSpark) return;
        nextBreakSpark = Time.time + breakSparkInterval;
        Play(breakSparkFeedback, StackPortWorld);
    }

    // ===================== 굴착 Mask
    /// <summary>바닥선(월드 y) 위만 보이게 한다. 같은 자리의 다른 적에 Mask가 섞이지 않도록 이 적을 Sorting Group으로 묶는다.</summary>
    public void BeginBurrowMask(float groundY)
    {
        maskGroundY = groundY;
        if (maskActive || burrowMask == null) { HoldMask(); return; }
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
        int count = maskedRenderers != null ? maskedRenderers.Length : 0;
        if (savedInteractions == null || savedInteractions.Length != count) savedInteractions = new SpriteMaskInteraction[count];
        for (int i = 0; i < count; i++)
        {
            if (maskedRenderers[i] == null) continue;
            savedInteractions[i] = maskedRenderers[i].maskInteraction;
            maskedRenderers[i].maskInteraction = SpriteMaskInteraction.VisibleInsideMask;
        }
        burrowMask.enabled = true;
        HoldMask();
    }

    public void HoldMaskAt(float groundY)
    {
        maskGroundY = groundY;
        HoldMask();
    }

    public void EndBurrowMask()
    {
        if (!maskActive) return;
        maskActive = false;
        if (burrowMask != null) burrowMask.enabled = false;
        int count = maskedRenderers != null ? maskedRenderers.Length : 0;
        for (int i = 0; i < count && savedInteractions != null && i < savedInteractions.Length; i++)
            if (maskedRenderers[i] != null) maskedRenderers[i].maskInteraction = savedInteractions[i];
        if (isolation != null && isolationOwned) isolation.enabled = false;
        isolationOwned = false;
    }

    // 묶음은 본체가 지금 그려지는 순서를 따른다(일격필살 연출처럼 다른 곳이 Renderer 정렬을 올리면 묶음도 같이 올라간다).
    private void FollowIsolationOrder()
    {
        if (isolation == null || !isolationOwned || maskedRenderers == null || maskedRenderers.Length == 0 || maskedRenderers[0] == null) return;
        var reference = maskedRenderers[0];
        if (isolation.sortingLayerID != reference.sortingLayerID) isolation.sortingLayerID = reference.sortingLayerID;
        if (isolation.sortingOrder != reference.sortingOrder) isolation.sortingOrder = reference.sortingOrder;
    }

    // Mask 아래 변을 바닥선에 둔다. 화면 보간(FixedMotionBody)이 렌더 때 루트 차이만큼 옮기므로 그만큼 미리 빼 둔다.
    private void HoldMask()
    {
        if (!maskActive || burrowMask == null) return;
        var mask = burrowMask.transform;
        float halfHeight = burrowMask.sprite != null ? burrowMask.sprite.bounds.extents.y * Mathf.Abs(mask.lossyScale.y) : Mathf.Abs(mask.lossyScale.y) * .5f;
        float presentationShift = 0f;
        if (motionBody == null) motionBody = GetComponent<FixedMotionBody>();
        if (motionBody != null && motionBody.isActiveAndEnabled)
            presentationShift = motionBody.PresentationPosition.y - transform.position.y;
        mask.position = new Vector3(transform.position.x, maskGroundY + halfHeight - presentationShift, mask.position.z);
    }
}
