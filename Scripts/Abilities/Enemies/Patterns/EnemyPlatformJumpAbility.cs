using UnityEngine;

// 지상 적 발판 도약(2026-12-18 광학병기훈련 새 적 — 렌즈 정찰기·결정 잠행기). Player가 다른 높이의 발판에 서 있고 건너갈 경로가 비었으면
// 그 발판의 Player 앞자리로 뛰어 따라잡는다. 경로 판정은 HeavyFencer 발판 도약과 같은 EnemyPlatformJumpPlanner(모터 몸 쓸기)다.
// - 준비: 멈춰 Player 쪽을 본다(웅크림은 Clip).
// - 실행: 준비 중 Player가 발판을 떠났으면 취소한다. 중력을 끄고 경로를 고정 틱마다 속도로만 따라간다(위치 직접 대입 없음).
//   바닥에 닿거나 벽에 막히거나 경로 시간이 지나면 회수로 넘어간다.
// - 회수: 중력을 되돌리고 멈춰 선다(착지 눌림은 Clip).
// 순찰 규칙(ProbeEngagementRuleSO.platformJumpAbilityKey)이 TryPrepare로 고른다(가중치 자동 선택에서는 빼 둔다).
// 비행 중 몸의 회전·기울기는 각 적의 Rig가 FlightProgress·Flying·JumpDirection을 읽어 그린다.
[DefaultExecutionOrder(-50)]
public class EnemyPlatformJumpAbility : AiAbility
{
    private const float SelectionInterval = .22f;

    [Tooltip("경로를 잴 몸 충돌 상자(모터 Collider, 아래 끝 = 발)입니다.")]
    [SerializeField] private Collider2D body;

    private EnemyPlatformJumpDataSO settings;
    private PlayerController targetPlayer;
    private EnemyPlatformJumpPath path;
    private float nextCheckAt, flightTime;
    private bool ownsGravity;

    public override bool IsBodyAttackActive => false;
    /// <summary>뛰어올라 아직 착지·중단되지 않았는지.</summary>
    public bool Flying => State == AbilityState.Execute && ownsGravity;
    /// <summary>비행 진행률(0~1). 비행 전은 0, 끝난 뒤는 1.</summary>
    public float FlightProgress { get; private set; }
    /// <summary>준비 진행률(0~1)과 회수 경과 시간(초). Rig가 웅크림·착지 자세에 쓴다.</summary>
    public float WindupProgress { get; private set; }
    public float RecoverElapsed { get; private set; }
    /// <summary>비행 시간(초)과 방향(+1 오른쪽, -1 왼쪽).</summary>
    public float FlightDuration => path.Duration;
    public int JumpDirection { get; private set; } = 1;
    /// <summary>이번 도약이 실제 착지로 끝났는지(벽·취소는 false).</summary>
    public bool Landed { get; private set; }
    /// <summary>검증용: 시작한 도약 수.</summary>
    public int Jumps { get; private set; }

    private void Awake()
    {
        settings = (EnemyPlatformJumpDataSO)data;
        if (body == null) body = GetComponent<BoxCollider2D>();
    }

    /// <summary>Player가 다른 높이의 발판에 있고 건너갈 경로가 비었으면 true(규칙이 고르기 전에 부른다).</summary>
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

    private bool TryBuildPath(PlayerController player, out EnemyPlatformJumpPath result)
        => EnemyPlatformJumpPlanner.TryBuild(controller, body, player, settings.Limits, data.executeTime, out result);

    protected override void OnWindupStart()
    {
        controller.Velocity.x = 0f;
        Landed = false;
        FlightProgress = WindupProgress = RecoverElapsed = 0f;
        if (targetPlayer != null)
        {
            JumpDirection = targetPlayer.transform.position.x >= transform.position.x ? 1 : -1;
            controller.FacingUpdate(JumpDirection);
        }
    }

    protected override void OnWindup(float elapsed)
    {
        controller.Velocity.x = 0f;
        WindupProgress = Mathf.Clamp01(elapsed / Mathf.Max(.01f, data.windupTime));
    }

    protected override void OnExecuteStart()
    {
        // 준비 중 Player가 발판을 떠나거나 발판이 사라졌으면 이동을 취소한다.
        if (!TryBuildPath(targetPlayer, out path))
        {
            ForceRecover();
            return;
        }

        JumpDirection = path.Direction;
        controller.FacingUpdate(JumpDirection);
        ownsGravity = true;
        controller.GravityOn = false;
        controller.OnWallHit += ForceRecover;
        controller.OnLanded += OnLanded;
        flightTime = 0f;
        Jumps++;
    }

    private void FixedUpdate()
    {
        if (State != AbilityState.Execute || !ownsGravity || brain.IsPaused) return;
        if ((flightTime > 0f && controller.IsGrounded) || flightTime >= path.Duration + EnemyPlatformJumpPlanner.LandingTime)
        {
            Landed = controller.IsGrounded;
            ForceRecover();
            return;
        }

        float nextTime = flightTime + Time.fixedDeltaTime;
        controller.Velocity = (path.PositionAt(nextTime) - path.PositionAt(flightTime)) / Time.fixedDeltaTime;
        flightTime = nextTime;
        FlightProgress = Mathf.Clamp01(flightTime / Mathf.Max(.01f, path.Duration));
    }

    private void OnLanded()
    {
        if (!ownsGravity || State != AbilityState.Execute) return;
        Landed = true;
        ForceRecover();
    }

    protected override void OnRecoverStart()
    {
        FlightProgress = 1f;
        ReleaseFlight();
    }

    protected override void OnRecover(float elapsed)
    {
        controller.Velocity.x = 0f;
        RecoverElapsed = elapsed;
    }

    protected override void OnStop()
    {
        ReleaseFlight();
        targetPlayer = null;
        FlightProgress = 0f;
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
