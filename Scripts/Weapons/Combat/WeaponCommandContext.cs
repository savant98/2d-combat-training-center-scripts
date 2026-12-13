using UnityEngine;

/// <summary>
/// 무기 공격 키트(WeaponAttackKitSO)가 입력 커맨드를 해석할 때 반환하는 동작 종류.
/// 향후 다른 무기의 특수 커맨드(↑+공격, 대시 공격, 차지 등)는 Custom 또는 확장 열거로 추가할 수 있다.
/// </summary>
public enum WeaponCommandKind
{
    None,
    Blocked,
    GroundCombo,
    AirCombo,
    AirPlunge,
    Custom,
}

/// <summary>
/// 공격 중 타이밍 피드백(VFX·사운드)을 어느 기준점에 배치할지 정한다.
/// </summary>
public enum AttackVfxAnchor
{
    Actor,
    Feet,
    Core,
    SpinPivot,
    OffTip,
}

/// <summary>
/// 무기 공격 커맨드 판정에 필요한 플레이어 입력·자세·체공 상태 스냅샷.
/// 모든 무기 공격 키트(해머·칼·라이플·레일건 등)가 같은 계약으로 커맨드를 해석한다.
/// </summary>
public readonly struct WeaponCommandContext
{
    public readonly PlayerController Controller;
    public readonly bool IsGrounded;
    public readonly Vector2 MoveInput;
    public readonly int Facing;
    public readonly bool UpHeld;
    public readonly bool DownHeld;
    public readonly bool ForwardHeld;
    public readonly bool BackHeld;
    public readonly bool IsFreshPress;
    public readonly bool AirComboUsed;
    public readonly bool IsAttackActive;
    public readonly WeaponCommandKind ActiveKind;
    public readonly int ActiveStepIndex;
    public readonly AbilityState ActivePhase;
    /// <summary>발밑 지면(고체·통과·움직이는 발판·레일)까지의 수직 거리(칸). 접지 중이면 0, 미검출 시 +Infinity.</summary>
    public readonly float GroundClearance;
    /// <summary>전체 무기 공통 최소 공중 공격 가능 높이(칸). 0 이하면 높이 제한 없음.</summary>
    public readonly float MinAirAttackHeight;

    /// <summary>새 공중 공격을 시작할 수 있는 최소 높이를 충족했는지(접지 중이면 항상 false).</summary>
    public bool MeetsAirAttackHeight => !IsGrounded && (MinAirAttackHeight <= 0f || GroundClearance >= MinAirAttackHeight);

    public WeaponCommandContext(
        PlayerController controller,
        bool isGrounded,
        Vector2 moveInput,
        int facing,
        bool downHeld,
        bool isFreshPress,
        bool airComboUsed,
        bool isAttackActive,
        WeaponCommandKind activeKind,
        int activeStepIndex,
        AbilityState activePhase,
        float groundClearance = float.PositiveInfinity,
        float minAirAttackHeight = 0f)
    {
        Controller = controller;
        IsGrounded = isGrounded;
        MoveInput = moveInput;
        Facing = facing >= 0 ? 1 : -1;
        UpHeld = moveInput.y > 0.5f;
        DownHeld = downHeld;
        float aligned = moveInput.x * Facing;
        ForwardHeld = aligned > 0.1f;
        BackHeld = aligned < -0.1f;
        IsFreshPress = isFreshPress;
        AirComboUsed = airComboUsed;
        IsAttackActive = isAttackActive;
        ActiveKind = activeKind;
        ActiveStepIndex = activeStepIndex;
        ActivePhase = activePhase;
        GroundClearance = isGrounded ? 0f : groundClearance;
        MinAirAttackHeight = minAirAttackHeight;
    }
}
