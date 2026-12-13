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
/// 돌진 단계(AttackDashSpec)가 지나간 길을 그리는 리깅(선택 구현).
/// 러너는 돌진을 시작한 뒤 그 단계가 끝날 때까지 Tick마다 돌진 시작점·현재 위치(월드)와 돌진 중인지를 넘긴다.
/// 그리기·사라지기는 리깅이 맡고, ResetVisuals에서 함께 숨긴다.
/// </summary>
public interface IWeaponDashVisualRig
{
    void UpdateDashTrail(Vector2 start, Vector2 current, int facing, bool running);
}

/// <summary>
/// 전방 지정 지점에서 사방 초승달 검격 폭발(칼 6타 블러드 소드 파열)을 그리는 리깅(선택 구현).
/// </summary>
public interface IWeaponExplosionVisualRig
{
    void StartExplosion(Vector2 origin, int facing, Vector2 offset, float duration, float radiusScale = 1f, bool followActor = false);
}

/// <summary>
/// PlayerWeaponAbility가 무기 공격 러너에게 제공하는 최소 실행 호스트 계약.
/// </summary>
public interface IWeaponAttackHost
{
    PlayerController Controller { get; }
    FeedbackPlayer FeedbackPlayer { get; }
    float HorizontalMoveInput { get; }
    /// <summary>러너가 물리 틱마다 도는 코루틴(돌진 속도 보정 등)을 맡길 곳. 공격이 끊기면 호스트가 함께 멈춘다.</summary>
    MonoBehaviour CoroutineHost { get; }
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
