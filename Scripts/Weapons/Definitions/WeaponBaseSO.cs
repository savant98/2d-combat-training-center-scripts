using System;
using System.Collections;
using UnityEngine;
/// <summary>적 피격 경직 강도. 약(기본) = 기존 짧은 경직(0.32s), 강 = 쉴드 브레이크처럼 날아갔다 약 0.5초 뒤 회복(해머 반격·기동타격).</summary>
public enum StaggerStrength
{
    [InspectorName("약")] Light = 0,
    [InspectorName("강")] Heavy = 1,
}

[UnityEngine.Scripting.APIUpdating.MovedFrom(false, sourceNamespace: "", sourceAssembly: "Assembly-CSharp", sourceClassName: "WeaponBase")]
public abstract class WeaponBaseSO : ScriptableObject
{
    [Header("Weapon Information")]
    [Tooltip("세이브·판정 키. 화면 이름을 바꾸려면 displayName을 고친다(이 값을 바꾸면 업그레이드 기록과 해머 판정이 끊긴다).")]
    public string weaponName;
    [Tooltip("화면에 보이는 표준 이름(메뉴·단말기·정산). 비우면 weaponName을 쓴다.")]
    public string displayName;
    public string DisplayName => string.IsNullOrWhiteSpace(displayName) ? weaponName : displayName;
    public Sprite weaponSprite;
    public UpgradeNodeInfo unlockInfo;
    public UpgradeNodeInfo leftNodeInfo;
    public UpgradeNodeInfo rightNodeInfo;

    [Header("Attack Timing")]
    public float windupTime = 0.1f; // 선딜
    public float executeTime = 0.2f; // 공격 유지시간
    public float recoverTime = 0.25f; // 후딜
    public float cooldown = 0.3f; // 무기별 쿨타임

    [Header("Recoil")]
    public float recoilPower = 2f;

    [Header("Enemy Knockback")]
    [Tooltip("일반 피격 시 이전 넉백을 교체하는 수평 외력 속도. 쉴드 적은 면역이며 0이면 밀리지 않는다.")]
    [Min(0f)] public float knockbackPower;

    [Header("DamageInfo Settings")]
    public DamageInfo damageInfo;
    public float skillGauge;
    public float skillGainPerHit;

    [Header("Animation")]
    public string weaponAnim = "WeaponPhase";
    public AnimationSetSO animationSet;

    [Header("Attack Kit (확장형 일반 공격·커맨드)")]
    [Tooltip("지정하면 일반 공격·공중 콤보·방향 커맨드 실행을 이 키트에 위임한다. 비우면 기존 기본 동작을 그대로 사용한다.")]
    public WeaponAttackKitSO attackKit;

    [Header("Feedbacks")]
    public FeedbackDataSO windupFeedback;
    public FeedbackDataSO executeFeedback;
    public FeedbackDataSO recoverFeedback;

    public Action<CharacterController2D, Vector2> OnHitEnemy;
    public abstract IEnumerator WeaponUseSequence(CharacterController2D controller, Action forceRecover = null);

    // 준비 단계가 시작될 때 불린다. 실행 코루틴이 시작되기 전에 보여 줄 것(예: 예고선)이 있는 무기가 재정의한다.
    public virtual void OnWindupStarted(CharacterController2D controller) { }

    // 이 기술을 연출하는 모형의 무기 이름(PlayerWeaponAbility의 무기별 모형 표에서 찾는다). null이면 그 세트의 기술용 모형을 쓴다.
    // 칼을 뽑아 드는 기술처럼, 어느 세트에 넣어도 정해진 무기의 모형으로 연출해야 하는 기술이 재정의한다.
    public virtual string PresentationWeaponName => null;

    // 회수 Clip이 대기 자세에서 끝나는 기술인지. 그러면 대기로 넘어갈 때 섞지 않는다(PlayerWeaponAbility.EndAttack).
    public virtual bool RecoverEndsAtIdle => false;

    // Execute 단계 동안 기술이 직접 이동 속도(controller.Velocity)를 제어하는지. true면 MoveAbility가 가로 속도를 0으로 덮어쓰지 않는다.
    public virtual bool ControlsSkillMovement => false;

    // 발동 가능 여부, HUD 표시와 준비 시작 시 실제 소모량을 같은 값으로 판정한다.
    public virtual int ResolveCost => 0;

    [Serializable]
    public struct DamageInfo
    {
        public float damage;
        public DamageType damageType;
        [Tooltip("쉴드를 사용하지 않는 적의 행동을 중단합니다. 일반/스킬 피해 구분 및 넉백과 독립입니다.")]
        public bool canStagger;
        [Tooltip("경직 강도. 약(기본) = 기존 짧은 경직(0.32s), 강 = 브레이크처럼 날아갔다 약 0.5초 뒤 회복(해머 반격·기동타격).")]
        public StaggerStrength staggerStrength;
        [NonSerialized] public int popupGroup;
        [NonSerialized] public bool popupAnchorOnly;
        [NonSerialized] public Vector3? popupPathPoint;

        // 발사 시 복사된 출처를 유지하여 무기 교체 후 적중도 구분한다.
        [NonSerialized] public WeaponBaseSO sourceWeapon;
        [NonSerialized] public CharacterController2D sourceOwner;
        [NonSerialized] internal TrainingChecklistAttackKind checklistAttackKind;

        // 공격 시작 위치와 방향을 보관해 발사 후 플레이어가 이동해도 밀리는 방향을 유지한다.
        [NonSerialized] public Vector2 knockbackOrigin;
        [NonSerialized] public int knockbackFacing;
        // 다단 타격 등 틱별 방어막·게이지 보상 배율(0 이하면 1.0).
        [NonSerialized] public float hitRewardScale;
        // 엘리트 공격 배율을 이미 곱했는지(2026-12-14). 같은 피해를 하위 탄에 넘길 때 두 번 곱하지 않게 한다.
        [NonSerialized] public bool eliteScaled;
        // 본래 쉴드가 없는 추가 속성 엘리트(EnemyHealth.IsElite && !HasInnateShield)의 슈퍼아머를 돌파해 경직·강제 이동을 적용하는지(기동타격).
        [NonSerialized] public bool bypassEliteSuperArmor;
    }

    private static int nextPopupGroup;

    internal static int NewPopupGroup()
    {
        nextPopupGroup = unchecked(nextPopupGroup + 1);
        if (nextPopupGroup == 0) nextPopupGroup = 1;
        return nextPopupGroup;
    }

    public DamageInfo BuildDamageInfo(DamageInfo info, CharacterController2D owner = null) => WithSource(info, owner);

    protected DamageInfo WithSource(DamageInfo info, CharacterController2D owner = null)
    {
        // 콤보 키트와 별도 반격 판정도 무기의 기본 경직 설정을 상속한다.
        info.canStagger |= damageInfo.canStagger;
        if (damageInfo.staggerStrength > info.staggerStrength)
            info.staggerStrength = damageInfo.staggerStrength;
        info.sourceWeapon = this;
        info.sourceOwner = owner;
        if (owner is PlayerController player)
            info.checklistAttackKind = player.AbilityManager?.AttackAbility?.ClassifyChecklistAttack(this)
                ?? TrainingChecklistAttackKind.None;
        return info;
    }

    [Serializable]
    public struct UpgradeNodeInfo
    {
        public string nodeName;
        [TextArea(2, 4)]
        public string description;
        public int upgradeCost;
    }

    public virtual bool ShouldEnterRecover()
    {
        return true;
    }

    public virtual bool CanForceRecoverOnSuccess()
    {
        return false;
    }
}
