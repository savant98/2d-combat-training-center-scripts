using System.ComponentModel;
using UnityEngine;
public class ReadOnlyAttribute : PropertyAttribute { }
// PlayerController가 이번 프레임의 입력을 등록한 다음 Ability를 갱신한다.
[DefaultExecutionOrder(1)]
public class AbilityManager : MonoBehaviour
{
    public PlayerStateMachine StateMachine { get; private set; }
    public PlayerGrabController Grab { get; private set; }
    private PlayerAbility[] abilities;
    [SerializeField, ReadOnly]
    private PlayerState debugState;

    public PlayerWeaponAbility AttackAbility => attackAbility;
    public JumpAbility JumpAbility => jumpAbility;
    public MoveAbility MoveAbility => moveAbility;
    public HitAbility HitAbility => hitAbility;
    public DashAbility DashAbility => dashAbility;
    public InteractAbility InteractAbility => interactAbility;

    private PlayerWeaponAbility attackAbility;
    private JumpAbility jumpAbility;
    private MoveAbility moveAbility;
    private HitAbility hitAbility;
    private DashAbility dashAbility;
    private InteractAbility interactAbility;
    private PlayerController controller;

    private void Awake()
    {
        StateMachine = new PlayerStateMachine();
        abilities = GetComponents<PlayerAbility>();
        controller = GetComponent<PlayerController>();
        attackAbility = GetComponent<PlayerWeaponAbility>();
        jumpAbility = GetComponent<JumpAbility>();
        moveAbility = GetComponent<MoveAbility>();
        hitAbility = GetComponent<HitAbility>();
        dashAbility = GetComponent<DashAbility>();
        interactAbility = GetComponent<InteractAbility>();
        Grab = GetComponent<PlayerGrabController>();
        if (Grab == null) Grab = gameObject.AddComponent<PlayerGrabController>();
    }
    public void InterruptAllAbilities() => InterruptAbilitiesExcept(null);

    internal void InterruptAbilitiesExcept(PlayerAbility retainedAbility)
    {
        if (Grab != null) Grab.Abort();
        foreach (var ability in abilities)
        {
            if (ability != retainedAbility) ability.Interrupt();
        }
    }
    private void Start()
    {
        foreach (var ability in abilities)
        {
            ability.Initialize(this);
        }   
    }
    private void Update()
    {
        if (Grab != null && Grab.IsActive)
        {
            StateMachine.SetState(PlayerState.Grabbed); debugState = PlayerState.Grabbed; return;
        }
        // Ability 로직 실행
        foreach (var ability in abilities)
        {
            ability.Tick();

            if (ability is PlayerWeaponAbility)
            {
                StateMachine.SetAttackPhase(attackAbility.AttackPhase);
            }
        }

        // 최종 상태 결정
        UpdateState();
        moveAbility?.UpdateAnimation();

        // 디버그 상태 표시
        debugState = StateMachine.CurrentState;
    }
    private void UpdateState()
    {
        if (Grab != null && Grab.IsActive) { StateMachine.SetState(PlayerState.Grabbed); return; }
        // 최우선: Interact
        if (interactAbility != null && interactAbility.IsActive)
        {
            StateMachine.SetState(PlayerState.Interact);
            return;
        }

        // 최우선: Hit
        if (hitAbility != null && hitAbility.IsActive)
        {
            StateMachine.SetState(PlayerState.Hit);
            return;
        }

        // 1순위: 대쉬
        if (dashAbility != null && dashAbility.IsActive)
        {
            StateMachine.SetState(PlayerState.Dash);
            return;
        }

        // 2순위: 공격
        if (attackAbility != null && attackAbility.IsActive)
        {
            StateMachine.SetState(PlayerState.Attack);
            return;
        }

        // 3순위: 점프/공중 (점프 어빌리티 활성 or 공중)
        if (jumpAbility != null && jumpAbility.IsActive)
        {
            StateMachine.SetState(PlayerState.Jump);
            return;
        }

        // 4순위: 이동
        if (Mathf.Abs(controller.Velocity.x) > 0.01f && controller.IsGrounded)
        {
            StateMachine.SetState(PlayerState.Move);
            return;
        }

        // 기본
        StateMachine.SetState(PlayerState.Idle);
    }
}
