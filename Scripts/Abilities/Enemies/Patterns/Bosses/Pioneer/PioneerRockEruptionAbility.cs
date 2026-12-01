using System.Collections.Generic;
using UnityEngine;

// 파이오니어 드릴 분출(2026-11-29 다시 만듦 — 사용자 요청: "먼저 거리를 확보하고 실행, 가시는 아래에서 위로 솟구치는 폭발, 매우 빠르게").
// 준비 = 자리 잡기 → (회전) → 굴착. 따로 된 패턴을 잇지 않고 한 패턴 안에서 끊김 없이 이어 간다.
//   자리 잡기: 플레이어가 앞에 있고 가까우면 꼬리부터 후진 대시, 뒤에 있고 가까우면 드릴부터 전진 대시로 거리를 벌린다(벽 여유만큼).
//              뒤에 있으면 대시 뒤 회전대로 빠르게 돌아 드릴이 플레이어를 보게 한다. 앞에 있고 멀면 바로 판다.
//              대시는 Stomper ForwardDash처럼 출발이 가장 빠르고, 제동 중에 드릴을 꺾기 시작해 굴착으로 이어진다.
//   굴착: 드릴을 경첩에서 아래로 꺾어 바닥에 꽂고 램을 뻗어 땅을 뚫는다(바닥 아래는 굴착 Mask).
// 실행: 드릴이 박힌 자리 앞에서부터 보스 드릴 모양 가시(PioneerDrillSpike)가 짧게 예고한 뒤 아래에서 위로 폭발하듯 솟아 벽까지 나아간다.
//       솟은 가시의 판정 상자를 모터 OverlapAttackBox로 묻고, 한 번 쓸 때 Player마다 한 번만 맞힌다.
//       2026-11-30 사용자 요청: 가시 줄 근처에 크레인이 있으면 가시가 크레인 매달림 높이까지 솟는다(마디진 램 기둥 + 위로 치솟는 먼지 기둥 + 끝 섬광).
//       높이는 가시마다 위쪽 천장까지 모터 질의로 재서 천장 아래로 줄인다.
// 회수: 드릴을 뽑아 접고 차체를 세운다.
// 이동은 controller.Velocity만 바꾸고, 벽·바닥은 모터 질의(RaycastEnvironment·RaycastFloorBelow)로만 잰다.
public sealed class PioneerRockEruptionAbility : AiAbility
{
    public enum Stage { None, Reposition, Turning, Bore }

    private sealed class Spike
    {
        public float x, floorY, start, height;
        public int index;
        public PioneerDrillSpike view;
        public bool erupted, topped, done;
    }

    [SerializeField] private PioneerRig rig;

    private PioneerRockEruptionDataSO settings;
    private readonly List<Spike> spikes = new();
    private readonly Stack<PioneerDrillSpike> pool = new();
    private readonly HashSet<PlayerHealth> struck = new();
    private readonly Collider2D[] hits = new Collider2D[8];
    private Transform spikeRoot;
    private LayerMask playerLayer;
    private float groundY;
    private float nextDust;
    private bool pullOutPlayed;
    private Stage stage;
    private float stageStart;
    private bool boreDone;
    private float boreStartAngle, boreStartPitch;
    // 자리 잡기
    private int dashDir;
    private float dashDistance, dashStartX;
    private bool turnAfterDash;
    private float nextSkid;

    public Stage CurrentStage => stage;
    public int PlannedSpikes => spikes.Count;
    public int StruckCount => struck.Count;
    public float GroundY => groundY;
    // 검증용: 이번 자리 잡기(-1 후진, +1 전진, 0 없음)와 거리, 회전 여부
    public int RepositionDirection { get; private set; }
    public float RepositionDistance { get; private set; }
    public float RepositionTraveled { get; private set; }
    public bool TurnedForEruption { get; private set; }
    public float RepositionPeakSpeed { get; private set; }
    // 검증용: 이번 가시 높이(칸)와 그 높이를 정한 크레인(없으면 null)
    public float PlannedSpikeHeight { get; private set; }
    public ZipCraneBase ReachedCrane { get; private set; }

    // 자리 잡기 대시는 빠르게 달리므로 몸통 공격이다(Stomper 지뢰 전 준비 점프와 같은 취급).
    public override bool IsBodyAttackActive => State == AbilityState.Windup && stage == Stage.Reposition && Mathf.Abs(controller.Velocity.x) > 3f;

    // 검증용: 계획한 가시의 바닥 점
    public Vector2[] SpikePoints()
    {
        var points = new Vector2[spikes.Count];
        for (int i = 0; i < spikes.Count; i++) points[i] = new Vector2(spikes[i].x, spikes[i].floorY);
        return points;
    }

    // 검증용: 지금 솟아 있는 가시 수와 가장 높은 가시 높이
    public int RisenSpikes(out float maxHeight)
    {
        int count = 0;
        maxHeight = 0f;
        foreach (var spike in spikes)
            if (spike.view != null && spike.view.IsRisen)
            {
                count++;
                maxHeight = Mathf.Max(maxHeight, spike.view.CurrentHeight);
            }
        return count;
    }

    private void Awake()
    {
        settings = (PioneerRockEruptionDataSO)data;
        if (rig == null) rig = GetComponent<PioneerRig>();
        playerLayer = LayerMask.GetMask("Player");
        // 가시는 보스와 따로 움직이지 않도록 씬 루트의 묶음 아래에 둔다(화면 보간·좌우 반전의 영향을 받지 않는다).
        spikeRoot = new GameObject(name + "_DrillSpikes").transform;
        if (settings != null && settings.spikePrefab != null)
            for (int i = 0; i < Mathf.Min(settings.maxSpikes, 22); i++)
                pool.Push(CreateSpike());
    }

    private void OnDestroy()
    {
        if (spikeRoot != null) Destroy(spikeRoot.gameObject);
    }

    private void OnDisable() => Cleanup();

    private PioneerDrillSpike CreateSpike()
    {
        var spike = Instantiate(settings.spikePrefab, spikeRoot);
        spike.Hide();
        return spike;
    }

    // ===================== 준비: 자리 잡기 → 회전 → 굴착
    protected override void OnWindupStart()
    {
        if (rig == null || settings.spikePrefab == null || !controller.IsGrounded)
        {
            StopAbility();
            return;
        }
        controller.IgnoreExternalForces = true;
        ReleaseAll();
        struck.Clear();
        rig.ResetMechanism();
        pullOutPlayed = false;
        boreDone = false;
        groundY = rig.FeetWorldY;
        RepositionDirection = 0;
        RepositionDistance = RepositionTraveled = RepositionPeakSpeed = 0f;
        TurnedForEruption = false;
        PlanReposition();
    }

    // 플레이어가 앞·뒤 어디에 있는지와 거리, 앞뒤 벽 여유로 대시 방향·거리와 회전 여부를 정한다.
    private void PlanReposition()
    {
        var target = GameManager.Instance != null ? GameManager.Instance.Player : null;
        int facing = controller.Facing >= 0 ? 1 : -1;
        dashDir = 0;
        dashDistance = 0f;
        turnAfterDash = false;
        if (target == null) { BeginBore(); return; }
        float px = target.transform.position.x, x = transform.position.x;
        float ahead = (px - x) * facing;
        float dist = Mathf.Abs(px - x);
        float roomBack = Room(-facing, Mathf.Abs(rig.RearEndWorld.x - x));
        float roomFront = Room(facing, rig.DrillReach);
        float need = settings.desiredDistance - dist;
        if (ahead >= 0f)
        {
            // 앞에 있고 가까움 → 꼬리부터 후진해 벌린다.
            if (dist < settings.minimumDistance)
            {
                float d = Mathf.Min(need, roomBack, settings.maxRepositionDistance);
                if (d >= settings.minRepositionDistance) { dashDir = -facing; dashDistance = d; }
            }
        }
        else
        {
            // 뒤에 있음 → 가까우면 드릴부터 전진해 벌린 뒤, 돌아서서 드릴이 플레이어를 보게 한다.
            turnAfterDash = true;
            if (dist < settings.minimumDistance)
            {
                float d = Mathf.Min(need, roomFront, settings.maxRepositionDistance);
                if (d >= settings.minRepositionDistance) { dashDir = facing; dashDistance = d; }
            }
        }
        if (dashDir != 0) BeginDash();
        else if (turnAfterDash) BeginTurn();
        else BeginBore();
    }

    // dir 쪽(월드 ±1)으로 extent(루트에서 몸 끝까지, 칸) 너머 벽까지 남은 거리. 벽이 없으면 넉넉한 값.
    private float Room(int dir, float extent)
    {
        if (controller.Motor == null) return 0f;
        var origin = (Vector2)transform.position + Vector2.up * .2f;
        var hit = controller.Motor.RaycastEnvironment(origin, Vector2.right * dir, 60f);
        if (hit.collider == null) return 60f;
        return Mathf.Max(0f, hit.distance - extent - settings.wallMargin);
    }

    private void BeginDash()
    {
        stage = Stage.Reposition;
        stageStart = Time.time;
        dashStartX = transform.position.x;
        nextSkid = Time.time;
        int facing = controller.Facing >= 0 ? 1 : -1;
        bool forward = dashDir == facing;
        RepositionDirection = forward ? 1 : -1;
        RepositionDistance = dashDistance;
        rig.Pivot = forward ? PioneerRig.PosePivot.RearWheel : PioneerRig.PosePivot.FrontWheel;
        rig.Thrust = forward ? 1f : 0f;
        rig.SmokeBoost = forward ? .3f : 1f;
        rig.DrillSpinTarget = settings.boreSpin * .6f;
        rig.Kick(forward ? 2.2f : -2.2f);
        Play(settings.repositionLaunchFeedback, forward ? rig.ThrusterPortWorld(0) : rig.WheelContactWorld(rig.WheelCount - 1), DashRotation());
        controller.Velocity.x = dashDir * DashSpeed(0f);
    }

    private float DashSpeed(float progress)
    {
        float baseSpeed = dashDistance / Mathf.Max(.05f, settings.repositionDuration);
        float factor = settings.repositionCurve != null && settings.repositionCurve.length > 0 ? settings.repositionCurve.Evaluate(progress) : 1f - progress;
        return baseSpeed * Mathf.Max(settings.repositionMinimumSpeed, factor);
    }

    private void UpdateDash()
    {
        float traveled = Mathf.Abs(transform.position.x - dashStartX);
        RepositionTraveled = traveled;
        float k = Mathf.Clamp01(traveled / Mathf.Max(.1f, dashDistance));
        controller.Velocity.x = dashDir * DashSpeed(k);
        RepositionPeakSpeed = Mathf.Max(RepositionPeakSpeed, Mathf.Abs(controller.Velocity.x));
        int facing = controller.Facing >= 0 ? 1 : -1;
        bool forward = dashDir == facing;
        float curve = settings.repositionCurve != null && settings.repositionCurve.length > 0 ? settings.repositionCurve.Evaluate(k) : 1f - k;
        rig.Thrust = forward ? Mathf.Clamp01(curve * 1.3f) : 0f;
        if (Time.time >= nextSkid)
        {
            nextSkid = Time.time + settings.skidInterval;
            Play(settings.skidFeedback, rig.WheelContactWorld(forward ? 0 : rig.WheelCount - 1), DashRotation());
        }
        // 돌 필요가 없으면 제동하며 드릴을 꺾기 시작한다(대시와 굴착을 끊김 없이 잇는다).
        if (!turnAfterDash && k >= settings.boreBlendStart)
        {
            float blend = Smooth((k - settings.boreBlendStart) / Mathf.Max(.01f, 1f - settings.boreBlendStart));
            rig.DrillAngle = settings.drillDownAngle * .55f * blend;
            rig.Pitch = settings.noseDownPitch * .6f * blend;
        }
        if (k >= 1f || Time.time - stageStart >= settings.repositionDuration * 3f)
        {
            controller.Velocity.x = 0f;
            rig.Thrust = 0f;
            if (turnAfterDash) BeginTurn();
            else BeginBore();
        }
    }

    private void BeginTurn()
    {
        stage = Stage.Turning;
        stageStart = Time.time;
        controller.Velocity.x = 0f;
        var target = GameManager.Instance != null ? GameManager.Instance.Player : null;
        bool turning = target != null && rig.TurnToward(target.transform.position.x, settings.turnSpeed);
        TurnedForEruption = turning;
        if (!turning) BeginBore();
    }

    private void BeginBore()
    {
        stage = Stage.Bore;
        stageStart = Time.time;
        boreDone = false;
        if (controller.IsGrounded) groundY = rig.FeetWorldY;
        boreStartAngle = rig.DrillAngle;
        boreStartPitch = rig.Pitch;
        rig.Pivot = PioneerRig.PosePivot.FrontWheel;
        rig.DrillSpinTarget = settings.boreSpin;
        rig.Thrust = 0f;
        rig.SmokeBoost = .5f;
        rig.BeginBurrowMask(groundY);
        nextDust = Time.time + settings.swingTime * .6f;
    }

    private void UpdateBore()
    {
        float t = Time.time - stageStart;
        float swing = Smooth(t / settings.swingTime);
        rig.DrillAngle = Mathf.Lerp(boreStartAngle, settings.drillDownAngle, swing);
        rig.Pitch = Mathf.Lerp(boreStartPitch, settings.noseDownPitch, swing);
        float bore = Smooth((t - settings.swingTime) / Mathf.Max(.05f, settings.boreTime));
        rig.Extension = settings.boreExtension * bore;
        // 드릴을 꺾은 뒤 땅을 뚫는 동안만 짧게 떨린다(본체 회전만 쓴다).
        if (t >= settings.swingTime) rig.Pitch += .7f * Mathf.Sin(t * 63f) * (1f - .5f * bore);
        if (t >= settings.swingTime * .6f && Time.time >= nextDust)
        {
            nextDust = Time.time + settings.boreDustInterval;
            Play(settings.boreFeedback, EntryPoint(), FacingRotation());
        }
        if (t >= settings.swingTime + settings.boreTime) boreDone = true;
    }

    protected override bool CanFinishWindup(float elapsed) => stage == Stage.Bore && boreDone;

    protected override void OnWindup(float t)
    {
        switch (stage)
        {
            case Stage.Reposition: UpdateDash(); break;
            case Stage.Turning:
                controller.Velocity.x = 0f;
                if (!rig.IsTurning) BeginBore();
                break;
            case Stage.Bore:
                controller.Velocity.x = Mathf.MoveTowards(controller.Velocity.x, 0f, 60f * Time.deltaTime);
                UpdateBore();
                break;
        }
    }

    // ===================== 실행: 드릴 가시 분출
    protected override void OnExecuteStart()
    {
        stage = Stage.None;
        controller.Velocity.x = 0f;
        rig.DrillAngle = settings.drillDownAngle;
        rig.Extension = settings.boreExtension;
        PlanSpikes();
        nextDust = Time.time;
    }

    // 드릴 축이 바닥선을 지나는 점(월드)
    private Vector2 EntryPoint()
    {
        rig.ApplyPose();
        Vector2 hinge = rig.HingeWorld, direction = rig.DrillDirectionWorld;
        if (direction.y > -.05f) return new Vector2(rig.DrillTipWorld.x, groundY);
        float s = (groundY - hinge.y) / direction.y;
        return hinge + direction * Mathf.Max(0f, s);
    }

    private void PlanSpikes()
    {
        spikes.Clear();
        var motor = controller.Motor;
        if (motor == null) return;
        int facing = controller.Facing >= 0 ? 1 : -1;
        float entryX = EntryPoint().x;
        float prevX = entryX;
        float floorRef = groundY;
        float x = prevX + facing * settings.firstSpikeOffset;
        float start = Time.time;
        for (int i = 0; i < settings.maxSpikes; i++)
        {
            // 앞이 벽이면 그 앞에서 멈춘다(가시 폭 절반까지 본다).
            float span = Mathf.Abs(x - prevX) + settings.spikeWidth * .5f;
            var wall = motor.RaycastEnvironment(new Vector2(prevX, floorRef + .5f), Vector2.right * facing, span);
            if (wall.collider != null) break;
            // 바닥이 없거나(발판 끝) 단차가 크면 멈춘다.
            var floor = motor.RaycastFloorBelow(new Vector2(x, floorRef + .05f), .6f, 1.5f);
            if (floor.collider == null || Mathf.Abs(floor.point.y - floorRef) > .75f) break;
            spikes.Add(new Spike { x = x, floorY = floor.point.y, start = start + i * settings.spikeInterval, index = i });
            floorRef = floor.point.y;
            prevX = x;
            x += facing * settings.spikeSpacing;
        }
        // 가시 높이: 가시 줄 근처 크레인의 매달림 높이(없으면 spikeHeight). 가시마다 위쪽 천장 아래로 줄인다.
        float lastX = spikes.Count > 0 ? spikes[spikes.Count - 1].x : entryX;
        float wanted = ResolveSpikeHeight(groundY, entryX, lastX);
        PlannedSpikeHeight = wanted;
        foreach (var spike in spikes)
        {
            float h = wanted;
            var ceiling = motor.RaycastEnvironment(new Vector2(spike.x, spike.floorY + .2f), Vector2.up, wanted + settings.ceilingMargin + .2f);
            if (ceiling.collider != null) h = Mathf.Min(h, ceiling.distance + .2f - settings.ceilingMargin);
            spike.height = Mathf.Max(.5f, h);
        }
    }

    // 방의 크레인(ZipCraneBase) 중 가시 줄(firstX~lastX)에서 가로로 craneSearchRange 안에 있는 가장 가까운 것의 매달림 높이까지 올린다.
    // 패턴 시작 때 한 번만 찾는다(물리 질의가 아니라 장면의 크레인 목록 — 다른 방 크레인은 거리로 뺀다).
    private float ResolveSpikeHeight(float floorY, float firstX, float lastX)
    {
        ReachedCrane = null;
        float height = settings.spikeHeight;
        if (!settings.reachCraneHeight) return height;
        float lo = Mathf.Min(firstX, lastX), hi = Mathf.Max(firstX, lastX);
        float best = float.PositiveInfinity;
        foreach (var crane in FindObjectsByType<ZipCraneBase>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
        {
            if (crane == null || !crane.isActiveAndEnabled) continue;
            Vector2 feet = crane.ZipFeet;
            if (feet.y <= floorY + .5f) continue;
            float dx = Mathf.Max(0f, Mathf.Max(lo - feet.x, feet.x - hi));
            if (dx > settings.craneSearchRange || dx >= best) continue;
            best = dx;
            ReachedCrane = crane;
            height = Mathf.Max(settings.spikeHeight, feet.y + settings.craneReachMargin - floorY);
        }
        return height;
    }

    protected override void OnExecute(float t)
    {
        controller.Velocity.x = 0f;
        rig.Pitch = settings.noseDownPitch + .45f * Mathf.Sin(t * 55f);
        if (Time.time >= nextDust)
        {
            nextDust = Time.time + settings.boreDustInterval * 1.5f;
            Play(settings.boreFeedback, EntryPoint(), FacingRotation());
        }
        UpdateSpikes();
    }

    private void UpdateSpikes()
    {
        float now = Time.time;
        float life = settings.spikeWarningTime + settings.spikeRiseTime + settings.spikeHoldTime + settings.spikeSinkTime;
        foreach (var spike in spikes)
        {
            if (spike.done) continue;
            float local = now - spike.start;
            if (local < 0f) continue;
            if (spike.view == null)
            {
                spike.view = pool.Count > 0 ? pool.Pop() : CreateSpike();
                spike.view.Begin(new Vector2(spike.x, spike.floorY), spike.index, spike.height);
                // 솟을 자리마다 드릴 끝이 바닥을 비집고 나오며 흙이 튄다(예고 — 자리를 잘 보이게).
                Play(settings.spikeWarningFeedback, new Vector2(spike.x, spike.floorY), Quaternion.identity);
            }
            spike.view.Evaluate(local, settings.spikeWarningTime, settings.spikeRiseTime, settings.spikeHoldTime,
                settings.spikeSinkTime, spike.height);
            if (!spike.erupted && local >= settings.spikeWarningTime)
            {
                spike.erupted = true;
                bool loud = spike.index % Mathf.Max(1, settings.blastSoundEvery) == 0;
                var foot = new Vector2(spike.x, spike.floorY);
                Play(loud ? settings.spikeBlastFeedback : settings.spikeBlastQuietFeedback, foot, Quaternion.identity);
                // 첫 가시: 줄 전체의 시작을 크게 알리는 분출음·진동(2026-12-01).
                if (spike.index == 0) Play(settings.spikeOnsetFeedback, foot, Quaternion.identity);
                // 바닥 높이보다 크게 솟는 가시(크레인 높이)는 가시를 따라 위로 치솟는 먼지·불꽃 기둥을 더한다.
                if (spike.height > settings.spikeHeight + .5f) Play(settings.spikeColumnFeedback, foot, Quaternion.identity);
            }
            if (!spike.topped && local >= settings.spikeWarningTime + settings.spikeRiseTime)
            {
                spike.topped = true;
                Play(settings.spikeTipFeedback, new Vector2(spike.x, spike.floorY + spike.view.CurrentHeight), Quaternion.identity);
            }
            float active = local - settings.spikeWarningTime;
            if (active >= 0f && active <= settings.spikeDamageWindow) Strike(spike);
            if (local >= life)
            {
                spike.done = true;
                Release(spike);
            }
        }
    }

    // 지금 높이의 가시 상자(표시보다 inset만큼 안쪽)를 모터로 묻는다.
    private void Strike(Spike spike)
    {
        if (controller.Motor == null || !controller.CanDealContactDamage || spike.view == null) return;
        float damage = settings.spikeDamageInfo.damage;
        float height = spike.view.CurrentHeight - settings.spikeHitInset;
        if (damage <= 0f || height <= .05f) return;
        float width = Mathf.Max(.05f, settings.spikeWidth - settings.spikeHitInset * 2f);
        var center = new Vector2(spike.x, spike.floorY + height * .5f);
        RaycastMotor2D.InvalidateAttackQuerySync();
        int count = controller.Motor.OverlapAttackBox(center, new Vector2(width, height), 0f, hits, playerLayer);
        for (int i = 0; i < count; i++)
        {
            var health = hits[i] != null ? hits[i].GetComponentInParent<PlayerHealth>() : null;
            if (health != null && struck.Add(health)) controller.RequestTouchDamage(health, damage, false);
        }
    }

    protected override bool CanFinishExecute(float elapsed)
    {
        foreach (var spike in spikes)
            if (!spike.done) return elapsed >= 10f;
        return elapsed >= settings.spikeWarningTime;
    }

    // ===================== 회수
    protected override void OnRecoverStart()
    {
        rig.DrillSpinTarget = settings.boreSpin * .35f;
        rig.SmokeBoost = .3f;
        pullOutPlayed = false;
    }

    protected override void OnRecover(float t)
    {
        controller.Velocity.x = 0f;
        float k = Smooth(t / Mathf.Max(.05f, data.recoverTime * .7f));
        rig.Extension = settings.boreExtension * (1f - Mathf.Clamp01(k * 1.6f));
        rig.DrillAngle = settings.drillDownAngle * (1f - k);
        rig.Pitch = settings.noseDownPitch * (1f - k);
        if (!pullOutPlayed && t >= .05f)
        {
            pullOutPlayed = true;
            Play(settings.pullOutFeedback, EntryPoint(), FacingRotation());
        }
        // 드릴 끝이 바닥 위로 다 나오면 Mask를 끈다.
        if (rig.IsMaskActive && k >= 1f) rig.EndBurrowMask();
    }

    protected override void OnStop()
    {
        bool paused = brain != null && brain.IsPaused;
        Cleanup();
        if (paused) controller.Velocity = Vector2.zero;
    }

    private void Cleanup()
    {
        stage = Stage.None;
        if (rig != null && rig.IsTurning) rig.AbortTurn();
        ReleaseAll();
        if (rig != null)
        {
            rig.EndBurrowMask();
            rig.ResetMechanism();
        }
        if (controller != null) controller.IgnoreExternalForces = false;
    }

    private void Release(Spike spike)
    {
        if (spike.view == null) return;
        spike.view.Hide();
        pool.Push(spike.view);
        spike.view = null;
    }

    private void ReleaseAll()
    {
        foreach (var spike in spikes) Release(spike);
        spikes.Clear();
    }

    private static float Smooth(float k)
    {
        k = Mathf.Clamp01(k);
        return k * k * (3f - 2f * k);
    }

    private Quaternion FacingRotation() => controller.Facing >= 0 ? Quaternion.identity : Quaternion.Euler(0f, 180f, 0f);
    private Quaternion DashRotation() => dashDir >= 0 ? Quaternion.identity : Quaternion.Euler(0f, 180f, 0f);

    private void Play(FeedbackDataSO feedback, Vector2 position, Quaternion rotation)
    {
        if (feedback == null || feedbackPlayer == null) return;
        feedbackPlayer.PlayExact(feedback, position, rotation, controller);
    }
}
