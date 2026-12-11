using UnityEngine;

/// <summary>
/// 공격 키트 러너가 시각 리깅·히트박스·앵커 위치에 접근하기 위한 추상 인터페이스.
/// 무기별 리깅(해머 3D 리깅, 향후 칼/창/라이플 리깅)이 이 인터페이스를 구현한다.
/// </summary>
public interface IWeaponComboVisualRig
{
    string RigId { get; }
    int HitboxCount { get; }
    MeleeHitbox GetHitbox(int index);
    void PrepareForAnimatorRebind();
    void SetAttackRigVisible(bool visible);
    void UpdateDepthSorting(bool behindBodyEligible);
    void UpdateRecallTether(bool visible, float executeElapsed);
    void DisableAllHitboxes();
    void ResetVisuals();
    Vector3 GetAnchorWorldPosition(AttackVfxAnchor anchor, int facing, Vector2 localOffset);
}

/// <summary>
/// PlayerWeaponAbility가 무기 공격 러너에게 제공하는 최소 실행 호스트 계약.
/// </summary>
public interface IWeaponAttackHost
{
    PlayerController Controller { get; }
    FeedbackPlayer FeedbackPlayer { get; }
    float HorizontalMoveInput { get; }
    IWeaponComboVisualRig ResolveVisualRig(string rigIdentifier);
    void NotifyStepStarted(WeaponBaseSO weapon, WeaponCommandKind kind, int stepIndex);
    void NotifyHitEnemy(WeaponBaseSO weapon, CharacterController2D owner, Vector2 hitPoint, float rewardScale);
    void NotifyAirComboConsumed();
    void NotifyAttackEnded(bool recoverEndsAtIdle);
}

/// <summary>
/// 개별 무기 공격 키트의 런타임 실행기 인터페이스.
/// PlayerWeaponAbility는 이 인터페이스만 통해 모든 확장 무기 공격을 구동한다.
/// </summary>
public interface IWeaponAttackRunner
{
    bool IsActive { get; }
    AbilityState Phase { get; }
    WeaponCommandKind ActiveKind { get; }
    int ActiveStepIndex { get; }
    bool ControlsMovement { get; }
    bool IsPlungeFalling { get; }

    bool TryStartOrChain(in WeaponCommandContext ctx, WeaponCommandKind resolvedCommand);
    bool TryQueueHoldRepeat(in WeaponCommandContext ctx);
    void Tick(float dt);
    void OnLanded();
    void Interrupt();
}
