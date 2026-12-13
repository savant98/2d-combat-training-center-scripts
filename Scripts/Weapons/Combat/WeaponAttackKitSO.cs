using UnityEngine;

/// <summary>
/// 무기별 일반 공격·공중 콤보·방향 커맨드 동작을 정의하는 확장형 ScriptableObject.
/// - WeaponBaseSO.attackKit에 연결되면 PlayerWeaponAbility가 커맨드 해석과 실행을 이 키트에 위임한다.
/// - 향후 칼·라이플·레일건 등 다른 무기에서 특수 커맨드(↑+공격, 대시 공격, 차지 등)가 필요하면
///   이 클래스를 상속해 ResolveCommand / CreateRunner를 확장하면 PlayerWeaponAbility 본체를 비대화하지 않고 추가할 수 있다.
/// </summary>
[CreateAssetMenu(menuName = "Weapon/Attack Kit")]
public class WeaponAttackKitSO : ScriptableObject
{
    [Header("Rig Binding")]
    [Tooltip("Player 모델 안에서 찾을 전용 공격 리깅 식별자(예: HammerComboRig).")]
    public string rigIdentifier = "HammerComboRig";

    [Header("Ground Combo")]
    public WeaponAttackStepSpec[] groundSteps;
    public float comboResetTime = 0.65f;

    [Header("Presentation")]
    [Tooltip("켜면 단계·타이밍 피드백(VFX)을 보는 방향에 맞춰 좌우로 뒤집어 재생한다(왼쪽을 보면 Y축 180도 회전). 앞·뒤로 튀는 먼지·불티가 있는 키트에서 켠다.")]
    public bool mirrorFeedbackWithFacing;

    [Header("Air Combo")]
    public WeaponAttackStepSpec[] airSteps;
    [Tooltip("켜면 체공당 공중 콤보를 1회만 사용할 수 있으며 착지 시 초기화된다.")]
    public bool limitAirComboOncePerAirborne = true;

    [Header("Air Down Command (Plunge)")]
    public bool enableAirPlunge = true;
    [Tooltip("공중 콤보를 이미 1회 소진한 상태에서도 지면으로 내리꽂는 ↓+공격 발동을 허용할지.")]
    public bool allowAirPlungeAfterAirCombo = true;
    [Tooltip("공중 콤보 도중(마지막 타 실행 제외) ↓+공격으로 급강하 캔슬을 허용할지.")]
    public bool allowAirPlungeCancelFromAirCombo = true;
    public WeaponPlungeSpec airPlunge;

    public bool HasGroundSteps => groundSteps != null && groundSteps.Length > 0;
    public bool HasAirSteps => airSteps != null && airSteps.Length > 0;
    public bool HasAirPlunge => enableAirPlunge && airPlunge != null
                                && airPlunge.diveAnimationSet != null && airPlunge.impactAnimationSet != null;

    /// <summary>
    /// 현재 입력·접지·체공 제한 상태에 따라 어떤 동작을 발동할지 결정한다.
    /// (주의: 저장된 기어 스킬 우선순위는 PlayerWeaponAbility에서 이 메서드 호출 전에 먼저 처리한다.)
    /// </summary>
    public virtual WeaponCommandKind ResolveCommand(in WeaponCommandContext ctx)
    {
        // 이미 공중 공격(공중 콤보·급강하)을 진행 중이면 실제 착지(IsGrounded) 전까지 공중 연계를 유지한다.
        bool inActiveAirAttack = ctx.IsAttackActive
            && (ctx.ActiveKind == WeaponCommandKind.AirCombo || ctx.ActiveKind == WeaponCommandKind.AirPlunge);
        // 새 공중 공격 시작은 모든 무기 공통 최소 발밑 높이(MinAirAttackHeight) 이상일 때만 허용한다.
        // 살짝 점프하거나 바닥 직전에서 입력하면 지상 공격으로 판정한다.
        bool useAirRules = !ctx.IsGrounded && (inActiveAirAttack || ctx.MeetsAirAttackHeight);

        if (useAirRules)
        {
            if (ctx.DownHeld && ctx.IsFreshPress && HasAirPlunge)
            {
                if (!ctx.IsAttackActive)
                {
                    if (!ctx.AirComboUsed || allowAirPlungeAfterAirCombo)
                        return WeaponCommandKind.AirPlunge;
                }
                else if (ctx.ActiveKind == WeaponCommandKind.AirCombo && allowAirPlungeCancelFromAirCombo)
                {
                    bool canCancelStep = HasAirSteps && (ctx.ActiveStepIndex < airSteps.Length - 1 || ctx.ActivePhase == AbilityState.Recover);
                    if (canCancelStep) return WeaponCommandKind.AirPlunge;
                }
            }

            if (HasAirSteps)
            {
                if (!ctx.IsAttackActive)
                {
                    if (limitAirComboOncePerAirborne && ctx.AirComboUsed)
                        return WeaponCommandKind.Blocked;
                    return WeaponCommandKind.AirCombo;
                }

                if (ctx.ActiveKind == WeaponCommandKind.AirCombo)
                    return WeaponCommandKind.AirCombo;
            }
            else if (HasGroundSteps && (!ctx.IsAttackActive || ctx.ActiveKind == WeaponCommandKind.GroundCombo))
            {
                // 공중 전용 콤보가 없는 키트(칼 등)는 공중에서도 지상 콤보를 시작하고 이어 친다(기존 칼 일반 공격처럼 떨어지며 벤다).
                return WeaponCommandKind.GroundCombo;
            }

            return WeaponCommandKind.Blocked;
        }

        if (HasGroundSteps)
            return WeaponCommandKind.GroundCombo;

        return WeaponCommandKind.None;
    }

    /// <summary>
    /// 이 공격 키트를 실제 실행하는 런타임 러너를 생성한다.
    /// 특수 메커니즘을 가진 무기는 이 메서드를 재정의해 전용 IWeaponAttackRunner를 반환할 수 있다.
    /// </summary>
    public virtual IWeaponAttackRunner CreateRunner(IWeaponAttackHost host, WeaponBaseSO weapon)
    {
        return new WeaponComboAttackRunner(host, weapon, this);
    }
}
