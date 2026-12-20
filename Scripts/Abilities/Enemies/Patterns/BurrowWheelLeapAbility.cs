using UnityEngine;

// 굴착 휠 도약 강습(2026-12-19 광산 새 적). Player가 이어지지 않은 다른 높이 발판(높이 차 minHeightDifference 이상, 가로 maxDistance 안)에
// 서 있고 건너갈 경로가 비었으면, 칼날을 펴고 그 발판의 Player 자리로 뛰어 내리찍는다. 먼 발판도 이 패턴으로 건너간다(3차 검수 — 발판 도약 통합).
// - 준비: 멈춰 팔을 접고 칼날을 편다. 뒤로 감으며 몸을 젖혀 웅크린다.
// - 실행: 탄도 궤적(EnemyPlatformJumpPlanner Ballistic — 모터 몸 쓸기로 확인)의 출발 속도로 한 번 쏘고, 세로는 컨트롤러 중력에 맡긴다.
//   가로 속도만 비행 내내 유지해 가로 등속 + 중력 포물선이 된다(직선 구간 없음, 위치 직접 대입 없음).
//   날아가는 동안 칼날 원 안의 대상을 한 번씩 맞힌다. 바닥에 닿거나 벽에 막히면 회수로 넘어간다.
// - 회수: 착지 충격을 가라앉힌 뒤 칼날을 접고 팔을 편다.
[DefaultExecutionOrder(-50)]
public sealed class BurrowWheelLeapAbility : BurrowWheelAbility
{
    [Tooltip("경로를 잴 몸 충돌 상자(모터 Collider, 아래 끝 = 바닥)입니다.")]
    [SerializeField] private Collider2D body;

    private BurrowWheelLeapDataSO settings;
    private PlayerController targetPlayer;
    private EnemyPlatformJumpPath path;
    private Vector2 launchVelocity;
    private bool airborne, launched, wallStopped;

    public bool Flying => State == AbilityState.Execute && airborne;
    public bool Landed { get; private set; }
    public int Leaps { get; private set; }
    public float PathTargetX => path.TargetX;
    /// <summary>검증용: 계획 궤적(쏜 순간 = 0초)의 위치·비행 시간·쏜 속도</summary>
    public Vector2 PlannedPosition(float time) => path.PositionAt(time);
    public float PlannedDuration => path.Duration;
    public Vector2 LaunchVelocity => launchVelocity;

    protected override void Awake()
    {
        base.Awake();
        settings = (BurrowWheelLeapDataSO)data;
        if (body == null) body = GetComponent<BoxCollider2D>();
    }

    public override bool CanBegin()
    {
        if (rig == null || !controller.IsGrounded || !AcquireTarget() || !target.TryGetComponent(out PlayerController player) || !player.IsGrounded)
            return false;
        if (!TryBuild(player, out _)) return false;
        targetPlayer = player;
        return true;
    }

    private bool TryBuild(PlayerController player, out EnemyPlatformJumpPath result)
        => EnemyPlatformJumpPlanner.TryBuild(controller, body, player, settings.Limits, data.executeTime, out result);

    protected override void OnWindupStart()
    {
        if (targetPlayer == null && !CanBegin())
        {
            StopAbility();
            return;
        }
        FaceTarget();
        Landed = false;
        BeginStrike();
    }

    protected override void OnWindup(float t)
    {
        float u = Mathf.Clamp01(t / Mathf.Max(.01f, data.windupTime));
        controller.Velocity.x = Mathf.MoveTowards(controller.Velocity.x, 0f, 30f * Time.deltaTime);
        rig.Fold(1f);
        rig.Deploy(Smooth(u / .6f));
        // 뒤로 감았다가 튀어 오르기 직전 앞으로 헛돈다. 몸을 젖혀 웅크린다.
        rig.Spin(u < .7f ? -settings.coilSpin * Mathf.Sin(u / .7f * Mathf.PI) : settings.airSpin * Smooth((u - .7f) / .3f));
        rig.Tilt(9f * Mathf.Sin(Mathf.Clamp01(u / .8f) * Mathf.PI * .5f) * (u < .9f ? 1f : 1f - (u - .9f) / .1f));
    }

    protected override void OnExecuteStart()
    {
        // 준비 중 Player가 발판을 떠나거나 경로가 막혔으면 취소한다.
        if (targetPlayer == null || !TryBuild(targetPlayer, out path))
        {
            ForceRecover();
            return;
        }
        controller.FacingUpdate(path.Direction);
        // 컨트롤러는 이동 전에 중력을 먼저 더한다(반암시적 적분) — 반 틱 몫을 더해 쏘면 매 틱 위치가 계획 포물선과 같다.
        launchVelocity = path.InitialVelocity + new Vector2(0f, path.Gravity * Time.fixedDeltaTime * .5f);
        airborne = true;
        launched = false;
        wallStopped = false;
        controller.OnWallHit += HandleWallHit;
        controller.OnLanded += HandleLanded;
        Leaps++;
        Play(settings.launchFeedback, rig.SurfacePoint(Vector2.up), FacingRotation);
    }

    // CharacterController2D보다 먼저 돈다(DefaultExecutionOrder -50): 첫 틱에 출발 속도를 넣고, 그 뒤는 가로 속도만 유지한다.
    private void FixedUpdate()
    {
        if (State != AbilityState.Execute || !airborne || brain == null || brain.IsPaused) return;
        if (launched && controller.IsGrounded)
        {
            Landed = true;
            ForceRecover();
            return;
        }
        if (!launched)
        {
            controller.Velocity = launchVelocity;
            launched = true;
        }
        else controller.Velocity.x = launchVelocity.x;
    }

    protected override void OnExecute(float t)
    {
        rig.Fold(1f);
        rig.Deploy(1f);
        rig.Spin(settings.airSpin);
        if (!airborne) return;
        rig.ApplyPose();
        Strike(rig.CenterWorld, settings.hitRadius, settings.damage, settings.hitFeedback);
    }

    private void HandleLanded()
    {
        if (!airborne || State != AbilityState.Execute) return;
        Landed = true;
        ForceRecover();
    }

    // 벽에 막히면 그 자리에서 중력으로 떨어진다(가로 속도를 버린다).
    private void HandleWallHit()
    {
        if (!airborne || State != AbilityState.Execute) return;
        wallStopped = true;
        ForceRecover();
    }

    protected override bool CanFinishExecute(float elapsed) => !airborne && elapsed > 0f || elapsed >= data.executeTime;

    protected override void OnRecoverStart()
    {
        ReleaseFlight();
        if (Landed) Play(settings.landFeedback, rig.SurfacePoint(Vector2.up), Quaternion.identity);
    }

    protected override void OnRecover(float t)
    {
        float u = Mathf.Clamp01(t / Mathf.Max(.01f, data.recoverTime));
        // 아직 공중이면(실행 시간 초과) 가로 속도를 그대로 두어 포물선을 이어 간다. 바닥·벽이면 멈춘다.
        if (controller.IsGrounded || wallStopped) controller.Velocity.x = 0f;
        rig.Spin(Mathf.Lerp(settings.airSpin * .5f, 0f, Smooth(u / .5f)));
        rig.Deploy(1f - Smooth((u - .15f) / .45f));
        rig.Fold(u < .65f ? 1f : 1f - Smooth((u - .65f) / .35f));
        rig.Tilt(-settings.landingSettleDegrees * Mathf.Exp(-t * 7f) * Mathf.Sin(t * 22f + .6f));
    }

    protected override void OnStop()
    {
        ReleaseFlight();
        targetPlayer = null;
        base.OnStop();
    }

    private void OnDisable()
    {
        if (IsRunning) StopAbility();
        ReleaseFlight();
    }

    private void ReleaseFlight()
    {
        if (!airborne || controller == null) return;
        controller.OnWallHit -= HandleWallHit;
        controller.OnLanded -= HandleLanded;
        airborne = false;
    }
}
