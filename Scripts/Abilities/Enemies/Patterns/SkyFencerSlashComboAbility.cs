using System.Collections.Generic;
using UnityEngine;

// SkyFencer 공중 2연타 — 수평으로 다가가며 내려베기와 올려베기.
// 칼 방향은 지상 펜서와 같은 3D 모델(FencerSlashComboAbility.Direction: 휘두르는 면 각도 swing·면 기울기 tilt → FencerRig가 투영)과
// 어깨 관절(팔 각도)을 쓴다. 지상 펜서는 미끄러져 들어가며 제자리에서 베지만, 비행형은 몸이 실제로 날며 기수(몸 기울기)를 숙였다 든다.
// 높이는 바꾸지 않는다(2026-12-02 사용자 요청 — 근접 공격 중 y축 이동 없음. 예전 V자 비행의 솟구침·급강하가 플레이어를 너무 잘 쫓아,
// 플레이어가 고도를 바꿔 피할 수 있게 했다). 높이는 앞 단계(빠르게 근접)가 준비 시작에 정한 자리 그대로다.
// 준비: 플레이어를 보고 그 자리에 떠서 기수를 들고(windupLean) 칼을 머리 뒤로 젖혀 든다.
// 실행: 1타 — 플레이어 앞 stopDistance 자리 쪽으로 수평으로 나아가며 기수를 숙이고(cut1Lean), 칼이 머리 위를 넘어 앞 아래로 내려온다.
//       머리 뒤에서 넘어오는 동안(cut1VisibleFrom 전)은 궤적·판정이 없다.
//       짧은 틈 뒤 2타 — 앞으로 조금 나아가며(cut2Advance) 기수를 들고(cut2Lean) 앞 아래에서 몸 앞으로 올려벤다.
//       두 베기의 궤적은 FencerSlashRibbon(칼끝이 지난 길의 초승달 띠), 판정은 보이는 칼이 휩쓴 자리를 모터의 OverlapAttackBox로 나눠 덮는다(타마다 한 번).
// 회수: 칼을 뒤로 내려 기본 자세(칼끝을 아래로 늘어뜨림)로 돌리고 몸을 세우며 감속한다.
// 수평 경로는 단계를 시작할 때 몸 쓸기(CastBody)로 지형 앞까지 줄이고 FencerRig.LimitTravel2D가 고정 틱마다 지킨다. 준비부터 회수까지 넉백을 무시한다.
public sealed class SkyFencerSlashComboAbility : AiAbility
{
    [SerializeField] private FencerRig rig;

    // 칼 자세: 휘두르는 면 각도·면 기울기·팔 각도(도)
    private struct Pose
    {
        public float swing, tilt, arm;

        public Pose(float swing, float tilt, float arm)
        {
            this.swing = swing;
            this.tilt = tilt;
            this.arm = arm;
        }

        public static Pose Lerp(Pose a, Pose b, float k) =>
            new(Mathf.LerpUnclamped(a.swing, b.swing, k), Mathf.LerpUnclamped(a.tilt, b.tilt, k), Mathf.LerpUnclamped(a.arm, b.arm, k));
    }

    private SkyFencerSlashComboDataSO settings;
    private FencerComboRunner combo;
    private readonly HashSet<PlayerHealth> struck1 = new(), struck2 = new();
    private readonly Collider2D[] hits = new Collider2D[8];
    private LayerMask playerLayer;
    private int face;
    private float recoverLean;
    private Vector2 cut1From, cut1Path, cut2From, cut2Path, recoverOffset;
    private Pose startPose, lastPose, recoverPose, restPose;
    private bool cut1Visible;
    // 0 준비, 1 1타, 2 틈, 3 2타, 4 마무리
    private int stage;

    public int Stage => stage;
    /// <summary>1타·2타 비행 경로(시작 자리 기준, 칸 — 수평만, y는 항상 0).</summary>
    public Vector2 Cut1Path => cut1Path;
    public Vector2 Cut2Path => cut2Path;
    public int Cut1Hits => struck1.Count;
    public int Cut2Hits => struck2.Count;
    /// <summary>1타가 머리 뒤를 넘어 궤적·판정을 시작했는지.</summary>
    public bool Cut1Visible => cut1Visible;
    public override bool IsBodyAttackActive => false;

    private Pose WindupPose => new(settings.windupSwing, settings.cut1Tilt, settings.windupArm);
    private Pose Cut1EndPose => new(settings.cut1EndSwing, settings.cut1Tilt, settings.cut1EndArm);
    private Pose Cut2EndPose => new(settings.cut2EndSwing, settings.cut2EndTilt, settings.cut2EndArm);
    private Vector2 WindupOffset => new(-settings.raiseOffset.x, settings.raiseOffset.y);

    private void Awake()
    {
        settings = (SkyFencerSlashComboDataSO)data;
        if (rig == null) rig = GetComponent<FencerRig>();
        combo = GetComponent<FencerComboRunner>();
        playerLayer = LayerMask.GetMask("Player");
    }

    private void OnDisable() => Cleanup();

    private void Apply(Pose pose)
    {
        rig.BladeDirection3D = FencerSlashComboAbility.Direction(pose.swing, pose.tilt);
        rig.ArmTarget = pose.arm;
    }

    protected override void OnWindupStart()
    {
        if (rig == null)
        {
            StopAbility();
            return;
        }
        face = FencerMotion.FacePlayer(controller);
        controller.IgnoreExternalForces = true;
        // 지금 보이는 칼(화면 평면, 화면 각도 A = -swing)과 팔에서 시작한다.
        startPose = new Pose(-Mathf.DeltaAngle(0f, rig.BladeAngle), 0f, rig.ArmAngle);
        rig.ResetPose();
        rig.BladeDirect = true;
        rig.Blade3D = true;
        Apply(startPose);
        rig.OrbitSpeed = settings.windupOrbitSpeed;
        rig.LeanScale = settings.leanScale;
        struck1.Clear();
        struck2.Clear();
        stage = 0;
        cut1Visible = false;
        cut1Path = cut2Path = Vector2.zero;
    }

    protected override void OnWindup(float t)
    {
        float k = Mathf.Clamp01(t / Mathf.Max(.01f, data.windupTime));
        float e = 1f - (1f - k) * (1f - k) * (1f - k);
        // 젖히는 동안(앞 60%) 플레이어가 뒤로 넘어가면 다시 돌아선다.
        if (k < .6f) face = FencerMotion.FacePlayer(controller);
        Apply(Pose.Lerp(startPose, WindupPose, e));
        rig.BodyOffset = WindupOffset * e;
        rig.ExtraLean = settings.windupLean * e;
        // 그 자리에 떠서 젖힌다(높이를 바꾸지 않는다).
        controller.Velocity = Vector2.MoveTowards(controller.Velocity, Vector2.zero, 60f * Time.deltaTime);
    }

    protected override void OnExecuteStart()
    {
        lastPose = WindupPose;
        Apply(lastPose);
        rig.BodyOffset = WindupOffset;
        rig.ExtraLean = settings.windupLean;
        rig.OrbitSpeed = settings.executeOrbitSpeed;
        rig.ApplyPose();
        stage = 1;
        cut1Visible = false;
        cut1From = transform.position;
        cut1Path = PlanCut1();
        rig.LimitTravel2D(cut1From, cut1Path, cut1Path.magnitude);
        // 속도는 다음 고정 틱부터 적용되므로 실행 첫 프레임부터 날기 시작한다(긴 프레임에서 첫 이동을 놓치지 않게).
        controller.Velocity = SkyFencerFlight.Advance(transform.position, cut1From, cut1Path, settings.cut1Time, 0f);
    }

    // 1타 경로: 플레이어 앞 stopDistance 자리까지 수평으로만(minAdvance~maxAdvance). 높이는 바꾸지 않는다 — 플레이어가 고도를 바꾸면 피한다.
    // 준비 후반에 플레이어가 몸을 지나 뒤로 넘어갔으면 앞으로 짧게만 나아간다. 몸 쓸기로 지형 앞까지 줄인다.
    private Vector2 PlanCut1()
    {
        float along = settings.minAdvance;
        if (SkyFencerFlight.TryGetPlayer(out Vector2 player))
        {
            float offset = (player.x - transform.position.x) * face;
            along = offset <= settings.stopDistance ? settings.minAdvance
                : Mathf.Clamp(offset - settings.stopDistance, settings.minAdvance, Mathf.Max(settings.minAdvance, settings.maxAdvance));
        }
        return Clear(new Vector2(along * face, 0f));
    }

    // 2타 경로: 앞으로 cut2Advance(수평만, 몸 쓸기로 지형 앞까지).
    private Vector2 PlanCut2() => Clear(new Vector2(settings.cut2Advance * face, 0f));

    private Vector2 Clear(Vector2 path)
    {
        float length = path.magnitude;
        if (length < 1e-4f) return Vector2.zero;
        Vector2 direction = path / length;
        return direction * SkyFencerFlight.ClearBody(controller, transform.position, direction, length, settings.wallMargin, out _);
    }

    protected override void OnExecute(float t)
    {
        float cut2End = CutsEnd;
        // 단계는 지금 시각까지 차례로 올린다. 긴 프레임이 한 번에 여러 단계를 건너뛰어도 각 베기는 자기 피해·적중 기록으로
        // 끝 자세까지 판정하고, 1타 잔상 정리·2타 시작(소리·비행 경로)도 빠지지 않는다.
        if (stage == 1 && t >= settings.cut1Time)
        {
            FinishCut(Cut1EndPose, settings.cut1Lean, settings.slash1DamageInfo.damage, struck1);
            stage = 2;
            // 틈이 0.2초보다 짧으면 1타 잔상이 2타 시작 전에 사라지도록 줄인다.
            rig.EndSwing(settings.cut2Start - settings.cut1Time);
        }
        if (stage == 2 && t >= settings.cut2Start)
        {
            stage = 3;
            lastPose = Cut1EndPose;
            cut2From = transform.position;
            cut2Path = PlanCut2();
            rig.LimitTravel2D(cut2From, cut2Path, cut2Path.magnitude);
            rig.BeginSwing();
            FencerMotion.Play(feedbackPlayer, settings.slash2Feedback, BladeMiddle(), face, controller);
        }
        if (stage == 3 && t >= cut2End)
        {
            FinishCut(Cut2EndPose, settings.cut2Lean, settings.slash2DamageInfo.damage, struck2);
            stage = 4;
            rig.EndSwing(.2f);
        }

        Pose pose;
        Vector2 velocity;
        float lean;
        Vector2 offset = settings.lungeOffset;
        switch (stage)
        {
            case 1:
            {
                float e = Ease(t / settings.cut1Time);
                pose = Pose.Lerp(WindupPose, Cut1EndPose, e);
                velocity = SkyFencerFlight.Advance(transform.position, cut1From, cut1Path, settings.cut1Time, t);
                // 당긴 자세에서 플레이어 쪽으로 몸을 내밀고, 들었던 기수를 숙인다.
                offset = Vector2.Lerp(WindupOffset, settings.lungeOffset, e);
                lean = Mathf.Lerp(settings.windupLean, settings.cut1Lean, e);
                break;
            }
            case 2:
            {
                float k = Mathf.Clamp01((t - settings.cut1Time) / Mathf.Max(.01f, settings.cut2Start - settings.cut1Time));
                // 내려벤 칼이 반동으로 조금 튀어 올랐다 돌아온다. 1타 동안 다 못 간 거리는 틈에서 마저 간다.
                pose = Cut1EndPose;
                pose.swing -= 5f * Mathf.Sin(k * Mathf.PI);
                velocity = SkyFencerFlight.Advance(transform.position, cut1From, cut1Path, settings.cut1Time, t);
                lean = settings.cut1Lean;
                break;
            }
            case 3:
            {
                float e = Ease((t - settings.cut2Start) / settings.cut2Time);
                pose = Pose.Lerp(Cut1EndPose, Cut2EndPose, e);
                velocity = SkyFencerFlight.Advance(transform.position, cut2From, cut2Path, settings.cut2Time, t - settings.cut2Start);
                lean = Mathf.Lerp(settings.cut1Lean, settings.cut2Lean, e);
                break;
            }
            default:
                pose = Cut2EndPose;
                velocity = Vector2.MoveTowards(controller.Velocity, Vector2.zero, 25f * Time.deltaTime);
                lean = settings.cut2Lean;
                break;
        }

        controller.Velocity = velocity;
        Apply(pose);
        rig.BodyOffset = offset;
        rig.ExtraLean = lean;
        rig.ApplyPose();
        if (stage == 1) SweepCut1(pose);
        else if (stage == 3) Sweep(lastPose, pose, settings.slash2DamageInfo.damage, struck2);
        lastPose = pose;
    }

    // 두 베기가 끝나는 시각(실행 시작 기준). 실행 시간을 이보다 짧게 고쳐도 두 번 다 벤 뒤 회수한다.
    private float CutsEnd => settings.cut2Start + settings.cut2Time;

    protected override bool CanFinishExecute(float elapsed) => elapsed >= Mathf.Max(data.executeTime, CutsEnd);

    // 베기 끝 자세까지 남은 구간을 판정하고 칼을 끝 자세(몸은 내민 자리)에 둔다.
    private void FinishCut(Pose end, float lean, float damage, HashSet<PlayerHealth> struck)
    {
        Apply(end);
        rig.BodyOffset = settings.lungeOffset;
        rig.ExtraLean = lean;
        rig.ApplyPose();
        if (stage == 1) SweepCut1(end);
        else Sweep(lastPose, end, damage, struck);
        lastPose = end;
    }

    // 1타는 칼이 머리 뒤를 넘어 cut1VisibleFrom에 닿은 순간부터 궤적을 그리고 벤다(소리도 이때 낸다).
    // 긴 프레임 한 번에 그 각도를 지나쳤으면, 지난 자리를 그 각도에서 자른 자세를 궤적의 첫 기록·판정 시작으로 쓴다.
    private void SweepCut1(Pose pose)
    {
        if (!cut1Visible)
        {
            if (pose.swing < settings.cut1VisibleFrom) return;
            float span = pose.swing - lastPose.swing;
            float k = span > 1e-4f ? Mathf.Clamp01((settings.cut1VisibleFrom - lastPose.swing) / span) : 1f;
            lastPose = Pose.Lerp(lastPose, pose, k);
            cut1Visible = true;
            float angle = rig.ProjectBlade(FencerSlashComboAbility.Direction(lastPose.swing, lastPose.tilt), rig.BladeAngle, out float length, out _);
            Vector2 hand = rig.HandLocalAt(lastPose.arm);
            rig.BeginSwing(rig.ModelPoint(hand), rig.ModelPoint(hand + FencerRig.BladeLocalDirection(angle) * (rig.BladeReach * length)),
                (1f - k) * Time.deltaTime);
            FencerMotion.Play(feedbackPlayer, settings.slash1Feedback, BladeMiddle(), face, controller);
        }
        Sweep(lastPose, pose, settings.slash1DamageInfo.damage, struck1);
    }

    // 칼날은 처음과 끝에서 느리고 가운데에서 가장 빠르다.
    private static float Ease(float k)
    {
        k = Mathf.Clamp01(k);
        return k * k * (3f - 2f * k);
    }

    // 지난 판정 이후의 자세 변화를 나눠, 각 자세에서 보이는 칼날(투영한 길이 기준 hitInner~hitReach)을 한 상자로 덮는다.
    // 투영 각도는 칼이 화면 안쪽·바깥쪽으로 누울 때 면 각도보다 빨리 돌므로 면 각도 변화의 1.5배로 나눈다.
    private void Sweep(Pose from, Pose to, float damage, HashSet<PlayerHealth> struck)
    {
        if (controller.Motor == null || !controller.CanDealContactDamage || damage <= 0f) return;
        float span = Mathf.Max(Mathf.Abs(to.swing - from.swing) * 1.5f, Mathf.Max(Mathf.Abs(to.arm - from.arm), Mathf.Abs(to.tilt - from.tilt)));
        int steps = Mathf.Max(1, Mathf.CeilToInt(span / settings.hitStepDegrees));
        RaycastMotor2D.InvalidateAttackQuerySync();
        for (int i = 1; i <= steps; i++)
        {
            Pose pose = Pose.Lerp(from, to, (float)i / steps);
            float angle = rig.ProjectBlade(FencerSlashComboAbility.Direction(pose.swing, pose.tilt), rig.BladeAngle, out float length, out _);
            float inner = settings.hitInner * length, reach = settings.hitReach * length;
            Vector2 local = FencerRig.BladeLocalDirection(angle);
            Vector2 center = rig.ModelPoint(rig.HandLocalAt(pose.arm) + local * ((inner + reach) * .5f));
            var size = new Vector2(Mathf.Max(.05f, reach - inner), settings.hitThickness);
            Vector2 direction = rig.ModelDirection(local);
            float boxAngle = Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg;
            int count = controller.Motor.OverlapAttackBox(center, size, boxAngle, hits, playerLayer);
            for (int h = 0; h < count; h++)
            {
                var health = hits[h] != null ? hits[h].GetComponentInParent<PlayerHealth>() : null;
                if (health != null && struck.Add(health)) controller.RequestTouchDamage(health, damage, false);
            }
        }
    }

    private Vector2 BladeMiddle() => rig.BladePoint(rig.BladeAngle, rig.BladeReach * rig.BladeLength * .6f);

    protected override void OnRecoverStart()
    {
        if (rig.SwingEmitting) rig.EndSwing(.2f);
        stage = 4;
        rig.ClearTravelLimit();
        recoverPose = lastPose;
        recoverOffset = rig.BodyOffset;
        recoverLean = rig.ExtraLean;
        // 기본 자세(화면 평면의 restBladeAngle)로 칼을 '뒤로' 내린다 — 앞으로 돌리면 세 번째 베기처럼 보이므로 면 각도를 뒤쪽으로 맞춘다.
        float restSwing = -rig.RestBladeAngle;
        while (restSwing > recoverPose.swing) restSwing -= 360f;
        while (restSwing < recoverPose.swing - 360f) restSwing += 360f;
        restPose = new Pose(restSwing, 0f, 0f);
    }

    protected override void OnRecover(float t)
    {
        float k = Mathf.Clamp01(t / Mathf.Max(.01f, data.recoverTime));
        float s = k * k * (3f - 2f * k);
        Apply(Pose.Lerp(recoverPose, restPose, s));
        rig.OrbitSpeed = Mathf.Lerp(settings.executeOrbitSpeed, 150f, s);
        rig.BodyOffset = Vector2.Lerp(recoverOffset, Vector2.zero, s);
        rig.ExtraLean = Mathf.Lerp(recoverLean, 0f, s);
        controller.Velocity = Vector2.MoveTowards(controller.Velocity, Vector2.zero, 25f * Time.deltaTime);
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
        if (rig != null) rig.ResetPose();
        if (controller != null) controller.IgnoreExternalForces = false;
    }
}
