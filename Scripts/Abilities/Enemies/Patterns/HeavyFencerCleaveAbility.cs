using System.Collections.Generic;
using UnityEngine;

// HeavyFencer(헤비 펜서) 근접 가로 2연타(2026-12-04 2차 사용자 요청: 거짓된 기사처럼 묵직하게 — 느려도 되고 범위가 넓어도 된다.
// 휘두를 때 손과 이어진 관절이 부자연스럽게 움직이지 않게).
// 두 관절 IK 팔(FencerRig)로 손을 어깨 중심 원호 위에서 옮기고 큰 검은 3D 방향으로 휘두른다. 키 자세(HeavyFencerPose) 사이는
// 손이 먼저 가고 칼이 늦게 따라와 타격 순간에 따라잡도록(어깨 → 팔꿈치 → 손목 → 칼끝 순서) 서로 다른 빠르기로 섞는다.
// 준비: 들어 올리기 — 손을 머리 위 뒤로 들며 큰 검을 등 뒤로 거의 수평으로 젖히고 몸을 뒤로 당겨 젖힌다. 그 자세로 떨며 버틴다.
// 실행: 1타(포핸드) — 손이 화면 쪽으로 크게 돌아 앞으로 뻗고, 칼이 화면 쪽(코어 앞)을 지나 앞에서 수평이 되며 몸이 내딛어 내려앉는다.
//       팔로스루 — 칼이 감속하며 화면 안쪽으로 넘어간다. 다시 겨눔 — 화면 안쪽을 돌아 뒤를 가리키게 젖힌다.
//       2타(백핸드) — 화면 안쪽(코어 뒤)을 지나 앞에서 수평이 되고 화면 쪽으로 빠진다.
//       판정은 보이는 칼이 앞을 가리킬 때만, 칼이 휩쓴 자리를 모터 OverlapAttackBox로 나눠 덮는다. 타마다 Player를 한 번만 맞힌다.
//       Player를 맞히면 잠깐 자세를 멈춘다(hitStopTime — 무거운 칼이 걸리는 느낌).
// 회수: 칼을 앞 위로 들어 올려 기본 자세로 돌린다.
// 이동은 controller.Velocity만 바꾸고(나아가는 구간은 FencerRig.LimitTravel), 판정은 모터만 쓴다. 준비부터 회수까지 넉백을 무시한다.
public sealed class HeavyFencerCleaveAbility : AiAbility
{
    [SerializeField] private FencerRig rig;

    private HeavyFencerCleaveDataSO settings;
    private FencerComboRunner combo;
    private readonly HashSet<PlayerHealth> struck1 = new(), struck2 = new();
    private readonly Collider2D[] hits = new Collider2D[8];
    private LayerMask playerLayer;
    private int face;
    private float advance1, cut1StartX, cut2StartX, timeShift, hitStopUntil, lastLocal;
    private HeavyFencerPose startPose, lastPose, recoverPose, restPose;
    private bool trail1, trail2;
    // 0 준비, 1 1타, 2 팔로스루, 3 다시 겨눔, 4 2타, 5 팔로스루, 6 끝(회수)
    private int stage;

    public int Stage => stage;
    public int Cut1Hits => struck1.Count;
    public int Cut2Hits => struck2.Count;
    public float Advance1 => advance1;
    /// <summary>검증용: 이번 실행에서 Player를 맞혀 자세를 멈춘 횟수, 궤적을 켠 횟수(타마다 1).</summary>
    public int HitStops { get; private set; }
    public int Trails { get; private set; }
    public override bool IsBodyAttackActive => false;

    // 구간 끝 시각(실행 시작 기준, 히트스톱 시간 제외)
    private float T1 => settings.cut1Time;
    private float T2 => T1 + settings.follow1Time;
    private float T3 => T2 + settings.rewindTime;
    private float T4 => T3 + settings.cut2Time;
    private float T5 => T4 + settings.follow2Time;
    // 1타 내딛기는 타격과 팔로스루 앞 절반 동안 한다.
    private float AdvanceTime1 => settings.cut1Time + settings.follow1Time * .5f;
    // 버티는 동안 몸이 조금 더 뒤로 감긴 준비 자세(1타는 여기서 출발한다)
    private HeavyFencerPose HeldWindup
    {
        get
        {
            var pose = settings.windupPose;
            pose.bodyOffset.x -= .08f;
            return pose;
        }
    }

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
        // 지금 보이는 자세(손·화면 평면의 칼)에서 시작한다. 손은 가까운 쪽으로 돈다.
        startPose = HeavyFencerPose.Current(rig);
        startPose.handYaw = HeavyFencerPose.NearestYaw(startPose.handYaw, settings.windupPose.handYaw);
        rig.ResetPose();
        rig.LeanScale = settings.leanScale;
        rig.OrbitSpeed = settings.windupOrbitSpeed;
        startPose.Apply(rig);
        lastPose = startPose;
        struck1.Clear();
        struck2.Clear();
        stage = 0;
        advance1 = timeShift = lastLocal = 0f;
        hitStopUntil = -1f;
        trail1 = trail2 = false;
        HitStops = Trails = 0;
        FencerMotion.Play(feedbackPlayer, settings.raiseFeedback, rig.HandWorld, face, controller);
    }

    protected override void OnWindup(float t)
    {
        float raise = Mathf.Clamp(settings.raiseTime, .05f, Mathf.Max(.05f, data.windupTime));
        float k = Mathf.Clamp01(t / raise);
        // 들어 올리는 동안(앞 60%) 플레이어가 뒤로 넘어가면 다시 돌아선다.
        if (k < .6f) face = FencerMotion.FacePlayer(controller);
        var pose = HeavyFencerPose.Blend(startPose, settings.windupPose, Ease(k), Ease(Late(k, .15f)), Ease(k));
        if (t > raise)
        {
            // 젖힌 채 버틴다: 칼끝이 점점 세게 떨고 몸이 조금 더 뒤로 감긴다.
            float hold = Mathf.Clamp01((t - raise) / Mathf.Max(.01f, data.windupTime - raise));
            float tremble = settings.trembleDegrees * hold * Mathf.Sin(t * Mathf.PI * 2f * settings.trembleFrequency);
            pose.bladeSwing += tremble;
            pose.handYaw += tremble * .5f;
            pose.bodyOffset.x -= .08f * hold;
        }
        pose.Apply(rig);
        lastPose = pose;
        controller.Velocity.x = Mathf.MoveTowards(controller.Velocity.x, 0f, 30f * Time.deltaTime);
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
        lastPose = HeldWindup;
        lastPose.Apply(rig);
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
        var pose = PoseAt(local, out int at);
        // 단계는 지금 시각까지 차례로 올린다(긴 프레임이 여러 구간을 건너뛰어도 궤적 끄기·2타 이동 구간을 빠뜨리지 않는다).
        if (at >= 3 && stage <= 2) EndTrail(ref trail1);
        if (at >= 4 && stage <= 3)
        {
            cut2StartX = transform.position.x;
            rig.LimitTravel(cut2StartX, face, settings.cut2Advance);
        }
        if (at >= 6 && stage <= 5) EndTrail(ref trail2);
        stage = at;

        float speed = 0f;
        if (at <= 2) speed = Advance(advance1, AdvanceTime1, cut1StartX, local);
        else if (at == 4) speed = Advance(settings.cut2Advance, settings.cut2Time, cut2StartX, local - T3);
        if (speed > 0f && !FencerMotion.CanContinue(controller, face, settings.ledgeLookAhead, settings.ledgeCheckDepth)) speed = 0f;
        controller.Velocity.x = face * speed;

        pose.Apply(rig);
        rig.ApplyPose();
        lastPose = pose;
        UpdateTrail(at);
        Sweep(lastLocal, local);
        lastLocal = local;
    }

    protected override bool CanFinishExecute(float elapsed) => elapsed - timeShift >= Mathf.Max(data.executeTime, T5);

    // 실행 시각 local(히트스톱 제외)의 자세와 구간(1 1타, 2 팔로스루, 3 다시 겨눔, 4 2타, 5 팔로스루, 6 끝)
    private HeavyFencerPose PoseAt(float local, out int at)
    {
        if (local < T1)
        {
            at = 1;
            float k = local / settings.cut1Time;
            // 손이 먼저 앞으로 돌고 칼은 늦게 출발해 앞을 지날 때 따라잡는다. 몸은 처음에 크게 내딛는다.
            return HeavyFencerPose.Blend(HeldWindup, settings.cut1Pose, Ease(Early(k, .1f)), Ease(Late(k, .1f)), OutQuad(k));
        }
        if (local < T2)
        {
            at = 2;
            float k = (local - T1) / settings.follow1Time;
            return HeavyFencerPose.Blend(settings.cut1Pose, settings.follow1Pose, OutCubic(k), OutQuad(k), OutCubic(k));
        }
        if (local < T3)
        {
            at = 3;
            float k = Ease((local - T2) / settings.rewindTime);
            return HeavyFencerPose.Blend(settings.follow1Pose, settings.rewindPose, k, k, k);
        }
        if (local < T4)
        {
            at = 4;
            float k = (local - T3) / settings.cut2Time;
            return HeavyFencerPose.Blend(settings.rewindPose, settings.cut2Pose, Ease(Early(k, .1f)), Ease(Late(k, .1f)), OutQuad(k));
        }
        if (local < T5)
        {
            at = 5;
            float k = (local - T4) / settings.follow2Time;
            return HeavyFencerPose.Blend(settings.cut2Pose, settings.follow2Pose, OutCubic(k), OutQuad(k), OutCubic(k));
        }
        at = 6;
        return settings.follow2Pose;
    }

    // 칼이 앞쪽으로 넘어오기 시작하면(trailForwardFrom) 그 타의 궤적을 켜고 휘두르는 소리를 낸다.
    private void UpdateTrail(int at)
    {
        float forward = FencerRig.BladeLocalDirection(rig.BladeAngle).x;
        if (forward < settings.trailForwardFrom) return;
        if ((at == 1 || at == 2) && !trail1)
        {
            trail1 = true;
            BeginTrail(settings.slash1Feedback);
        }
        else if ((at == 4 || at == 5) && !trail2)
        {
            trail2 = true;
            BeginTrail(settings.slash2Feedback);
        }
    }

    private void BeginTrail(FeedbackDataSO feedback)
    {
        if (rig.SwingEmitting) rig.EndSwing(.08f);
        rig.BeginSwing();
        Trails++;
        FencerMotion.Play(feedbackPlayer, feedback, BladeMiddle(), face, controller);
    }

    private void EndTrail(ref bool flag)
    {
        if (flag && rig.SwingEmitting) rig.EndSwing(.25f);
        flag = false;
    }

    // 지난 판정 이후 시각 구간을 나눠, 각 시각의 자세에서 보이는 칼날을 한 상자로 덮는다(앞을 가리킬 때만).
    private void Sweep(float fromLocal, float toLocal)
    {
        if (toLocal <= fromLocal || controller.Motor == null || !controller.CanDealContactDamage) return;
        var a = PoseAt(fromLocal, out _);
        var b = PoseAt(toLocal, out _);
        float span = Mathf.Max(Mathf.Abs(b.bladeSwing - a.bladeSwing) * 1.5f, Mathf.Abs(b.handYaw - a.handYaw), 1f);
        int steps = Mathf.Clamp(Mathf.CeilToInt(span / settings.hitStepDegrees), 1, 64);
        bool struckNow = false;
        RaycastMotor2D.InvalidateAttackQuerySync();
        for (int i = 1; i <= steps; i++)
        {
            var pose = PoseAt(Mathf.Lerp(fromLocal, toLocal, (float)i / steps), out int at);
            bool first = at <= 2;
            if (at == 3 || at >= 6) continue;
            float damage = first ? settings.slash1DamageInfo.damage : settings.slash2DamageInfo.damage;
            if (damage <= 0f) continue;
            pose.BladeBox(rig, settings.hitInner, settings.hitReach, settings.hitThickness, out Vector2 center, out Vector2 size, out float angle,
                out Vector2 direction);
            if (direction.x < settings.hitForwardMin) continue;
            var struck = first ? struck1 : struck2;
            int count = controller.Motor.OverlapAttackBox(center, size, angle, hits, playerLayer);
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
        EndTrail(ref trail1);
        EndTrail(ref trail2);
        if (rig.SwingEmitting) rig.EndSwing(.25f);
        stage = 6;
        rig.ClearTravelLimit();
        recoverPose = lastPose;
        // 칼은 앞 위로 들어 올려(면 각도가 줄어드는 쪽) 기본 각도로 돌아간다. 손은 가까운 쪽으로 돈다.
        restPose = HeavyFencerPose.Rest(rig);
        while (restPose.bladeSwing > recoverPose.bladeSwing) restPose.bladeSwing -= 360f;
        while (restPose.bladeSwing < recoverPose.bladeSwing - 360f) restPose.bladeSwing += 360f;
        recoverPose.handYaw = HeavyFencerPose.NearestYaw(recoverPose.handYaw, restPose.handYaw);
    }

    protected override void OnRecover(float t)
    {
        float k = Mathf.Clamp01(t / Mathf.Max(.01f, data.recoverTime));
        var pose = HeavyFencerPose.Blend(recoverPose, restPose, Ease(Early(k, .25f)), Ease(Late(k, .1f)), Ease(k));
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
        trail1 = trail2 = false;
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

    private static float OutCubic(float k)
    {
        k = Mathf.Clamp01(k);
        return 1f - (1f - k) * (1f - k) * (1f - k);
    }

    // 앞당김(d만큼 일찍 끝남)·늦춤(d만큼 늦게 시작)
    private static float Early(float k, float d) => Mathf.Clamp01(k / Mathf.Max(.01f, 1f - d));
    private static float Late(float k, float d) => Mathf.Clamp01((k - d) / Mathf.Max(.01f, 1f - d));
}
