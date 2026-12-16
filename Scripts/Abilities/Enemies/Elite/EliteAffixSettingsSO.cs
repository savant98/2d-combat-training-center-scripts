using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 엘리트 적 속성의 공통 수치·외형·소리(2026-12-14, 웹 시안에서 사용자가 승인한 값). 실행 중에는 Resources에서 한 번 읽는다.
/// 모든 적에 같은 수치를 쓴다(엘리트 여부와 속성 조합은 Wave 배치·동적 구성 규칙이 정한다). 편집은 Tools/Enemy/엘리트 속성 설정에서 한다.
/// 2026-12-15 3판: 오오라·폭발·자기장·회복 장판의 중심은 코어, 크기는 적별 몸통 반경(bodies 표)으로 잡는다.
/// </summary>
[CreateAssetMenu(fileName = "EliteAffixSettings", menuName = "Enemy/Elite Affix Settings")]
public sealed class EliteAffixSettingsSO : ScriptableObject
{
    public const string ResourcePath = "Enemies/EliteAffixSettings";

    [Serializable]
    public struct TierScale
    {
        [Min(0.01f)] public float health;
        [Min(0f)] public float damage;
        public TierScale(float health, float damage) { this.health = health; this.damage = damage; }
    }

    /// <summary>
    /// 적 하나의 오오라 기준(3판). 코어 = 오오라·폭발·자기장·회복 장판의 중심, 몸통 반경 rb = 코어에서 몸통 외곽(무기·날개·다리 제외)까지 가장 먼 거리.
    /// 피격 판정과는 따로다(2026-12-15 사용자 — 오오라는 보이는 요소).
    /// </summary>
    [Serializable]
    public struct BodyEntry
    {
        [Tooltip("적 Prefab.")]
        public EnemyController prefab;
        [Tooltip("오오라 중심 Transform 경로(Prefab 루트 기준, 예: FacingObject/Model/Frame/Core). 비었거나 꺼져 있으면 피격 판정 중심을 쓴다.")]
        public string corePath;
        [Tooltip("몸통 반경 rb(칸). 오오라 반경 = rb + 오오라 여유.")]
        [Min(0.05f)] public float bodyRadius;
    }

    [Header("티어 배율 (켜진 속성 중 가장 높은 티어 기준)")]
    [Tooltip("0 = 티어 1(자가치유) … 3 = 티어 4(과전하).")]
    public TierScale[] tiers =
    {
        new TierScale(1.8f, 1.25f), new TierScale(1.8f, 1.25f), new TierScale(2.2f, 1.4f), new TierScale(2.6f, 1.5f),
    };
    [Tooltip("폭발·과전하 피해에도 엘리트 공격 배율을 곱한다.")]
    public bool affixDamageUsesEliteScale = true;

    [Header("자가치유 — 주기적으로 코어 자리에 원형 회복 장판")]
    [Min(0f)] public float healFirstDelay = 2f;
    [Min(0.1f)] public float healInterval = 8f;
    [Min(0.1f)] public float healDuration = 4f;
    [Tooltip("회복 장판 최소 반경(칸). 실제 반경 = max(이 값, 오오라 반경 + 범위 여유). 원이 피격 판정에 닿은 적(공중 포함)을 치유한다.")]
    [Min(0.1f)] public float healRadius = 3f;
    [Min(0.05f)] public float healTickInterval = 0.5f;
    [Tooltip("틱마다 대상 최대 체력의 비율(0.025 = 2.5%).")]
    [Range(0f, 1f)] public float healPercent = 0.025f;
    public SoundOptions healDeploySound;
    public SoundOptions healPulseSound;

    [Header("폭발 — StomperLandMine 마지막 폭발과 같은 범위 표시·폭발(코어 중심)")]
    [Min(0f)] public float explodeFirstDelay = 3f;
    [Min(0.1f)] public float explodeInterval = 6f;
    [Min(0.05f)] public float explodeWarning = 1f;
    [Tooltip("폭발 반경(칸). 2026-12-16 사용자 요청으로 지뢰(2.5)보다 조금 넓은 3. 범위 표시는 이 반경에 맞춰 커진다.")]
    [Min(0.1f)] public float explodeRadius = 3f;
    [Min(0f)] public float explodeDamage = 20f;
    public FeedbackDataSO explosionFeedback;
    public SoundOptions explosionWarningSound;
    [Tooltip("지뢰 DetectinModule과 같은 Sprite(Icon_MapRange1).")]
    public Sprite rangeSprite;
    [Tooltip("지뢰 WarningOverlay와 같은 Sprite(조준 무늬).")]
    public Sprite rangeOverlaySprite;
    [Tooltip("지뢰 범위 표시와 같은 Material(Sprite-Lit-Default).")]
    public Material rangeMaterial;
    [Tooltip("반경 1칸당 범위 표시 크기(지뢰: 반경 2.5 ↔ 크기 2).")]
    [Min(0.01f)] public float rangeScalePerRadius = 0.8f;

    [Header("과전하 — 코어 주위 자기장, 겹쳐도 플레이어 타이머는 하나")]
    [Tooltip("자기장 최소 반경(칸). 실제 반경 = max(이 값, 오오라 반경 + 범위 여유).")]
    [Min(0.1f)] public float overchargeRadius = 3.5f;
    [Tooltip("자기장 안에 이만큼(초) 누적되면 방전한다.")]
    [Min(0.05f)] public float overchargeThreshold = 1.5f;
    [Tooltip("모든 자기장 밖에서 초당 줄어드는 누적(초).")]
    [Min(0f)] public float overchargeDecay = 1f;
    [Min(0f)] public float overchargeDamage = 12f;
    [Tooltip("방전 직후 다시 방전할 수 없는 시간(초).")]
    [Min(0f)] public float overchargeCooldown = 0.15f;
    public SoundOptions overchargeLoopSound;
    public SoundOptions overchargeZapSound;

    [Header("오오라 — 코어 중심, 반경 = 몸통 반경 + 여유(3판)")]
    public Material auraMaterial;
    [Tooltip("오오라 반경 = 몸통 반경 rb + 이 값(칸).")]
    [Min(0f)] public float auraMargin = 0.25f;
    [Tooltip("회복 장판·과전하 자기장이 오오라보다 커야 하는 최소 여유(칸). 큰 적도 장판·자기장이 몸 밖으로 나오게 한다.")]
    [Min(0f)] public float fieldPadding = 0.5f;
    public Color healColor = new Color32(0x52, 0xff, 0x8f, 0xff);
    public Color healDeepColor = new Color32(0x10, 0xb9, 0x57, 0xff);
    public Color shieldColor = new Color32(0x5f, 0xe8, 0xff, 0xff);
    public Color shieldDeepColor = new Color32(0x15, 0x97, 0xcc, 0xff);
    public Color explodeColor = new Color32(0xff, 0x8a, 0x2b, 0xff);
    public Color explodeDeepColor = new Color32(0xff, 0x3b, 0x00, 0xff);
    public Color overchargeColor = new Color32(0xbb, 0x82, 0xff, 0xff);
    public Color overchargeDeepColor = new Color32(0x7b, 0x2c, 0xff, 0xff);
    [Tooltip("오오라 전체 밝기(가산 혼합 — Bloom으로 번진다).")]
    [Min(0f)] public float auraIntensity = 1.3f;

    [Header("적별 몸통 (오오라 기준 — 피격 판정과 따로)")]
    [Tooltip("표에 없는 적은 활성 Core Transform(없으면 피격 판정 중심)을 코어로, 피격 판정 모양을 몸통으로 추정한다.")]
    public BodyEntry[] bodies = Array.Empty<BodyEntry>();

    private static EliteAffixSettingsSO instance;
    private static bool loaded;
    private Dictionary<EnemyController, int> bodyIndex;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetCache() { instance = null; loaded = false; }

    private void OnValidate() => bodyIndex = null;

    /// <summary>Resources의 설정. 없으면 null(엘리트 속성이 붙지 않는다).</summary>
    public static EliteAffixSettingsSO Instance
    {
        get
        {
            if (!loaded || instance == null)
            {
                loaded = true;
                instance = Resources.Load<EliteAffixSettingsSO>(ResourcePath);
            }
            return instance;
        }
    }

    public TierScale TierAt(int tier)
    {
        if (tiers == null || tiers.Length == 0 || tier <= 0) return new TierScale(1f, 1f);
        return tiers[Mathf.Clamp(tier - 1, 0, tiers.Length - 1)];
    }

    /// <summary>적 Prefab의 몸통 표 항목. 없으면 false.</summary>
    public bool TryGetBody(EnemyController prefab, out BodyEntry entry)
    {
        entry = default;
        if (prefab == null || bodies == null) return false;
        if (bodyIndex == null)
        {
            bodyIndex = new Dictionary<EnemyController, int>();
            for (int i = 0; i < bodies.Length; i++)
                if (bodies[i].prefab != null && !bodyIndex.ContainsKey(bodies[i].prefab)) bodyIndex.Add(bodies[i].prefab, i);
        }
        if (!bodyIndex.TryGetValue(prefab, out int index) || index >= bodies.Length) return false;
        entry = bodies[index];
        return entry.prefab == prefab;
    }

    /// <summary>편집기에서 표를 바꾼 뒤 부른다(찾기 표 다시 만들기).</summary>
    public void InvalidateBodies() => bodyIndex = null;

    /// <summary>오오라 반경(칸) = 몸통 반경 + 오오라 여유.</summary>
    public float AuraRadius(float bodyRadius) => Mathf.Max(.05f, bodyRadius) + auraMargin;
    /// <summary>회복 장판 반경(칸) = max(최소 반경, 오오라 반경 + 범위 여유).</summary>
    public float HealZoneRadius(float auraRadius) => Mathf.Max(healRadius, auraRadius + fieldPadding);
    /// <summary>과전하 자기장 반경(칸) = max(최소 반경, 오오라 반경 + 범위 여유).</summary>
    public float FieldRadius(float auraRadius) => Mathf.Max(overchargeRadius, auraRadius + fieldPadding);

    public Color ColorOf(EliteAffixFlags affix) => affix switch
    {
        EliteAffixFlags.Heal => healColor,
        EliteAffixFlags.Shield => shieldColor,
        EliteAffixFlags.Explode => explodeColor,
        _ => overchargeColor,
    };

    public Color DeepColorOf(EliteAffixFlags affix) => affix switch
    {
        EliteAffixFlags.Heal => healDeepColor,
        EliteAffixFlags.Shield => shieldDeepColor,
        EliteAffixFlags.Explode => explodeDeepColor,
        _ => overchargeDeepColor,
    };
}
