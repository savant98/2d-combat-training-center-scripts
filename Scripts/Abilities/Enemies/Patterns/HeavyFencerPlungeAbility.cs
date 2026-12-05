using System.Collections.Generic;
using UnityEngine;

// HeavyFencer(헤비 펜서) 도약 내려꽂기(2026-12-04 사용자 요청: 플레이어 위로 빠르게 이동해서 내려찍고, 가진 칼들도 같이 내려찍어 넓은 범위를 공격.
// 2차 — 기 모아 내려찍기와 같이 충격파 범위·효과·진동·소리를 키우고, 거짓된 기사 도약처럼 감속 상승·정점 머뭇거림·가속 낙하로 바꿈).
// 준비: 몸을 낮추고(Rig) 추진기를 모으며 손을 들어 큰 검을 세운다(두 관절 IK 팔). 플레이어를 본다.
// 실행: 1) 상승 — 중력을 끄고 플레이어 위(발밑 바닥에서 riseHeight, 플레이어보다 abovePlayer 이상)로 날아오른다. 남은 높이에 비례해
//          느려져 정점에서 머뭇거린다. 올라가며 플레이어 x로 가속 추적한다(천장에 닿거나 시간이 지나면 그 높이에서 멈춘다).
//       2) 기 모으기(겨눔) — aimTime 동안 높이를 지키며 앞 trackTime초만 플레이어 x를 따라가고, 큰 검을 앞으로 돌려 칼끝을 똑바로
//          아래로 돌린다. 코어와 어깨를 들어 올리는 동안 작은 검 3자루가 공전에서 회전하며 한 줄로 모인다.
//          몸 가운데에서 바닥까지 코어 너비의 예고선을 그리고, 낙하 시작과 함께 어깨를 내리며 큰 검을 휘두른다.
//          작은 검 대열 간격(formationSpacing)은 5차에 1.5배로 넓혔다(데이터 기본값).
//       3) 내려꽂기 — 몸과 큰 검만 가속하며 떨어진다(4차, 2026-12-05 사용자 요청: 몸체와 큰 칼이 먼저 꽂히고 나머지 칼이 순차적으로).
//          작은 검 3자루는 정점의 대열 자리에 떠서 기다린다. 몸·큰 검이 이번 고정 틱에 지나간 띠(몸 폭~큰 검 × 칼끝에서
//          bladeHitHeight)를 모터 OverlapAttackBox로 판정한다. 착지 직전에 몸을 눌러 코어를 바닥까지 내린다. 큰 검 칼끝은 같은
//          바닥을 향하고, 모터가 착지하는 틱에 함께 꽂힌다.
//       4) 꽂힘 — 몸·큰 검 폭을 바닥 위 낮은 상자(착지 충격)로 판정하고 큰 진동·폭발을 낸다. 꽂힌 순간 자세가 잠깐 멈추고 칼끝을 월드에
//          고정한 채 코어가 반동으로 튀고 잦아든다. 그동안 작은 검이 큰 검에 가까운 것부터 좌우 번갈아(sideDropDelay 뒤 sideDropInterval
//          간격) 하나씩 가속하며 떨어져 제 아래 바닥에 꽂힌다. 떨어지는 칼마다 띠 판정, 꽂힐 때마다 작은 충격 판정·효과·화면 떨림을 낸다.
//          칼 대열·착지 충격·작은 검 충격을 합쳐 Player는 한 번만 맞는다. 바닥을 따라 퍼지던 2차 충격파는 4차에 삭제했다.
//          마지막 작은 검이 꽂히고 반동이 끝나면 몸을 들며 칼을 뽑는다.
// 이동은 controller.Velocity만(실행 순서 -50 — 모터 이동 전에 속도를 준비), 지형·판정 질의는 모터만 쓴다. 준비부터 끝까지 넉백을 무시한다.
[DefaultExecutionOrder(-50)]
public sealed class HeavyFencerPlungeAbility : AiAbility
{
    public enum PlungePhase { None, Rise, Aim, Fall, Planted }

    [SerializeField] private FencerRig rig;

    private HeavyFencerPlungeDataSO settings;
    private FencerComboRunner combo;
    private BoxCollider2D body;
    private readonly HashSet<PlayerHealth> struck = new();
    private readonly Collider2D[] hits = new Collider2D[8];
    private LaserPreviewLine preview;
    private readonly EnemyHeldRumble rumble = new();
    private LayerMask playerLayer;
    private Transform player;
    private int face;
    private float phaseStartedAt, horizontalSpeed, landingFloorY, impactClock = -1f, sideClock = -1f, lastSidePlantAt;
    private bool hasFloor, savedGravityOn, savedIgnoreExternalForces, ownsMovement;
    private Vector2[] planted = new Vector2[0];
    // 작은 검(대열 index): 떠서 기다리는 자리 x(월드), 지금 칼끝 높이·낙하 속도, 아래 바닥 높이, 상태(0 대기 · 1 낙하 · 2 꽂힘),
    // 꽂힌 시각(꽂힘 단계 기준), 떨어지는 차례(n번째로 떨어질 칼 index).
    private float[] sideX = new float[0], sideTipY = new float[0], sideSpeed = new float[0], sideGround = new float[0], sidePlantedAt = new float[0];
    private int[] sideState = new int[0], dropOrder = new int[0];
    private HeavyFencerPose startPose, lastPose, fallStartPose, recoverPose, restPose;
    private Vector2 fallStartTipOffset;
    private Vector2 plantedBladeTip;
    // 칼끝을 월드 좌표로 맞추는 동안 기본 바닥 보호가 끝을 들어 올리지 않도록 여유를 둔다.
    private const float GuardSlack = .15f;
    private float PlantGuardEmbed => settings.embedDepth + GuardSlack;

    public PlungePhase Phase { get; private set; }
    /// <summary>상승·겨눔 목표 루트 높이(월드 y).</summary>
    public float TargetY { get; private set; }
    public float PhaseElapsed => Time.time - phaseStartedAt;
    /// <summary>마지막으로 꽂힌 자리(월드: 루트 x, 큰 검 아래 바닥 높이).</summary>
    public Vector2 LastImpactPoint { get; private set; }
    /// <summary>내려꽂을 때 큰 검 아래에서 바닥을 찾았는지.</summary>
    public bool FoundFloor => hasFloor;
    public int FallHits { get; private set; }
    public int ImpactHits { get; private set; }
    public int Plants { get; private set; }
    /// <summary>검증용: 작은 검이 떨어지며·꽂히며 맞힌 횟수와 꽂힌 작은 검 수.</summary>
    public int SideHits { get; private set; }
    public int SidePlants { get; private set; }
    /// <summary>지금 보이는 예고선 수(가운데 하나 — 몸이 꽂힐 때 거둔다).</summary>
    public int PreviewCount => preview != null ? 1 : 0;

    /// <summary>검증용: 작은 검 index의 상태(0 대기 · 1 낙하 · 2 꽂힘)와 꽂힌 시각(꽂힘 단계 기준 초, 아직이면 -1), 지금 칼끝(월드).</summary>
    public int SideStateOf(int index) => index >= 0 && index < sideState.Length ? sideState[index] : 0;
    public float SidePlantTime(int index) => index >= 0 && index < sidePlantedAt.Length ? sidePlantedAt[index] : -1f;
    public Vector2 SideTip(int index) => index >= 0 && index < sideX.Length ? new Vector2(sideX[index], sideTipY[index]) : Vector2.zero;
    /// <summary>검증용: 작은 검이 떨어지는 차례(n번째로 떨어질 칼 index).</summary>
    public int DropOrder(int n) => n >= 0 && n < dropOrder.Length ? dropOrder[n] : -1;
    /// <summary>검증용: 지금 걸린 화면 떨림 세기, 낙하 중 가장 빠른 속도(칸/초).</summary>
    public float RumbleLevel => rumble.Level;
    public float PeakChargeRumble { get; private set; }
    public float PeakImpactRumble { get; private set; }
    public float PeakFallSpeed { get; private set; }
    public override bool IsBodyAttackActive => false;

    // 내려꽂는 자세의 손(Model 좌표 — 코어 원점, 오른쪽을 볼 때, 두 관절 IK가 팔 길이 안으로 당긴 자리)
    private Vector2 PlungeHand
    {
        get
        {
            rig.SolveArm(settings.plungePose.HandTarget(rig), out Vector3 hand, out _);
            return new Vector2(hand.x, hand.y);
        }
    }
    /// <summary>칼끝 줄 높이(Model 좌표 y): 큰 검이 똑바로 아래를 가리킬 때의 칼끝.</summary>
    public float TipLocalY => PlungeHand.y - rig.BladeReach;
    /// <summary>루트에서 칼끝 줄까지의 높이(칸, 부유·기울기 제외).</summary>
    public float TipOffsetY => rig.CoreRestWorld.y - transform.position.y + settings.plungePose.bodyOffset.y + TipLocalY;

    /// <summary>작은 검 index의 대열 자리 x(Model 좌표): 큰 검 반대편(손 x 대칭)에 한 자루, 그 바깥으로 간격마다 좌우 번갈아 한 자루씩.</summary>
    public float FormationX(int index)
    {
        float hand = Mathf.Abs(PlungeHand.x), spacing = settings.formationSpacing;
        if (index <= 0) return -hand;
        int ring = (index + 1) / 2;
        return index % 2 == 1 ? -hand - spacing * ring : hand + spacing * ring;
    }

    /// <summary>칼 대열의 반폭(칸, 루트 x 기준): 가장 바깥 칼까지의 거리.</summary>
    public float FormationHalfWidth
    {
        get
        {
            float half = Mathf.Abs(PlungeHand.x);
            for (int i = 0; i < rig.SideCount; i++) half = Mathf.Max(half, Mathf.Abs(FormationX(i)));
            return half;
        }
    }

    private Vector2 BodyCenter => body != null ? (Vector2)body.bounds.center : (Vector2)transform.position;
    private float BodyHalfHeight => body != null ? body.bounds.extents.y : -rig.FeetY;
    private float BodyHalfWidth => body != null ? body.bounds.extents.x : 1f;
    private Vector2 Feet => new(transform.position.x, transform.position.y + rig.FeetY);

    private void Awake()
    {
        settings = (HeavyFencerPlungeDataSO)data;
        if (rig == null) rig = GetComponent<FencerRig>();
        combo = GetComponent<FencerComboRunner>();
        body = GetComponent<BoxCollider2D>();
        playerLayer = LayerMask.GetMask("Player");
    }

    private void OnDestroy() => rumble.Stop();

    protected override void OnWindupStart()
    {
        if (rig == null || controller.Motor == null)
        {
            StopAbility();
            return;
        }
        player =GameManager.Instance != null && GameManager.Instance.Player != null ? GameManager.Instance.Player.transform : null;
        face = FencerMotion.FacePlayer(controller);
        savedGravityOn = controller.GravityOn;
        savedIgnoreExternalForces = controller.IgnoreExternalForces;
        ownsMovement = true;
        controller.IgnoreExternalForces = true;
        controller.externalForce = Vector2.zero;
        controller.OnLanded += HandleLanding;
        // 지금 보이는 자세(손·화면 평면의 칼)에서 시작한다.
        startPose = HeavyFencerPose.Current(rig);
        startPose.handYaw = HeavyFencerPose.NearestYaw(startPose.handYaw, settings.crouchPose.handYaw);
        rig.ResetPose();
        rig.LeanScale = 0f;
        startPose.Apply(rig);
        lastPose = startPose;
        struck.Clear();
        FallHits = ImpactHits = SideHits = SidePlants = 0;
        PeakChargeRumble = PeakImpactRumble = PeakFallSpeed = 0f;
        Phase = PlungePhase.None;
        horizontalSpeed = 0f;
        hasFloor = false;
        landingFloorY = float.NegativeInfinity;
        impactClock = sideClock = -1f;
        rumble.Stop();
        LastImpactPoint = Vector2.zero;
        ReturnPreview();
        int sides = rig.SideCount;
        if (planted.Length != sides)
        {
            planted = new Vector2[sides];
            sideX = new float[sides];
            sideTipY = new float[sides];
            sideSpeed = new float[sides];
            sideGround = new float[sides];
            sidePlantedAt = new float[sides];
            sideState = new int[sides];
            dropOrder = new int[sides];
        }
        for (int i = 0; i < sides; i++)
        {
            sideState[i] = 0;
            sidePlantedAt[i] = -1f;
        }
    }

    protected override void OnWindup(float t)
    {
        float k = Mathf.Clamp01(t / Mathf.Max(.01f, data.windupTime));
        if (k < .6f) face = FencerMotion.FacePlayer(controller);
        // 몸을 낮추며 손을 들어 큰 검을 세우고 추진기를 모은다(뛰어오를 준비).
        var pose = HeavyFencerPose.Blend(startPose, settings.crouchPose, Ease(k), Ease(Late(k, .15f)), OutQuad(k));
        pose.Apply(rig);
        lastPose = pose;
        rig.JetBoost = settings.windupJetBoost * k;
        rig.OrbitSpeed = Mathf.Lerp(150f, settings.executeOrbitSpeed, k);
        controller.Velocity.x = Mathf.MoveTowards(controller.Velocity.x, 0f, 40f * Time.deltaTime);
    }

    protected override void OnExecuteStart()
    {
        controller.GravityOn = false;
        RaycastMotor2D.InvalidateAttackQuerySync();
        RaycastMotor2D.PrepareAttackQueries();
        Vector2 feet = Feet;
        var floor = controller.Motor.RaycastEnvironment(BodyCenter, Vector2.down, settings.floorSearchDistance);
        float baseY = floor.collider != null ? floor.point.y : feet.y;
        float playerY = player != null ? player.position.y : baseY;
        // 플레이어가 높은 발판에 있으면 그보다 위로 오른다. 지금보다 낮아지지는 않는다.
        TargetY = Mathf.Max(transform.position.y, Mathf.Max(baseY + settings.riseHeight, playerY + settings.abovePlayer));
        horizontalSpeed = 0f;
        EnterPhase(PlungePhase.Rise);
        controller.Velocity = new Vector2(0f, RiseSpeed(TargetY - transform.position.y));
        rig.HoverScale = 0f;
        rig.OrbitSpeed = settings.executeOrbitSpeed;
        rig.FloorGuardEmbed = PlantGuardEmbed;
        FencerMotion.Play(feedbackPlayer, settings.launchFeedback, feet, face, controller);
    }

    // 남은 높이에 비례하는 상승 속도(최고·최저 속도 제한): 높이 오를수록 느려져 정점에서 머뭇거린다.
    private float RiseSpeed(float remaining) => Mathf.Clamp(remaining * settings.riseGain, settings.minRiseSpeed, settings.riseSpeed);

    // CharacterController2D.FixedUpdate(모터 이동)보다 먼저 속도를 준비해 렌더 프레임률에 의존하지 않는다.
    private void FixedUpdate()
    {
        if (State != AbilityState.Execute || brain == null || brain.IsPaused || controller.Motor == null) return;
        float dt = Time.fixedDeltaTime;
        switch (Phase)
        {
            case PlungePhase.Rise:
            {
                float vx = Track(settings.riseTrackSpeed, dt);
                float remaining = TargetY - transform.position.y;
                bool ceiling = controller.Motor.RaycastEnvironment(BodyCenter, Vector2.up, BodyHalfHeight + .05f).collider != null;
                if (remaining <= .02f || ceiling || PhaseElapsed >= settings.riseTimeout)
                {
                    // 낮은 천장에서는 닿은 높이에서 겨눈다(천장을 뚫거나 상승에 갇히지 않는다).
                    TargetY = transform.position.y;
                    EnterPhase(PlungePhase.Aim);
                    controller.Velocity = new Vector2(vx, 0f);
                }
                else controller.Velocity = new Vector2(vx, Mathf.Min(RiseSpeed(remaining), remaining / dt));
                break;
            }
            case PlungePhase.Aim:
            {
                // 앞 trackTime초만 플레이어를 따라가고, 그 뒤에는 제동해 자리를 고정한다(피할 틈).
                float vx = PhaseElapsed < settings.trackTime
                    ? Track(settings.aimTrackSpeed, dt)
                    : horizontalSpeed = Mathf.MoveTowards(horizontalSpeed, 0f, settings.trackAcceleration * dt);
                controller.Velocity = new Vector2(vx, (TargetY - transform.position.y) / dt);
                if (PhaseElapsed >= settings.aimTime) BeginFall();
                break;
            }
            case PlungePhase.Fall:
            {
                // 낮은 천장 아래에서 모터가 이미 바닥을 지지하고 있을 때는 착지 이벤트가 다시 발생하지 않는다.
                if (controller.IsGrounded)
                {
                    HandleLanding();
                    break;
                }
                float fall = Mathf.Min(settings.fallSpeed, settings.fallStartSpeed + settings.fallAcceleration * PhaseElapsed);
                PeakFallSpeed = Mathf.Max(PeakFallSpeed, fall);
                float rootY = transform.position.y;
                SweepFall(FallTipY(rootY, PhaseElapsed), FallTipY(rootY - fall * dt, PhaseElapsed + dt));
                controller.Velocity = new Vector2(0f, -fall);
                break;
            }
            case PlungePhase.Planted:
                controller.Velocity = Vector2.zero;
                StepSides(dt);
                break;
        }
    }

    // 꽂힌 뒤 작은 검을 차례로 떨어뜨린다: n번째 칼은 sideDropDelay + n × sideDropInterval에 출발해 가속하며 제 아래 바닥에 꽂힌다.
    private void StepSides(float dt)
    {
        float since = PhaseElapsed;
        for (int n = 0; n < dropOrder.Length; n++)
        {
            int i = dropOrder[n];
            if (sideState[i] == 0 && since >= settings.sideDropDelay + n * settings.sideDropInterval)
            {
                sideState[i] = 1;
                sideSpeed[i] = settings.sideFallStartSpeed;
            }
            if (sideState[i] != 1) continue;
            sideSpeed[i] = Mathf.Min(settings.sideFallSpeed, sideSpeed[i] + settings.sideFallAcceleration * dt);
            float floorTip = sideGround[i] - settings.embedDepth;
            float next = Mathf.Max(floorTip, sideTipY[i] - sideSpeed[i] * dt);
            SweepSide(i, sideTipY[i], next);
            sideTipY[i] = next;
            if (next <= floorTip + .0001f) PlantSide(i);
        }
    }

    // 작은 검 하나가 꽂혔다: 칼 둘레 바닥 위 낮은 상자(작은 충격)를 판정하고 효과·화면 떨림을 낸다.
    private void PlantSide(int i)
    {
        sideState[i] = 2;
        sidePlantedAt[i] = PhaseElapsed;
        lastSidePlantAt = Time.time;
        SidePlants++;
        planted[i] = new Vector2(sideX[i], sideTipY[i] + rig.SideReach);
        var point = new Vector2(sideX[i], sideGround[i]);
        float damage = settings.plungeDamageInfo.damage;
        if (controller.CanDealContactDamage && damage > 0f)
            SideHits += Hit(point + Vector2.up * (settings.impactHeight * .5f), new Vector2(settings.sideImpactHalfWidth * 2f, settings.impactHeight), damage);
        FencerMotion.Play(feedbackPlayer, settings.sideImpactFeedback, point, face, controller);
        sideClock = Time.time;
        UpdateImpactRumble();
        if (SidePlants >= sideState.Length) ReturnPreview();
    }

    // 떨어지는 작은 검이 이번 고정 틱에 지나간 띠(칼 둘레 × 칼끝에서 bladeHitHeight 위까지)를 판정한다.
    private void SweepSide(int i, float fromTipY, float toTipY)
    {
        float damage = settings.plungeDamageInfo.damage;
        if (!controller.CanDealContactDamage || damage <= 0f) return;
        float bottom = Mathf.Min(fromTipY, toTipY), top = Mathf.Max(fromTipY, toTipY) + settings.bladeHitHeight;
        SideHits += Hit(new Vector2(sideX[i], (bottom + top) * .5f), new Vector2(settings.sideHitHalfWidth * 2f, top - bottom), damage);
    }

    /// <summary>작은 검이 모두 꽂히고 sideSettleTime이 지났는지(작은 검이 없으면 참).</summary>
    private bool SidesSettled
    {
        get
        {
            for (int i = 0; i < sideState.Length; i++)
                if (sideState[i] != 2) return false;
            return sideState.Length == 0 || Time.time - lastSidePlantAt >= settings.sideSettleTime;
        }
    }

    // 남은 거리 안에서 제동하는 가속 추적(TrackingSlam과 같은 식). 플레이어가 방향을 바꿔도 속도가 순간 반전하지 않는다.
    private float Track(float maxSpeed, float dt)
    {
        float offset = player != null ? player.position.x - transform.position.x : 0f;
        float desired = Mathf.Sign(offset) * Mathf.Min(maxSpeed, Mathf.Sqrt(2f * settings.trackAcceleration * Mathf.Abs(offset)));
        horizontalSpeed = Mathf.MoveTowards(horizontalSpeed, desired, settings.trackAcceleration * dt);
        return horizontalSpeed;
    }

    private void BeginFall()
    {
        horizontalSpeed = 0f;
        rumble.Stop();
        controller.FacingUpdate(face);
        fallStartPose = lastPose;
        fallStartTipOffset = rig.BladeTipWorld - (Vector2)transform.position;
        EnterPhase(PlungePhase.Fall);
        RaycastMotor2D.InvalidateAttackQuerySync();
        RaycastMotor2D.PrepareAttackQueries();
        // 착지할 면을 먼저 재서 자세와 낙하 판정이 같은 높이를 따라간다. 충돌은 모터가 결정한다.
        var floor = controller.Motor.CastBody(transform.position, Vector2.down, settings.floorSearchDistance);
        if (floor.collider != null && floor.normal.y > .5f)
            landingFloorY = Mathf.Min(Feet.y, floor.point.y);
        HoverSides();
        controller.Velocity = new Vector2(0f, -settings.fallStartSpeed);
    }

    // 작은 검을 지금 대열 자리(칼끝 높이 같음)에 띄워 두고, 칼마다 아래 바닥을 재며 떨어질 차례를 정한다.
    // 차례: 큰 검에 가까운 칼부터, 같은 거리면 바라보는 쪽(앞)부터 — 좌우 번갈아 바깥으로 퍼진다.
    private void HoverSides()
    {
        float tipY = transform.position.y + TipOffsetY;
        for (int i = 0; i < sideState.Length; i++)
        {
            sideX[i] = transform.position.x + FormationX(i) * face;
            sideTipY[i] = tipY;
            sideSpeed[i] = 0f;
            sideState[i] = 0;
            sidePlantedAt[i] = -1f;
            var hit = controller.Motor.RaycastEnvironment(new Vector2(sideX[i], tipY + .05f), Vector2.down, settings.floorSearchDistance);
            // 칼 아래에 바닥이 없으면(낭떠러지) 몸이 꽂힌 바닥 높이에 꽂는다(착지 때 정한다).
            sideGround[i] = hit.collider != null && hit.normal.y > .5f ? hit.point.y : float.NegativeInfinity;
            planted[i] = new Vector2(sideX[i], tipY + rig.SideReach);
            dropOrder[i] = i;
        }
        for (int a = 1; a < dropOrder.Length; a++)
        {
            int key = dropOrder[a], b = a - 1;
            while (b >= 0 && DropsLater(dropOrder[b], key))
            {
                dropOrder[b + 1] = dropOrder[b];
                b--;
            }
            dropOrder[b + 1] = key;
        }
    }

    private bool DropsLater(int a, int b)
    {
        float da = Mathf.Abs(FormationX(a)), db = Mathf.Abs(FormationX(b));
        if (!Mathf.Approximately(da, db)) return da > db;
        return FormationX(a) < FormationX(b);
    }

    private float ReleaseProgress(float elapsed) => Ease(elapsed / Mathf.Max(.02f, settings.releasePoseTime));

    private float FallTipY(float rootY, float elapsed)
    {
        float tip = rootY + Mathf.Lerp(fallStartTipOffset.y, TipOffsetY, ReleaseProgress(elapsed));
        if (float.IsNegativeInfinity(landingFloorY)) return tip;
        // 발이 바닥에 가까워지는 동안 칼끝도 같이 낮아진다. 닿는 틱에만 칼끝을 바닥 아래로 박는다.
        float gap = Mathf.Max(0f, rootY + rig.FeetY - landingFloorY);
        return Mathf.Max(tip, landingFloorY + gap * .5f);
    }

    private void HandleLanding()
    {
        if (!ownsMovement || State != AbilityState.Execute || Phase != PlungePhase.Fall || brain == null || brain.IsPaused) return;
        EnterPhase(PlungePhase.Planted);
        controller.Velocity = Vector2.zero;
        // 가운데 예고선을 거둔다(작은 검은 예고선 없이 차례로 떨어진다).
        ReturnPreview();
        Plants++;
        hasFloor = true;
        // 모터가 실제로 멈춘 높이를 기준으로 삼는다. 몸 가운데에 바닥이 없는 발판 끝에서는 모터 발끝 높이를 쓴다.
        var floor = controller.Motor.RaycastFloorBelow(Feet, GuardSlack, GuardSlack);
        float ground = floor.collider != null && floor.normal.y > .5f ? floor.point.y : Feet.y;
        LastImpactPoint = new Vector2(transform.position.x, ground);
        float tipY = ground - settings.embedDepth;
        plantedBladeTip = new Vector2(transform.position.x + PlungeHand.x * face, tipY);
        for (int i = 0; i < sideGround.Length; i++)
        {
            // 칼 아래 바닥이 없거나 칼끝이 이미 그 아래에 있으면 몸이 꽂힌 바닥 높이에 꽂는다.
            if (float.IsNegativeInfinity(sideGround[i]) || sideGround[i] - settings.embedDepth > sideTipY[i]) sideGround[i] = ground;
        }
        ApplyPlantedPose(0f);
        ImpactSweep(ground);
        FencerMotion.Play(feedbackPlayer, settings.impactFeedback, LastImpactPoint, face, controller);
        FencerMotion.Play(feedbackPlayer, settings.impactAccentFeedback, LastImpactPoint, face, controller);
        impactClock = Time.time;
        UpdateImpactRumble();
    }

    // 몸·큰 검이 차지하는 가로 구간(루트 x 기준, 바라보는 쪽이 +): 뒤로는 몸 반폭, 앞으로는 몸 반폭과 큰 검 중 먼 쪽까지.
    private void BodyAndBladeSpan(float margin, out float centerX, out float width)
    {
        float back = BodyHalfWidth + margin;
        float front = Mathf.Max(BodyHalfWidth, Mathf.Abs(PlungeHand.x)) + margin;
        centerX = transform.position.x + face * (front - back) * .5f;
        width = front + back;
    }

    // 떨어지는 몸·큰 검이 이번 고정 틱에 지나간 띠(몸 폭~큰 검 × 칼끝에서 bladeHitHeight 위까지)를 판정한다.
    private void SweepFall(float fromTipY, float toTipY)
    {
        float damage = settings.plungeDamageInfo.damage;
        if (!controller.CanDealContactDamage || damage <= 0f) return;
        BodyAndBladeSpan(settings.bladeHitMargin, out float centerX, out float width);
        float bottom = Mathf.Min(fromTipY, toTipY), top = Mathf.Max(fromTipY, toTipY) + settings.bladeHitHeight;
        FallHits += Hit(new Vector2(centerX, (bottom + top) * .5f), new Vector2(width, top - bottom), damage);
    }

    // 꽂힌 순간 몸·큰 검 폭을 바닥 위 낮은 상자로 판정한다(작은 검 자리는 그 칼이 꽂힐 때 따로 판정한다).
    private void ImpactSweep(float ground)
    {
        float damage = settings.plungeDamageInfo.damage;
        if (!controller.CanDealContactDamage || damage <= 0f) return;
        BodyAndBladeSpan(settings.impactMargin, out float centerX, out float width);
        ImpactHits += Hit(new Vector2(centerX, ground + settings.impactHeight * .5f), new Vector2(width, settings.impactHeight), damage);
    }

    private int Hit(Vector2 center, Vector2 size, float damage)
    {
        RaycastMotor2D.InvalidateAttackQuerySync();
        int count = controller.Motor.OverlapAttackBox(center, size, 0f, hits, playerLayer);
        int dealt = 0;
        for (int h = 0; h < count; h++)
        {
            var health = hits[h] != null ? hits[h].GetComponentInParent<PlayerHealth>() : null;
            if (health == null || !struck.Add(health)) continue;
            controller.RequestTouchDamage(health, damage, false);
            dealt++;
        }
        return dealt;
    }

    // 자세(Update): 상승 — 웅크림을 펴고 손을 높이 들어 칼을 세운다, 기 모으기 — 칼끝을 아래로 돌리고 작은 검 대열을 세운다,
    // 낙하 — 큰 검은 몸과 함께 떨어지고 작은 검은 대열 자리에 떠서 기다린다,
    // 꽂힘 — 코어가 바닥에 닿는 자세에서 잠깐 멈췄다가 반동으로 튀고, 큰 검은 꽂힌 자리에, 작은 검은 지금 떨어지는(또는 꽂힌) 자리에 둔다.
    protected override void OnExecute(float t)
    {
        switch (Phase)
        {
            case PlungePhase.Rise:
            {
                float k = Ease(PhaseElapsed / .15f);
                var pose = HeavyFencerPose.Blend(settings.crouchPose, settings.risePose, k, k, k);
                pose.Apply(rig);
                lastPose = pose;
                rig.JetBoost = settings.windupJetBoost * 1.5f;
                break;
            }
            case PlungePhase.Aim:
            {
                controller.FacingUpdate(face);
                float k = Ease(PhaseElapsed / settings.formTime);
                var pose = HeavyFencerPose.Blend(settings.risePose, settings.plungePose, k, k, k);
                float aimProgress = Mathf.Clamp01(PhaseElapsed / settings.aimTime);
                float raise = settings.aimRaiseCurve != null ? Mathf.Clamp01(settings.aimRaiseCurve.Evaluate(aimProgress)) : Ease(aimProgress);
                pose = HeavyFencerPose.Blend(pose, settings.aimRaisedPose, raise, raise, raise);
                // 어깨를 들어 올리는 동안 검과 화면 떨림의 세기가 오른다.
                float charge = Mathf.Clamp01((PhaseElapsed - settings.formTime) / Mathf.Max(.01f, settings.aimTime - settings.formTime));
                float wobble = PhaseElapsed * Mathf.PI * 2f * settings.trembleFrequency;
                pose.handYaw += settings.trembleDegrees * charge * Mathf.Sin(wobble);
                pose.bladeSwing += settings.trembleDegrees * .6f * charge * Mathf.Sin(wobble * 1.37f + 1.1f);
                rumble.Set(settings.chargeRumble * charge * charge, transform.position);
                PeakChargeRumble = Mathf.Max(PeakChargeRumble, rumble.Level);
                pose.Apply(rig);
                lastPose = pose;
                SetFormation(transform.position.y + TipOffsetY, aimProgress);
                rig.OrbitSpeed = Mathf.Lerp(settings.executeOrbitSpeed, 185f, aimProgress);
                rig.JetBoost = 1f + .45f * raise;
                break;
            }
            case PlungePhase.Fall:
            {
                float release = ReleaseProgress(PhaseElapsed);
                var pose = HeavyFencerPose.Blend(fallStartPose, settings.plungePose, release, release, release);
                float blend = Ease(1f - (Feet.y - landingFloorY) / settings.landingBlendHeight);
                if (blend > 0f) pose.bodyOffset.y = Mathf.Lerp(pose.bodyOffset.y, ContactOffsetY(landingFloorY), blend);
                pose.Apply(rig);
                lastPose = pose;
                float tipY = FallTipY(transform.position.y, PhaseElapsed);
                float tipX = transform.position.x + Mathf.Lerp(fallStartTipOffset.x, PlungeHand.x * face, release);
                HoldSides();
                AimBladeTip(new Vector2(tipX, tipY), 1f);
                rig.JetBoost = 0f;
                break;
            }
            case PlungePhase.Planted:
            {
                UpdateImpactRumble();
                float progress = Mathf.Clamp01((PhaseElapsed - settings.hitStopTime) / Mathf.Max(.01f, settings.holdTime));
                float recoil = progress > 0f && settings.recoilCurve != null ? Mathf.Clamp01(settings.recoilCurve.Evaluate(progress)) : 0f;
                ApplyPlantedPose(recoil);
                break;
            }
        }
    }

    protected override bool CanFinishExecute(float elapsed) =>
        (Phase == PlungePhase.Planted && PhaseElapsed >= settings.hitStopTime + settings.holdTime && SidesSettled) ||
        (Phase == PlungePhase.Fall && PhaseElapsed >= settings.fallTimeout);

    private float ContactOffsetY(float ground) => ground + settings.coreContactHeight - rig.CoreRestWorld.y;

    private void ApplyPlantedPose(float recoil)
    {
        var pose = settings.plungePose;
        pose.bodyOffset.y = ContactOffsetY(LastImpactPoint.y) + settings.recoilRise * recoil;
        pose.lean = settings.recoilLean * recoil;
        pose.Apply(rig);
        lastPose = pose;
        HoldSides();
        AimBladeTip(plantedBladeTip, 1f);
        rig.JetBoost = 0f;
    }

    // 작은 검을 지금 칼끝 자리(대기·낙하·꽂힘)에 칼끝을 아래로 세워 둔다.
    private void HoldSides()
    {
        for (int i = 0; i < sideX.Length && i < rig.SideCount; i++)
            rig.SetSideOverrideWorld(i, new Vector2(sideX[i], sideTipY[i] + rig.SideReach), 1f, true);
    }

    private void SetFormation(float tipY, float progress)
    {
        // 정점 대부분에서 공전을 이어 가다가 반원을 그리며 대열에 합류한다. 낙하 직전에는 칼끝을 아래로 맞춘다.
        float formation = Mathf.Clamp01(progress / .96f);
        float weight = Ease(formation);
        float turn = Mathf.Sin(Mathf.PI * formation);
        float pivotY = tipY + rig.SideReach;
        for (int i = 0; i < rig.SideCount; i++)
        {
            float x = FormationX(i);
            float angle = 180f + Mathf.Sign(x) * settings.formationTurn * turn;
            var pivot = new Vector2(transform.position.x + x * face, pivotY + .5f * turn);
            rig.SetSideOverrideWorld(i, pivot, angle, weight, true);
        }
    }

    // 팔의 현재 IK 자세에서 칼을 깊이 방향으로 돌려, 코어가 낮아져도 화면에 보이는 칼끝이 같은 점에 닿게 한다.
    private void AimBladeTip(Vector2 tip, float weight)
    {
        rig.ApplyPose();
        Vector2 localSpan = (Vector2)rig.Model.InverseTransformPoint(tip) - rig.HandLocal;
        Vector2 projected = Vector2.ClampMagnitude(localSpan / rig.BladeReach, 1f);
        var direction = new Vector3(projected.x, projected.y, Mathf.Sqrt(Mathf.Max(0f, 1f - projected.sqrMagnitude)));
        rig.BladeDirection3D = Vector3.Slerp(rig.BladeDirection3D, direction, weight);
        rig.ApplyPose();
    }

    // 꽂힌 뒤 큰 화면 떨림이 잦아든다(제곱으로 줄어듦). 작은 검이 꽂힐 때마다 짧은 떨림이 다시 걸리고, 둘 중 큰 쪽을 쓴다.
    private void UpdateImpactRumble()
    {
        if (impactClock < 0f && sideClock < 0f) return;
        float level = 0f;
        if (impactClock >= 0f)
        {
            float k = Mathf.Clamp01((Time.time - impactClock) / settings.rumbleDecayTime);
            level = settings.impactRumble * (1f - k) * (1f - k);
            if (k >= 1f) impactClock = -1f;
        }
        if (sideClock >= 0f)
        {
            float k = Mathf.Clamp01((Time.time - sideClock) / settings.sideRumbleDecayTime);
            level = Mathf.Max(level, settings.sideImpactRumble * (1f - k) * (1f - k));
            if (k >= 1f) sideClock = -1f;
        }
        rumble.Set(level, LastImpactPoint);
        PeakImpactRumble = Mathf.Max(PeakImpactRumble, rumble.Level);
    }

    protected override void OnRecoverStart()
    {
        ReturnPreview();
        Phase = PlungePhase.None;
        controller.Velocity.x = 0f;
        controller.GravityOn = savedGravityOn;
        rig.BladeTarget = rig.RestBladeAngle;
        rig.HoverScale = 1f;
        recoverPose = lastPose;
        restPose = HeavyFencerPose.Rest(rig);
        restPose.bladeSwing = HeavyFencerPose.NearestYaw(restPose.bladeSwing, recoverPose.bladeSwing);
        restPose.handYaw = HeavyFencerPose.NearestYaw(restPose.handYaw, recoverPose.handYaw);
    }

    protected override void OnRecover(float t)
    {
        UpdateImpactRumble();
        float k = Mathf.Clamp01(t / Mathf.Max(.01f, data.recoverTime));
        // 몸과 칼을 함께 들어 올리고, 꽂힌 자리에서 벗어난 뒤 기본 자세로 돌아간다.
        float pull = Ease(k / .4f);
        rig.FloorGuardEmbed = PlantGuardEmbed * (1f - pull);
        float release = hasFloor ? Ease((k - .3f) / .7f) : Ease(k);
        HeavyFencerPose.Blend(recoverPose, restPose, release, release, Ease(k / .65f)).Apply(rig);
        if (hasFloor)
        {
            Vector2 lift = Vector2.up * (settings.pullHeight * pull);
            for (int i = 0; i < planted.Length; i++)
                rig.SetSideOverrideWorld(i, planted[i] + lift, 1f - release, release < .5f);
            if (release < 1f) AimBladeTip(plantedBladeTip + lift, 1f - release);
        }
        else rig.ClearSideOverrides();
        rig.OrbitSpeed = Mathf.Lerp(settings.executeOrbitSpeed, 150f, k);
        controller.Velocity.x = Mathf.MoveTowards(controller.Velocity.x, 0f, 30f * Time.deltaTime);
    }

    private static float Ease(float k)
    {
        k = Mathf.Clamp01(k);
        return k * k * (3f - 2f * k);
    }

    private static float OutQuad(float k)
    {
        k = Mathf.Clamp01(k);
        return 1f - (1f - k) * (1f - k);
    }

    private static float Late(float k, float d) => Mathf.Clamp01((k - d) / Mathf.Max(.01f, 1f - d));

    private void EnterPhase(PlungePhase phase)
    {
        Phase = phase;
        phaseStartedAt = Time.time;
        if (phase == PlungePhase.Aim)
        {
            SpawnPreview();
            FencerMotion.Play(feedbackPlayer, settings.chargeFeedback, rig.HandWorld, face, controller);
        }
    }

    // 예고선 하나가 몸 가운데에서 바닥을 가리키고, 몸이 꽂힐 때 거둔다.
    public Vector2 CenterPreviewOrigin => new(transform.position.x, Phase == PlungePhase.Fall
        ? FallTipY(transform.position.y, PhaseElapsed)
        : Mathf.Max(transform.position.y + TipOffsetY, Feet.y + GuardSlack));

    private void SpawnPreview()
    {
        ReturnPreview();
        if (settings.previewLinePrefab == null || WorldEntityPool.Instance == null) return;
        Vector2 origin = CenterPreviewOrigin;
        preview = WorldEntityPool.Instance.Spawn(settings.previewLinePrefab, origin, Quaternion.identity);
        if (preview != null)
            preview.Show(origin, Vector2.down, settings.floorSearchDistance, settings.previewWidth, settings.previewBlockMask, settings.previewColor, 0f);
    }

    private void LateUpdate()
    {
        if (preview == null) return;
        float remaining = Phase == PlungePhase.Aim ? Mathf.Max(0f, settings.aimTime - PhaseElapsed) : 0f;
        preview.SetOrigin(CenterPreviewOrigin);
        preview.UpdatePreviewVisual(remaining, settings.aimTime);
    }

    private void ReturnPreview()
    {
        if (preview == null) return;
        preview.ForceReturnToPool();
        preview = null;
    }

    protected override void OnStop()
    {
        bool paused = brain != null && brain.IsPaused;
        ReleaseMovement();
        if (rig != null) rig.ResetPose();
        if (combo != null) combo.StepFinished(this, paused);
    }

    private void OnDisable() => ReleaseMovement();

    private void ReleaseMovement()
    {
        ReturnPreview();
        rumble.Stop();
        impactClock = sideClock = -1f;
        Phase = PlungePhase.None;
        if (!ownsMovement || controller == null) return;
        controller.OnLanded -= HandleLanding;
        controller.GravityOn = savedGravityOn;
        controller.IgnoreExternalForces = savedIgnoreExternalForces;
        controller.externalForce = Vector2.zero;
        controller.Velocity = Vector2.zero;
        ownsMovement = false;
    }
}
