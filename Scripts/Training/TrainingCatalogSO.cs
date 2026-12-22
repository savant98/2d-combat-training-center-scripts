using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>훈련을 띄우는 시설(2026-12-08 구 로비). 직렬화 값이므로 새 값은 끝에만 더한다.</summary>
public enum TrainingFacility
{
    Lobby,
    OldLobby,
}

/// <summary>
/// 훈련 목록의 원본(2026-11-19 훈련 개편). 목록의 순서가 곧 진행 순서다.
/// - 훈련 메뉴는 여기서 listed 항목을 순서대로 읽고, 아직 열리지 않은 훈련은 목록에 내지 않는다.
/// - 진행 사슬: alwaysAvailable(테스트 훈련)을 뺀 항목들의 순서. 사슬의 첫 항목은 처음부터 열려 있고, 그 뒤는 앞선 과정을 모두 수료하면 열린다.
///   훈련 메뉴에 나오지 않는 항목도 사슬에는 들어간다.
/// - 훈련 필증: 지급 대상 항목의 최초 수료 보상은 certificateCount개. 지급과 기록은 DataManager가 하고, 여기서는 대상인지와 표시 이름·아이콘만 정한다.
/// Resources/Training/TrainingCatalog 에 한 벌만 둔다(WaveRoomRules와 같은 방식). 읽기 전용 데이터이며 실행 중에 바꾸지 않는다.
/// </summary>
[CreateAssetMenu(menuName = "Training/TrainingCatalog", fileName = "TrainingCatalog")]
public sealed class TrainingCatalogSO : ScriptableObject
{
    public const string ResourcePath = "Training/TrainingCatalog";
    public const string DefaultCertificateName = "훈련 필증";

    [Serializable]
    public sealed class Entry
    {
        [Tooltip("기록과 성적 조건의 원본. trainingId가 세이브 키다")]
        public TrainingDefinitionSO definition;
        [Tooltip("이 훈련으로 입장할 때 TrainingRoom에 불러올 WaveData")]
        public WaveDataSO waveData;
        [Tooltip("훈련 메뉴의 제목. 비우면 definition.displayName을 쓴다")]
        public string title;
        [TextArea] public string summary;
        [Tooltip("훈련 메뉴에 나오는가. 끄면 훈련 메뉴에서 선택할 수 없다")]
        public bool listed = true;
        [Tooltip("선행 조건 없이 항상 열려 있는가(테스트 훈련). 진행 사슬에 들어가지 않는다")]
        public bool alwaysAvailable;
        [Tooltip("처음 수료하면 훈련 필증을 주는가")]
        public bool grantsCertificate = true;
        [Min(1), Tooltip("최초 수료 시 지급하는 필증 수")]
        public int certificateCount = 1;
        [Tooltip("훈련을 선택하면 Lobby 엘리베이터를 호출한다")]
        public bool arrivalByElevator;
        [Tooltip("이 훈련을 띄우는 시설. 시설마다 훈련 메뉴의 목록과 진행 사슬이 따로다. 구 로비 훈련은 광차로 입장하고 끝나면 구 로비로 돌아온다")]
        public TrainingFacility facility = TrainingFacility.Lobby;
        [Tooltip("이 훈련으로 들어갈 때 쓸 전환. 비우면 입구의 기본 전환을 쓴다. 정해진 상태에서 시작하는 데모 훈련에 연결한다(예: Stomper 처치 직후)")]
        public RoomTransitionEffectSO arrivalTransition;

        /// <summary>세이브 키. 정의가 비어 있으면 빈 문자열이다.</summary>
        public string TrainingId => definition != null && definition.trainingId != null ? definition.trainingId : "";
        public string Title => !string.IsNullOrEmpty(title) ? title : definition != null ? definition.displayName : "";
    }

    [Tooltip("진행 순서대로 적는다")]
    public Entry[] entries = Array.Empty<Entry>();

    [Tooltip("테스트를 위해 등록한 모든 과정을 바로 선택합니다. 수료 기록·과정 번호·필증은 실제 진행 기준을 따릅니다.")]
    public bool openAllForTesting;

    [Header("Lobby 시설 선행 훈련")]
    public TrainingDefinitionSO upgradeRequiredTraining;
    public TrainingDefinitionSO selfTrainingRequiredTraining;
    public TrainingDefinitionSO checklistRequiredTraining;

    [Header("재화(훈련 필증) 표시")]
    public string certificateName = DefaultCertificateName;
    public Sprite certificateIcon;

    [Header("연속 훈련")]
    public FieldElevatorCar ascentCar;
    public FacilityInteractPoint boardingPoint;
    public UpgradePurchaseDialog boardingDialog;

    public Entry NextCourse(string id) => id switch
    {
        "CombatBasic" => Find("OpticalDefense"),
        "OpticalDefense" => Find("FinalTraining"),
        _ => null
    };

    private static TrainingCatalogSO cached;
    private static bool missingReported;

    // 편집기의 도메인 리로드가 꺼져 있어도 Play마다 다시 읽고, 에셋이 없으면 다시 알린다.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        cached = null;
        missingReported = false;
    }

    /// <summary>Resources의 훈련 목록. 에셋이 없으면 null(한 번만 경고한다).</summary>
    public static TrainingCatalogSO Load()
    {
        if (cached != null) return cached;
        cached = Resources.Load<TrainingCatalogSO>(ResourcePath);
        if (cached == null && !missingReported)
        {
            missingReported = true;
            Debug.LogWarning($"[TrainingCatalog] Resources/{ResourcePath} 에셋이 없습니다. 훈련 목록과 훈련 필증 지급이 동작하지 않습니다.");
        }
        return cached;
    }

    /// <summary>재화의 표시 이름. 목록 에셋이 없거나 이름이 비어 있어도 기본 이름을 돌려준다.</summary>
    public static string CertificateName
    {
        get
        {
            var catalog = Load();
            return catalog != null && !string.IsNullOrEmpty(catalog.certificateName) ? catalog.certificateName : DefaultCertificateName;
        }
    }

    /// <summary>재화 아이콘. 정해지지 않았으면 null(표시하는 쪽은 원래 그림을 그대로 둔다).</summary>
    public static Sprite CertificateIcon
    {
        get
        {
            var catalog = Load();
            return catalog != null ? catalog.certificateIcon : null;
        }
    }

    public int Count => entries != null ? entries.Length : 0;

    /// <summary>순서의 항목. 범위 밖이면 null.</summary>
    public Entry GetEntry(int index) => index >= 0 && index < Count ? entries[index] : null;

    public int IndexOf(string trainingId)
    {
        if (string.IsNullOrEmpty(trainingId)) return -1;
        for (int i = 0; i < Count; i++)
            if (IsValid(entries[i]) && entries[i].definition.trainingId == trainingId) return i;
        return -1;
    }

    public int IndexOf(Entry entry)
    {
        if (entry == null) return -1;
        for (int i = 0; i < Count; i++)
            if (ReferenceEquals(entries[i], entry)) return i;
        return -1;
    }

    /// <summary>trainingId의 항목. 없으면 null.</summary>
    public Entry Find(string trainingId) => GetEntry(IndexOf(trainingId));

    public Entry ElevatorTraining
    {
        get
        {
            for (int i = 0; i < Count; i++)
                if (IsValid(entries[i]) && entries[i].arrivalByElevator) return entries[i];
            return null;
        }
    }

    /// <summary>선택한 WaveData가 엘리베이터로 입장하는 훈련이면 해당 항목을 돌려준다.</summary>
    public Entry FindElevatorTraining(WaveDataSO waveData)
    {
        if (waveData == null) return null;
        for (int i = 0; i < Count; i++)
        {
            var entry = entries[i];
            if (IsValid(entry) && entry.listed && entry.arrivalByElevator && entry.waveData == waveData) return entry;
        }
        return null;
    }

    public bool GrantsCertificate(string trainingId) => CertificateReward(trainingId) > 0;

    /// <summary>최초 수료 보상. 지급 대상이 아니면 0이다.</summary>
    public int CertificateReward(string trainingId)
    {
        var entry = Find(trainingId);
        return entry != null && entry.grantsCertificate ? Mathf.Max(1, entry.certificateCount) : 0;
    }

    /// <summary>
    /// 테스트 전체 개방 또는 상시 항목이면 바로 입장하고, 일반 진행은 앞선 과정을 모두 수료하면 입장한다.
    /// data가 null이면 기록이 없는 것으로 본다.
    /// </summary>
    public bool IsUnlocked(int index, DataManager data)
    {
        var entry = GetEntry(index);
        if (!IsValid(entry)) return false;
        return openAllForTesting || entry.alwaysAvailable || AllProgressionCleared(entry.TrainingId, data);
    }

    public bool IsUnlocked(Entry entry, DataManager data) => IsUnlocked(IndexOf(entry), data);
    public bool IsUnlocked(string trainingId, DataManager data) => IsUnlocked(IndexOf(trainingId), data);

    /// <summary>
    /// 진행 사슬에서 untilTrainingId보다 앞선 훈련을 모두 수료했는가(Lobby 엘리베이터 조건: 전투 훈련 앞의 훈련 전부).
    /// 사슬은 시설마다 따로다: untilTrainingId와 같은 시설의 앞선 훈련만 본다(구 로비 첫 훈련은 Lobby 훈련 수료를 요구하지 않는다 —
    /// 구 로비에 들어가는 것 자체가 Pioneer 처치와 관리자 카드키를 전제로 한다).
    /// untilTrainingId를 비우면 Lobby 사슬 전체를 본다. 목록에 없는 ID이거나 사슬이 비어 있으면 false.
    /// </summary>
    public bool AllProgressionCleared(string untilTrainingId, DataManager data)
    {
        bool whole = string.IsNullOrEmpty(untilTrainingId);
        int end = whole ? Count : IndexOf(untilTrainingId);
        if (end < 0) return false;
        var facility = whole ? TrainingFacility.Lobby : entries[end].facility;
        int chained = 0;
        for (int i = 0; i < end; i++)
        {
            if (!InChain(entries[i]) || entries[i].facility != facility) continue;
            if (!IsCleared(entries[i], data)) return false;
            chained++;
        }
        return chained > 0 || !whole;
    }

    /// <summary>진행 사슬에서 몇 번째 훈련인가(1부터, 시설마다 따로 센다). 사슬에 들지 않는 항목(테스트 훈련)은 0.</summary>
    public int ProgressionNumber(Entry entry)
    {
        int index = IndexOf(entry);
        if (index < 0 || !InChain(entry)) return 0;
        int number = 0;
        for (int i = 0; i <= index; i++)
            if (InChain(entries[i]) && entries[i].facility == entry.facility) number++;
        return number;
    }

    /// <summary>Lobby 훈련 메뉴에 지금 보일 항목을 순서대로 담는다: listed이고, 입장할 WaveData가 있고, 열려 있는 훈련.</summary>
    public void CollectListed(DataManager data, List<Entry> results) => CollectListed(data, results, TrainingFacility.Lobby);

    /// <summary>그 시설의 훈련 메뉴에 지금 보일 항목을 순서대로 담는다: 그 시설 항목 가운데 listed이고, 입장할 WaveData가 있고, 열려 있는 훈련.</summary>
    public void CollectListed(DataManager data, List<Entry> results, TrainingFacility facility)
    {
        if (results == null) return;
        results.Clear();
        for (int i = 0; i < Count; i++)
        {
            var entry = entries[i];
            if (IsValid(entry) && entry.facility == facility && entry.listed && entry.waveData != null && IsUnlocked(i, data)) results.Add(entry);
        }
    }

    /// <summary>이 WaveData로 입장하는 항목. 없으면 null(훈련이 끝나고 돌아갈 시설을 정할 때 쓴다).</summary>
    public Entry FindByWaveData(WaveDataSO waveData)
    {
        if (waveData == null) return null;
        for (int i = 0; i < Count; i++)
            if (IsValid(entries[i]) && entries[i].waveData == waveData) return entries[i];
        return null;
    }

    /// <summary>이 훈련을 수료했는가(통과 이상의 기록이 있는가).</summary>
    public static bool IsCleared(Entry entry, DataManager data) =>
        data != null && IsValid(entry) && DataManager.IsCleared(data.GetTrainingRoomRecord(entry.definition.trainingId));

    // 정의와 trainingId가 있어야 기록을 찾을 수 있다. 비어 있는 항목은 없는 것으로 다룬다.
    private static bool IsValid(Entry entry) =>
        entry != null && entry.definition != null && !string.IsNullOrEmpty(entry.definition.trainingId);

    private static bool InChain(Entry entry) => IsValid(entry) && !entry.alwaysAvailable;
}
