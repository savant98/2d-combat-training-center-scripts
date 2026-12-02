using System.Collections.Generic;
using UnityEngine;

// Fencer 돌진 찌르기.
// 준비: 플레이어를 보고 큰 검을 정면으로 눕히며 몸을 뒤로 당긴다(작은 검은 계속 돈다). 겨눔이 끝나면 예고선이 실제 돌진 거리만큼 나타난다.
//       돌진 거리 = 플레이어까지 거리 + overshoot(최소·최대 제한). 벽이 있으면 칼끝이 벽에 닿는 자리, 발판이 끊기면 그 앞까지로 줄인다.
// 실행: 고속으로 돌진하며 찌른다. 칼끝 쪽 칼날 띠와 이번 프레임 이동분을 한 상자로 덮어 Player마다 한 번만 맞힌다.
//       계획한 거리에 닿거나, 벽(모터 OnWallHit)·발판 끝에 막히면 멈춘다. 칼끝이 벽에 닿으면 불꽃을 낸다.
// 회수: 짧게 미끄러져 멈춘 뒤 검을 세운다.
// 준비부터 회수까지 넉백을 무시한다.
public sealed class FencerLungeAbility : AiAbility
{
    [SerializeField] private FencerRig rig;

    private FencerLungeDataSO settings;
    private FencerComboRunner combo;
    private LaserPreviewLine preview;
    private readonly HashSet<PlayerHealth> struck = new();
    private readonly Collider2D[] hits = new Collider2D[8];
    private LayerMask playerLayer;
    private int face;
    private float startAngle, startX, slideFrom, planEndX;
    private Vector2 lastTip, wallPoint;
    private bool stopped, wallFeedbackPlayed, previewShown, wallSubscribed;

    public float Reach { get; private set; }
    public float Traveled { get; private set; }
    public bool HitsWall { get; private set; }
    public bool Stopped => stopped;
    public int StruckCount => struck.Count;
    public bool PreviewVisible => preview != null;
    public override bool IsBodyAttackActive => false;

    private void Awake()
    {
        settings = (FencerLungeDataSO)data;
        if (rig == null) rig = GetComponent<FencerRig>();
        combo = GetComponent<FencerComboRunner>();
        playerLayer = LayerMask.GetMask("Player");
    }

    private void OnDisable() => Cleanup();
    private void OnDestroy() => SetWallSubscription(false);

    protected override void OnWindupStart()
    {
        if (rig == null)
        {
            StopAbility();
            return;
        }
        face = FencerMotion.FacePlayer(controller);
        controller.IgnoreExternalForces = true;
        rig.ResetPose();
        rig.BladeDirect = true;
        startAngle = rig.BladeAngle;
        rig.BladeTarget = startAngle;
        rig.OrbitSpeed = 260f;
        struck.Clear();
        stopped = wallFeedbackPlayed = previewShown = false;
        Traveled = 0f;
        Reach = PlanReach();
        SetWallSubscription(true);
    }

    // 돌진이 끝나는 자리(planEndX)를 준비 시작에 정한다. 예고선 끝과 실제 칼끝이 같은 자리이고, 준비 중에 플레이어가 움직여도
    // 그 자리까지 찌른다. 준비 동안 감속하며 조금 밀려도 실행 시작에 남은 거리를 다시 재므로 끝 자리는 그대로다.
    private float PlanReach()
    {
        float distance = FencerMotion.PlayerDistanceX(controller);
        float wanted = float.IsInfinity(distance) ? settings.minReach
            : Mathf.Clamp(distance + settings.overshoot, settings.minReach, Mathf.Max(settings.minReach, settings.maxReach));
        // 찌르기 자세의 칼끝은 (당김을 푼) 기본 손 자리 앞 BladeReach에 있다. 벽까지는 기본 손 높이에서 수평으로 잰다.
        float reach = FencerMotion.ClearDistance(controller, face, wanted, rig.HandRestWorld, rig.BladeReach, settings.wallTipMargin,
            settings.floorProbeStep, settings.ledgeCheckDepth, out bool hitsWall, out wallPoint);
        HitsWall = hitsWall;
        planEndX = transform.position.x + face * reach;
        return reach;
    }

    // 지금 자리에서 계획한 끝 자리까지 남은 거리(칸).
    private float ReachFromHere => Mathf.Max(0f, (planEndX - transform.position.x) * face);

    protected override void OnWindup(float t)
    {
        float k = Mathf.Clamp01(t / settings.aimTime);
        float e = 1f - (1f - k) * (1f - k) * (1f - k);
        float remaining = Mathf.Max(0f, data.windupTime - t);
        float angle = Mathf.Lerp(startAngle, settings.aimAngle, e);
        if (remaining < settings.trembleLead) angle += settings.trembleDegrees * Mathf.Sin(t * 95f);
        rig.BladeTarget = angle;
        rig.BodyOffset = new Vector2(-settings.pullBack * e, 0f);
        controller.Velocity.x = Mathf.MoveTowards(controller.Velocity.x, 0f, 30f * Time.deltaTime);
        if (!previewShown && t >= settings.aimTime)
        {
            previewShown = true;
            rig.ApplyPose();
            ShowPreview(remaining + .25f);
        }
        if (preview != null)
        {
            // 예고선은 기본 손 자리에서 계획한 끝 자리의 칼끝까지다(당김·부유와 무관하게 끝이 고정).
            preview.SetOrigin(rig.HandRestWorld);
            preview.SetLength(ReachFromHere + rig.BladeReach);
            preview.SetDirection(Forward);
            preview.UpdatePreviewVisual(remaining, Mathf.Max(.05f, data.windupTime - settings.aimTime));
        }
    }

    private Vector2 Forward => face >= 0 ? Vector2.right : Vector2.left;

    protected override void OnExecuteStart()
    {
        ReturnPreview();
        rig.BladeTarget = settings.aimAngle;
        rig.ApplyPose();
        startX = transform.position.x;
        Reach = ReachFromHere;
        Traveled = 0f;
        lastTip = rig.BladeTipWorld;
        stopped = Reach <= .05f;
        rig.LimitTravel(startX, face, Reach);
        rig.ThrustEmitting = !stopped;
        rig.JetBoost = 5f;
        // 실행 첫 프레임부터 나아간다(속도는 다음 고정 틱부터 적용된다).
        if (!stopped) controller.Velocity.x = face * Mathf.Min(settings.lungeSpeed * (settings.accelTime > 0f ? .5f : 1f),
            Reach / Mathf.Max(Time.deltaTime, Time.fixedDeltaTime));
        FencerMotion.Play(feedbackPlayer, settings.dashFeedback, rig.CoreWorld, face, controller);
    }

    protected override void OnExecute(float t)
    {
        Traveled = Mathf.Abs(transform.position.x - startX);
        if (!stopped)
        {
            float remaining = Reach - Traveled;
            if (remaining <= .02f) Stop();
            else if (!FencerMotion.CanContinue(controller, face, settings.ledgeLookAhead, settings.ledgeCheckDepth)) Stop();
            else
            {
                float speed = settings.lungeSpeed * (settings.accelTime > 0f ? Mathf.Clamp01(t / settings.accelTime) : 1f);
                // 지금 정한 속도는 다음 프레임까지 유지되므로, 그 사이 계획한 거리를 넘지 않게 줄인다(20fps에서도).
                speed = Mathf.Min(speed, remaining / Mathf.Max(Time.deltaTime, Time.fixedDeltaTime));
                controller.Velocity.x = face * speed;
            }
        }
        if (stopped) controller.Velocity.x = 0f;
        // 당겼던 몸이 돌진과 함께 앞으로 풀린다.
        rig.BodyOffset = Vector2.MoveTowards(rig.BodyOffset, Vector2.zero, 10f * Time.deltaTime);
        rig.ApplyPose();
        SweepThrust();
        if (stopped && HitsWall && !wallFeedbackPlayed && Traveled >= Reach - .35f)
        {
            wallFeedbackPlayed = true;
            FencerMotion.Play(feedbackPlayer, settings.wallHitFeedback, wallPoint, face, controller);
        }
    }

    protected override bool CanFinishExecute(float elapsed) => stopped || elapsed >= data.executeTime;

    private void Stop()
    {
        stopped = true;
        controller.Velocity.x = 0f;
        rig.ThrustEmitting = false;
    }

    // 모터가 벽에 막았을 때(계획보다 먼저 막힌 경우) 바로 멈춘다.
    private void HandleWallHit()
    {
        if (State != AbilityState.Execute || stopped) return;
        float push = controller.Velocity.x;
        if (Mathf.Abs(push) < .001f || (push > 0f ? 1 : -1) != face) return;
        Stop();
        if (!wallFeedbackPlayed)
        {
            wallFeedbackPlayed = true;
            FencerMotion.Play(feedbackPlayer, settings.wallHitFeedback, rig.BladeTipWorld, face, controller);
        }
    }

    // 칼끝에서 hitLength만큼 뒤까지의 칼날 띠에, 이번 프레임 칼끝이 나아간 만큼을 더해 한 상자로 덮는다.
    private void SweepThrust()
    {
        if (controller.Motor == null || !controller.CanDealContactDamage) return;
        float damage = settings.lungeDamageInfo.damage;
        Vector2 tip = rig.BladeTipWorld;
        if (damage > 0f)
        {
            Vector2 direction = rig.BladeDirectionWorld;
            float advanced = Mathf.Max(0f, Vector2.Dot(tip - lastTip, direction));
            Vector2 rear = tip - direction * (settings.hitLength + advanced);
            float length = Vector2.Distance(rear, tip);
            float angle = Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg;
            RaycastMotor2D.InvalidateAttackQuerySync();
            int count = controller.Motor.OverlapAttackBox((rear + tip) * .5f, new Vector2(length, settings.hitThickness), angle, hits, playerLayer);
            for (int i = 0; i < count; i++)
            {
                var health = hits[i] != null ? hits[i].GetComponentInParent<PlayerHealth>() : null;
                if (health != null && struck.Add(health)) controller.RequestTouchDamage(health, damage, false);
            }
        }
        lastTip = tip;
    }

    protected override void OnRecoverStart()
    {
        rig.ThrustEmitting = false;
        rig.JetBoost = 0f;
        rig.ClearTravelLimit();
        // 계획한 거리에 닿아 멈춘 경우만 관성으로 조금 더 미끄러진다(벽·발판 끝에서는 미끄러지지 않는다).
        // 미끄러지는 거리 안에 벽이 있으면 칼끝이 벽 앞에서 멈추도록 이동 구간을 제한한다.
        slideFrom = 0f;
        if (stopped && !HitsWall && Traveled >= Reach - .05f)
        {
            float slideSpeed = settings.lungeSpeed * .12f;
            float allow = slideSpeed * settings.slideTime * .5f;
            if (controller.Motor != null)
            {
                var wall = controller.Motor.RaycastEnvironment(rig.HandRestWorld, Forward, rig.BladeReach + settings.wallTipMargin + allow);
                if (wall.collider != null) allow = Mathf.Max(0f, wall.distance - rig.BladeReach - settings.wallTipMargin);
            }
            if (allow > .01f)
            {
                slideFrom = face * slideSpeed;
                rig.LimitTravel(transform.position.x, face, allow);
            }
        }
    }

    protected override void OnRecover(float t)
    {
        float s = Mathf.Clamp01(t / settings.slideTime);
        float speed = Mathf.Lerp(slideFrom, 0f, s);
        if (speed != 0f && !FencerMotion.CanStep(controller, face, settings.ledgeLookAhead, settings.ledgeCheckDepth)) speed = slideFrom = 0f;
        controller.Velocity.x = speed;
        if (t >= settings.slideTime)
        {
            rig.BladeDirect = false;
            rig.BladeTarget = 0f;
        }
        rig.BodyOffset = Vector2.MoveTowards(rig.BodyOffset, Vector2.zero, 6f * Time.deltaTime);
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
        ReturnPreview();
        SetWallSubscription(false);
        if (rig != null) rig.ResetPose();
        if (controller != null) controller.IgnoreExternalForces = false;
    }

    private void ShowPreview(float duration)
    {
        if (settings.previewLinePrefab == null || WorldEntityPool.Instance == null || preview != null) return;
        preview = WorldEntityPool.Instance.Spawn(settings.previewLinePrefab, rig.HandRestWorld, Quaternion.identity);
        if (preview == null) return;
        // 기본 손 자리에서 시작해 돌진 뒤 칼끝이 닿는 자리까지 그린다.
        preview.Show(rig.HandRestWorld, Forward, ReachFromHere + rig.BladeReach, settings.previewWidth, settings.previewBlockMask, settings.previewColor, duration);
    }

    private void ReturnPreview()
    {
        if (preview == null) return;
        // 수명이 끝나 이미 풀로 돌아간 예고선은 다시 반환하지 않는다.
        if (preview.isActiveAndEnabled) preview.ForceReturnToPool();
        preview = null;
    }

    private void SetWallSubscription(bool subscribe)
    {
        if (controller == null || wallSubscribed == subscribe) return;
        if (subscribe) controller.OnWallHit += HandleWallHit;
        else controller.OnWallHit -= HandleWallHit;
        wallSubscribed = subscribe;
    }
}
