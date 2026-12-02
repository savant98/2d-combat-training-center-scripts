using System.Collections.Generic;
using UnityEngine;

// SkyFencer 급강하 돌진 찌르기(대각선).
// 준비: 플레이어를 보고 칼끝을 플레이어 쪽(수평 기준 아래 maxDownAngle·위 maxUpAngle 안)으로 겨누며, 몸을 그 방향으로 기울이고(pitchScale)
//       반대쪽으로 당긴다(pullBack). 겨눔(aimTime) 동안은 플레이어를 따라 방향·거리를 고치고, 겨눔이 끝나면 고정하고 예고선을 그린다.
//       돌진 거리 = 손에서 플레이어까지 거리 + overshoot(minReach~maxReach — 지상 펜서보다 길다). 몸이 지형에 닿기 전(CastBody),
//       칼끝이 지형에 닿기 전(모터 광선)까지로 줄인다.
// 실행: 지상 펜서와 같은 속도(lungeSpeed 27, 2026-12-02)로 그 방향으로 날며 찌른다. 칼은 FencerRig.BladeWorldAim으로 기울어진 몸에서도 돌진 방향을 가리킨다.
//       칼끝 쪽 칼날 띠와 이번 프레임 전진분을 한 상자로 덮어 Player마다 한 번만 맞힌다.
//       계획한 거리에 닿거나, 실제 칼끝이 지형에 닿거나(모터 광선), 몸이 막혀 나아가지 못하면 멈춘다. 칼끝이 바닥·벽에 닿으면 불꽃을 낸다.
// 회수: 계획 거리에 닿아 멈췄으면 그 방향으로 짧게 미끄러진 뒤 칼을 기본 자세로 내리고 몸을 세운다. 준비부터 회수까지 넉백을 무시한다.
public sealed class SkyFencerLungeAbility : AiAbility
{
    [SerializeField] private FencerRig rig;

    private SkyFencerLungeDataSO settings;
    private FencerComboRunner combo;
    private LaserPreviewLine preview;
    private readonly HashSet<PlayerHealth> struck = new();
    private readonly Collider2D[] hits = new Collider2D[8];
    private LayerMask playerLayer;
    private int face;
    private float startAngle, slideSpeed, recoverLean, stall;
    private Vector2 direction = Vector2.right, startPosition, planEnd, lastTip, wallPoint;
    private bool locked, stopped, wallFeedbackPlayed, wallSubscribed;

    /// <summary>돌진 방향(월드 단위 벡터)과 그 높이각(도, 위 +).</summary>
    public Vector2 Direction => direction;
    public float AimElevation => SkyFencerFlight.Elevation(direction);
    public float Reach { get; private set; }
    public float Traveled { get; private set; }
    public bool HitsWall { get; private set; }
    public bool Locked => locked;
    public bool Stopped => stopped;
    public int StruckCount => struck.Count;
    public bool PreviewVisible => preview != null;
    public Vector2 PlanEnd => planEnd;
    public override bool IsBodyAttackActive => false;

    private void Awake()
    {
        settings = (SkyFencerLungeDataSO)data;
        if (rig == null) rig = GetComponent<FencerRig>();
        combo = GetComponent<FencerComboRunner>();
        playerLayer = LayerMask.GetMask("Player");
    }

    private void OnDisable() => Cleanup();
    private void OnDestroy() => SetWallSubscription(false);

    // 돌진 방향으로 몸을 기울이는 각도(도, + = 기수를 듦).
    private float Pitch => PitchFor(direction);
    private float PitchFor(Vector2 aim) => Mathf.Clamp(SkyFencerFlight.Elevation(aim) * settings.pitchScale, -settings.maxPitch, settings.maxPitch);

    // 월드 방향을 FacingObject 기준(x = 바라보는 앞)으로 바꾼다. BodyOffset은 이 기준이다.
    private Vector2 Local(Vector2 world) => new(world.x * face, world.y);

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
        // 몸 기울기는 돌진 방향(Pitch)만 따르고, 부유 흔들림은 겨눔 동안 잦아든다 — 실행 자세가 계획(HandWorldAtPose)과 같아진다.
        rig.LeanScale = 0f;
        rig.HoverScale = 0f;
        struck.Clear();
        locked = stopped = wallFeedbackPlayed = false;
        HitsWall = false;
        Traveled = 0f;
        stall = 0f;
        Aim();
        SetWallSubscription(true);
    }

    // 플레이어 쪽 방향(겨눔 각 제한)과 돌진 끝 자리(planEnd)를 정한다. 몸은 지금 자리, 칼끝은 실행 자세(돌진 방향으로 기울인 몸, 당김 없음)의 손에서 잰다.
    // 손 자리가 기울기에 따라 바뀌므로 방향 → 기울기 → 손 자리를 한 번 더 맞춘다.
    private void Aim()
    {
        Vector2 hand = rig.HandRestWorld;
        float distance = float.PositiveInfinity;
        Vector2 aim = new(face, 0f);
        if (SkyFencerFlight.TryGetPlayer(out Vector2 player))
        {
            Vector2 target = player + Vector2.up * settings.aimHeight;
            for (int pass = 0; pass < 2; pass++)
            {
                Vector2 delta = target - hand;
                float elevation = Mathf.Atan2(delta.y, Mathf.Max(.05f, delta.x * face)) * Mathf.Rad2Deg;
                aim = SkyFencerFlight.FromElevation(face, Mathf.Clamp(elevation, -settings.maxDownAngle, settings.maxUpAngle));
                distance = delta.magnitude;
                hand = rig.HandWorldAtPose(PitchFor(aim), Vector2.zero);
            }
        }
        else hand = rig.HandWorldAtPose(0f, Vector2.zero);
        direction = aim;
        float wanted = float.IsInfinity(distance) ? settings.minReach
            : Mathf.Clamp(distance + settings.overshoot, settings.minReach, Mathf.Max(settings.minReach, settings.maxReach));
        float body = SkyFencerFlight.ClearBody(controller, transform.position, direction, wanted, settings.bodyMargin, out _);
        float tip = SkyFencerFlight.ClearTip(controller, hand, direction, wanted, rig.BladeReach, settings.wallTipMargin, out bool tipBlocked, out wallPoint);
        HitsWall = tipBlocked && tip <= body;
        Reach = Mathf.Min(body, tip);
        planEnd = (Vector2)transform.position + direction * Reach;
    }

    // 지금 자리에서 계획한 끝 자리까지 돌진 방향으로 남은 거리(칸).
    private float ReachFromHere => Mathf.Max(0f, Vector2.Dot(planEnd - (Vector2)transform.position, direction));

    protected override void OnWindup(float t)
    {
        float k = Mathf.Clamp01(t / settings.aimTime);
        float e = 1f - (1f - k) * (1f - k) * (1f - k);
        float remaining = Mathf.Max(0f, data.windupTime - t);
        if (!locked)
        {
            face = FencerMotion.FacePlayer(controller);
            Aim();
        }
        rig.ExtraLean = Pitch * e;
        rig.BodyOffset = -Local(direction) * (settings.pullBack * e);
        controller.Velocity = Vector2.MoveTowards(controller.Velocity, Vector2.zero, 30f * Time.deltaTime);
        Vector2 aim = direction;
        if (remaining < settings.trembleLead) aim = Rotate(aim, settings.trembleDegrees * Mathf.Sin(t * 95f));
        if (!locked && t >= settings.aimTime) Lock();
        if (locked)
        {
            rig.BladeWorldAim = true;
            rig.BladeWorldDirection = aim;
        }
        // 겨눔 동안: 시작 각도에서 돌진 방향 각도로 보간한다(몸 기울기는 직전 자세 값).
        else rig.BladeTarget = Mathf.LerpAngle(startAngle, SkyFencerFlight.BladeAngleFor(aim, face, rig.Tilt), e);
        if (preview != null)
        {
            // 예고선은 지금 손에서 계획한 끝 자리의 칼끝까지다(당긴 만큼 + 남은 돌진 + 칼 길이).
            rig.ApplyPose();
            preview.SetOrigin(rig.HandWorld);
            preview.SetLength(ReachFromHere + settings.pullBack * e + rig.BladeReach);
            preview.SetDirection(direction);
            preview.UpdatePreviewVisual(remaining, Mathf.Max(.05f, data.windupTime - settings.aimTime));
        }
    }

    // 겨눔이 끝나는 순간 방향·거리를 고정하고 예고선을 그린다.
    private void Lock()
    {
        locked = true;
        Aim();
        rig.BladeWorldAim = true;
        rig.BladeWorldDirection = direction;
        rig.ApplyPose();
        ShowPreview(Mathf.Max(0f, data.windupTime - settings.aimTime) + .25f);
    }

    private static Vector2 Rotate(Vector2 v, float degrees)
    {
        float rad = degrees * Mathf.Deg2Rad;
        float cos = Mathf.Cos(rad), sin = Mathf.Sin(rad);
        return new Vector2(v.x * cos - v.y * sin, v.x * sin + v.y * cos);
    }

    protected override void OnExecuteStart()
    {
        ReturnPreview();
        if (!locked)
        {
            locked = true;
            Aim();
        }
        rig.BladeWorldAim = true;
        rig.BladeWorldDirection = direction;
        rig.ExtraLean = Pitch;
        rig.ApplyPose();
        startPosition = transform.position;
        Reach = ReachFromHere;
        Traveled = 0f;
        stall = 0f;
        lastTip = rig.BladeTipWorld;
        stopped = Reach <= .05f;
        rig.LimitTravel2D(startPosition, direction, Reach);
        rig.ThrustEmitting = !stopped;
        rig.JetBoost = 5f;
        // 실행 첫 프레임부터 나아간다(속도는 다음 고정 틱부터 적용된다).
        controller.Velocity = stopped ? Vector2.zero : direction * Mathf.Min(settings.lungeSpeed * (settings.accelTime > 0f ? .5f : 1f),
            Reach / Mathf.Max(Time.deltaTime, Time.fixedDeltaTime));
        FencerMotion.Play(feedbackPlayer, settings.dashFeedback, rig.CoreWorld, face, controller);
    }

    protected override void OnExecute(float t)
    {
        float before = Traveled;
        Traveled = Mathf.Max(0f, Vector2.Dot((Vector2)transform.position - startPosition, direction));
        if (!stopped)
        {
            float remaining = Reach - Traveled;
            if (remaining <= .02f) Stop();
            else if (TipBlocked(remaining, out Vector2 point))
            {
                HitsWall = true;
                wallPoint = point;
                Stop();
            }
            else if (SkyFencerFlight.IsStalled(ref stall, Traveled - before, controller.Velocity.magnitude)) Stop();
            else
            {
                float speed = settings.lungeSpeed * (settings.accelTime > 0f ? Mathf.Clamp01(t / settings.accelTime) : 1f);
                // 지금 정한 속도는 다음 프레임까지 유지되므로, 그 사이 계획한 거리를 넘지 않게 줄인다(20fps에서도).
                speed = Mathf.Min(speed, remaining / Mathf.Max(Time.deltaTime, Time.fixedDeltaTime));
                controller.Velocity = direction * speed;
            }
        }
        if (stopped) controller.Velocity = Vector2.zero;
        // 당겼던 몸이 돌진과 함께 앞으로 풀린다.
        rig.BodyOffset = Vector2.MoveTowards(rig.BodyOffset, Vector2.zero, 10f * Time.deltaTime);
        rig.ApplyPose();
        SweepThrust();
        if (stopped && HitsWall && !wallFeedbackPlayed)
        {
            wallFeedbackPlayed = true;
            FencerMotion.Play(feedbackPlayer, settings.wallHitFeedback, wallPoint, face, controller);
        }
    }

    protected override bool CanFinishExecute(float elapsed) => stopped || elapsed >= data.executeTime;

    private void Stop()
    {
        stopped = true;
        controller.Velocity = Vector2.zero;
        rig.ThrustEmitting = false;
    }

    // 실제 칼끝(기울어진 몸의 손 + 보이는 칼)이 이번 프레임 전진분(남은 계획 거리까지) 안에서 지형에 닿는지(모터 광선).
    // 계획은 끝 자리 칼끝을 지형에서 wallTipMargin 앞에 두므로, 그 절반만 더 보면 계획보다 가까운 지형(떠 있음·흔들림 차이, 움직이는 지형)에서만 먼저 멈춘다.
    private bool TipBlocked(float remaining, out Vector2 point)
    {
        point = default;
        var motor = controller.Motor;
        if (motor == null) return false;
        float reach = rig.BladeReach * rig.BladeLength;
        float step = Mathf.Min(remaining, controller.Velocity.magnitude * Mathf.Max(Time.deltaTime, Time.fixedDeltaTime));
        var hit = motor.RaycastEnvironment(rig.HandWorld, rig.BladeDirectionWorld, reach + step + settings.wallTipMargin * .5f);
        if (hit.collider == null) return false;
        point = hit.point;
        return true;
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
            Vector2 blade = rig.BladeDirectionWorld;
            float advanced = Mathf.Max(0f, Vector2.Dot(tip - lastTip, blade));
            Vector2 rear = tip - blade * (settings.hitLength + advanced);
            float length = Vector2.Distance(rear, tip);
            float angle = Mathf.Atan2(blade.y, blade.x) * Mathf.Rad2Deg;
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
        recoverLean = rig.ExtraLean;
        // 계획한 거리에 닿아 멈춘 경우만 관성으로 조금 더 미끄러진다(지형에 막혔으면 미끄러지지 않는다). 미끄러지는 길도 몸 쓸기로 지형 앞까지다.
        slideSpeed = 0f;
        if (stopped && !HitsWall && Traveled >= Reach - .05f)
        {
            float speed = settings.lungeSpeed * .15f;
            float allow = SkyFencerFlight.ClearBody(controller, transform.position, direction, speed * settings.slideTime * .5f, settings.bodyMargin, out _);
            if (allow > .01f)
            {
                slideSpeed = speed;
                rig.LimitTravel2D(transform.position, direction, allow);
            }
        }
    }

    protected override void OnRecover(float t)
    {
        float s = Mathf.Clamp01(t / settings.slideTime);
        controller.Velocity = direction * Mathf.Lerp(slideSpeed, 0f, s);
        float k = Mathf.Clamp01(t / Mathf.Max(.01f, data.recoverTime));
        rig.ExtraLean = Mathf.Lerp(recoverLean, 0f, k * k * (3f - 2f * k));
        if (t >= settings.slideTime && rig.BladeWorldAim)
        {
            rig.BladeWorldAim = false;
            rig.BladeDirect = false;
            rig.BladeTarget = rig.RestBladeAngle;
            // 미끄러짐이 끝나면 다시 떠서 흔들린다.
            rig.HoverScale = 1f;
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
        Vector2 origin = rig.HandWorld;
        preview = WorldEntityPool.Instance.Spawn(settings.previewLinePrefab, origin, Quaternion.identity);
        if (preview == null) return;
        // 지금 손에서 시작해 돌진 뒤 칼끝이 닿는 자리까지 그린다.
        preview.Show(origin, direction, ReachFromHere + settings.pullBack + rig.BladeReach, settings.previewWidth, settings.previewBlockMask,
            settings.previewColor, duration);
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
