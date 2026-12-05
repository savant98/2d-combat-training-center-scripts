using System.Collections.Generic;
using UnityEngine;

// Fencer 돌진 찌르기.
// 준비: 플레이어를 보고 큰 검을 정면으로 눕히며 몸을 뒤로 당긴다(작은 검은 계속 돈다). 겨눔이 끝나면 예고선이 실제 돌진 거리만큼 나타난다.
//       돌진 거리 = 플레이어까지 거리 + overshoot(최소·최대 제한). 벽이 있으면 칼끝이 벽에 닿는 자리, 발판이 끊기면 그 앞까지로 줄인다.
// 실행: 고속으로 돌진하며 찌른다. 칼끝 쪽 칼날 띠와 이번 프레임 이동분을 한 상자로 덮어 Player마다 한 번만 맞힌다.
//       데이터에 바람 범위(windBelow·windAbove)가 있으면(헤비 펜서 4차, 2026-12-05 사용자 요청) 돌진하는 동안 큰 검을 중심으로
//       칼날보다 넓은 바람 가르기 상자도 같은 방식으로 판정하고, 바람 효과(FencerLungeWind, 표시 전용)를 같은 자리·크기로 낸다.
//       계획한 거리에 닿거나, 벽(모터 OnWallHit)·발판 끝에 막히면 멈춘다. 칼끝이 벽에 닿으면 불꽃을 낸다.
// 회수: 짧게 미끄러져 멈춘 뒤 검을 세운다.
// 준비부터 회수까지 넉백을 무시한다.
// 물러나기(헤비 펜서 5차, 2026-12-05 사용자 요청 — 플레이어를 바라보고 뒤로 길게 빠진 뒤 공격, 돌진 최대 사거리보다 뒤로 가지 않음,
//   충분히 뒤에 있으면 바로 돌진): 데이터에 backOffDistance가 있으면 준비 첫머리에 플레이어까지 그 거리(최대 maxReach - overshoot)가 되도록
//   바라보는 반대쪽으로 빠르게 물러나며 큰 검을 미리 겨눈다(벽·발판 끝 앞까지 — FencerMotion.ClearDistance, 이동 구간은 FencerRig.LimitTravel).
//   물러날 거리가 backOffMinDistance보다 짧으면 물러나지 않는다. 물러난 뒤 다시 플레이어를 보고 겨누기(windupTime)를 시작하며,
//   돌진 거리는 그때 정한다. 0이면 끈다(펜서·스카이 펜서 — 예전과 같다).
public sealed class FencerLungeAbility : AiAbility
{
    [SerializeField] private FencerRig rig;
    [Tooltip("바람 가르기 효과(표시 전용)입니다. 데이터에 바람 범위가 없으면 쓰지 않습니다(비워 둬도 됩니다).")]
    [SerializeField] private FencerLungeWind wind;

    private FencerLungeDataSO settings;
    private FencerComboRunner combo;
    private LaserPreviewLine preview;
    private readonly HashSet<PlayerHealth> struck = new();
    private readonly Collider2D[] hits = new Collider2D[8];
    private LayerMask playerLayer;
    private int face;
    private float startAngle, startX, slideFrom, planEndX, aimStartedAt, backStartX, backDuration, backFromAngle;
    private Vector2 lastTip, wallPoint;
    private bool stopped, wallFeedbackPlayed, previewShown, wallSubscribed, backingOff;
    // 물러날 때 벽 앞에 남기는 여유(칸)와 몸을 뒤로 젖히는 기울기(도, 양수 = 뒤)
    private const float BackOffWallMargin = .2f, BackOffLean = 8f;

    public float Reach { get; private set; }
    public float Traveled { get; private set; }
    public bool HitsWall { get; private set; }
    public bool Stopped => stopped;
    public int StruckCount => struck.Count;
    public bool PreviewVisible => preview != null;
    /// <summary>바람 가르기 판정을 쓰는지(데이터에 바람 범위가 있는지).</summary>
    public bool WindEnabled => settings != null && settings.windBelow + settings.windAbove > 0f;
    /// <summary>검증용: 칼날 판정에는 닿지 않고 바람 판정으로 맞힌 횟수, 마지막 바람 판정 상자(월드 중심·크기·각도).</summary>
    public int WindHits { get; private set; }
    public Vector2 LastWindCenter { get; private set; }
    public Vector2 LastWindSize { get; private set; }
    public float LastWindAngle { get; private set; }
    public FencerLungeWind Wind => wind;
    /// <summary>검증용: 이번 준비에서 물러나기로 정한 거리(칸, 0 = 물러나지 않음)·실제로 물러난 거리, 지금 물러나는 중인지,
    /// 겨누기를 시작한 시각(준비 시작 기준 초)과 그때 플레이어까지 수평 거리.</summary>
    public float BackOffPlanned { get; private set; }
    public float BackOffTraveled { get; private set; }
    public bool BackingOff => backingOff;
    public float AimStartedAt => aimStartedAt;
    public float AimDistance { get; private set; }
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
        WindHits = 0;
        LastWindSize = Vector2.zero;
        Reach = 0f;
        AimDistance = float.NaN;
        aimStartedAt = 0f;
        backingOff = PlanBackOff();
        if (!backingOff) BeginAim(0f);
        SetWallSubscription(true);
    }

    // 물러나기를 정한다: 플레이어까지 backOffDistance(돌진 최대 사거리 안)가 되도록, 벽·발판 끝 앞까지. 물러날 거리가 짧으면 물러나지 않는다.
    private bool PlanBackOff()
    {
        BackOffPlanned = BackOffTraveled = 0f;
        if (settings.backOffDistance <= 0f) return false;
        float distance = FencerMotion.PlayerDistanceX(controller);
        if (float.IsInfinity(distance)) return false;
        float target = Mathf.Min(settings.backOffDistance, Mathf.Max(0f, settings.maxReach - settings.overshoot));
        float wanted = target - distance;
        float least = Mathf.Max(.05f, settings.backOffMinDistance);
        if (wanted < least) return false;
        var box = GetComponent<BoxCollider2D>();
        float halfWidth = box != null ? box.size.x * .5f * Mathf.Abs(transform.lossyScale.x) : .5f;
        float clear = FencerMotion.ClearDistance(controller, -face, wanted, transform.position, halfWidth, BackOffWallMargin,
            settings.floorProbeStep, settings.ledgeCheckDepth, out _, out _);
        if (clear < least) return false;
        BackOffPlanned = clear;
        backStartX = transform.position.x;
        backDuration = Mathf.Max(.12f, clear / Mathf.Max(1f, settings.backOffSpeed));
        backFromAngle = startAngle;
        rig.LimitTravel(backStartX, -face, clear);
        rig.JetBoost = 3f;
        rig.ExtraLean = BackOffLean;
        // 백스텝과 같이 바라보는 쪽 기준으로 재생한다(앞쪽으로 추진을 뿜으며 뒤로 밀려난다).
        FencerMotion.Play(feedbackPlayer, settings.backOffFeedback, rig.CoreWorld, face, controller);
        return true;
    }

    // 플레이어를 바라본 채 처음 빠르고 끝에서 느려지게(ease-out) 물러나며 큰 검을 겨누는 각도로 미리 눕힌다.
    // 정한 거리에 닿거나, 발판 끝에 막히거나, 시간이 넘으면(벽에 막힘) 멈춘다.
    private void BackOff(float t)
    {
        BackOffTraveled = Mathf.Abs(transform.position.x - backStartX);
        float k = Mathf.Clamp01(t / backDuration);
        rig.BladeTarget = Mathf.Lerp(backFromAngle, settings.aimAngle, 1f - (1f - k) * (1f - k));
        float remaining = BackOffPlanned - BackOffTraveled;
        if (remaining <= .02f || t >= backDuration + .25f || !FencerMotion.CanContinue(controller, -face, settings.ledgeLookAhead, settings.ledgeCheckDepth))
        {
            backingOff = false;
            controller.Velocity.x = 0f;
            rig.ClearTravelLimit();
            rig.JetBoost = 0f;
            rig.ExtraLean = 0f;
            return;
        }
        float peak = 2f * BackOffPlanned / backDuration;
        controller.Velocity.x = -face * Mathf.Max(peak * (1f - k), peak * .25f);
        rig.ExtraLean = BackOffLean * (1f - k);
    }

    // 겨누기를 시작한다(물러난 뒤라면 다시 플레이어를 본다). 돌진 거리와 예고선은 여기서부터 정한다.
    private void BeginAim(float t)
    {
        aimStartedAt = t;
        if (BackOffPlanned > 0f) face = FencerMotion.FacePlayer(controller);
        startAngle = rig.BladeAngle;
        rig.BladeTarget = startAngle;
        previewShown = false;
        AimDistance = FencerMotion.PlayerDistanceX(controller);
        Reach = PlanReach();
        if (settings.aimFeedback != null) feedbackPlayer.Play(settings.aimFeedback, windupPoint ? windupPoint : transform);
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
        if (backingOff)
        {
            BackOff(t);
            if (backingOff) return;
            BeginAim(t);
        }
        // 아래는 겨누기 시작 기준 시각이다(물러나지 않으면 준비 시작과 같다).
        t -= aimStartedAt;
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

    // 물러나는 동안은 준비를 끝내지 않는다. 겨누기는 시작부터 windupTime 동안이다.
    protected override bool CanFinishWindup(float elapsed) => !backingOff && elapsed - aimStartedAt >= data.windupTime;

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
        if (!stopped && WindEnabled && wind != null) wind.Begin();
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
        if (wind != null) wind.End();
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
    // 바람 가르기가 켜져 있으면 돌진하는 동안 같은 방향의 더 넓은 상자(칼끝 앞 windAhead ~ 뒤 windLength, 칼날 축 위 windAbove ~ 아래 windBelow)도 덮는다.
    private void SweepThrust()
    {
        Vector2 tip = rig.BladeTipWorld;
        Vector2 direction = rig.BladeDirectionWorld;
        float advanced = Mathf.Max(0f, Vector2.Dot(tip - lastTip, direction));
        float angle = Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg;
        bool windy = WindEnabled && !stopped;
        Vector2 windCenter = Vector2.zero, windSize = Vector2.zero;
        if (windy)
        {
            // 칼날 축의 위쪽 법선(왼쪽을 볼 때도 월드 위를 향하게).
            var up = new Vector2(-direction.y, direction.x);
            if (up.y < 0f) up = -up;
            Vector2 front = tip + direction * settings.windAhead;
            Vector2 back = tip - direction * (settings.windLength + advanced);
            windSize = new Vector2(Vector2.Distance(back, front), settings.windAbove + settings.windBelow);
            windCenter = (front + back) * .5f + up * ((settings.windAbove - settings.windBelow) * .5f);
            LastWindCenter = windCenter;
            LastWindSize = windSize;
            LastWindAngle = angle;
            if (wind != null) wind.Follow(windCenter, windSize, angle, tip, direction);
        }
        float damage = settings.lungeDamageInfo.damage;
        if (controller.Motor != null && controller.CanDealContactDamage && damage > 0f)
        {
            Vector2 rear = tip - direction * (settings.hitLength + advanced);
            float length = Vector2.Distance(rear, tip);
            RaycastMotor2D.InvalidateAttackQuerySync();
            Strike(controller.Motor.OverlapAttackBox((rear + tip) * .5f, new Vector2(length, settings.hitThickness), angle, hits, playerLayer), damage);
            if (windy) WindHits += Strike(controller.Motor.OverlapAttackBox(windCenter, windSize, angle, hits, playerLayer), damage);
        }
        lastTip = tip;
    }

    // 이번 질의에 걸린 Player 중 아직 맞지 않은 쪽에 피해를 준다(칼날·바람을 합쳐 한 번). 새로 맞힌 수를 돌려준다.
    private int Strike(int count, float damage)
    {
        int dealt = 0;
        for (int i = 0; i < count; i++)
        {
            var health = hits[i] != null ? hits[i].GetComponentInParent<PlayerHealth>() : null;
            if (health == null || !struck.Add(health)) continue;
            controller.RequestTouchDamage(health, damage, false);
            dealt++;
        }
        return dealt;
    }

    protected override void OnRecoverStart()
    {
        rig.ThrustEmitting = false;
        rig.JetBoost = 0f;
        if (wind != null) wind.End();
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
        backingOff = false;
        ReturnPreview();
        SetWallSubscription(false);
        if (wind != null) wind.End();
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
