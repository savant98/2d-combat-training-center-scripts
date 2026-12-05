using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>훈련전 점검표 항목의 기능별 분류.</summary>
public enum ChecklistCategory
{
    Firepower = 0,
    Survival = 1,
    Tactics = 2,
}

/// <summary>
/// 훈련전 점검표 항목과 재화 '훈련 메달' 표시 정보의 원본.
/// Resources/Training/PreTrainingChecklistCatalog 에 한 벌만 둔다(TrainingCatalogSO와 같은 방식).
/// 각 항목은 훈련 메달로 영구 잠금 해제한 뒤, 다시 훈련 메달을 투입해 체크박스 활성화(해제 시 전액 환불)한다.
/// 훈련 시작 시 TrainingRunTracker가 현재 체크 항목을 읽어 이번 훈련의 전투 효과를 구성한다.
/// </summary>
[CreateAssetMenu(menuName = "Training/PreTrainingChecklistCatalog", fileName = "PreTrainingChecklistCatalog")]
public sealed class PreTrainingChecklistCatalogSO : ScriptableObject
{
    public const string ResourcePath = "Training/PreTrainingChecklistCatalog";
    public const string DefaultMedalName = "훈련 메달";
    public const int DefaultInitialTestMedals = 999;

    [Serializable]
    public sealed class Entry
    {
        [Tooltip("세이브와 게임플레이 조회에 쓰는 고정 식별자")]
        public string id;
        [Tooltip("군사 점검표 관리 코드(예: CHK-A1)")]
        public string code;
        [Tooltip("점검표 기능별 분리 구역")]
        public ChecklistCategory category;
        [Tooltip("점검표에 표시할 항목 이름")]
        public string displayName;
        [TextArea, Tooltip("체크 활성화 시 적용될 훈련 효과 설명")]
        public string description;
        [Tooltip("상세 화면에 표시할 군사 점검 비고")]
        public string militaryNote;
        [Min(0), Tooltip("영구 잠금 해제에 필요한 훈련 메달 수")]
        public int unlockCost = 20;
        [Min(0), Tooltip("체크박스 활성화에 투입하는 훈련 메달 수(체크 해제 시 전액 환불)")]
        public int equipCost = 25;
    }

    [Header("재화(훈련 메달) 표시")]
    public string medalName = DefaultMedalName;
    public Sprite medalIcon;

    [Header("테스트 초기 지급")]
    [Tooltip("초기화되지 않은 세이브에 훈련 메달을 1회 테스트 지급한다.")]
    public bool grantInitialTestMedals = true;
    [Min(0), Tooltip("최초 1회 지급할 테스트용 훈련 메달 수")]
    public int initialTestMedals = DefaultInitialTestMedals;

    [Header("전투 보상 연출")]
    [SerializeField] private PlayerDeathTransitionSO reviveTransition;
    [SerializeField] private FeedbackDataSO reviveFeedback;
    [SerializeField] private FeedbackDataSO warriorRewardFeedback;
    internal PlayerDeathTransitionSO ReviveTransition => reviveTransition;
    internal FeedbackDataSO ReviveFeedback => reviveFeedback;
    internal FeedbackDataSO WarriorRewardFeedback => warriorRewardFeedback;

    [Header("점검표 항목 목록")]
    public Entry[] entries = Array.Empty<Entry>();

    private static PreTrainingChecklistCatalogSO cached;
    private static bool missingReported;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        cached = null;
        missingReported = false;
    }

    /// <summary>Resources의 점검표 목록. 에셋이 없으면 null(한 번만 경고한다).</summary>
    public static PreTrainingChecklistCatalogSO Load()
    {
        if (cached != null) return cached;
        cached = Resources.Load<PreTrainingChecklistCatalogSO>(ResourcePath);
        if (cached == null && !missingReported)
        {
            missingReported = true;
            Debug.LogWarning($"[PreTrainingChecklistCatalog] Resources/{ResourcePath} 에셋이 없습니다.");
        }
        return cached;
    }

    public static string MedalName
    {
        get
        {
            var catalog = Load();
            return catalog != null && !string.IsNullOrEmpty(catalog.medalName) ? catalog.medalName : DefaultMedalName;
        }
    }

    public static Sprite MedalIcon
    {
        get
        {
            var catalog = Load();
            return catalog != null ? catalog.medalIcon : null;
        }
    }

    public static int InitialTestMedals
    {
        get
        {
            var catalog = Load();
            if (catalog == null) return DefaultInitialTestMedals;
            return catalog.grantInitialTestMedals ? Mathf.Max(0, catalog.initialTestMedals) : 0;
        }
    }

    public static bool ShouldGrantInitialTestMedals
    {
        get
        {
            var catalog = Load();
            return catalog == null || catalog.grantInitialTestMedals;
        }
    }

    public int Count => entries != null ? entries.Length : 0;

    public Entry GetEntry(int index) => index >= 0 && index < Count ? entries[index] : null;

    public Entry Find(string id)
    {
        if (string.IsNullOrEmpty(id) || entries == null) return null;
        for (int i = 0; i < entries.Length; i++)
            if (entries[i] != null && entries[i].id == id) return entries[i];
        return null;
    }

    /// <summary>같은 기능 분류 안에서 바로 위에 위치한 선행 항목을 반환한다. 해당 분류의 최상단 항목이면 null.</summary>
    public Entry GetPrerequisiteEntry(string id)
    {
        if (string.IsNullOrEmpty(id) || entries == null) return null;
        Entry target = Find(id);
        if (target == null) return null;
        Entry previousSameCategory = null;
        for (int i = 0; i < entries.Length; i++)
        {
            var e = entries[i];
            if (e == null || e.category != target.category) continue;
            if (e.id == id) return previousSameCategory;
            previousSameCategory = e;
        }
        return null;
    }

    /// <summary>점검표 목록에 표시될 수 있는가(각 분류의 최상단 항목이거나 바로 위 선행 항목이 잠금 해제되었을 때만 표시).</summary>
    public bool IsItemRevealed(string id, DataManager data)
    {
        var prereq = GetPrerequisiteEntry(id);
        if (prereq == null) return true;
        return data != null && data.IsChecklistUnlocked(prereq.id);
    }

    /// <summary>index 항목이 해당 기능 분류의 첫 번째 항목인가.</summary>
    public bool IsFirstInCategory(int index)
    {
        var e = GetEntry(index);
        if (e == null) return false;
        for (int i = index - 1; i >= 0; i--)
        {
            var prev = GetEntry(i);
            if (prev != null && prev.category == e.category) return false;
        }
        return true;
    }

    public static string CategoryLabel(ChecklistCategory category) => category switch
    {
        ChecklistCategory.Firepower => "화력 및 무장 점검",
        ChecklistCategory.Survival => "생존 및 위생 점검",
        ChecklistCategory.Tactics => "전술 및 보급 점검",
        _ => "기타 점검",
    };

    public static string CategoryCode(ChecklistCategory category) => category switch
    {
        ChecklistCategory.Firepower => "SEC-01",
        ChecklistCategory.Survival => "SEC-02",
        ChecklistCategory.Tactics => "SEC-03",
        _ => "SEC-00",
    };

    public static string CategoryRoman(ChecklistCategory category) => category switch
    {
        ChecklistCategory.Firepower => "Ⅰ",
        ChecklistCategory.Survival => "Ⅱ",
        ChecklistCategory.Tactics => "Ⅲ",
        _ => "·",
    };

    /// <summary>기본 훈련전 점검표 12개 항목(요청 10개 + 군사훈련 추가 2개)을 생성한다.</summary>
    public static Entry[] CreateDefaultEntries() => new[]
    {
        // Ⅰ. 화력 및 무장 점검
        new Entry
        {
            id = TrainingChecklistEffects.ForwardUnsupported,
            code = "CHK-A1",
            category = ChecklistCategory.Firepower,
            displayName = "전진무의탁",
            description = "일반 공격 피해량 10% 증가",
            militaryNote = "검열 기준: 무의탁 사격·근접 기본 자세 유지",
            unlockCost = 15,
            equipCost = 20,
        },
        new Entry
        {
            id = TrainingChecklistEffects.CrewServedFire,
            code = "CHK-A2",
            category = ChecklistCategory.Firepower,
            displayName = "공용화기 사격",
            description = "기어스킬 피해량 10% 증가",
            militaryNote = "검열 기준: 화력 집중 운용 및 기어 출력 교정",
            unlockCost = 20,
            equipCost = 25,
        },
        new Entry
        {
            id = TrainingChecklistEffects.ZeroingCheck,
            code = "CHK-A3",
            category = ChecklistCategory.Firepower,
            displayName = "영점 사격 완료",
            description = "적 방어 게이지(쉴드) 피해량 15% 증가",
            militaryNote = "검열 기준: 표적 탄착군 정렬 및 장갑 파쇄 조준",
            unlockCost = 20,
            equipCost = 30,
        },
        new Entry
        {
            id = TrainingChecklistEffects.CommandInspection,
            code = "CHK-A4",
            category = ChecklistCategory.Firepower,
            displayName = "전투장비지휘검열",
            description = "훈련 시작 시 근거리, 원거리 장비의 3티어 기술을 저장함",
            militaryNote = "검열 기준: 주·보조 무장 최고 출력 모듈 사전 장전",
            unlockCost = 35,
            equipCost = 45,
        },

        // Ⅱ. 생존 및 위생 점검
        new Entry
        {
            id = TrainingChecklistEffects.PersonalGearCheck,
            code = "CHK-B1",
            category = ChecklistCategory.Survival,
            displayName = "개인 장구류 점검",
            description = "기본 체력 30 증가",
            militaryNote = "검열 기준: 방탄판·결속구·보호대 체결 상태 확인",
            unlockCost = 15,
            equipCost = 20,
        },
        new Entry
        {
            id = TrainingChecklistEffects.CombatRationReady,
            code = "CHK-B2",
            category = ChecklistCategory.Survival,
            displayName = "즉각취식형 전투식량 구비",
            description = "회복 능력 성능 25% 증가",
            militaryNote = "검열 기준: 비상 열량 보급품 휴대 및 즉각 섭취 가능 여부",
            unlockCost = 20,
            equipCost = 25,
        },
        new Entry
        {
            id = TrainingChecklistEffects.StealthDiscipline,
            code = "CHK-B3",
            category = ChecklistCategory.Survival,
            displayName = "기도비닉 유지",
            description = "공격하지 않고 방을 통과할 시 체력 100% 회복",
            militaryNote = "검열 기준: 비전투 기동 구간 은밀 통과 및 체력 재정비",
            unlockCost = 25,
            equipCost = 30,
        },
        new Entry
        {
            id = TrainingChecklistEffects.ReevaluationRevive,
            code = "CHK-B4",
            category = ChecklistCategory.Survival,
            displayName = "성과 미달자 재평가",
            description = TrainingChecklistEffects.ReviveDescription,
            militaryNote = "검열 기준: 전투 불능 시 긴급 소생 프로토콜 1회 허가",
            unlockCost = 40,
            equipCost = 50,
        },

        // Ⅲ. 전술 및 보급 점검
        new Entry
        {
            id = TrainingChecklistEffects.CanteenFullCheck,
            code = "CHK-C1",
            category = ChecklistCategory.Tactics,
            displayName = "수통 충만 확인",
            description = "훈련 시작 시 스킬 게이지를 전부 채움",
            militaryNote = "검열 기준: 출격 직전 전투 에너지 및 수통 만충 확인",
            unlockCost = 20,
            equipCost = 25,
        },
        new Entry
        {
            id = TrainingChecklistEffects.FieldForaging,
            code = "CHK-C2",
            category = ChecklistCategory.Tactics,
            displayName = "식량 현지 조달",
            description = TrainingChecklistEffects.ForagingDescription,
            militaryNote = "검열 기준: 전장 잔해 속 가용 보급품 식별 및 즉시 회수",
            unlockCost = 25,
            equipCost = 30,
        },
        new Entry
        {
            id = TrainingChecklistEffects.FullPackMarch,
            code = "CHK-C3",
            category = ChecklistCategory.Tactics,
            displayName = "완전군장 행군 단련",
            description = "돌진(대시) 재사용 대기시간 15% 감소",
            militaryNote = "검열 기준: 고중량 기동 훈련 이수 및 기동 회복력 확인",
            unlockCost = 25,
            equipCost = 30,
        },
        new Entry
        {
            id = TrainingChecklistEffects.SpecialWarriorReward,
            code = "CHK-C4",
            category = ChecklistCategory.Tactics,
            displayName = "특급 전사 포상",
            description = TrainingChecklistEffects.WarriorDescription,
            militaryNote = "검열 기준: 무피격 고화력 교전 성과에 대한 현장 포상 적용",
            unlockCost = 35,
            equipCost = 45,
        },
    };
}
