using System.Collections.Generic;
using UnityEngine;

// HeavyFencer(헤비 펜서) 근접 2연타 — 정면 횡베기(4차, 2026-12-05 사용자 요청: 근접공격 모션이 어색하고 궤적이 잘 안 보이니
// Player 무기의 궤적을 만든 방식처럼 정면을 횡베기 하는 모션으로, 속도와 소리도 더 빠르게).
// 큰 검은 기울인 궤도면(HeavyFencerCleaveDataSO.OrbitDirection — 화면에서는 몸 앞으로 넓은 타원) 위에서 돈다. 손잡이는 궤도 중심에서
// gripRadius 떨어진 원 위(두 관절 IK 팔이 따라감)에 있고 칼은 바깥을 가리켜, 칼끝이 궤도 원 위를 지나며 궤적(HeavyFencerOrbitSlash)과 맞는다.
// 준비: 지금 자세에서 1타 출발 자세(windupAngle — 등 뒤 안쪽)로 들어 올리며 몸을 뒤로 젖히고, 그 자세로 떨며 버틴다.
// 실행: 1타 — windupAngle → cut1EndAngle. 칼이 몸 뒤 위에서 앞으로 넘어와 앞 위에서 앞 아래로 쓸어내리고 화면 쪽으로 빠진다.
//       되돌려 잡기 — 1타 방향으로 조금 더 지나쳤다 돌아온다. 2타 — cut1EndAngle → cut2EndAngle. 앞 아래에서 앞 위로 쓸어올려 안쪽으로 빠진다.
//       휘두름은 처음이 빠르고 끝에서 감속한다(1 - (1 - k)^p). 몸은 1타에서 내딛으며 숙이고 2타에서 조금 더 나아간다.
//       궤적은 칼이 앞쪽으로 넘어오는 각도(trail1FromAngle·trail2FromAngle)에서 켜지고 휘두르는 소리를 낸다. 휘두름이 끝나면 꼬리가
//       머리로 닫히며 사라진다(타마다 한 벌이라 1타 잔상 위에 2타가 겹친다).
//       판정은 보이는 칼이 앞을 가리킬 때만, 지난 판정 이후 휩쓴 각도를 나눠 각 자세(몸 오프셋·기울기 포함)의 칼날을 모터 OverlapAttackBox로
//       덮는다. 타마다 Player를 한 번만 맞히고, 맞히면 잠깐 자세를 멈춘다(hitStopTime).
// 회수: 손·칼·몸을 기본 자세로 돌린다(칼 방향은 3D로 구면 보간).
// 이동은 controller.Velocity만 바꾸고(나아가는 구간은 FencerRig.LimitTravel), 판정은 모터만 쓴다. 준비부터 회수까지 넉백을 무시한다.
public sealed class HeavyFencerCleaveAbility : AiAbility
{
    [SerializeField] private FencerRig rig;
    [Tooltip("궤도면 궤적(표시 전용)입니다. 비어 있으면 FencerRig의 칼끝 궤적(FencerSlashRibbon)을 씁니다.")]
    [SerializeField] private HeavyFencerOrbitSlash orbitSlash;

    private HeavyFencerCleaveDataSO settings;
    private FencerComboRunner combo;
    private readonly HashSet<PlayerHealth> struck1 = new(), struck2 = new();
    private readonly Collider2D[] hits = new Collider2D[8];
    private LayerMask playerLayer;
    private int face;
    private float advance1, cut1StartX, cut2StartX, timeShift, hitStopUntil, lastLocal, holdLean, fromLean, recoverLean, raiseDuration;
    private Vector2 holdBody, fromBody, recoverBody;
    private Vector3 fromHand, fromBlade, recoverHand, recoverBlade, restHand, restBlade;
    // 궤적(타마다): 켰는지, 꼬리 각도(켠 각도), 휘두름이 끝난 시각(실행 시각, -1 = 휘두르는 중)·그때의 머리 각도
    private readonly bool[] trailOn = new bool[2];
    private readonly float[] trailTail = new float[2], trailEndAt = { -1f, -1f }, trailEndHead = new float[2];
    // 0 준비, 1 1타, 2 되돌려 잡기, 3 2타, 4 머무름, 5 끝(회수)
    private int stage;
    private bool swingCuePlayed;

    public int Stage => stage;
    public int Cut1Hits => struck1.Count;
    public int Cut2Hits => struck2.Count;
    public float Advance1 => advance1;
    /// <summary>검증용: 이번 실행에서 Player를 맞혀 자세를 멈춘 횟수, 궤적을 켠 횟수(타마다 1).</summary>
    public int HitStops { get; private set; }
    public int Trails { get; private set; }
    /// <summary>검증용: 지금 궤도 각도(도, 0 = 앞, 90 = 화면 쪽)와 궤적 표시 개체.</summary>
    public float SwingAngle { get; private set; }
    public HeavyFencerOrbitSlash OrbitSlash => orbitSlash;
    public override bool IsBodyAttackActive => false;

    // 구간 끝 시각(실행 시작 기준, 히트스톱 시간 제외)
    private float T1 => settings.cut1Time;
    private float T2 => T1 + settings.turnTime;
    private float T3 => T2 + settings.cut2Time;
    private float T4 => T3 + settings.settleTime;
    // 1타 내딛기는 1타와 되돌려 잡기 앞 절반 동안 한다.
    private float AdvanceTime1 => settings.cut1Time + settings.turnTime * .5f;
    private float Dir1 => settings.cut1EndAngle >= settings.windupAngle ? 1f : -1f;
    private float Dir2 => settings.cut2EndAngle >= settings.cut1EndAngle ? 1f : -1f;

    private void Awake()
    {
        settings = (HeavyFencerCleaveDataSO)data;
        if (rig == null) rig = GetComponent<FencerRig>();
        combo = GetComponent<FencerComboRunner>();
        playerLayer = LayerMask.GetMask("Player");
    }

    private void OnDisable() => Cleanup();

    protected override void OnWindupStart()
    {
        if (rig == null)
        {
            StopAbility();
            return;
        }
        face = FencerMotion.FacePlayer(controller);
        controller.IgnoreExternalForces = true;
        raiseDuration = Mathf.Clamp(settings.raiseTime, .05f, Mathf.Max(.05f, data.windupTime));
        // 지금 보이는 자세(손 3D·화면 평면의 칼)에서 시작한다.
        fromHand = rig.HandLocal3D;
        fromBlade = HeavyFencerPose.Current(rig).BladeDirection;
        fromBody = rig.BodyOffset;
        fromLean = rig.ExtraLean;
        rig.ResetPose();
        rig.LeanScale = settings.leanScale;
        // 코어 높이의 베기가 부유 위상에 따라 오르내리지 않게 한다.
        rig.HoverScale = 0f;
        rig.OrbitSpeed = settings.windupOrbitSpeed;
        Apply(fromHand, fromBlade, fromBody, fromLean);
        holdBody = settings.windupBodyOffset;
        holdLean = settings.windupLean;
        struck1.Clear();
        struck2.Clear();
        stage = 0;
        swingCuePlayed = false;
        advance1 = timeShift = lastLocal = 0f;
        hitStopUntil = -1f;
        HitStops = Trails = 0;
        SwingAngle = settings.windupAngle;
        ResetTrails();
        if (orbitSlash != null)
        {
            settings.OrbitAxes(out Vector3 forward, out Vector3 side);
            orbitSlash.SetPlane(settings.orbitCenter, forward, side, settings.gripRadius + rig.BladeReach);
        }
        FencerMotion.Play(feedbackPlayer, settings.raiseFeedback, rig.HandWorld, face, controller);
    }

    protected override void OnWindup(float t)
    {
        float raise = raiseDuration;
        float k = Mathf.Clamp01(t / raise);
        // 들어 올리는 동안(앞 60%) 플레이어가 뒤로 넘어가면 다시 돌아선다.
        if (k < .6f) face = FencerMotion.FacePlayer(controller);
        float angle = settings.windupAngle;
        Vector2 body = settings.windupBodyOffset;
        if (t > raise)
        {
            // 젖힌 채 버틴다: 칼이 점점 세게 떨고 몸이 조금 더 뒤로 감긴다.
            float hold = Mathf.Clamp01((t - raise) / Mathf.Max(.01f, data.windupTime - raise));
            angle += settings.trembleDegrees * hold * Mathf.Sin(t * Mathf.PI * 2f * settings.trembleFrequency);
            body.x -= .08f * hold;
        }
        Vector3 direction = settings.OrbitDirection(angle);
        // 손이 먼저 가고 칼은 조금 늦게 출발해 따라잡는다.
        holdBody = Vector2.Lerp(fromBody, body, Ease(k));
        holdLean = Mathf.Lerp(fromLean, settings.windupLean, Ease(k));
        Apply(HandArc(fromHand, OrbitHand(direction), Ease(k)), Vector3.Slerp(fromBlade, direction, Ease(Late(k, .15f))), holdBody, holdLean);
        SwingAngle = angle;
        controller.Velocity.x = Mathf.MoveTowards(controller.Velocity.x, 0f, 30f * Time.deltaTime);
        if (!swingCuePlayed && settings.swingCueFeedback != null && t >= data.windupTime - settings.swingCueLeadTime)
        {
            swingCuePlayed = true;
            FencerMotion.Play(feedbackPlayer, settings.swingCueFeedback, rig.HandWorld, face, controller);
        }
    }

    protected override void OnExecuteStart()
    {
        // 바라보는 쪽 기준 거리(부호 있음). 플레이어가 멀면 그 차이만큼(최소·최대) 내딛는다.
        float along = FencerMotion.PlayerOffsetX(controller) * face;
        advance1 = float.IsNaN(along) || along <= settings.stopDistance
            ? settings.minAdvance
            : Mathf.Clamp(along - settings.stopDistance, settings.minAdvance, Mathf.Max(settings.minAdvance, settings.maxAdvance));
        cut1StartX = cut2StartX = transform.position.x;
        rig.LimitTravel(cut1StartX, face, advance1);
        rig.OrbitSpeed = settings.executeOrbitSpeed;
        stage = 1;
        lastLocal = 0f;
        // 1타는 버틴 마지막 자세(떨림 없이)에서 출발한다.
        ApplyOrbit(AngleAt(0f, out _, out Vector2 body, out float lean), body, lean);
        rig.ApplyPose();
        // 속도는 다음 고정 틱부터 적용되므로 실행 첫 프레임부터 내딛기 시작한다.
        controller.Velocity.x = face * Advance(advance1, AdvanceTime1, cut1StartX, 0f);
    }

    protected override void OnExecute(float t)
    {
        // 히트스톱: 자세·이동을 멈추고 멈춘 만큼 뒤 구간을 미룬다.
        if (Time.time < hitStopUntil)
        {
            timeShift += Time.deltaTime;
            controller.Velocity.x = 0f;
            return;
        }
        float local = Mathf.Max(0f, t - timeShift);
        float angle = AngleAt(local, out int at, out Vector2 body, out float lean);
        // 단계는 지금 시각까지 차례로 올린다(긴 프레임이 여러 구간을 건너뛰어도 궤적 끄기·2타 이동 구간을 빠뜨리지 않는다).
        if (at >= 2 && stage <= 1) EndTrail(0, local, settings.cut1EndAngle);
        if (at >= 3 && stage <= 2)
        {
            cut2StartX = transform.position.x;
            rig.LimitTravel(cut2StartX, face, settings.cut2Advance);
        }
        if (at >= 4 && stage <= 3) EndTrail(1, local, settings.cut2EndAngle);
        stage = at;

        float speed = 0f;
        if (at <= 2) speed = Advance(advance1, AdvanceTime1, cut1StartX, local);
        else if (at == 3) speed = Advance(settings.cut2Advance, settings.cut2Time, cut2StartX, local - T2);
        if (speed > 0f && !FencerMotion.CanContinue(controller, face, settings.ledgeLookAhead, settings.ledgeCheckDepth)) speed = 0f;
        controller.Velocity.x = face * speed;

        ApplyOrbit(angle, body, lean);
        rig.ApplyPose();
        SwingAngle = angle;
        UpdateTrails(angle, at, local);
        Sweep(lastLocal, local);
        lastLocal = local;
    }

    protected override bool CanFinishExecute(float elapsed) => elapsed - timeShift >= Mathf.Max(data.executeTime, T4);

    // 실행 시각 local(히트스톱 제외)의 궤도 각도·몸 오프셋·기울기와 구간(1 1타, 2 되돌려 잡기, 3 2타, 4 머무름, 5 끝)
    private float AngleAt(float local, out int at, out Vector2 body, out float lean)
    {
        if (local < T1)
        {
            at = 1;
            float k = local / settings.cut1Time;
            body = Vector2.Lerp(holdBody, settings.cut1BodyOffset, OutQuad(k));
            lean = Mathf.Lerp(holdLean, settings.cut1Lean, OutQuad(k));
            return Mathf.LerpUnclamped(settings.windupAngle, settings.cut1EndAngle, Swing(k));
        }
        if (local < T2)
        {
            at = 2;
            float k = (local - T1) / settings.turnTime;
            body = settings.cut1BodyOffset;
            lean = settings.cut1Lean;
            return settings.cut1EndAngle + Dir1 * settings.turnOvershoot * Mathf.Sin(Mathf.PI * k);
        }
        if (local < T3)
        {
            at = 3;
            float k = (local - T2) / settings.cut2Time;
            body = Vector2.Lerp(settings.cut1BodyOffset, settings.cut2BodyOffset, OutQuad(k));
            lean = Mathf.Lerp(settings.cut1Lean, settings.cut2Lean, OutQuad(k));
            return Mathf.LerpUnclamped(settings.cut1EndAngle, settings.cut2EndAngle, Swing(k));
        }
        at = local < T4 ? 4 : 5;
        body = settings.cut2BodyOffset;
        lean = settings.cut2Lean;
        return settings.cut2EndAngle;
    }

    // 궤도 각도의 손 목표: 궤도 중심에서 칼 방향으로 gripRadius(Model 3D).
    private Vector3 OrbitHand(Vector3 direction) => settings.orbitCenter + direction * settings.gripRadius;

    // 손을 어깨 둘레(수평 각·높이 각·팔 길이 비율)로 옮긴다. 곧게 옮기면 손이 어깨 바로 위를 지나며 팔꿈치 극 벡터와 나란해져
    // 팔꿈치가 한 프레임에 뒤집힌다(4차 회귀 — 준비·회수). 수평 각은 가까운 쪽으로 돈다.
    private Vector3 HandArc(Vector3 from, Vector3 to, float k)
    {
        Vector3 a = HeavyFencerPose.HandAngles(rig, from), b = HeavyFencerPose.HandAngles(rig, to);
        float yaw = Mathf.LerpUnclamped(HeavyFencerPose.NearestYaw(a.x, b.x), b.x, k);
        return rig.HandAround(yaw, Mathf.LerpUnclamped(a.y, b.y, k), Mathf.LerpUnclamped(a.z, b.z, k));
    }

    private void ApplyOrbit(float angle, Vector2 body, float lean)
    {
        Vector3 direction = settings.OrbitDirection(angle);
        Apply(OrbitHand(direction), direction, body, lean);
    }

    // 손 목표(IK)·큰 검 3D 방향·몸 오프셋·기울기를 rig에 건다.
    private void Apply(Vector3 hand, Vector3 blade, Vector2 body, float lean)
    {
        rig.HandDirect = true;
        rig.HandTarget3D = hand;
        rig.BladeDirect = true;
        rig.Blade3D = true;
        rig.BladeDirection3D = blade;
        rig.BodyOffset = body;
        rig.ExtraLean = lean;
    }

    // 칼이 앞쪽으로 넘어오는 각도를 지나면 그 타의 궤적을 켜고 휘두르는 소리를 낸다. 휘두르는 동안 머리는 칼을 따라가고,
    // 끝난 궤적은 꼬리가 머리로 닫히며 폭이 조금 넓어지고 사라진다.
    private void UpdateTrails(float angle, int at, float local)
    {
        if (at == 1 && !trailOn[0] && trailEndAt[0] < 0f && (angle - settings.trail1FromAngle) * Dir1 >= 0f) BeginTrail(0);
        if (at == 3 && !trailOn[1] && trailEndAt[1] < 0f && (angle - settings.trail2FromAngle) * Dir2 >= 0f) BeginTrail(1);
        DriveTrails(angle, at, local);
    }

    private void DriveTrails(float angle, int at, float local)
    {
        if (orbitSlash == null) return;
        for (int i = 0; i < 2; i++)
        {
            if (!trailOn[i])
            {
                orbitSlash.Hide(i);
                continue;
            }
            if (trailEndAt[i] < 0f)
            {
                bool swinging = i == 0 ? at == 1 : at == 3;
                if (swinging) orbitSlash.Drive(i, angle, trailTail[i], settings.trailWidth, 1f, settings.trailFlare);
                continue;
            }
            float f = Mathf.Clamp01((local - trailEndAt[i]) / settings.trailFadeTime);
            if (f >= 1f)
            {
                trailOn[i] = false;
                orbitSlash.Hide(i);
                continue;
            }
            float head = trailEndHead[i];
            orbitSlash.Drive(i, head, Mathf.Lerp(trailTail[i], head, OutQuad(f)), settings.trailWidth * (1f + settings.trailFadeWiden * f),
                (1f - f) * (1f - f * .5f), 0f);
        }
    }

    private void BeginTrail(int index)
    {
        trailOn[index] = true;
        trailEndAt[index] = -1f;
        trailTail[index] = index == 0 ? settings.trail1FromAngle : settings.trail2FromAngle;
        Trails++;
        if (orbitSlash == null)
        {
            if (rig.SwingEmitting) rig.EndSwing(.08f);
            rig.BeginSwing();
        }
        FencerMotion.Play(feedbackPlayer, index == 0 ? settings.slash1Feedback : settings.slash2Feedback, BladeMiddle(), face, controller);
    }

    // 그 타의 휘두름이 끝났다. 긴 프레임으로 켜는 각도를 건너뛰었으면 여기서 켜고 바로 닫는다(소리·궤적을 빠뜨리지 않는다).
    private void EndTrail(int index, float local, float head)
    {
        if (!trailOn[index] && trailEndAt[index] < 0f) BeginTrail(index);
        if (trailEndAt[index] >= 0f) return;
        trailEndAt[index] = local;
        trailEndHead[index] = head;
        if (orbitSlash == null && rig.SwingEmitting) rig.EndSwing(.25f);
    }

    private void ResetTrails()
    {
        for (int i = 0; i < 2; i++)
        {
            trailOn[i] = false;
            trailEndAt[i] = -1f;
        }
        if (orbitSlash != null) orbitSlash.HideAll();
    }

    // 지난 판정 이후 시각 구간을 나눠, 각 시각의 자세(몸 오프셋·기울기 포함)에서 보이는 칼날을 한 상자로 덮는다(앞을 가리킬 때만).
    // 휘두름이 처음에 빠르므로 나누는 수를 곡선 지수만큼 늘려 각도 간격이 hitStepDegrees를 크게 넘지 않게 한다.
    private void Sweep(float fromLocal, float toLocal)
    {
        if (toLocal <= fromLocal || controller.Motor == null || !controller.CanDealContactDamage) return;
        float span = Mathf.Max(Mathf.Abs(AngleAt(toLocal, out _, out _, out _) - AngleAt(fromLocal, out _, out _, out _)), 1f);
        int steps = Mathf.Clamp(Mathf.CeilToInt(span * Mathf.Max(1f, settings.swingPower) / settings.hitStepDegrees), 1, 128);
        bool struckNow = false;
        RaycastMotor2D.InvalidateAttackQuerySync();
        for (int i = 1; i <= steps; i++)
        {
            float angle = AngleAt(Mathf.Lerp(fromLocal, toLocal, (float)i / steps), out int at, out Vector2 body, out float lean);
            if (at != 1 && at != 3) continue;
            bool first = at == 1;
            float damage = first ? settings.slash1DamageInfo.damage : settings.slash2DamageInfo.damage;
            if (damage <= 0f) continue;
            Vector3 direction = settings.OrbitDirection(angle);
            HeavyFencerPose.BladeBoxFor(rig, OrbitHand(direction), direction, body, lean, settings.hitInner, settings.hitReach, settings.hitThickness,
                out Vector2 center, out Vector2 size, out float boxAngle, out Vector2 local);
            if (local.x < settings.hitForwardMin) continue;
            var struck = first ? struck1 : struck2;
            int count = controller.Motor.OverlapAttackBox(center, size, boxAngle, hits, playerLayer);
            for (int h = 0; h < count; h++)
            {
                var health = hits[h] != null ? hits[h].GetComponentInParent<PlayerHealth>() : null;
                if (health == null || !struck.Add(health)) continue;
                controller.RequestTouchDamage(health, damage, false);
                struckNow = true;
            }
        }
        if (struckNow && settings.hitStopTime > 0f)
        {
            hitStopUntil = Time.time + settings.hitStopTime;
            HitStops++;
        }
    }

    // 정한 거리를 정한 시간에 고르게 나아간다(펜서 2연타와 같은 방식 — 긴 프레임에서도 덜 가거나 넘어가지 않는다).
    private float Advance(float distance, float duration, float fromX, float elapsed)
    {
        float frame = Mathf.Max(Time.deltaTime, Time.fixedDeltaTime);
        float goal = distance * Mathf.Clamp01((elapsed + frame) / Mathf.Max(.01f, duration));
        float need = goal - Mathf.Abs(transform.position.x - fromX);
        return need > .005f ? Mathf.Min(need / frame, 2f * distance / Mathf.Max(.01f, duration)) : 0f;
    }

    private Vector2 BladeMiddle() => rig.BladePoint(rig.BladeAngle, rig.BladeReach * rig.BladeLength * .6f);

    protected override void OnRecoverStart()
    {
        EndTrail(0, lastLocal, settings.cut1EndAngle);
        EndTrail(1, lastLocal, settings.cut2EndAngle);
        if (rig.SwingEmitting) rig.EndSwing(.25f);
        stage = 5;
        rig.ClearTravelLimit();
        recoverHand = rig.HandTarget3D;
        recoverBlade = rig.BladeDirection3D;
        recoverBody = rig.BodyOffset;
        recoverLean = rig.ExtraLean;
        var rest = HeavyFencerPose.Rest(rig);
        restHand = rest.HandTarget(rig);
        restBlade = rest.BladeDirection;
    }

    protected override void OnRecover(float t)
    {
        float k = Mathf.Clamp01(t / Mathf.Max(.01f, data.recoverTime));
        Apply(HandArc(recoverHand, restHand, Ease(Early(k, .25f))), Vector3.Slerp(recoverBlade, restBlade, Ease(Late(k, .1f))),
            Vector2.Lerp(recoverBody, Vector2.zero, Ease(k)), Mathf.Lerp(recoverLean, 0f, Ease(k)));
        rig.HoverScale = Ease(k);
        rig.OrbitSpeed = Mathf.Lerp(settings.executeOrbitSpeed, 150f, Ease(k));
        controller.Velocity.x = Mathf.MoveTowards(controller.Velocity.x, 0f, 30f * Time.deltaTime);
        // 남은 궤적 잔상은 회수 동안에도 마저 사라진다.
        DriveTrails(SwingAngle, 5, lastLocal + t);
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
        for (int i = 0; i < 2; i++)
        {
            trailOn[i] = false;
            trailEndAt[i] = -1f;
        }
        if (orbitSlash != null) orbitSlash.HideAll();
        if (rig != null) rig.ResetPose();
        if (controller != null) controller.IgnoreExternalForces = false;
    }

    // 휘두름 곡선: 처음이 빠르고 끝에서 감속한다.
    private float Swing(float k) => 1f - Mathf.Pow(1f - Mathf.Clamp01(k), Mathf.Max(1f, settings.swingPower));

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

    // 앞당김(d만큼 일찍 끝남)·늦춤(d만큼 늦게 시작)
    private static float Early(float k, float d) => Mathf.Clamp01(k / Mathf.Max(.01f, 1f - d));
    private static float Late(float k, float d) => Mathf.Clamp01((k - d) / Mathf.Max(.01f, 1f - d));
}
