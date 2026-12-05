using UnityEngine;

public class InteractAbility : PlayerAbility
{
    public override PlayerActionType ActionType => PlayerActionType.Interact;
    public override bool IsActive => isInteracting;
    public bool HasBufferedInput => bufferUntil >= Time.time;

    // Interact Settings
    private const float DefaultBufferTime = 0.2f;
    private const float AttackBufferTime = 0.45f;

    private float interactRange = 1.5f;
    private LayerMask interactLayer;
    private float bufferWindow = DefaultBufferTime;

    private bool isInteracting;
    private IInteractable currentTarget;
    private PlayerInteractDataSO interactData;
    private float bufferUntil = -999f;
    private bool bufferedDuringAttack;

    public override void Initialize(AbilityManager manager)
    {
        base.Initialize(manager);
        interactData = (PlayerInteractDataSO)data;
        interactRange = interactData.interactRange;
        interactLayer = interactData.interactLayer;
        bufferWindow = interactData != null && interactData.inputBufferTime > 0f
            ? interactData.inputBufferTime
            : DefaultBufferTime;

        controller.OnInteractInput += TryInteract;
    }

    protected override bool CanDo()
    {
        if (base.CanDo())
            return true;

        var attack = manager.AttackAbility;
        return manager.StateMachine.CurrentState == PlayerState.Attack
            && controller.IsGrounded
            && attack != null
            && (attack.CanInteractCancel || attack.AttackPhase == AbilityState.None);
    }

    public void ClearPendingInput()
    {
        bufferUntil = -999f;
        bufferedDuringAttack = false;
    }

    public override void Tick()
    {
        if (!HasBufferedInput)
            return;

        if (isInteracting || !controller.CanReceiveInput
            || (manager.HitAbility != null && manager.HitAbility.IsActive)
            || (manager.Grab != null && manager.Grab.IsActive))
        {
            ClearPendingInput();
            return;
        }

        TryConsumeBufferedInteract();
    }

    private void TryInteract()
    {
        if (isInteracting || !controller.CanReceiveInput)
            return;

        var attack = manager.AttackAbility;
        bool lockedByAttack = attack != null && attack.IsAttackActionLocked;
        bufferedDuringAttack = lockedByAttack;
        bufferUntil = Time.time + (lockedByAttack ? Mathf.Max(bufferWindow, AttackBufferTime) : bufferWindow);

        TryConsumeBufferedInteract();
    }

    private void TryConsumeBufferedInteract()
    {
        if (!HasBufferedInput)
            return;

        if (!CanDo())
        {
            var attack = manager.AttackAbility;
            // 공격 실행 구간(Windup·Execute) 중 선입력만 후딜레이 도달까지 유지하고, 그 외 상태(공중 등)는 즉시 비워 크레인 등과 충돌하지 않게 한다.
            if (!(bufferedDuringAttack && attack != null && attack.IsAttackActionLocked))
                ClearPendingInput();
            return;
        }

        // 후딜레이·대기 상태에 도달한 시점에 즉시 선입력을 소비해, 현재 상호작용 가능한 대상이 있을 때만 실행한다.
        ClearPendingInput();

        if (!FindInteractable(out currentTarget))
            return;

        var activeAttack = manager.AttackAbility;
        if (activeAttack != null && activeAttack.IsActive)
            activeAttack.CancelForInteract();

        EnterInteract();
    }

    private void EnterInteract()
    {
        isInteracting = true;

        // 대상에게 위임
        currentTarget?.Interact(controller);
    }

    private void ExitInteract()
    {
        if (!isInteracting)
            return;

        isInteracting = false;

        currentTarget?.CancelInteract(controller);
        currentTarget = null;
    }

    private bool FindInteractable(out IInteractable interactable)
    {
        interactable = null;

        var preferred = FacilityInteractArbiter.Preferred(controller);
        if (preferred != null && preferred.CanInteract(controller))
        {
            interactable = preferred;
            return true;
        }

        Vector2 pos = controller.transform.position;
        Collider2D[] hits = Physics2D.OverlapCircleAll(pos, interactRange, interactLayer);
        if (hits == null || hits.Length == 0)
            return false;

        float bestDistSq = float.MaxValue;
        for (int i = 0; i < hits.Length; i++)
        {
            var hit = hits[i];
            if (hit == null) continue;
            var candidate = hit.GetComponent<IInteractable>();
            if (candidate == null || !candidate.CanInteract(controller)) continue;
            float distSq = ((Vector2)hit.transform.position - pos).sqrMagnitude;
            if (distSq < bestDistSq)
            {
                bestDistSq = distSq;
                interactable = candidate;
            }
        }

        return interactable != null;
    }

    public override void Interrupt()
    {
        ClearPendingInput();
        ExitInteract();
    }
}