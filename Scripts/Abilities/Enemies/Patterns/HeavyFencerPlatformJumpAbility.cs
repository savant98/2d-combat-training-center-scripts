using UnityEngine;

// Player와 다른 높이의 발판을 연결하는 이동 패턴이다. 도약 궤적을 모터로 먼저 확인하고, 고정 틱에서는 속도만 전달한다.
[DefaultExecutionOrder(-50)]
public sealed class HeavyFencerPlatformJumpAbility : AiAbility
{
    [SerializeField] private FencerRig rig;

    private HeavyFencerPlatformJumpDataSO settings;
    private BoxCollider2D body;
    private PlayerController targetPlayer;
    private EnemyPlatformJumpPath path;
    private float nextCheckAt, flightTime;
    private bool ownsGravity, landed;
    private HeavyFencerPose startPose, currentPose, recoverFrom, restPose;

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

    // 경로 계산은 다른 적과 같은 EnemyPlatformJumpPlanner(모터 몸 쓸기)를 쓴다.
    private bool TryBuildPath(PlayerController player, out EnemyPlatformJumpPath result)
        => EnemyPlatformJumpPlanner.TryBuild(controller, body, player, new EnemyPlatformJumpLimits(settings.minHeightDifference, settings.maxRise,
            settings.maxDrop, settings.maxDistance, settings.horizontalSpeed, settings.apexClearance, settings.landingOffset), data.executeTime, out result);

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
        if ((flightTime > 0f && controller.IsGrounded) || flightTime >= path.Duration + EnemyPlatformJumpPlanner.LandingTime)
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
}
