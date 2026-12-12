using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// WeaponAttackKitSO의 표준 런타임 실행기.
/// - 지상 N연타 콤보(방향키 전진·중립·제동, 다단 회전 판정, 자력 연결선, 2.5D 깊이 정렬)
/// - 공중 전용 콤보(공중 전진, 체공 팝/감속 중력, 체공당 1회 제한)
/// - 공중 ↓+공격 급강하 내려찍기(전방 선타 Windup → 전방 확장 직하강 Fall → RaycastMotor2D 접지 Impact → Recover)
/// - 단계 돌진(AttackDashSpec): Execute 동안 일정 속도로 앞으로 지나가고, 지나온 길 전체를 판정(PathMeleeHitbox)으로 덮는다
/// 모든 캐릭터 이동은 controller.Velocity → CharacterController2D.FixedUpdate → RaycastMotor2D.Move 경로만 사용한다.
/// </summary>
public sealed class WeaponComboAttackRunner : IWeaponAttackRunner
{
    private enum PlungeStage { None, Windup, Fall, Impact, Recover }

    private readonly IWeaponAttackHost host;
    private readonly WeaponBaseSO weapon;
    private readonly WeaponAttackKitSO kit;
    private readonly IWeaponComboVisualRig rig;

    private bool isActive;
    private AbilityState phase = AbilityState.None;
    private WeaponCommandKind activeKind = WeaponCommandKind.None;
    private PlungeStage plungeStage = PlungeStage.None;
    private int currentStepIndex = -1;
    private float phaseTimer;
    private float phaseElapsed;
    private bool comboQueued;
    private bool comboQueuedByHold;
    private float lastGroundAttackEndTime = -999f;
    private int lastGroundStepIndex = -1;
    private bool landedDuringAttack;
    private bool landedDuringPlungeFall;

    // 단계별 판정·타이밍 피드백 진행 상태
    private readonly List<HitWindowState> activeHitStates = new(4);
    private readonly List<TimedFeedbackState> activeFeedbackStates = new(8);
    private bool plungeWindupSwingFired;
    private bool plungeImpactVfxFired;
    private float plungeTrailTimer;

    // 단계 돌진(AttackDashSpec) 진행 상태. 속도 제어는 기어 1번 기술(SwordDashWeaponSO)의 돌진과 같은 방식이다.
    private const float DashArrived = 0.0005f;      // 남은 거리가 이보다 작으면 다 온 것으로 본다(칸)
    private const float DashStuckMove = 0.001f;     // 한 물리 틱에 이보다 적게 움직이면 막힌 것으로 센다(칸)
    private const int DashStuckTicks = 3;           // 연속으로 이만큼 막히면 돌진을 끝낸다
    private bool dashBegun;
    private bool dashRunning;
    private int dashFacing = 1;
    private float dashDistance;
    private float dashSpeed;
    private Vector2 dashStart;
    private bool dashOwnsIgnoreForces;
    private bool dashPrevIgnoreForces;
    private Coroutine dashRoutine;
    private PathMeleeHitbox dashPathHitbox;

    private sealed class HitWindowState
    {
        public AttackHitWindow spec;
        public bool opened;
        public bool closed;
        public float nextPulseTime;
    }

    private sealed class TimedFeedbackState
    {
        public AttackTimedFeedback spec;
        public int firedCount;
    }

    public bool IsActive => isActive;
    public AbilityState Phase => phase;
    public WeaponCommandKind ActiveKind => activeKind;
    public int ActiveStepIndex => currentStepIndex;
    public bool ControlsMovement => isActive;
    public bool IsPlungeFalling => isActive && activeKind == WeaponCommandKind.AirPlunge && plungeStage == PlungeStage.Fall;
    /// <summary>단계 돌진이 진행 중인지(검증·연출용).</summary>
    public bool IsDashing => isActive && dashRunning;
    /// <summary>이번 단계에서 돌진을 시작했는지와 시작 위치(검증·연출용).</summary>
    public bool DashBegun => isActive && dashBegun;
    public Vector2 DashStartPosition => dashStart;

    public WeaponComboAttackRunner(IWeaponAttackHost host, WeaponBaseSO weapon, WeaponAttackKitSO kit)
    {
        this.host = host;
        this.weapon = weapon;
        this.kit = kit;
        rig = host.ResolveVisualRig(kit.rigIdentifier);
    }

    public bool TryStartOrChain(in WeaponCommandContext ctx, WeaponCommandKind resolvedCommand)
    {
        if (resolvedCommand == WeaponCommandKind.None || resolvedCommand == WeaponCommandKind.Blocked)
            return false;

        // 공중 급강하 발동 또는 공중 콤보 도중 급강하 캔슬
        if (resolvedCommand == WeaponCommandKind.AirPlunge && kit.HasAirPlunge)
        {
            StartAirPlunge(ctx.MoveInput.x);
            return true;
        }

        // 비활성 상태에서 새 지상/공중 콤보 시작
        if (!isActive)
        {
            if (resolvedCommand == WeaponCommandKind.AirCombo && kit.HasAirSteps)
            {
                StartComboStep(WeaponCommandKind.AirCombo, 0, ctx.MoveInput.x);
                return true;
            }
            if (resolvedCommand == WeaponCommandKind.GroundCombo && kit.HasGroundSteps)
            {
                int startIndex = 0;
                if (Time.time <= lastGroundAttackEndTime + kit.comboResetTime && lastGroundStepIndex >= 0)
                    startIndex = (lastGroundStepIndex + 1) % kit.groundSteps.Length;
                StartComboStep(WeaponCommandKind.GroundCombo, startIndex, ctx.MoveInput.x);
                return true;
            }
            return false;
        }

        // 활성 중 다음 타격 큐 예약
        if (activeKind == resolvedCommand && (activeKind == WeaponCommandKind.GroundCombo || activeKind == WeaponCommandKind.AirCombo))
        {
            WeaponAttackStepSpec step = GetCurrentStep();
            if (step == null) return false;
            bool inWindow = phase == AbilityState.Recover || (phase == AbilityState.Execute && phaseTimer <= step.comboQueueWindow);
            if (!inWindow || comboQueued) return false;

            WeaponAttackStepSpec[] list = GetStepList(activeKind);
            if (currentStepIndex + 1 >= list.Length) return false;

            comboQueued = true;
            comboQueuedByHold = !ctx.IsFreshPress;
            return true;
        }

        return false;
    }

    public bool TryQueueHoldRepeat(in WeaponCommandContext ctx)
    {
        if (!isActive) return false;
        // 공중에서는 공격 키를 누르고 있어도 1회 콤보 이후 무한 반복하지 않으며, 지상·진행 중 콤보의 다음 타만 이어준다.
        if (activeKind != WeaponCommandKind.GroundCombo && activeKind != WeaponCommandKind.AirCombo)
            return false;
        if (comboQueued) return true;

        WeaponAttackStepSpec step = GetCurrentStep();
        if (step == null) return false;
        bool inWindow = phase == AbilityState.Recover || (phase == AbilityState.Execute && phaseTimer <= step.comboQueueWindow);
        if (!inWindow) return false;

        WeaponAttackStepSpec[] list = GetStepList(activeKind);
        if (currentStepIndex + 1 >= list.Length) return false;

        comboQueued = true;
        comboQueuedByHold = true;
        return true;
    }

    public void CancelHoldQueueIfReleased()
    {
        if (comboQueuedByHold)
        {
            comboQueued = false;
            comboQueuedByHold = false;
        }
    }

    public void OnLanded()
    {
        if (!isActive) return;
        landedDuringAttack = true;
        if (activeKind == WeaponCommandKind.AirPlunge && plungeStage == PlungeStage.Fall)
            landedDuringPlungeFall = true;
    }

    public void Tick(float dt)
    {
        if (!isActive) return;

        if (activeKind == WeaponCommandKind.AirPlunge)
            TickAirPlunge(dt);
        else
            TickComboStep(dt);
    }

    public void Interrupt()
    {
        if (!isActive && rig == null) return;
        EndDash(stopRoutine: true);
        ClearDashPath();
        CleanupPresentation(restoreGravity: true, zeroVelocity: true);
        isActive = false;
        phase = AbilityState.None;
        activeKind = WeaponCommandKind.None;
        plungeStage = PlungeStage.None;
        currentStepIndex = -1;
        comboQueued = false;
        comboQueuedByHold = false;
        activeHitStates.Clear();
        activeFeedbackStates.Clear();
    }

    // ==================== 지상 / 공중 콤보 ====================
    private void StartComboStep(WeaponCommandKind kind, int stepIndex, float inputX)
    {
        WeaponAttackStepSpec[] list = GetStepList(kind);
        if (list == null || stepIndex < 0 || stepIndex >= list.Length) return;
        WeaponAttackStepSpec step = list[stepIndex];
        if (step == null || step.animationSet == null) return;

        PlayerController controller = host.Controller;
        EndDash(stopRoutine: true);
        ClearDashPath();
        dashBegun = false;
        UpdateFacingFromInput(controller, inputX);

        rig?.DisableAllHitboxes();
        rig?.PrepareForAnimatorRebind();

        isActive = true;
        activeKind = kind;
        plungeStage = PlungeStage.None;
        currentStepIndex = stepIndex;
        comboQueued = false;
        comboQueuedByHold = false;
        landedDuringAttack = false;

        if (kind == WeaponCommandKind.AirCombo)
        {
            host.NotifyAirComboConsumed();
            controller.GravityOn = false;
            controller.Velocity.y = Mathf.Max(controller.Velocity.y * 0.25f, step.airPopY);
            controller.Velocity.x = 0f;
        }
        else
        {
            controller.GravityOn = step.keepGroundGravity;
            controller.Velocity.x = 0f;
            if (!step.keepGroundGravity) controller.Velocity.y = 0f;
        }

        host.NotifyStepStarted(weapon, kind, stepIndex);
        PrepareStepTrackers(step);

        controller.ApplyWeaponAnimation(step.animationSet, weapon.weaponAnim);
        rig?.SetAttackRigVisible(true);
        EnterComboPhase(AbilityState.Windup, step.windupTime, step.windupFeedback, 1, "WeaponWindup");
    }

    private void TickComboStep(float dt)
    {
        WeaponAttackStepSpec step = GetCurrentStep();
        if (step == null)
        {
            FinishAttack(true);
            return;
        }

        PlayerController controller = host.Controller;
        phaseElapsed += dt;
        phaseTimer -= dt;

        // 1) 방향키 입력에 따른 수평 전진(RaycastMotor2D 경로). 돌진 단계의 Execute는 돌진이 속도를 맡는다.
        if (step.dash.Enabled && phase == AbilityState.Execute)
        {
            if (!dashBegun && phaseElapsed >= step.dash.startTime)
                BeginDash(step, controller);
            if (dashRunning) ApplyDashVelocity(controller);
            else controller.Velocity.x = 0f;
        }
        else
        {
            float relTime = phase == AbilityState.Windup
                ? -(step.windupTime - phaseElapsed)
                : phase == AbilityState.Execute
                    ? phaseElapsed
                    : step.executeTime + phaseElapsed;
            controller.Velocity.x = step.advance.EvaluateHorizontalSpeed(relTime, controller.Facing, host.HorizontalMoveInput);
        }
        // 지나온 길 판정은 판정 창을 열기 전에 현재 위치까지 늘려 둔다(넉백 기준점 = 돌진 시작점).
        if (dashBegun) UpdateDashPath(step, controller);

        // 2) 공중 콤보 체공 감속 중력
        if (activeKind == WeaponCommandKind.AirCombo)
        {
            float g = (phase == AbilityState.Windup || phase == AbilityState.Execute)
                ? (step.airHangGravity < 0f ? step.airHangGravity : -7f)
                : (step.airRecoverGravity < 0f ? step.airRecoverGravity : -38f);
            controller.GravityOn = false;
            if (!controller.IsGrounded)
                controller.Velocity.y = Mathf.Max(-controller.MaxFallSpeed, controller.Velocity.y + g * dt);
        }

        // 3) 판정 창 · 타이밍 피드백 · 3D 깊이 정렬 · 3타 자력 연결선
        TickHitWindows(phase, phaseElapsed);
        TickTimedFeedbacks(phase, phaseElapsed);
        rig?.UpdateDepthSorting(step.useDepthSortBehindBody);
        rig?.UpdateRecallTether(step.useRecallTether && phase == AbilityState.Execute, phaseElapsed);

        // 공중 Recover 중 착지하면 즉시 깔끔하게 지상 대기 복귀
        if (activeKind == WeaponCommandKind.AirCombo && phase == AbilityState.Recover && (controller.IsGrounded || landedDuringAttack))
        {
            FinishAttack(true);
            return;
        }

        if (phaseTimer > 0f) return;

        WeaponAttackStepSpec[] list = GetStepList(activeKind);
        switch (phase)
        {
            case AbilityState.Windup:
                EnterComboPhase(AbilityState.Execute, step.executeTime, step.executeFeedback, 2, "WeaponExecute");
                if (step.explosion.Enabled && rig is IWeaponExplosionVisualRig explRig)
                    explRig.StartExplosion(controller.transform.position, controller.Facing, step.explosion.offset, step.explosion.duration);
                if (step.dash.Enabled && step.dash.startTime <= 0f)
                {
                    BeginDash(step, controller);
                    UpdateDashPath(step, controller);
                    TickHitWindows(AbilityState.Execute, 0f);
                    TickTimedFeedbacks(AbilityState.Execute, 0f);
                }
                break;

            case AbilityState.Execute:
                CloseHitWindowsForPhase(AbilityState.Execute);
                EndDash(stopRoutine: true);   // Execute 시간 안에 못 다 갔으면(막힘·느린 프레임) 그 자리에서 멈춘다
                if (comboQueued && step.chainWithoutRecover && currentStepIndex + 1 < list.Length
                    && !(activeKind == WeaponCommandKind.AirCombo && (controller.IsGrounded || landedDuringAttack)))
                {
                    StartComboStep(activeKind, currentStepIndex + 1, host.HorizontalMoveInput);
                    return;
                }
                EnterComboPhase(AbilityState.Recover, step.recoverTime, step.recoverFeedback, 3, "WeaponRecover");
                break;

            case AbilityState.Recover:
                if (comboQueued && currentStepIndex + 1 < list.Length
                    && !(activeKind == WeaponCommandKind.AirCombo && (controller.IsGrounded || landedDuringAttack)))
                {
                    StartComboStep(activeKind, currentStepIndex + 1, host.HorizontalMoveInput);
                    return;
                }
                if (activeKind == WeaponCommandKind.GroundCombo)
                {
                    lastGroundStepIndex = currentStepIndex;
                    lastGroundAttackEndTime = Time.time;
                }
                FinishAttack(step.recoverEndsAtIdle);
                break;
        }
    }

    private void EnterComboPhase(AbilityState nextPhase, float duration, FeedbackDataSO feedback, int animPhase, string stateName)
    {
        phase = nextPhase;
        phaseTimer = Mathf.Max(0.001f, duration);
        phaseElapsed = 0f;

        PlayerController controller = host.Controller;
        controller.animator.SetInteger(weapon.weaponAnim, animPhase);
        if (controller.animator.isActiveAndEnabled)
        {
            controller.animator.Play(stateName, 0, 0f);
            controller.animator.Update(0f);
        }

        if (feedback != null && host.FeedbackPlayer != null)
        {
            Vector3 offset = feedback.offset;
            if (controller.Facing < 0) offset.x *= -1f;
            host.FeedbackPlayer.PlayExact(feedback, controller.transform.position + offset, FeedbackRotation(controller), controller);
        }
    }

    // ==================== 공중 ↓+공격 급강하 내려찍기 ====================
    private void StartAirPlunge(float inputX)
    {
        WeaponPlungeSpec p = kit.airPlunge;
        PlayerController controller = host.Controller;
        UpdateFacingFromInput(controller, inputX);

        rig?.DisableAllHitboxes();
        rig?.PrepareForAnimatorRebind();

        isActive = true;
        activeKind = WeaponCommandKind.AirPlunge;
        plungeStage = PlungeStage.Windup;
        phase = AbilityState.Windup;
        currentStepIndex = 0;
        phaseTimer = Mathf.Max(0.01f, p.windupTime);
        phaseElapsed = 0f;
        comboQueued = false;
        comboQueuedByHold = false;
        landedDuringAttack = false;
        landedDuringPlungeFall = false;
        plungeWindupSwingFired = false;
        plungeImpactVfxFired = false;
        plungeTrailTimer = 0f;

        host.NotifyAirComboConsumed();
        host.NotifyStepStarted(weapon, WeaponCommandKind.AirPlunge, 0);

        // 1단계 Windup: 공중 정지 + 등 뒤 응축 → 전방 상단 선타
        controller.GravityOn = false;
        controller.Velocity = Vector2.zero;

        activeHitStates.Clear();
        activeFeedbackStates.Clear();
        AddHitStateIfValid(p.windupHit);

        controller.ApplyWeaponAnimation(p.diveAnimationSet, weapon.weaponAnim);
        rig?.SetAttackRigVisible(true);
        controller.animator.SetInteger(weapon.weaponAnim, 1);
        if (controller.animator.isActiveAndEnabled)
        {
            controller.animator.Play("WeaponWindup", 0, 0f);
            controller.animator.Update(0f);
        }
        if (p.windupStartFeedback != null && host.FeedbackPlayer != null)
            host.FeedbackPlayer.Play(p.windupStartFeedback, controller.transform, controller);
    }

    private void TickAirPlunge(float dt)
    {
        WeaponPlungeSpec p = kit.airPlunge;
        PlayerController controller = host.Controller;
        phaseElapsed += dt;
        rig?.UpdateDepthSorting(false);
        rig?.UpdateRecallTether(false, 0f);

        switch (plungeStage)
        {
            case PlungeStage.Windup:
                controller.GravityOn = false;
                controller.Velocity = Vector2.zero;
                TickHitWindows(AbilityState.Windup, phaseElapsed);

                if (!plungeWindupSwingFired && phaseElapsed >= p.windupSwingTime)
                {
                    plungeWindupSwingFired = true;
                    PlayAnchoredFeedback(p.windupSwingFeedback, AttackVfxAnchor.Actor, p.windupSwingOffset);
                }

                phaseTimer -= dt;
                if (phaseTimer <= 0f)
                {
                    CloseHitWindowsForPhase(AbilityState.Windup);
                    EnterPlungeFall(p);
                }
                break;

            case PlungeStage.Fall:
                controller.GravityOn = false;
                float dirSign = host.HorizontalMoveInput * controller.Facing;
                float steerX = dirSign > 0.1f
                    ? controller.Facing * p.steerForward
                    : dirSign < -0.1f
                        ? 0f
                        : controller.Facing * p.steerNeutral;
                controller.Velocity = new Vector2(steerX, p.fallSpeed);
                TickHitWindows(AbilityState.Execute, phaseElapsed);

                plungeTrailTimer += dt;
                if (plungeTrailTimer >= Mathf.Max(0.015f, p.trailInterval))
                {
                    plungeTrailTimer -= Mathf.Max(0.015f, p.trailInterval);
                    PlayAnchoredFeedback(p.fallTrailFeedback, AttackVfxAnchor.Actor, p.fallTrailOffset);
                }

                if (controller.IsGrounded || landedDuringPlungeFall || phaseElapsed >= p.maxFallDuration)
                {
                    CloseHitWindowsForPhase(AbilityState.Execute);
                    EnterPlungeImpact(p);
                }
                break;

            case PlungeStage.Impact:
                controller.GravityOn = true;
                controller.Velocity.x = 0f;
                TickHitWindows(AbilityState.Execute, phaseElapsed);

                if (!plungeImpactVfxFired && phaseElapsed >= p.impactFeedbackTime)
                {
                    plungeImpactVfxFired = true;
                    PlayAnchoredFeedback(p.impactFeedback, AttackVfxAnchor.Feet, p.impactOffset);
                }

                phaseTimer -= dt;
                if (phaseTimer <= 0f)
                {
                    CloseHitWindowsForPhase(AbilityState.Execute);
                    EnterPlungeRecover(p);
                }
                break;

            case PlungeStage.Recover:
                controller.GravityOn = true;
                controller.Velocity.x = 0f;
                phaseTimer -= dt;
                if (phaseTimer <= 0f)
                {
                    lastGroundStepIndex = -1;
                    FinishAttack(true);
                }
                break;
        }
    }

    private void EnterPlungeFall(WeaponPlungeSpec p)
    {
        PlayerController controller = host.Controller;
        plungeStage = PlungeStage.Fall;
        phase = AbilityState.Execute;
        phaseElapsed = 0f;
        phaseTimer = p.maxFallDuration;
        plungeTrailTimer = 0f;
        landedDuringPlungeFall = false;

        activeHitStates.Clear();
        AddHitStateIfValid(p.fallHit);

        controller.animator.SetInteger(weapon.weaponAnim, 2);
        if (controller.animator.isActiveAndEnabled)
        {
            controller.animator.Play("WeaponExecute", 0, 0f);
            controller.animator.Update(0f);
        }

        PlayAnchoredFeedback(p.fallTrailFeedback, AttackVfxAnchor.Actor, p.fallTrailOffset);
    }

    private void EnterPlungeImpact(WeaponPlungeSpec p)
    {
        PlayerController controller = host.Controller;
        plungeStage = PlungeStage.Impact;
        phase = AbilityState.Execute;
        phaseElapsed = 0f;
        phaseTimer = Mathf.Max(0.01f, p.impactTime);
        plungeImpactVfxFired = false;

        controller.GravityOn = true;
        controller.Velocity = Vector2.zero;

        activeHitStates.Clear();
        AddHitStateIfValid(p.impactHit);

        rig?.PrepareForAnimatorRebind();
        controller.ApplyWeaponAnimation(p.impactAnimationSet, weapon.weaponAnim);
        rig?.SetAttackRigVisible(true);
        controller.animator.SetInteger(weapon.weaponAnim, 2);
        if (controller.animator.isActiveAndEnabled)
        {
            controller.animator.Play("WeaponExecute", 0, 0f);
            controller.animator.Update(0f);
        }
    }

    private void EnterPlungeRecover(WeaponPlungeSpec p)
    {
        PlayerController controller = host.Controller;
        plungeStage = PlungeStage.Recover;
        phase = AbilityState.Recover;
        phaseElapsed = 0f;
        phaseTimer = Mathf.Max(0.01f, p.recoverTime);

        controller.GravityOn = true;
        controller.Velocity.x = 0f;

        controller.animator.SetInteger(weapon.weaponAnim, 3);
        if (controller.animator.isActiveAndEnabled)
        {
            controller.animator.Play("WeaponRecover", 0, 0f);
            controller.animator.Update(0f);
        }
    }

    // ==================== 단계 돌진(지나가며 베기) ====================
    private void BeginDash(WeaponAttackStepSpec step, PlayerController controller)
    {
        dashBegun = true;
        AttackDashSpec d = step.dash;
        dashFacing = controller.Facing >= 0 ? 1 : -1;
        dashStart = controller.transform.position;
        // 앞 방향키를 누르면 전체 거리, 중립·뒤 방향키면 짧은 거리(해머 전진의 앞·중립 구분과 같다)
        float dirSign = host.HorizontalMoveInput * dashFacing;
        dashDistance = dirSign > 0.1f ? d.distanceForward : Mathf.Max(0f, d.distanceNeutral);
        dashSpeed = d.speed;
        if (dashDistance <= DashArrived) return;

        dashRunning = true;
        dashOwnsIgnoreForces = d.ignoreExternalForces;
        dashPrevIgnoreForces = controller.IgnoreExternalForces;
        if (dashOwnsIgnoreForces) controller.IgnoreExternalForces = true;
        controller.GravityOn = false;
        controller.Velocity = Vector2.zero;
        ApplyDashVelocity(controller);

        // 한 프레임에 물리 틱이 여러 번 돌아도 거리를 넘지 않도록 틱마다 남은 거리에 맞춰 속도를 다시 준다.
        MonoBehaviour coroutineHost = host.CoroutineHost;
        if (dashRunning && coroutineHost != null && coroutineHost.isActiveAndEnabled)
            dashRoutine = coroutineHost.StartCoroutine(DashFixedSteps(controller));
    }

    // 다음 물리 틱의 속도를 정한다. 마지막 틱은 남은 거리만큼만 가도록 줄인다.
    private void ApplyDashVelocity(PlayerController controller)
    {
        if (!dashRunning || controller == null) return;
        float travelled = (controller.transform.position.x - dashStart.x) * dashFacing;
        float remaining = dashDistance - travelled;
        if (remaining <= DashArrived)
        {
            EndDash(stopRoutine: true);
            return;
        }
        float fixedDt = Mathf.Max(Time.fixedDeltaTime, 1e-4f);
        controller.Velocity = new Vector2(dashFacing * Mathf.Min(dashSpeed, remaining / fixedDt), 0f);
    }

    private IEnumerator DashFixedSteps(PlayerController controller)
    {
        var wait = new WaitForFixedUpdate();
        float lastX = controller.transform.position.x;
        int stuck = 0;
        while (dashRunning)
        {
            yield return wait;
            if (!dashRunning) yield break;
            WeaponAttackStepSpec step = GetCurrentStep();
            if (step != null && dashBegun) UpdateDashPath(step, controller);
            float x = controller.transform.position.x;
            stuck = Mathf.Abs(x - lastX) < DashStuckMove ? stuck + 1 : 0;
            lastX = x;
            if (stuck >= DashStuckTicks)
            {
                // 벽에 막혔다. 지나온 데까지만 길로 삼는다.
                dashRoutine = null;
                EndDash(stopRoutine: false);
                yield break;
            }
            ApplyDashVelocity(controller);
        }
    }

    // 돌진을 끝내고 돌진이 바꾼 이동 상태를 되돌린다(도착·막힘·Execute 종료·공격 끊김).
    private void EndDash(bool stopRoutine)
    {
        if (!dashRunning) return;
        dashRunning = false;
        if (stopRoutine && dashRoutine != null)
        {
            MonoBehaviour coroutineHost = host.CoroutineHost;
            if (coroutineHost != null) coroutineHost.StopCoroutine(dashRoutine);
        }
        dashRoutine = null;

        PlayerController controller = host.Controller;
        if (controller == null) return;
        controller.Velocity = Vector2.zero;
        if (dashOwnsIgnoreForces) controller.IgnoreExternalForces = dashPrevIgnoreForces;
        dashOwnsIgnoreForces = false;
        WeaponAttackStepSpec step = GetCurrentStep();
        if (isActive && dashBegun && phase == AbilityState.Execute && step != null)
            UpdateDashPath(step, controller);
        controller.GravityOn = activeKind != WeaponCommandKind.AirCombo && (step == null || step.keepGroundGravity);
    }

    private void UpdateDashPath(WeaponAttackStepSpec step, PlayerController controller)
    {
        if (rig == null || !step.dash.Enabled || step.dash.pathHitboxIndex < 0) return;
        if (rig.GetHitbox(step.dash.pathHitboxIndex) is not PathMeleeHitbox path) return;
        dashPathHitbox = path;
        AttackDashSpec d = step.dash;
        path.SetPath(dashStart, controller.transform.position, dashFacing, d.pathBack, d.pathFront, d.pathCenterY, d.pathHalfHeight);
        if (rig is IWeaponDashVisualRig dashVisual)
            dashVisual.UpdateDashTrail(dashStart, controller.transform.position, dashFacing, dashRunning);
    }

    private void ClearDashPath()
    {
        if (dashPathHitbox != null) dashPathHitbox.ClearPath();
        dashPathHitbox = null;
    }

    // ==================== 판정 창 · 피드백 추적 ====================
    private void PrepareStepTrackers(WeaponAttackStepSpec step)
    {
        activeHitStates.Clear();
        if (step.hitWindows != null)
        {
            for (int i = 0; i < step.hitWindows.Length; i++)
                AddHitStateIfValid(step.hitWindows[i]);
        }

        activeFeedbackStates.Clear();
        if (step.timedFeedbacks != null)
        {
            for (int i = 0; i < step.timedFeedbacks.Length; i++)
            {
                if (step.timedFeedbacks[i].feedback != null)
                    activeFeedbackStates.Add(new TimedFeedbackState { spec = step.timedFeedbacks[i], firedCount = 0 });
            }
        }
    }

    private void AddHitStateIfValid(AttackHitWindow win)
    {
        if (win.hitboxIndex < 0 || win.endTime <= win.startTime) return;
        activeHitStates.Add(new HitWindowState { spec = win, opened = false, closed = false, nextPulseTime = win.startTime });
    }

    private void TickHitWindows(AbilityState currentPhase, float elapsed)
    {
        if (rig == null) return;
        PlayerController controller = host.Controller;
        for (int i = 0; i < activeHitStates.Count; i++)
        {
            HitWindowState st = activeHitStates[i];
            if (st.spec.phase != currentPhase || st.closed) continue;

            MeleeHitbox box = rig.GetHitbox(st.spec.hitboxIndex);
            if (box == null) continue;

            if (!st.opened && elapsed >= st.spec.startTime && elapsed < st.spec.endTime)
            {
                st.opened = true;
                OpenHitbox(box, st.spec, controller);
                st.nextPulseTime = st.spec.multiHitInterval > 0.001f ? st.spec.startTime + st.spec.multiHitInterval : float.MaxValue;
            }
            else if (st.opened && st.spec.multiHitInterval > 0.001f && elapsed >= st.nextPulseTime && elapsed < st.spec.endTime)
            {
                st.nextPulseTime += st.spec.multiHitInterval;
                // 다단 회전·강하 틱마다 hitSet을 초기화해 겹쳐 있는 적에게 다음 틱 피해를 전달한다.
                OpenHitbox(box, st.spec, controller);
            }

            if (st.opened && elapsed >= st.spec.endTime)
            {
                st.closed = true;
                box.DisableHitbox();
                box.gameObject.SetActive(false);
            }
        }
    }

    private void OpenHitbox(MeleeHitbox box, AttackHitWindow spec, PlayerController controller)
    {
        float rewardScale = spec.rewardScale > 0f ? spec.rewardScale : 1f;
        WeaponBaseSO.DamageInfo info = weapon.BuildDamageInfo(spec.damageInfo, controller);
        info.hitRewardScale = rewardScale;
        box.gameObject.SetActive(true);
        box.Initialize(controller, info);
        box.SetHitFeedback(spec.hitFeedback, (owner, hitPoint) => host.NotifyHitEnemy(weapon, owner, hitPoint, rewardScale));
        box.EnableHitbox();
    }

    private void CloseHitWindowsForPhase(AbilityState targetPhase)
    {
        if (rig == null) return;
        for (int i = 0; i < activeHitStates.Count; i++)
        {
            HitWindowState st = activeHitStates[i];
            if (st.spec.phase != targetPhase || !st.opened || st.closed) continue;
            st.closed = true;
            MeleeHitbox box = rig.GetHitbox(st.spec.hitboxIndex);
            if (box != null)
            {
                box.DisableHitbox();
                box.gameObject.SetActive(false);
            }
        }
    }

    private void TickTimedFeedbacks(AbilityState currentPhase, float elapsed)
    {
        for (int i = 0; i < activeFeedbackStates.Count; i++)
        {
            TimedFeedbackState st = activeFeedbackStates[i];
            if (st.spec.phase != currentPhase) continue;

            int maxCount = st.spec.repeatInterval > 0.001f ? Mathf.Max(1, st.spec.repeatCount) : 1;
            if (st.firedCount >= maxCount) continue;

            float triggerAt = st.spec.time + st.firedCount * st.spec.repeatInterval;
            if (elapsed >= triggerAt)
            {
                st.firedCount++;
                PlayAnchoredFeedback(st.spec.feedback, st.spec.anchor, st.spec.localOffset);
            }
        }
    }

    private void PlayAnchoredFeedback(FeedbackDataSO feedback, AttackVfxAnchor anchor, Vector2 localOffset)
    {
        if (feedback == null || host.FeedbackPlayer == null) return;
        PlayerController controller = host.Controller;
        Vector3 pos = rig != null
            ? rig.GetAnchorWorldPosition(anchor, controller.Facing, localOffset)
            : controller.transform.position + new Vector3(localOffset.x * controller.Facing, localOffset.y, 0f);
        host.FeedbackPlayer.PlayExact(feedback, pos, FeedbackRotation(controller), controller);
    }

    // 키트가 켜 두면 왼쪽을 볼 때 VFX를 Y축으로 180도 돌려 앞·뒤 방향(먼지·불티)을 맞춘다. 끈 키트(해머)는 예전처럼 회전 없이 재생한다.
    private Quaternion FeedbackRotation(PlayerController controller)
    {
        if (!kit.mirrorFeedbackWithFacing || controller == null || controller.Facing >= 0) return Quaternion.identity;
        return Quaternion.Euler(0f, 180f, 0f);
    }

    private void FinishAttack(bool recoverEndsAtIdle)
    {
        EndDash(stopRoutine: true);
        ClearDashPath();
        rig?.DisableAllHitboxes();
        isActive = false;
        phase = AbilityState.None;
        activeKind = WeaponCommandKind.None;
        plungeStage = PlungeStage.None;
        currentStepIndex = -1;
        comboQueued = false;
        comboQueuedByHold = false;
        activeHitStates.Clear();
        activeFeedbackStates.Clear();
        host.NotifyAttackEnded(recoverEndsAtIdle);
        CleanupPresentation(restoreGravity: true, zeroVelocity: true);
    }

    private void CleanupPresentation(bool restoreGravity, bool zeroVelocity)
    {
        rig?.ResetVisuals();
        PlayerController controller = host.Controller;
        if (controller != null)
        {
            if (restoreGravity) controller.GravityOn = true;
            if (zeroVelocity) controller.Velocity.x = 0f;
        }
    }

    private WeaponAttackStepSpec GetCurrentStep()
    {
        WeaponAttackStepSpec[] list = GetStepList(activeKind);
        if (list == null || currentStepIndex < 0 || currentStepIndex >= list.Length) return null;
        return list[currentStepIndex];
    }

    private WeaponAttackStepSpec[] GetStepList(WeaponCommandKind kind) => kind switch
    {
        WeaponCommandKind.GroundCombo => kit.groundSteps,
        WeaponCommandKind.AirCombo => kit.airSteps,
        _ => null,
    };

    private static void UpdateFacingFromInput(PlayerController controller, float inputX)
    {
        if (controller == null || controller.LockFacing) return;
        if (Mathf.Abs(inputX) > 0.1f)
        {
            int dir = inputX > 0f ? 1 : -1;
            controller.FacingUpdate(dir);
            if (controller.facingModel != null)
            {
                Vector3 s = controller.facingModel.transform.localScale;
                s.x = Mathf.Abs(s.x) * controller.Facing;
                controller.facingModel.transform.localScale = s;
            }
        }
    }
}
