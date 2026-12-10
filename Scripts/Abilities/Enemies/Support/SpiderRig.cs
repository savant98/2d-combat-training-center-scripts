using Unity.Profiling;
using UnityEngine;

// 거미형 추적자(Pursuer V3)의 절차 애니메이션 리그. 표시 전용 자식(Body·Limbs)만 움직이고, Root 위치·물리는 건드리지 않는다.
// - 파일 나눔: 본체(요청·읽기·몸 자세·Snap·쉬는 자세·움찔) / .Surface(간격 광선·표면 Up 추정) / .Legs(세 다리 보행·IK)
//   / .Turn(빠른 돌아서기·속도 한도) / .Weapons(톱날 팔·함정·케이블·궤적·불꽃·발광).
// - 실행 순서: SpiderTurnBrake(−50, 속도 한도) → 모터 이동(0) → 패턴 Update(요청) → FixedMotionPresentation(99, 보간 위치 계산)
//   → 이 리그(250) → PursuerHudAnchor(260) → 대비 선(300).
// - 좌표: 계산은 월드에서 하고, 마디에 쓸 때만 Limbs·Model 로컬로 바꾼다(InverseTransformPoint/Vector가 FacingObject 거울을 따른다).
//   마디에는 루트 localPosition과 마디 localRotation만 쓴다. Scale은 바꾸지 않는다(기계 Scale 변형 금지).
// - 물리 질의는 SpiderSurface(모터 RaycastEnvironment)만 쓴다. Physics2D를 직접 부르지 않는다.
// - 성능 계측: ProfilerMarker "SpiderRig.LateUpdate", RaycastsLastFrame(이번 프레임 모터 광선 수), PropertyBlockWritesLastFrame(MPB 쓰기 수).
[DefaultExecutionOrder(250)]
[DisallowMultipleComponent]
public sealed partial class SpiderRig : MonoBehaviour
{
    public enum Stance { Walk, Prep, Tuck, Grab, Raise, Thrust, Land }
    public enum SawMode { Idle, Chase, Attack }
    public const int ArmNear = 0, ArmFar = 1;

    private const int LegCount = 6, ArmCount = 2;
    private static readonly ProfilerMarker LateUpdateMarker = new("SpiderRig.LateUpdate");

    [Header("Links")]
    [Tooltip("리그 상수(몸 높이·뼈대·걸음 표·톱날·발광 배율). 생성 도구가 Sprite 표의 rig 행으로 채운다.")]
    [SerializeField] private SpiderRigLayout layout = new();
    [Tooltip("리그가 움직이는 부품 연결(생성 도구가 채운다).")]
    [SerializeField] private SpiderRigParts parts = new();
    [Tooltip("톱날 불꽃(소리 없음). 광폭이거나 Sparks 요청 중 평균 sparkInterval초마다 톱날 가장자리에서 재생한다.")]
    [SerializeField] private FeedbackDataSO sparkFeedback;
    [Tooltip("경직 단계·돌아서기 설정(Settings)을 읽는다. 비어 있으면 자식에서 찾는다.")]
    [SerializeField] private PursuerHealth health;

    private EnemyController controller;
    private PursuerUnit unit;
    private FixedMotionBody motionBody;
    private Transform body, model, limbs;
    private bool initialized, ready, needsSnap = true;

    // ----- 패턴 요청
    private float heat, trapExtend = float.NaN, leanRequest = float.NaN;
    private bool coreBlink;
    private float coreBlinkStart;
    private Vector2 wantDir;
    private bool forcedUpOn, forcedUpSoft;
    private Vector2 forcedUp = Vector2.up;
    private float forcedUpRate = 14f;

    // ----- 프레임 상태
    private Vector2 up = Vector2.up;
    private int lastFacing = 1;
    private Vector2 lastRootPos;
    private Vector2 velocity;
    private Stance stance;
    private bool stanceExplicit;
    private PursuerHealth.StaggerStage staggerStage;
    private float staggerTime, rebootProgress;
    private int berserkLevel;
    private float berserkBlend;
    private float rideCurrent = 1.25f, bodyOffset, bob, leanCurrent, squeeze;
    private Vector2 flinchDir;
    private float flinchStart = float.NegativeInfinity;
    private int mpbWrites;
    private static MaterialPropertyBlock block;

    // ===== 연결 =====
    public SpiderRigLayout Layout { get => layout; set { layout = value ?? new SpiderRigLayout(); initialized = false; } }
    public SpiderRigParts Parts { get => parts; set { parts = value ?? new SpiderRigParts(); initialized = false; } }
    public FeedbackDataSO SparkFeedback { get => sparkFeedback; set => sparkFeedback = value; }
    public PursuerHealth Health { get => health; set => health = value; }

    // ===== 패턴 요청(값은 유지된다. 패턴 OnStop에서 ResetRequests) =====
    public Stance RequestedStance { get; set; }
    public SawMode Saw { get; set; } = SawMode.Chase;
    /// <summary>0~1 예고 진행. 슬릿·톱날 밝기를 보간한다(Hot 배율은 ×.75 → ×1, 1을 넘지 않는다).</summary>
    public float Heat { get => heat; set => heat = float.IsNaN(value) ? 0f : Mathf.Clamp01(value); }
    /// <summary>함정 펼침 0~1. float.NaN이면 추격 중 2Hz 작은 맥동.</summary>
    public float TrapExtend { get => trapExtend; set => trapExtend = value; }
    public bool Sparks { get; set; }
    public bool Danger { get; set; }
    /// <summary>코어 깜빡임(coreBlinkHz 사각파). 켜는 순간 꺼진 위상부터 시작한다.</summary>
    public bool CoreBlink
    {
        get => coreBlink;
        set
        {
            if (value && !coreBlink) coreBlinkStart = Time.time;
            coreBlink = value;
        }
    }
    public float ExtraCrouch { get; set; }
    /// <summary>몸 기울기(도, 음수 = 머리 숙임). float.NaN이면 걸음 표·자세에서 자동.</summary>
    public float Lean { get => leanRequest; set => leanRequest = value; }
    public bool LockFacing { get; set; }
    /// <summary>진행하려는 방향(단위 벡터로 저장). zero = 없음.</summary>
    public Vector2 WantDir { get => wantDir; set => wantDir = value.sqrMagnitude > 1e-8f ? value.normalized : Vector2.zero; }

    public void SetForcedUp(Vector2 up, bool soft, float rate = 14f)
    {
        if (up.sqrMagnitude < 1e-8f || float.IsNaN(up.x) || float.IsNaN(up.y))
        {
            ClearForcedUp();
            return;
        }
        forcedUpOn = true;
        forcedUp = up.normalized;
        forcedUpSoft = soft;
        forcedUpRate = rate > 0f ? rate : (layout != null ? layout.upRateForced : 14f);
    }

    public void ClearForcedUp() => forcedUpOn = false;

    /// <summary>요청 전부를 기본값으로(Stance Walk, Saw Chase, TrapExtend·Lean NaN, 강제 Up·팔 목표·찌르기·케이블 해제).</summary>
    public void ResetRequests()
    {
        RequestedStance = Stance.Walk;
        Saw = SawMode.Chase;
        heat = 0f;
        trapExtend = float.NaN;
        Sparks = false;
        Danger = false;
        coreBlink = false;
        ExtraCrouch = 0f;
        leanRequest = float.NaN;
        LockFacing = false;
        wantDir = Vector2.zero;
        forcedUpOn = false;
        for (int a = 0; a < ArmCount; a++)
        {
            ClearArmTarget(a);
            thrustFrame[a] = int.MinValue / 2;
        }
        cableOn = false;
    }

    // ===== 읽기 =====
    public Vector2 Up => up;
    public Vector2 Forward => FacingSign * new Vector2(up.y, -up.x);
    public bool IsNarrow => isNarrow && !Staggered;
    public bool IsOnCeiling => ceilingFeet >= 2;
    public bool Airborne => airborne;
    public float Ride => rideCurrent;
    public float SawRadius => layout != null ? layout.sawRadius : .34f;
    /// <summary>몸 중심의 논리 위치(보간 전 — 판정과 같은 프레임).</summary>
    public Vector3 BodyWorld => parts != null && parts.body != null ? parts.body.position : transform.position;
    /// <summary>움찔·흔들림·기울기를 뺀 몸 자리(Root + Up × clamp(ride − 배 쪽 간격)).</summary>
    public Vector3 BodyRestWorld
    {
        get
        {
            Vector2 rootPos = transform.position;
            float ride = layout != null ? layout.ride : 1.25f, clamp = layout != null ? layout.rideClamp : .6f;
            float offset = gapDownOk ? Mathf.Clamp(ride - gapDown, -clamp, clamp) : 0f;
            Vector2 p = rootPos + up * offset;
            return new Vector3(p.x, p.y, BodyWorld.z);
        }
    }
    public int PlantedCount => plantedCount;
    public int StepCount { get; private set; }
    public int TurnCount { get; private set; }
    public int SwapCount { get; private set; }

    /// <summary>이번 프레임 리그가 쏜 모터 광선 수(성능 계측).</summary>
    public int RaycastsLastFrame { get; private set; }
    /// <summary>이번 프레임 리그가 쓴 MaterialPropertyBlock 수(성능 계측 — 값이 바뀐 렌더러만 쓴다).</summary>
    public int PropertyBlockWritesLastFrame { get; private set; }

    private int FacingSign => controller != null ? (controller.Facing >= 0 ? 1 : -1) : (lastFacing >= 0 ? 1 : -1);
    private bool Staggered => staggerStage != PursuerHealth.StaggerStage.None;

    // ===== Unity =====
    private void Awake() => EnsureInit();

    private void OnEnable()
    {
        EnsureInit();
        needsSnap = true;
        StepCount = TurnCount = SwapCount = 0;
        flinchStart = float.NegativeInfinity;
        // 풀 재사용: 이전 생성의 발광 단계(경직 중 어두운 값)와 톱날 속도를 이어받지 않고 새 개체처럼 시작한다.
        levelLimb = levelBody = levelCore = levelHead = levelSlit = 1f;
        sawSpeed = 0f;
        InvalidateGlowCache();
        EnemyHealth.DamageApplied -= OnDamageApplied;
        EnemyHealth.DamageApplied += OnDamageApplied;
    }

    private void OnDisable()
    {
        EnemyHealth.DamageApplied -= OnDamageApplied;
        AbortTurn();
        ResetRequests();
        HideTrails();
        RestoreTrap();
        ApplyCable();
        flinchStart = float.NegativeInfinity;
        InvalidateGlowCache();
    }

    private void LateUpdate()
    {
        using (LateUpdateMarker.Auto())
        {
            int rays = SpiderSurface.QueryCount;
            mpbWrites = 0;
            EnsureInit();
            if (!ready)
            {
                RaycastsLastFrame = PropertyBlockWritesLastFrame = 0;
                return;
            }
            if (motionBody == null) motionBody = GetComponent<FixedMotionBody>();
            float dt = Mathf.Max(0f, Time.deltaTime);
            ReadState();

            Vector2 rootPos = transform.position;
            float allowed = layout.legReach + velocity.magnitude * Mathf.Max(dt, .02f) * 1.5f;
            bool external = (rootPos - lastRootPos).magnitude > allowed || controller.Facing != lastFacing;
            if (needsSnap || external)
            {
                AbortTurn();
                Snap(controller.Facing);
            }
            else
            {
                UpdateTurn(dt);
                bool refresh = RefreshSurfaceCache(false);
                UpdateUp(dt);
                UpdateBody(dt);
                UpdateLegs(dt, refresh);
                UpdateArms(dt);
                SolveLimbs();
            }
            UpdateWeapons(dt);
            UpdateGlow(dt);
            lastRootPos = rootPos;
            RaycastsLastFrame = SpiderSurface.QueryCount - rays;
            PropertyBlockWritesLastFrame = mpbWrites;
        }
    }

    // ===== 초기화 =====
    private void EnsureInit()
    {
        if (initialized) return;
        initialized = true;
        layout ??= new SpiderRigLayout();
        parts ??= new SpiderRigParts();
        block ??= new MaterialPropertyBlock();
        if (controller == null) controller = GetComponent<EnemyController>();
        if (unit == null) unit = GetComponent<PursuerUnit>();
        if (health == null) health = GetComponentInChildren<PursuerHealth>(true);
        if (motionBody == null) motionBody = GetComponent<FixedMotionBody>();
        body = parts.body;
        model = body != null ? body.parent : null;
        limbs = FindLimbs();
        ready = controller != null && body != null && model != null && limbs != null;
        rideCurrent = layout.ride;
        if (controller != null) lastFacing = controller.Facing >= 0 ? 1 : -1;
        lastRootPos = transform.position;
        CaptureWeaponBases();
        ClassifyGlows();
    }

    private Transform FindLimbs()
    {
        if (parts == null) return null;
        if (parts.legs != null)
            foreach (var leg in parts.legs)
                if (leg != null && leg.root != null && leg.root.parent != null) return leg.root.parent;
        if (parts.arms != null)
            foreach (var arm in parts.arms)
                if (arm != null && arm.root != null && arm.root.parent != null) return arm.root.parent;
        return null;
    }

    private void ReadState()
    {
        velocity = controller != null ? controller.Velocity : Vector2.zero;
        if (float.IsNaN(velocity.x) || float.IsNaN(velocity.y)) velocity = Vector2.zero;
        staggerStage = health != null ? health.Stage : PursuerHealth.StaggerStage.None;
        staggerTime = health != null ? health.StageTime : 0f;
        float reboot = Settings != null ? Settings.staggerRebootSeconds : .7f;
        rebootProgress = staggerStage == PursuerHealth.StaggerStage.Reboot ? Mathf.Clamp01(staggerTime / Mathf.Max(.01f, reboot)) : 0f;
        berserkLevel = unit != null ? unit.BerserkLevel : 0;
        berserkBlend = unit != null ? unit.BerserkBlend : 0f;

        stanceExplicit = RequestedStance != Stance.Walk;
        stance = RequestedStance;
        if (!stanceExplicit && unit != null)
        {
            switch (unit.CurrentPose)
            {
                case PursuerUnit.Pose.Windup: stance = Stance.Prep; stanceExplicit = true; break;
                case PursuerUnit.Pose.Dash: stance = Stance.Tuck; stanceExplicit = true; break;
            }
        }
        if (!stanceExplicit && airborne) stance = Stance.Tuck;   // 공중 자동 Tuck(다리는 계속 디딤을 찾는다)
    }

    private PursuerHuntDataSO Settings => health != null ? health.Settings : null;

    private SpiderGait CurrentGait()
    {
        if (berserkLevel >= 1) return layout.berserk;
        return velocity.magnitude >= 5.1f ? layout.chase : layout.walk;
    }

    // ===== Snap =====
    /// <summary>
    /// 돌아서기 없이 즉시 방향을 정하고, 8방향 표면으로 Up을 정한 뒤 몸·발을 다시 놓는다(등장·Pool 재사용·외부 이동 감지).
    /// </summary>
    public void Snap(int facing)
    {
        EnsureInit();
        if (!ready) return;
        facing = facing >= 0 ? 1 : -1;
        ClearTurnState();
        if (controller.Facing != facing) controller.FacingUpdate(facing);
        lastFacing = facing;
        velocity = controller.Velocity;

        Vector2 rootPos = transform.position;
        up = SpiderSurface.Nearest(controller, rootPos, layout.legReach, out _, out var normal) ? normal.normalized : Vector2.up;
        nearestOk = false;
        nextUpCheck = 0f;
        RefreshSurfaceCache(true);

        // 몸: 평활 없이 바로 놓는다.
        float ride = layout.ride;
        rideCurrent = ride;
        bodyOffset = gapDownOk && gapDown <= ride + 1.2f ? Mathf.Clamp(ride - gapDown, -layout.rideClamp, layout.rideClamp) : 0f;
        bob = 0f;
        leanCurrent = float.IsNaN(leanRequest) ? 0f : leanRequest;
        flinchStart = float.NegativeInfinity;
        ApplyBodyTransform(rootPos + up * bodyOffset, leanCurrent);
        lastBodyPos = body.position;

        // 발: 이상 디딤점이 있으면 바로 디디고, 없으면 쉬는 자리에 둔다.
        ComputeHips();
        for (int i = 0; i < LegCount; i++)
        {
            ref var leg = ref legs[i];
            leg.stepping = false;
            leg.t = 0f;
            if (FindIdeal(i, Vector2.zero, out var point, out var n))
            {
                leg.foot = point;
                leg.normal = n;
                leg.planted = leg.anchored = true;
            }
            else
            {
                leg.foot = body.TransformPoint(Vec(layout.rest, i));
                leg.normal = up;
                leg.planted = leg.anchored = false;
            }
            leg.idealOk = false;
        }
        idealsValid = false;
        CountPlanted();
        airTime = 0f;
        airborne = false;

        // 팔: 쉬는 자리.
        Vector2 bodyPos = body.position;
        for (int a = 0; a < ArmCount; a++)
        {
            shoulderWorld[a] = body.TransformPoint(Vec(layout.shoulders, a));
            Vector2 rest = SpiderIK.ClampReach(shoulderWorld[a], body.TransformPoint(Vec(layout.armRest, a)), ArmReach);
            armOffset[a] = rest - bodyPos;
            wristWorld[a] = rest;
        }
        armsReady = true;
        SolveLimbs();
        lastRootPos = rootPos;
        needsSnap = false;
    }

    // ===== 몸 자세 =====
    private void UpdateBody(float dt)
    {
        Vector2 rootPos = transform.position;
        var gait = CurrentGait();
        float speed = velocity.magnitude;

        float baseRide = layout.ride;
        if (stance == Stance.Prep) baseRide = layout.crouch;
        if (staggerStage == PursuerHealth.StaggerStage.Down) baseRide = layout.slump;
        else if (staggerStage == PursuerHealth.StaggerStage.Reboot) baseRide = Mathf.Lerp(layout.slump, layout.ride, SpiderIK.Smooth(rebootProgress));

        // 좁은 곳: 몸 중심에서 등 쪽 면까지가 1.12보다 가까우면 몸을 낮춘다(배 쪽 면에서 .85 아래로는 내리지 않는다).
        float restOffset = gapDownOk ? Mathf.Clamp(baseRide - gapDown, -layout.rideClamp, layout.rideClamp) : 0f;
        float ceilingFromBody = gapUpMin - restOffset;
        squeeze = Mathf.Clamp(1.12f - ceilingFromBody, 0f, Mathf.Max(0f, baseRide - .85f));

        float dip = 0f;
        if (turning)
        {
            float total = Mathf.Max(.01f, TurnBrace + TurnYaw + TurnSettle);
            dip = layout.turnDip * Mathf.Sin(Mathf.PI * Mathf.Clamp01(turnTime / total));
        }
        float rideTarget = Mathf.Max(.35f, baseRide - ExtraCrouch - squeeze - dip);
        rideCurrent = rideTarget;

        float offsetTarget = gapDownOk && gapDown <= rideTarget + 1.2f ? Mathf.Clamp(rideTarget - gapDown, -layout.rideClamp, layout.rideClamp) : 0f;
        bodyOffset = Mathf.Lerp(bodyOffset, offsetTarget, SpiderIK.Ease(turning ? 30f : 12f, dt));
        float bobTarget = Staggered ? 0f : -2f * gait.bob * Mathf.Clamp01(steppingCount / 3f);
        bob = Mathf.Lerp(bob, bobTarget, SpiderIK.Ease(14f, dt));

        float leanTarget;
        if (!float.IsNaN(leanRequest)) leanTarget = leanRequest;
        else if (Staggered) leanTarget = staggerStage == PursuerHealth.StaggerStage.Down ? -5f : Mathf.Lerp(-5f, 0f, rebootProgress);
        else
        {
            leanTarget = stance switch
            {
                Stance.Prep => 9f,
                Stance.Raise => 8f,
                Stance.Thrust => 5f,
                Stance.Tuck => -4f,
                _ => gait.lean * Mathf.Clamp01(speed / Mathf.Max(.01f, gait.speed)),
            };
        }
        leanCurrent = Mathf.Lerp(leanCurrent, leanTarget, SpiderIK.Ease(12f, dt));

        Vector2 flinch = Vector2.zero;
        float flinchK = (Time.time - flinchStart) / Mathf.Max(.01f, layout.flinchSeconds);
        if (!Staggered && flinchK >= 0f && flinchK < 1f) flinch = flinchDir * (layout.flinchDistance * (1f - flinchK));

        ApplyBodyTransform(rootPos + up * (bodyOffset + bob) + flinch, leanCurrent);
    }

    private void ApplyBodyTransform(Vector2 world, float lean)
    {
        float z = body.localPosition.z;
        Vector3 local = model.InverseTransformPoint(new Vector3(world.x, world.y, body.position.z));
        body.localPosition = new Vector3(local.x, local.y, z);
        Vector2 upLocal = model.InverseTransformVector(up);
        body.localRotation = Quaternion.Euler(0f, 0f, SpiderIK.Angle(upLocal) - 90f + lean);
    }

    /// <summary>Body의 월드 머리 쪽(+x)·등 쪽(+y) 단위 벡터(FacingObject 거울 포함).</summary>
    private void BodyAxes(out Vector2 forward, out Vector2 back)
    {
        forward = ((Vector2)body.TransformVector(Vector3.right)).normalized;
        back = ((Vector2)body.TransformVector(Vector3.up)).normalized;
    }

    // ===== 움찔 =====
    private void OnDamageApplied(EnemyHealth target, WeaponBaseSO.DamageInfo info, float amount)
    {
        if (target == null || health == null || !ReferenceEquals(target, health) || amount <= 0f) return;
        if (health.IsStaggered || !ready) return;
        Vector2 bodyPos = BodyWorld;
        Vector2 dir = Vector2.zero;
        if (info.sourceOwner != null) dir = bodyPos - (Vector2)info.sourceOwner.transform.position;
        else if (info.knockbackOrigin != Vector2.zero) dir = bodyPos - info.knockbackOrigin;
        if (dir.sqrMagnitude < 1e-6f) dir = -Forward;
        flinchDir = dir.normalized;
        flinchStart = Time.time;
    }

    // ===== 쉬는 자세(Editor 생성 도구용) =====
    /// <summary>
    /// 평평한 바닥이 Root 아래 ride에 있다고 보고 쉬는 자세를 마디 회전·루트 위치에 기록한다(Play 없이 Layout만으로 계산).
    /// 생성 도구가 Prefab 저장 직전에 부른다. Wave 격자 Tool 그림·Pool 생성 직후 첫 프레임이 이 자세를 쓴다.
    /// </summary>
    public void PoseRest()
    {
        var l = layout ?? new SpiderRigLayout();
        if (parts == null || parts.body == null) return;
        Transform bodyNode = parts.body, modelNode = bodyNode.parent;
        Transform limbsNode = FindLimbs();
        Vector3 rootPos = transform.position;
        if (modelNode != null)
        {
            Vector3 local = modelNode.InverseTransformPoint(rootPos);
            bodyNode.localPosition = new Vector3(local.x, local.y, bodyNode.localPosition.z);
        }
        bodyNode.localRotation = Quaternion.identity;
        SetLocalXY(parts.core, l.corePos);
        SetLocalXY(parts.waistGear, l.waistPos);
        if (parts.turnPlate != null) parts.turnPlate.enabled = false;
        if (parts.turnRed != null) parts.turnRed.enabled = false;
        if (parts.hideOnTurn != null)
            foreach (var r in parts.hideOnTurn)
                if (r != null) r.enabled = true;
        if (parts.cable != null) parts.cable.enabled = false;
        if (parts.arms != null)
            foreach (var arm in parts.arms)
            {
                if (arm == null) continue;
                if (arm.sawTrail != null) arm.sawTrail.enabled = false;
                if (arm.stabTrail != null) arm.stabTrail.enabled = false;
                if (arm.sawSpin != null) arm.sawSpin.localRotation = Quaternion.identity;
            }
        if (limbsNode == null) return;

        Vector2 forward = ((Vector2)bodyNode.TransformVector(Vector3.right)).normalized;
        Vector2 n = Vector2.up;
        if (parts.legs != null)
            for (int i = 0; i < parts.legs.Length && i < LegCount; i++)
            {
                var leg = parts.legs[i];
                if (leg == null || leg.root == null) continue;
                Vector2 hip = bodyNode.TransformPoint(Vec(l.hips, i));
                Vector2 foot = bodyNode.TransformPoint(Vec(l.rest, i));
                Vector2 pole = n + forward * Val(l.legBias, i, 0f);
                WriteLeg(limbsNode, leg, LegSegs(l, i), hip, foot, n, pole);
            }
        if (parts.arms != null)
            for (int a = 0; a < parts.arms.Length && a < ArmCount; a++)
            {
                var arm = parts.arms[a];
                if (arm == null || arm.root == null) continue;
                Vector2 shoulder = bodyNode.TransformPoint(Vec(l.shoulders, a));
                float reach = .97f * (Mathf.Max(.05f, l.armSegs.x) + Mathf.Max(.05f, l.armSegs.y));
                Vector2 tip = SpiderIK.ClampReach(shoulder, bodyNode.TransformPoint(Vec(l.armRest, a)), reach);
                WriteArm(limbsNode, arm, l.armSegs, shoulder, tip, Vector2.up + forward * .35f);
            }
    }

    // ===== 마디 쓰기(PoseRest와 런타임 공용 — limbs를 인자로 받는다) =====
    private static void WriteLeg(Transform limbsNode, SpiderLegParts leg, Vector3 segs, Vector2 hipWorld, Vector2 footWorld, Vector2 normalWorld, Vector2 poleWorld)
    {
        Vector2 hip = limbsNode.InverseTransformPoint(hipWorld);
        Vector2 foot = limbsNode.InverseTransformPoint(footWorld);
        Vector2 n = limbsNode.InverseTransformVector(normalWorld);
        n = n.sqrMagnitude > 1e-8f ? n.normalized : Vector2.up;
        Vector2 pole = limbsNode.InverseTransformVector(poleWorld);
        if (pole.sqrMagnitude < 1e-8f) pole = n;
        Vector2 ankle = SpiderIK.AnkleFromFoot(foot, n, hip, segs.z, .32f);
        SpiderIK.SolvePole(hip, ankle, segs.x, segs.y, pole, out var knee, out var ankleEnd);
        float aFemur = SpiderIK.Angle(knee - hip);
        float aTibia = SpiderIK.Angle(ankleEnd - knee);
        Vector2 claw = foot - ankleEnd;
        float aClaw = claw.sqrMagnitude > 1e-8f ? SpiderIK.Angle(claw) : aTibia;
        SetRootLocal(leg.root, hip);
        SetRotation(leg.femur, aFemur);
        SetRotation(leg.tibia, aTibia - aFemur);
        SetRotation(leg.claw, aClaw - aTibia);
    }

    private static void WriteArm(Transform limbsNode, SpiderArmParts arm, Vector2 segs, Vector2 shoulderWorld, Vector2 tipWorld, Vector2 poleWorld)
    {
        Vector2 shoulder = limbsNode.InverseTransformPoint(shoulderWorld);
        Vector2 tip = limbsNode.InverseTransformPoint(tipWorld);
        Vector2 pole = limbsNode.InverseTransformVector(poleWorld);
        if (pole.sqrMagnitude < 1e-8f) pole = Vector2.up;
        SpiderIK.SolvePole(shoulder, tip, Mathf.Max(.05f, segs.x), Mathf.Max(.05f, segs.y), pole, out var elbow, out var wrist);
        float aUpper = SpiderIK.Angle(elbow - shoulder);
        float aFore = SpiderIK.Angle(wrist - elbow);
        SetRootLocal(arm.root, shoulder);
        SetRotation(arm.upper, aUpper);
        SetRotation(arm.fore, aFore - aUpper);
    }

    private static void SetRootLocal(Transform node, Vector2 local)
    {
        if (node == null) return;
        node.localPosition = new Vector3(local.x, local.y, node.localPosition.z);
        node.localRotation = Quaternion.identity;
    }

    private static void SetRotation(Transform node, float degrees)
    {
        if (node != null) node.localRotation = Quaternion.Euler(0f, 0f, degrees);
    }

    private static void SetLocalXY(Transform node, Vector2 xy)
    {
        if (node != null) node.localPosition = new Vector3(xy.x, xy.y, node.localPosition.z);
    }

    // ===== 배열 안전 읽기(생성 도구가 덜 채운 배열에서도 예외 없이) =====
    private static Vector2 Vec(Vector2[] array, int i) => array != null && i >= 0 && i < array.Length ? array[i] : Vector2.zero;
    private static Vector3 Vec3(Vector3[] array, int i) => array != null && i >= 0 && i < array.Length ? array[i] : Vector3.zero;
    private static float Val(float[] array, int i, float fallback) => array != null && i >= 0 && i < array.Length ? array[i] : fallback;

    private static Vector3 LegSegs(SpiderRigLayout l, int i)
    {
        Vector3 s = Vec3(l.legSegs, i);
        bool longLeg = i % 3 == 2;
        if (s.x <= .01f) s.x = longLeg ? 1.62f : 1.32f;
        if (s.y <= .01f) s.y = longLeg ? 1.8f : 1.5f;
        if (s.z <= .01f) s.z = longLeg ? .3f : .28f;
        return s;
    }

    private float ArmReach => .97f * (Mathf.Max(.05f, layout.armSegs.x) + Mathf.Max(.05f, layout.armSegs.y));
}
