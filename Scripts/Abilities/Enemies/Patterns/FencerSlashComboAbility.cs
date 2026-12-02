using System.Collections.Generic;
using UnityEngine;

// Fencer 근접 2연타(2026-12-02 5차 — 평면 게임이지만 입체로 휘두른다. Hollow Knight 영혼 전사처럼 화면이 아니라 바라보는 쪽(왼쪽·오른쪽)을 향해 벤다).
// 칼 방향은 3D로 정한다: 휘두르는 면 안의 각도 swing(0 = 위, + = 앞, - = 뒤)과 면 기울기 tilt(+ = 위쪽이 화면 안쪽·아래쪽이 화면 쪽).
// FencerRig가 이 방향을 화면에 투영해 각도·보이는 길이(원근)·앞뒤(코어 앞/뒤에 그림)를 정하고, 어깨 관절(팔 각도)이 손을 옮긴다.
// 준비: 플레이어를 보고 어깨를 돌려 손을 들며 큰 검을 머리 뒤로 젖힌다(화면 안쪽 — 코어 뒤에 그림). 몸은 뒤로 당기며 젖힌다.
// 실행: 1타 — 플레이어 앞까지 미끄러져 들어가며 몸을 내밀고, 칼이 머리 위(화면 안쪽으로 누워 짧아 보임)를 넘어 정면(가장 길게)을
//       지나 앞 아래(화면 쪽 — 코어 앞에 그림)로 내려온다. 손은 위·뒤에서 앞 아래로 내려온다. 머리 뒤에서 넘어오는 동안은 궤적·판정이 없다.
//       짧은 틈 뒤 2타 — 앞 아래에서 정면을 지나 몸 앞(화면 쪽)으로 올려벤다. 손은 앞 아래에서 위로 올라간다.
//       두 베기의 궤적(FencerSlashRibbon — 칼끝이 지난 길)은 플레이어 쪽으로 볼록한 초승달이다. 베는 동안 속도 기울기를 줄인다(leanScale).
//       판정은 보이는 칼(투영한 길이)이 이번 프레임에 휩쓴 자리를 모터의 OverlapAttackBox로 나눠 덮고, 타마다 Player를 한 번만 맞힌다.
// 회수: 칼을 위(화면 평면)로 세우고 팔·몸을 제자리로 돌린다.
// 준비부터 회수까지 넉백을 무시한다. 발판 끝에서는 앞으로 나가지 않는다.
public sealed class FencerSlashComboAbility : AiAbility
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

    private FencerSlashComboDataSO settings;
    private FencerComboRunner combo;
    private readonly HashSet<PlayerHealth> struck1 = new(), struck2 = new();
    private readonly Collider2D[] hits = new Collider2D[8];
    private LayerMask playerLayer;
    private int face;
    private float advance1, cut1StartX, cut2StartX, recoverLean;
    private Pose startPose, lastPose, recoverPose;
    private Vector2 recoverOffset;
    private bool cut1Visible;
    // 0 준비, 1 1타, 2 틈, 3 2타, 4 마무리
    private int stage;

    public int Stage => stage;
    public float Advance1 => advance1;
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
        settings = (FencerSlashComboDataSO)data;
        if (rig == null) rig = GetComponent<FencerRig>();
        combo = GetComponent<FencerComboRunner>();
        playerLayer = LayerMask.GetMask("Player");
    }

    private void OnDisable() => Cleanup();

    /// <summary>
    /// 휘두르는 면 각도 swing(도, 0 = 위, + = 앞)과 면 기울기 tilt(도, + = 위쪽이 화면 안쪽)로 칼 3D 방향을 만든다
    /// (오른쪽을 볼 때 x = 앞, y = 위, z = 화면 쪽). 기울기 0이면 화면 평면(화면 각도 = -swing)이고, 기울수록 위·아래를 가리킬 때
    /// 화면 안쪽·바깥쪽으로 누워 짧아 보인다. 정면(swing 90)은 기울기와 상관없이 가장 길다.
    /// </summary>
    public static Vector3 Direction(float swing, float tilt)
    {
        float s = swing * Mathf.Deg2Rad, a = tilt * Mathf.Deg2Rad;
        float cos = Mathf.Cos(s);
        return new Vector3(Mathf.Sin(s), cos * Mathf.Cos(a), -cos * Mathf.Sin(a));
    }

    private void Apply(Pose pose)
    {
        rig.BladeDirection3D = Direction(pose.swing, pose.tilt);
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
        advance1 = 0f;
        cut1Visible = false;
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
        controller.Velocity.x = Mathf.MoveTowards(controller.Velocity.x, 0f, 30f * Time.deltaTime);
    }

    protected override void OnExecuteStart()
    {
        // 바라보는 쪽 기준 거리(부호 있음). 준비 후반에 플레이어가 몸을 지나 뒤로 넘어갔으면 앞으로 짧게만 내딛는다.
        float along = FencerMotion.PlayerOffsetX(controller) * face;
        advance1 = float.IsNaN(along) || along <= settings.stopDistance
            ? settings.minAdvance
            : Mathf.Clamp(along - settings.stopDistance, settings.minAdvance, Mathf.Max(settings.minAdvance, settings.maxAdvance));
        lastPose = WindupPose;
        Apply(lastPose);
        rig.BodyOffset = WindupOffset;
        rig.ExtraLean = settings.windupLean;
        rig.OrbitSpeed = settings.executeOrbitSpeed;
        rig.ApplyPose();
        cut1StartX = cut2StartX = transform.position.x;
        rig.LimitTravel(cut1StartX, face, advance1);
        stage = 1;
        cut1Visible = false;
        // 속도는 다음 고정 틱부터 적용되므로 실행 첫 프레임부터 미끄러지기 시작한다(긴 프레임에서 첫 이동을 놓치지 않게).
        controller.Velocity.x = face * Advance(advance1, settings.cut1Time, cut1StartX, 0f);
    }

    protected override void OnExecute(float t)
    {
        float cut2End = CutsEnd;
        // 단계는 지금 시각까지 차례로 올린다. 긴 프레임이 한 번에 여러 단계를 건너뛰어도 각 베기는 자기 피해·적중 기록으로
        // 끝 자세까지 판정하고, 1타 잔상 정리·2타 시작(소리·이동 구간)도 빠지지 않는다.
        if (stage == 1 && t >= settings.cut1Time)
        {
            FinishCut(Cut1EndPose, 0f, settings.slash1DamageInfo.damage, struck1);
            stage = 2;
            // 틈이 0.2초보다 짧으면 1타 잔상이 2타 시작 전에 사라지도록 줄인다.
            rig.EndSwing(settings.cut2Start - settings.cut1Time);
        }
        if (stage == 2 && t >= settings.cut2Start)
        {
            stage = 3;
            lastPose = Cut1EndPose;
            cut2StartX = transform.position.x;
            rig.LimitTravel(cut2StartX, face, settings.cut2Advance);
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
        float speed, lean;
        Vector2 offset = settings.lungeOffset;
        switch (stage)
        {
            case 1:
            {
                float e = Ease(t / settings.cut1Time);
                pose = Pose.Lerp(WindupPose, Cut1EndPose, e);
                speed = Advance(advance1, settings.cut1Time, cut1StartX, t);
                // 당긴 자세에서 플레이어 쪽으로 몸을 내밀고, 젖혔던 몸을 세운다.
                offset = Vector2.Lerp(WindupOffset, settings.lungeOffset, e);
                lean = Mathf.Lerp(settings.windupLean, 0f, e);
                break;
            }
            case 2:
            {
                float k = Mathf.Clamp01((t - settings.cut1Time) / Mathf.Max(.01f, settings.cut2Start - settings.cut1Time));
                // 내려벤 칼이 반동으로 조금 튀어 올랐다 돌아온다.
                pose = Cut1EndPose;
                pose.swing -= 5f * Mathf.Sin(k * Mathf.PI);
                // 1타 동안 다 못 들어간 거리는 틈에서 마저 들어간다.
                speed = Advance(advance1, settings.cut1Time, cut1StartX, t);
                lean = 0f;
                break;
            }
            case 3:
            {
                float e = Ease((t - settings.cut2Start) / settings.cut2Time);
                pose = Pose.Lerp(Cut1EndPose, Cut2EndPose, e);
                speed = Advance(settings.cut2Advance, settings.cut2Time, cut2StartX, t - settings.cut2Start);
                lean = settings.cut2Lean * e;
                break;
            }
            default:
                pose = Cut2EndPose;
                speed = 0f;
                lean = settings.cut2Lean;
                break;
        }

        if (speed > 0f && !FencerMotion.CanContinue(controller, face, settings.ledgeLookAhead, settings.ledgeCheckDepth)) speed = 0f;
        controller.Velocity.x = face * speed;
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
            float angle = rig.ProjectBlade(Direction(lastPose.swing, lastPose.tilt), rig.BladeAngle, out float length, out _);
            Vector2 hand = rig.HandLocalAt(lastPose.arm);
            rig.BeginSwing(rig.ModelPoint(hand), rig.ModelPoint(hand + FencerRig.BladeLocalDirection(angle) * (rig.BladeReach * length)),
                (1f - k) * Time.deltaTime);
            FencerMotion.Play(feedbackPlayer, settings.slash1Feedback, BladeMiddle(), face, controller);
        }
        Sweep(lastPose, pose, settings.slash1DamageInfo.damage, struck1);
    }

    // 정한 거리를 정한 시간에 고르게 나아간다. 지금 정한 속도는 다음 프레임까지 유지되므로, 다음 프레임 시각의 목표 위치까지
    // 남은 만큼을 그 시간으로 나눈다. 20fps처럼 긴 프레임에서도 덜 가거나(첫 프레임) 넘어가지(마지막 프레임) 않는다.
    private float Advance(float distance, float duration, float fromX, float elapsed)
    {
        float frame = Mathf.Max(Time.deltaTime, Time.fixedDeltaTime);
        float goal = distance * Mathf.Clamp01((elapsed + frame) / Mathf.Max(.01f, duration));
        float need = goal - Mathf.Abs(transform.position.x - fromX);
        return need > .005f ? Mathf.Min(need / frame, 2f * distance / Mathf.Max(.01f, duration)) : 0f;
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
            float angle = rig.ProjectBlade(Direction(pose.swing, pose.tilt), rig.BladeAngle, out float length, out _);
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
    }

    protected override void OnRecover(float t)
    {
        float k = Mathf.Clamp01(t / Mathf.Max(.01f, data.recoverTime));
        float s = k * k * (3f - 2f * k);
        // 칼을 위(화면 평면, 기울기 0)로 세우고 팔·몸을 제자리로 돌린다.
        Apply(Pose.Lerp(recoverPose, new Pose(0f, 0f, 0f), s));
        rig.OrbitSpeed = Mathf.Lerp(settings.executeOrbitSpeed, 150f, s);
        rig.BodyOffset = Vector2.Lerp(recoverOffset, Vector2.zero, s);
        rig.ExtraLean = Mathf.Lerp(recoverLean, 0f, s);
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
        if (rig != null) rig.ResetPose();
        if (controller != null) controller.IgnoreExternalForces = false;
    }
}
