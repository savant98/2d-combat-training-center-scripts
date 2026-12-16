using UnityEngine;
using System.Collections;
using System;
using System.Collections.Generic;

public class EnemyHealth : HealthBase
{
    [Header("체력 SO")]
    [SerializeField] private EnemyHealthDataSO healthData;
    public EnemyHealthDataSO HealthData => healthData;

    // 엘리트 속성(2026-12-14): EnemyEliteAffix가 등장 초기화 전에 정한다. 체력 SO가 있는 적만 배율을 곱한다.
    private float eliteHealthScale = 1f;
    /// <summary>엘리트 적인지(속성이 하나 이상 붙음). 풀에서 다시 쓸 때 EnemyEliteAffix.Prepare가 지운다.</summary>
    public bool IsElite { get; private set; }
    /// <summary>약경직·넉백·강제 이동을 받지 않는 상태(쉴드를 쓰는 적·추적자). 2026-12-16 사용자 규칙:
    /// 강적(기본 쉴드·추적자)·보스는 브레이크 중에도 약·강경직 모두 면역, 쉴드 속성 엘리트는 약경직만 면역이고 브레이크 동안 풀린다.
    /// 쉴드 속성이 아닌 엘리트는 일반 적처럼 약·강경직을 모두 받는다(예전 엘리트 슈퍼아머 제거).
    /// 추적자는 쉴드가 없지만 강적이라 늘 면역이다(고유 경직 게이지·주저앉음은 PursuerHealth가 따로 맡는다).</summary>
    public bool HasSuperArmor => this is PursuerHealth || (enemyShieldSystem != null && !IsBreakStaggerable);
    /// <summary>엘리트 쉴드 속성으로 생긴 쉴드가 깨져 브레이크 중이라 일반 적처럼 경직·넉백을 받는 상태.</summary>
    public bool IsBreakStaggerable => shieldComponent != null && shieldComponent.IsBreaking && shieldComponent.IsEliteGrantedShield;
    /// <summary>Prefab 본래 쉴드 속성이 있는 적(Bulwark·Aegis·Stomper·HeavyFencer 등)인지. 엘리트 추가 속성 쉴드는 제외한다.</summary>
    public bool HasInnateShield => shieldComponent != null && shieldComponent.BaseUsesShield;
    /// <summary>강적인지(2026-12-16 사용자 규칙): 본래 쉴드가 있는 적(Bulwark·Aegis·HeavyFencer 등)과 파괴되지 않는 추적자(Pursuer).
    /// 약·강경직 모두 면역이고 엘리트 속성이 붙지 않는다. 보스급(체력 SO 최대 체력 2000 이상)은 EnemyEliteAffix.IsBossClass로 따로 본다.</summary>
    public bool IsStrongEnemy => HasInnateShield || this is PursuerHealth;
    /// <summary>지정한 피해에 대해 슈퍼아머(경직·넉백·강제 이동 면역)가 유지되는지. bypassEliteSuperArmor 또는 경직: 강(Heavy)은 쉴드 속성 엘리트(본래 쉴드 없음)를 돌파한다.</summary>
    public bool HasSuperArmorAgainst(in WeaponBaseSO.DamageInfo info)
        => HasSuperArmor && !((info.bypassEliteSuperArmor || info.staggerStrength == StaggerStrength.Heavy) && IsElite && !HasInnateShield);
    /// <summary>추가 속성 엘리트 쉴드 적이 엘리트 돌파·강경직 기술에 쉴드 타격을 입었을 때 경직·넉백을 적용한다.</summary>
    internal void ApplyEliteBypassStaggerAndKnockback(in WeaponBaseSO.DamageInfo damageInfo)
    {
        if (controller == null || !(damageInfo.bypassEliteSuperArmor || damageInfo.staggerStrength == StaggerStrength.Heavy)
            || !IsElite || HasInnateShield || HasSuperArmorAgainst(damageInfo) || currentHP <= 0f)
            return;
        bool heavyLaunched = damageInfo.canStagger
            && controller.EnterHit(damageInfo.staggerStrength, damageInfo.knockbackOrigin, damageInfo.knockbackFacing);
        if (!heavyLaunched)
            controller.ApplyWeaponKnockback(damageInfo);
    }

    internal void SetElite(bool elite, float healthScale)
    {
        IsElite = elite;
        eliteHealthScale = elite ? Mathf.Max(.01f, healthScale) : 1f;
    }

    private void ApplyHealthData()
    {
        if (healthData != null) maxHP = Mathf.Max(1f, healthData.maxHP) * eliteHealthScale;
    }

    [Header("Ai Brain")]
    [SerializeField] private AiBrain brain;

    [Header("쉴드")]
    [UnityEngine.Serialization.FormerlySerializedAs("enemyShieldSystem")]
    [SerializeField] private EnemyShieldSystem shieldComponent;
    /// <summary>설정 및 스폰 초기화용 연결입니다. 사용을 끈 쉴드도 포함합니다.</summary>
    public EnemyShieldSystem ShieldComponent => shieldComponent;
    /// <summary>피해, 특성, 훈련과 HUD에서 사용할 활성 쉴드입니다. 소진과 브레이크 중에도 유지됩니다.</summary>
    public EnemyShieldSystem enemyShieldSystem
    {
        get => shieldComponent != null && shieldComponent.UsesShield ? shieldComponent : null;
        set => shieldComponent = value;
    }

    [Header("Hit Sprite Effect")]
    [SerializeField] private FeedbackDataSO destroyFeedback;
    [SerializeField] private EnemyUI enemyUI;
    [SerializeField] private SpriteRenderer[] hitSprites;

    private bool isBossEnemy;
    public bool IsBossEnemy
    {
        get => isBossEnemy;
        set
        {
            isBossEnemy = value;
            if (enemyUI != null) enemyUI.SetWorldHudVisible(!value);
        }
    }
    public float MinimumHealth => minimumHealth;
    public uint LifeVersion { get; private set; }

    // 적이 실제로 잃은 체력(무적 차단·체력 하한 적용 뒤, 남은 체력을 넘는 피해는 뺀다). 체력이 줄기 직전에 나간다.
    // 훈련 기록이 읽기만 한다. 구독자는 게임 상태를 바꾸지 않는다.
    public static event Action<EnemyHealth, WeaponBaseSO.DamageInfo, float> DamageApplied;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetDamageApplied() => DamageApplied = null;

    private readonly Dictionary<int,UnityEngine.Object> invulnerabilityOwners = new Dictionary<int,UnityEngine.Object>();
    private readonly List<int> expiredInvulnerability = new List<int>();
    private int nextInvulnerability;
    public bool IsDamageBlocked
    {
        get
        {
            expiredInvulnerability.Clear();
            foreach(var pair in invulnerabilityOwners)
                if(pair.Value == null || (pair.Value is Behaviour behaviour && !behaviour.isActiveAndEnabled)) expiredInvulnerability.Add(pair.Key);
            foreach(int id in expiredInvulnerability) invulnerabilityOwners.Remove(id);
            return IsInvincible || invulnerabilityOwners.Count>0;
        }
    }
    /// <summary>호출한 공격의 임시 무적만 반환하며 기존 무적 상태는 보존한다.</summary>
    public IDisposable AcquireInvulnerability(UnityEngine.Object owner)
    {
        int id=++nextInvulnerability; invulnerabilityOwners[id]=owner; return new InvulnerabilityLease(this,id);
    }
    private sealed class InvulnerabilityLease : IDisposable
    {
        private EnemyHealth health; private readonly int id;
        public InvulnerabilityLease(EnemyHealth health,int id) { this.health=health; this.id=id; }
        public void Dispose() { if(health!=null) health.invulnerabilityOwners.Remove(id); health=null; }
    }
    private EnemyController controller;
    private float minimumHealth;
    private WeaponBaseSO requiredDamageWeapon;

    internal void RequireDamageWeapon(WeaponBaseSO weapon) => requiredDamageWeapon = weapon;
    private Coroutine coroutine;
    protected override void Awake()
    {
        ApplyHealthData();
        base.Awake();
        controller = GetComponentInParent<EnemyController>();
        if (shieldComponent != null)
            shieldComponent.SetShieldSystem(this, enemyUI, brain);
    }
    // 연출 전투의 현재 인스턴스만 보호하고 공유 Prefab의 체력 설정은 바꾸지 않는다.
    public void SetMinimumHealth(float value)
    {
        minimumHealth = Mathf.Clamp(value, 0f, Mathf.Max(0f, maxHP));
        if (minimumHealth > 0f)
            currentHP = Mathf.Max(currentHP, minimumHealth);
    }
    /// <summary>
    /// 적 체력을 회복한다(엘리트 회복 장판). HealthBase.Heal은 Player HUD를 갱신하므로 적에게 쓰지 않는다.
    /// 실제로 회복한 양을 돌려준다(죽었거나 가득 차면 0).
    /// </summary>
    public float RestoreHealth(float amount, bool showPopup)
    {
        if (currentHP <= 0f || !float.IsFinite(amount) || amount <= 0f || currentHP >= maxHP) return 0f;
        float before = currentHP;
        currentHP = Mathf.Min(maxHP, currentHP + amount);
        float healed = currentHP - before;
        if (enemyUI != null) enemyUI.ShowHP(currentHP / maxHP, IsBossEnemy);
        if (showPopup && healed > 0f && FloatingTextManager.Instance != null)
            FloatingTextManager.Instance.ShowDamage(new WeaponBaseSO.DamageInfo { damage = healed }, transform.position + Vector3.up * 0.5f, Color.lightGreen);
        return healed;
    }
    private void OnDisable()
    {
        LifeVersion++;
        // 풀에서 다시 사용될 때 일반 전투로 보호 상태가 이어지지 않게 한다.
        minimumHealth = 0f; invulnerabilityOwners.Clear();
        requiredDamageWeapon = null;
    }
    protected override void Die()
    {
        FeedbackPlayer.Instance.Play(destroyFeedback, transform);
        OnDeath?.Invoke();
    }
    // 무기 명중 뒤의 공통 진입점. 중복 명중, 특성 보상, 피드백은 공격별 정책을 따른다.
    // 쉴드가 체력으로 넘길 때는 기존 TakeDamage를 직접 호출해 다시 쉴드로 보내지 않는다.
    public void ReceiveWeaponHit(WeaponBaseSO.DamageInfo info, Vector3 point)
    {
        if (enemyShieldSystem != null) enemyShieldSystem.TakeDamage(info, point);
        else TakeDamage(info, point);
    }

    public override void TakeDamage(WeaponBaseSO.DamageInfo damageInfo, Vector3 hitPosition)
    {
        if (IsDamageBlocked || (requiredDamageWeapon != null && damageInfo.sourceWeapon != requiredDamageWeapon)) return;
        TrainingChecklistEffects.AdjustOutgoingDamage(ref damageInfo);
        uint popupLife = LifeVersion;
        if (minimumHealth > 0f)
        {
            // Die 호출 전에 양의 피해만 남은 허용량으로 제한한다. 음수 피해는 기존 동작을 유지한다.
            damageInfo.damage = Mathf.Min(damageInfo.damage, Mathf.Max(0f, currentHP - minimumHealth));
        }
        float applied = Mathf.Clamp(damageInfo.damage, 0f, Mathf.Max(0f, currentHP));
        if (applied > 0f)
        {
            // 무적·0 피해·사망 후 풀 반환에는 외력을 남기지 않는다.
            if (controller != null && !HasSuperArmorAgainst(damageInfo) &&
                (currentHP > damageInfo.damage || this is TrainingDummyHealth))
            {
                // 중단하면서 패턴이 소유한 외력 무시를 먼저 해제한 뒤 무기 외력을 적용한다.
                // 경직: 강(Heavy)이 브레이크 방식 발사 넉백을 적용했으면 일반 수평 넉백으로 덮어쓰지 않는다.
                bool heavyLaunched = damageInfo.canStagger
                    && controller.EnterHit(damageInfo.staggerStrength, damageInfo.knockbackOrigin, damageInfo.knockbackFacing);
                if (!heavyLaunched)
                    controller.ApplyWeaponKnockback(damageInfo);
            }
            DamageApplied?.Invoke(this, damageInfo, applied);
        }
        base.TakeDamage(damageInfo, hitPosition);

        enemyUI.ShowHP(currentHP / maxHP, IsBossEnemy);
        FloatingTextManager.Instance.ShowDamage(damageInfo, (damageInfo.popupPathPoint ?? hitPosition) + Vector3.up * 0.5f,
            target: this, targetLife: popupLife);

        if (hitSprites != null)
        {
            if (coroutine != null)
                StopCoroutine(coroutine);

            if (currentHP <= 0)
            {
                return;
            }
            coroutine = StartCoroutine(HitSpriteFeedback());
        }
    }
    public override void ResetHealth()
    {
        ApplyHealthData();
        base.ResetHealth();
        GetComponent<EnemyBurn>()?.Clear();

        foreach (var sprite in hitSprites)
        {
            if (sprite != null)
                sprite.color = new Color(1f, 1f, 1f, 0f);
        }
    }
    private IEnumerator HitSpriteFeedback()
    {
        // 타격 직후 모든 스프라이트를 빨간색으로 변경
        foreach (var sprite in hitSprites)
        {
            if (sprite != null)
                sprite.color = Color.red;
        }

        float alphaValue = 1f;

        while (alphaValue > 0.02f)
        {
            alphaValue -= Time.deltaTime * 5f;

            // 서서히 투명해지는 연출을 모든 스프라이트에 적용
            foreach (var sprite in hitSprites)
            {
                if (sprite != null)
                    sprite.color = new Color(1f, 0f, 1f, alphaValue);
            }

            yield return null;
        }

        // 연출 종료 후 완전 투명화
        foreach (var sprite in hitSprites)
        {
            if (sprite != null)
                sprite.color = new Color(1f, 1f, 1f, 0f);
        }
    }

}

