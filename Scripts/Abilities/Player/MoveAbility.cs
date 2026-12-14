using UnityEngine;

public class MoveAbility : PlayerAbility
{
    private static readonly int MovementHash = Animator.StringToHash("Movement");
    // 방 이동 연출이 화면 속 Player를 걷는 모습으로 보여 주는 동안 이동 Animation만 켠다(2026-12-12 폐광 3차 B1 — 옆모습 갱도 통과).
    // 상태·속도·판정은 바꾸지 않는다. 요청은 실제 시간으로 짧게 스스로 끝나 연출이 끊겨도 남지 않는다.
    private static float passageRunPoseUntil = -1f;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetPassageRunPose() => passageRunPoseUntil = -1f;
    /// <summary>seconds(실제 초) 동안 이동 Animation을 재생한다. 연출이 화면 속 Player를 보여 주는 동안 프레임마다 부른다.</summary>
    public static void RequestPassageRunPose(float seconds = .12f)
        => passageRunPoseUntil = Mathf.Max(passageRunPoseUntil, Time.unscaledTime + seconds);
    /// <summary>방 이동 연출의 이동 Animation 요청이 살아 있는지.</summary>
    public static bool PassageRunPoseRequested => Time.unscaledTime < passageRunPoseUntil;

    public override PlayerActionType ActionType => PlayerActionType.Move;

    // Move Option
    private float moveSpeed = 10f;

    private PlayerMoveDataSO moveData;
    private PlayerGroundTrail groundTrail;
    public float MoveSpeed => moveSpeed;
    protected override void Awake()
    {
        base.Awake();
        moveData = (PlayerMoveDataSO)data;
        moveSpeed = moveData.moveSpeed;
    }
    public override void Initialize(AbilityManager manager)
    {
        base.Initialize(manager);
        controller.OnMoveInput += Move;

        if (moveData.groundTrail != null)
        {
            groundTrail = Instantiate(moveData.groundTrail, controller.transform);
            groundTrail.Initialize(manager.StateMachine);
        }
    }
    internal void UpdateAnimation()
    {
        // 해머 차징 자세가 표시되는 동안에는 본체 거치 자세(PlayerGearVisual)를 우선하고, 그 외 이동은 정상 재생한다.
        bool hammerChargePose = manager.AttackAbility != null
            && manager.AttackAbility.IsGearChargePresented
            && manager.AttackAbility.IsHammerEquipped;
        // 공중·공격·대시가 아닌, 바닥을 실제로 달리는 상태에서만 이동 Animation을 재생한다(방 이동 연출이 걷는 모습을 요청한 동안은 예외 — 외형만).
        bool moving = (!hammerChargePose && manager.StateMachine.CurrentState == PlayerState.Move) || PassageRunPoseRequested;
        controller.animator.SetFloat(MovementHash, moving ? 1f : 0f);
    }
    private void Move(float x)
    {
        if (manager.DashAbility.IsActive) return;

        // 공격 키트(전진 콤보·급강하 등)가 직접 이동 속도를 제어하는 동안에는 가로 속도를 덮어쓰지 않는다.
        if (manager.StateMachine.CurrentState == PlayerState.Attack
            && manager.AttackAbility != null && manager.AttackAbility.ControlsAttackMovement)
            return;

        // 기관총 연사 중에는 공격 상태여도 평소 속도로 움직인다(2026-11-21 사용자 지시: 이동 속도 감소·방향 전환 제한 완전 해제).
        bool firingMachineGun = manager.StateMachine.CurrentState == PlayerState.Attack
            && manager.AttackAbility.IsMachineGunAttacking;
        if (!CanDo() && !firingMachineGun)
        {
            controller.Velocity.x = 0;
            return;
        }

        // 기어 차징 중에는 좌·우 이동과 중력을 유지하며 단계별로 이동속도가 추가 감소해 4단계에서 0이 된다.
        float gearSpeedMultiplier = manager.AttackAbility != null && manager.AttackAbility.IsGearCharging
            ? manager.AttackAbility.GearChargeMoveSpeedMultiplier
            : 1f;

        controller.Velocity.x = x * moveSpeed * gearSpeedMultiplier;
    }
}
