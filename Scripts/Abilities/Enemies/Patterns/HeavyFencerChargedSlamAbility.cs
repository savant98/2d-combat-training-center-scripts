using System.Collections.Generic;
using UnityEngine;

// HeavyFencer(헤비 펜서) 기 모아 내려찍기(2026-12-04 사용자 요청, 2차 — 기 모으는 시간을 늘리고 충격파 범위·효과·진동·소리를 키움).
// 준비: 플레이어를 보고(이 방향은 끝까지 바꾸지 않는다) 손을 머리 위로 들며 큰 검을 등 뒤로 젖히고(두 관절 IK 팔) 추진기를 뿜으며 뛰어오른다.
//   뛰는 높이는 raisePose 몸 오프셋 y이고 몸 위 천장 아래(jumpCeilingMargin)까지로 줄인다(표시 몸·피격 상자가 함께 오르고 모터는 바닥에 있다).
//   그 자세로 기를 모은다: 작은 검이 빨라지고 큰 검에 기가 모이는 입자(chargeParticles)가 돌며, 칼끝이 점점 세게 떨리고
//   계속 이어지는 화면 떨림(EnemyHeldRumble)이 0에서 커진다.
//   5차(2026-12-05 사용자 요청 — 점프를 더 높게, 플레이어 x를 약간 추적, 방향은 바꾸지 않음, 최대 돌진 찌르기의 절반, 최고 속도는 Player 기본 이동
//   속도보다 20% 느리게): 뛰어오른 순간부터 칼끝이 바닥에 닿을 때까지 플레이어가 앞 stopDistance에 오도록 x를 따라간다. 시작 자리에서
//   trackMaxDistance까지, 최고 속도 = Player 기본 이동 속도 × trackPlayerSpeedRatio, 벽·발판 끝 앞에서는 멈춘다(FencerMotion.WalkTowards).
// 실행: 손이 먼저 앞으로 나가고 칼이 늦게 따라오며 머리 위를 넘겨 앞 아래로 점점 빨라지게 내려친다(궤적은 FencerSlashRibbon).
//   몸은 뛰어오른 자리에서 앞으로 내밀며 내려앉는다. 칼끝이 바닥에 닿으면
//   (FencerRig 바닥 보호가 칼을 바닥에서 멈춘 순간) 폭발한다: 폭발 효과·큰 진동(impactFeedback), 폭발 반지름 안 Player를 모터
//   OverlapAttackCircle로 맞히고, 바닥을 따라 양옆으로 충격파(HeavyFencerShockwave — 느리게 출발해 가속, 벽·발판 끝에서 사라짐)가 퍼진다
//   (4차에 지웠다가 5차 사용자 요청으로 되살림, 앞뒤 거리가 같다). 칼날·폭발·충격파를 합쳐 Player는 한 번만 맞는다.
//   충돌 순간 hitStopTime 동안 자세가 멈추고, 큰 화면 떨림이 잦아들며 이어진다.
//   칼끝은 바닥에 조금 박힌 채(FencerRig.FloorGuardEmbed) holdTime 동안 머물고, 반동으로 몸이 튀었다 가라앉는다.
//   칼끝이 바닥에 닿지 않으면(낭떠러지 앞) 다 내려친 칼끝에서 터진다(충격파 없음).
// 회수: 칼을 뽑아 앞 위로 들어 기본 자세로 세운다.
// 이동은 controller.Velocity만 바꾸고, 지형·판정 질의는 모터만 쓴다. 준비부터 회수까지 넉백을 무시한다.
public sealed class HeavyFencerChargedSlamAbility : AiAbility
{
    [SerializeField] private FencerRig rig;
    [Tooltip("기를 모을 때 켜는 입자입니다(큰 검에 붙은 자식).")]
    [SerializeField] private ParticleSystem chargeParticles;

    private HeavyFencerChargedSlamDataSO settings;
    private FencerComboRunner combo;
    private readonly HashSet<PlayerHealth> struck = new();
    private readonly Collider2D[] hits = new Collider2D[8];
    private readonly List<Collider2D> blastHits = new(8);
    private readonly HeavyFencerShockwave wave = new();
    private readonly EnemyHeldRumble rumble = new();
    private HeavyFencerShockwaveVisual waveVisual;
    private MoveAbility playerMove;
    private ContactFilter2D playerFilter;
    private LayerMask playerLayer;
    private int face;
    private float startX, impactTime = -1f, impactClock = -1f, lastK, hitStopUntil, timeShift, jumpLift;
    private bool trail;
    private HeavyFencerPose startPose, lastPose, recoverPose, restPose, slamFrom;
    // 0 준비, 1 내려치기, 2 박힘, 3 회수
    private int stage;

    public int Stage => stage;
    public bool Impacted => impactTime >= 0f;
    /// <summary>칼끝이 바닥에 닿은(또는 다 내려친) 시각(실행 시작 기준, 초). 아직이면 -1.</summary>
    public float ImpactTime => impactTime;
    /// <summary>마지막 폭발 자리(월드). 바닥에 닿았으면 칼끝 아래 바닥 점, 아니면 칼끝.</summary>
    public Vector2 LastImpactPoint { get; private set; }
    /// <summary>마지막 폭발이 바닥에서 일어났는지(false면 칼끝에서 공중 폭발 — 충격파 없음).</summary>
    public bool ImpactOnFloor { get; private set; }
    /// <summary>검증용: 이번에 뛰어오른 높이(칸, 천장으로 줄었으면 그만큼), 따라간 거리(시작 자리 기준 부호 있음 — 바라보는 쪽 +)와 가장 빠른 속도(칸/초).</summary>
    public float JumpLift => jumpLift;
    public float Tracked => (transform.position.x - startX) * face;
    public float PeakTrackSpeed { get; private set; }
    public int Facing => face;
    public int BladeHits { get; private set; }
    public int ExplosionHits { get; private set; }
    public int Explosions { get; private set; }
    /// <summary>검증용: 충격파(판정)와 표시 개체, 지금 걸린 계속 이어지는 화면 떨림 세기.</summary>
    public HeavyFencerShockwave Wave => wave;
    public HeavyFencerShockwaveVisual WaveVisual => waveVisual;
    public float RumbleLevel => rumble.Level;
    public float PeakChargeRumble { get; private set; }
    public float PeakImpactRumble { get; private set; }
    public override bool IsBodyAttackActive => false;

    private void Awake()
    {
        settings = (HeavyFencerChargedSlamDataSO)data;
        if (rig == null) rig = GetComponent<FencerRig>();
        combo = GetComponent<FencerComboRunner>();
        playerLayer = LayerMask.GetMask("Player");
        playerFilter.SetLayerMask(playerLayer);
        playerFilter.useTriggers = true;
    }

    private void OnDisable()
    {
        Cleanup();
        wave.Stop();
        if (waveVisual != null) waveVisual.StopAll();
    }

    private void OnDestroy()
    {
        rumble.Stop();
        if (waveVisual != null) Destroy(waveVisual.gameObject);
    }

    // 충격파 표시는 개체마다 한 번 만들어 두고 다시 쓴다.
    private void EnsureVisual()
    {
        if (waveVisual != null || settings == null || settings.shockwaveVisualPrefab == null) return;
        waveVisual = Instantiate(settings.shockwaveVisualPrefab);
        waveVisual.name = name + "_Shockwave";
    }

    protected override void OnWindupStart()
    {
        if (rig == null)
        {
            StopAbility();
            return;
        }
        EnsureVisual();
        face = FencerMotion.FacePlayer(controller);
        controller.IgnoreExternalForces = true;
        var player = GameManager.Instance != null ? GameManager.Instance.Player : null;
        playerMove = player != null ? player.GetComponent<MoveAbility>() : null;
        startX = transform.position.x;
        PeakTrackSpeed = 0f;
        jumpLift = JumpRoom(settings.raisePose.bodyOffset.y);
        startPose = HeavyFencerPose.Current(rig);
        startPose.handYaw = HeavyFencerPose.NearestYaw(startPose.handYaw, settings.raisePose.handYaw);
        rig.ResetPose();
        rig.LeanScale = settings.leanScale;
        rig.OrbitSpeed = settings.chargeOrbitSpeed;
        startPose.Apply(rig);
        lastPose = startPose;
        struck.Clear();
        stage = 0;
        impactTime = impactClock = -1f;
        hitStopUntil = -1f;
        timeShift = lastK = 0f;
        trail = false;
        BladeHits = ExplosionHits = Explosions = 0;
        PeakChargeRumble = PeakImpactRumble = 0f;
        ImpactOnFloor = false;
        LastImpactPoint = Vector2.zero;
        rumble.Stop();
        if (chargeParticles != null)
        {
            chargeParticles.Clear(true);
            chargeParticles.Play(true);
        }
        FencerMotion.Play(feedbackPlayer, settings.chargeFeedback, rig.HandWorld, face, controller);
    }

    protected override void OnWindup(float t)
    {
        float raise = Mathf.Clamp(settings.raiseTime, .05f, Mathf.Max(.05f, data.windupTime));
        float k = Mathf.Clamp01(t / raise);
        // 바라보는 방향은 시작 때 정한 그대로다(5차 — 플레이어가 뒤로 넘어가도 돌아서지 않는다).
        var pose = HeavyFencerPose.Blend(startPose, settings.raisePose, Ease(k), Ease(Late(k, .2f)), Ease(k));
        // 뛰어오름은 처음에 빠르고 끝에서 멈추듯 느려진다(추진기로 뛰어오른다). 높이는 천장으로 줄었을 수 있다.
        pose.bodyOffset.y = Mathf.Lerp(startPose.bodyOffset.y, jumpLift, OutQuad(k));
        float hold = t > raise ? Mathf.Clamp01((t - raise) / Mathf.Max(.01f, data.windupTime - raise)) : 0f;
        if (hold > 0f)
        {
            // 기가 차오른다: 칼끝이 점점 세게 떨리고 몸이 조금 더 떠오르며, 화면 떨림이 커진다.
            float tremble = settings.trembleDegrees * hold * Mathf.Sin(t * Mathf.PI * 2f * settings.trembleFrequency);
            pose.bladeSwing += tremble;
            pose.handPitch += tremble * .3f;
            pose.bodyOffset.y += .1f * hold;
            float level = settings.chargeRumble * hold * hold;
            rumble.Set(level, transform.position);
            PeakChargeRumble = Mathf.Max(PeakChargeRumble, rumble.Level);
        }
        pose.Apply(rig);
        lastPose = pose;
        rig.JetBoost = settings.chargeJetBoost * Ease(k) * (1f + .6f * hold);
        // 뛰어오르는 동안 따라가는 속도를 0에서 최고로 올린다.
        Track(Ease(k));
    }

    // 뛰는 높이(칸): 몸(모터 상자) 위 천장까지 jumpCeilingMargin을 남긴다(천장이 없으면 그대로).
    private float JumpRoom(float wanted)
    {
        if (wanted <= 0f || controller.Motor == null) return Mathf.Max(0f, wanted);
        var box = GetComponent<BoxCollider2D>();
        float top = box != null ? box.bounds.max.y : transform.position.y;
        var ceiling = controller.Motor.RaycastEnvironment(new Vector2(transform.position.x, top), Vector2.up, wanted + settings.jumpCeilingMargin);
        return ceiling.collider != null ? Mathf.Clamp(ceiling.distance - settings.jumpCeilingMargin, 0f, wanted) : wanted;
    }

    // 플레이어가 앞 stopDistance에 오도록 x를 따라간다(바라보는 방향 고정). 시작 자리에서 trackMaxDistance 안, 최고 속도 = Player 기본 이동 속도 × 비율,
    // 남은 거리 안에서 멈출 수 있게 줄인다. 벽·발판 끝 쪽으로는 움직이지 않는다(공중에서는 감속만). ramp(0~1)는 최고 속도 배율이다.
    private void Track(float ramp)
    {
        float desired = 0f;
        float offset = FencerMotion.PlayerOffsetX(controller);
        float maxSpeed = TrackSpeed * Mathf.Clamp01(ramp);
        if (!float.IsNaN(offset) && settings.trackMaxDistance > 0f && maxSpeed > 0f)
        {
            float moved = transform.position.x - startX;
            float goal = offset - face * settings.stopDistance;
            goal = Mathf.Clamp(moved + goal, -settings.trackMaxDistance, settings.trackMaxDistance) - moved;
            if (Mathf.Abs(goal) > .02f)
                desired = Mathf.Sign(goal) * Mathf.Min(maxSpeed, Mathf.Sqrt(2f * settings.trackAcceleration * Mathf.Abs(goal)));
        }
        FencerMotion.WalkTowards(controller, desired, settings.trackAcceleration, settings.ledgeLookAhead, settings.ledgeCheckDepth, settings.trackWallDistance);
        PeakTrackSpeed = Mathf.Max(PeakTrackSpeed, Mathf.Abs(controller.Velocity.x));
    }

    /// <summary>따라가는 최고 속도(칸/초) = Player 기본 이동 속도 × trackPlayerSpeedRatio.</summary>
    public float TrackSpeed => (playerMove != null ? playerMove.MoveSpeed : settings.trackFallbackPlayerSpeed) * settings.trackPlayerSpeedRatio;

    protected override void OnExecuteStart()
    {
        stage = 1;
        lastK = 0f;
        rumble.Stop();
        // 내려치기는 기를 모으며 버틴 마지막 자세(조금 더 떠오름·떨림 포함)에서 출발한다(첫 프레임에 몸이 내려앉아 튀지 않게).
        slamFrom = lastPose;
        lastPose.Apply(rig);
        rig.JetBoost = 0f;
        rig.OrbitSpeed = settings.executeOrbitSpeed;
        rig.FloorGuardEmbed = settings.embedDepth;
        rig.ApplyPose();
        if (chargeParticles != null) chargeParticles.Stop(true, ParticleSystemStopBehavior.StopEmitting);
        // 내려치는 동안에도 칼끝이 바닥에 닿을 때까지 따라간다.
        Track(1f);
    }

    // 내려치는 시각 비율 k의 자세: 손이 먼저 앞으로 나가고, 칼은 늦게 출발해 점점 빨라지며 따라잡는다(무거운 칼이 떨어지듯).
    private HeavyFencerPose SlamPose(float k)
        => HeavyFencerPose.Blend(slamFrom, settings.impactPose, Ease(Early(k, .12f)), InQuad(Late(k, .05f)), OutQuad(k));

    protected override void OnExecute(float t)
    {
        if (stage == 1)
        {
            float k = Mathf.Clamp01(t / settings.slamTime);
            var pose = SlamPose(k);
            pose.Apply(rig);
            Track(1f);
            rig.ApplyPose();
            lastPose = pose;
            UpdateTrail();
            Sweep(lastK, k);
            lastK = k;
            // 바닥 보호가 칼을 들었다 = 칼끝이 바닥에 닿았다. 바닥이 없으면 다 내려쳤을 때 터진다.
            if (rig.FloorGuardLift > .5f || k >= 1f) Impact(t);
            return;
        }
        UpdateImpactRumble();
        // 충돌 순간 잠깐 자세를 멈춘다(무거운 충돌). 멈춘 만큼 박힘 시간을 미룬다.
        if (Time.time < hitStopUntil)
        {
            timeShift += Time.deltaTime;
            controller.Velocity.x = 0f;
            return;
        }
        // 박힘: 칼끝을 바닥에 둔 채(바닥 보호가 칼을 바닥에 걸친다) 반동으로 몸이 살짝 튀었다 가라앉는다.
        float h = Mathf.Clamp01((t - timeShift - impactTime) / Mathf.Max(.01f, settings.holdTime));
        float rise = settings.recoilRise * Mathf.Sin(Mathf.Min(1f, h * 2f) * Mathf.PI);
        var held = settings.impactPose;
        held.bodyOffset += Vector2.up * rise;
        held.Apply(rig);
        // 손은 월드 자리에 둔다(몸만 튀고 팔꿈치가 굽혀 받는다) — 박힌 칼끝이 몸을 따라 바닥에서 빠지지 않는다.
        rig.HandTarget3D -= Vector3.up * rise;
        lastPose = held;
        controller.Velocity.x = Mathf.MoveTowards(controller.Velocity.x, 0f, 60f * Time.deltaTime);
        rig.ApplyPose();
    }

    protected override bool CanFinishExecute(float elapsed)
        => Impacted && Time.time >= hitStopUntil && elapsed - timeShift >= Mathf.Max(data.executeTime, impactTime + settings.holdTime);

    // 충격파 판정은 고정 틱마다(렌더 프레임률과 무관). 패턴이 끝난 뒤에도 다 퍼질 때까지 이어진다.
    private void FixedUpdate()
    {
        if (!wave.Active || brain != null && brain.IsPaused) return;
        wave.Step(controller, playerLayer, settings.waveDamage.damage, struck);
    }

    // 칼이 등 뒤에서 넘어와 앞쪽으로 오기 시작하면(trailForwardFrom) 궤적을 켜고 휘두르는 소리를 낸다.
    private void UpdateTrail()
    {
        if (trail || FencerRig.BladeLocalDirection(rig.BladeAngle).x < settings.trailForwardFrom) return;
        trail = true;
        rig.BeginSwing();
        FencerMotion.Play(feedbackPlayer, settings.swingFeedback, BladeMiddle(), face, controller);
    }

    // 칼끝이 바닥에 닿았다(또는 다 내려쳤다). 폭발 효과·진동·판정과 바닥 충격파(양옆)를 한 번 낸다.
    private void Impact(float t)
    {
        stage = 2;
        impactTime = t;
        impactClock = Time.time;
        hitStopUntil = Time.time + settings.hitStopTime;
        rig.ClearTravelLimit();
        rig.EndSwing(.3f);
        trail = false;
        controller.Velocity.x = 0f;
        Vector2 tip = rig.BladeTipWorld;
        Vector2 point = tip;
        ImpactOnFloor = false;
        if (controller.Motor != null)
        {
            // 칼끝 바로 아래(박힘 깊이 + 여유 안)의 바닥면을 폭발 자리로 쓴다.
            var floor = controller.Motor.RaycastEnvironment(tip + Vector2.up * .5f, Vector2.down, .8f + settings.embedDepth);
            if (floor.collider != null && floor.normal.y > .5f)
            {
                point = floor.point;
                ImpactOnFloor = true;
            }
        }
        LastImpactPoint = point;
        Explosions++;
        Explode(point);
        if (ImpactOnFloor && controller.Motor != null)
        {
            wave.Launch(controller.Motor, point, face, settings.waveForwardDistance, settings.waveBackDistance, 0f,
                settings.waveStartSpeed, settings.waveAcceleration, settings.waveMaxSpeed, settings.waveHeight, settings.waveProbeStep);
            if (waveVisual != null) waveVisual.Play(wave);
        }
        FencerMotion.Play(feedbackPlayer, settings.impactFeedback, point, face, controller);
        FencerMotion.Play(feedbackPlayer, settings.impactAccentFeedback, point, face, controller);
        rumble.Set(settings.impactRumble, point);
        PeakImpactRumble = Mathf.Max(PeakImpactRumble, rumble.Level);
    }

    // 충돌 뒤 큰 화면 떨림이 잦아든다(제곱으로 줄어듦).
    private void UpdateImpactRumble()
    {
        if (impactClock < 0f) return;
        float k = Mathf.Clamp01((Time.time - impactClock) / settings.rumbleDecayTime);
        rumble.Set(settings.impactRumble * (1f - k) * (1f - k), LastImpactPoint);
        if (k >= 1f) impactClock = -1f;
    }

    private void Explode(Vector2 point)
    {
        float damage = settings.explosionDamageInfo.damage;
        if (controller.Motor == null || !controller.CanDealContactDamage || damage <= 0f) return;
        RaycastMotor2D.InvalidateAttackQuerySync();
        blastHits.Clear();
        controller.Motor.OverlapAttackCircle(point + Vector2.up * settings.explosionCenterHeight, settings.explosionRadius, playerFilter, blastHits);
        foreach (var hit in blastHits)
        {
            var health = hit != null ? hit.GetComponentInParent<PlayerHealth>() : null;
            if (health == null || !struck.Add(health)) continue;
            controller.RequestTouchDamage(health, damage, false);
            ExplosionHits++;
        }
    }

    // 지난 판정 이후의 시각 비율을 나눠, 각 자세에서 보이는 칼날을 한 상자로 덮는다(칼이 앞쪽을 가리킬 때만).
    private void Sweep(float fromK, float toK)
    {
        float damage = settings.slamDamageInfo.damage;
        if (toK <= fromK || controller.Motor == null || !controller.CanDealContactDamage || damage <= 0f) return;
        var a = SlamPose(fromK);
        var b = SlamPose(toK);
        float span = Mathf.Max(Mathf.Abs(b.bladeSwing - a.bladeSwing) * 1.2f, Mathf.Abs(b.handPitch - a.handPitch), 1f);
        int steps = Mathf.Clamp(Mathf.CeilToInt(span / settings.hitStepDegrees), 1, 64);
        RaycastMotor2D.InvalidateAttackQuerySync();
        for (int i = 1; i <= steps; i++)
        {
            var pose = SlamPose(Mathf.Lerp(fromK, toK, (float)i / steps));
            pose.BladeBox(rig, settings.hitInner, settings.hitReach, settings.hitThickness, out Vector2 center, out Vector2 size, out float angle,
                out Vector2 direction);
            if (direction.x < 0f) continue;
            int count = controller.Motor.OverlapAttackBox(center, size, angle, hits, playerLayer);
            for (int h = 0; h < count; h++)
            {
                var health = hits[h] != null ? hits[h].GetComponentInParent<PlayerHealth>() : null;
                if (health == null || !struck.Add(health)) continue;
                controller.RequestTouchDamage(health, damage, false);
                BladeHits++;
            }
        }
    }

    private Vector2 BladeMiddle() => rig.BladePoint(rig.BladeAngle, rig.BladeReach * rig.BladeLength * .6f);

    protected override void OnRecoverStart()
    {
        stage = 3;
        if (rig.SwingEmitting) rig.EndSwing(.2f);
        rig.ClearTravelLimit();
        rig.FloorGuardEmbed = 0f;
        // 칼을 뽑아 앞 위로(면 각도가 줄어드는 쪽) 들어 기본 각도로 세운다. 손은 가까운 쪽으로 돈다.
        recoverPose = lastPose;
        restPose = HeavyFencerPose.Rest(rig);
        while (restPose.bladeSwing > recoverPose.bladeSwing) restPose.bladeSwing -= 360f;
        while (restPose.bladeSwing < recoverPose.bladeSwing - 360f) restPose.bladeSwing += 360f;
        recoverPose.handYaw = HeavyFencerPose.NearestYaw(recoverPose.handYaw, restPose.handYaw);
    }

    protected override void OnRecover(float t)
    {
        UpdateImpactRumble();
        float k = Mathf.Clamp01(t / Mathf.Max(.01f, data.recoverTime));
        var pose = HeavyFencerPose.Blend(recoverPose, restPose, Ease(Early(k, .2f)), Ease(Late(k, .1f)), Ease(k));
        pose.Apply(rig);
        lastPose = pose;
        rig.OrbitSpeed = Mathf.Lerp(settings.executeOrbitSpeed, 150f, Ease(k));
        controller.Velocity.x = Mathf.MoveTowards(controller.Velocity.x, 0f, 30f * Time.deltaTime);
    }

    protected override void OnStop()
    {
        bool paused = brain != null && brain.IsPaused;
        Cleanup();
        if (paused) controller.Velocity = Vector2.zero;
        if (combo != null) combo.StepFinished(this, paused);
    }

    private void Cleanup()
    {
        stage = 0;
        trail = false;
        impactClock = -1f;
        rumble.Stop();
        if (chargeParticles != null) chargeParticles.Stop(true, ParticleSystemStopBehavior.StopEmitting);
        if (rig != null) rig.ResetPose();
        if (controller != null) controller.IgnoreExternalForces = false;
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

    private static float InQuad(float k)
    {
        k = Mathf.Clamp01(k);
        return k * k;
    }

    private static float Early(float k, float d) => Mathf.Clamp01(k / Mathf.Max(.01f, 1f - d));
    private static float Late(float k, float d) => Mathf.Clamp01((k - d) / Mathf.Max(.01f, 1f - d));
}
