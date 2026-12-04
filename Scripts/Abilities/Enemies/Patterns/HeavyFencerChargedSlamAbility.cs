using System.Collections.Generic;
using UnityEngine;

// HeavyFencer(헤비 펜서) 기 모아 내려찍기(2026-12-04 사용자 요청).
// 준비(기 모으기, 기본 0.35초): 플레이어를 보고 큰 검을 머리 위로 들어 올리며(칼끝 위·살짝 뒤) 추진기를 뿜으며 살짝 떠오르고 뒤로 젖힌다.
//   작은 검이 빨라지고, 큰 검에 기가 모이는 입자(chargeParticles)를 켠다. 끝 무렵에는 칼끝이 잘게 떨린다.
// 실행: 위에서 앞 아래로 점점 빨라지며 내려친다(궤적은 FencerSlashRibbon — 칼끝이 지난 길). 몸은 떠오른 자리에서 앞으로 내밀며
//   내려앉고 플레이어 쪽으로 조금 나아간다(발판 끝에서는 멈춘다). 칼끝이 바닥에 닿으면(FencerRig 바닥 보호가 칼을 바닥에서 멈춘 순간)
//   폭발한다: 폭발 효과·큰 진동(impactFeedback)을 내고 폭발 반지름 안 Player를 모터 OverlapAttackCircle로 맞힌다.
//   칼날 판정과 합쳐 Player는 한 번만 맞는다. 칼끝이 바닥에 닿지 않으면(낭떠러지 앞) 다 내려친 칼끝에서 터진다.
//   칼끝은 바닥에 조금 박힌 채(FencerRig.FloorGuardEmbed) holdTime 동안 머물고, 반동으로 몸이 살짝 튀었다 가라앉는다.
// 회수: 칼을 뽑아 기본 자세 각도로 세운다.
// 이동은 controller.Velocity만 바꾸고(나아가는 구간은 FencerRig.LimitTravel), 지형·판정 질의는 모터만 쓴다. 준비부터 회수까지 넉백을 무시한다.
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
    private ContactFilter2D playerFilter;
    private LayerMask playerLayer;
    private int face;
    private float startSwing, startArm, lastSwing, lastArm, startX, impactTime = -1f;
    private float recoverSwing, recoverArm, recoverLean;
    private Vector2 recoverOffset;
    // 0 준비, 1 내려치기, 2 박힘, 3 회수
    private int stage;

    public int Stage => stage;
    public bool Impacted => impactTime >= 0f;
    /// <summary>칼끝이 바닥에 닿은(또는 다 내려친) 시각(실행 시작 기준, 초). 아직이면 -1.</summary>
    public float ImpactTime => impactTime;
    /// <summary>마지막 폭발 자리(월드). 바닥에 닿았으면 칼끝 아래 바닥 점, 아니면 칼끝.</summary>
    public Vector2 LastImpactPoint { get; private set; }
    /// <summary>마지막 폭발이 바닥에서 일어났는지(false면 칼끝에서 공중 폭발).</summary>
    public bool ImpactOnFloor { get; private set; }
    public float Advance { get; private set; }
    public int BladeHits { get; private set; }
    public int ExplosionHits { get; private set; }
    public int Explosions { get; private set; }
    public override bool IsBodyAttackActive => false;

    private Vector2 ChargeOffset => new(-settings.chargePullBack, settings.chargeRise);

    private void Awake()
    {
        settings = (HeavyFencerChargedSlamDataSO)data;
        if (rig == null) rig = GetComponent<FencerRig>();
        combo = GetComponent<FencerComboRunner>();
        playerLayer = LayerMask.GetMask("Player");
        playerFilter.SetLayerMask(playerLayer);
        playerFilter.useTriggers = true;
    }

    private void OnDisable() => Cleanup();

    private void Apply(float swing, float tilt, float arm)
    {
        rig.BladeDirection3D = FencerSlashComboAbility.Direction(swing, tilt);
        rig.ArmTarget = arm;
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
        startSwing = -Mathf.DeltaAngle(0f, rig.BladeAngle);
        startArm = rig.ArmAngle;
        rig.ResetPose();
        rig.BladeDirect = true;
        rig.Blade3D = true;
        rig.LeanScale = settings.leanScale;
        rig.OrbitSpeed = settings.chargeOrbitSpeed;
        Apply(startSwing, 0f, startArm);
        struck.Clear();
        stage = 0;
        impactTime = -1f;
        Advance = 0f;
        BladeHits = ExplosionHits = Explosions = 0;
        ImpactOnFloor = false;
        LastImpactPoint = Vector2.zero;
        if (chargeParticles != null)
        {
            chargeParticles.Clear(true);
            chargeParticles.Play(true);
        }
    }

    protected override void OnWindup(float t)
    {
        float k = Mathf.Clamp01(t / Mathf.Max(.01f, data.windupTime));
        float e = 1f - (1f - k) * (1f - k) * (1f - k);
        // 들어 올리는 동안(앞 60%) 플레이어가 뒤로 넘어가면 다시 돌아선다.
        if (k < .6f) face = FencerMotion.FacePlayer(controller);
        // 끝 무렵 칼끝이 잘게 떨린다(기가 차오름).
        float lead = Mathf.Max(.01f, settings.trembleLead);
        float trembleK = Mathf.Clamp01((t - (data.windupTime - lead)) / lead);
        float tremble = settings.trembleDegrees * trembleK * Mathf.Sin(t * Mathf.PI * 2f * 22f);
        Apply(Mathf.Lerp(startSwing, settings.raiseSwing, e) + tremble, settings.swingTilt * e, Mathf.Lerp(startArm, settings.raiseArm, e));
        // 떠오름은 처음에 빠르고 끝에서 멈추듯 느려진다(추진기로 부드럽게 뜬다).
        float rise = 1f - (1f - k) * (1f - k);
        rig.BodyOffset = new Vector2(-settings.chargePullBack * e, settings.chargeRise * rise);
        rig.ExtraLean = settings.chargeLean * e;
        rig.JetBoost = settings.chargeJetBoost * e;
        controller.Velocity.x = Mathf.MoveTowards(controller.Velocity.x, 0f, 30f * Time.deltaTime);
    }

    protected override void OnExecuteStart()
    {
        // 바라보는 쪽 기준 거리(부호 있음). 플레이어가 멀면 그 차이만큼(최소·최대) 내려치며 나아간다.
        float along = FencerMotion.PlayerOffsetX(controller) * face;
        Advance = float.IsNaN(along) || along <= settings.stopDistance
            ? settings.minAdvance
            : Mathf.Clamp(along - settings.stopDistance, settings.minAdvance, Mathf.Max(settings.minAdvance, settings.maxAdvance));
        startX = transform.position.x;
        rig.LimitTravel(startX, face, Advance);
        stage = 1;
        lastSwing = settings.raiseSwing;
        lastArm = settings.raiseArm;
        Apply(lastSwing, settings.swingTilt, lastArm);
        rig.BodyOffset = ChargeOffset;
        rig.ExtraLean = settings.chargeLean;
        rig.JetBoost = 0f;
        rig.OrbitSpeed = settings.executeOrbitSpeed;
        rig.FloorGuardEmbed = settings.embedDepth;
        rig.ApplyPose();
        if (chargeParticles != null) chargeParticles.Stop(true, ParticleSystemStopBehavior.StopEmitting);
        rig.BeginSwing();
        FencerMotion.Play(feedbackPlayer, settings.swingFeedback, BladeMiddle(), face, controller);
        // 속도는 다음 고정 틱부터 적용되므로 실행 첫 프레임부터 나아가기 시작한다.
        controller.Velocity.x = face * AdvanceSpeed(0f);
    }

    protected override void OnExecute(float t)
    {
        if (stage == 1)
        {
            float k = Mathf.Clamp01(t / settings.slamTime);
            // 무거운 칼이 떨어지듯 점점 빨라진다.
            float e = k * k;
            float swing = Mathf.Lerp(settings.raiseSwing, settings.slamEndSwing, e);
            float arm = Mathf.Lerp(settings.raiseArm, settings.slamEndArm, e);
            Apply(swing, settings.swingTilt, arm);
            rig.BodyOffset = Vector2.Lerp(ChargeOffset, settings.slamOffset, Ease(k));
            rig.ExtraLean = Mathf.Lerp(settings.chargeLean, settings.slamLean, Ease(k));
            float speed = AdvanceSpeed(t);
            if (speed > 0f && !FencerMotion.CanContinue(controller, face, settings.ledgeLookAhead, settings.ledgeCheckDepth)) speed = 0f;
            controller.Velocity.x = face * speed;
            rig.ApplyPose();
            Sweep(lastSwing, lastArm, swing, arm);
            lastSwing = swing;
            lastArm = arm;
            // 바닥 보호가 칼을 들었다 = 칼끝이 바닥에 닿았다. 바닥이 없으면 다 내려쳤을 때 터진다.
            if (rig.FloorGuardLift > .5f || k >= 1f) Impact(t);
            return;
        }
        // 박힘: 칼끝을 바닥에 둔 채(바닥 보호가 칼을 바닥에 걸친다) 반동으로 몸이 살짝 튀었다 가라앉는다.
        float h = Mathf.Clamp01((t - impactTime) / Mathf.Max(.01f, settings.holdTime));
        Apply(settings.slamEndSwing, settings.swingTilt, settings.slamEndArm);
        rig.BodyOffset = settings.slamOffset + Vector2.up * (settings.recoilRise * Mathf.Sin(h * Mathf.PI));
        rig.ExtraLean = settings.slamLean;
        controller.Velocity.x = Mathf.MoveTowards(controller.Velocity.x, 0f, 60f * Time.deltaTime);
        rig.ApplyPose();
    }

    protected override bool CanFinishExecute(float elapsed) => Impacted && elapsed >= Mathf.Max(data.executeTime, impactTime + settings.holdTime);

    // 칼끝이 바닥에 닿았다(또는 다 내려쳤다). 폭발 효과·진동·판정을 한 번 낸다.
    private void Impact(float t)
    {
        stage = 2;
        impactTime = t;
        rig.ClearTravelLimit();
        rig.EndSwing(.25f);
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
        FencerMotion.Play(feedbackPlayer, settings.impactFeedback, point, face, controller);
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

    // 지난 판정 이후의 자세 변화를 나눠, 각 자세에서 보이는 칼날(hitInner~hitReach)을 한 상자로 덮는다(2연타와 같은 방식).
    private void Sweep(float fromSwing, float fromArm, float toSwing, float toArm)
    {
        float damage = settings.slamDamageInfo.damage;
        if (controller.Motor == null || !controller.CanDealContactDamage || damage <= 0f) return;
        float span = Mathf.Max(Mathf.Abs(toSwing - fromSwing) * 1.2f, Mathf.Abs(toArm - fromArm));
        int steps = Mathf.Max(1, Mathf.CeilToInt(span / settings.hitStepDegrees));
        RaycastMotor2D.InvalidateAttackQuerySync();
        for (int i = 1; i <= steps; i++)
        {
            float k = (float)i / steps;
            float swing = Mathf.Lerp(fromSwing, toSwing, k), arm = Mathf.Lerp(fromArm, toArm, k);
            float angle = rig.ProjectBlade(FencerSlashComboAbility.Direction(swing, settings.swingTilt), rig.BladeAngle, out float length, out _);
            float inner = settings.hitInner * length, reach = settings.hitReach * length;
            Vector2 local = FencerRig.BladeLocalDirection(angle);
            Vector2 center = rig.ModelPoint(rig.HandLocalAt(arm) + local * ((inner + reach) * .5f));
            var size = new Vector2(Mathf.Max(.05f, reach - inner), settings.hitThickness);
            Vector2 direction = rig.ModelDirection(local);
            int count = controller.Motor.OverlapAttackBox(center, size, Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg, hits, playerLayer);
            for (int h = 0; h < count; h++)
            {
                var health = hits[h] != null ? hits[h].GetComponentInParent<PlayerHealth>() : null;
                if (health == null || !struck.Add(health)) continue;
                controller.RequestTouchDamage(health, damage, false);
                BladeHits++;
            }
        }
    }

    // 정한 거리를 내려치는 시간에 고르게 나아간다(2연타와 같은 방식 — 긴 프레임에서도 덜 가거나 넘어가지 않는다).
    private float AdvanceSpeed(float elapsed)
    {
        float frame = Mathf.Max(Time.deltaTime, Time.fixedDeltaTime);
        float goal = Advance * Mathf.Clamp01((elapsed + frame) / Mathf.Max(.01f, settings.slamTime));
        float need = goal - Mathf.Abs(transform.position.x - startX);
        return need > .005f ? Mathf.Min(need / frame, 2f * Advance / Mathf.Max(.01f, settings.slamTime)) : 0f;
    }

    private static float Ease(float k)
    {
        k = Mathf.Clamp01(k);
        return k * k * (3f - 2f * k);
    }

    private Vector2 BladeMiddle() => rig.BladePoint(rig.BladeAngle, rig.BladeReach * rig.BladeLength * .6f);

    protected override void OnRecoverStart()
    {
        stage = 3;
        if (rig.SwingEmitting) rig.EndSwing(.2f);
        rig.ClearTravelLimit();
        rig.FloorGuardEmbed = 0f;
        // 지금 보이는 칼(바닥 보호가 든 각도 포함)에서 뽑기 시작한다.
        recoverSwing = -Mathf.DeltaAngle(0f, rig.BladeAngle);
        recoverArm = rig.ArmAngle;
        recoverOffset = rig.BodyOffset;
        recoverLean = rig.ExtraLean;
    }

    protected override void OnRecover(float t)
    {
        float k = Mathf.Clamp01(t / Mathf.Max(.01f, data.recoverTime));
        float s = k * k * (3f - 2f * k);
        // 칼을 뽑아 앞을 지나 기본 자세 각도(칼끝 위)로 세우고 팔·몸을 제자리로 돌린다.
        Apply(Mathf.Lerp(recoverSwing, -rig.RestBladeAngle, s), 0f, Mathf.Lerp(recoverArm, 0f, s));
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
        if (chargeParticles != null) chargeParticles.Stop(true, ParticleSystemStopBehavior.StopEmitting);
        if (rig != null) rig.ResetPose();
        if (controller != null) controller.IgnoreExternalForces = false;
    }
}
