using UnityEngine;

// Player와 다른 높이의 발판을 연결하는 이동 패턴이다. 도약 궤적을 모터로 먼저 확인하고, 고정 틱에서는 속도만 전달한다.
[DefaultExecutionOrder(-50)]
public sealed class HeavyFencerPlatformJumpAbility : AiAbility
{
    [SerializeField] private FencerRig rig;

    private HeavyFencerPlatformJumpDataSO settings;
    private BoxCollider2D body;
    private PlayerController targetPlayer;
    private JumpPath path;
    private float nextCheckAt, flightTime;
    private bool ownsGravity, landed;
    private HeavyFencerPose startPose, currentPose, recoverFrom, restPose;

    private const float PathStep = .06f;
    private const float LandingSlack = .12f;
    private const float LandingTime = .08f;
    private const float SelectionInterval = .22f;

    public override bool IsBodyAttackActive => false;

    private void Awake()
    {
        settings = (HeavyFencerPlatformJumpDataSO)data;
        body = GetComponent<BoxCollider2D>();
    }

    public bool TryPrepare(Transform target)
    {
        if (!IsReady() || !controller.IsGrounded || Time.time < nextCheckAt
            || target == null || !target.TryGetComponent(out PlayerController player) || !player.IsGrounded)
            return false;

        nextCheckAt = Time.time + SelectionInterval;
        if (!TryBuildPath(player, out _)) return false;
        targetPlayer = player;
        return true;
    }

    private bool TryBuildPath(PlayerController player, out JumpPath result)
    {
        result = default;
        if (!controller.IsGrounded || !controller.GravityOn || controller.Gravity >= 0f || controller.Motor == null || body == null
            || player == null || !player.isActiveAndEnabled || !player.IsGrounded || player.Motor == null
            || !player.TryGetComponent(out Collider2D playerBody))
            return false;

        Collider2D platform = player.Motor.GroundCollider;
        if (platform == null) return false;
        // [경사] 레일은 발판 점프 대상이 아니다(착지 판정 CastBody가 상자 모서리 기준이라 경사 레일에서 착지 높이가 어긋난다).
        if (RaycastMotor2D.IsRailSurface(platform)) return false;
        Vector2 origin = transform.position;
        float playerX = player.transform.position.x;
        float offset = playerX - origin.x;
        if (Mathf.Abs(offset) > settings.maxDistance + settings.landingOffset) return false;

        RaycastMotor2D.PrepareAttackQueries();
        float playerFeet = playerBody.bounds.min.y;
        float feetOffset = body.bounds.min.y - origin.y;
        float height = playerFeet - (origin.y + feetOffset);
        if (Mathf.Abs(height) < settings.minHeightDifference || height > settings.maxRise || height < -settings.maxDrop)
            return false;

        // 같은 발판의 Player 앞자리를 먼저 찾고, 가장자리에 서 있으면 Player 발밑도 확인한다.
        float nearX = playerX - Mathf.Sign(offset) * Mathf.Min(settings.landingOffset, Mathf.Abs(offset) * .7f);
        if (Mathf.Abs(playerX - nearX) > .05f && TryLanding(origin, feetOffset, nearX, playerFeet, platform, out result))
            return true;
        return TryLanding(origin, feetOffset, playerX, playerFeet, platform, out result);
    }

    private bool TryLanding(Vector2 origin, float feetOffset, float x, float playerFeet, Collider2D platform, out JumpPath result)
    {
        result = default;
        float distance = Mathf.Abs(x - origin.x);
        if (distance > settings.maxDistance) return false;

        var motor = controller.Motor;
        var feet = new Vector2(x, playerFeet + LandingSlack);
        var floor = motor.RaycastFloorBelow(feet, LandingSlack, LandingSlack * 3f);
        if (floor.collider != platform || floor.normal.y < .55f) return false;

        float targetY = floor.point.y - feetOffset + .04f;
        float rise = Mathf.Max(0f, targetY - origin.y) + settings.apexClearance;
        float gravity = -controller.Gravity;
        float launchSpeed = Mathf.Sqrt(2f * gravity * rise);
        float descent = Mathf.Sqrt(2f * (origin.y + rise - targetY) / gravity);
        float duration = launchSpeed / gravity + descent;
        float crossTime = Mathf.Max(.05f, distance / settings.horizontalSpeed);
        float latestStart = duration - crossTime - .06f;
        if (latestStart < 0f || duration + LandingTime > data.executeTime) return false;

        var candidate = new JumpPath(origin, x, launchSpeed, gravity, duration, 0f, crossTime);
        if (PathIsClear(motor, candidate, platform))
        {
            result = candidate;
            return true;
        }

        // 단단한 발판의 옆면에 닿는다면 발이 먼저 올라갈 수 있는지 확인한다.
        if (targetY <= origin.y || latestStart < PathStep) return false;
        candidate = new JumpPath(origin, x, launchSpeed, gravity, duration, latestStart, crossTime);
        if (!PathIsClear(motor, candidate, platform)) return false;
        result = candidate;
        return true;
    }

    private static bool PathIsClear(RaycastMotor2D motor, JumpPath path, Collider2D platform)
    {
        Vector2 from = path.PositionAt(0f);
        int steps = Mathf.CeilToInt(path.Duration / PathStep);
        for (int i = 1; i <= steps; i++)
        {
            Vector2 to = path.PositionAt(path.Duration * i / steps);
            Vector2 delta = to - from;

            // 모터의 이동 순서와 같이 가로를 확인한 뒤, 옮긴 x에서 위·아래를 확인한다.
            if (Mathf.Abs(delta.x) > .001f && motor.CastBody(from, Vector2.right * Mathf.Sign(delta.x), Mathf.Abs(delta.x)).collider != null)
                return false;
            if (Mathf.Abs(delta.y) > .001f)
            {
                Vector2 verticalStart = new(to.x, from.y);
                var hit = motor.CastBody(verticalStart, Vector2.up * Mathf.Sign(delta.y), Mathf.Abs(delta.y));
                if (hit.collider != null) return false;
            }
            from = to;
        }

        var landing = motor.CastBody(from, Vector2.down, LandingSlack * 2f);
        return landing.collider == platform && landing.normal.y >= .55f;
    }

    protected override void OnWindupStart()
    {
        controller.Velocity.x = 0f;
        landed = false;
        startPose = HeavyFencerPose.Current(rig);
        restPose = HeavyFencerPose.Rest(rig);
        rig.ResetPose();
        ApplyPose(startPose);
        FencerMotion.FacePlayer(controller);
    }

    protected override void OnWindup(float elapsed)
    {
        controller.Velocity.x = 0f;
        float progress = Ease(elapsed / Mathf.Max(.01f, data.windupTime));
        ApplyPose(HeavyFencerPose.Blend(startPose, settings.crouchPose, progress, progress, progress));
        rig.HoverScale = 1f - progress;
        rig.LeanScale = Mathf.Lerp(1f, .35f, progress);
        rig.JetBoost = progress;
        rig.OrbitSpeed = Mathf.Lerp(150f, 220f, progress);
    }

    protected override void OnExecuteStart()
    {
        // 준비 중 Player가 발판을 떠나거나 발판이 사라졌으면 이동을 취소한다.
        if (!TryBuildPath(targetPlayer, out path))
        {
            ForceRecover();
            return;
        }

        ownsGravity = true;
        controller.GravityOn = false;
        controller.OnWallHit += ForceRecover;
        controller.OnLanded += OnLanded;
        flightTime = 0f;
        rig.HoverScale = 0f;
    }

    private void FixedUpdate()
    {
        if (State != AbilityState.Execute || !ownsGravity || brain.IsPaused) return;
        if ((flightTime > 0f && controller.IsGrounded) || flightTime >= path.Duration + LandingTime)
        {
            ForceRecover();
            return;
        }

        float nextTime = flightTime + Time.fixedDeltaTime;
        controller.Velocity = (path.PositionAt(nextTime) - path.PositionAt(flightTime)) / Time.fixedDeltaTime;
        flightTime = nextTime;
    }

    protected override void OnExecute(float elapsed)
    {
        float progress = Mathf.Clamp01(flightTime / path.Duration);
        float push = Ease(progress / .22f);
        float brace = Ease((progress - .30f) / .70f);
        var pose = HeavyFencerPose.Blend(settings.crouchPose, settings.takeoffPose, push, push, push);
        ApplyPose(HeavyFencerPose.Blend(pose, settings.bracePose, brace, brace, brace));
        rig.JetBoost = Mathf.Lerp(Mathf.Lerp(1f, 2.4f, push), .35f, brace);
        rig.OrbitSpeed = Mathf.Lerp(Mathf.Lerp(220f, 340f, push), 165f, brace);
    }

    private void OnLanded()
    {
        if (!ownsGravity || State != AbilityState.Execute) return;
        landed = true;
        ForceRecover();
    }

    protected override void OnRecoverStart()
    {
        recoverFrom = currentPose;
        ReleaseFlight();
    }

    protected override void OnRecover(float elapsed)
    {
        float duration = Mathf.Max(.01f, data.recoverTime);
        // 실제 착지에서만 충격을 받아 내려앉았다가 기본 자세로 돌아간다.
        float compression = landed ? Mathf.Min(settings.landingCompressionTime, duration * .5f) : 0f;
        float settle = Ease((elapsed - compression) / (duration - compression));
        HeavyFencerPose pose;
        if (elapsed < compression)
        {
            float sink = Ease(elapsed / compression);
            pose = HeavyFencerPose.Blend(recoverFrom, settings.landingPose, sink, sink, sink);
        }
        else
        {
            pose = HeavyFencerPose.Blend(landed ? settings.landingPose : recoverFrom, restPose, settle, settle, settle);
        }
        ApplyPose(pose);
        rig.HoverScale = settle;
        rig.LeanScale = Mathf.Lerp(.35f, 1f, settle);
        rig.OrbitSpeed = Mathf.Lerp(110f, 150f, settle);
        rig.JetBoost = 0f;
    }

    private void ApplyPose(HeavyFencerPose pose)
    {
        currentPose = pose;
        pose.Apply(rig);
    }

    private static float Ease(float value) => Mathf.SmoothStep(0f, 1f, value);

    protected override void OnStop()
    {
        ReleaseFlight();
        targetPlayer = null;
        rig.ResetPose();
    }

    private void OnDisable()
    {
        if (IsRunning) StopAbility();
    }

    private void ReleaseFlight()
    {
        controller.Velocity.x = 0f;
        if (!ownsGravity) return;
        controller.OnWallHit -= ForceRecover;
        controller.OnLanded -= OnLanded;
        controller.GravityOn = true;
        ownsGravity = false;
    }

    private readonly struct JumpPath
    {
        private readonly Vector2 origin;
        private readonly float targetX, launchSpeed, gravity, crossStart, crossTime;
        public readonly float Duration;

        public JumpPath(Vector2 origin, float targetX, float launchSpeed, float gravity, float duration, float crossStart, float crossTime)
        {
            this.origin = origin;
            this.targetX = targetX;
            this.launchSpeed = launchSpeed;
            this.gravity = gravity;
            Duration = duration;
            this.crossStart = crossStart;
            this.crossTime = crossTime;
        }

        public Vector2 PositionAt(float time) => new(
            Mathf.Lerp(origin.x, targetX, (time - crossStart) / crossTime),
            origin.y + (launchSpeed - gravity * .5f * time) * time);
    }
}
