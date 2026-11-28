using System;
using System.Collections.Generic;
using Unity.Cinemachine;
using UnityEngine;

// 파이오니어 땅속 습격(2페이즈 진입 패턴, 2026-11-29 다시 만듦: 3번 연속·모래·울림·소리).
// 준비: 플레이어 쪽을 보고 드릴을 아래로 꺾어 바닥을 뚫으며 앞을 숙인 채 차체째 땅속으로 들어간다. 모래 분수를 크게 뿜고 화면이 울린다.
//       절반쯤 들어가면 피격 판정을 끄고 무적이 된다.
// 실행: 아래를 breaches번 되풀이한다.
//       땅속 이동(모터 Collider는 바닥 위 그대로, 모래 물결·울림) → 비스듬히 세운 드릴 끝을 바닥 위로 내밀며 바닥이 부풀어 모래를 뿜는 예고
//       → 드릴부터 사선으로 솟구쳐 포물선(자세가 비행 방향을 따르고 몸에서 모래가 쏟아짐) → 바닥에 닿으면 그대로 다시 파고들며 모래 파도 충격파.
//       마지막 습격 뒤 잠시 있다가 그 자리에서 바로 선 자세로 올라온다.
// 회수: 착지 흔들림을 가라앉힌다.
// 바닥 아래는 굴착 Mask로 자르며, 비행 중에도 Mask를 켜 두어 솟아오르는 순간과 다시 박히는 순간을 같은 바닥선으로 자른다.
// 몸통 공격은 몸 전체가 바닥선 위에 있는 비행 구간에서만, 충격파는 박힐 때마다 한 번(impactDamageInfo)이다.
public sealed class PioneerBreachDiveAbility : AiAbility
{
    public enum Phase { None, Digging, Travel, Warning, Airborne, Diving, Resurfacing, Done }

    [SerializeField] private PioneerRig rig;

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
    private int travelDir = 1;
    private float launchPitch;
    private float warningDepth, peekDepth;
    private float diveFromDepth;
    private int sprayIndex;
    private readonly Collider2D[] impactHits = new Collider2D[8];
    private readonly HashSet<PlayerHealth> struck = new();
    private LayerMask playerLayer;
    private SoundHandle loopHandle;
    private float loopVolume;
    private float loopFadeStart = -1f;
    private CinemachineImpulseManager.ImpulseEvent rumble;
    private float rumbleLevel;

    public Phase CurrentPhase => phase;
    public bool IsHidden => hidden;
    public float GroundY => groundY;
    public Vector2 LaunchVelocity { get; private set; }
    public bool ImpactDealt { get; private set; }
    public Vector2 ImpactPoint { get; private set; }
    public int StruckCount => struck.Count;
    public int BreachCount { get; private set; }
    public int ImpactCount { get; private set; }
    public bool RumbleActive => rumble != null;

    // 솟아올라 몸 전체가 바닥선 위로 나온 뒤부터 다시 닿을 때까지가 실제 몸통 공격 구간이다.
    public override bool IsBodyAttackActive => State == AbilityState.Execute && phase == Phase.Airborne
        && rig != null && rig.LowestVisualWorldY() > groundY + .02f;

    private void Awake()
    {
        settings = (PioneerBreachDiveDataSO)data;
        if (rig == null) rig = GetComponent<PioneerRig>();
        playerLayer = LayerMask.GetMask("Player");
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
        struck.Clear();
        windupShift = 0f;
        digStarted = false;
        sprayIndex = 0;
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
        nextFeedbackTime = Time.time + settings.swingTime;
    }

    protected override bool CanFinishWindup(float elapsed) => !windupTurning && elapsed >= data.windupTime + windupShift;

    protected override void OnWindup(float t)
    {
        controller.Velocity.x = Mathf.MoveTowards(controller.Velocity.x, 0f, settings.travelAcceleration * Time.deltaTime);
        if (windupTurning)
        {
            if (rig.IsTurning) return;
            windupTurning = false;
            windupShift = t;
            BeginDig();
        }
        t -= windupShift;
        float swing = Smooth(t / settings.swingTime);
        rig.DrillAngle = settings.drillDownAngle * swing;
        float span = Mathf.Max(.01f, data.windupTime - settings.sinkDelay);
        float sink = Mathf.Clamp01((t - settings.sinkDelay) / span);
        float depth = settings.hiddenDepth * sink * sink;
        rig.BurrowDepth = depth;
        rig.Extension = .6f * sink;
        rig.WheelSpinOverride = 2.4f * Mathf.Clamp01(t / settings.sinkDelay);
        rig.Pitch = settings.sinkPitch * Mathf.Clamp01(sink * 2f) + (t >= settings.sinkDelay ? .8f * Mathf.Sin(t * 66f) * (1f - .5f * sink) : 0f);
        if (!hidden && depth >= settings.hiddenDepth * settings.hideRatio) SetHidden(true);
        if (t >= settings.sinkDelay && !digStarted)
        {
            digStarted = true;
            PlayAt(settings.digFeedback, new Vector2(rig.HingeWorld.x, groundY));
        }
        if (t >= settings.swingTime)
        {
            UpdateRumble(settings.digRumble * Mathf.Lerp(.6f, 1f, sink));
            if (Time.time >= nextFeedbackTime)
            {
                nextFeedbackTime = Time.time + settings.digInterval;
                PlayAt(settings.digSprayFeedback, SprayPoint());
            }
        }
    }

    // 파고드는 자리에서 모래를 뿜을 점: 드릴이 바닥에 닿는 앞쪽과 몸이 잠기는 가운데·뒤를 번갈아 쓴다(정해진 순서 — 전역 난수를 쓰지 않는다).
    private Vector2 SprayPoint()
    {
        int facing = controller.Facing >= 0 ? 1 : -1;
        float[] offsets = { 3.6f, 1.2f, 2.6f, -.8f, 4.4f, -2.6f };
        float x = transform.position.x + facing * offsets[sprayIndex % offsets.Length];
        sprayIndex++;
        return new Vector2(x, groundY);
    }

    // ===================== 실행
    protected override void OnExecuteStart()
    {
        SetHidden(true);
        rig.BurrowDepth = settings.hiddenDepth;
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
        phase = Phase.Travel;
        phaseStart = Time.time;
        nextFeedbackTime = Time.time + (BreachCount > 0 ? settings.betweenBreachPause : 0f);
        travelDir = player != null ? (player.position.x >= transform.position.x ? 1 : -1) : controller.Facing;
    }

    protected override void OnExecute(float t)
    {
        UpdateLoop();
        switch (phase)
        {
            case Phase.Travel: UpdateTravel(); break;
            case Phase.Warning: UpdateWarning(); break;
            case Phase.Airborne: UpdateAirborne(); break;
            case Phase.Diving: UpdateDiving(); break;
            case Phase.Resurfacing: UpdateResurfacing(); break;
        }
    }

    // ===================== 땅속 이동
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
        // 플레이어보다 launchLead만큼 지나온 쪽에서 솟구친다(포물선이 플레이어 위를 지난다).
        float targetX = player != null ? player.position.x - travelDir * settings.launchLead : transform.position.x;
        float deltaX = targetX - transform.position.x;
        bool passed = deltaX * travelDir <= 0f;
        bool arrived = Mathf.Abs(deltaX) <= settings.arriveDistance || passed;
        bool ledge = controller.IsGrounded && controller.Motor != null && !controller.Motor.HasFloorAhead(travelDir, .05f, .5f);
        bool timedOut = since >= settings.maxTravelTime;
        if (arrived || timedOut || blocked || ledge)
        {
            BeginWarning();
            return;
        }
        if (controller.Facing != travelDir) controller.FacingUpdate(travelDir);
        float speed = Mathf.Min(settings.travelSpeed, Mathf.Abs(deltaX) * 8f);
        controller.Velocity.x = Mathf.MoveTowards(controller.Velocity.x, travelDir * speed, settings.travelAcceleration * Time.deltaTime);
        UpdateRumble(settings.travelRumble * PlayerGain());
        if (Time.time >= nextFeedbackTime)
        {
            nextFeedbackTime = Time.time + settings.trailInterval;
            // 드릴이 지나가는 앞쪽 땅이 들썩인다.
            PlayAt(settings.trailFeedback, new Vector2(transform.position.x + travelDir * 2.2f, groundY));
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

    // ===================== 예고: 바닥이 부풀며 모래가 뿜어지고, 비스듬히 세운 드릴 끝만 바닥 위로 내민다
    private void BeginWarning()
    {
        controller.Velocity.x = 0f;
        SetWallSubscription(false);
        phase = Phase.Warning;
        phaseStart = Time.time;
        controller.FacingUpdate(travelDir);
        launchPitch = PlanLaunch(out _);
        rig.GroundSnap = false;
        rig.Pivot = PioneerRig.PosePivot.Center;
        rig.Pitch = launchPitch;
        rig.DrillAngle = 0f;
        // 이 자세에서 드릴 끝이 바닥선 바로 아래(0.05칸)·위(0.4칸)에 오는 깊이를 잰다.
        rig.BurrowDepth = 0f;
        rig.ApplyPose();
        float tipAbove = rig.DrillTipWorld.y - groundY;
        warningDepth = Mathf.Max(settings.hiddenDepth, tipAbove + .05f);
        peekDepth = Mathf.Max(0f, tipAbove - .4f);
        rig.BurrowDepth = warningDepth;
        rig.ApplyPose();
        rig.DrillSpinTarget = settings.digSpin * .8f;
        nextFeedbackTime = Time.time;
        PlayAt(settings.warningFeedback, new Vector2(rig.DrillTipWorld.x, groundY));
    }

    private void UpdateWarning()
    {
        controller.Velocity.x = 0f;
        if (!TrackGround()) return;
        float t = Time.time - phaseStart;
        float rise = Mathf.Clamp01(t / (settings.warningTime * .6f));
        rise = 1f - (1f - rise) * (1f - rise);
        rig.BurrowDepth = Mathf.Lerp(warningDepth, peekDepth, rise);
        rig.ApplyPose();
        UpdateRumble(settings.warningRumble * Mathf.Lerp(.5f, 1f, t / settings.warningTime) * PlayerGain());
        if (Time.time >= nextFeedbackTime)
        {
            nextFeedbackTime = Time.time + settings.warningSprayInterval;
            // 드릴 끝이 나오는 자리와 그 앞뒤가 들썩이며 모래가 뿜어진다.
            float x = rig.DrillTipWorld.x + travelDir * (sprayIndex % 3 - 1) * .9f;
            sprayIndex++;
            PlayAt(settings.warningSprayFeedback, new Vector2(x, groundY));
        }
        if (t >= settings.warningTime) Breach();
    }

    // 꼭대기 높이와 착지 거리(지나온 쪽에서 플레이어 너머로 launchLead의 두 배)로 초기 속도를 정한다.
    private float PlanLaunch(out Vector2 velocity)
    {
        float g = Mathf.Max(.01f, -controller.Gravity);
        float vy = Mathf.Sqrt(2f * g * settings.apexHeight);
        float air = 2f * vy / g;
        float vx = Mathf.Min(settings.maxHorizontalSpeed, settings.launchLead * 2f / Mathf.Max(.1f, air));
        velocity = new Vector2(travelDir * vx, vy);
        return Mathf.Atan2(vy, vx) * Mathf.Rad2Deg * settings.pitchFollow;
    }

    private void Breach()
    {
        if (loopHandle != null && loopFadeStart < 0f) loopFadeStart = Time.time;
        StopRumble();
        SetHidden(false);
        PlanLaunch(out var velocity);
        controller.Velocity = velocity;
        LaunchVelocity = velocity;
        BreachCount++;
        phase = Phase.Airborne;
        phaseStart = Time.time;
        leftGround = false;
        diveFromDepth = rig.BurrowDepth;
        rig.DrillSpinTarget = settings.airSpin;
        rig.WheelSpinOverride = settings.airWheelSpin;
        rig.Thrust = .6f;
        nextFeedbackTime = Time.time;
        SetLandedSubscription(true);
        SetWallSubscription(true);
        PlayAt(settings.breachFeedback, new Vector2(transform.position.x + travelDir * 3f, groundY));
    }

    // ===================== 비행: 자세가 속도 방향을 따르고, 몸에서 모래가 쏟아지며, 내려갈 때 같은 바닥선으로 다시 자른다
    private void UpdateAirborne()
    {
        float t = Time.time - phaseStart;
        // 솟아오를 때 남은 깊이를 짧게 풀어 땅에서 빠져나오는 모습을 이어 준다.
        rig.BurrowDepth = diveFromDepth * (1f - Smooth(t / .25f));
        var v = controller.Velocity;
        float target = Mathf.Atan2(v.y, Mathf.Max(.5f, Mathf.Abs(v.x))) * Mathf.Rad2Deg * settings.pitchFollow;
        rig.Pitch = Mathf.Lerp(rig.Pitch, target, 1f - Mathf.Exp(-10f * Time.deltaTime));
        rig.Thrust = v.y > 0f ? .6f : .3f;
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
        if (!controller.IsGrounded) leftGround = true;
        else if ((leftGround || t > 4f) && controller.Velocity.y <= 0f) BeginDive();
        rig.ApplyPose();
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

    // ===================== 다시 박힘: 기울어진 그대로 바닥 아래로 들어가며 모래 파도 충격파를 한 번 낸다
    private void BeginDive()
    {
        if (phase != Phase.Airborne) return;
        SetLandedSubscription(false);
        SetWallSubscription(false);
        controller.Velocity = Vector2.zero;
        groundY = rig.FeetWorldY;
        rig.HoldMaskAt(groundY);
        rig.Thrust = 0f;
        rig.WheelSpinOverride = float.NaN;
        phase = Phase.Diving;
        phaseStart = Time.time;
        diveFromDepth = rig.BurrowDepth;
        SetHidden(true);
        Impact();
    }

    private void Impact()
    {
        ImpactPoint = new Vector2(transform.position.x, groundY);
        ImpactDealt = true;
        ImpactCount++;
        PlayAt(settings.impactFeedback, ImpactPoint);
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
        rig.BurrowDepth = Mathf.Lerp(diveFromDepth, warningDepth, Smooth(t / settings.diveTime));
        rig.HoldMaskAt(groundY);
        if (t < settings.diveTime) return;
        // 남은 습격이 있으면 땅속에 남아 다음 습격으로 이어 간다.
        if (BreachCount < Mathf.Max(1, settings.breaches))
        {
            rig.GroundSnap = true;
            rig.Pivot = PioneerRig.PosePivot.Center;
            rig.Pitch = 0f;
            rig.ClearSideRoom();
            rig.BurrowDepth = settings.hiddenDepth;
            BeginTravel();
            return;
        }
        if (t >= settings.diveTime + settings.resurfaceDelay) BeginResurface();
    }

    // ===================== 다시 올라옴: 바로 선 자세로 그 자리에서 올라온다
    private void BeginResurface()
    {
        phase = Phase.Resurfacing;
        phaseStart = Time.time;
        rig.Pitch = 0f;
        rig.Pivot = PioneerRig.PosePivot.Center;
        rig.GroundSnap = true;
        rig.ClearSideRoom();
        rig.BurrowDepth = settings.hiddenDepth;
        rig.DrillSpinTarget = settings.digSpin * .5f;
        if (player != null) controller.FacingUpdate(player.position.x >= transform.position.x ? 1 : -1);
        nextFeedbackTime = Time.time;
        PlayAt(settings.resurfaceFeedback, new Vector2(transform.position.x, groundY));
    }

    private void UpdateResurfacing()
    {
        controller.Velocity.x = 0f;
        if (controller.IsGrounded) { groundY = rig.FeetWorldY; rig.HoldMaskAt(groundY); }
        float t = Time.time - phaseStart;
        float k = Mathf.Clamp01(t / settings.resurfaceTime);
        k = 1f - (1f - k) * (1f - k);
        rig.BurrowDepth = settings.hiddenDepth * (1f - k);
        if (k < .85f && Time.time >= nextFeedbackTime)
        {
            nextFeedbackTime = Time.time + settings.digInterval * 1.6f;
            PlayAt(settings.digSprayFeedback, SprayPoint());
        }
        if (hidden && rig.BurrowDepth <= settings.hiddenDepth * settings.hideRatio) SetHidden(false);
        if (k >= 1f)
        {
            rig.BurrowDepth = 0f;
            rig.EndBurrowMask();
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
        rig.Pitch = 0f;
        rig.GroundSnap = true;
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
        rig.Pitch = 0f;
        rig.GroundSnap = true;
        rig.Thrust = 0f;
        rig.WheelSpinOverride = float.NaN;
        rig.DrillSpinTarget = -1f;
        rig.Kick(settings.settleDegrees);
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
        if (rig != null)
        {
            rig.EndBurrowMask();
            rig.ResetMechanism();
        }
        if (controller != null) controller.IgnoreExternalForces = false;
        phase = Phase.None;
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
        if (State != AbilityState.Execute) return;
        if (phase == Phase.Travel)
        {
            float push = controller.Velocity.x;
            if (Mathf.Abs(push) > .001f && Mathf.Sign(push) == travelDir) blocked = true;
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
