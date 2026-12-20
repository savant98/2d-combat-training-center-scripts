using UnityEngine;
using UnityEngine.Rendering;

// 굴착 휠(BurrowWheel)의 기계 자세를 한곳에서 구동한다(2026-12-19 광산 새 적 — Roller 자리 일반 적).
// - 드럼: 이동 거리만큼 구르고(앞으로 가면 시계 방향) 패턴이 정한 회전 속도로 헛돈다. 링 기어는 드럼과 함께, 캐리어·행성 기어는 따로 돈다.
// - 칼날 10개: 드럼 뒤에서 반지름 방향으로 미끄러져 나온다(전개 0 = 접힘, 1 = 폄). 부품 Scale은 바꾸지 않는다.
// - 탐조등 팔: 펴면 축 뒤 위로 뻗은 막대 끝의 탐조등이 바라보는 쪽(앞 아래, Player를 알면 Player)을 비춘다.
//   접으면 막대가 겉통 안으로 들어가고 등이 아래 뒤로 꺾여 꺼진다(땅파기·돌진·강습 동안 — 공격을 가리지 않는다).
//   빛은 순찰 데이터의 사거리(beamRange)까지 닿고, 이 적의 모터 광선(RaycastEnvironment)으로 지형 앞에서 끊는다(빛 효과만 크기를 바꾼다).
//   바닥에 비스듬히 닿아 원뿔 한쪽이 지형 속으로 들어가면, 축·가장자리 광선이 닿은 면 뒤를 빛 전용 Mask(빛 Sorting Group 안)로 가린다.
//   폐광 어둠에서는 렌즈의 어둠 광원(DarknessLight 원뿔)이 같은 방향·길이로 실제로 비춘다(2026-12-19 3차 검수: 탐조등 역할).
// - 땅파기: 그림 전체(Pose)를 표면 쪽으로 돌려 법선 반대로 밀어 넣고, 표면 바깥만 보이는 Mask로 자른다(바닥·옆벽 공통). 모터 Collider는 표면 밖에 그대로 둔다.
//   땅속 자리·솟을 자리 표시는 두지 않는다(3차 검수 — 표면 흙 효과와 솟기 직전 내민 칼날 끝으로만 알린다).
// 패턴은 매 프레임 목표만 정한다(부르지 않으면 쉬는 자세로 돌아간다). 실제 Transform은 Animator 다음(LateUpdate)에 이 컴포넌트가 쓴다.
[DefaultExecutionOrder(250)]
public sealed class BurrowWheelRig : MonoBehaviour, IEnemyConcealment
{
    [Header("Parts")]
    [SerializeField] private EnemyController controller;
    [Tooltip("이동 모터 Collider(루트). 표면까지의 거리를 잰다.")]
    [SerializeField] private Collider2D body;
    [Tooltip("FacingObject 아래에서 그림 전체를 표면 쪽으로 돌리고 땅속으로 밀어 넣는 노드입니다(원점 = 바퀴 가운데).")]
    [SerializeField] private Transform pose;
    [SerializeField] private Transform drum;
    [Tooltip("드럼 자식. 뿌리가 기준점이고 +x가 바깥입니다.")]
    [SerializeField] private Transform[] blades;
    [SerializeField] private Transform carrier;
    [SerializeField] private Transform[] planets;
    [SerializeField] private Transform spinRing;
    [SerializeField] private SpriteRenderer spinRingRenderer;
    [Tooltip("축에 붙은 팔 겉통(회전 노드)")]
    [SerializeField] private Transform arm;
    [SerializeField] private Transform armRod;
    [SerializeField] private Transform lampJoint;
    [SerializeField] private Transform lampHead;
    [SerializeField] private SpriteRenderer lens;
    [Tooltip("빛 그림(기준점 = 렌즈 면, +x = 빛 방향)")]
    [SerializeField] private SpriteRenderer beam;
    [Tooltip("렌즈의 어둠 광원(원뿔). 방향·반경은 이 컴포넌트가 매 프레임 월드 값으로 넣는다.")]
    [SerializeField] private DarknessLight lampLight;
    [Tooltip("빛 사거리 출처(순찰 패턴 데이터)")]
    [SerializeField] private BurrowWheelPatrolDataSO settings;
    [Tooltip("빛을 지형 면에서 자르는 Mask(빛의 자식 — 축·가장자리 둘). 빛은 Sorting Group으로 묶여 있어 이 Mask는 빛만 자릅니다.")]
    [SerializeField] private SpriteMask[] beamClips;
    [Tooltip("땅속에 있는 동안 끄는 피격·접촉 Collider입니다(모터 Collider는 루트에 따로 있습니다).")]
    [SerializeField] private Collider2D[] hideColliders;

    [Header("Burrow")]
    [SerializeField] private SpriteMask burrowMask;
    [Tooltip("땅파기 동안 표면 바깥만 보이게 자를 Renderer입니다(외형·실루엣·피격 깜빡임).")]
    [SerializeField] private SpriteRenderer[] maskedRenderers;

    [Header("Geometry (facing right, wheel center = 0)")]
    [Tooltip("구르는 반지름(칸) — 접힌 칼날 끝")]
    [SerializeField, Min(.1f)] private float rollRadius = .95f;
    [Tooltip("칼날 뿌리 반지름(접힘·폄)")]
    [SerializeField] private Vector2 bladeRoot = new(.45f, .74f);
    [SerializeField, Min(0f)] private float bladeLength = .5f;
    [Tooltip("축 → 탐조등 관절 거리(폄·접음)")]
    [SerializeField] private Vector2 armReach = new(1.45f, .8f);
    [SerializeField, Min(0f)] private float rodLength = .8f;
    [Tooltip("팔 각(폄·접음, 도)")]
    [SerializeField] private Vector2 armAngle = new(115f, 150f);
    [Tooltip("탐조등 머리 각(폄·접음, 도, 0 = 앞)")]
    [SerializeField] private Vector2 headAngle = new(-16f, -120f);
    [Tooltip("Player를 비출 때 머리 각 범위(도)")]
    [SerializeField] private Vector2 headAimLimits = new(-70f, 28f);
    [SerializeField, Min(1f)] private float maskSize = 7f;
    [Tooltip("관절 → 렌즈 면(칸)")]
    [SerializeField, Min(0f)] private float lensOffset = .25f;
    [Tooltip("빛 그림 길이(렌즈 면에서, 칸)")]
    [SerializeField, Min(.1f)] private float beamSpriteLength = 9f;
    [Tooltip("빛 그림 반각(도)·렌즈 면 반폭(칸). 가장자리 광선을 그림 테두리에 맞춘다.")]
    [SerializeField, Range(0f, 45f)] private float beamHalfAngle = 12f;
    [SerializeField, Min(0f)] private float beamLensHalf = .2f;
    [Tooltip("빛 자르개 한 변(칸). 면 뒤로 들어간 빛 그림을 다 덮는다.")]
    [SerializeField, Min(1f)] private float beamClipSize = 24f;

    [Header("Motion")]
    [SerializeField] private float carrierRatio = .32f;
    [SerializeField] private float planetRatio = -2.2f;
    [SerializeField, Min(.1f)] private float spinResponse = 16f;
    [SerializeField, Min(.1f)] private float deployRate = 10f;
    [SerializeField, Min(.1f)] private float foldRate = 9f;
    [SerializeField, Min(.1f)] private float lampRate = 14f;
    [SerializeField, Min(.1f)] private float aimRate = 7f;
    [SerializeField, Min(.1f)] private float surfaceRate = 14f;
    [Tooltip("쉬는 동안 탐조등이 좌우로 훑는 각(도)·속도")]
    [SerializeField, Min(0f)] private float sweepDegrees = 6f;
    [SerializeField, Min(0f)] private float sweepSpeed = 1.3f;
    [Tooltip("이 회전(도/초)부터 칼날 회전 고리가 보인다(칼날이 펴졌을 때).")]
    [SerializeField, Min(1f)] private float ringSpin = 700f;

    // ----- 패턴이 매 프레임 정하는 목표(이번·지난 프레임에 정하지 않으면 기본값)
    private int deployFrame = -10, foldFrame = -10, lampFrame = -10, spinFrame = -10, aimFrame = -10, tiltFrame = -10;
    private float deployTarget, foldTarget, lampTarget, spinTarget, tiltTarget;
    private Vector2 aimWorld;

    // ----- 현재 값
    private float deploy, fold, lamp, spinRate, drumAngle, carrierAngle, planetAngle, ringAngle, tilt, aimAngle, sweepPhase;
    private float beamReach, beamHitDistance;
    private Vector2 beamOrigin, beamDirection = Vector2.right, beamHitPoint, beamHitNormal;
    private bool beamHit;
    private const float ClipSlack = .05f;
    private bool aimActive;
    private Vector2 lastPosition;
    private bool hasLastPosition;
    private float surfaceAngle;
    private bool maskActive;
    private Vector2 maskPoint, maskNormal = Vector2.up;
    private SortingGroup isolation;
    private bool isolationOwned;
    private SpriteMaskInteraction[] savedInteractions;
    private FixedMotionBody motionBody;
    private MaterialPropertyBlock block;
    private static readonly int IntensityId = Shader.PropertyToID("_Intensity");

    /// <summary>표면 법선(월드). 땅파기 패턴이 정한다(기본 위).</summary>
    public Vector2 SurfaceNormal { get; set; } = Vector2.up;
    /// <summary>그림을 법선 반대로 밀어 넣는 깊이(칸).</summary>
    public float BurrowDepth { get; set; }

    public float Blade => deploy;
    public float ArmFold => fold;
    public float LampLevel => lamp;
    /// <summary>드럼 회전 속도(도/초, 그림 기준 — 음수 = 앞으로 구르는 방향)</summary>
    public float SpinRate => spinRate;
    public float DrumAngle => drumAngle;
    public float RollRadius => rollRadius;
    public float BladeTipRadius => bladeRoot.y + bladeLength;
    public bool IsMaskActive => maskActive;
    /// <summary>땅파기 Mask가 켜져 있고 point가 표면(바닥·옆벽) 안쪽이면 숨은 쪽이다(Mask는 표면 법선 쪽만 보이게 한다).</summary>
    public bool Conceals(Vector2 point) => maskActive && Vector2.Dot(point - maskPoint, maskNormal) < 0f;
    public bool IsHittable => hideColliders == null || hideColliders.Length == 0 || hideColliders[0] == null || hideColliders[0].enabled;
    public bool BeamShown => beam != null && beam.enabled;
    /// <summary>빛 사거리(칸, 순찰 데이터)</summary>
    public float BeamRange => settings != null ? settings.beamRange : beamSpriteLength;
    /// <summary>지금 빛이 닿는 거리(칸, 렌즈 면에서 — 지형 앞에서 끊음)</summary>
    public float BeamReach => beamReach;
    /// <summary>렌즈 면(월드)과 빛 방향(월드, 좌우 반전 포함)</summary>
    public Vector2 BeamOrigin => beamOrigin;
    public Vector2 BeamDirection => beamDirection;
    public float BeamSpriteLength => beamSpriteLength;
    public float BeamHalfAngle => beamHalfAngle;
    public float BeamLensHalf => beamLensHalf;
    /// <summary>빛 자르개(켜진 것만 자른다)와 지금 켜진 수</summary>
    public SpriteMask[] BeamClips => beamClips;
    public int BeamClipCount { get; private set; }
    /// <summary>축이 면 너머로 빠져 면을 따라 밀어 둔 자르개 수(낭떠러지 앞 등)</summary>
    public int BeamBoundedClipCount { get; private set; }
    /// <summary>축 광선이 지나간 빈 곳 길이(칸, 렌즈 면에서 — 닿았으면 닿은 거리)</summary>
    public float BeamOpenLength => beamHit ? beamHitDistance : beamReach;
    public DarknessLight LampLight => lampLight;
    /// <summary>그려진 바퀴 가운데(월드). 땅속이면 표면 안쪽이다.</summary>
    public Vector2 CenterWorld => pose != null ? (Vector2)pose.position : (Vector2)transform.position;
    /// <summary>탐조등 렌즈 방향(월드 각, 도)</summary>
    public float LampWorldAngle
    {
        get
        {
            if (lampHead == null) return 0f;
            Vector2 d = lampHead.TransformDirection(Vector3.right);
            return Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg;
        }
    }

    // ----- 목표 정하기
    public void Deploy(float k) { deployTarget = Mathf.Clamp01(k); deployFrame = Time.frameCount; }
    public void Fold(float k) { foldTarget = Mathf.Clamp01(k); foldFrame = Time.frameCount; }
    public void Lamp(float k) { lampTarget = Mathf.Clamp01(k); lampFrame = Time.frameCount; }
    /// <summary>드럼을 이 속도(도/초, 앞으로 구르는 방향이 +)로 돌린다. 부르지 않으면 바닥 위 이동 거리만큼 구른다.</summary>
    public void Spin(float forwardDegreesPerSecond) { spinTarget = -forwardDegreesPerSecond; spinFrame = Time.frameCount; }
    /// <summary>탐조등이 이 월드 점을 비춘다(팔이 펴졌을 때).</summary>
    public void Aim(Vector2 world) { aimWorld = world; aimFrame = Time.frameCount; }
    /// <summary>그림 전체 기울기(도, 바퀴 가운데 축)</summary>
    public void Tilt(float degrees) { tiltTarget = degrees; tiltFrame = Time.frameCount; }

    private static bool Fresh(int frame) => Time.frameCount - frame <= 1;

    // ----- 기하
    /// <summary>모터 몸 가운데에서 법선 반대쪽 표면까지 거리(칸)</summary>
    public float SurfaceGap(Vector2 normal)
    {
        Vector2 extents = body != null ? (Vector2)body.bounds.extents : new Vector2(rollRadius, rollRadius);
        return Mathf.Abs(normal.x) * extents.x + Mathf.Abs(normal.y) * extents.y;
    }

    /// <summary>모터 몸이 normal 쪽을 향해 붙은 표면의 점(월드)</summary>
    public Vector2 SurfacePoint(Vector2 normal) => (Vector2)transform.position - normal * SurfaceGap(normal);

    private void Awake()
    {
        if (controller == null) controller = GetComponent<EnemyController>();
        if (body == null) body = GetComponent<Collider2D>();
        if (burrowMask != null) burrowMask.enabled = false;
    }

    private void OnEnable()
    {
        ResetMechanism();
    }

    private void OnDisable()
    {
        // Pool 반환·사망 때 Mask·피격·광원을 평소 상태로 되돌린다.
        EndBurrowMask();
        SetHittable(true);
        ResetMechanism();
        if (lampLight != null) lampLight.SetOn(false, 0f);
    }

    /// <summary>쉬는 자세(칼날 접힘·팔 폄·등 켬·직립·땅 위)로 곧바로 돌아간다. Mask·피격 상태는 바꾸지 않는다.</summary>
    public void ResetMechanism()
    {
        deployFrame = foldFrame = lampFrame = spinFrame = aimFrame = tiltFrame = -10;
        deploy = 0f; fold = 0f; lamp = 1f; spinRate = 0f; tilt = 0f; aimActive = false;
        SurfaceNormal = Vector2.up;
        surfaceAngle = 0f;
        BurrowDepth = 0f;
        hasLastPosition = false;
        aimAngle = headAngle.x;
        Apply(0f);
        ClearBeamClips();
    }

    private void LateUpdate()
    {
        float dt = Time.deltaTime;
        bool down = controller != null && (controller.IsKnockedDown || controller.IsBreakFalling);

        // 칼날·팔·등 목표
        float deployGoal = Fresh(deployFrame) ? deployTarget : 0f;
        float foldGoal = Fresh(foldFrame) ? foldTarget : down ? 1f : 0f;
        float lampGoal = Fresh(lampFrame) ? lampTarget : (down || foldGoal > .15f || fold > .3f) ? 0f : 1f;
        deploy = Mathf.MoveTowards(deploy, deployGoal, deployRate * dt * (deployGoal > deploy ? 1f : .8f));
        fold = Mathf.MoveTowards(fold, foldGoal, foldRate * dt);
        lamp = Mathf.MoveTowards(lamp, lampGoal, lampRate * dt);
        tilt = Mathf.Lerp(tilt, Fresh(tiltFrame) ? tiltTarget : 0f, 1f - Mathf.Exp(-18f * dt));

        // 드럼 회전: 정한 속도, 아니면 바닥 위 이동 거리만큼 구른다(공중에서는 천천히 멈춤).
        Vector2 position = transform.position;
        float goal;
        if (Fresh(spinFrame)) goal = spinTarget;
        else if (hasLastPosition && dt > 1e-5f && controller != null && controller.IsGrounded && !down)
        {
            int facing = controller.Facing < 0 ? -1 : 1;
            Vector2 n = SurfaceNormal;
            Vector2 tangent = new Vector2(n.y, -n.x) * facing;
            float forward = Vector2.Dot(position - lastPosition, tangent);
            goal = Mathf.Clamp(-forward / rollRadius * Mathf.Rad2Deg / dt, -2400f, 2400f);
        }
        else goal = spinRate * Mathf.Exp(-2.5f * dt);
        lastPosition = position;
        hasLastPosition = true;
        spinRate = Mathf.Lerp(spinRate, goal, 1f - Mathf.Exp(-spinResponse * dt));

        // 탐조등 겨눔(관절 → 점, 그림 기준 각)
        aimActive = Fresh(aimFrame) && fold < .5f && !down;
        sweepPhase += dt * sweepSpeed;
        float idleHead = headAngle.x + sweepDegrees * Mathf.Sin(sweepPhase * Mathf.PI * 2f * .5f);
        float aimGoal = idleHead;
        if (aimActive && pose != null)
        {
            Vector2 local = pose.InverseTransformPoint(aimWorld);
            float reach = Mathf.Lerp(armReach.x, armReach.y, fold);
            float a = Mathf.Lerp(armAngle.x, armAngle.y, fold) * Mathf.Deg2Rad;
            Vector2 joint = new(Mathf.Cos(a) * reach, Mathf.Sin(a) * reach);
            Vector2 to = local - joint;
            if (to.sqrMagnitude > .01f) aimGoal = Mathf.Clamp(Mathf.Atan2(to.y, to.x) * Mathf.Rad2Deg, headAimLimits.x, headAimLimits.y);
        }
        aimAngle = Mathf.LerpAngle(aimAngle, aimGoal, 1f - Mathf.Exp(-aimRate * dt));

        Apply(dt);
        HoldMask();
        FollowIsolationOrder();
        UpdateLampLight();
        UpdateBeamClips();
    }

    /// <summary>지금 값으로 Transform을 바로 맞춘다. 패턴이 같은 프레임에 바퀴 자리를 읽거나 판정하기 전에 부른다.</summary>
    public void ApplyPose() => Apply(0f);

    private void Apply(float dt)
    {
        int facing = controller != null && controller.Facing < 0 ? -1 : 1;
        // 표면 방향(그림 기준): 월드 법선을 바라보는 쪽 기준으로 바꿔 위(+y)가 법선을 향하게 돈다.
        Vector2 n = SurfaceNormal.sqrMagnitude > 1e-4f ? SurfaceNormal.normalized : Vector2.up;
        Vector2 localNormal = new(n.x * facing, n.y);
        float targetAngle = Mathf.Atan2(-localNormal.x, localNormal.y) * Mathf.Rad2Deg;
        surfaceAngle = dt > 0f ? Mathf.LerpAngle(surfaceAngle, targetAngle, 1f - Mathf.Exp(-surfaceRate * dt)) : targetAngle;
        if (pose != null)
        {
            float depth = Mathf.Max(0f, BurrowDepth);
            pose.localPosition = new Vector3(-localNormal.x * depth, -localNormal.y * depth, pose.localPosition.z);
            pose.localRotation = Quaternion.Euler(0f, 0f, surfaceAngle + tilt);
        }

        drumAngle = Mathf.Repeat(drumAngle + spinRate * dt, 360f);
        carrierAngle = Mathf.Repeat(carrierAngle + spinRate * carrierRatio * dt, 360f);
        planetAngle = Mathf.Repeat(planetAngle + spinRate * planetRatio * dt, 360f);
        if (drum != null) drum.localRotation = Quaternion.Euler(0f, 0f, drumAngle);
        if (carrier != null) carrier.localRotation = Quaternion.Euler(0f, 0f, carrierAngle);
        if (planets != null)
            foreach (var p in planets) if (p != null) p.localRotation = Quaternion.Euler(0f, 0f, planetAngle);

        // 칼날: 드럼 기준 같은 간격, 뿌리가 반지름 방향으로 미끄러진다.
        if (blades != null && blades.Length > 0)
        {
            float root = Mathf.Lerp(bladeRoot.x, bladeRoot.y, Smooth(deploy));
            for (int i = 0; i < blades.Length; i++)
            {
                var b = blades[i];
                if (b == null) continue;
                float a = 90f + 360f * i / blades.Length;
                float r = a * Mathf.Deg2Rad;
                b.SetLocalPositionAndRotation(new Vector3(Mathf.Cos(r) * root, Mathf.Sin(r) * root, 0f), Quaternion.Euler(0f, 0f, a));
            }
        }

        // 칼날 회전 고리: 칼날이 펴지고 빠르게 돌 때만(돌림은 프레임 착시가 없게 제한).
        ringAngle = Mathf.Repeat(ringAngle + Mathf.Clamp(spinRate, -540f, 540f) * dt, 360f);
        if (spinRing != null) spinRing.localRotation = Quaternion.Euler(0f, 0f, ringAngle);
        if (spinRingRenderer != null)
        {
            float k = deploy * Mathf.Clamp01((Mathf.Abs(spinRate) - ringSpin * .5f) / ringSpin);
            SetGlow(spinRingRenderer, k > .03f, k * (.8f + .2f * Mathf.Sin(Time.time * 37f)));
        }

        // 탐조등 팔
        float f = Smooth(fold);
        float reach = Mathf.Lerp(armReach.x, armReach.y, f);
        float armDegrees = Mathf.Lerp(armAngle.x, armAngle.y, f);
        float headDegrees = Mathf.LerpAngle(aimAngle, headAngle.y, f);
        if (arm != null) arm.localRotation = Quaternion.Euler(0f, 0f, armDegrees);
        if (armRod != null) armRod.localPosition = new Vector3(reach - rodLength, 0f, 0f);
        if (lampJoint != null) lampJoint.localPosition = new Vector3(reach, 0f, 0f);
        if (lampHead != null) lampHead.localRotation = Quaternion.Euler(0f, 0f, headDegrees - armDegrees);
        float flicker = .93f + .07f * Mathf.Sin(Time.time * 23f) * Mathf.Sin(Time.time * 7.3f);
        if (lens != null) SetGlow(lens, lamp > .02f, lamp * flicker);
        // 빛: 렌즈 면에서 빛 방향으로 사거리까지, 지형에 닿으면 그 앞에서 끊는다(빛 그림만 렌즈 기준으로 줄인다).
        MeasureBeam();
        if (beam != null) SetGlow(beam, lamp > .05f, lamp * lamp * flicker, beamReach / beamSpriteLength);
    }

    // 렌즈 면과 빛 방향(월드). 좌우 반전(FacingObject Scale −1)까지 들어가도록 점 두 개의 변환으로 잰다.
    private void MeasureBeam()
    {
        float range = BeamRange;
        if (lampHead == null) { beamReach = range; return; }
        beamOrigin = lampHead.TransformPoint(new Vector3(lensOffset, 0f, 0f));
        Vector2 ahead = (Vector2)lampHead.TransformPoint(new Vector3(lensOffset + 1f, 0f, 0f)) - beamOrigin;
        beamDirection = ahead.sqrMagnitude > 1e-6f ? ahead.normalized : Vector2.right;
        beamReach = range;
        beamHit = false;
        if (!Application.isPlaying || lamp <= .05f || controller == null || controller.Motor == null) return;
        var hit = controller.Motor.RaycastEnvironment(beamOrigin, beamDirection, range);
        if (hit.collider == null) return;
        beamReach = Mathf.Clamp(hit.distance + .15f, .3f, range);
        beamHit = true;
        beamHitPoint = hit.point;
        beamHitNormal = hit.normal;
        beamHitDistance = hit.distance;
    }

    // 빛 자르개: 빛 그림은 렌즈 기준으로 같은 비율로 줄기 때문에, 바닥에 비스듬히 닿으면 원뿔 한쪽이 지형 속까지 그려진다.
    // 축·두 가장자리 광선이 지형에 닿으면 그 면 뒤를 빛 전용 Mask로 가린다(빛이 표면에서 끊겨 보인다).
    // 축 광선이 지나간 빈 곳(렌즈 ~ 축이 닿은 곳)은 가리지 않는다(가장자리가 닿은 면 너머로 축이 빠지면 그 앞까지만 가린다).
    // 등장 연출·땅파기 중에는 자르지 않는다(빛이 Mask를 안 쓰는 부속이어야 등장 연출이 숨긴다. 땅파기 Mask는 따로 쓴다).
    private void UpdateBeamClips()
    {
        int count = beamClips != null ? beamClips.Length : 0;
        int used = 0, bounded = 0;
        bool measure = count > 0 && Application.isPlaying && !maskActive && beam != null && beam.enabled && CanClipBeam()
            && (EnemyPool.Instance == null || !EnemyPool.Instance.IsSpawning(controller));
        if (measure)
        {
            var motor = controller.Motor;
            float k = beamReach / beamSpriteLength;
            float far = beamLensHalf + beamSpriteLength * Mathf.Tan(beamHalfAngle * Mathf.Deg2Rad);
            Vector2 dir = beamDirection, side = new(-dir.y, dir.x);
            float open = beamHit ? beamHitDistance : beamReach;
            if (beamHit) PlaceClip(beamClips[used++], beamHitPoint, beamHitNormal);
            for (int q = -1; q <= 1 && used < count; q += 2)
            {
                Vector2 start = beamOrigin + side * (q * beamLensHalf * k);
                Vector2 along = beamOrigin + dir * beamReach + side * (q * far * k) - start;
                float length = along.magnitude;
                if (length < 1e-3f) continue;
                var hit = motor.RaycastEnvironment(start, along / length, length);
                if (hit.collider == null) continue;
                Vector2 n = hit.normal.sqrMagnitude > 1e-6f ? hit.normal.normalized : -dir;
                // 축 광선이 지나간 빈 곳(렌즈 ~ 축이 닿은 곳)은 가리지 않는다. 축이 이 면 높이를 지나 뒤로 넘어가면(낭떠러지 너머·발판 옆면 위),
                // 자르개를 면을 따라 밀어 축이 면을 지나는 곳 앞까지만 가린다.
                float so = Vector2.Dot(beamOrigin - hit.point, n), se = Vector2.Dot(beamOrigin + dir * open - hit.point, n);
                if (so < -ClipSlack) continue;
                float lateral = 0f;
                if (se < -ClipSlack)
                {
                    Vector2 tangent = new(n.y, -n.x);
                    Vector2 cross = beamOrigin + dir * (open * Mathf.Clamp01(so / (so - se)));
                    float tc = Vector2.Dot(cross - hit.point, tangent);
                    float sign = Vector2.Dot(dir, tangent) >= 0f ? 1f : -1f;
                    if (sign * tc <= ClipSlack) continue;
                    lateral = tc - sign * (ClipSlack + beamClipSize * .5f);
                    bounded++;
                }
                PlaceClip(beamClips[used++], hit.point, n, lateral);
            }
        }
        for (int i = used; i < count; i++)
            if (beamClips[i] != null && beamClips[i].enabled) beamClips[i].enabled = false;
        BeamClipCount = used;
        BeamBoundedClipCount = bounded;
        // 땅파기 Mask가 빛의 Mask 설정을 맡고 있는 동안에는 건드리지 않는다(끝나면 되돌린 값을 다음 프레임에 맞춘다).
        if (!maskActive && beam != null)
        {
            var want = used > 0 ? SpriteMaskInteraction.VisibleOutsideMask : SpriteMaskInteraction.None;
            if (beam.maskInteraction != want) beam.maskInteraction = want;
        }
    }

    private bool CanClipBeam() => lamp > .05f && controller != null && controller.Motor != null && lampHead != null;

    // 한 변을 면에 두고 면 뒤로 펼친 정사각형(lateral = 면을 따라 민 거리, 접선 (n.y, −n.x) 방향).
    // 빛(부모)의 Scale·좌우 반전을 거꾸로 풀어 월드에서 정사각형이 되게 한다.
    private void PlaceClip(SpriteMask mask, Vector2 point, Vector2 normal, float lateral = 0f)
    {
        if (mask == null) return;
        if (!mask.enabled) mask.enabled = true;
        var t = mask.transform;
        var parent = t.parent;
        Vector2 n = normal.sqrMagnitude > 1e-6f ? normal.normalized : -beamDirection;
        Vector2 center = point - n * (beamClipSize * .5f) + new Vector2(n.y, -n.x) * lateral - PresentationShift();
        Vector3 local = parent != null ? parent.InverseTransformPoint(new Vector3(center.x, center.y, parent.position.z)) : (Vector3)center;
        Vector2 up = parent != null ? (Vector2)parent.InverseTransformVector(n) : n;
        Vector2 size = mask.sprite != null ? (Vector2)mask.sprite.bounds.size : Vector2.one;
        float inverse = up.magnitude;
        t.localPosition = new Vector3(local.x, local.y, 0f);
        t.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(-up.x, up.y) * Mathf.Rad2Deg);
        t.localScale = new Vector3(beamClipSize * inverse / Mathf.Max(1e-4f, size.x), beamClipSize * inverse / Mathf.Max(1e-4f, size.y), 1f);
    }

    private void ClearBeamClips()
    {
        BeamClipCount = BeamBoundedClipCount = 0;
        if (beamClips != null)
            foreach (var c in beamClips) if (c != null && c.enabled) c.enabled = false;
        if (!maskActive && beam != null && beam.maskInteraction != SpriteMaskInteraction.None) beam.maskInteraction = SpriteMaskInteraction.None;
    }

    // 화면 보간(FixedMotionBody)이 렌더 때 루트 차이만큼 그림을 옮기므로, 지형에 고정할 Mask는 그만큼 미리 뺀다.
    private Vector2 PresentationShift()
    {
        if (motionBody == null) motionBody = GetComponent<FixedMotionBody>();
        return motionBody != null && motionBody.isActiveAndEnabled ? (Vector2)motionBody.PresentationPosition - (Vector2)transform.position : Vector2.zero;
    }

    // 어둠 광원: 등이 켜져 있을 때만 켜고, 빛과 같은 자리·방향(월드)·길이로 맞춘다(반전된 계층에서 로컬 방향을 쓰지 않는다).
    private void UpdateLampLight()
    {
        if (lampLight == null) return;
        bool on = lamp > .3f && beam != null && beam.enabled;
        if (lampLight.IsOn != on) lampLight.SetOn(on);
        lampLight.Radius = Mathf.Max(.5f, beamReach);
        lampLight.Direction = beamDirection;
    }

    private static float Smooth(float x)
    {
        x = Mathf.Clamp01(x);
        return x * x * (3f - 2f * x);
    }

    public void SetHittable(bool value)
    {
        if (hideColliders == null) return;
        foreach (var c in hideColliders)
            if (c != null && c.enabled != value) c.enabled = value;
    }

    /// <summary>표면(월드 점·법선) 바깥만 보이게 한다. 같은 자리의 다른 적에 Mask가 섞이지 않도록 이 적을 Sorting Group으로 묶는다.</summary>
    public void BeginBurrowMask(Vector2 surfacePoint, Vector2 normal)
    {
        maskPoint = surfacePoint;
        maskNormal = normal.sqrMagnitude > 1e-4f ? normal.normalized : Vector2.up;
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

    public void HoldMaskAt(Vector2 surfacePoint, Vector2 normal)
    {
        maskPoint = surfacePoint;
        maskNormal = normal.sqrMagnitude > 1e-4f ? normal.normalized : Vector2.up;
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

    // 묶음은 본체가 지금 그려지는 순서를 따른다(다른 곳이 Renderer 정렬을 올리면 묶음도 같이 올라간다).
    private void FollowIsolationOrder()
    {
        if (isolation == null || !isolationOwned || maskedRenderers == null || maskedRenderers.Length == 0 || maskedRenderers[0] == null) return;
        var reference = maskedRenderers[0];
        if (isolation.sortingLayerID != reference.sortingLayerID) isolation.sortingLayerID = reference.sortingLayerID;
        if (isolation.sortingOrder != reference.sortingOrder) isolation.sortingOrder = reference.sortingOrder;
    }

    // Mask 한 변을 표면에 두고 법선 쪽으로 펼친다. 화면 보간(FixedMotionBody)이 렌더 때 루트 차이만큼 옮기므로 그만큼 미리 빼 둔다.
    private void HoldMask()
    {
        if (!maskActive || burrowMask == null) return;
        var mask = burrowMask.transform;
        Vector2 center = maskPoint + maskNormal * (maskSize * .5f) - PresentationShift();
        float angle = Mathf.Atan2(-maskNormal.x, maskNormal.y) * Mathf.Rad2Deg;
        mask.SetPositionAndRotation(new Vector3(center.x, center.y, mask.position.z), Quaternion.Euler(0f, 0f, angle));
    }

    // 빛 효과만 크기를 바꾼다(scale, 기준점 기준 — 기계 부품 Scale은 그대로).
    private void SetGlow(SpriteRenderer r, bool on, float k, float scale = 1f)
    {
        bool show = on && k > .001f;
        if (r.enabled != show) r.enabled = show;
        if (!show) return;
        if (scale != 1f || r.transform.localScale.x != 1f) r.transform.localScale = new Vector3(scale, scale, 1f);
        Material m = r.sharedMaterial;
        if (m == null || !m.HasProperty(IntensityId)) return;
        block ??= new MaterialPropertyBlock();
        r.GetPropertyBlock(block);
        block.SetFloat(IntensityId, m.GetFloat(IntensityId) * k);
        r.SetPropertyBlock(block);
    }
}
