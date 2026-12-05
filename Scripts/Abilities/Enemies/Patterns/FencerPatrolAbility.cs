using UnityEngine;

// Fencer(펜서) 순찰(2026-12-03 사용자 요청 — 감지한 플레이어와 Drone·Sniper처럼 거리를 유지한다).
// - 거리 유지가 꺼져 있으면 GroundPatrolAbility 그대로 생성 자리 둘레를 걷는다(벽·발판 끝에서 돌아섬).
// - 전투 규칙(FencerEngagementRuleSO)이 거리 유지를 켜면(SetHoldPlayer — 조합을 마친 뒤) 플레이어를 바라보며 수평 거리(x축만)를
//   holdMinDistance~holdMaxDistance 안에 둔다: 멀면 다가가고 가까우면 물러난다. 지상 적이라 높이는 보지 않는다.
//   움직일 쪽 몸 앞에 벽이 있거나(모터 광선) 발판 끝이면(HasFloorAhead) 그쪽으로 움직이지 않고, 그쪽으로 미끄러지던 중이면 바로 멈춘다
//   (FencerMotion.WalkTowards) — 물러나다 떨어지지 않는다.
//   유지 시간(holdDuration)이 지나면 규칙이 거리에 맞는 조합을 고르고, 너무 가까워지면 시간과 관계없이 가까운 조합을 고른다.
//   holdMaxIdleTime이 0보다 크면(헤비 펜서 4차, 2026-12-05 사용자 요청 — 가만히 서 있는 시간 0.5초 미만) 구간 안에서 그 시간만큼
//   멈춰 있으면 구간의 반대쪽 끝으로 자리를 옮긴다(가까운 쪽에 있으면 물러나고, 먼 쪽에 있으면 다가간다). 그쪽이 벽·발판 끝에
//   막혔으면 반대로 옮긴다. 0이면(펜서·스카이 펜서) 구간 안에서 멈춰 기다린다.
// - 방향 선택을 켠 적은 패턴 사이마다 가능한 접근·후퇴 중 하나를 고르고, 유지 시간이 끝날 때까지 그 판단을 쓴다.
// - 스스로 끝나지 않는다. 실행 중 규칙에 자리를 넘긴다(GroundPatrolAbility와 같다).
// 이동은 controller.Velocity만 바꾸고, 지형 질의는 모터(RaycastMotor2D)를 쓴다.
public sealed class FencerPatrolAbility : GroundPatrolAbility, IFencerPatrol
{
    private bool holdingPlayer;
    private float holdStartTime, holdTime, idleTime;
    // 구간 안에서 자리를 옮기는 방향(플레이어 쪽 +1 다가감, -1 물러남, 0 옮기지 않음).
    private int shiftSign;
    private int holdDirection;

    public bool HoldingPlayer => holdingPlayer;
    public bool ChoosesHoldDirection => Settings != null && Settings.chooseHoldDirection;
    /// <summary>패턴 사이에 고른 이동 방향입니다(+1 접근, -1 후퇴).</summary>
    public int HoldDirection => holdDirection;
    public bool HoldElapsed => holdingPlayer && Time.time - holdStartTime >= holdTime;
    /// <summary>검증용: 이번 거리 유지 시간(초)과 거리 유지가 원한 수평 속도(칸/초, 벽·발판 끝에 막히면 0).</summary>
    public float HoldTime => holdTime;
    public float HoldDesiredSpeed { get; private set; }
    /// <summary>검증용: 구간 안 자리 옮기기 방향(+1 다가감, -1 물러남, 0 없음)과 지금까지 시작한 횟수.</summary>
    public int HoldShift => shiftSign;
    public int HoldShifts { get; private set; }

    // Awake는 GroundPatrolAbility가 맡는다(여기서 선언하면 기본 클래스의 Awake가 불리지 않는다). 거리 유지 설정은 data를 바로 읽는다.
    private FencerPatrolDataSO Settings => data as FencerPatrolDataSO;

    public void SetHoldPlayer(bool hold)
    {
        if (hold == holdingPlayer) return;
        holdingPlayer = hold;
        if (hold)
        {
            // 새 순찰은 준비에 들어갈 때 한 번만 고른다. 이미 순찰 중이라면 여기서 시작한다.
            if (IsRunning || !ChoosesHoldDirection) BeginHold();
            return;
        }
        holdDirection = 0;
        HoldDesiredSpeed = 0f;
        // 실행 중에 생성 자리 둘레 순찰로 돌아가면 걸어갈 쪽을 바라본다(플레이어를 보던 채 뒷걸음질하지 않게).
        if (IsRunning) controller.FacingUpdate(PatrolDirection);
    }

    private void BeginHold()
    {
        var settings = Settings;
        Vector2 range = settings != null ? settings.holdDuration : new Vector2(1f, 1.8f);
        holdTime = Random.Range(Mathf.Min(range.x, range.y), Mathf.Max(range.x, range.y));
        holdStartTime = Time.time;
        idleTime = 0f;
        shiftSign = 0;
        holdDirection = ChoosesHoldDirection ? ChooseDirection(settings) : 0;
    }

    private int ChooseDirection(FencerPatrolDataSO settings)
    {
        float distance = FencerMotion.PlayerDistanceX(controller);
        if (float.IsPositiveInfinity(distance)) return 0;
        int face = FencerMotion.FacePlayer(controller);
        float near = Mathf.Min(settings.holdMinDistance, settings.holdMaxDistance);
        float far = Mathf.Max(settings.holdMinDistance, settings.holdMaxDistance);
        bool canApproach = distance > near + .15f && settings.holdApproachSpeed > 0f
            && FencerMotion.CanWalk(controller, face, settings.ledgeLookAhead, settings.ledgeCheckDepth, settings.wallCheckDistance);
        bool canRetreat = distance < far - .15f && settings.holdRetreatSpeed > 0f
            && FencerMotion.CanWalk(controller, -face, settings.ledgeLookAhead, settings.ledgeCheckDepth, settings.wallCheckDistance);
        if (canApproach && canRetreat) return Random.value < settings.holdApproachChance ? 1 : -1;
        if (canApproach) return 1;
        return canRetreat ? -1 : 0;
    }

    protected override void OnWindupStart()
    {
        base.OnWindupStart();
        // 거리 유지로 시작하면(조합을 마친 뒤) 유지 시간을 새로 고르고 플레이어를 바라본다.
        if (!holdingPlayer) return;
        BeginHold();
        FencerMotion.FacePlayer(controller);
    }

    protected override void OnWindup(float t)
    {
        if (holdingPlayer) Hold();
        else base.OnWindup(t);
    }

    protected override void OnExecute(float t)
    {
        if (holdingPlayer) Hold();
        else base.OnExecute(t);
    }

    // 플레이어와 수평 거리를 유지 구간 안에 둔다. 벽·발판 끝 쪽으로는 움직이지 않는다.
    private void Hold()
    {
        var settings = Settings;
        if (settings == null) return;
        var player = GameManager.Instance != null ? GameManager.Instance.Player : null;
        float desired = 0f;
        int face = 0;
        if (player != null)
        {
            face = FencerMotion.FacePlayer(controller);
            float distance = Mathf.Abs(player.transform.position.x - transform.position.x);
            float holdMin = Mathf.Min(settings.holdMinDistance, settings.holdMaxDistance);
            float holdMax = Mathf.Max(settings.holdMinDistance, settings.holdMaxDistance);
            if (settings.chooseHoldDirection)
                desired = face * DirectedHoldSpeed(settings, distance, holdMin, holdMax);
            else if (distance > holdMax)
            {
                desired = face * settings.holdApproachSpeed;
                shiftSign = 0;
            }
            else if (distance < holdMin)
            {
                desired = -face * settings.holdRetreatSpeed;
                shiftSign = 0;
            }
            else desired = face * InsideShift(settings, distance, holdMin, holdMax);
        }
        HoldDesiredSpeed = FencerMotion.WalkTowards(controller, desired, settings.holdAcceleration,
            settings.ledgeLookAhead, settings.ledgeCheckDepth, settings.wallCheckDistance);
        // 옮기려던 쪽이 벽·발판 끝에 막혔으면 다음 프레임에 반대쪽으로 옮긴다(멈춰 선 채 남지 않게).
        if (shiftSign != 0 && Mathf.Approximately(HoldDesiredSpeed, 0f))
        {
            shiftSign = -shiftSign;
            idleTime = 0f;
        }
    }

    // 남은 거리 안에서 감속한다. Player가 가까워져도 고른 접근·후퇴를 뒤집지 않는다.
    private float DirectedHoldSpeed(FencerPatrolDataSO settings, float distance, float holdMin, float holdMax)
    {
        if (holdDirection == 0) return 0f;
        float remaining = holdDirection > 0 ? distance - holdMin : holdMax - distance;
        float speed = holdDirection > 0 ? settings.holdApproachSpeed : settings.holdRetreatSpeed;
        float brakeSpeed = Mathf.Sqrt(2f * settings.holdAcceleration * Mathf.Max(0f, remaining - .06f));
        return holdDirection * Mathf.Min(speed, brakeSpeed);
    }

    // 구간 안에서 원하는 속도(플레이어 쪽 +). 자리 옮기기가 꺼져 있으면 0(멈춰 기다림).
    // 켜져 있으면 멈춘 시간이 holdMaxIdleTime에 닿을 때 구간 반대쪽 끝(구간 폭의 15% 안쪽)으로 옮기기 시작한다.
    private float InsideShift(FencerPatrolDataSO settings, float distance, float holdMin, float holdMax)
    {
        if (settings.holdMaxIdleTime <= 0f)
        {
            shiftSign = 0;
            return 0f;
        }
        float margin = (holdMax - holdMin) * .15f;
        if (shiftSign > 0 && distance <= holdMin + margin || shiftSign < 0 && distance >= holdMax - margin) shiftSign = 0;
        if (shiftSign == 0)
        {
            idleTime += Time.deltaTime;
            if (idleTime < settings.holdMaxIdleTime) return 0f;
            shiftSign = distance < (holdMin + holdMax) * .5f ? -1 : 1;
            HoldShifts++;
        }
        idleTime = 0f;
        float speed = settings.holdShiftSpeed > 0f ? settings.holdShiftSpeed : shiftSign > 0 ? settings.holdApproachSpeed : settings.holdRetreatSpeed;
        return shiftSign * speed;
    }

    // 거리 유지 중에는 벽에 닿아도 순찰 방향을 뒤집지 않는다(플레이어를 계속 바라보고, 그쪽 이동만 멈춘다).
    protected override void HandleWallHit()
    {
        if (!holdingPlayer)
        {
            base.HandleWallHit();
            return;
        }
        if (State != AbilityState.None) controller.Velocity.x = 0f;
    }

    protected override void OnStop()
    {
        base.OnStop();
        HoldDesiredSpeed = 0f;
        // 정지(등장·사망·Freeze)면 거리 유지를 풀어, 다시 움직일 때 규칙이 처음부터 판단하게 한다.
        if (brain != null && brain.IsPaused)
        {
            holdingPlayer = false;
            holdDirection = 0;
        }
    }

    // Pool 반환·비활성화: 다음 등장은 생성 자리 둘레 순찰부터다.
    private void OnDisable()
    {
        holdingPlayer = false;
        holdDirection = 0;
        HoldDesiredSpeed = 0f;
        shiftSign = 0;
        idleTime = 0f;
    }
}
