using System.Collections.Generic;
using UnityEngine;

// HeavyFencer(헤비 펜서) 도약 내려꽂기(2026-12-04 사용자 요청: 플레이어 위로 빠르게 이동해서 내려찍고, 가진 칼들도 같이 내려찍어 넓은 범위를 공격.
// 2차 — 기 모아 내려찍기와 같이 충격파 범위·효과·진동·소리를 키우고, 거짓된 기사 도약처럼 감속 상승·정점 머뭇거림·가속 낙하로 바꿈).
// 준비: 몸을 낮추고(Rig) 추진기를 모으며 손을 들어 큰 검을 세운다(두 관절 IK 팔). 플레이어를 본다.
// 실행: 1) 상승 — 중력을 끄고 플레이어 위(발밑 바닥에서 riseHeight, 플레이어보다 abovePlayer 이상)로 날아오른다. 남은 높이에 비례해
//          느려져 정점에서 머뭇거린다. 올라가며 플레이어 x로 가속 추적한다(천장에 닿거나 시간이 지나면 그 높이에서 멈춘다).
//       2) 기 모으기(겨눔) — aimTime 동안 높이를 지키며 앞 trackTime초만 플레이어 x를 따라가고, 큰 검을 앞으로 돌려 칼끝을 똑바로
//          아래로 늘어뜨리며 작은 검 3자루가 큰 검과 좌우 대칭인 한 줄(칼끝 높이 같음)로 선다(FencerRig.SetSideOverride).
//          칼마다 바닥까지 예고선을 그리고, 칼끝이 떨리며 화면 떨림이 커진다.
//       3) 내려꽂기 — 가속하며 떨어진다. 칼 대열이 이번 고정 틱에 지나간 띠(대열 폭 × 칼끝에서 bladeHitHeight)를 모터 OverlapAttackBox로 판정한다.
//          큰 검 칼끝이 바닥(박힘 깊이)에 닿으면 멈춘다 — 몸은 꽂은 칼에 받쳐 떠 있다. 몸이 먼저 바닥에 닿아도 그 자리에서 꽂는다.
//       4) 꽂힘 — 대열 폭 전체를 바닥 위 낮은 상자(착지 충격)로 판정하고 큰 진동·폭발을 내며, 대열 양 끝에서 바닥을 따라 바깥으로
//          충격파(HeavyFencerShockwave)가 퍼진다(칼 대열·착지 충격·충격파를 합쳐 Player는 한 번만 맞는다). 꽂힌 순간 자세가 잠깐 멈추고
//          몸이 반동으로 내려앉았다 돌아오며, 큰 화면 떨림이 잦아들며 이어진다. 작은 검은 꽂힌 월드 자리에 남는다. holdTime 동안 머문다.
// 회수: 중력을 되돌려 몸이 바닥으로 내려오고, 작은 검을 뽑아 올려 공전으로 돌려보내며 큰 검을 기본 각도로 든다.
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
    private readonly List<LaserPreviewLine> previews = new();
    private readonly HeavyFencerShockwave wave = new();
    private readonly EnemyHeldRumble rumble = new();
    private HeavyFencerShockwaveVisual waveVisual;
    private LayerMask playerLayer;
    private Transform player;
    private int face;
    private float phaseStartedAt, horizontalSpeed, floorY, impactClock = -1f;
    private bool hasFloor, savedGravityOn, savedIgnoreExternalForces, ownsMovement;
    private Vector2[] planted = new Vector2[0];
    private HeavyFencerPose startPose, lastPose;
    private Vector2 recoverOffset;
    // 낙하·꽂힘 동안 바닥 보호(FencerRig)가 허용하는 칼끝 깊이: 박힘 깊이 + 바닥 보호 여유(기본 0.08칸) + 계획과 실제 칼끝의 작은 차이.
    // 칼끝 깊이는 낙하가 직접 맞추므로(칼끝 = 바닥 - embedDepth에서 멈춤) 바닥 보호가 내려꽂는 큰 검을 앞으로 들지 않게 한다.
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
    public int PreviewCount => previews.Count;
    /// <summary>검증용: 충격파(판정)와 표시 개체, 지금 걸린 화면 떨림 세기, 낙하 중 가장 빠른 속도(칸/초).</summary>
    public HeavyFencerShockwave Wave => wave;
    public HeavyFencerShockwaveVisual WaveVisual => waveVisual;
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
    public float TipOffsetY => rig.CoreRestWorld.y - transform.position.y + TipLocalY;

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
    private Vector2 Feet => new(transform.position.x, transform.position.y + rig.FeetY);

    private void Awake()
    {
        settings = (HeavyFencerPlungeDataSO)data;
        if (rig == null) rig = GetComponent<FencerRig>();
        combo = GetComponent<FencerComboRunner>();
        body = GetComponent<BoxCollider2D>();
        playerLayer = LayerMask.GetMask("Player");
    }

    private void OnDestroy()
    {
        rumble.Stop();
        if (waveVisual != null) Destroy(waveVisual.gameObject);
    }

    private void EnsureVisual()
    {
        if (waveVisual != null || settings == null || settings.shockwaveVisualPrefab == null) return;
        waveVisual = Instantiate(settings.shockwaveVisualPrefab);
        waveVisual.name = name + "_PlungeShockwave";
    }

    protected override void OnWindupStart()
    {
        if (rig == null || controller.Motor == null)
        {
            StopAbility();
            return;
        }
        EnsureVisual();
        player = GameManager.Instance != null && GameManager.Instance.Player != null ? GameManager.Instance.Player.transform : null;
        face = FencerMotion.FacePlayer(controller);
        savedGravityOn = controller.GravityOn;
        savedIgnoreExternalForces = controller.IgnoreExternalForces;
        ownsMovement = true;
        controller.IgnoreExternalForces = true;
        controller.externalForce = Vector2.zero;
        // 지금 보이는 자세(손·화면 평면의 칼)에서 시작한다.
        startPose = HeavyFencerPose.Current(rig);
        startPose.handYaw = HeavyFencerPose.NearestYaw(startPose.handYaw, settings.crouchPose.handYaw);
        rig.ResetPose();
        rig.LeanScale = 0f;
        startPose.Apply(rig);
        lastPose = startPose;
        struck.Clear();
        FallHits = ImpactHits = 0;
        PeakChargeRumble = PeakImpactRumble = PeakFallSpeed = 0f;
        Phase = PlungePhase.None;
        horizontalSpeed = 0f;
        hasFloor = false;
        impactClock = -1f;
        rumble.Stop();
        LastImpactPoint = Vector2.zero;
        ReturnPreviews();
        if (planted.Length != rig.SideCount) planted = new Vector2[rig.SideCount];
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
        // 충격파는 패턴이 끝난 뒤에도 다 퍼질 때까지 판정한다.
        if (wave.Active && (brain == null || !brain.IsPaused)) wave.Step(controller, playerLayer, settings.waveDamage.damage, struck);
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
                float tipY = transform.position.y + TipOffsetY;
                float fall = Mathf.Min(settings.fallSpeed, settings.fallStartSpeed + settings.fallAcceleration * PhaseElapsed);
                if (hasFloor)
                {
                    float remaining = tipY - (floorY - settings.embedDepth);
                    if (remaining <= .01f)
                    {
                        Plant();
                        break;
                    }
                    fall = Mathf.Min(fall, remaining / dt);
                }
                PeakFallSpeed = Mathf.Max(PeakFallSpeed, fall);
                SweepFall(tipY, tipY - fall * dt);
                controller.Velocity = new Vector2(0f, -fall);
                // 몸이 먼저 바닥에 닿았거나(칼끝 아래 바닥이 더 낮음) 바닥이 없어 시간이 지나면 그 자리에서 꽂는다.
                if ((controller.IsGrounded && PhaseElapsed > dt * 1.5f) || PhaseElapsed >= settings.fallTimeout) Plant();
                break;
            }
            case PlungePhase.Planted:
                controller.Velocity = Vector2.zero;
                break;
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
        EnterPhase(PlungePhase.Fall);
        RaycastMotor2D.InvalidateAttackQuerySync();
        RaycastMotor2D.PrepareAttackQueries();
        // 큰 검 칼끝 바로 아래 바닥(손 x에서 수직 광선)을 꽂을 자리로 잡는다.
        float handX = transform.position.x + PlungeHand.x * face;
        var floor = controller.Motor.RaycastEnvironment(new Vector2(handX, transform.position.y), Vector2.down, settings.floorSearchDistance);
        hasFloor = floor.collider != null && floor.normal.y > .5f;
        floorY = hasFloor ? floor.point.y : float.NegativeInfinity;
        controller.Velocity = new Vector2(0f, -settings.fallStartSpeed);
    }

    private void Plant()
    {
        EnterPhase(PlungePhase.Planted);
        controller.Velocity = Vector2.zero;
        ReturnPreviews();
        Plants++;
        float ground = hasFloor ? floorY : transform.position.y + TipOffsetY + settings.embedDepth;
        LastImpactPoint = new Vector2(transform.position.x, ground);
        // 작은 검은 꽂힌 월드 자리에 남는다(회수 때 몸이 내려와도 제자리).
        float pivotY = rig.CoreRestWorld.y + TipLocalY + rig.SideReach;
        for (int i = 0; i < planted.Length; i++)
            planted[i] = new Vector2(transform.position.x + FormationX(i) * face, pivotY);
        ImpactSweep(ground);
        // 대열 양 끝에서 바닥을 따라 바깥으로 충격파가 퍼진다(바닥이 있을 때).
        if (hasFloor)
        {
            float half = FormationHalfWidth;
            wave.Launch(controller.Motor, LastImpactPoint, face, half + settings.waveDistance, half + settings.waveDistance, half,
                settings.waveStartSpeed, settings.waveAcceleration, settings.waveMaxSpeed, settings.waveHeight, settings.waveProbeStep);
            if (waveVisual != null) waveVisual.Play(wave);
        }
        FencerMotion.Play(feedbackPlayer, settings.impactFeedback, LastImpactPoint, face, controller);
        impactClock = Time.time;
        rumble.Set(settings.impactRumble, LastImpactPoint);
        PeakImpactRumble = Mathf.Max(PeakImpactRumble, rumble.Level);
    }

    // 떨어지는 칼 대열이 이번 고정 틱에 지나간 띠(대열 폭 × 칼끝에서 bladeHitHeight 위까지)를 판정한다.
    private void SweepFall(float fromTipY, float toTipY)
    {
        float damage = settings.plungeDamageInfo.damage;
        if (!controller.CanDealContactDamage || damage <= 0f) return;
        float half = FormationHalfWidth + settings.bladeHitMargin;
        float bottom = Mathf.Min(fromTipY, toTipY), top = Mathf.Max(fromTipY, toTipY) + settings.bladeHitHeight;
        FallHits += Hit(new Vector2(transform.position.x, (bottom + top) * .5f), new Vector2(half * 2f, top - bottom), damage);
    }

    // 꽂힌 순간 대열 폭 전체를 바닥 위 낮은 상자로 판정한다(칼 사이에 서 있어도 충격을 받는다).
    private void ImpactSweep(float ground)
    {
        float damage = settings.plungeDamageInfo.damage;
        if (!controller.CanDealContactDamage || damage <= 0f) return;
        float half = FormationHalfWidth + settings.impactMargin;
        ImpactHits += Hit(new Vector2(transform.position.x, ground + settings.impactHeight * .5f), new Vector2(half * 2f, settings.impactHeight), damage);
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

    // 자세(Update): 상승 — 웅크림을 펴고 손을 높이 들어 칼을 세운다, 기 모으기·낙하 — 칼끝을 아래로 돌리고 작은 검 대열을 세운다,
    // 꽂힘 — 잠깐 멈췄다가 반동으로 내려앉았다 돌아오며, 작은 검은 꽂힌 자리에 둔다.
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
            case PlungePhase.Fall:
            {
                float k = Phase == PlungePhase.Fall ? 1f : Ease(PhaseElapsed / settings.formTime);
                var pose = HeavyFencerPose.Blend(settings.risePose, settings.plungePose, k, k, k);
                if (Phase == PlungePhase.Aim)
                {
                    // 기를 모은다: 대열이 선 뒤 칼끝이 점점 세게 떨리고 화면 떨림이 커진다.
                    float charge = Mathf.Clamp01((PhaseElapsed - settings.formTime) / Mathf.Max(.01f, settings.aimTime - settings.formTime));
                    float wobble = PhaseElapsed * Mathf.PI * 2f * settings.trembleFrequency;
                    pose.handYaw += settings.trembleDegrees * charge * Mathf.Sin(wobble);
                    pose.bladeSwing += settings.trembleDegrees * .6f * charge * Mathf.Sin(wobble * 1.37f + 1.1f);
                    rumble.Set(settings.chargeRumble * charge * charge, transform.position);
                    PeakChargeRumble = Mathf.Max(PeakChargeRumble, rumble.Level);
                }
                pose.Apply(rig);
                lastPose = pose;
                float pivotY = TipLocalY + rig.SideReach;
                for (int i = 0; i < rig.SideCount; i++) rig.SetSideOverride(i, new Vector2(FormationX(i), pivotY), 180f, k, true);
                rig.JetBoost = Phase == PlungePhase.Fall ? 0f : 1f;
                break;
            }
            case PlungePhase.Planted:
            {
                UpdateImpactRumble();
                var pose = settings.plungePose;
                // 꽂힌 순간 잠깐 멈췄다가 몸이 반동으로 내려앉았다 돌아온다(칼에 받친 무게).
                float k = Mathf.Clamp01((PhaseElapsed - settings.hitStopTime) / Mathf.Max(.01f, settings.holdTime));
                float sink = settings.recoilSink * Mathf.Sin(Mathf.Min(1f, k * 1.6f) * Mathf.PI);
                pose.bodyOffset.y -= sink;
                pose.Apply(rig);
                // 손은 꽂은 칼 자루에 둔다(몸만 내려앉고 팔이 펴지며 받는다) — 칼끝은 박힌 깊이 그대로다.
                rig.HandTarget3D += Vector3.up * sink;
                lastPose = pose;
                for (int i = 0; i < planted.Length; i++) rig.SetSideOverrideWorld(i, planted[i], 1f, true);
                rig.JetBoost = 0f;
                break;
            }
        }
    }

    protected override bool CanFinishExecute(float elapsed) => Phase == PlungePhase.Planted && PhaseElapsed >= settings.hitStopTime + settings.holdTime;

    // 꽂힌 뒤 큰 화면 떨림이 잦아든다(제곱으로 줄어듦).
    private void UpdateImpactRumble()
    {
        if (impactClock < 0f) return;
        float k = Mathf.Clamp01((Time.time - impactClock) / settings.rumbleDecayTime);
        rumble.Set(settings.impactRumble * (1f - k) * (1f - k), LastImpactPoint);
        if (k >= 1f) impactClock = -1f;
    }

    protected override void OnRecoverStart()
    {
        ReturnPreviews();
        Phase = PlungePhase.None;
        controller.Velocity = Vector2.zero;
        controller.GravityOn = savedGravityOn;
        // 손 직접 지정·3D 칼을 풀어 기본 자세로 부드럽게 돌아간다(손은 기본 자리로, 큰 검은 기본 각도로 스프링 복귀).
        // 박힘 허용(FloorGuardEmbed)은 작은 검을 뽑는 동안(OnRecover) 0으로 줄여 바닥 보호가 박힌 큰 검을 한 프레임에 들어 올리지 않게 한다.
        rig.HandDirect = false;
        rig.Blade3D = false;
        rig.BladeDirect = false;
        rig.BladeTarget = rig.RestBladeAngle;
        rig.ArmTarget = 0f;
        rig.HoverScale = 1f;
        rig.LeanScale = 1f;
        rig.ExtraLean = 0f;
        recoverOffset = rig.BodyOffset;
    }

    protected override void OnRecover(float t)
    {
        UpdateImpactRumble();
        float k = Mathf.Clamp01(t / Mathf.Max(.01f, data.recoverTime));
        // 작은 검: 꽂힌 자리에서 뽑아 올린 뒤(앞 40%) 공전으로 돌아간다.
        float pull = Ease(k / .4f);
        rig.FloorGuardEmbed = PlantGuardEmbed * (1f - pull);
        float release = Ease((k - .3f) / .6f);
        for (int i = 0; i < planted.Length; i++)
            rig.SetSideOverrideWorld(i, planted[i] + Vector2.up * (settings.pullHeight * pull), 1f - release, release < .5f);
        rig.OrbitSpeed = Mathf.Lerp(settings.executeOrbitSpeed, 150f, k);
        rig.BodyOffset = Vector2.Lerp(recoverOffset, Vector2.zero, k);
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
            SpawnPreviews();
            FencerMotion.Play(feedbackPlayer, settings.chargeFeedback, rig.HandWorld, face, controller);
        }
    }

    // 큰 검(0)과 작은 검(1~) 칼끝 자리: 서는 중이어도 꽂힐 자리를 가리킨다.
    private Vector2 PreviewOrigin(int index)
        => rig.ModelPoint(new Vector2(index == 0 ? PlungeHand.x : FormationX(index - 1), TipLocalY));

    private void SpawnPreviews()
    {
        ReturnPreviews();
        if (settings.previewLinePrefab == null || WorldEntityPool.Instance == null) return;
        int count = 1 + rig.SideCount;
        for (int i = 0; i < count; i++)
        {
            Vector2 origin = PreviewOrigin(i);
            var line = WorldEntityPool.Instance.Spawn(settings.previewLinePrefab, origin, Quaternion.identity);
            if (line == null) continue;
            // 수명은 꽂힘·중단에서 직접 관리한다. 낙하 중에도 예고선이 바닥을 가리킨다.
            line.Show(origin, Vector2.down, settings.floorSearchDistance, settings.previewWidth, settings.previewBlockMask, settings.previewColor, 0f);
            previews.Add(line);
        }
    }

    private void LateUpdate()
    {
        if (previews.Count == 0 || rig == null) return;
        float remaining = Phase == PlungePhase.Aim ? Mathf.Max(0f, settings.aimTime - PhaseElapsed) : 0f;
        for (int i = 0; i < previews.Count; i++)
        {
            var line = previews[i];
            if (line == null) continue;
            line.SetOrigin(PreviewOrigin(i));
            line.SetDirection(Vector2.down);
            line.UpdatePreviewVisual(remaining, settings.aimTime);
        }
    }

    private void ReturnPreviews()
    {
        foreach (var line in previews)
            if (line != null) line.ForceReturnToPool();
        previews.Clear();
    }

    protected override void OnStop()
    {
        bool paused = brain != null && brain.IsPaused;
        ReleaseMovement();
        if (rig != null) rig.ResetPose();
        if (combo != null) combo.StepFinished(this, paused);
    }

    private void OnDisable()
    {
        ReleaseMovement();
        wave.Stop();
        if (waveVisual != null) waveVisual.StopAll();
    }

    private void ReleaseMovement()
    {
        ReturnPreviews();
        rumble.Stop();
        impactClock = -1f;
        Phase = PlungePhase.None;
        if (!ownsMovement || controller == null) return;
        controller.GravityOn = savedGravityOn;
        controller.IgnoreExternalForces = savedIgnoreExternalForces;
        controller.externalForce = Vector2.zero;
        controller.Velocity = Vector2.zero;
        ownsMovement = false;
    }
}
