using System.Collections.Generic;
using UnityEngine;
using static WeaponBaseSO;

/// <summary>
/// 엘리트 적 속성(2026-12-14, Risk of Rain 2의 엘리트처럼 속성 + 추가 체력·공격력). Prefab에는 없고, EnemyPool.Spawn이 등장 초기화(OnSpawn의
/// 체력·쉴드 재설정) 전에 Prepare로 붙이거나 지운다. 그래서 체력·쉴드 배율이 등장 순간부터 반영되고, 풀에서 다시 쓸 때 일반 적으로 돌아간다.
/// 엘리트 = 켜진 속성 중 가장 높은 티어의 체력·공격 배율. 경직은 일반 적과 같다(2026-12-16 사용자 — 예전 엘리트 슈퍼아머 제거).
/// 쉴드 속성만 쉴드 적처럼 약경직·넉백·끌림 면역이고 브레이크 동안 풀린다(EnemyHealth.HasSuperArmor). 강적·보스급에는 속성이 붙지 않는다(CanBeElite).
/// 속성 동작은 살아 있고 행동이 멈추지 않았을 때만 돈다(브레이크·등장·Wave 전환 정지 중에는 멈추고, 경고 중이던 폭발은 거둔다).
///   자가치유: healInterval마다 코어 자리에 원형 회복 장판(EliteHealZone).
///   쉴드: 기본 쉴드가 꺼진 적의 기존 프리셋(체력 40%·재생 0)을 켠다. 기본 쉴드가 있는 적에는 붙지 않는다.
///   폭발: explodeInterval마다 StomperLandMine과 같은 범위 표시·경고음 뒤 같은 폭발(LandMineExplosion), 코어 중심.
///   과전하: 코어 주위 자기장. 플레이어 누적 타이머는 하나(EliteOverchargeExposure)라 여러 자기장이 겹쳐도 빨라지지 않는다.
/// 3판(2026-12-15): 오오라 4종은 코어 중심의 같은 원(반경 = 몸통 반경 + 여유)에 층만 나눠 그린다. 코어·몸통 반경은 설정 SO의 적별 몸통 표,
/// 표에 없으면 활성 Core Transform(없으면 피격 판정 중심)과 피격 판정 모양으로 추정한다. 오오라와 피격 판정은 따로다.
/// </summary>
[DisallowMultipleComponent]
public sealed class EnemyEliteAffix : MonoBehaviour
{
    private const string ParticleLayer = "Particle";
    // 오오라 뒤층은 적 Sprite와 같은 층의 맨 뒤(적 Sprite 순서 -4~10)에 그려 몸이 가린다.
    private const string BackLayer = "Player";
    private const int BackOrder = -20;
    // 오오라 사각형 반폭 = 오오라 반경 + 이 값(치유 바깥 고리·+ 표식 빛, 과전하 띠·번개가 들어가는 여유).
    private const float AuraPad = .8f;
    private static readonly List<Collider2D> overlaps = new List<Collider2D>();
    private static readonly HashSet<PlayerHealth> struck = new HashSet<PlayerHealth>();
    private static ContactFilter2D playerFilter;
    private static bool filterReady;

    private EnemyController controller;
    private EliteAffixSettingsSO settings;
    private float healTimer, explodeTimer, warningAge = -1f;
    private SoundHandle warningLoop;

    private Transform auraRoot;
    private EliteAuraQuad auraBack, auraFront, overchargeField;
    private SpriteRenderer rangeView, rangeOverlay;
    private Transform core;
    private float bodyRadius = .6f;
    private bool bodyResolved;
    private IEnemyConcealment concealment;
    private bool concealmentResolved;
    private float laidRadius = -1f;
    private EliteAffixFlags laidAffixes;
    private float seed;

    public EliteAffixFlags Affixes { get; private set; }
    public bool IsElite => Affixes != EliteAffixFlags.None && settings != null;
    public int Tier => Affixes.TopTier();
    public float HealthScale => IsElite ? settings.TierAt(Tier).health : 1f;
    public float DamageScale => IsElite ? settings.TierAt(Tier).damage : 1f;
    public EnemyController Controller => controller;
    /// <summary>폭발 경고(범위 표시·경고음) 중인지.</summary>
    public bool IsWarning => warningAge >= 0f;
    /// <summary>폭발이 가까운 정도(0 → 1, 경고 중 1). 과열 오오라가 읽는다.</summary>
    public float ExplodeUrgency => !IsElite ? 0f : IsWarning ? 1f : Mathf.Clamp01(1f - explodeTimer / Mathf.Max(.01f, settings.explodeInterval));
    /// <summary>이 적의 자기장 안에 플레이어가 있는지(이번 프레임 판정).</summary>
    public bool PlayerInsideField { get; private set; }
    /// <summary>속성 동작이 지금 도는지(살아 있고, 등장 중이 아니고, 행동이 멈추지 않았음).</summary>
    public bool AffixesActive => IsElite && isActiveAndEnabled && controller != null && controller.Health != null
        && controller.Health.currentHP > 0f && !controller.IsHeavyStaggered && (controller.Brain == null || !controller.Brain.isPaused)
        && (EnemyPool.Instance == null || !EnemyPool.Instance.IsSpawning(controller)) && !IsConcealed;
    /// <summary>
    /// 몸 가운데(BodyCenter)가 지형 속에 숨어 있는지(땅파기 Mask — IEnemyConcealment, 2026-12-20). 숨은 동안은 오오라·범위 표시를 끄고
    /// 속성도 멈춘다(보이지 않는 폭발 경고·치유 구역·과전하 자기장을 만들지 않는다). 숨기는 부품이 없는 적은 늘 false.
    /// </summary>
    public bool IsConcealed
    {
        get
        {
            if (!concealmentResolved && controller != null)
            {
                concealment = controller.GetComponentInChildren<IEnemyConcealment>(true);
                concealmentResolved = true;
            }
            return concealment != null && concealment.Conceals(BodyCenter);
        }
    }
    // 검사용 기록(이번 등장 동안).
    public int Explosions { get; private set; }
    public int HealZonesDeployed { get; private set; }

    /// <summary>요청한 속성 중 이 적에게 실제로 붙는 것. 기본 쉴드가 있거나 쉴드 시스템이 없는 적은 쉴드 속성을 뺀다.</summary>
    public static EliteAffixFlags Effective(EnemyController enemy, EliteAffixFlags requested)
    {
        // 강적·보스급·보스로 낸 적에는 어떤 속성도 붙지 않는다(2026-12-16 사용자 규칙 — 배치·던전 규칙과 무관하게 여기서 막는다).
        if (!CanBeElite(enemy) || enemy.Health.IsBossEnemy) return EliteAffixFlags.None;
        var flags = requested & EliteAffixFlagsUtility.All;
        if (!CanTakeShieldAffix(enemy)) flags &= ~EliteAffixFlags.Shield;
        return flags;
    }

    /// <summary>쉴드 속성을 받을 수 있는 적(쉴드 시스템은 있지만 기본으로 꺼져 있음). Prefab에도 쓸 수 있다(격자 편집기).</summary>
    public static bool CanTakeShieldAffix(EnemyController enemy)
    {
        var shield = enemy != null && enemy.Health != null ? enemy.Health.ShieldComponent : null;
        return shield != null && shield.HasShieldData && !shield.BaseUsesShield;
    }

    /// <summary>보스급 기준(2026-12-16 사용자): 체력 SO의 최대 체력이 이 값 이상이면 보스급이다(Nightmare·Constructor 2000 포함).</summary>
    public const float BossHealthThreshold = 2000f;

    /// <summary>
    /// 엘리트 속성을 받을 수 있는 적인지. 2026-12-16 사용자 규칙: 속성은 일반 적만 — 강적(Bulwark·Aegis·HeavyFencer처럼 기본 쉴드, 추적자 Pursuer)과
    /// 보스급(최대 체력 2000 이상)은 받지 않는다. Prefab에도 쓸 수 있다(격자 편집기·던전 규칙).
    /// </summary>
    public static bool CanBeElite(EnemyController enemy)
        => enemy != null && enemy.Health != null && !enemy.Health.IsStrongEnemy && !IsBossClass(enemy);

    /// <summary>보스급(체력 SO 최대 체력 &gt;= BossHealthThreshold). 엘리트 체력 배율이 곱해지기 전 값으로 본다.
    /// 추적자(Pursuer)는 체력 3000이지만 강적이다(2026-12-16 사용자) — EnemyHealth.IsStrongEnemy.</summary>
    public static bool IsBossClass(EnemyController enemy)
    {
        var data = enemy != null && enemy.Health != null ? enemy.Health.HealthData : null;
        return data != null && data.maxHP >= BossHealthThreshold && !(enemy.Health is PursuerHealth);
    }

    /// <summary>기본 쉴드를 가진 적(Bulwark·Aegis·Stomper·HeavyFencer 등). Prefab에도 쓸 수 있다(동적 구성의 엘리트 제외 규칙).</summary>
    public static bool HasInnateShield(EnemyController enemy)
    {
        var shield = enemy != null && enemy.Health != null ? enemy.Health.ShieldComponent : null;
        return shield != null && shield.BaseUsesShield;
    }

    /// <summary>EnemyPool.Spawn이 등장 초기화 전에 부른다. None이면 이전 등장의 엘리트 상태를 지운다.</summary>
    public static void Prepare(EnemyController enemy, EliteAffixFlags requested)
    {
        if (enemy == null) return;
        var flags = Effective(enemy, requested);
        var elite = enemy.Elite;
        if (elite == null)
        {
            if (flags == EliteAffixFlags.None) return;
            elite = enemy.gameObject.AddComponent<EnemyEliteAffix>();
            elite.controller = enemy;
            enemy.Elite = elite;
        }
        elite.Configure(flags);
    }

    /// <summary>소유자가 엘리트 적이면 그 공격 배율, 아니면 1.</summary>
    public static float DamageScaleOf(CharacterController2D owner)
        => owner is EnemyController enemy && enemy.Elite != null ? enemy.Elite.DamageScale : 1f;

    /// <summary>엘리트 공격 배율을 한 번만 곱한다(이미 곱한 피해를 하위 탄에 넘겨도 다시 곱하지 않는다).</summary>
    public static void ApplyDamageScale(CharacterController2D owner, ref DamageInfo info)
    {
        if (info.eliteScaled) return;
        float scale = DamageScaleOf(owner);
        if (Mathf.Approximately(scale, 1f)) return;
        info.damage *= scale;
        info.eliteScaled = true;
    }

    public static DamageInfo Scaled(CharacterController2D owner, DamageInfo info)
    {
        ApplyDamageScale(owner, ref info);
        return info;
    }

    private void Configure(EliteAffixFlags flags)
    {
        settings = EliteAffixSettingsSO.Instance;
        CancelWarning();
        Affixes = settings != null ? flags : EliteAffixFlags.None;
        var health = controller != null ? controller.Health : null;
        if (health != null)
        {
            health.SetElite(IsElite, HealthScale);
            if (health.ShieldComponent != null)
                health.ShieldComponent.SetElite(IsElite && Affixes.Has(EliteAffixFlags.Shield), HealthScale);
        }
        healTimer = settings != null ? settings.healFirstDelay : 0f;
        explodeTimer = settings != null ? settings.explodeFirstDelay : 0f;
        bodyResolved = false;
        core = null;
        laidRadius = -1f;
        PlayerInsideField = false;
        Explosions = 0;
        HealZonesDeployed = 0;
        seed = Random.value * 100f;
        if (IsElite)
        {
            EnsureBody();
            EnsureVisuals();
        }
        HideVisuals();
        enabled = IsElite;
    }

    private void OnDisable()
    {
        CancelWarning();
        PlayerInsideField = false;
        HideVisuals();
    }

    private void Update()
    {
        if (!IsElite) return;
        if (!AffixesActive)
        {
            // 브레이크·등장·Wave 전환 정지 중에는 속성이 멈춘다. 경고 중이던 폭발은 거두고 풀린 뒤 곧 다시 경고한다.
            if (IsWarning) CancelWarning();
            PlayerInsideField = false;
            return;
        }
        float dt = Time.deltaTime;
        if (Affixes.Has(EliteAffixFlags.Heal))
        {
            healTimer -= dt;
            if (healTimer <= 0f)
            {
                healTimer = settings.healInterval;
                DeployHealZone();
            }
        }
        if (Affixes.Has(EliteAffixFlags.Explode))
        {
            if (IsWarning)
            {
                warningAge += dt;
                if (warningAge >= settings.explodeWarning) Explode();
            }
            else
            {
                explodeTimer -= dt;
                if (explodeTimer <= 0f) BeginWarning();
            }
        }
        if (Affixes.Has(EliteAffixFlags.Overcharge)) SenseOvercharge();
        else PlayerInsideField = false;
    }

    // ── 속성 동작 ──────────────────────────────────────────────

    private void DeployHealZone()
    {
        // 3판: 놓는 순간의 코어 자리가 중심인 원(반경 max(최소 반경, 오오라 반경 + 범위 여유)). 장판은 그 자리에 남는다.
        Vector2 center = BodyCenter;
        EliteHealZone.Deploy(settings, center, HealZoneRadius);
        HealZonesDeployed++;
        if (SoundManager.Instance != null) SoundManager.Instance.PlaySound(settings.healDeploySound, center);
    }

    private void BeginWarning()
    {
        warningAge = 0f;
        StopWarningSound();
        if (SoundManager.Instance != null && settings.explosionWarningSound != null && settings.explosionWarningSound.clip != null)
            warningLoop = SoundManager.Instance.PlayLoop(settings.explosionWarningSound, BodyCenter, transform);
    }

    private void CancelWarning()
    {
        bool wasWarning = IsWarning;
        warningAge = -1f;
        StopWarningSound();
        if (rangeView != null) rangeView.enabled = false;
        if (rangeOverlay != null) rangeOverlay.enabled = false;
        if (wasWarning) explodeTimer = .5f;
    }

    private void StopWarningSound()
    {
        warningLoop?.Stop();
        warningLoop = null;
    }

    private void Explode()
    {
        warningAge = -1f;
        explodeTimer = settings.explodeInterval;
        StopWarningSound();
        if (rangeView != null) rangeView.enabled = false;
        if (rangeOverlay != null) rangeOverlay.enabled = false;
        Vector2 center = BodyCenter;
        var info = AffixDamage(settings.explodeDamage);
        if (controller.Motor != null)
        {
            EnsureFilter();
            controller.Motor.OverlapAttackCircle(center, settings.explodeRadius, playerFilter, overlaps);
            struck.Clear();
            foreach (var hit in overlaps)
            {
                var player = hit != null ? hit.GetComponentInParent<PlayerHealth>() : null;
                if (player != null && struck.Add(player)) player.TakeDamage(info, center);
            }
        }
        // 지뢰는 offset(위 1.5칸)을 더한 자리에서 터진다. 엘리트는 코어가 폭발 중심이므로 offset 없이 그 자리에 낸다.
        if (FeedbackPlayer.Instance != null) FeedbackPlayer.Instance.PlayExact(settings.explosionFeedback, center, Quaternion.identity);
        Explosions++;
    }

    private void SenseOvercharge()
    {
        Vector2 center = BodyCenter;
        bool inside = false;
        if (controller.Motor != null)
        {
            EnsureFilter();
            controller.Motor.OverlapAttackCircle(center, FieldRadius, playerFilter, overlaps);
            foreach (var hit in overlaps)
                if (hit != null && hit.GetComponentInParent<PlayerHealth>() != null) { inside = true; break; }
        }
        PlayerInsideField = inside;
        EliteOverchargeExposure.Report(this, center, inside);
    }

    internal DamageInfo AffixDamage(float amount) => new DamageInfo
    {
        damage = amount * (settings != null && settings.affixDamageUsesEliteScale ? DamageScale : 1f),
        damageType = DamageType.Normal,
        canStagger = true,
        sourceOwner = controller,
        eliteScaled = true,
    };

    private static void EnsureFilter()
    {
        if (filterReady) return;
        filterReady = true;
        playerFilter = new ContactFilter2D();
        playerFilter.SetLayerMask(LayerMask.GetMask("Player"));
        playerFilter.useTriggers = true;
    }

    // ── 코어·몸통 ─────────────────────────────────────────────

    /// <summary>코어(월드). 오오라·폭발·자기장·회복 장판·방전의 중심. 코어 Transform이 꺼져 있으면 피격 판정 중심.</summary>
    public Vector2 BodyCenter
    {
        get
        {
            EnsureBody();
            if (core != null && core.gameObject.activeInHierarchy) return core.position;
            var hit = HitCollider(controller);
            if (hit != null) return ShapeCenter(hit);
            return controller != null ? (Vector2)controller.transform.position + Vector2.up : (Vector2)transform.position;
        }
    }

    /// <summary>몸통 반경 rb(칸).</summary>
    public float BodyRadius { get { EnsureBody(); return bodyRadius; } }
    /// <summary>오오라 반경(칸) = 몸통 반경 + 오오라 여유.</summary>
    public float AuraRadius => settings != null ? settings.AuraRadius(BodyRadius) : BodyRadius + .25f;
    /// <summary>과전하 자기장 반경(칸).</summary>
    public float FieldRadius => settings != null ? settings.FieldRadius(AuraRadius) : 3.5f;
    /// <summary>회복 장판 반경(칸).</summary>
    public float HealZoneRadius => settings != null ? settings.HealZoneRadius(AuraRadius) : 3f;
    /// <summary>코어 Transform(없으면 null — 피격 판정 중심을 쓴다). 검사용.</summary>
    public Transform Core { get { EnsureBody(); return core; } }

    private void EnsureBody()
    {
        if (bodyResolved || controller == null) return;
        bodyResolved = true;
        var root = controller.transform;
        core = null;
        bodyRadius = 0f;
        if (settings != null && settings.TryGetBody(controller.Poolkey, out var entry))
        {
            if (!string.IsNullOrEmpty(entry.corePath)) core = root.Find(entry.corePath);
            bodyRadius = entry.bodyRadius;
        }
        else core = FindCore(root);
        if (bodyRadius <= 0f)
        {
            var hit = HitCollider(controller);
            Vector2 center = core != null ? (Vector2)core.position : hit != null ? ShapeCenter(hit) : (Vector2)root.position;
            bodyRadius = EstimateBodyRadius(controller, center);
        }
    }

    /// <summary>피격 판정 Collider(EnemyHealth가 있는 오브젝트의 Collider2D). Prefab에도 쓸 수 있다.</summary>
    public static Collider2D HitCollider(EnemyController enemy)
        => enemy != null && enemy.Health != null ? enemy.Health.GetComponent<Collider2D>() : null;

    /// <summary>표에 없는 적의 코어: 켜진 'Core' Transform(계층 순서로 첫째, 조상까지 모두 켜짐). 없으면 null. Prefab에도 쓸 수 있다.</summary>
    public static Transform FindCore(Transform root)
    {
        if (root == null) return null;
        foreach (var node in root.GetComponentsInChildren<Transform>(true))
            if (node != root && node.name == "Core" && ActiveUnder(node, root)) return node;
        return null;
    }

    private static bool ActiveUnder(Transform node, Transform root)
    {
        for (var t = node; t != null; t = t.parent)
        {
            if (!t.gameObject.activeSelf) return false;
            if (t == root) return true;
        }
        return true;
    }

    /// <summary>Collider 모양(물리 동기화와 무관)의 상자 중심(월드).</summary>
    public static Vector2 ShapeCenter(Collider2D collider)
    {
        if (collider == null) return Vector2.zero;
        var t = collider.transform;
        switch (collider)
        {
            case BoxCollider2D _:
            case CircleCollider2D _:
            case CapsuleCollider2D _:
                return t.TransformPoint(collider.offset);
            case PolygonCollider2D polygon when polygon.pathCount > 0:
            {
                Vector2 min = new Vector2(float.MaxValue, float.MaxValue), max = new Vector2(float.MinValue, float.MinValue);
                for (int p = 0; p < polygon.pathCount; p++)
                    foreach (var point in polygon.GetPath(p))
                    {
                        Vector2 world = t.TransformPoint(polygon.offset + point);
                        min = Vector2.Min(min, world);
                        max = Vector2.Max(max, world);
                    }
                return (min + max) * .5f;
            }
            default:
                return collider.bounds.size.sqrMagnitude > 0f ? (Vector2)collider.bounds.center : (Vector2)t.position;
        }
    }

    /// <summary>
    /// 표에 없는 적의 몸통 반경 추정(칸): center에서 피격 판정 모양의 가장 먼 점까지 거리(원 = 중심 거리 + 반지름, 상자·캡슐 = 꼭짓점, 다각형 = 점).
    /// 판정이 곧 몸통인 적에 맞는 값이다. 무기·날개를 덮는 판정이면 크게 나오므로 표에 rb를 넣는다(엘리트 속성 설정 Tool).
    /// </summary>
    public static float EstimateBodyRadius(EnemyController enemy, Vector2 center)
    {
        var hit = HitCollider(enemy);
        if (hit == null) return .6f;
        var t = hit.transform;
        float best = 0f;
        void Reach(Vector2 local) => best = Mathf.Max(best, Vector2.Distance(center, t.TransformPoint(local)));
        switch (hit)
        {
            case CircleCollider2D circle:
            {
                Vector3 s = t.lossyScale;
                float scale = Mathf.Max(Mathf.Abs(s.x), Mathf.Abs(s.y));
                best = Vector2.Distance(center, t.TransformPoint(circle.offset)) + circle.radius * scale;
                break;
            }
            case BoxCollider2D box:
            {
                Vector2 h = box.size * .5f + Vector2.one * box.edgeRadius;
                Reach(box.offset + new Vector2(-h.x, -h.y)); Reach(box.offset + new Vector2(h.x, -h.y));
                Reach(box.offset + new Vector2(-h.x, h.y)); Reach(box.offset + new Vector2(h.x, h.y));
                break;
            }
            case CapsuleCollider2D capsule:
            {
                Vector2 h = capsule.size * .5f;
                Reach(capsule.offset + new Vector2(-h.x, -h.y)); Reach(capsule.offset + new Vector2(h.x, -h.y));
                Reach(capsule.offset + new Vector2(-h.x, h.y)); Reach(capsule.offset + new Vector2(h.x, h.y));
                break;
            }
            case PolygonCollider2D polygon:
                for (int p = 0; p < polygon.pathCount; p++)
                    foreach (var point in polygon.GetPath(p)) Reach(polygon.offset + point);
                break;
            default:
            {
                var bounds = hit.bounds;
                best = Vector2.Distance(center, bounds.center) + bounds.extents.magnitude;
                break;
            }
        }
        return Mathf.Max(.2f, best);
    }

    // ── 외형 ──────────────────────────────────────────────────

    private void EnsureVisuals()
    {
        bool created = false;
        if (auraRoot == null)
        {
            auraRoot = new GameObject("EliteAffixAura").transform;
            auraRoot.SetParent(controller.transform, false);
            created = true;
        }
        var material = settings.auraMaterial;
        if (Affixes.Has(EliteAffixFlags.Overcharge) && overchargeField == null)
        { overchargeField = new EliteAuraQuad("OverchargeField", auraRoot, material, 0, EliteAuraKind.OverchargeField, seed); created = true; }
        if (Affixes.Has(EliteAffixFlags.Explode) && rangeView == null)
        {
            rangeView = MakeRangeSprite("ExplosionRange", auraRoot, settings.rangeSprite, 1);
            rangeOverlay = MakeRangeSprite("WarningOverlay", rangeView.transform, settings.rangeOverlaySprite, 2);
            created = true;
        }
        if (auraBack == null)
        {
            auraBack = new EliteAuraQuad("AuraBack", auraRoot, material, BackOrder, EliteAuraKind.AuraBack, seed);
            auraBack.Sort(BackLayer, BackOrder);
            created = true;
        }
        if (auraFront == null)
        { auraFront = new EliteAuraQuad("AuraFront", auraRoot, material, 4, EliteAuraKind.AuraFront, seed); created = true; }
        // 새 Renderer는 보간 표시(FixedMotionBody)가 다시 모아야 몸과 같은 표시 위치에 그려진다.
        if (created) auraRoot.GetComponentInParent<FixedMotionBody>()?.RefreshGraphics();
    }

    private SpriteRenderer MakeRangeSprite(string name, Transform parent, Sprite sprite, int order)
    {
        var renderer = new GameObject(name).AddComponent<SpriteRenderer>();
        renderer.transform.SetParent(parent, false);
        renderer.sprite = sprite;
        if (settings.rangeMaterial != null) renderer.sharedMaterial = settings.rangeMaterial;
        renderer.sortingLayerName = ParticleLayer;
        renderer.sortingOrder = order;
        AboveDarkness.Include(renderer);
        renderer.enabled = false;
        return renderer;
    }

    // 오오라 앞·뒤층은 코어 중심 같은 원(반경 R)에 켜진 속성을 모두 그린다(셰이더 _Affix 비트). 자기장은 따로 반경 max(최소, R + 여유).
    private void LayoutVisuals(float radius)
    {
        if (auraRoot == null || settings == null) return;
        float half = radius + AuraPad;
        var size = new Vector2(2f * half, 2f * half);
        LayoutAura(auraBack, size, radius);
        LayoutAura(auraFront, size, radius);
        if (overchargeField != null)
        {
            float field = settings.FieldRadius(radius);
            float fieldSize = 2f * (field + .15f);
            overchargeField.Layout(Vector2.zero, new Vector2(fieldSize, fieldSize), Vector2.zero);
            overchargeField.Style(settings.overchargeColor, settings.overchargeDeepColor, settings.auraIntensity, Vector2.one);
            overchargeField.Set(EliteAuraQuad.ParamId, new Vector4(0f, field, 0f, 0f));
        }
    }

    private void LayoutAura(EliteAuraQuad quad, Vector2 size, float radius)
    {
        if (quad == null) return;
        quad.Layout(Vector2.zero, size, Vector2.zero);
        quad.Palette(settings);
        quad.Set(EliteAuraQuad.RadiusId, radius);
        quad.Set(EliteAuraQuad.AffixId, (float)(int)Affixes);
    }

    private void HideVisuals()
    {
        if (auraBack != null) auraBack.Visible = false;
        if (auraFront != null) auraFront.Visible = false;
        if (overchargeField != null) overchargeField.Visible = false;
        if (rangeView != null) rangeView.enabled = false;
        if (rangeOverlay != null) rangeOverlay.enabled = false;
    }

    private void LateUpdate()
    {
        if (!IsElite || auraRoot == null) return;
        bool alive = controller.Health != null && controller.Health.currentHP > 0f;
        bool spawning = EnemyPool.Instance != null && EnemyPool.Instance.IsSpawning(controller);
        if (!alive || spawning || IsConcealed)
        {
            HideVisuals();
            return;
        }
        // 오오라 아래는 코어를 따라가고, 부모 크기·좌우 반전과 관계없이 1 = 1칸, 오른쪽이 +x가 되게 한다.
        var root = controller.transform;
        Vector3 lossy = root.lossyScale;
        auraRoot.localPosition = root.InverseTransformPoint(BodyCenter);
        auraRoot.localRotation = Quaternion.identity;
        auraRoot.localScale = new Vector3(Inverse(lossy.x), Inverse(lossy.y), 1f);

        float radius = AuraRadius;
        if (!Mathf.Approximately(radius, laidRadius) || laidAffixes != Affixes)
        {
            LayoutVisuals(radius);
            laidRadius = radius;
            laidAffixes = Affixes;
        }
        float alpha = AffixesActive ? 1f : .5f;
        // 쉴드 막 밝기(_Progress)·깨짐(_Param.x): 켜짐 = 0.55 + 0.45 × 남은 비율, 소진(브레이크 가능) = 깜빡임, 브레이크 중 = 옅게.
        float strength = 0f, broken = 0f;
        var shield = controller.Health.enemyShieldSystem;
        if (Affixes.Has(EliteAffixFlags.Shield) && shield != null && shield.UsesShield)
        {
            if (shield.CurrentShield > 0f && !shield.IsBreaking)
                strength = .55f + .45f * (shield.MaximumShield > 0f ? Mathf.Clamp01(shield.CurrentShield / shield.MaximumShield) : 0f);
            else
            {
                broken = 1f;
                strength = shield.IsBreaking ? .18f : Random.value < .5f ? .35f : .15f;
            }
        }
        var state = new Vector4(broken, 0f, 0f, 0f);
        float urgency = ExplodeUrgency;
        ShowAura(auraBack, urgency, strength, state, alpha);
        ShowAura(auraFront, urgency, strength, state, alpha);
        if (overchargeField != null)
        {
            overchargeField.Set(EliteAuraQuad.ProgressId, PlayerInsideField ? 1f : 0f);
            Show(overchargeField, Affixes.Has(EliteAffixFlags.Overcharge) && AffixesActive, 1f);
        }
        UpdateRange();
    }

    private static void ShowAura(EliteAuraQuad quad, float urgency, float strength, Vector4 state, float alpha)
    {
        if (quad == null) return;
        quad.Set(EliteAuraQuad.UrgencyId, urgency);
        quad.Set(EliteAuraQuad.ProgressId, strength);
        quad.Set(EliteAuraQuad.ParamId, state);
        Show(quad, true, alpha);
    }

    private static float Inverse(float scale)
    {
        float magnitude = Mathf.Max(.0001f, Mathf.Abs(scale));
        return (scale < 0f ? -1f : 1f) / magnitude;
    }

    private static void Show(EliteAuraQuad quad, bool visible, float alpha)
    {
        quad.Visible = visible;
        if (!visible) return;
        quad.SetAlpha(alpha);
        quad.Apply();
    }

    // StomperLandMine_Triggered와 같은 깜빡임: 0.1667초 주기로 크기 ×1→×1.05→×1, 범위 원 색 빨강(1,0,0)↔노랑(1,1,0).
    // 경고 무늬(WarningOverlay)는 지뢰처럼 범위 원의 자식이라 크기만 따르고 색은 흰색 그대로다.
    private void UpdateRange()
    {
        if (rangeView == null) return;
        bool show = IsWarning && Affixes.Has(EliteAffixFlags.Explode);
        rangeView.enabled = show;
        if (rangeOverlay != null) rangeOverlay.enabled = show;
        if (!show) return;
        float phase = Mathf.Repeat(warningAge, 1f / 6f) * 6f;
        float wave = .5f - .5f * Mathf.Cos(phase * Mathf.PI * 2f);
        float scale = settings.rangeScalePerRadius * settings.explodeRadius * (1f + .05f * wave);
        rangeView.transform.localPosition = Vector3.zero;
        rangeView.transform.localScale = new Vector3(scale, scale, 1f);
        rangeView.color = new Color(1f, wave, 0f, 1f);
        if (rangeOverlay != null) rangeOverlay.color = Color.white;
    }
}
