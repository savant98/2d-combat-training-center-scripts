using UnityEngine;

// 정사각형 몸체가 진행 방향 아래 모서리를 축으로 한 면씩 넘어가며 바닥을 이동하는 순찰 패턴이다(Jumper).
// - 한 번 넘어가기: 앞쪽 아래 모서리를 축으로 몸체를 들어 올려 꼭대기(45도)를 넘긴 뒤, 모서리 축 중력 회전으로 떨어져
//   다음 면이 바닥에 닿는다. 착지 직후 같은 모서리를 축으로 살짝 젖혀졌다 돌아오고, 잠시 쉰 뒤 다음으로 넘어간다.
// - 수평 이동은 각도에서 계산한다. 중심 x = 출발 x + 방향 × s/2·(1 + sinθ - cosθ)이므로 축 모서리가 미끄러지지 않고,
//   들어 올릴 때 느렸다가 떨어질 때 빨라진다. 이동은 controller.Velocity로만 하며 충돌은 RaycastMotor2D가 처리한다.
// - 각도는 물리 단계(FixedUpdate)에서 진행하고, 이번 물리 단계에 목표 위치까지 가는 Velocity.x를 넣는다.
//   [DefaultExecutionOrder]로 CharacterController2D.FixedUpdate보다 먼저 실행된다.
// - 벽: 넘어가기 전에 RaycastMotor2D.RaycastEnvironment로 진행 방향의 벽까지 거리를 잰다. 한 칸이 남지 않으면
//   벽 쪽으로 기울었다 떨어져 돌아온 뒤 방향을 바꾼다. 예상하지 못한 벽에 막히면(OnWallHit) 그 자리에서 떨어져 돌아온다.
// - 발판 끝: 넘어가기 전에 RaycastMotor2D.HasFloorAhead로 한 칸 넘어가 놓일 자리의 앞 끝 발밑에 바닥이 있는지 본다(TumblePatrolDataSO.turnAtLedges).
//   바닥이 없으면 넘어가지 않고 돌아선다. 매번 플레이어 쪽으로 가는 순찰(facePlayerAfterEachStep)에 이 확인을 켜면 플레이어가 발판 끝 너머에 있을 때
//   반대쪽으로 한 칸 간 뒤 다시 플레이어 쪽으로 돌아오므로 발판 끝에서 왔다 갔다 한다. 반대쪽도 막혔으면 돌아서지 않고 그 자리에서 기다린다
//   (기다리는 동안에도 다른 패턴에 자리를 넘길 수 있다). Bulwark는 발판 끝에 서 있는 일이 잦아 이 확인을 끄고 낭떠러지 너머의 플레이어를 따라간다(2026-12-17 사용자).
// - 감지·전환: 플레이어 감지와 다음 패턴 선택은 AiPatternProfileSO의 규칙이 맡는다. 바닥에 놓여 쉬는 동안에만 자리를 넘기고,
//   넘긴 패턴(점프)이 끝나면 순찰로 돌아와 플레이어 쪽으로 출발한다(방향 규칙은 Roller의 GroundPatrolAbility와 같다).
// - 외형의 회전·들림은 EnemyTumbleVisual이 실제 이동 거리로 계산한다.
// - 정다각형(TumblePatrolDataSO.sides): 정사각형은 45도 꼭대기·90도 한 면, 정삼각형(Prism)은 60도 꼭대기·120도 한 면이다. 기하는 EnemyTumbleVisual이 맡는다.
// - 간 보기(IFencerPatrol, holdMaxDistance > 0일 때만): 감지 규칙(ProbeEngagementRuleSO)이 거리 유지를 켜면 넘어가기 전마다 플레이어와의
//   수평 거리를 보고 멀면 다가가고 가까우면 물러난다. 한 면을 넘어가면 구간을 벗어나는 자리에서는 플레이어 쪽으로 기울었다 돌아오는 몸짓(feint)만 한다.
//   거리 유지 중에는 넘어가는 방향과 관계없이 플레이어를 바라본다.
//   다가가기만(approachOnly, Prism — 2026-12-18 사용자 "간 보기는 삼각형과 안 어울림, 한 모션에 묶인 이동은 마지막 방향으로"): 넘어가기 전마다
//   플레이어 쪽을 다시 읽어 그쪽으로만 넘어가고(넘어가는 도중에는 방향을 바꾸지 않는다), holdMinDistance 안이거나 막혔으면 쉬며 공격을 기다린다.
[DefaultExecutionOrder(-50)]
public class TumblePatrolAbility : AiAbility, IFencerPatrol
{
    private enum Phase { Rest, Lift, Fall, Bounce, BlockedTilt, FallBack }

    // 벽까지 거리를 잴 때 충돌 상자 앞면에서 안쪽으로 물린 거리(칸). 벽에 붙어 있어도 광선이 벽 안에서 시작하지 않는다.
    private const float WallProbeInset = 0.05f;
    // 충돌 상자 위아래 끝에서 띄운 광선 높이(칸). 바닥·천장을 벽으로 읽지 않는다.
    private const float WallProbeEdgeMargin = 0.1f;
    // 이 각도보다 덜 기울 만큼 벽이 가까우면 기울지 않고 바로 돌아선다(도).
    private const float MinBlockedTilt = 1f;
    // 꼭대기를 넘은 채 막혀도 뒤로 떨어지도록 되돌아오는 회전에 주는 최소 토크 비율(sin 8도).
    private const float MinFallBackTorque = 0.14f;
    // 막혀서 기울 때 벽에 닿는 순간의 속도(곡선 끝 기울기). 1보다 크면 툭 부딪힌다.
    private const float BlockedTiltEndSlope = 1.2f;
    private const int GravitySubsteps = 4;
    // 넘어가 놓일 자리의 앞 끝에서 안쪽으로 물린 바닥 확인 거리(칸). 발판 끝에 딱 맞게 놓이는 자리도 바닥으로 본다.
    private const float LedgeProbeInset = 0.1f;

    [Tooltip("외형을 돌리고 들어 올리는 표시 컴포넌트입니다. 비워 두면 이동만 합니다.")]
    [SerializeField] private EnemyTumbleVisual tumbleVisual;
    [Tooltip("벽까지 거리를 잴 높이 범위로 쓰는 몸 충돌 상자입니다. 비워 두면 루트 가운데 한 변 크기의 정사각형으로 봅니다(Jumper·Bulwark). 정삼각형처럼 충돌 상자 가운데가 루트와 다르면 지정합니다.")]
    [SerializeField] private Collider2D bodyCollider;

    private TumblePatrolDataSO patrolData;
    private AiPatternDirector patternDirector;
    private int patrolDirection = 1;
    private bool wallHitSubscribed;
    private bool returningFromOtherPattern;
    // 발판 끝에서 돌아서지 않고 기다리는 중(앞은 발판 끝이고 반대쪽도 막힘).
    private bool waitingAtLedge;

    private Phase phase = Phase.Rest;
    private float phaseTime;
    private float restTime;
    private float angle;           // 이번에 넘어간 각도(도)
    private float angularSpeed;    // 도/초
    private float blockedTiltAngle;
    private float stepStartX;
    private int stepDirection = 1;
    private int stepsCompleted;
    private bool awaitingFaceDirection;
    private bool hasFaceDirection;
    private float expectedFaceX;
    private int sampledFaceDirection;
    // 간 보기: 거리 유지 중인지, 유지가 끝나는 시각, 지금 기울기가 간 보기 몸짓인지.
    private bool holdingPlayer;
    private float holdUntil;
    private bool feinting;
    // 다가가기만: 가까워서(또는 막혀서) 넘어가지 않고 쉬는 중이면 공격에 자리를 넘길 수 있다.
    private bool holdResting;

    private int Sides => Mathf.Max(3, patrolData.sides);
    private float TopAngle => EnemyTumbleVisual.TopAngle(Sides);
    private float StepAngle => EnemyTumbleVisual.StepAngle(Sides);
    private bool HoldEnabled => patrolData.holdMaxDistance > 0f;

    public bool HoldingPlayer => holdingPlayer;
    public bool HoldElapsed => holdingPlayer && Time.time >= holdUntil;

    public void SetHoldPlayer(bool hold)
    {
        hold &= HoldEnabled;
        if (hold && !holdingPlayer)
            holdUntil = Time.time + Random.Range(Mathf.Min(patrolData.holdDuration.x, patrolData.holdDuration.y), Mathf.Max(patrolData.holdDuration.x, patrolData.holdDuration.y));
        holdingPlayer = hold;
        if (hold)
            FacePlayer();
    }

    public int PatrolDirection => patrolDirection;
    public int StepsCompleted => stepsCompleted;
    public bool IsResting => phase == Phase.Rest;
    public bool IsWaitingAtLedge => waitingAtLedge;

    /// <summary>새 면이 완전히 넘어간 단계와 목표 중심 X를 알린다. 실제 모터 이동은 이 알림 이후 적용된다.</summary>
    public event System.Action<float> OnFaceLanded;

    // 바닥에 놓여 쉬는 동안에만 다른 패턴으로 넘어간다. 넘어가는 도중에 멈춰 기울어진 채 점프하지 않는다.
    // 발판 끝에서 기다리는 중이면 넘어간 횟수와 관계없이 넘긴다(움직일 수 없는 자리에서 공격까지 막히지 않게).
    public override bool CanYieldToPattern =>
        State == AbilityState.Execute && phase == Phase.Rest && (stepsCompleted >= patrolData.minStepsBeforeYield || waitingAtLedge || holdResting);

    private void Awake()
    {
        patrolData = (TumblePatrolDataSO)data;
        patternDirector = GetComponent<AiPatternDirector>();
    }

    protected override void OnWindupStart()
    {
        // 처음 순찰할 때는 바라보던 방향으로 간다. 다른 패턴을 마치고 돌아오면 플레이어 쪽으로 출발한다.
        var aim = EnemyTargeting.TargetOf(controller);
        int direction = controller.Facing >= 0 ? 1 : -1;
        if ((patrolData.facePlayerAfterEachStep || returningFromOtherPattern && patrolData.facePlayerAfterOtherPattern) && aim != null)
        {
            float deltaX = aim.position.x - transform.position.x;
            if (Mathf.Abs(deltaX) > 0.01f)
                direction = deltaX > 0f ? 1 : -1;
        }
        returningFromOtherPattern = false;

        patrolDirection = direction;
        controller.FacingUpdate(patrolDirection);
        // 공격을 마치고 돌아오면 새 유지 시간으로 간 보기를 다시 시작한다(감지 규칙이 다시 켠다).
        holdingPlayer = false;

        // 바닥에 놓인 자세에서 쉬지 않고 바로 첫 번째로 넘어간다.
        ResetStepState();
        restTime = patrolData.restDuration;
        stepsCompleted = 0;
        waitingAtLedge = false;
        controller.Velocity.x = 0f;

        SetWallHitSubscription(true);
    }

    // 순찰은 시간으로 끝나지 않는다. Profile 규칙이 다른 패턴을 고를 때 AiBrain이 중단한다.
    protected override bool CanFinishExecute(float elapsed) => false;

    protected override void OnStop()
    {
        SetWallHitSubscription(false);
        ResetStepState();
        controller.Velocity.x = 0f;
        holdingPlayer = false;

        // AiBrain은 정지할 때 IsPaused를 먼저 켜고 패턴을 멈춘다. 정지가 아니면 Profile 규칙이 다른 패턴으로 자리를 넘긴 것이다.
        bool paused = brain != null && brain.IsPaused;
        returningFromOtherPattern = !paused;

        // 자리를 넘긴 패턴(점프)이 끝나면 무작위 선택 없이 순찰로 돌아와 플레이어 쪽으로 굴러간다.
        // 등장·사망으로 정지한 경우에는 ResumeBrain이 첫 패턴을 다시 정한다.
        if (!paused && brain != null)
            brain.ForceNextAbility(this);
    }

    private void OnDestroy()
    {
        SetWallHitSubscription(false);
    }

    private void FixedUpdate()
    {
        if (State != AbilityState.Windup && State != AbilityState.Execute)
            return;

        float dt = Time.fixedDeltaTime;
        if (phase == Phase.Rest)
        {
            controller.Velocity.x = 0f;
            restTime += dt;

            // 공중(발판 끝에서 떨어지는 중)에서는 착지할 때까지 기다린다.
            if (restTime < patrolData.restDuration || !controller.IsGrounded)
                return;
            if (!TryBeginStep())
                return;
        }

        bool finished = AdvancePhase(dt);

        // 이번 물리 단계가 끝날 때 몸체가 있어야 할 위치로 가는 속도를 넣는다. 가로막히면 RaycastMotor2D가 멈춘다.
        float targetX = stepStartX + stepDirection * EnemyTumbleVisual.ForwardOffset(patrolData.tumbleSize, angle, Sides);
        controller.Velocity.x = (targetX - transform.position.x) / dt;

        if (finished)
            FinishStep();
    }

    // 다음으로 넘어갈 수 있으면 넘어가기를, 벽이 가까우면 벽 쪽으로 기울기를 시작한다. 바로 돌아섰으면 false다.
    private bool TryBeginStep()
    {
        float size = patrolData.tumbleSize;
        // 발판 끝에서 기다리던 플레이어 쪽 순찰은 플레이어가 반대쪽으로 가면 그쪽으로 출발한다(넘어가지 않아 면마다 방향을 다시 읽지 못한다).
        if (waitingAtLedge && patrolData.facePlayerAfterEachStep)
        {
            int side = PlayerSide();
            if (side != 0 && side != patrolDirection)
            {
                patrolDirection = side;
                controller.FacingUpdate(patrolDirection);
            }
        }

        if (holdingPlayer)
            return TryBeginHoldStep(size);

        float gap = MeasureWallGap(patrolDirection, size);
        bool ledgeAhead = gap >= size && !HasStepFloor(patrolDirection, size);
        // 벽 기울기·회귀·발판 끝을 우선하고, 이동 가능한 면에서만 Profile의 동종 회피를 적용한다.
        if (gap >= size && !ledgeAhead && patternDirector != null)
        {
            int direction = patternDirector.ResolvePatrolDirection(this, patrolDirection);
            if (direction != patrolDirection && CanStep(direction, size))
            {
                patrolDirection = direction;
                controller.FacingUpdate(patrolDirection);
                gap = MeasureWallGap(patrolDirection, size);
            }
        }

        ResetStepState();
        if (ledgeAhead)
        {
            // 발판 끝: 넘어가면 떨어진다. 반대쪽으로 넘어갈 수 있으면 돌아서고(플레이어 쪽 순찰은 한 칸 뒤 다시 플레이어 쪽으로 온다), 반대쪽도 막혔으면 기다린다.
            waitingAtLedge = !CanStep(-patrolDirection, size);
            if (!waitingAtLedge)
                TurnAround();
            return false;
        }
        waitingAtLedge = false;

        stepStartX = transform.position.x;
        stepDirection = patrolDirection;

        if (gap >= size)
        {
            phase = Phase.Lift;
        }
        else
        {
            // 한 칸이 남지 않았다. 앞 변 끝이 벽에 닿는 각도(정사각형은 asin(남은 거리 / 한 변))까지만 기울었다가 돌아온다.
            blockedTiltAngle = Mathf.Min(patrolData.maxBlockedTiltAngle, TopAngle - 1f, EnemyTumbleVisual.FrontReachAngle(size, gap, Sides));
            if (blockedTiltAngle < MinBlockedTilt)
            {
                TurnAround();
                return false;
            }
            phase = Phase.BlockedTilt;
        }

        if (tumbleVisual != null)
            tumbleVisual.BeginStep(stepStartX, stepDirection, size, Sides);
        return true;
    }

    // 간 보기 중 한 번: 멀면 플레이어 쪽, 가까우면 반대쪽으로 넘어간다. 구간 안이면 넘어가도 구간에 남는 쪽(둘 다면 무작위)으로 가고,
    // 어느 쪽도 구간을 벗어나거나 막혔으면 플레이어 쪽으로 기울었다 돌아오는 몸짓만 한다. 벽·발판 끝으로는 넘어가지 않는다.
    private bool TryBeginHoldStep(float size)
    {
        waitingAtLedge = false;
        holdResting = false;
        int side = PlayerSide();
        var aim = EnemyTargeting.TargetOf(controller);
        if (side == 0 || aim == null)
        {
            ResetStepState();
            holdResting = true;
            return false;
        }
        FacePlayer();
        float distance = Mathf.Abs(aim.position.x - transform.position.x);
        if (patrolData.approachOnly)
            return TryBeginApproachStep(size, side, distance);
        float min = Mathf.Min(patrolData.holdMinDistance, patrolData.holdMaxDistance);
        float max = Mathf.Max(patrolData.holdMinDistance, patrolData.holdMaxDistance);
        bool towardOk = CanStep(side, size), awayOk = CanStep(-side, size);
        int direction = 0;
        if (distance > max)
            direction = towardOk ? side : 0;
        else if (distance < min)
            direction = awayOk ? -side : 0;
        else
        {
            bool towardStays = towardOk && distance - size >= min;
            bool awayStays = awayOk && distance + size <= max;
            if (towardStays && awayStays) direction = Random.value < .5f ? side : -side;
            else if (towardStays) direction = side;
            else if (awayStays) direction = -side;
        }

        ResetStepState();
        stepStartX = transform.position.x;
        if (direction != 0)
        {
            patrolDirection = stepDirection = direction;
            phase = Phase.Lift;
        }
        else
        {
            // 넘어가지 않고 플레이어 쪽으로 기울었다 돌아온다. 앞이 벽이면 벽에 닿는 각도까지만 기운다.
            float feint = Mathf.Min(patrolData.holdFeintAngle, TopAngle - 1f, EnemyTumbleVisual.FrontReachAngle(size, MeasureWallGap(side, size), Sides));
            if (feint < MinBlockedTilt)
                return false;
            patrolDirection = stepDirection = side;
            blockedTiltAngle = feint;
            feinting = true;
            phase = Phase.BlockedTilt;
        }
        if (tumbleVisual != null)
            tumbleVisual.BeginStep(stepStartX, stepDirection, size, Sides);
        return true;
    }

    // 다가가기만: 멀면 플레이어 쪽으로 한 면 넘어가고, 가깝거나 그쪽이 벽·발판 끝이면 쉰다(몸짓 없음).
    private bool TryBeginApproachStep(float size, int side, float distance)
    {
        ResetStepState();
        if (distance <= Mathf.Min(patrolData.holdMinDistance, patrolData.holdMaxDistance) || !CanStep(side, size))
        {
            holdResting = true;
            return false;
        }
        stepStartX = transform.position.x;
        patrolDirection = stepDirection = side;
        phase = Phase.Lift;
        if (tumbleVisual != null)
            tumbleVisual.BeginStep(stepStartX, stepDirection, size, Sides);
        return true;
    }

    private void FacePlayer()
    {
        int side = PlayerSide();
        if (side != 0)
            controller.FacingUpdate(side);
    }

    // 각도를 이번 물리 단계 끝의 목표로 진행한다. 이번 단계로 넘어가기·기울기가 끝나면 true다.
    private bool AdvancePhase(float dt)
    {
        phaseTime += dt;
        switch (phase)
        {
            case Phase.Lift:
            {
                // 멈춘 상태에서 천천히 들어 올려 topAngularSpeed로 꼭대기를 넘는다.
                float u = Mathf.Clamp01(phaseTime / patrolData.liftDuration);
                float endSlope = Mathf.Clamp(patrolData.topAngularSpeed * patrolData.liftDuration / TopAngle, 0f, 2.9f);
                angle = TopAngle * Hermite(u, endSlope);
                if (u >= 1f)
                {
                    angle = TopAngle;
                    angularSpeed = patrolData.topAngularSpeed;
                    phase = Phase.Fall;
                    phaseTime = 0f;
                }
                return false;
            }
            case Phase.Fall:
                IntegrateCornerGravity(dt, false);
                if (angle < StepAngle)
                    return false;
                angle = StepAngle;
                angularSpeed = 0f;
                expectedFaceX = stepStartX + stepDirection * patrolData.tumbleSize;
                awaitingFaceDirection = patrolData.facePlayerAfterEachStep;
                OnFaceLanded?.Invoke(expectedFaceX);
                if (patrolData.landingBounceAngle <= 0f)
                    return true;
                phase = Phase.Bounce;
                phaseTime = 0f;
                return false;

            case Phase.Bounce:
            {
                // 새 면이 바닥을 친 반동으로 같은 모서리를 축으로 살짝 젖혀졌다가 다시 놓인다.
                float u = Mathf.Clamp01(phaseTime / patrolData.landingBounceDuration);
                angle = StepAngle - patrolData.landingBounceAngle * Mathf.Sin(Mathf.PI * u);
                if (u < 1f)
                    return false;
                angle = StepAngle;
                return true;
            }
            case Phase.BlockedTilt:
            {
                // 벽 쪽으로 기울다가 앞쪽 위 모서리가 벽에 닿으면 멈춘다.
                float duration = feinting
                    ? Mathf.Max(0.02f, patrolData.holdFeintDuration)
                    : Mathf.Max(0.02f, patrolData.blockedTiltDuration * blockedTiltAngle / Mathf.Max(1f, patrolData.maxBlockedTiltAngle));
                float u = Mathf.Clamp01(phaseTime / duration);
                angle = blockedTiltAngle * Hermite(u, BlockedTiltEndSlope);
                if (u >= 1f)
                {
                    angle = blockedTiltAngle;
                    angularSpeed = 0f;
                    phase = Phase.FallBack;
                    phaseTime = 0f;
                }
                return false;
            }
            case Phase.FallBack:
                IntegrateCornerGravity(dt, true);
                if (angle > 0f)
                    return false;
                angle = 0f;
                angularSpeed = 0f;
                return true;
        }
        return false;
    }

    // 모터 적용 이후의 물리 단계에서만 호출한다. 한 면마다 플레이어 위치를 한 번만 읽는다.
    public void SamplePlayerAfterFaceMove()
    {
        if (!awaitingFaceDirection || brain == null || brain.IsPaused || !IsRunning || holdingPlayer) return;
        if (Mathf.Abs(transform.position.x - expectedFaceX) > .03f)
        {
            awaitingFaceDirection = false;
            return;
        }
        if (!controller.IsGrounded) return;
        awaitingFaceDirection = false;
        var aim = EnemyTargeting.TargetOf(controller);
        float deltaX = aim != null ? aim.position.x - transform.position.x : 0f;
        sampledFaceDirection = Mathf.Abs(deltaX) > .01f ? (deltaX > 0f ? 1 : -1) : patrolDirection;
        hasFaceDirection = true;
        if (phase == Phase.Rest)
        {
            patrolDirection = sampledFaceDirection;
            controller.FacingUpdate(patrolDirection);
            hasFaceDirection = false;
        }
    }

    private void FinishStep()
    {
        bool completedTumble = phase == Phase.Fall || phase == Phase.Bounce;
        if (completedTumble)
        {
            stepsCompleted++;
            if (hasFaceDirection)
            {
                patrolDirection = sampledFaceDirection;
                controller.FacingUpdate(patrolDirection);
            }
        }
        else if (feinting)
        {
            // 간 보기 몸짓은 한 번 넘어간 것으로 센다(구간 안에서 몸짓만 이어져도 공격으로 넘어갈 수 있게).
            stepsCompleted++;
        }
        else
        {
            // 벽에 막혀 제자리로 떨어졌다. 쉬었다가 반대 방향으로 간다.
            TurnAround();
        }

        bool preservePending = completedTumble && awaitingFaceDirection;
        ResetStepState();
        awaitingFaceDirection = preservePending;
        if (tumbleVisual != null)
            tumbleVisual.EndStep();
    }

    // 모서리 축 회전: θ'' = g · CornerGravityRate · sin(θ - 꼭대기 각). 정사각형은 3g / (2√2·s) · sin(θ - 45도)다
    // (한 변 s인 정사각형 판의 모서리 축 관성 모멘트 2ms²/3, 중심이 축에서 s/√2). 꼭대기보다 작으면 되돌아오고, 크면 넘어간다.
    private void IntegrateCornerGravity(float dt, bool fallingBack)
    {
        float k = patrolData.tumbleGravity * EnemyTumbleVisual.CornerGravityRate(patrolData.tumbleSize, Sides) * Mathf.Rad2Deg;
        float top = TopAngle;
        float h = dt / GravitySubsteps;
        for (int i = 0; i < GravitySubsteps; i++)
        {
            float torque = Mathf.Sin((angle - top) * Mathf.Deg2Rad);
            if (fallingBack)
                torque = Mathf.Min(torque, -MinFallBackTorque);
            angularSpeed += k * torque * h;
            angle += angularSpeed * h;
        }
    }

    // 삼차 Hermite 곡선: H(0)=0, H(1)=1, H'(0)=0, H'(1)=endSlope. endSlope가 3보다 작으면 단조 증가한다.
    private static float Hermite(float u, float endSlope)
    {
        float u2 = u * u;
        return u2 * (3f - 2f * u) + endSlope * u2 * (u - 1f);
    }

    // direction 쪽으로 한 번 넘어갈 수 있는지: 벽까지 한 칸이 남고 넘어가 놓일 자리에 바닥이 있다.
    private bool CanStep(int direction, float size) => MeasureWallGap(direction, size) >= size && HasStepFloor(direction, size);

    // 한 칸 넘어가 놓일 자리의 앞 끝 발밑(몸 앞 끝에서 한 칸 - LedgeProbeInset 앞)에 바닥이 있는지. 발판 끝 확인을 껐거나 모터가 없으면 true다.
    private bool HasStepFloor(int direction, float size)
    {
        RaycastMotor2D motor = controller.Motor;
        if (!patrolData.turnAtLedges || motor == null)
            return true;
        return motor.HasFloorAhead(direction, Mathf.Max(0f, size - LedgeProbeInset), patrolData.ledgeCheckDepth);
    }

    // 플레이어(적이 노리는 대상)가 있는 쪽(+1 오른쪽, -1 왼쪽). 없거나 바로 위·아래면 0이다.
    private int PlayerSide()
    {
        var aim = EnemyTargeting.TargetOf(controller);
        if (aim == null)
            return 0;
        float deltaX = aim.position.x - transform.position.x;
        return Mathf.Abs(deltaX) > 0.01f ? (deltaX > 0f ? 1 : -1) : 0;
    }

    // 충돌 상자(루트 중심, 한 변 size) 앞면에서 진행 방향의 벽까지 남은 거리(칸). 벽이 없으면 매우 큰 값이다.
    private float MeasureWallGap(int direction, float size)
    {
        RaycastMotor2D motor = controller.Motor;
        if (motor == null)
            return float.MaxValue;

        float half = size * 0.5f;
        Vector2 center = transform.position;
        float halfHeight = half;
        if (bodyCollider != null)
        {
            Bounds body = bodyCollider.bounds;
            center = new Vector2(center.x, body.center.y);
            halfHeight = body.extents.y;
        }
        Vector2 rayDirection = new Vector2(direction, 0f);
        float reach = size + WallProbeInset + 0.01f;
        float gap = float.MaxValue;

        // 아래·가운데·위 세 높이에서 잰다.
        for (int i = -1; i <= 1; i++)
        {
            Vector2 origin = new Vector2(center.x + direction * (half - WallProbeInset), center.y + i * (halfHeight - WallProbeEdgeMargin));
            RaycastHit2D hit = motor.RaycastEnvironment(origin, rayDirection, reach);
            if (hit.collider != null)
                gap = Mathf.Min(gap, Mathf.Max(0f, hit.distance - WallProbeInset));
        }
        return gap;
    }

    private void HandleWallHit()
    {
        if (State == AbilityState.None || (phase != Phase.Lift && phase != Phase.Fall))
            return;

        // 이번 이동에서 진행 방향으로 민 경우만 처리한다.
        float push = controller.Velocity.x;
        if (Mathf.Abs(push) < 0.001f || (push > 0f ? 1 : -1) != stepDirection)
            return;

        // 미리 재지 못한 벽에 막혔다. 실제로 넘어간 각도에서 멈춘 뒤 떨어져 돌아오고 방향을 바꾼다.
        float offset = (transform.position.x - stepStartX) * stepDirection;
        angle = EnemyTumbleVisual.AngleFromOffset(patrolData.tumbleSize, offset, Sides);
        angularSpeed = 0f;
        phase = Phase.FallBack;
        phaseTime = 0f;
        controller.Velocity.x = 0f;
    }

    private void TurnAround()
    {
        patrolDirection = -patrolDirection;
        if (holdingPlayer)
            FacePlayer();
        else
            controller.FacingUpdate(patrolDirection);
    }

    private void ResetStepState()
    {
        awaitingFaceDirection = false;
        hasFaceDirection = false;
        feinting = false;
        holdResting = false;
        phase = Phase.Rest;
        phaseTime = 0f;
        restTime = 0f;
        angle = 0f;
        angularSpeed = 0f;
        if (tumbleVisual != null && tumbleVisual.IsStepping)
            tumbleVisual.EndStep();
    }

    private void SetWallHitSubscription(bool subscribe)
    {
        if (controller == null || wallHitSubscribed == subscribe)
            return;

        if (subscribe)
            controller.OnWallHit += HandleWallHit;
        else
            controller.OnWallHit -= HandleWallHit;

        wallHitSubscribed = subscribe;
    }
}
