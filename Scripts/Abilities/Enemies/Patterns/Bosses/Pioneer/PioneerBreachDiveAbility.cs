using System;
using System.Collections.Generic;
using Unity.Cinemachine;
using UnityEngine;

// 파이오니어 땅속 습격(2페이즈 진입 패턴, 2026-11-29 다시 만듦: 3번 연속·모래·울림·소리).
// 준비: 플레이어 쪽을 보고 드릴을 아래로 꺾은 채 앞으로 밀고 들어가며 차체째 땅속으로 들어간다. 화면이 울린다.
//       절반쯤 들어가면 피격 판정을 끄고 무적이 된다.
// 실행: 아래를 breaches번 되풀이한다.
//       땅속 이동(모터 Collider는 바닥 위 그대로, 모래 물결·울림) → 비스듬히 누운 드릴 끝이 바닥 위로 나오는 예고
//       → 기관차처럼 비스듬히 땅을 뚫고 나와 포물선(자세가 비행 방향을 따르고 몸에서 모래가 쏟아짐) → 내려온 기울기 그대로 다시 파고들며 모래 파도 충격파.
//       마지막 습격 뒤 잠시 있다가 그 자리에서 바로 선 자세로 올라온다.
// 회수: 착지 흔들림을 가라앉힌다.
// 바닥 아래는 굴착 Mask로 자르며, 비행 중에도 Mask를 켜 두어 솟아오르는 순간과 다시 박히는 순간을 같은 바닥선으로 자른다.
// 몸통 공격은 몸 전체가 바닥선 위에 있는 비행 구간에서만, 충격파는 박힐 때마다 한 번(impactDamageInfo)이다.
// 2026-11-30 사용자 요청: 솟구칠 때마다 바위 파편(PioneerSlagShell Prefab)이 사방으로 튀어 포물선을 그리며 날아가고, 닿거나 떨어진 자리 폭발에 피해가 있다.
//   Animation은 굳어 있지 않게: 비행 자세는 감쇠 스프링으로 비행 방향을 따라가 살짝 지나쳤다 돌아오고, 드릴이 먼저 꺾여 방향을 이끌며,
//   파고들 때는 드릴 반동으로 차체가 흔들리고, 뚫고 나오기 직전 드릴이 떤다. 차체 출렁임·공중 하부 처짐은 PioneerRig 서스펜션이 맡는다.
// 2026-11-30 5차 사용자 요청(영상 50~64초·92~103초 다시 보기):
//   - 달리는 기관차라 솟아오를 때도 정면 기준 30도 안이다. 솟구치는 길의 각도를 launchAngle로 정하고 차체·드릴 기울기를 maxPitch 안으로 묶는다.
//     그림은 리그의 BurrowDepth(아래)·BurrowBack(뒤)으로 그 기울기의 길 위 땅속에 놓였다가 길을 따라 비스듬히 나온다(예전처럼 숨은 깊이를 수직으로 풀지 않는다).
//   - 솟구칠 자리는 Player 위치가 아니라 포물선 꼭대기가 Player 위가 되는 자리다: 꼭대기까지 가로 거리 = 2 × 꼭대기 높이 ÷ tan(각도).
//     방이 좁아 그 거리가 안 되면 각도는 그대로 두고 꼭대기를 낮춘다. 날아오르는 순간 Player 위치로 한 번 더 맞춘다(유도는 하지 않는다).
//   - 준비·실행 때 땅에 닿은 표면만큼 모래가 솟는다: PioneerSandContact가 몸이 바닥선을 지나는 길이를 재 1칸마다 모래를 뿜는다.
// 2026-12-06 사용자 요청(11차): "최소 도약 높이처럼 최소 이동거리도 있어야 한다 — 차체가 지나치게 솟구치지 않게".
//   솟구칠 길은 아래 우선순위로 정한다. 앞의 규칙을 지키는 안에서만 뒤의 규칙을 맞추고, 방이 좁으면 ④ → ③ → ② 순서로 양보한다(①은 양보하지 않는다).
//   ① 차체(서스펜션 흔들림 포함)·드릴 축이 정면 기준 maxBodyAngle(45도) 미만 — 길 각도 상한 = min(maxLaunchAngle, maxBodyAngle − 여유 3.5도).
//   ② 최소 도약 높이 — 꼭대기(발밑 기준) ≥ Player 키 + minApexAbovePlayer(천장이 더 낮으면 천장 아래).
//   ③ 최소 이동거리 — 솟구친 자리에서 다시 박히는 자리까지 가로 거리 ≥ minLeapDistance.
//   ④ 가능한 한 포물선 꼭대기(최고 고도)에 Player가 오게 — 꼭대기 x = Player x, 몸 중심 높이 = Player 몸 중심 높이.
//   옛 계획은 날아오르는 순간 Player가 가까우면 가로 거리를 1.6칸까지 줄여 최대 68도로 솟구쳤다.
public sealed class PioneerBreachDiveAbility : AiAbility
{
    public enum Phase { None, Digging, Travel, Warning, Emerging, Airborne, Diving, Resurfacing, Done }

    // 서스펜션 기울기(착지 급감속 때 최대 약 2.9도)·반동이 더해져도 정면 기준 maxPitch·maxBodyAngle을 넘지 않게 패턴 목표 각도를 이만큼 덜 쓴다.
    private const float PitchMargin = 3.5f;
    // 예고·뚫고 나옴 그림이 놓이는 비스듬한 길의 최소 각도(도). 아주 낮은 포물선이어도 땅을 비스듬히 뚫고 나오는 모양을 지킨다.
    private const float MinPathAngle = 12f;

    [SerializeField] private PioneerRig rig;
    [SerializeField] private PioneerSandContact sand;

    private PioneerBreachDiveDataSO settings;
    private Transform player;
    private Phase phase;
    private float phaseStart;
    private float groundY;
    private float nextFeedbackTime;
    private bool hidden;
    private IDisposable invulnerability;
    private bool wallSubscribed, landedSubscribed;
    private bool blocked;
    private bool leftGround;
    private float groundLostTime;
    // 준비 단계에서 회전대 회전에 쓴 시간(땅파기 시간표를 그만큼 미룬다)
    private bool windupTurning;
    private float windupShift;
    private bool digStarted;
    private int flightDir = 1;
    private float bodyHalfWidth = 4f;
    // 솟구칠 자리 계획(땅속 이동 목표) 및 조절된 발사 각도·목표 꼭대기·꼭대기까지 가로 거리
    private bool hasPlan;
    private float planLaunchX;
    private float planAngle;
    private float planApex;
    private float planHalf;
    // 예고·뚫고 나옴: 그림이 놓인 비스듬한 길의 각도(도)와 그 길을 따라 땅속에 남은 거리(칸)
    private float pathAngle;
    private float activeBodyPitchLimit;
    private float emergeStart, emergePeek, emergeRemain, emergeSpeed;
    // 다시 박힘: 내려온 기울기 그대로 몸 방향으로 미끄러져 들어간다
    private float divePitch, diveSpeed, diveDistance, diveNeed;
    private bool apexRecorded;
    private int sprayIndex;
    private readonly Collider2D[] impactHits = new Collider2D[8];
    private readonly HashSet<PlayerHealth> struck = new();
    private readonly List<Vector3> apexLog = new();
    private LayerMask playerLayer;
    private SoundHandle loopHandle;
    private float loopVolume;
    private float loopFadeStart = -1f;
    private CinemachineImpulseManager.ImpulseEvent rumble;
    private float rumbleLevel;
    private float pitchVelocity;
    private Vector2 breachPoint;

    public Phase CurrentPhase => phase;
    public int DebrisFired { get; private set; }
    // 검증용(13차): 이번 습격 동안 쏜 크레인 높이 파편 계획(파고들 때마다 더한다)
    private readonly List<PioneerCraneVolley.Shot> craneShots = new();
    public IReadOnlyList<PioneerCraneVolley.Shot> CraneShots => craneShots;
    // 검증용: 비행 중 가장 크게 앞질러 꺾인 드릴 각도(도)와 스프링 자세가 비행 방향과 벌어진 최대 각도(도 — 굳은 회전이면 0에 가깝다)
    public float PeakDrillLead { get; private set; }
    public float PeakPitchLag { get; private set; }
    // 검증용(5차): 파고들기·예고·뚫고 나옴·비행·다시 박힘 동안 차체(서스펜션 포함)와 드릴 축의 정면 기준 최대 각도(도)
    public float PeakBodyAngle { get; private set; }
    public float PeakDrillAxisAngle { get; private set; }
    // 검증용(5차): 습격마다 (꼭대기 루트 x, 꼭대기 발밑 높이, 날아오를 때 맞춘 Player x)
    public Vector3[] ApexLog => apexLog.ToArray();
    public float LastLaunchAngle { get; private set; }
    public float LastPlannedApex { get; private set; }
    // 검증용(11차): 마지막 솟구침의 계획 가로 이동거리(솟구친 자리 → 다시 박힐 자리, 칸)와 습격마다 실제 가로 이동거리
    public float LastLeapDistance { get; private set; }
    public float[] LeapLog => leapLog.ToArray();
    // 검증용(11차): 길 각도 상한(① 차체 각도 규칙에서 나온 값, 도)
    public float MaxPathAngle => settings != null ? Mathf.Clamp(Mathf.Min(settings.maxLaunchAngle, settings.maxBodyAngle - PitchMargin), 5f, 80f) : 41.5f;
    public bool IsHidden => hidden;
    public float GroundY => groundY;
    public Vector2 LaunchVelocity { get; private set; }
    public bool ImpactDealt { get; private set; }
    public Vector2 ImpactPoint { get; private set; }
    public int StruckCount => struck.Count;
    public int BreachCount { get; private set; }
    public int ImpactCount { get; private set; }
    public bool RumbleActive => rumble != null;
    public PioneerSandContact Sand => sand;

    // 솟아올라 몸 전체가 바닥선 위로 나온 뒤부터 다시 닿을 때까지가 실제 몸통 공격 구간이다.
    public override bool IsBodyAttackActive => State == AbilityState.Execute && phase == Phase.Airborne
        && rig != null && rig.LowestVisualWorldY() > groundY + .02f;

    // ① 차체 각도 상한(서스펜션 여유를 뺀 값). 평소 기울기(maxPitch)와 이번 길 각도 중 큰 쪽을 쓰되 이 값을 넘지 않는다.
    private float BodyAngleCap => Mathf.Max(5f, settings.maxBodyAngle - PitchMargin);
    private float MaxBodyPitch => Mathf.Clamp(settings.maxPitch - PitchMargin, 5f, BodyAngleCap);
    private float CurrentBodyPitchLimit => Mathf.Min(BodyAngleCap, Mathf.Max(MaxBodyPitch, activeBodyPitchLimit));
    private float BasePathAngle => Mathf.Clamp(settings.launchAngle, 5f, MaxPathAngle);
    // ③ 최소 이동거리의 절반(꼭대기까지 가로 거리 하한)
    private float MinHalfLeap => Mathf.Max(.5f, settings.minLeapDistance * .5f);
    private readonly List<float> leapLog = new();
    private float launchRootX;

    // 꼭대기 높이 apex(발밑 기준)로 angle(도) 길을 그릴 때 꼭대기까지 가로 거리: tan(각도) = 2 × 높이 ÷ 거리
    private static float HalfFor(float apex, float angle) => 2f * apex / Mathf.Max(.05f, Mathf.Tan(angle * Mathf.Deg2Rad));

    private void Awake()
    {
        settings = (PioneerBreachDiveDataSO)data;
        if (rig == null) rig = GetComponent<PioneerRig>();
        if (sand == null) sand = GetComponentInChildren<PioneerSandContact>(true);
        playerLayer = LayerMask.GetMask("Player");
        var box = GetComponent<BoxCollider2D>();
        if (box != null) bodyHalfWidth = box.size.x * .5f * Mathf.Abs(transform.lossyScale.x);
    }

    private void OnDisable() => Cleanup();

    // ===================== 준비: 파고들기
    protected override void OnWindupStart()
    {
        var target = GameManager.Instance != null ? GameManager.Instance.Player : null;
        player = target != null ? target.transform : null;
        if (rig == null || !controller.IsGrounded)
        {
            StopAbility();
            return;
        }
        controller.IgnoreExternalForces = true;
        groundY = rig.FeetWorldY;
        rig.ResetMechanism();
        phase = Phase.Digging;
        blocked = false;
        groundLostTime = 0f;
        ImpactDealt = false;
        BreachCount = ImpactCount = 0;
        DebrisFired = 0;
        craneShots.Clear();
        PeakDrillLead = PeakPitchLag = PeakBodyAngle = PeakDrillAxisAngle = 0f;
        LastLeapDistance = 0f;
        apexLog.Clear();
        leapLog.Clear();
        struck.Clear();
        windupShift = 0f;
        digStarted = false;
        sprayIndex = 0;
        hasPlan = false;
        planAngle = settings.launchAngle;
        planApex = settings.apexHeight;
        activeBodyPitchLimit = MaxBodyPitch;
        if (sand != null) sand.ResetStats();
        // 플레이어가 뒤에 있으면 회전대로 먼저 돌아선 뒤 판다(도는 동안 준비 시간표를 미룬다).
        windupTurning = player != null && rig.TurnToward(player.position.x);
        if (!windupTurning) BeginDig();
    }

    private void BeginDig()
    {
        rig.Pivot = PioneerRig.PosePivot.FrontWheel;
        rig.DrillSpinTarget = settings.digSpin;
        rig.SmokeBoost = .8f;
        rig.BeginBurrowMask(groundY);
        phaseStart = Time.time;
        blocked = false;
        SetWallSubscription(true);
        if (sand != null) sand.Begin(groundY, settings.sandDig);
    }

    protected override bool CanFinishWindup(float elapsed) => !windupTurning && elapsed >= data.windupTime + windupShift;

    protected override void OnWindup(float t)
    {
        if (windupTurning)
        {
            controller.Velocity.x = Mathf.MoveTowards(controller.Velocity.x, 0f, settings.travelAcceleration * Time.deltaTime);
            if (rig.IsTurning) return;
            windupTurning = false;
            windupShift = t;
            BeginDig();
        }
        t -= windupShift;
        float swing = Smooth(t / settings.swingTime);
        float span = Mathf.Max(.01f, data.windupTime - settings.sinkDelay);
        float sink = Mathf.Clamp01((t - settings.sinkDelay) / span);
        float depth = settings.hiddenDepth * sink * sink;
        rig.BurrowDepth = depth;
        rig.Extension = .6f * sink;
        rig.WheelSpinOverride = 2.4f * Mathf.Clamp01(t / settings.sinkDelay);
        // 기관차가 땅으로 처박히듯 앞으로 밀고 들어간다: 파고들기 시작하면 빨라졌다가 다 숨을 즈음 멈춘다(벽·발판 끝에서는 멈춘다).
        int facing = controller.Facing >= 0 ? 1 : -1;
        float drive = t >= settings.sinkDelay && !blocked ? settings.digForwardSpeed * Mathf.Sin(Mathf.PI * sink) : 0f;
        if (drive > 0f && controller.IsGrounded && controller.Motor != null && !controller.Motor.HasFloorAhead(facing, .05f, .5f)) drive = 0f;
        controller.Velocity.x = facing * drive;
        // 앞을 숙이며 파고든다. 드릴이 흙을 씹는 반동으로 차체가 느리게 흔들리고(digWobble) 빠르게 떤다. 차체·드릴 축 모두 정면 기준 maxPitch 안이다.
        float digging = t >= settings.sinkDelay ? 1f - .5f * sink : 0f;
        float wobble = settings.digWobbleDegrees * digging * Mathf.Sin((t - settings.sinkDelay) * Mathf.PI * 2f * settings.digWobbleFrequency);
        float pitch = settings.sinkPitch * Mathf.Clamp01(sink * 2f) + wobble + .8f * Mathf.Sin(t * 66f) * digging;
        float drill = settings.drillDownAngle * swing;
        ClampPose(ref pitch, ref drill);
        rig.Pitch = pitch;
        rig.DrillAngle = drill;
        rig.SmokeBoost = .8f + .2f * Mathf.Sin(t * 9f);
        if (!hidden && depth >= settings.hiddenDepth * settings.hideRatio) SetHidden(true);
        if (t >= settings.sinkDelay && !digStarted)
        {
            digStarted = true;
            PlayAt(settings.digFeedback, new Vector2(rig.HingeWorld.x, groundY));
        }
        if (t >= settings.swingTime) UpdateRumble(settings.digRumble * Mathf.Lerp(.6f, 1f, sink));
        FeedSand(settings.sandDig);
        TrackAngles();
    }

    // ===================== 실행
    protected override void OnExecuteStart()
    {
        SetHidden(true);
        controller.Velocity.x = 0f;
        rig.BurrowDepth = settings.hiddenDepth;
        rig.BurrowBack = 0f;
        rig.Pitch = 0f;
        rig.DrillAngle = 0f;
        rig.Extension = 0f;
        rig.WheelSpinOverride = float.NaN;
        rig.SmokeBoost = 0f;
        rig.DrillSpinTarget = settings.digSpin;
        BeginTravel();
    }

    private void BeginTravel()
    {
        SetWallSubscription(true);
        StartLoop();
        blocked = false;
        hasPlan = false;
        phase = Phase.Travel;
        phaseStart = Time.time;
        nextFeedbackTime = Time.time + (BreachCount > 0 ? settings.betweenBreachPause : 0f);
        // 몸 전체가 땅속이라 닿은 길이가 없다(모래는 다음 예고에서 다시 켠다).
        if (sand != null) sand.End();
    }

    protected override void OnExecute(float t)
    {
        UpdateLoop();
        switch (phase)
        {
            case Phase.Travel: UpdateTravel(); break;
            case Phase.Warning: UpdateWarning(); break;
            case Phase.Emerging: UpdateEmerging(); break;
            case Phase.Airborne: UpdateAirborne(); break;
            case Phase.Diving: UpdateDiving(); break;
            case Phase.Resurfacing: UpdateResurfacing(); break;
        }
    }

    // ===================== 땅속 이동: 포물선 꼭대기가 Player 위에 오는 자리까지
    private void UpdateTravel()
    {
        if (!TrackGround()) return;
        float since = Time.time - phaseStart;
        // 두 번째 습격부터는 잠깐 숨을 고른 뒤 움직인다.
        if (BreachCount > 0 && since < settings.betweenBreachPause)
        {
            controller.Velocity.x = 0f;
            UpdateRumble(settings.travelRumble * PlayerGain());
            return;
        }
        UpdatePlan();
        float deltaX = planLaunchX - transform.position.x;
        int moveDir = deltaX >= 0f ? 1 : -1;
        bool arrived = Mathf.Abs(deltaX) <= settings.arriveDistance;
        bool ledge = controller.IsGrounded && controller.Motor != null && !controller.Motor.HasFloorAhead(moveDir, .05f, .5f);
        bool timedOut = since >= settings.maxTravelTime + (BreachCount > 0 ? settings.betweenBreachPause : 0f);
        if (arrived || timedOut || blocked || ledge)
        {
            BeginWarning();
            return;
        }
        if (controller.Facing != moveDir) controller.FacingUpdate(moveDir);
        float speed = Mathf.Min(settings.travelSpeed, Mathf.Abs(deltaX) * 8f);
        controller.Velocity.x = Mathf.MoveTowards(controller.Velocity.x, moveDir * speed, settings.travelAcceleration * Time.deltaTime);
        UpdateRumble(settings.travelRumble * PlayerGain());
        if (Time.time >= nextFeedbackTime)
        {
            nextFeedbackTime = Time.time + settings.trailInterval;
            // 드릴이 지나가는 앞쪽 땅이 들썩인다.
            PlayAt(settings.trailFeedback, new Vector2(transform.position.x + moveDir * 2.2f, groundY));
        }
    }

    // 바닥 위에 있으면 바닥선을 갱신한다. 땅속에서 발밑이 0.12초 넘게 사라지면(지형 변경) 예고 없이 드러나 떨어진다.
    private bool TrackGround()
    {
        if (!controller.IsGrounded)
        {
            groundLostTime += Time.deltaTime;
            if (groundLostTime >= .12f) { Surface(); return false; }
            return true;
        }
        groundLostTime = 0f;
        groundY = rig.FeetWorldY;
        rig.HoldMaskAt(groundY);
        return true;
    }

    // 모터 상자 루트가 설 수 있는 가로 범위(양쪽 벽 안). 벽은 모터 질의(RaycastEnvironment)로 잰다.
    // 바닥 위 +5.5칸으로 쏴서 바닥 가까이의 낮은 지형에 걸리지 않고 120칸 결투장 양쪽 벽을 찾는다.
    private void MeasureRoom(out float minRoot, out float maxRoot)
    {
        float x = transform.position.x;
        minRoot = x - 160f;
        maxRoot = x + 160f;
        var motor = controller.Motor;
        if (motor == null) return;
        var origin = new Vector2(x, rig.FeetWorldY + 5.5f);
        var left = motor.RaycastEnvironment(origin, Vector2.left, 160f);
        var right = motor.RaycastEnvironment(origin, Vector2.right, 160f);
        if (left.collider != null) minRoot = left.point.x + bodyHalfWidth + .3f;
        if (right.collider != null) maxRoot = right.point.x - bodyHalfWidth - .3f;
        if (minRoot > maxRoot) minRoot = maxRoot = x;
    }

    private void ResolvePlayerMetrics(out float px, out float playerCenterAboveFloor, out float playerHeight)
    {
        float x = transform.position.x;
        px = player != null ? player.position.x : x + controller.Facing * 10f;
        playerHeight = 1.5f;
        playerCenterAboveFloor = 0.75f;
        if (player == null) return;
        var col = player.GetComponent<Collider2D>();
        if (col != null && col.enabled)
        {
            Bounds b = col.bounds;
            if (b.size.y > 0.2f) playerHeight = b.size.y;
            playerCenterAboveFloor = Mathf.Max(0f, b.center.y - groundY);
        }
        else
        {
            playerCenterAboveFloor = Mathf.Max(0f, player.position.y - groundY);
        }
    }

    // 꼭대기 높이(발밑 기준) 범위와 목표: 최소 = Player 키 + 여유(②, 천장이 더 낮으면 천장 아래), 최대 = 천장 아래,
    // 목표 = 몸 중심이 Player 몸 중심 높이에 오는 높이(④). Player가 바닥에 있으면 목표는 최소 높이가 된다.
    private void ComputeApexRange(float px, float playerCenterAboveFloor, float playerHeight, out float minApex, out float maxApex, out float targetApex)
    {
        maxApex = 14f;
        if (controller.Motor != null)
        {
            var ceiling = controller.Motor.RaycastEnvironment(new Vector2(px, groundY + 0.5f), Vector2.up, 30f);
            if (ceiling.collider != null)
                maxApex = Mathf.Max(1.2f, ceiling.point.y - groundY - 3.75f);
        }
        minApex = Mathf.Min(maxApex, playerHeight + Mathf.Max(0f, settings.minApexAbovePlayer));
        float bodyCenterFromFeet = rig != null ? Mathf.Max(0.5f, -rig.FeetY) : 1.725f;
        targetApex = Mathf.Clamp(playerCenterAboveFloor - bodyCenterFromFeet, minApex, maxApex);
    }

    // 꼭대기 높이 apex에서 ①(각도 상한)·③(최소 이동거리)를 지키는 가장 짧은 반 거리와, 기본 각도(launchAngle)로 그리는 자연스러운 반 거리.
    // 가로 속도 상한(maxHorizontalSpeed)은 자연스러운 거리만 줄인다(가장 짧은 반 거리 아래로는 줄이지 않는다).
    private void LeapHalves(float apex, float g, out float need, out float prefer)
    {
        need = Mathf.Max(MinHalfLeap, HalfFor(apex, MaxPathAngle));
        prefer = Mathf.Max(need, HalfFor(apex, BasePathAngle));
        if (settings.maxHorizontalSpeed > 0f)
            prefer = Mathf.Max(need, Mathf.Min(prefer, settings.maxHorizontalSpeed * Mathf.Sqrt(2f * g * apex) / g));
    }

    // 솟구칠 자리·각도 계획: 우선순위(① 각도 → ② 최소 높이 → ③ 최소 이동거리 → ④ 꼭대기 Player)대로 양쪽 방향을 풀어 Player와 덜 어긋나는 쪽을 고른다.
    private void UpdatePlan()
    {
        float x = transform.position.x;
        ResolvePlayerMetrics(out float px, out float playerCenterAboveFloor, out float playerHeight);
        MeasureRoom(out float minRoot, out float maxRoot);
        ComputeApexRange(px, playerCenterAboveFloor, playerHeight, out float minApex, out float maxApex, out float targetApex);
        float errorRight = SolveLeap(1, px, minApex, targetApex, minRoot, maxRoot, out float apexRight, out float halfRight, out float topRight);
        float errorLeft = SolveLeap(-1, px, minApex, targetApex, minRoot, maxRoot, out float apexLeft, out float halfLeft, out float topLeft);
        float launchRight = topRight - halfRight, launchLeft = topLeft + halfLeft;
        int best;
        if (Mathf.Abs(errorRight - errorLeft) > .75f) best = errorRight < errorLeft ? 1 : -1;
        else best = Mathf.Abs(launchRight - x) <= Mathf.Abs(launchLeft - x) ? 1 : -1;
        // 방향이 자꾸 뒤바뀌지 않게, 지난 계획 방향이 거의 같은 결과면 그대로 둔다.
        if (hasPlan && best != flightDir)
        {
            float keep = flightDir > 0 ? errorRight : errorLeft, change = best > 0 ? errorRight : errorLeft;
            if (keep <= change + 1.5f) best = flightDir;
        }
        flightDir = best;
        planLaunchX = Mathf.Clamp(best > 0 ? launchRight : launchLeft, minRoot, maxRoot);
        planApex = best > 0 ? apexRight : apexLeft;
        planHalf = best > 0 ? halfRight : halfLeft;
        planAngle = Mathf.Atan2(2f * planApex, Mathf.Max(.05f, planHalf)) * Mathf.Rad2Deg;
        hasPlan = true;
    }

    // 한 방향(dir)으로 솟구칠 때의 계획: 꼭대기 높이(apex)·꼭대기까지 반 거리(half)·꼭대기 x(top)를 정하고 Player와 어긋난 정도(칸)를 돌려준다.
    // 솟구칠 자리(top − dir·half)는 방 안, 다시 박힐 자리(top + dir·half)는 landingRoom 여유 안이다.
    // 꼭대기를 Player 위에 둘 수 없으면 높이를 최소 높이까지 낮춰 보고(④ 양보), 그래도 안 되면 꼭대기를 Player에서 비켜 둔다.
    // 방 폭이 최소 이동거리보다 좁으면 ③을, 각도 상한으로도 들어가지 않으면 ②를 양보한다(벌점을 더해 다른 방향이 낫다면 그쪽을 고른다).
    private float SolveLeap(int dir, float px, float minApex, float targetApex, float minRoot, float maxRoot, out float apex, out float half, out float top)
    {
        float g = Mathf.Max(.01f, -controller.Gravity);
        float left = dir > 0 ? minRoot : minRoot + settings.landingRoom;
        float right = dir > 0 ? maxRoot - settings.landingRoom : maxRoot;
        float width = Mathf.Max(0f, right - left);
        float sym = Mathf.Min(px - left, right - px);
        float bestError = float.MaxValue;
        apex = targetApex; half = MinHalfLeap; top = px;
        const int Steps = 6;
        for (int i = 0; i <= Steps; i++)
        {
            float h = Mathf.Lerp(targetApex, minApex, i / (float)Steps);
            LeapHalves(h, g, out float need, out float prefer);
            float candidateHalf, candidateTop;
            if (sym >= need) { candidateHalf = Mathf.Min(prefer, sym); candidateTop = px; }
            else if (width >= 2f * need) { candidateHalf = need; candidateTop = Mathf.Clamp(px, left + need, right - need); }
            else continue;
            float error = Mathf.Sqrt((candidateTop - px) * (candidateTop - px) + (h - targetApex) * (h - targetApex));
            if (error < bestError) { bestError = error; apex = h; half = candidateHalf; top = candidateTop; }
            if (error < .01f) break;
        }
        if (bestError < float.MaxValue) return bestError;
        // ③ 양보: 방이 최소 이동거리보다 좁다 — 각도 상한만 지키는 가장 짧은 거리로 최소 높이에서 솟는다.
        float tanMax = Mathf.Tan(MaxPathAngle * Mathf.Deg2Rad);
        apex = minApex;
        half = HalfFor(apex, MaxPathAngle);
        // ② 양보: 그것도 들어가지 않으면 방 폭에 맞춰 꼭대기를 낮춘다(각도 상한은 지킨다).
        if (2f * half > width) { half = Mathf.Max(.25f, width * .5f); apex = Mathf.Max(.3f, half * tanMax * .5f); }
        top = Mathf.Clamp(px, left + half, Mathf.Max(left + half, right - half));
        return 60f + Mathf.Abs(top - px) + Mathf.Abs(apex - targetApex);
    }

    // ===================== 예고: 비스듬히 누운 드릴 끝만 바닥 위로 내밀고, 바닥이 부풀며 모래가 뿜어진다
    private void BeginWarning()
    {
        controller.Velocity.x = 0f;
        SetWallSubscription(false);
        if (!hasPlan) UpdatePlan();
        phase = Phase.Warning;
        phaseStart = Time.time;
        // 지금 자리에서 Player가 계획 반대쪽으로 넘어갔으면 그쪽으로 솟는다.
        if (player != null)
        {
            float side = player.position.x - transform.position.x;
            if (side * flightDir < 0f && Mathf.Abs(side) > 1f) flightDir = side > 0f ? 1 : -1;
        }
        controller.FacingUpdate(flightDir);
        // ① 길 각도는 차체 각도 상한(MaxPathAngle) 안이다.
        pathAngle = Mathf.Clamp(planAngle, MinPathAngle, MaxPathAngle);
        activeBodyPitchLimit = Mathf.Max(MaxBodyPitch, pathAngle);
        rig.GroundSnap = false;
        rig.Pivot = PioneerRig.PosePivot.Center;
        rig.Pitch = Mathf.Min(pathAngle, CurrentBodyPitchLimit);
        rig.DrillAngle = 0f;
        // 이 자세의 드릴 끝 높이를 재고, 그림을 길(정면 기준 pathAngle) 방향 뒤·아래로 s만큼 옮겨 드릴 끝이 바닥 바로 아래(숨김)·위(peekHeight)에 오게 한다.
        rig.BurrowDepth = 0f;
        rig.BurrowBack = 0f;
        rig.ApplyPose();
        float sin = Mathf.Max(.05f, Mathf.Sin(pathAngle * Mathf.Deg2Rad));
        float tipAbove = rig.DrillTipWorld.y - groundY;
        emergePeek = Mathf.Max(0f, (tipAbove - settings.peekHeight) / sin);
        emergeStart = Mathf.Max(emergePeek, (tipAbove + .1f) / sin) + .4f;
        SetPathOffset(emergePeek);
        rig.ApplyPose();
        float peekTipX = rig.DrillTipWorld.x;
        SetPathOffset(emergeStart);
        rig.ApplyPose();
        rig.DrillSpinTarget = settings.digSpin * .8f;
        nextFeedbackTime = Time.time;
        sprayIndex = 0;
        if (sand != null) sand.Begin(groundY, settings.sandWarning);
        PlayAt(settings.warningFeedback, new Vector2(peekTipX, groundY));
    }

    // 그림을 비스듬한 길을 따라 뒤·아래로 distance(칸)만큼 옮긴다(모터 Collider는 그대로).
    private void SetPathOffset(float distance)
    {
        float a = pathAngle * Mathf.Deg2Rad;
        rig.BurrowDepth = distance * Mathf.Sin(a);
        rig.BurrowBack = distance * Mathf.Cos(a);
    }

    private void UpdateWarning()
    {
        controller.Velocity.x = 0f;
        if (!TrackGround()) return;
        float t = Time.time - phaseStart;
        float rise = Mathf.Clamp01(t / (settings.warningTime * .6f));
        rise = 1f - (1f - rise) * (1f - rise);
        SetPathOffset(Mathf.Lerp(emergeStart, emergePeek, rise));
        // 뚫고 나오기 직전 드릴 끝이 바닥 위에서 떨린다(점점 세게).
        float pitch = Mathf.Min(pathAngle, CurrentBodyPitchLimit);
        float drill = settings.warningDrillShake * Mathf.Clamp01(t / settings.warningTime) * Mathf.Sin(t * 113f);
        ClampPose(ref pitch, ref drill);
        rig.Pitch = pitch;
        rig.DrillAngle = drill;
        rig.ApplyPose();
        UpdateRumble(settings.warningRumble * Mathf.Lerp(.5f, 1f, t / settings.warningTime) * PlayerGain());
        if (Time.time >= nextFeedbackTime)
        {
            nextFeedbackTime = Time.time + settings.warningSprayInterval;
            // 드릴 끝이 나오는 자리와 그 앞뒤가 들썩이며 모래가 뿜어진다.
            float x = rig.DrillTipWorld.x + flightDir * (sprayIndex % 3 - 1) * .9f;
            sprayIndex++;
            PlayAt(settings.warningSprayFeedback, new Vector2(x, groundY));
        }
        FeedSand(settings.sandWarning);
        TrackAngles();
        if (t >= settings.warningTime) Breach();
    }

    // ===================== 뚫고 나옴: 그림이 비스듬한 길을 따라 땅을 뚫고 나온다(모터는 기다린다) → 길 끝에서 포물선으로 이어진다
    private void Breach()
    {
        if (loopHandle != null && loopFadeStart < 0f) loopFadeStart = Time.time;
        StopRumble();
        SetHidden(false);
        BreachCount++;
        PlanFlight(out var velocity);
        phase = Phase.Emerging;
        phaseStart = Time.time;
        emergeRemain = emergePeek;
        emergeSpeed = Mathf.Max(6f, velocity.magnitude * settings.emergeSpeedScale);
        rig.DrillSpinTarget = settings.airSpin;
        rig.WheelSpinOverride = settings.airWheelSpin;
        rig.Thrust = 1f;
        rig.SmokeBoost = 1f;
        rig.ApplyPose();
        // 드릴 끝이 뚫고 나온 자리: 흙덩이 분출(드릴 끝) + 소리·진동 (9차: 스크랩 파편은 땅에 들어갈 때 비산)
        breachPoint = new Vector2(rig.DrillTipWorld.x, groundY);
        PlayAt(settings.breachBurstFeedback, breachPoint);
        PlayAt(settings.breachFeedback, breachPoint);
        // 2026-12-01: 모래 폭발 소리와 따로 묵직한 분쇄음을 겹친다(분쇄기 소리).
        PlayAt(settings.breachGrindFeedback, breachPoint);
        ShatterOverlappingScraps();
        FeedSand(settings.sandEmerge);
    }

    private void UpdateEmerging()
    {
        controller.Velocity.x = 0f;
        emergeRemain = Mathf.MoveTowards(emergeRemain, 0f, emergeSpeed * Time.deltaTime);
        SetPathOffset(emergeRemain);
        // 드릴이 조금 들려 앞장서 나온다(조절된 발사 각도 안).
        float pitch = Mathf.Min(pathAngle, CurrentBodyPitchLimit);
        float drill = Mathf.Lerp(rig.DrillAngle, 4f, 1f - Mathf.Exp(-10f * Time.deltaTime));
        ClampPose(ref pitch, ref drill);
        rig.Pitch = pitch;
        rig.DrillAngle = drill;
        rig.HoldMaskAt(groundY);
        rig.ApplyPose();
        FeedSand(settings.sandEmerge);
        TrackAngles();
        if (emergeRemain <= 0f) BeginFlight();
    }

    // 지금 자리(솟구치는 자리)에서 우선순위대로 발사 속도를 정한다(유도는 하지 않는다).
    // ① 길 각도 ≤ MaxPathAngle → ② 꼭대기 ≥ 최소 높이 → ③ 가로 이동 ≥ minLeapDistance → ④ 꼭대기가 Player(x, 높이)에 가깝게.
    // Player가 너무 가까우면 꼭대기를 Player 너머로 보내고(③을 지킨다), 앞쪽이 좁으면 ④ → ③ → ② 순서로 양보한다(①은 양보하지 않는다).
    private void PlanFlight(out Vector2 velocity)
    {
        float g = Mathf.Max(.01f, -controller.Gravity);
        float x = transform.position.x;
        ResolvePlayerMetrics(out float px, out float playerCenterAboveFloor, out float playerHeight);
        MeasureRoom(out float minRoot, out float maxRoot);
        ComputeApexRange(px, playerCenterAboveFloor, playerHeight, out float minApex, out _, out float targetApex);
        float roomAhead = flightDir > 0 ? maxRoot - settings.landingRoom - x : x - (minRoot + settings.landingRoom);
        float halfLimit = Mathf.Max(.25f, roomAhead * .5f);
        float want = (px - x) * flightDir;

        float apex = -1f, half = 0f, floor = 0f, bestError = float.MaxValue;
        const int Steps = 6;
        for (int i = 0; i <= Steps; i++)
        {
            float h = Mathf.Lerp(targetApex, minApex, i / (float)Steps);
            LeapHalves(h, g, out float need, out _);
            if (need > halfLimit) continue;
            float candidate = Mathf.Clamp(want, need, halfLimit);
            float dx = candidate - want, dh = h - targetApex;
            float error = Mathf.Sqrt(dx * dx + dh * dh);
            if (error < bestError) { bestError = error; apex = h; half = candidate; floor = need; }
            if (error < .01f) break;
        }
        if (apex < 0f)
        {
            // ③ 양보: 앞쪽이 최소 이동거리보다 좁다 — 각도 상한만 지키는 가장 짧은 거리로 최소 높이에서 솟는다.
            apex = minApex;
            half = HalfFor(apex, MaxPathAngle);
            // ② 양보: 그것도 들어가지 않으면 앞쪽 폭에 맞춰 꼭대기를 낮춘다(각도 상한은 지킨다).
            if (half > halfLimit)
            {
                half = halfLimit;
                apex = Mathf.Max(.3f, half * Mathf.Tan(MaxPathAngle * Mathf.Deg2Rad) * .5f);
            }
            floor = half;
        }
        float vy = Mathf.Sqrt(2f * g * apex);
        // 가로 속도 상한(maxHorizontalSpeed)은 ①·③을 깨지 않는 범위에서만 거리를 줄인다.
        if (settings.maxHorizontalSpeed > 0f)
            half = Mathf.Max(floor, Mathf.Min(half, settings.maxHorizontalSpeed * vy / g));
        float vx = half * g / vy;

        velocity = new Vector2(flightDir * vx, vy);
        LastPlannedApex = apex;
        LastLaunchAngle = Mathf.Atan2(vy, Mathf.Max(.01f, vx)) * Mathf.Rad2Deg;
        LastLeapDistance = 2f * half;
        pathAngle = Mathf.Clamp(LastLaunchAngle, MinPathAngle, MaxPathAngle);
        activeBodyPitchLimit = Mathf.Max(MaxBodyPitch, pathAngle);
        apexTargetX = px;
    }

    private float apexTargetX;

    private void BeginFlight()
    {
        PlanFlight(out var velocity);
        controller.Velocity = velocity;
        LaunchVelocity = velocity;
        launchRootX = transform.position.x;
        phase = Phase.Airborne;
        phaseStart = Time.time;
        leftGround = false;
        apexRecorded = false;
        rig.BurrowDepth = 0f;
        rig.BurrowBack = 0f;
        pitchVelocity = 0f;
        nextFeedbackTime = Time.time;
        SetLandedSubscription(true);
        SetWallSubscription(true);
        rig.ApplyPose();
    }

    // 땅에 박혀 들어가는 자리에서 스크랩 파편을 낮은 각도로 X축 넓게 비산시킨다(벽 안·바닥 위). 날아오는 파편과 떨어진 자리 폭발에 피해가 있다.
    private void FireDebris(Vector2 anchor)
    {
        var prefabs = settings.debrisPrefabs;
        var offsets = settings.debrisTargetOffsets;
        if (prefabs == null || prefabs.Length == 0 || offsets == null || offsets.Length == 0 || WorldEntityPool.Instance == null || controller.Motor == null) return;
        var terrain = LayerMask.GetMask("Platform");
        float baseX = anchor.x;
        float baseY = anchor.y;
        for (int i = 0; i < offsets.Length; i++)
        {
            float x = baseX + flightDir * offsets[i];
            float dir = Mathf.Abs(x - baseX) > .01f ? Mathf.Sign(x - baseX) : flightDir;
            var wall = controller.Motor.RaycastEnvironment(new Vector2(baseX, baseY + .5f), Vector2.right * dir, Mathf.Abs(x - baseX) + .01f);
            if (wall.collider != null)
                x = wall.point.x - dir * Mathf.Max(.5f, settings.debrisExplosionRadius * .5f);
            var floor = controller.Motor.RaycastFloorBelow(new Vector2(x, baseY + 4f), 0f, 12f);
            var landing = new Vector2(x, floor.collider != null ? floor.point.y : baseY);
            // 박힌 자리 둘레(바닥 바로 위)에서 정해진 순서로 나온다(전역 난수를 쓰지 않는다).
            var origin = new Vector2(baseX + dir * (.35f + .3f * (i % 3)), baseY + .35f + .2f * (i % 2));
            float time = settings.debrisFlightTime * (1f + .06f * (i % 3));
            float g = settings.debrisGravity;
            var velocity = new Vector2((landing.x - origin.x) / time, (landing.y - origin.y + .5f * g * time * time) / time);
            var prefab = prefabs[i % prefabs.Length];
            if (prefab == null) continue;
            var shell = WorldEntityPool.Instance.Spawn(prefab, origin, Quaternion.identity);
            if (shell == null) continue;
            shell.Initialize(controller, settings.debrisDamageInfo, 0f, i, terrain);
            shell.Launch(velocity, g, landing, time, settings.debrisExplosionRadius, settings.debrisExplosionFeedback);
            DebrisFired++;
        }
        // 13차: 박힌 자리에서 크레인 높이까지 솟는 파편(첫 발 Player, 다음 발 가장 가까운 크레인 자리).
        DebrisFired += PioneerCraneVolley.Fire(settings.craneVolley, controller, new Vector2(baseX + flightDir * .4f, baseY + .5f), baseY,
            prefabs, offsets.Length, settings.debrisGravity, settings.debrisDamageInfo, settings.debrisExplosionRadius, settings.debrisExplosionFeedback,
            null, craneShots);
    }

    private void ShatterOverlappingScraps()
    {
        if (PioneerFallingScrapPlatform.ActivePiles.Count == 0) return;
        Vector2 center = transform.position;
        Vector2 tip = rig != null ? rig.DrillTipWorld : center;
        float minX = Mathf.Min(center.x - 4.2f, tip.x - 1.2f);
        float maxX = Mathf.Max(center.x + 4.2f, tip.x + 1.2f);
        float minY = Mathf.Min(center.y - 2.0f, tip.y - 1.2f);
        float maxY = Mathf.Max(center.y + 2.2f, tip.y + 1.2f);
        var bounds = new Bounds(new Vector3((minX + maxX) * 0.5f, (minY + maxY) * 0.5f, 0f),
            new Vector3(maxX - minX, maxY - minY, 2f));
        PioneerFallingScrapPlatform.TryShatterInBounds(controller, bounds, controller.Velocity);
    }

    // ===================== 비행: 자세가 속도 방향을 따르고(정면 기준 maxPitch 안), 몸에서 모래가 쏟아지며, 내려갈 때 같은 바닥선으로 다시 자른다
    private void UpdateAirborne()
    {
        float t = Time.time - phaseStart;
        var v = controller.Velocity;
        float dt = Time.deltaTime;
        float limit = CurrentBodyPitchLimit;
        float target = Mathf.Clamp(Mathf.Atan2(v.y, Mathf.Max(.5f, Mathf.Abs(v.x))) * Mathf.Rad2Deg * settings.pitchFollow, -limit, limit);
        // 감쇠 스프링으로 비행 방향을 따라간다(굳은 회전 대신 무게가 실려 살짝 지나쳤다 돌아온다).
        float w = Mathf.PI * 2f * settings.pitchSpringFrequency;
        pitchVelocity += (w * w * (target - rig.Pitch) - 2f * settings.pitchSpringDamping * w * pitchVelocity) * dt;
        float pitch = rig.Pitch + pitchVelocity * dt;
        if (Mathf.Abs(pitch) > limit) { pitch = Mathf.Clamp(pitch, -limit, limit); pitchVelocity = 0f; }
        PeakPitchLag = Mathf.Max(PeakPitchLag, Mathf.Abs(target - pitch));
        // 드릴이 먼저 꺾여 방향을 이끈다: 오를 때는 위, 내려갈 때는 아래를 겨눈다(드릴 축도 정면 기준 maxPitch 안).
        float lead = Mathf.Clamp(v.y / 14f, -1f, 1f) * settings.drillLeadDegrees;
        float drill = Mathf.Lerp(rig.DrillAngle, lead, 1f - Mathf.Exp(-9f * dt));
        ClampPose(ref pitch, ref drill);
        rig.Pitch = pitch;
        rig.DrillAngle = drill;
        PeakDrillLead = Mathf.Max(PeakDrillLead, Mathf.Abs(drill));
        // 오를 때는 노즐을 세게, 꼭대기를 지나면 약하게(내려갈 때는 드릴이 이끈다)
        rig.Thrust = v.y > 0f ? Mathf.Lerp(.55f, 1f, Mathf.Clamp01(v.y / 12f)) : .3f;
        if (!apexRecorded && v.y <= 0f && leftGround)
        {
            apexRecorded = true;
            apexLog.Add(new Vector3(transform.position.x, rig.FeetWorldY - groundY, apexTargetX));
        }
        if (t <= settings.airborneSandTime && Time.time >= nextFeedbackTime)
        {
            nextFeedbackTime = Time.time + settings.airborneSandInterval;
            rig.ApplyPose();
            PlayAt(settings.airborneSandFeedback, new Vector2(transform.position.x, Mathf.Max(groundY, rig.LowestVisualWorldY())));
        }
        // 내려올 때는 몸 아래 바닥을 다시 찾아 그 선으로 자른다(발판 위에 내려앉는 경우).
        if (v.y < 0f && controller.Motor != null)
        {
            var floor = controller.Motor.RaycastFloorBelow(new Vector2(transform.position.x, rig.FeetWorldY), .1f, 8f);
            if (floor.collider != null) groundY = floor.point.y;
        }
        rig.HoldMaskAt(groundY);
        rig.MeasureSideRoom(9f, 0f, -1.2f, 1.2f);
        ShatterOverlappingScraps();
        if (!controller.IsGrounded) leftGround = true;
        else if ((leftGround || t > 4f) && controller.Velocity.y <= 0f) BeginDive();
        rig.ApplyPose();
        // 꼬리가 땅에서 빠져나오는 동안 닿은 길이만큼 모래가 솟는다.
        FeedSand(settings.sandEmerge);
        TrackAngles();
    }

    private void HandleFalled()
    {
        if (State == AbilityState.Execute && phase == Phase.Airborne) leftGround = true;
    }

    private void HandleLanded()
    {
        if (State != AbilityState.Execute || phase != Phase.Airborne || !leftGround) return;
        BeginDive();
    }

    // ===================== 다시 박힘: 내려온 기울기 그대로 몸 방향으로 미끄러져 바닥 아래로 들어가며 모래 파도 충격파를 한 번 낸다
    private void BeginDive()
    {
        if (phase != Phase.Airborne) return;
        SetLandedSubscription(false);
        SetWallSubscription(false);
        if (!apexRecorded)
        {
            apexRecorded = true;
            apexLog.Add(new Vector3(transform.position.x, 0f, apexTargetX));
        }
        leapLog.Add(Mathf.Abs(transform.position.x - launchRootX));
        controller.Velocity = Vector2.zero;
        groundY = rig.FeetWorldY;
        rig.HoldMaskAt(groundY);
        rig.Thrust = 0f;
        rig.WheelSpinOverride = float.NaN;
        phase = Phase.Diving;
        phaseStart = Time.time;
        // 앞이 숙여진 채 닿는다(최소 12도) — 그 기울기 길로 미끄러져 들어간다.
        divePitch = -Mathf.Clamp(Mathf.Abs(Mathf.Min(rig.Pitch, -12f)), 12f, CurrentBodyPitchLimit);
        rig.Pitch = divePitch;
        diveSpeed = LaunchVelocity.magnitude * settings.diveCarry;
        diveDistance = 0f;
        rig.BurrowDepth = 0f;
        rig.BurrowBack = 0f;
        rig.ApplyPose();
        // 다 숨는 데 필요한 깊이: 가장 높은 점(꼬리 위·드릴 끝)이 바닥 아래로 들어갈 만큼
        diveNeed = rig.HighestVisualWorldY() - groundY + .15f;
        SetHidden(true);
        ShatterOverlappingScraps();
        Impact();
        // 9차: 땅에 솟을 때가 아니라 땅으로 파고들어갈 때(Dive 착지 충돌) 스크랩 파편이 튀어나간다.
        FireDebris(new Vector2(rig.DrillTipWorld.x, groundY));
        if (Mathf.Abs(divePitch) < CurrentBodyPitchLimit - 3f) rig.Kick(-2.6f);
        FeedSand(settings.sandDive);
    }

    private void Impact()
    {
        ImpactPoint = new Vector2(transform.position.x, groundY);
        ImpactDealt = true;
        ImpactCount++;
        PlayAt(settings.impactFeedback, ImpactPoint);
        PlayAt(settings.diveGrindFeedback, ImpactPoint);
        float damage = settings.impactDamageInfo.damage;
        if (controller.Motor == null || damage <= 0f || !controller.CanDealContactDamage) return;
        // 바닥을 따라 퍼지는 낮은 띠만 맞힌다(몸 양 끝 밖까지 닿고, 점프로 피할 수 있다). 박힐 때마다 Player마다 한 번이다.
        struck.Clear();
        var center = new Vector2(ImpactPoint.x, groundY + settings.impactHeight * .5f);
        var size = new Vector2(settings.impactRadius * 2f, settings.impactHeight);
        RaycastMotor2D.InvalidateAttackQuerySync();
        int count = controller.Motor.OverlapAttackBox(center, size, 0f, impactHits, playerLayer);
        for (int i = 0; i < count; i++)
        {
            var health = impactHits[i] != null ? impactHits[i].GetComponentInParent<PlayerHealth>() : null;
            if (health != null && struck.Add(health)) controller.RequestTouchDamage(health, damage, false);
        }
    }

    private void UpdateDiving()
    {
        controller.Velocity.x = 0f;
        float t = Time.time - phaseStart;
        float k = Mathf.Clamp01(t / settings.diveTime);
        diveDistance += diveSpeed * Mathf.Lerp(1f, .35f, k) * Time.deltaTime;
        float a = Mathf.Abs(divePitch) * Mathf.Deg2Rad;
        float along = diveDistance * Mathf.Sin(a);
        // 몸 방향(앞 아래)으로 미끄러져 들어가고, 모자란 깊이는 끝으로 갈수록 아래로 채워 다 숨긴다.
        rig.BurrowDepth = along + Mathf.Max(0f, diveNeed - along) * Smooth(k);
        rig.BurrowBack = -diveDistance * Mathf.Cos(a);
        float pitch = divePitch;
        float drill = Mathf.Lerp(rig.DrillAngle, -6f, 1f - Mathf.Exp(-12f * Time.deltaTime));
        ClampPose(ref pitch, ref drill);
        rig.Pitch = pitch;
        rig.DrillAngle = drill;
        rig.HoldMaskAt(groundY);
        rig.ApplyPose();
        FeedSand(settings.sandDive);
        TrackAngles();
        if (t < settings.diveTime) return;
        // 남은 습격이 있으면 땅속에 남아 다음 습격으로 이어 간다.
        if (BreachCount < Mathf.Max(1, settings.breaches))
        {
            rig.GroundSnap = true;
            rig.Pivot = PioneerRig.PosePivot.Center;
            rig.Pitch = 0f;
            rig.DrillAngle = 0f;
            rig.Thrust = 0f;
            rig.WheelSpinOverride = float.NaN;
            rig.ClearSideRoom();
            rig.BurrowDepth = settings.hiddenDepth;
            rig.BurrowBack = 0f;
            BeginTravel();
            return;
        }
        if (t >= settings.diveTime + settings.resurfaceDelay) BeginResurface();
    }

    // ===================== 다시 올라옴: 바로 선 자세로 그 자리에서 올라온다(닿은 길이만큼 모래)
    private void BeginResurface()
    {
        phase = Phase.Resurfacing;
        phaseStart = Time.time;
        rig.Pitch = 0f;
        rig.DrillAngle = 0f;
        rig.Pivot = PioneerRig.PosePivot.Center;
        rig.GroundSnap = true;
        rig.ClearSideRoom();
        rig.BurrowDepth = settings.hiddenDepth;
        rig.BurrowBack = 0f;
        rig.DrillSpinTarget = settings.digSpin * .5f;
        if (player != null) controller.FacingUpdate(player.position.x >= transform.position.x ? 1 : -1);
        nextFeedbackTime = Time.time;
        if (sand != null) sand.Begin(groundY, settings.sandResurface);
        PlayAt(settings.resurfaceFeedback, new Vector2(transform.position.x, groundY));
        PlayAt(settings.breachGrindFeedback, new Vector2(transform.position.x, groundY));
    }

    private void UpdateResurfacing()
    {
        controller.Velocity.x = 0f;
        if (controller.IsGrounded) { groundY = rig.FeetWorldY; rig.HoldMaskAt(groundY); }
        float t = Time.time - phaseStart;
        float k = Mathf.Clamp01(t / settings.resurfaceTime);
        k = 1f - (1f - k) * (1f - k);
        rig.BurrowDepth = settings.hiddenDepth * (1f - k);
        if (hidden && rig.BurrowDepth <= settings.hiddenDepth * settings.hideRatio) SetHidden(false);
        FeedSand(settings.sandResurface);
        if (k >= 1f)
        {
            rig.BurrowDepth = 0f;
            rig.EndBurrowMask();
            if (sand != null) sand.End();
            phase = Phase.Done;
        }
    }

    // 땅속에서 발밑을 잃었을 때: 숨김·Mask를 풀고 바로 선 자세로 떨어진다(보이지 않는 분출을 만들지 않는다).
    private void Surface()
    {
        if (loopHandle != null && loopFadeStart < 0f) loopFadeStart = Time.time;
        StopRumble();
        SetWallSubscription(false);
        rig.EndBurrowMask();
        SetHidden(false);
        rig.BurrowDepth = 0f;
        rig.BurrowBack = 0f;
        rig.Pitch = 0f;
        rig.GroundSnap = true;
        if (sand != null) sand.End();
        controller.Velocity.x = 0f;
        phase = Phase.Done;
    }

    protected override bool CanFinishExecute(float elapsed) => phase == Phase.Done || elapsed >= 9f + 4f * Mathf.Max(0, settings.breaches - 1);

    protected override void OnRecoverStart()
    {
        SetLandedSubscription(false);
        SetWallSubscription(false);
        StopLoop();
        StopRumble();
        rig.EndBurrowMask();
        SetHidden(false);
        rig.BurrowDepth = 0f;
        rig.BurrowBack = 0f;
        rig.Pitch = 0f;
        rig.GroundSnap = true;
        rig.Thrust = 0f;
        rig.WheelSpinOverride = float.NaN;
        rig.DrillSpinTarget = -1f;
        rig.Kick(settings.settleDegrees);
        if (sand != null) sand.End();
        controller.Velocity.x = 0f;
        phase = Phase.None;
    }

    protected override void OnRecover(float t) => controller.Velocity.x = 0f;

    protected override void OnStop()
    {
        bool paused = brain != null && brain.IsPaused;
        Cleanup();
        if (paused) controller.Velocity = Vector2.zero;
    }

    private void Cleanup()
    {
        windupTurning = false;
        if (rig != null && rig.IsTurning) rig.AbortTurn();
        SetLandedSubscription(false);
        SetWallSubscription(false);
        StopLoop();
        StopRumble();
        SetHidden(false);
        if (sand != null) sand.End();
        if (rig != null)
        {
            rig.EndBurrowMask();
            rig.ResetMechanism();
        }
        if (controller != null) controller.IgnoreExternalForces = false;
        phase = Phase.None;
    }

    // 차체 기울기와 드릴 축(차체 + 드릴 경첩)을 정면 기준 maxPitch − 여유 안으로 묶는다(사용자 규칙: 30도 이상 꺾이지 않는다).
    private void ClampPose(ref float pitch, ref float drill)
    {
        float limit = CurrentBodyPitchLimit;
        pitch = Mathf.Clamp(pitch, -limit, limit);
        drill = Mathf.Clamp(pitch + drill, -limit, limit) - pitch;
    }

    private void TrackAngles()
    {
        if (rig == null) return;
        PeakBodyAngle = Mathf.Max(PeakBodyAngle, Mathf.Abs(rig.AppliedPitch + rig.HullSway));
        Vector2 axis = rig.DrillDirectionWorld;
        PeakDrillAxisAngle = Mathf.Max(PeakDrillAxisAngle, Mathf.Abs(Mathf.Atan2(axis.y, Mathf.Abs(axis.x)) * Mathf.Rad2Deg));
    }

    private void FeedSand(float strength)
    {
        if (sand == null) return;
        if (!sand.Active) sand.Begin(groundY, strength);
        sand.GroundY = groundY;
        sand.Strength = strength;
    }

    private void SetHidden(bool value)
    {
        hidden = value;
        if (rig != null) rig.SetHittable(!value);
        if (value)
        {
            var health = controller != null ? controller.Health : null;
            if (invulnerability == null && health != null) invulnerability = health.AcquireInvulnerability(this);
        }
        else
        {
            invulnerability?.Dispose();
            invulnerability = null;
        }
    }

    private void HandleWallHit()
    {
        if (State == AbilityState.Windup && phase == Phase.Digging)
        {
            float push = controller.Velocity.x;
            if (Mathf.Abs(push) > .001f && Mathf.Sign(push) == (controller.Facing >= 0 ? 1 : -1)) { blocked = true; controller.Velocity.x = 0f; }
            return;
        }
        if (State != AbilityState.Execute) return;
        if (phase == Phase.Travel)
        {
            float push = controller.Velocity.x;
            if (Mathf.Abs(push) > .001f) blocked = true;
        }
        else if (phase == Phase.Airborne) controller.Velocity.x = 0f;
    }

    private void SetWallSubscription(bool value)
    {
        if (controller == null || wallSubscribed == value) return;
        if (value) controller.OnWallHit += HandleWallHit;
        else controller.OnWallHit -= HandleWallHit;
        wallSubscribed = value;
    }

    private void SetLandedSubscription(bool value)
    {
        if (controller == null || landedSubscribed == value) return;
        if (value) { controller.OnLanded += HandleLanded; controller.OnFalled += HandleFalled; }
        else { controller.OnLanded -= HandleLanded; controller.OnFalled -= HandleFalled; }
        landedSubscribed = value;
    }

    // 플레이어와 가까울수록 1, 멀어지면 0(12~26칸). 땅속 반복음과 울림에 곱한다(적 효과음은 2D라 거리 감쇠를 직접 곱한다).
    private float PlayerGain()
    {
        if (player == null) return 1f;
        float distance = Vector2.Distance(player.position, transform.position);
        return 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(12f, 26f, distance));
    }

    // 땅속에서 이어지는 화면 떨림. 세기가 눈에 띄게 달라질 때만 다시 건다(ChasingGrinder와 같은 방식).
    private void UpdateRumble(float level)
    {
        if (level < .01f) { StopRumble(); return; }
        if (rumble != null && Mathf.Abs(level - rumbleLevel) < .03f) return;
        StopRumble();
        if (FeedbackPlayer.Instance == null) return;
        rumble = FeedbackPlayer.Instance.BeginHeldShake(level, transform.position);
        rumbleLevel = level;
    }

    private void StopRumble()
    {
        if (rumble == null) return;
        // 계속 이어지는 떨림이라 끝내지 않으면 영원히 남는다. 씬 정리 순서 때문에 FeedbackPlayer가 먼저 사라졌어도 직접 끝낸다.
        if (FeedbackPlayer.Instance != null) FeedbackPlayer.Instance.EndHeldShake(rumble);
        else if (CinemachineImpulseManager.Instance != null) rumble.Cancel(CinemachineImpulseManager.Instance.CurrentTime, false);
        rumble = null;
        rumbleLevel = 0f;
    }

    // 땅속 반복음은 적을 따라가고, 플레이어와 멀어지면 줄인다.
    private void StartLoop()
    {
        StopLoop();
        var sound = settings.tunnelLoop;
        if (sound == null || sound.clip == null || SoundManager.Instance == null) return;
        loopHandle = SoundManager.Instance.PlayLoop(sound, transform.position, transform);
        if (loopHandle == null || !loopHandle.IsValid) { loopHandle = null; return; }
        loopVolume = loopHandle.GetSource().volume;
        loopFadeStart = -1f;
        UpdateLoop();
    }

    private void UpdateLoop()
    {
        if (loopHandle == null) return;
        if (!loopHandle.IsValid) { loopHandle = null; return; }
        float gain = PlayerGain();
        if (loopFadeStart >= 0f)
        {
            float fade = settings.tunnelLoopFade > 0f ? 1f - (Time.time - loopFadeStart) / settings.tunnelLoopFade : 0f;
            if (fade <= 0f) { StopLoop(); return; }
            gain *= fade;
        }
        loopHandle.GetSource().volume = loopVolume * gain;
    }

    private void StopLoop()
    {
        if (loopHandle != null && loopHandle.IsValid) loopHandle.Stop();
        loopHandle = null;
        loopFadeStart = -1f;
    }

    private static float Smooth(float k)
    {
        k = Mathf.Clamp01(k);
        return k * k * (3f - 2f * k);
    }

    private void PlayAt(FeedbackDataSO feedback, Vector2 position)
    {
        if (feedback == null || feedbackPlayer == null) return;
        var rotation = controller.Facing >= 0 ? Quaternion.identity : Quaternion.Euler(0f, 180f, 0f);
        feedbackPlayer.PlayExact(feedback, position, rotation, controller);
    }
}
