using System;
using UnityEngine;

// 굴착 휠 땅파기 강습(2026-12-19 광산 새 적). 지형에 따라 바닥 또는 옆벽에서 튀어나온다.
// 계획(시작 전): Player 발밑 바닥이 이 적의 바닥과 같으면 바닥에서 솟는다(Player가 벽 가까이 있으면 확률로 벽).
//   Player가 다른 높이(턱·발판)에 있으면 Player 옆 벽 중 이 적의 바닥에서 이어지는 벽을 찾아 벽에서 나온다. 둘 다 없으면 시작하지 않는다.
// - 준비: 탐조등 팔을 접고 칼날을 편 채 제자리에서 헛돌며 바닥을 파고든다. 절반쯤 들어가면 피격 판정을 끄고 무적이 된다.
// - 실행: 땅속(모터 Collider는 표면 밖 그대로)에서 Player 아래 또는 벽 밑까지 구른다. 벽 계획이면 중력을 끄고 벽면을 따라 Player 높이까지 오른다.
//   표면에는 Driller·Pioneer처럼 흙·모래 물결만 인다(땅속 자리·솟을 자리 표시 없음 — 3차 검수). 도착하면 칼날 끝만 표면 밖으로 내밀고 헛돌며 예고한 뒤,
//   Player 자리로(표면 법선에서 maxLaunchAngle 안) 직선으로 튀어나가 칼날로 벤다. 겨눈 자리를 지나치면 중력을 되돌려 떨어진다.
// - 회수: 착지 뒤 출렁임을 가라앉히고 칼날을 접은 뒤 팔을 편다.
// 이동은 controller.Velocity만 바꾸고 벽·바닥은 모터 질의로 판단한다(위치 직접 대입 없음). 표시는 BurrowWheelRig가 맡는다.
public sealed class BurrowWheelBurrowAbility : BurrowWheelAbility
{
    public enum Phase { None, Digging, Travel, Climb, Warning, Flight, Falling, Landed }
    public enum Exit { Floor, Wall }

    private const float PlanLifetime = 1f;

    private BurrowWheelBurrowDataSO settings;
    private Exit exit;
    private int wallSide;
    private float standX;
    private float planTime = -10f;
    private Phase phase;
    private float phaseStart, travelStart, nextFeedback, groundLostTime;
    private bool hidden, blocked, wallSubscribed, ownsGravity, leftGround;
    private IDisposable invulnerability;
    private Vector2 normal = Vector2.up;
    private Vector2 launchOrigin, launchDirection, lastFlightPosition;
    private float launchDistance, flightStart, emergeFrom;
    private int stuckFrames;
    private float recoverFromTilt;
    private SoundHandle loopHandle;
    private float loopVolume;
    private float loopFadeStart = -1f;

    public Phase CurrentPhase => phase;
    public Exit PlannedExit => exit;
    public int WallSide => wallSide;
    public bool IsHidden => hidden;
    public Vector2 SurfaceNormal => normal;
    public Vector2 EmergePoint { get; private set; }
    public Vector2 LaunchDirection => launchDirection;
    /// <summary>검증용: 이번 실행에서 벽을 타고 오른 높이(칸)</summary>
    public float Climbed { get; private set; }

    protected override void Awake()
    {
        base.Awake();
        settings = (BurrowWheelBurrowDataSO)data;
    }

    private void OnDisable() => Cleanup();

    // ----- 계획
    public override bool CanBegin()
    {
        if (!TryPlan(out var plannedExit, out int side, out float x)) return false;
        exit = plannedExit; wallSide = side; standX = x;
        planTime = Time.time;
        return true;
    }

    private bool TryPlan(out Exit plannedExit, out int side, out float x)
    {
        plannedExit = Exit.Floor; side = 0; x = 0f;
        if (rig == null || controller.Motor == null || !controller.IsGrounded || !AcquireTarget()) return false;
        Vector2 me = transform.position;
        Vector2 t = TargetCenter;
        if (Mathf.Abs(t.x - me.x) > settings.maxDistance) return false;
        float myFloor = rig.SurfacePoint(Vector2.up).y;
        var under = controller.Motor.RaycastEnvironment(t, Vector2.down, 14f);
        bool sameFloor = under.collider != null && under.normal.y > .55f && Mathf.Abs(under.point.y - myFloor) <= settings.sameFloorTolerance;
        bool wall = TryFindWall(me, t, myFloor, out side, out x);
        if (sameFloor)
        {
            if (wall && Mathf.Abs(t.x - (x + side * rig.SurfaceGap(Vector2.right))) <= settings.wallChanceDistance
                && UnityEngine.Random.value < settings.wallChance)
                plannedExit = Exit.Wall;
            return true;
        }
        if (!wall) return false;
        plannedExit = Exit.Wall;
        return true;
    }

    // Player 높이에서 좌우로 벽을 찾고, 그 벽 밑(이 적의 바닥)까지 땅속으로 갈 수 있고 벽이 바닥부터 이어지는지 본다.
    private bool TryFindWall(Vector2 me, Vector2 t, float myFloor, out int side, out float x)
    {
        side = 0; x = 0f;
        var motor = controller.Motor;
        float gapX = rig.SurfaceGap(Vector2.right), gapY = rig.SurfaceGap(Vector2.up);
        float climb = t.y - me.y;
        if (climb < -.5f || climb > settings.maxClimb) return false;
        float best = float.PositiveInfinity;
        for (int s = -1; s <= 1; s += 2)
        {
            var hit = motor.RaycastEnvironment(t, Vector2.right * s, settings.wallSearch);
            if (hit.collider == null || Mathf.Abs(hit.normal.x) < .9f) continue;
            float wallX = hit.point.x;
            float stand = wallX - s * gapX;
            // 벽 밑 자리가 이 적의 바닥 높이여야 한다.
            var floor = motor.RaycastEnvironment(new Vector2(stand, me.y), Vector2.down, gapY + 1f);
            if (floor.collider == null || Mathf.Abs(floor.point.y - myFloor) > settings.sameFloorTolerance) continue;
            // 바퀴 높이에서 같은 벽면이 이어져야 한다.
            var low = motor.RaycastEnvironment(new Vector2(stand, me.y), Vector2.right * s, gapX + .3f);
            if (low.collider == null || Mathf.Abs(low.point.x - wallX) > .3f) continue;
            // 지금 자리에서 벽 밑까지 바퀴 높이에 막는 지형이 없어야 한다.
            float run = stand - me.x;
            if (Mathf.Abs(run) > .05f && motor.RaycastEnvironment(me, Vector2.right * Mathf.Sign(run), Mathf.Abs(run)).collider != null) continue;
            float distance = Mathf.Abs(t.x - wallX);
            if (distance < best) { best = distance; side = s; x = stand; }
        }
        return side != 0;
    }

    // ----- 준비: 파고들기
    protected override void OnWindupStart()
    {
        if (Time.time - planTime > PlanLifetime && !CanBegin())
        {
            StopAbility();
            return;
        }
        planTime = -10f;
        FaceTarget();
        BeginStrike();
        controller.IgnoreExternalForces = true;
        normal = Vector2.up;
        Climbed = 0f;
        rig.SurfaceNormal = normal;
        rig.BurrowDepth = 0f;
        rig.BeginBurrowMask(rig.SurfacePoint(normal), normal);
        phase = Phase.Digging;
        phaseStart = Time.time;
        nextFeedback = Time.time + settings.sinkDelay;
        blocked = false;
        groundLostTime = 0f;
    }

    protected override void OnWindup(float t)
    {
        controller.Velocity.x = Mathf.MoveTowards(controller.Velocity.x, 0f, settings.travelAcceleration * Time.deltaTime);
        rig.Fold(1f);
        rig.Deploy(Smooth(t / Mathf.Max(.01f, data.windupTime * .5f)));
        rig.Spin(settings.digSpin * Smooth(t / .2f));
        float span = Mathf.Max(.01f, data.windupTime - settings.sinkDelay);
        float sink = Mathf.Clamp01((t - settings.sinkDelay) / span);
        float depth = settings.hiddenDepth * sink * sink;
        rig.BurrowDepth = depth;
        rig.Tilt(t >= settings.sinkDelay ? 2.5f * Mathf.Sin(t * 70f) * (1f - sink * .6f) : 0f);
        Vector2 surface = rig.SurfacePoint(normal);
        rig.HoldMaskAt(surface, normal);
        if (!hidden && depth >= settings.hiddenDepth * settings.hideRatio) SetHidden(true);
        if (t >= settings.sinkDelay && Time.time >= nextFeedback)
        {
            nextFeedback = Time.time + settings.digInterval;
            Play(settings.digFeedback, surface, SurfaceRotation(normal));
        }
    }

    // ----- 실행
    protected override void OnExecuteStart()
    {
        SetHidden(true);
        rig.Tilt(0f);
        rig.BurrowDepth = settings.hiddenDepth;
        SetWallSubscription(true);
        StartLoop();
        phase = Phase.Travel;
        phaseStart = travelStart = Time.time;
        nextFeedback = Time.time;
    }

    protected override void OnExecute(float t)
    {
        UpdateLoop();
        switch (phase)
        {
            case Phase.Travel: UpdateTravel(); break;
            case Phase.Climb: UpdateClimb(); break;
            case Phase.Warning: UpdateWarning(); break;
            case Phase.Flight: UpdateFlight(); break;
            case Phase.Falling: UpdateFalling(); break;
        }
    }

    private void HoldHidden()
    {
        rig.Fold(1f);
        rig.Deploy(0f);
        rig.BurrowDepth = settings.hiddenDepth;
        Vector2 surface = rig.SurfacePoint(normal);
        rig.HoldMaskAt(surface, normal);
        rig.Spin(settings.travelSpeed / rig.RollRadius * Mathf.Rad2Deg);
        if (Time.time >= nextFeedback)
        {
            nextFeedback = Time.time + settings.trailInterval;
            Play(settings.trailFeedback, surface, SurfaceRotation(normal));
        }
    }

    private void UpdateTravel()
    {
        if (!controller.IsGrounded)
        {
            // 땅속에 있는 동안 발밑이 사라지면(지형 변경) 예고·발사 없이 그 자리에서 드러나 떨어진다.
            groundLostTime += Time.deltaTime;
            if (groundLostTime >= .12f) { Surface(); return; }
        }
        else groundLostTime = 0f;

        float goalX = exit == Exit.Wall ? standX : target != null ? target.position.x : transform.position.x;
        float deltaX = goalX - transform.position.x;
        int direction = deltaX >= 0f ? 1 : -1;
        bool arrived = Mathf.Abs(deltaX) <= settings.arriveDistance;
        bool ledge = controller.IsGrounded && controller.Motor != null && !controller.Motor.HasFloorAhead(direction, .05f, .5f);
        bool timedOut = Time.time - travelStart >= settings.maxTravelTime;
        if (exit == Exit.Wall && (arrived || blocked) && WallBeside())
        {
            BeginClimb();
            return;
        }
        if (arrived || timedOut || blocked || ledge)
        {
            BeginWarning();
            return;
        }
        if (controller.Facing != direction) controller.FacingUpdate(direction);
        // 도착 직전에는 남은 거리에 맞춰 줄여 지나치지 않게 한다.
        float speed = Mathf.Min(settings.travelSpeed, Mathf.Abs(deltaX) * 8f);
        controller.Velocity.x = Mathf.MoveTowards(controller.Velocity.x, direction * speed, settings.travelAcceleration * Time.deltaTime);
        HoldHidden();
    }

    private bool WallBeside() => wallSide != 0 && controller.Motor != null
        && controller.Motor.RaycastEnvironment(transform.position, Vector2.right * wallSide, rig.SurfaceGap(Vector2.right) + .3f).collider != null;

    private void BeginClimb()
    {
        controller.Velocity = Vector2.zero;
        SetWallSubscription(false);
        TakeGravity();
        normal = new Vector2(-wallSide, 0f);
        rig.SurfaceNormal = normal;
        launchOrigin = transform.position;
        phase = Phase.Climb;
        phaseStart = Time.time;
    }

    private void UpdateClimb()
    {
        var motor = controller.Motor;
        float y = transform.position.y;
        float goalY = Mathf.Clamp(target != null ? TargetCenter.y : y, launchOrigin.y, launchOrigin.y + settings.maxClimb);
        float deltaY = goalY - y;
        float gapX = rig.SurfaceGap(Vector2.right);
        int direction = deltaY >= 0f ? 1 : -1;
        // 오르려는 쪽으로 벽면이 이어지는지(벽 끝을 넘어 공중으로 나가지 않는다)
        bool wallAhead = motor != null && motor.RaycastEnvironment((Vector2)transform.position + Vector2.up * direction * .45f, Vector2.right * wallSide, gapX + .3f).collider != null;
        bool ceiling = direction > 0 && motor != null && motor.collisionInfo.up;
        bool reached = Mathf.Abs(deltaY) <= .12f;
        bool timedOut = Time.time - travelStart >= settings.maxTravelTime;
        if (reached || !wallAhead || ceiling || timedOut || !WallBeside())
        {
            BeginWarning();
            return;
        }
        float speed = Mathf.Min(settings.climbSpeed, Mathf.Abs(deltaY) * 8f);
        // 벽 쪽으로 조금 눌러 벽면에 붙여 둔다(모터가 막는다).
        controller.Velocity = new Vector2(wallSide * .5f, direction * speed);
        Climbed = Mathf.Max(Climbed, y - launchOrigin.y);
        HoldHidden();
    }

    private void BeginWarning()
    {
        controller.Velocity = Vector2.zero;
        SetWallSubscription(false);
        phase = Phase.Warning;
        phaseStart = Time.time;
        EmergePoint = rig.SurfacePoint(normal);
        nextFeedback = Time.time;
        Play(settings.peekFeedback, EmergePoint, SurfaceRotation(normal));
    }

    // 칼날 끝만 peekHeight만큼 표면 밖에 보이는 깊이
    private float PeekDepth => Mathf.Max(0f, rig.SurfaceGap(normal) + rig.BladeTipRadius - settings.peekHeight);

    private void UpdateWarning()
    {
        controller.Velocity = Vector2.zero;
        if (exit == Exit.Floor || normal.y > .5f)
        {
            if (!controller.IsGrounded)
            {
                groundLostTime += Time.deltaTime;
                if (groundLostTime >= .12f) { Surface(); return; }
            }
            else groundLostTime = 0f;
        }
        float t = Time.time - phaseStart;
        float rise = Mathf.Clamp01(t / settings.peekRiseTime);
        rise = 1f - (1f - rise) * (1f - rise);
        EmergePoint = rig.SurfacePoint(normal);
        rig.HoldMaskAt(EmergePoint, normal);
        rig.BurrowDepth = Mathf.Lerp(settings.hiddenDepth, PeekDepth, rise);
        rig.Fold(1f);
        rig.Deploy(1f);
        rig.Spin(settings.peekSpin);
        if (Time.time >= nextFeedback)
        {
            nextFeedback = Time.time + settings.warnInterval;
            Play(settings.warnFeedback, EmergePoint, SurfaceRotation(normal));
        }
        if (t >= settings.warningTime) Erupt();
    }

    private void Erupt()
    {
        if (loopHandle != null && loopFadeStart < 0f) loopFadeStart = Time.time;
        SetHidden(false);
        Vector2 from = transform.position;
        Vector2 aim = target != null ? TargetCenter : from + normal * settings.minRise;
        // 벽에서는 Player 몸 가운데보다 조금 위를 겨눠 Player가 선 발판 모서리에 걸리지 않게 한다.
        if (normal.y <= .5f) aim.y += settings.wallAimLift;
        Vector2 to = aim - from;
        // 바닥에서는 적어도 minRise만큼 솟는다(Player가 같은 높이·아래여도 위로 튀어나온다).
        if (normal.y > .5f) to.y = Mathf.Max(to.y, settings.minRise);
        Vector2 dir = to.sqrMagnitude > .01f ? to.normalized : normal;
        float angle = Mathf.Clamp(Vector2.SignedAngle(normal, dir), -settings.maxLaunchAngle, settings.maxLaunchAngle);
        dir = Rotate(normal, angle);
        launchDirection = dir;
        launchDistance = Mathf.Max(Vector2.Dot(to, dir), normal.y > .5f ? settings.minRise : 1f) + settings.overshoot;
        TakeGravity();
        controller.Velocity = dir * settings.launchSpeed;
        if (Mathf.Abs(dir.x) > .15f) controller.FacingUpdate(dir.x > 0f ? 1 : -1);
        launchOrigin = lastFlightPosition = from;
        stuckFrames = 0;
        flightStart = Time.time;
        emergeFrom = rig.BurrowDepth;
        leftGround = false;
        phase = Phase.Flight;
        BeginStrike();
        Play(settings.eruptFeedback, EmergePoint, SurfaceRotation(normal));
    }

    private void UpdateFlight()
    {
        float t = Time.time - flightStart;
        float emerge = Mathf.Clamp01(t / settings.emergeTime);
        rig.BurrowDepth = emergeFrom * (1f - emerge);
        rig.Fold(1f);
        rig.Deploy(1f);
        rig.Spin(settings.peekSpin);
        if (emerge >= 1f) rig.SurfaceNormal = Vector2.up;
        controller.Velocity = launchDirection * settings.launchSpeed;
        Vector2 position = transform.position;
        // 모터에 막혀 거의 못 움직인 프레임이 이어지면 벽·천장에 부딪힌 것으로 본다.
        float expected = settings.launchSpeed * Time.deltaTime;
        stuckFrames = t > .05f && Vector2.Dot(position - lastFlightPosition, launchDirection) < expected * .25f ? stuckFrames + 1 : 0;
        lastFlightPosition = position;
        if (!controller.IsGrounded) leftGround = true;
        StrikeEmerged();
        float travelled = Vector2.Dot(position - launchOrigin, launchDirection);
        if (travelled >= launchDistance || t >= settings.maxFlightTime || stuckFrames >= 2) BeginFall();
    }

    private void BeginFall()
    {
        ReleaseGravity();
        controller.Velocity = launchDirection * settings.launchSpeed * .3f;
        phase = Phase.Falling;
        phaseStart = Time.time;
    }

    private void UpdateFalling()
    {
        rig.SurfaceNormal = Vector2.up;
        rig.Fold(1f);
        rig.Deploy(1f);
        rig.Spin(settings.peekSpin * .7f);
        if (!controller.IsGrounded) leftGround = true;
        StrikeEmerged();
        if (controller.IsGrounded && (leftGround || controller.Velocity.y <= 0f) && Time.time - phaseStart > .02f)
        {
            Play(settings.landFeedback, rig.SurfacePoint(Vector2.up), Quaternion.identity);
            phase = Phase.Landed;
        }
    }

    // 칼날이 표면 밖으로 나온 뒤에만 벤다. 몸 전체가 표면 밖으로 나오면 Mask를 끈다.
    private void StrikeEmerged()
    {
        rig.ApplyPose();
        Vector2 center = rig.CenterWorld;
        float outside = Vector2.Dot(center - EmergePoint, normal);
        if (rig.IsMaskActive && outside >= rig.BladeTipRadius + .05f) rig.EndBurrowMask();
        if (outside > -rig.BladeTipRadius + .15f)
            Strike(center, settings.hitRadius, settings.damage, settings.hitFeedback);
    }

    // 땅속에서 발밑을 잃었을 때: 숨김·Mask를 풀고 바로 선 자세로 떨어진다(보이지 않는 발사를 만들지 않는다).
    private void Surface()
    {
        if (loopHandle != null && loopFadeStart < 0f) loopFadeStart = Time.time;
        SetWallSubscription(false);
        ReleaseGravity();
        rig.EndBurrowMask();
        SetHidden(false);
        rig.BurrowDepth = 0f;
        normal = Vector2.up;
        rig.SurfaceNormal = normal;
        controller.Velocity.x = 0f;
        phase = Phase.Landed;
    }

    protected override bool CanFinishExecute(float elapsed) => phase == Phase.Landed || elapsed >= data.executeTime;

    // ----- 회수
    protected override void OnRecoverStart()
    {
        SetWallSubscription(false);
        StopLoop();
        ReleaseGravity();
        rig.EndBurrowMask();
        SetHidden(false);
        rig.BurrowDepth = 0f;
        normal = Vector2.up;
        rig.SurfaceNormal = normal;
        controller.Velocity.x = 0f;
        recoverFromTilt = 0f;
        phase = Phase.None;
    }

    protected override void OnRecover(float t)
    {
        float u = Mathf.Clamp01(t / Mathf.Max(.01f, data.recoverTime));
        controller.Velocity.x = 0f;
        rig.Spin(Mathf.Lerp(settings.peekSpin * .5f, 0f, Smooth(u / .5f)));
        rig.Deploy(1f - Smooth((u - .1f) / .45f));
        rig.Fold(u < .65f ? 1f : 1f - Smooth((u - .65f) / .35f));
        // 착지 충격으로 기울었다가 가라앉는다(그림 회전만 쓴다).
        rig.Tilt(recoverFromTilt + settings.landingSettleDegrees * Mathf.Exp(-t * 7f) * Mathf.Sin(t * 22f));
    }

    protected override void OnStop()
    {
        bool paused = brain != null && brain.IsPaused;
        Cleanup();
        if (paused) controller.Velocity = Vector2.zero;
        base.OnStop();
    }

    private void Cleanup()
    {
        SetWallSubscription(false);
        StopLoop();
        ReleaseGravity();
        SetHidden(false);
        if (rig != null)
        {
            rig.EndBurrowMask();
            rig.BurrowDepth = 0f;
            rig.SurfaceNormal = Vector2.up;
        }
        if (controller != null) controller.IgnoreExternalForces = false;
        normal = Vector2.up;
        phase = Phase.None;
    }

    private void TakeGravity()
    {
        if (ownsGravity || controller == null) return;
        ownsGravity = true;
        controller.GravityOn = false;
    }

    private void ReleaseGravity()
    {
        if (!ownsGravity || controller == null) return;
        ownsGravity = false;
        controller.GravityOn = true;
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
        if (State != AbilityState.Execute || phase != Phase.Travel) return;
        float push = controller.Velocity.x;
        if (Mathf.Abs(push) > .001f && Mathf.Sign(push) == controller.Facing) blocked = true;
    }

    private void SetWallSubscription(bool value)
    {
        if (controller == null || wallSubscribed == value) return;
        if (value) controller.OnWallHit += HandleWallHit;
        else controller.OnWallHit -= HandleWallHit;
        wallSubscribed = value;
    }

    private static Vector2 Rotate(Vector2 v, float degrees)
    {
        float c = Mathf.Cos(degrees * Mathf.Deg2Rad), s = Mathf.Sin(degrees * Mathf.Deg2Rad);
        return new Vector2(v.x * c - v.y * s, v.x * s + v.y * c);
    }

    // 땅속 반복음은 적을 따라가고, Player와 멀어지면 줄인다(적 효과음은 2D라 거리 감쇠를 직접 곱한다).
    private void StartLoop()
    {
        StopLoop();
        var sound = settings.undergroundLoop;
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
        float gain = 1f;
        if (target != null)
        {
            float distance = Vector2.Distance(target.position, transform.position);
            gain = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(10f, 22f, distance));
        }
        if (loopFadeStart >= 0f)
        {
            float fade = settings.undergroundLoopFade > 0f ? 1f - (Time.time - loopFadeStart) / settings.undergroundLoopFade : 0f;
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
}
