using System.Collections.Generic;
using UnityEngine;

// 집게 크레인(ClawCrane) 권양·집게 자세와 표시 효과(2026-12-19 광산 새 적 — Aegis 자리 강적).
// - 케이블 위 끝(Swing)이 흔들림 축이다. Swing 아래 Cable(세로로만 늘이는 케이블 그림)·Hook(훅 블록)·집게 2(경첩 둘레 회전)·유압 실린더 4.
// - 집게 흔들림은 화면(월드) 기준 진자다(3차 검수 '무거운 집게가 뒤늦게 딸려오고 방향을 바꿀 때 자연스럽게 따라옴').
//   흔들림 각 θ: 0 = 화면 바로 아래, + = 반시계. 흔들림 축의 가속도(이동 명령 속도의 프레임 차)가 진자를 밀어
//   가속하면 집게가 뒤로 늦게 처지고, 한 번 넘쳤다가 감쇠로 가라앉는다. 일정 속도로 날면 공기 저항만큼 뒤로 살짝 눕는다.
//   각이 몸(Body) 기울기·피격 반동·좌우 반전(FacingObject Scale)과 따로 화면에 저장되므로 방향을 바꾸는 순간 집게가 순간이동하지 않는다.
// - 패턴은 매 프레임 자세를 정한다: Pose(강제 — 판정·운반이 정해진 각), PoseFree(진자 그대로, 케이블·집게만), PoseServo(진자 + 목표 각으로 끄는 힘).
//   Pose/PoseServo의 각은 '바라보는 쪽 기준 화면 각'(+ = 앞)이다. 강제로 둔 동안의 각속도를 기록해 놓으면 그 속도로 진자가 이어진다.
//   아무것도 부르지 않는 프레임은 쉬는 자세: 케이블 restCable(아래 지형이 가까우면 감아올림), 진자, 집게 살짝 벌림.
//   다 감아도 집게가 바닥에 닿으면(브레이크로 떨어져 바닥에 놓임 등) 훅을 뒤쪽으로 눕힌다(강한 끄는 힘).
// - 집게 실린더는 훅 옆 고정점과 집게 바깥 귀 사이를 잇는다(통 + 막대 두 조각, 길이는 그대로 — 미끄러지며 늘어난다).
// - 권양 드럼 톱니·모터 피니언은 케이블이 감기고 풀린 길이만큼, 트롤리 바퀴는 이동만큼 돈다.
// - 덕트 팬 2: 팬(파일런 끝 기준점)은 가로 가속 쪽으로 추력을 기울이고, 날 막대 3개씩을 세로축(Y)으로 돌린다(탐조 드론 로터와 같은 방식).
//   회전면을 조금 내려다보게 기울여 날 끝이 덕트 위 테두리 타원을 그린다. 좌우 팬은 반대로 돌고, 브레이크 중에는 서서히 멈춘다.
// - 효과: 조준 표시(바닥 — 패턴이 정한 월드 자리), 집게 낙하선(훅 아래).
//   (잡아 돌릴 때의 회전 궤도 화살표는 3차 검수 '회전을 보여주는 화살표는 필요없어'로, 내려찍기 바닥 충격 표시는 4차 검수 '이펙트는 폭발'로 지웠다 —
//   내려찍기 폭발은 잡기 패턴의 충격 Feedback이다.)
// - 집게 판정 상자(ClawBoxAt): 집게 그림(훅 기준 가로 ±0.93·세로 -0.57 ~ -2.05)과 같은 크기 — 휘두르기 판정이 집게 크기에만 한정된다.
// - 훅·집게 피격 판정(3차 검수 '집게 부분에도 피격 판정'): 몸 체력(HitBox) 아래 다각형 3개에 표시 부품(Hook·JawL·JawR) 자세를 매 프레임 옮긴다.
//   무기가 맞은 Collider에서 체력을 부모 쪽으로 찾으므로 판정은 HitBox 아래에 두고, 같은 반전 조상(FacingObject) 아래라 좌우 반전도 그대로 맞는다.
// - 파괴 연출(4차 검수 CC-hit '파괴될 때 idle 모션 → break 모션'): 켜진 Rig를 목록에 두고, 파괴 효과(ClawCraneDeathPose)가 켜지는 순간
//   같은 자리에서 죽은(체력 0) Rig를 찾아 몸(Body) 부품 자세를 본체 사본에 옮긴다(FindDying·Body).
// 기계 몸체는 Scale을 바꾸지 않는다(케이블 길이와 효과만 바꾼다). 실행 순서: Animator·EnemyFlightTilt(몸 기울기, 0) 뒤, 휘두르기 궤적(100) 앞.
[DefaultExecutionOrder(50)]
public class ClawCraneRig : MonoBehaviour
{
    // 그림 기준값(tools/Art/MineEnemySprites.py의 C_*와 같다)
    public static readonly Vector2 SwingPivot = new(0f, -.96f);
    public const float GripDepth = 1.40f;       // 훅 위 끝 → 잡은 자리(집게 안)
    public const float JawDepth = 2.05f;        // 훅 위 끝 → 집게 끝
    static readonly Vector2 Hinge = new(.16f, -.60f);        // 훅 기준 오른쪽 경첩
    static readonly Vector2 CylinderTop = new(.36f, -.14f);  // 훅 기준 오른쪽 실린더 위 끝
    static readonly Vector2 CylinderEar = new(.64f, -.46f);  // 경첩 기준 오른쪽 집게 귀
    /// <summary>집게 그림 상자: 훅 위 끝 기준 가운데(아래로 1.31칸)·크기(C_JAW 가로 ±0.93, 세로 -0.57 ~ -2.05).</summary>
    public const float ClawCenterDepth = 1.31f;
    public static readonly Vector2 ClawSize = new(1.86f, 1.48f);
    // 날 회전면을 내려다보는 각: sin = 덕트 위 테두리 타원 세로/가로(.09/.46) → 날 끝이 테두리와 같은 타원을 그린다.
    public const float BladeViewTilt = 11.28f;

    enum PoseMode { Free, Forced, Servo }

    [SerializeField] private EnemyController controller;
    [SerializeField] private AiBrain brain;
    [SerializeField] private Transform body;
    [SerializeField] private Transform swing;
    [SerializeField] private Transform cable;
    [SerializeField] private Transform hook;
    [SerializeField] private Transform jawL;
    [SerializeField] private Transform jawR;
    [Tooltip("왼쪽 통·막대, 오른쪽 통·막대 순서")]
    [SerializeField] private Transform[] cylinders = new Transform[4];
    [SerializeField] private Transform drumGear;
    [SerializeField] private Transform pinion;
    [SerializeField] private Transform[] wheels;
    [Tooltip("왼쪽·오른쪽 덕트 팬(기준점 = 파일런 끝). 가로 가속 쪽으로 추력을 기울인다.")]
    [SerializeField] private Transform[] fanPivots = new Transform[2];
    [Tooltip("팬 날 막대: 왼쪽 팬 3개, 오른쪽 팬 3개 순서. 세로축(Y)으로 돌린다.")]
    [SerializeField] private Transform[] fanBlades = new Transform[6];
    [SerializeField] private SpriteRenderer beacon;
    [SerializeField] private SpriteRenderer aimMark;
    [SerializeField] private SpriteRenderer dropLines;
    [Header("피격 판정(HitBox 아래 — 표시 부품 자세를 따라간다)")]
    [SerializeField] private Transform hookHit;
    [SerializeField] private Transform jawHitL;
    [SerializeField] private Transform jawHitR;

    [Header("Rest")]
    [SerializeField, Min(.2f)] private float restCable = 1.3f;
    [SerializeField, Min(.2f)] private float minCable = .35f;
    [SerializeField] private float restJaw = 8f;
    [SerializeField, Min(0f)] private float bobAmplitude = .05f;
    [SerializeField, Min(0f)] private float bobFrequency = .7f;

    [Header("Pendulum")]
    [Tooltip("진자 중력(칸/초²). 쉬는 케이블에서 주기 약 2.4초 — 무거운 집게")]
    [SerializeField, Min(1f)] private float pendulumGravity = 16f;
    [Tooltip("케이블 끝 → 훅·집게 무게 중심(칸). 진자 길이 = 케이블 + 이 값")]
    [SerializeField, Min(0f)] private float comDepth = 1f;
    [Tooltip("흔들림 축 가속도가 진자를 미는 비율(1 = 실제 물리). 주기와 따로 흔들림 크기를 정한다.")]
    [SerializeField, Min(0f)] private float accelGain = .6f;
    [Tooltip("흔들림 감쇠(1/초)")]
    [SerializeField, Min(0f)] private float swingDamping = 1.2f;
    [Tooltip("케이블을 감는 동안 더하는 감쇠(1/초) — 짧아지는 진자가 흔들림을 키우는 것을 누른다")]
    [SerializeField, Min(0f)] private float reelDamping = 2f;
    [Tooltip("이동 속도 1칸/초당 공기 저항으로 뒤로 눕는 각(도)")]
    [SerializeField, Min(0f)] private float dragLeanPerSpeed = 1.2f;
    [SerializeField, Min(0f)] private float maxDragLean = 8f;
    [Tooltip("한 프레임 가속도 한도(칸/초²) — 분리 속도·착지·Pool 재배치 같은 튐을 자른다")]
    [SerializeField, Min(1f)] private float maxInputAccel = 60f;
    [Tooltip("가속도를 부드럽게 하는 시간(초)")]
    [SerializeField, Min(.005f)] private float accelSmoothing = .04f;
    [Tooltip("진자로 흔들릴 수 있는 각(도). 넘으면 부드럽게 되돌린다")]
    [SerializeField, Range(10f, 170f)] private float maxFreeAngle = 55f;
    [Tooltip("바닥에 놓였을 때 훅을 눕히는 끄는 힘의 진동수(라디안/초)")]
    [SerializeField, Min(1f)] private float layFrequency = 12f;

    [Header("Fans")]
    [Tooltip("평소 날 회전 속도(도/초)")]
    [SerializeField, Min(0f)] private float bladeSpeed = 840f;
    [Tooltip("추력을 크게 쓸 때(가속·상승) 날 회전 속도(도/초)")]
    [SerializeField, Min(0f)] private float bladeSpeedMax = 1260f;
    [Tooltip("이 가속도(칸/초²)에서 날이 가장 빠르다")]
    [SerializeField, Min(.1f)] private float bladeAccelForMax = 14f;
    [Tooltip("한 팬의 날 막대 사이 위상(도)")]
    [SerializeField] private float bladePhaseStep = 60f;
    [Tooltip("브레이크로 동력이 끊겼을 때 날이 멈추기까지 시간(초)")]
    [SerializeField, Min(.05f)] private float bladeBrakeTime = 1.2f;
    [Tooltip("가로 가속도 1칸/초²당 팬 기울기(도)")]
    [SerializeField, Min(0f)] private float fanTiltPerAccel = .8f;
    [SerializeField, Min(0f)] private float fanTiltMax = 10f;
    [Tooltip("팬 기울기가 따라가는 빠르기(1/초)")]
    [SerializeField, Min(0f)] private float fanTiltResponse = 6f;

    private float cableLength, jawAngle;
    private float swingAngle, swingRate;            // 화면 기준 각(도)·각속도(도/초)
    private PoseMode poseMode;
    private float poseCable, poseSwing, poseJaw, poseFrequency, poseDamping;
    private int poseFrame = -10;
    private float clearance = 99f, nextClearanceCheck;
    private float drumAngle, wheelAngle, bob;
    private float fanTilt, bladeRate, spinL, spinR;
    private float aimK, dropK;
    private Vector2 aimPoint, acceleration;
    private readonly EnemyInertiaSpring.Meter meterX = new(), meterY = new();
    private MaterialPropertyBlock block;
    private static readonly int IntensityId = Shader.PropertyToID("_Intensity");

    public float Cable => cableLength;
    /// <summary>바라보는 쪽 기준 화면 흔들림 각(도, + = 앞). Pose·PoseServo와 같은 기준.</summary>
    public float SwingAngle => Facing * swingAngle;
    /// <summary>화면 기준 흔들림 각(도, 0 = 바로 아래, + = 반시계).</summary>
    public float ScreenSwing => swingAngle;
    /// <summary>화면 기준 흔들림 각속도(도/초).</summary>
    public float SwingRate => swingRate;
    public float JawAngle => jawAngle;
    /// <summary>쉬는 자세의 집게 각(도).</summary>
    public float RestJaw => restJaw;
    public bool Controlled => Time.frameCount - poseFrame <= 1;
    /// <summary>진자가 들어가는 흔들림 축 가속도(칸/초², 이동 명령 속도의 부드럽게 한 프레임 차).</summary>
    public Vector2 PivotAcceleration => acceleration;
    /// <summary>팬 날 회전 속도(도/초)와 화면 기준 팬 기울기(도).</summary>
    public float BladeRate => bladeRate;
    public float FanTilt => fanTilt;
    /// <summary>쉬는 자세의 케이블 길이(아래 지형에 맞춰 감아올린 값).</summary>
    public float RestCable => Mathf.Clamp(Mathf.Min(restCable, clearance - JawDepth - .2f), minCable, restCable);
    public Vector2 PivotPosition => body != null ? (Vector2)body.TransformPoint(SwingPivot) : (Vector2)transform.position;
    public Vector2 GripPosition => hook != null ? (Vector2)hook.TransformPoint(new Vector2(0f, -GripDepth)) : PivotPosition;
    public Vector2 JawTipPosition => hook != null ? (Vector2)hook.TransformPoint(new Vector2(0f, -JawDepth)) : PivotPosition;
    public bool AimShown => aimMark != null && aimMark.enabled;
    /// <summary>몸(Body) — 파괴 연출이 부품 자세를 읽는 기준.</summary>
    public Transform Body => body;

    // 켜진 Rig(파괴 효과가 죽는 순간의 자세를 찾는다).
    private static readonly List<ClawCraneRig> alive = new();

    /// <summary>체력 HitBox가 point(파괴 효과가 켜진 자리)에 있고 체력이 0인 Rig. 없으면 null.</summary>
    public static ClawCraneRig FindDying(Vector3 point)
    {
        foreach (var rig in alive)
        {
            var health = rig != null && rig.controller != null ? rig.controller.Health : null;
            if (health == null || health.currentHP > 0f) continue;
            if (((Vector2)(health.transform.position - point)).sqrMagnitude < .0004f) return rig;   // 0.02칸 안
        }
        return null;
    }
    public Transform Hook => hook;
    public Transform Swing => swing;

    float Facing => controller != null && controller.Facing < 0 ? -1f : 1f;

    /// <summary>흔들림 축에서 훅 위 끝 아래 depth칸 자리(월드) — 케이블 길이·바라보는 쪽 기준 화면 각으로 미리 잰다(몸 기울기와 무관).</summary>
    public Vector2 PointAt(float cableLength, float swingDegrees, float depth)
        => PivotPosition + (Vector2)(Quaternion.Euler(0f, 0f, Facing * swingDegrees) * new Vector3(0f, -(cableLength + depth), 0f));

    /// <summary>케이블 길이·흔들림 각(바라보는 쪽 기준 화면 각)에서 잡은 자리(월드).</summary>
    public Vector2 GripAt(float cableLength, float swingDegrees) => PointAt(cableLength, swingDegrees, GripDepth);

    /// <summary>케이블 길이·흔들림 각(바라보는 쪽 기준 화면 각)에서 집게 끝(월드).</summary>
    public Vector2 TipAt(float cableLength, float swingDegrees) => PointAt(cableLength, swingDegrees, JawDepth);

    /// <summary>케이블 길이·흔들림 각(바라보는 쪽 기준 화면 각)에서 집게 그림 상자(가운데·화면 회전 각, 크기는 ClawSize).</summary>
    public void ClawBoxAt(float cableLength, float swingDegrees, out Vector2 center, out float screenAngle)
    {
        center = PointAt(cableLength, swingDegrees, ClawCenterDepth);
        screenAngle = Facing * swingDegrees;
    }

    /// <summary>몸(Body)의 화면 기울기(도, + = 반시계) — EnemyFlightTilt 기울기·피격 반동 포함.</summary>
    public float BodyScreenTilt
    {
        get
        {
            if (body == null) return 0f;
            Vector3 up = body.TransformVector(Vector3.up);
            return Mathf.Atan2(-up.x, up.y) * Mathf.Rad2Deg;
        }
    }

    /// <summary>바라보는 쪽 기준 화면 각을 Body 기준 지역 각(+ = 앞)으로 바꾼다 — Body를 기준으로 각을 받는 효과(EnemySwingTrail 호)용.</summary>
    public float BodyAngle(float swingDegrees) => swingDegrees - Facing * BodyScreenTilt;

    /// <summary>흔들림이 가라앉았는지(화면 바로 아래에서 maxAngle도·maxRate도/초 안).</summary>
    public bool Settled(float maxAngle = 3f, float maxRate = 25f) => Mathf.Abs(Mathf.DeltaAngle(0f, swingAngle)) <= maxAngle && Mathf.Abs(swingRate) <= maxRate;

    /// <summary>이번 프레임 자세를 강제로 정한다(패턴이 매 프레임 부른다). 흔들림 각은 바라보는 쪽 기준 화면 각.</summary>
    public void Pose(float cableLength, float swingDegrees, float jawDegrees) => SetPose(PoseMode.Forced, cableLength, swingDegrees, jawDegrees, 0f, 0f);

    /// <summary>케이블·집게만 정하고 흔들림은 진자에 맡긴다.</summary>
    public void PoseFree(float cableLength, float jawDegrees) => SetPose(PoseMode.Free, cableLength, 0f, jawDegrees, 0f, 0f);

    /// <summary>진자에 목표 각(바라보는 쪽 기준 화면 각)으로 끄는 힘을 더한다. frequency = 라디안/초, dampingRatio 1 = 넘치지 않음.</summary>
    public void PoseServo(float cableLength, float swingDegrees, float jawDegrees, float frequency, float dampingRatio = 1f)
        => SetPose(PoseMode.Servo, cableLength, swingDegrees, jawDegrees, Mathf.Max(.1f, frequency), Mathf.Max(0f, dampingRatio));

    void SetPose(PoseMode mode, float cableLength, float swingDegrees, float jawDegrees, float frequency, float damping)
    {
        poseMode = mode;
        poseCable = Mathf.Max(minCable, cableLength);
        poseSwing = swingDegrees;
        poseJaw = jawDegrees;
        poseFrequency = frequency;
        poseDamping = damping;
        poseFrame = Time.frameCount;
    }

    public void ShowAim(Vector2 floorPoint, float k) { aimPoint = floorPoint; aimK = k; }
    public void HideAim() => aimK = 0f;
    public void ShowDropLines(float k) => dropK = k;

    private void Awake()
    {
        if (controller == null) controller = GetComponent<EnemyController>();
        if (brain == null) brain = GetComponent<AiBrain>();
    }

    private void OnEnable()
    {
        ResetPose();
        if (!alive.Contains(this)) alive.Add(this);
    }

    private void OnDisable()
    {
        alive.Remove(this);
        ResetPose();
    }

    public void ResetPose()
    {
        cableLength = restCable; swingAngle = 0f; swingRate = 0f; jawAngle = restJaw;
        poseFrame = -10; poseMode = PoseMode.Free; clearance = 99f; nextClearanceCheck = 0f;
        aimK = dropK = 0f;
        bob = 0f; fanTilt = 0f; bladeRate = bladeSpeed; spinL = 0f; spinR = 0f;
        acceleration = Vector2.zero;
        meterX.Reset(); meterY.Reset();
        Apply(0f);
    }

    private void LateUpdate()
    {
        float dt = Time.deltaTime;
        if (Time.time >= nextClearanceCheck)
        {
            nextClearanceCheck = Time.time + .1f;
            clearance = MeasureClearance();
        }

        // 흔들림 축 가속도: 이동 명령 속도(넉백 포함 — EnemyFlightTilt와 같은 입력)의 프레임 차를 자르고 부드럽게 한다.
        Vector2 velocity = Vector2.zero;
        if (controller != null)
            velocity = controller.Velocity + (controller.IgnoreExternalForces ? Vector2.zero : controller.externalForce);
        meterX.smoothing = meterY.smoothing = 1f / accelSmoothing;
        meterX.clamp = meterY.clamp = maxInputAccel;
        acceleration = new Vector2(meterX.Sample(velocity.x, dt), meterY.Sample(velocity.y, dt));

        float facing = Facing;
        float previousCable = cableLength;
        // 강제 자세는 이번 프레임에 부른 경우만 그대로 둔다. 패턴이 끝난 다음 프레임(Controlled 여유 1프레임)은
        // 같은 각을 한 번 더 두지 않고(각속도 0이 됨) 기록한 각속도로 진자를 잇는다.
        if (Controlled && poseMode == PoseMode.Forced && poseFrame == Time.frameCount)
        {
            cableLength = poseCable; jawAngle = poseJaw;
            float target = facing * poseSwing;
            // 강제로 둔 각의 변화로 각속도를 기록해 둔다 — 놓는 순간 그 속도로 진자가 이어진다.
            if (dt > 0f) swingRate = Mathf.Clamp(Mathf.DeltaAngle(swingAngle, target) / dt, -720f, 720f);
            swingAngle = target;
        }
        else
        {
            float servoTarget = 0f, servoFrequency = 0f, servoDamping = 1f;
            bool limit = true;
            if (Controlled)
            {
                cableLength = poseCable; jawAngle = poseJaw;
                if (poseMode == PoseMode.Servo) { servoTarget = facing * poseSwing; servoFrequency = poseFrequency; servoDamping = poseDamping; limit = false; }
            }
            else
            {
                // 쉬는 자세. 다 감아도 집게가 바닥에 닿으면 훅을 뒤쪽으로 눕혀 바닥을 뚫지 않게 한다.
                float reach = minCable + JawDepth;
                float lay = clearance - .15f < reach ? Mathf.Acos(Mathf.Clamp01((clearance - .15f) / reach)) * Mathf.Rad2Deg : 0f;
                if (lay > 0f) { servoTarget = -facing * lay; servoFrequency = layFrequency; limit = false; }
                cableLength = Mathf.MoveTowards(cableLength, RestCable, 3.5f * dt);
                jawAngle = Mathf.MoveTowards(jawAngle, restJaw + Mathf.Sin(Time.time * 1.7f) * 2f, 90f * dt);
            }
            float cableRate = dt > 0f ? Mathf.Clamp((cableLength - previousCable) / dt, -30f, 30f) : 0f;
            Integrate(dt, velocity.x, cableRate, servoTarget, servoFrequency, servoDamping, limit);
        }
        UpdateFans(dt, velocity);
        Apply(dt);
    }

    // 진자 적분(반-암시적 오일러, 1/120초 이하 하위 단계). 각은 라디안으로 푼다.
    // θ'' = -(g·sin(θ - 공기 저항 눕기) + accelGain·(a_y·sinθ + a_x·cosθ)) / L - 감쇠·θ' - 2(L'/L)·θ' (+ 끄는 힘·한계)
    private void Integrate(float dt, float velocityX, float cableRate, float servoDegrees, float servoFrequency, float servoDamping, bool limit)
    {
        if (dt <= 0f) return;
        float theta = Mathf.DeltaAngle(0f, swingAngle) * Mathf.Deg2Rad;
        float omega = swingRate * Mathf.Deg2Rad;
        float length = Mathf.Max(.3f, cableLength + comDepth);
        float lean = -Mathf.Clamp(velocityX * dragLeanPerSpeed, -maxDragLean, maxDragLean) * Mathf.Deg2Rad;
        // 떨어지는 동안(브레이크 낙하) 집게가 거꾸로 뜨지 않게 실효 중력은 남겨 둔다.
        float gravity = Mathf.Max(pendulumGravity * .2f, pendulumGravity + accelGain * acceleration.y);
        float servo = servoDegrees * Mathf.Deg2Rad;
        float limitAngle = maxFreeAngle * Mathf.Deg2Rad;
        float reel = cableRate < 0f ? reelDamping : 0f;
        int steps = Mathf.Clamp(Mathf.CeilToInt(dt * 120f), 1, 8);
        float h = dt / steps;
        for (int i = 0; i < steps; i++)
        {
            float a = -(gravity * Mathf.Sin(theta - lean) + accelGain * acceleration.x * Mathf.Cos(theta)) / length
                      - (swingDamping + reel) * omega - 2f * cableRate / length * omega;
            if (servoFrequency > 0f)
                a += -servoFrequency * servoFrequency * Mathf.DeltaAngle(servo * Mathf.Rad2Deg, theta * Mathf.Rad2Deg) * Mathf.Deg2Rad
                     - 2f * servoDamping * servoFrequency * omega;
            if (limit)
            {
                float excess = Mathf.Abs(theta) - limitAngle;
                if (excess > 0f)
                {
                    float sign = Mathf.Sign(theta);
                    a += -sign * 120f * excess;
                    if (omega * sign > 0f) a -= 14f * omega;
                }
            }
            omega += a * h;
            theta += omega * h;
        }
        swingAngle = Mathf.DeltaAngle(0f, theta * Mathf.Rad2Deg);
        swingRate = omega * Mathf.Rad2Deg;
    }

    // 덕트 팬: 가로 가속 쪽으로 추력을 기울이고, 추력(가속·상승)에 따라 날을 빨리 돌린다. 브레이크 중에는 날이 서서히 멈춘다.
    private void UpdateFans(float dt, Vector2 velocity)
    {
        if (dt <= 0f) return;
        float tiltGoal = -Mathf.Clamp(acceleration.x * fanTiltPerAccel, -fanTiltMax, fanTiltMax);
        fanTilt = Mathf.Lerp(fanTilt, tiltGoal, 1f - Mathf.Exp(-fanTiltResponse * dt));
        bool breaking = controller != null && controller.Health != null && controller.Health.enemyShieldSystem != null && controller.Health.enemyShieldSystem.IsBreaking;
        if (breaking)
        {
            fanTilt = Mathf.Lerp(fanTilt, 0f, 1f - Mathf.Exp(-fanTiltResponse * dt));
            bladeRate = Mathf.MoveTowards(bladeRate, 0f, bladeSpeedMax / bladeBrakeTime * dt);   // 가장 빠를 때도 bladeBrakeTime 안에 멈춘다
        }
        else
        {
            float thrust = Mathf.Clamp01(acceleration.magnitude / bladeAccelForMax + Mathf.Max(0f, velocity.y) * .08f);
            bladeRate = Mathf.MoveTowards(bladeRate, Mathf.Lerp(bladeSpeed, bladeSpeedMax, thrust), bladeSpeedMax * 1.5f * dt);
        }
        spinL = Mathf.Repeat(spinL + bladeRate * dt, 360f);
        spinR = Mathf.Repeat(spinR - bladeRate * dt, 360f);
    }

    // 흔들림 축에서 바로 아래 지형까지 거리(모터 광선). 지형이 없으면 큰 값.
    private float MeasureClearance()
    {
        if (controller == null || controller.Motor == null) return 99f;
        float reach = restCable + JawDepth + 1f;
        var hit = controller.Motor.RaycastEnvironment(PivotPosition, Vector2.down, reach);
        return hit.collider != null ? hit.distance : 99f;
    }

    private void Apply(float dt)
    {
        float previousCable = cable != null ? cable.localScale.y : cableLength;
        // 화면 각 → Body 기준 지역 각: 몸의 화면 기울기 β를 빼고, 좌우 반전 아래면 부호를 뒤집는다(EnemyFlightTilt와 같은 식).
        float mirror = 1f;
        if (body != null)
        {
            Vector3 parentScale = body.lossyScale;
            mirror = parentScale.x * parentScale.y < 0f ? -1f : 1f;
        }
        if (swing != null)
        {
            swing.localPosition = SwingPivot;
            swing.localRotation = Quaternion.Euler(0f, 0f, mirror * Mathf.DeltaAngle(BodyScreenTilt, swingAngle));
        }
        if (cable != null)
        {
            cable.localPosition = Vector3.zero;
            cable.localRotation = Quaternion.identity;
            cable.localScale = new Vector3(1f, cableLength, 1f);   // 케이블만 길이를 바꾼다(몸체 Scale 불변)
        }
        if (hook != null)
        {
            hook.localPosition = new Vector3(0f, -cableLength, 0f);
            hook.localRotation = Quaternion.identity;
        }
        if (jawR != null) { jawR.localPosition = Hinge; jawR.localRotation = Quaternion.Euler(0f, 0f, jawAngle); }
        if (jawL != null) { jawL.localPosition = new Vector2(-Hinge.x, Hinge.y); jawL.localRotation = Quaternion.Euler(0f, 0f, -jawAngle); }
        PlaceCylinders();

        // 권양 드럼·피니언: 감긴 길이만큼(드럼 반지름 0.3칸), 바퀴: 이동만큼(반지름 0.14칸)
        drumAngle += (cableLength - previousCable) / .3f * Mathf.Rad2Deg;
        if (drumGear != null) drumGear.localRotation = Quaternion.Euler(0f, 0f, -drumAngle);
        if (pinion != null) pinion.localRotation = Quaternion.Euler(0f, 0f, drumAngle * (.38f / .12f));
        float vx = controller != null ? controller.Velocity.x * Facing : 0f;
        wheelAngle -= vx * dt / .14f * Mathf.Rad2Deg;
        if (wheels != null)
            foreach (var w in wheels) if (w != null) w.localRotation = Quaternion.Euler(0f, 0f, wheelAngle);

        // 덕트 팬: 기울기(화면 기준 → 지역), 날 막대(회전면을 내려다본 기울기 × 세로축 회전)
        if (fanPivots != null)
            foreach (var fan in fanPivots) if (fan != null) fan.localRotation = Quaternion.Euler(0f, 0f, mirror * fanTilt);
        if (fanBlades != null)
        {
            Quaternion view = Quaternion.Euler(BladeViewTilt, 0f, 0f);
            for (int i = 0; i < fanBlades.Length; i++)
            {
                if (fanBlades[i] == null) continue;
                float spin = (i < 3 ? spinL : spinR) + (i % 3) * bladePhaseStep;
                fanBlades[i].localRotation = view * Quaternion.Euler(0f, spin, 0f);
            }
        }

        bob = Mathf.Repeat(bob + bobFrequency * dt, 1f);
        if (body != null)
        {
            Vector3 p = body.localPosition;
            p.y = Mathf.Sin(bob * 2f * Mathf.PI) * bobAmplitude;
            body.localPosition = p;
        }
        // 훅·집게 판정은 표시 부품 자세가 모두 정해진 뒤(몸 출렁임 포함)에 맞춘다.
        Follow(hookHit, hook);
        Follow(jawHitL, jawL);
        Follow(jawHitR, jawR);

        // 효과
        if (beacon != null) SetGlow(beacon, true, Mathf.Repeat(Time.time * 1.6f, 1f) < .5f ? 1.25f : .35f);
        if (aimMark != null)
        {
            SetGlow(aimMark, aimK > .01f, aimK * (.75f + .25f * Mathf.Sin(Time.time * 18f)));
            if (aimMark.enabled) aimMark.transform.SetPositionAndRotation(aimPoint, Quaternion.identity);
        }
        if (dropLines != null) SetGlow(dropLines, dropK > .01f, dropK);
    }

    // 판정을 표시 부품과 같은 월드 자세로(적 이동이 아니라 몸 체력 아래 자식 판정의 자세 맞춤 — 물리 반영은 다음 물리 단계).
    private static void Follow(Transform target, Transform source)
    {
        if (target != null && source != null) target.SetPositionAndRotation(source.position, source.rotation);
    }

    private void PlaceCylinders()
    {
        if (cylinders == null || cylinders.Length < 4) return;
        for (int side = 0; side < 2; side++)
        {
            float s = side == 0 ? -1f : 1f;
            Vector2 top = new(s * CylinderTop.x, CylinderTop.y);
            Vector2 hinge = new(s * Hinge.x, Hinge.y);
            Vector2 ear = hinge + (Vector2)(Quaternion.Euler(0f, 0f, s * jawAngle) * new Vector3(s * CylinderEar.x, CylinderEar.y, 0f));
            float a = Mathf.Atan2(ear.y - top.y, ear.x - top.x) * Mathf.Rad2Deg;
            Transform barrel = cylinders[side * 2], rod = cylinders[side * 2 + 1];
            if (barrel != null) barrel.SetLocalPositionAndRotation(top, Quaternion.Euler(0f, 0f, a));
            if (rod != null) rod.SetLocalPositionAndRotation(ear, Quaternion.Euler(0f, 0f, a + 180f));
        }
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
