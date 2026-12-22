using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEngine;
using UnityEngine.SceneManagement;

#region [1] 통합 데이터 모델 정의 (SaveData 구조)

/// <summary>
/// 세이브 슬롯 하나의 진행 기록. 사용자 환경 설정(OptionSettings)은 슬롯과 무관하게 GlobalSaveData에 둔다.
/// </summary>
///

[Serializable]
public class SaveData
{
    // Lobby 안내를 모두 마친 onboardingStep 값. 진행 중인 단계는 이보다 작은 값을 쓴다.
    public const int OnboardingDone = 99;

    internal const int IndependentArmamentUnlocksVersion = 3;
    // 해머 4단계 기술(지면 폭발)을 3단계와 나누어 따로 해금하는 버전.
    internal const int GroundExplosionVersion = 4;
    public int version = GroundExplosionVersion;

    // 게임 최초 시작 여부. 새 슬롯은 true로 만들어지고, Nightmare 도입부를 마치고 Lobby에 도착하면 false가 된다.
    public bool isFirstStart = true;

    // 이전 저장 파일은 값이 없어도 현역(0)으로 읽힌다.
    public GameDifficulty difficulty;

    // Lobby 도착 뒤의 안내(단말기 메일 확인 → 훈련 메뉴) 진행 단계.
    public int onboardingStep;

    // 마지막으로 저장한 시각(UTC, ISO 8601)과 누적 플레이 시간(초). 세이브 선택 화면이 표시한다.
    public string lastPlayedUtc = "";
    public float playTimeSeconds;

    // 재화 '훈련 필증'(2026-11-19 훈련 개편). 훈련을 처음 수료(통과 이상)하면 과정별 보상을 받고 업그레이드 시설에서 쓴다.
    // 옛 세이브의 Gold는 읽지 않고 버린다(JsonUtility는 클래스에 없는 키를 무시한다).
    public int trainingCertificates;

    // 필증을 이미 준 훈련(trainingId). 같은 훈련을 다시 수료해도 또 주지 않는다. 옛 세이브에는 없어 빈 목록으로 읽힌다.
    public List<string> certifiedTrainings = new List<string>();
    public List<string> bonusCertifiedTrainings = new List<string>();

    // 실제 등장 연출이 끝나 만난 적입니다. 이전 저장 파일은 비어 있는 도감으로 읽습니다.
    public List<string> encounteredEnemies = new List<string>();

    // 훈련장 관련 클리어 및 베스트 기록 정보 리스트
    public List<TrainingRoomSaveData> trainingRoomRecords = new List<TrainingRoomSaveData>();

    // 무기 해금 및 업그레이드 정보 리스트
    public List<WeaponSaveData> weaponRecords = new List<WeaponSaveData>();

    // 이미 끝난 게임 이벤트(시설 해금 등)의 이름. GameEventManager가 읽고 쓴다. 옛 세이브에는 없어 빈 목록으로 읽힌다.
    public List<string> completedEvents = new List<string>();

    // 무장 자리(Player_Weapon_Data의 weaponSets 번호, 0 = 근접, 1 = 원거리)마다 장착한 무장의 armamentId(2026-11-18).
    // 비어 있거나 모르는 값이면 그 자리의 기본 무장을 쓴다. 옛 세이브에는 없어 빈 목록으로 읽힌다.
    public List<string> equippedArmaments = new List<string>();
    public List<string> equippedSecondaryWeapons = new List<string>();

    // 훈련 필증으로 해금한 기술(weaponName)과 무장(armamentId)(2026-11-20 훈련 개편). 기본 해금 항목은 남기지 않는다(ArmamentUnlockCatalogSO).
    // 비용 0 시절의 옛 해금 기록(weaponRecords의 isUnlocked)과는 별개다. 옛 세이브에는 없어 빈 목록으로 읽힌다.
    public List<string> certificateUnlockedWeapons = new List<string>();
    public List<string> certificateUnlockedArmaments = new List<string>();

    // 재화 훈련 메달과 훈련전 점검표 상태(2026-12-05).
    // 점검표 항목은 훈련 메달로 영구 잠금 해제한 뒤, 별도의 훈련 메달을 투입해 체크박스 활성화(해제 시 전액 환불)한다.
    public int trainingMedals;
    public int combatPasses;
    public bool trainingMedalsInitialized;
    public List<string> unlockedChecklistItems = new List<string>();
    public List<string> checkedChecklistItems = new List<string>();
}

/// <summary>
/// 슬롯과 무관하게 한 벌만 두는 데이터(settings.json)
/// </summary>
[Serializable]
public class GlobalSaveData
{
    public int version = 1;
    public OptionSettings options = new OptionSettings();

    // 마지막으로 고른 슬롯(0부터, 없으면 -1). 타이틀을 거치지 않고 게임 Scene을 바로 여는 편집기 실행이 이 슬롯을 이어서 쓴다.
    public int lastSlot = -1;

    // 슬롯 기능 이전의 단일 세이브(player_save_data.json)를 확인했는지. 한 번만 옮긴다.
    public bool legacyChecked;
}

/// <summary>
/// 세이브 선택 화면이 한 칸을 그리는 데 필요한 요약. 파일을 읽기만 하고 현재 슬롯을 바꾸지 않는다.
/// </summary>
public struct SaveSlotSummary
{
    public int slot;
    public bool exists;        // 세이브 파일이 있는가
    public bool corrupted;     // 파일은 있으나 읽지 못했는가(고를 수 없고 지울 수만 있다)
    public bool isFirstStart;
    public int certificates;   // 세이브에 저장된 훈련 필증 수. 필증이 생기기 전 세이브의 소급분은 게임 안에서 받고 저장한 뒤부터 들어간다
    public float playTimeSeconds;
    public DateTime lastPlayedLocal;   // 기록이 없으면 DateTime.MinValue
    public TrainingRoomSaveData[] trainingRecords;

    /// <summary>수료한 훈련의 기록만 돌려준다. 없으면 null.</summary>
    public TrainingRoomSaveData FindCleared(string trainingId)
    {
        if (trainingRecords == null || string.IsNullOrEmpty(trainingId)) return null;
        foreach (var record in trainingRecords)
            if (record != null && record.trainingId == trainingId && DataManager.IsCleared(record)) return record;
        return null;
    }
}

/// <summary>
/// 훈련장 개별 방의 기록 데이터
/// </summary>
[Serializable]
public class TrainingRoomSaveData
{
    public string trainingId;

    public int bestHitCount = int.MaxValue;
    public float bestTimeSeconds = float.MaxValue;
    public Grade bestGrade = Grade.Poor;
}

/// <summary>
/// 개별 무기의 해금 및 성장 데이터
/// </summary>
[Serializable]
public class WeaponSaveData
{
    public string weaponId;
    public bool isUnlocked;
    public bool isLeftNodeUpgraded;
    public bool isRightNodeUpgraded;
}

#endregion

#region [2] DataManager 구현 (매니저 클래스)
public class DataManager : MonoBehaviour
{
    public const int SlotCount = 4;
    private const string TitleSceneName = "TitleScene";
    private const string SettingsFileName = "settings.json";
    private const string LegacyFileName = "player_save_data.json";

    // 검증 도구가 사용자의 실제 세이브를 건드리지 않도록 저장 폴더를 바꾼다. 비어 있으면 persistentDataPath를 쓴다.
    // 편집기의 도메인 리로드가 꺼져 있으면 값이 남으므로, 쓴 도구가 끝날 때 null로 되돌린다.
    public static string DirectoryOverride;

    private static DataManager instance;
    public static DataManager Instance
    {
        get
        {
            if (instance == null)
            {
                instance = FindFirstObjectByType<DataManager>();
                if (instance == null)
                {
                    GameObject go = new GameObject("DataManager");
                    instance = go.AddComponent<DataManager>();
                    DontDestroyOnLoad(go);
                }
            }
            return instance;
        }
    }
    public OptionSettings Options
    {
        get
        {
            EnsureSettingsLoaded();
            return global.options;
        }
    }

    internal static GameDifficulty SlotDifficulty =>
        instance != null && instance.HasSelectedSlot ? instance.CurrentSaveData.difficulty : GameDifficulty.ActiveDuty;

    /// <summary>훈련 중에는 시작할 때 확정한 난이도를, 그 외에는 슬롯에 저장된 난이도를 적용한다.</summary>
    public static GameDifficulty Difficulty
    {
        get
        {
            var tracker = TrainingRunTracker.Instance;
            return tracker != null && tracker.IsRunActive ? tracker.RunDifficulty : SlotDifficulty;
        }
    }

    /// <summary>현재 슬롯의 새 난이도가 저장된 뒤 기준표에 알린다.</summary>
    public static event Action DifficultyChanged;

    public bool SaveDifficulty(GameDifficulty difficulty)
    {
        if (!HasSelectedSlot) return false;
        difficulty = DifficultyRules.Normalize(difficulty);
        var previous = CurrentSaveData.difficulty;
        if (difficulty == previous) return true;
        if (TrainingRunTracker.IsTrainingInProgress) return false;

        CurrentSaveData.difficulty = difficulty;
        if (!TrySaveGame())
        {
            CurrentSaveData.difficulty = previous;
            return false;
        }
        DifficultyChanged?.Invoke();
        return true;
    }

    public bool SaveOptions(OptionSettings options)
    {
        var previous = Options;
        global.options = options.Copy();
        if (TrySaveGlobal()) return true;
        global.options = previous;
        return false;
    }

    // 슬롯과 무관한 데이터(환경 설정, 마지막 슬롯)
    private GlobalSaveData global = new GlobalSaveData();
    private string saveDirectory;
    private string settingsFilePath;

    // 현재 슬롯의 파일 경로. 슬롯을 고르기 전에는 null이고 SaveGame은 아무것도 쓰지 않는다.
    private string slotFilePath;

    /// <summary>현재 고른 슬롯(0부터). 고르기 전에는 -1이다.</summary>
    public int CurrentSlot { get; private set; } = -1;
    public bool HasSelectedSlot => CurrentSlot >= 0;

    // 게임 내부 시스템(UI, 플레이어 등)에서 실시간으로 읽고 쓸 데이터 원본
    // 슬롯을 고르기 전(타이틀)에는 저장되지 않는 빈 데이터다.
    public SaveData CurrentSaveData { get; private set; } = new SaveData();

    // 런타임 중 고속 조회를 위한 딕셔너리 캐시 레이어 (JsonUtility 직렬화 한계 극복)
    private Dictionary<string, WeaponSaveData> weaponCache = new Dictionary<string, WeaponSaveData>();
    private Dictionary<string, TrainingRoomSaveData> trainingCache = new Dictionary<string, TrainingRoomSaveData>();

    // 슬롯 기능 이전의 단일 세이브 파일 구조(읽기 전용). 옛 재화(Gold)는 훈련 필증으로 바뀌어 읽지 않는다.
    [Serializable]
    private class LegacySaveData
    {
        public OptionSettings options;
        public bool trainingNoticeSigned;
        public List<TrainingRoomSaveData> trainingRoomRecords;
        public List<WeaponSaveData> weaponRecords;
    }

    private void Awake()
    {
        if (instance != null && instance != this)
        {
            Destroy(gameObject);
            return;
        }
        instance = this;
        DontDestroyOnLoad(gameObject);

        EnsureSettingsLoaded();
        GenerateCache();
    }

    // 타이틀을 거치지 않고 게임 Scene이 바로 열리면(편집기에서 MainScene을 Play, 검증 도구) 마지막 슬롯을 이어서 쓴다.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void SelectSlotWhenTitleSkipped()
    {
        if (SceneManager.GetActiveScene().name == TitleSceneName) return;
        if (!Instance.HasSelectedSlot) Instance.SelectFallbackSlot();
    }

    // 플레이 시간은 여기에 모으고 세이브에는 값만 옮긴다(프레임마다 float에 바로 더하면 몇 시간 뒤부터 더하는 값이 반올림으로 줄어든다).
    private double playTime;
    private float writtenPlayTime = -1f;

    private void Update()
    {
        if (!HasSelectedSlot) return;
        // 슬롯을 바꿨거나 세이브를 다시 읽었으면 그 세이브의 값에서 이어 센다.
        if (CurrentSaveData.playTimeSeconds != writtenPlayTime) playTime = CurrentSaveData.playTimeSeconds;
        // 멈춰 있던 편집기가 한 번에 넘겨주는 긴 프레임은 플레이 시간으로 세지 않는다.
        playTime += Mathf.Min(Time.unscaledDeltaTime, 0.25f);
        writtenPlayTime = CurrentSaveData.playTimeSeconds = (float)playTime;
    }

    // 게임을 끌 때 마지막 접속 시각과 플레이 시간을 남긴다.
    // 저장할 일이 없던 접속(훈련을 수료하지 않고 끈 경우)도 세이브 선택 화면의 "마지막 접속"·"플레이"에 반영된다.
    private void OnApplicationQuit()
    {
        if (instance == this && HasSelectedSlot) TrySaveGame();
    }

    /// <summary>
    /// 현재 슬롯의 런타임 데이터를 JSON 파일로 파일에 영구 저장
    /// </summary>
    public void SaveGame() => TrySaveGame();

    private bool TrySaveGame()
    {
        // 슬롯을 고르기 전(타이틀)에는 진행 기록을 쓰지 않는다.
        if (!HasSelectedSlot || string.IsNullOrEmpty(slotFilePath)) return false;

        string previousPlayed = CurrentSaveData.lastPlayedUtc;
        try
        {
            // 저장하기 직전에, 캐시(Dictionary)에 있는 최신 데이터들을 파일 저장용 리스트(List) 동기화
            SyncCacheToList();
            CurrentSaveData.lastPlayedUtc = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);

            string json = JsonUtility.ToJson(CurrentSaveData, true); // true 옵션으로 JSON을 가독성 좋게 정렬
            WriteAtomic(slotFilePath, json);
            Debug.Log($"[DataManager] 데이터 저장 완료: {slotFilePath}");
            return true;
        }
        catch (Exception e)
        {
            CurrentSaveData.lastPlayedUtc = previousPlayed;
            Debug.LogError($"[DataManager] 데이터 저장 실패: {e.Message}");
            return false;
        }
    }

    private bool TrySaveGlobal()
    {
        try
        {
            WriteAtomic(settingsFilePath, JsonUtility.ToJson(global, true));
            Debug.Log($"[DataManager] 데이터 저장 완료: {settingsFilePath}");
            return true;
        }
        catch (Exception e)
        {
            Debug.LogError($"[DataManager] 환경 설정 저장 실패: {e.Message}");
            return false;
        }
    }

    // Windows에서 교체 대상이 잠깐 사용 중이면 두 파일이 모두 남은 경우에만 한 번 더 시도한다.
    // 원본을 삭제하거나 덮어쓰지 않는다. 잠금이 계속되면 기존 저장 실패 처리로 전달한다.
    private static void ReplaceExisting(string temporaryPath, string path)
    {
        try
        {
            File.Replace(temporaryPath, path, null);
        }
        catch (IOException error) when (IsTransientReplaceError(error) && File.Exists(temporaryPath) && File.Exists(path))
        {
            System.Threading.Thread.Sleep(1);
            File.Replace(temporaryPath, path, null);
        }
    }

    private static bool IsTransientReplaceError(IOException error)
    {
        const int sharingViolation = 32, lockViolation = 33, unableToRemoveReplaced = 1175;
        int code = error.HResult & 0xffff;
        return Path.DirectorySeparatorChar == '\\' &&
            (code == sharingViolation || code == lockViolation || code == unableToRemoveReplaced);
    }

    // 쓰는 도중 꺼져도 기존 파일이 깨지지 않도록 임시 파일에 쓴 뒤 바꿔 끼운다.
    private static void WriteAtomic(string path, string json, bool replaceExisting = true)
    {
        string temporaryPath = replaceExisting ? path + ".tmp" : path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temporaryPath, json);
            if (replaceExisting && File.Exists(path)) ReplaceExisting(temporaryPath, path);
            else File.Move(temporaryPath, path);
        }
        finally
        {
            if (!replaceExisting) File.Delete(temporaryPath);
        }
    }

    /// <summary>
    /// 환경 설정과, 고른 슬롯이 있으면 그 슬롯의 진행 기록을 JSON 파일로부터 다시 불러옴
    /// </summary>
    public void LoadGame()
    {
        LoadGlobal();

        if (HasSelectedSlot)
        {
            SaveData data = File.Exists(slotFilePath) ? ReadSlot(slotFilePath) : null;
            if (data == null) Debug.LogError("[DataManager] 데이터 로드 실패 (데이터 강제 초기화)");
            CurrentSaveData = data ?? new SaveData();
        }

        // 파일에서 불러온 리스트 데이터를 런타임 검색 효율을 위해 딕셔너리 캐시로 복사
        GenerateCache();
    }

    // 타이틀이나 MainScene의 Awake 순서와 관계없이 입력과 화면 설정에 저장값을 제공한다.
    private void EnsureSettingsLoaded()
    {
        if (string.IsNullOrEmpty(settingsFilePath)) LoadGlobal();
    }

    private void LoadGlobal()
    {
        if (string.IsNullOrEmpty(settingsFilePath))
        {
            saveDirectory = string.IsNullOrEmpty(DirectoryOverride) ? Application.persistentDataPath : DirectoryOverride;
            Directory.CreateDirectory(saveDirectory);
            settingsFilePath = Path.Combine(saveDirectory, SettingsFileName);
        }

        global = null;
        bool settingsExisted = File.Exists(settingsFilePath);
        try
        {
            if (settingsExisted)
                global = JsonUtility.FromJson<GlobalSaveData>(File.ReadAllText(settingsFilePath));
        }
        catch (Exception e)
        {
            Debug.LogError($"[DataManager] 환경 설정 로드 실패 (기본값 사용): {e.Message}");
        }

        global ??= new GlobalSaveData();
        global.options ??= new OptionSettings();
        global.options.Sanitize();
        if (!IsValidSlot(global.lastSlot)) global.lastSlot = -1;
        if (!global.legacyChecked) MigrateLegacySave(!settingsExisted);
    }

    // 슬롯 기능 이전의 단일 세이브를 한 번만 옮긴다: 환경 설정은 settings.json으로, 진행 기록은 비어 있는 1번 슬롯으로.
    // 원본 파일은 지우지 않는다(같은 PC에서 이전 버전을 함께 실행할 수 있다).
    // takeOptions: 환경 설정 파일이 아직 없을 때만 옛 세이브의 환경 설정을 가져온다(다시 시도하는 실행에서 그 사이 바꾼 설정을 덮지 않는다).
    private void MigrateLegacySave(bool takeOptions)
    {
        // 파일을 읽거나 쓰지 못했으면(다른 프로그램이 잡고 있는 경우 등) 확인을 끝내지 않고 다음 실행 때 다시 옮긴다. 원본은 그대로 있다.
        // 파일의 내용이 잘못된 경우는 다시 해도 같으므로 확인을 끝낸다.
        bool finished = true;
        string legacyPath = Path.Combine(saveDirectory, LegacyFileName);
        try
        {
            if (File.Exists(legacyPath))
            {
                var legacy = JsonUtility.FromJson<LegacySaveData>(File.ReadAllText(legacyPath));
                if (legacy != null)
                {
                    if (takeOptions && legacy.options != null)
                    {
                        global.options = legacy.options;
                        global.options.Sanitize();
                    }

                    bool hasProgress = legacy.trainingNoticeSigned
                        || (legacy.trainingRoomRecords != null && legacy.trainingRoomRecords.Count > 0)
                        || (legacy.weaponRecords != null && legacy.weaponRecords.Count > 0);
                    string target = SlotPath(0);
                    if (hasProgress && !File.Exists(target))
                    {
                        var migrated = new SaveData
                        {
                            // 이미 플레이하던 기록이므로 도입부와 Lobby 안내를 다시 강제하지 않는다.
                            isFirstStart = false,
                            onboardingStep = SaveData.OnboardingDone,
                            lastPlayedUtc = File.GetLastWriteTimeUtc(legacyPath).ToString("o", CultureInfo.InvariantCulture),
                            trainingRoomRecords = legacy.trainingRoomRecords ?? new List<TrainingRoomSaveData>(),
                            weaponRecords = legacy.weaponRecords ?? new List<WeaponSaveData>(),
                        };
                        WriteAtomic(target, JsonUtility.ToJson(migrated, true));
                        Debug.Log($"[DataManager] 이전 세이브를 1번 슬롯으로 옮겼습니다: {target}");
                    }
                }
            }
        }
        catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
        {
            finished = false;
            Debug.LogError($"[DataManager] 이전 세이브 옮기기 실패(다음 실행 때 다시 시도): {e.Message}");
        }
        catch (Exception e)
        {
            Debug.LogError($"[DataManager] 이전 세이브 옮기기 실패: {e.Message}");
        }

        global.legacyChecked = finished;
        TrySaveGlobal();
    }

    /// <summary>
    /// 현재 슬롯의 세이브 데이터를 완전히 포맷팅 (새 게임 시작 시 활용). 환경 설정은 슬롯과 따로 저장되므로 그대로다.
    /// </summary>
    public void ResetSaveData()
    {
        CurrentSaveData = new SaveData();
        GenerateCache();
        SaveGame();
        Debug.Log("[DataManager] 세이브 데이터가 초기화 되었습니다.");
    }

    #region 세이브 슬롯

    public static bool IsValidSlot(int slot) => slot >= 0 && slot < SlotCount;

    private string SlotPath(int slot) => Path.Combine(saveDirectory, $"save_slot_{slot + 1}.json");

    /// <summary>세이브 파일이 하나라도 있는가. 타이틀이 최초 실행 연출을 재생할지 정할 때 쓴다.</summary>
    public bool HasAnySave
    {
        get
        {
            for (int i = 0; i < SlotCount; i++)
                if (File.Exists(SlotPath(i))) return true;
            return false;
        }
    }

    /// <summary>수료 기록인가. 실패 때 만들어지는 초기 기록(최댓값 그대로)은 수료가 아니다.</summary>
    public static bool IsCleared(TrainingRoomSaveData record) =>
        record != null && record.bestHitCount >= 0 && record.bestHitCount != int.MaxValue
        && record.bestTimeSeconds >= 0f && record.bestTimeSeconds != float.MaxValue
        && !float.IsNaN(record.bestTimeSeconds) && !float.IsInfinity(record.bestTimeSeconds);

    /// <summary>세이브 선택 화면용 요약. 현재 슬롯은 메모리의 값을, 다른 슬롯은 파일을 읽어 만든다.</summary>
    public SaveSlotSummary GetSlotSummary(int slot)
    {
        var summary = new SaveSlotSummary { slot = slot, trainingRecords = Array.Empty<TrainingRoomSaveData>() };
        if (!IsValidSlot(slot)) return summary;

        SaveData data;
        if (slot == CurrentSlot)
        {
            SyncCacheToList();
            data = CurrentSaveData;
            summary.exists = true;
        }
        else
        {
            string path = SlotPath(slot);
            if (!File.Exists(path)) return summary;
            summary.exists = true;
            data = ReadSlot(path);
            if (data == null)
            {
                summary.corrupted = true;
                return summary;
            }
        }

        summary.isFirstStart = data.isFirstStart;
        summary.certificates = data.trainingCertificates;
        summary.playTimeSeconds = data.playTimeSeconds;
        summary.trainingRecords = data.trainingRoomRecords.ToArray();
        if (DateTime.TryParse(data.lastPlayedUtc, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out DateTime played))
            summary.lastPlayedLocal = played.ToLocalTime();
        return summary;
    }

    /// <summary>타이틀을 건너뛸 때 슬롯을 연다. 비어 있으면 현역으로 만든다.</summary>
    public bool SelectSlot(int slot)
    {
        if (!IsValidSlot(slot)) return false;
        return File.Exists(SlotPath(slot)) ? OpenSlot(slot) : CreateSlot(slot, GameDifficulty.ActiveDuty);
    }

    /// <summary>저장된 진행 기록을 연다. 읽지 못하면 현재 슬롯을 유지한다.</summary>
    public bool OpenSlot(int slot)
    {
        if (!IsValidSlot(slot)) return false;
        string path = SlotPath(slot);
        if (!File.Exists(path)) return false;
        var data = ReadSlot(path);
        if (data == null) return false;
        ActivateSlot(slot, path, data);
        return true;
    }

    /// <summary>빈 슬롯에 선택한 난이도를 저장한 다음 현재 슬롯으로 연다.</summary>
    public bool CreateSlot(int slot, GameDifficulty difficulty)
    {
        if (!IsValidSlot(slot) || slot == CurrentSlot) return false;
        string path = SlotPath(slot);
        if (File.Exists(path)) return false;

        var data = new SaveData
        {
            difficulty = DifficultyRules.Normalize(difficulty),
            lastPlayedUtc = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture),
        };
        try
        {
            WriteAtomic(path, JsonUtility.ToJson(data, true), replaceExisting: false);
        }
        catch (Exception e)
        {
            Debug.LogError($"[DataManager] 세이브 생성 실패: {e.Message}");
            return false;
        }

        ActivateSlot(slot, path, data);
        return true;
    }

    private void ActivateSlot(int slot, string path, SaveData data)
    {
        // 다른 슬롯으로 넘어가기 전에 고르던 슬롯의 변경을 남긴다.
        if (HasSelectedSlot && CurrentSlot != slot) TrySaveGame();

        CurrentSlot = slot;
        slotFilePath = path;
        CurrentSaveData = data;
        GenerateCache();

        if (global.lastSlot != slot)
        {
            global.lastSlot = slot;
            TrySaveGlobal();
        }
    }

    /// <summary>슬롯의 세이브 파일을 지운다. 지금 고른 슬롯이면 선택도 푼다.</summary>
    public bool DeleteSlot(int slot)
    {
        if (!IsValidSlot(slot)) return false;

        try
        {
            string path = SlotPath(slot);
            if (File.Exists(path)) File.Delete(path);
            if (File.Exists(path + ".tmp")) File.Delete(path + ".tmp");
        }
        catch (Exception e)
        {
            Debug.LogError($"[DataManager] 세이브 삭제 실패: {e.Message}");
            return false;
        }

        if (slot == CurrentSlot) ReleaseSlot();
        if (global.lastSlot == slot)
        {
            global.lastSlot = -1;
            TrySaveGlobal();
        }
        return true;
    }

    /// <summary>Nightmare 도입부를 마치고 Lobby에 도착했다. 다음 접속부터는 Lobby에서 시작한다.</summary>
    public void CompleteFirstStart()
    {
        if (!HasSelectedSlot || !CurrentSaveData.isFirstStart) return;
        CurrentSaveData.isFirstStart = false;
        SaveGame();
    }

    /// <summary>Lobby 안내의 진행 단계를 남긴다. 같은 값이면 저장하지 않는다.</summary>
    public void SetOnboardingStep(int step)
    {
        if (!HasSelectedSlot || CurrentSaveData.onboardingStep == step) return;
        CurrentSaveData.onboardingStep = step;
        SaveGame();
    }

    /// <summary>게임 이벤트(GameEventManager의 이벤트 이름)가 이미 끝났는가.</summary>
    public bool HasCompletedEvent(string id) =>
        HasSelectedSlot && !string.IsNullOrEmpty(id) && CurrentSaveData.completedEvents != null && CurrentSaveData.completedEvents.Contains(id);

    /// <summary>게임 이벤트를 끝난 것으로 남기고 저장한다. 이미 있으면 저장하지 않는다.</summary>
    public void CompleteEvent(string id)
    {
        if (!HasSelectedSlot || string.IsNullOrEmpty(id)) return;
        CurrentSaveData.completedEvents ??= new List<string>();
        if (CurrentSaveData.completedEvents.Contains(id)) return;
        CurrentSaveData.completedEvents.Add(id);
        SaveGame();
    }

    /// <summary>무장 자리(weaponSets 번호)에 장착한 무장의 armamentId. 기록이 없으면 빈 문자열이다(그 자리의 기본 무장을 쓴다).</summary>
    public string GetEquippedArmament(int setIndex)
    {
        var list = CurrentSaveData != null ? CurrentSaveData.equippedArmaments : null;
        if (list == null || setIndex < 0 || setIndex >= list.Count) return "";
        return list[setIndex] ?? "";
    }

    /// <summary>무장 자리에 장착한 무장을 남기고 저장한다. 같은 값이면 저장하지 않는다. 슬롯을 고르기 전에는 남기지 않는다.</summary>
    public void SetEquippedArmament(int setIndex, string armamentId)
    {
        if (!HasSelectedSlot || setIndex < 0) return;
        armamentId ??= "";
        CurrentSaveData.equippedArmaments ??= new List<string>();
        var list = CurrentSaveData.equippedArmaments;
        while (list.Count <= setIndex) list.Add("");
        if (list[setIndex] == armamentId) return;
        list[setIndex] = armamentId;
        SaveGame();
    }

    public string GetEquippedSecondaryWeapon(int setIndex)
    {
        var list = CurrentSaveData != null ? CurrentSaveData.equippedSecondaryWeapons : null;
        return list != null && setIndex >= 0 && setIndex < list.Count ? list[setIndex] ?? "" : "";
    }
    public void SetEquippedSecondaryWeapon(int setIndex, string weaponName)
    {
        if (!HasSelectedSlot || setIndex < 0) return;
        CurrentSaveData.equippedSecondaryWeapons ??= new List<string>();
        var list = CurrentSaveData.equippedSecondaryWeapons;
        while (list.Count <= setIndex) list.Add("");
        if (list[setIndex] == weaponName) return;
        list[setIndex] = weaponName;
        SaveGame();
    }

    private void ReleaseSlot()
    {
        CurrentSlot = -1;
        slotFilePath = null;
        CurrentSaveData = new SaveData();
        GenerateCache();
    }

    // 마지막 슬롯 → 가장 앞의 세이브 → 비어 있는 첫 슬롯을 새로 만든다.
    // 타이틀을 건너뛴 편집기 실행이므로 새로 만든 세이브에는 도입부와 Lobby 안내를 걸지 않는다.
    private void SelectFallbackSlot()
    {
        if (IsValidSlot(global.lastSlot) && File.Exists(SlotPath(global.lastSlot)) && SelectSlot(global.lastSlot)) return;

        for (int i = 0; i < SlotCount; i++)
            if (File.Exists(SlotPath(i)) && SelectSlot(i)) return;

        for (int i = 0; i < SlotCount; i++)
        {
            if (File.Exists(SlotPath(i))) continue; // 읽지 못한 파일은 덮어쓰지 않는다
            if (!SelectSlot(i)) continue;
            CurrentSaveData.isFirstStart = false;
            CurrentSaveData.onboardingStep = SaveData.OnboardingDone;
            TrySaveGame();
            return;
        }
    }

    private static SaveData ReadSlot(string path)
    {
        try
        {
            SaveData data = JsonUtility.FromJson<SaveData>(File.ReadAllText(path));
            if (data == null) return null;
            data.weaponRecords ??= new List<WeaponSaveData>();
            data.trainingRoomRecords ??= new List<TrainingRoomSaveData>();
            data.certifiedTrainings ??= new List<string>();
            data.completedEvents ??= new List<string>();
            data.equippedArmaments ??= new List<string>();
            data.certificateUnlockedWeapons ??= new List<string>();
            data.certificateUnlockedArmaments ??= new List<string>();
            data.unlockedChecklistItems ??= new List<string>();
            data.checkedChecklistItems ??= new List<string>();
            data.difficulty = DifficultyRules.Normalize(data.difficulty);
            MigrateArmamentUnlocks(data);
            data.lastPlayedUtc ??= "";
            return data;
        }
        catch (Exception e)
        {
            // 읽지 못한 파일은 세이브 선택 화면이 '읽을 수 없는 세이브'로 보여 주고 지울 수 있게 한다.
            Debug.LogWarning($"[DataManager] 세이브 로드 실패: {path} ({e.Message})");
            return null;
        }
    }

    private static void MigrateArmamentUnlocks(SaveData data)
    {
        if (data.version >= SaveData.GroundExplosionVersion) return;

        var weapons = data.certificateUnlockedWeapons;
        void AddWeapon(string key)
        {
            if (!weapons.Contains(key)) weapons.Add(key);
        }
        // 옛 수량의 보상을 이미 받은 훈련은 늘어난 차액만 한 번 보충한다. 아직 받지 않은 훈련은 수료할 때 새 수량을 받는다.
        void AddRewardDifference(string trainingId, int difference)
        {
            if (data.certifiedTrainings.Contains(trainingId) && data.bonusCertifiedTrainings?.Contains(trainingId) == true)
                data.trainingCertificates += difference;
        }

        if (data.version < SaveData.IndependentArmamentUnlocksVersion)
        {
            // 개별 해금으로 바뀌기 전에 무장이나 라이플 묶음으로 얻었던 기술을 같은 저장 키로 보존한다.
            if (weapons.Contains("머신건 장착")) AddWeapon("IncendiaryMount");
            if (data.certificateUnlockedArmaments.Contains("Sword"))
            {
                AddWeapon("SwordWave");
                AddWeapon("일격필살");
            }
            if (data.certificateUnlockedArmaments.Contains("Railgun"))
            {
                AddWeapon("별창 발사");
                AddWeapon("파괴 광선");
            }
            AddRewardDifference("OnboardingCombined", 4);
        }

        // 지면 폭발은 지면 평탄화를 끝까지 충전한 형태였다. 지면 평탄화를 얻은 세이브에서는 그대로 쓸 수 있게 한다.
        if (weapons.Contains("지면 평탄화")) AddWeapon("HammerGroundExplosion");
        // 업그레이드 시설이 열리는 시점에 모든 항목을 해금할 수 있도록 기초 교전 훈련의 보상이 3개에서 12개로 늘었다.
        AddRewardDifference("OnboardingCombat", 9);

        data.version = SaveData.GroundExplosionVersion;
    }

    #endregion

    #region 내부 동기화 유틸리티 (JsonUtility 보완용)

    private void GenerateCache()
    {
        CurrentSaveData ??= new SaveData();
        CurrentSaveData.certifiedTrainings ??= new List<string>();
        CurrentSaveData.weaponRecords ??= new List<WeaponSaveData>();
        CurrentSaveData.trainingRoomRecords ??= new List<TrainingRoomSaveData>();
        CurrentSaveData.equippedArmaments ??= new List<string>();
        CurrentSaveData.certificateUnlockedWeapons ??= new List<string>();
        CurrentSaveData.certificateUnlockedArmaments ??= new List<string>();
        CurrentSaveData.unlockedChecklistItems ??= new List<string>();
        CurrentSaveData.checkedChecklistItems ??= new List<string>();
        weaponCache.Clear();
        foreach (var data in CurrentSaveData.weaponRecords)
        {
            if (!string.IsNullOrEmpty(data.weaponId))
                weaponCache[data.weaponId] = data;
        }

        trainingCache.Clear();
        foreach (var data in CurrentSaveData.trainingRoomRecords)
        {
            if (!string.IsNullOrEmpty(data.trainingId))
                trainingCache[data.trainingId] = data;
        }

        // 세이브를 새로 읽었다. 필증 소급분은 필증을 처음 읽거나 쓸 때 확인한다(EnsureCertificateBackfill).
        certificateBackfillPending = true;
    }

    private void SyncCacheToList()
    {
        CurrentSaveData.weaponRecords.Clear();
        CurrentSaveData.weaponRecords.AddRange(weaponCache.Values);

        CurrentSaveData.trainingRoomRecords.Clear();
        CurrentSaveData.trainingRoomRecords.AddRange(trainingCache.Values);
    }

    #endregion

    #region 외부 시스템 접근용 API (인터페이스)

    // =========================
    // [1] 무기 데이터 제어 API
    // =========================

    /// <summary>
    /// 무기의 해금 상태를 즉시 반환 (딕셔너리 검색)
    /// </summary>
    public bool IsWeaponUnlocked(string weaponId)
    {
        if (weaponCache.TryGetValue(weaponId, out var data))
        {
            return data.isUnlocked;
        }
        return false; // 데이터 없으면 잠금 상태가 기본
    }

    /// <summary>
    /// 무기의 특정 노드의 업그레이드 여부 반환
    /// </summary>
    public bool IsWeaponNodeUpgraded(string weaponId, bool isRightNode)
    {
        if (weaponCache.TryGetValue(weaponId, out var data))
        {
            return isRightNode ? data.isRightNodeUpgraded : data.isLeftNodeUpgraded;
        }
        return false;
    }

    /// <summary>
    /// 무기를 해금 또는 잠금 상태로 강제 변경
    /// </summary>
    public void SetWeaponUnlockState(string weaponId, bool isUnlocked)
    {
        if (!weaponCache.TryGetValue(weaponId, out var data))
        {
            data = new WeaponSaveData { weaponId = weaponId, isUnlocked = isUnlocked, isLeftNodeUpgraded = false, isRightNodeUpgraded = false };
            weaponCache[weaponId] = data;
        }
        else
        {
            data.isUnlocked = isUnlocked;
        }

        SaveGame();
    }

    /// <summary>
    /// 무기의 특정 노드 업그레이드 상태를 변경
    /// </summary>
    public void SetWeaponNodeUpgradeState(string weaponId, bool isRightNode, bool state)
    {
        if (weaponCache.TryGetValue(weaponId, out var data))
        {
            if (isRightNode)
                data.isRightNodeUpgraded = state;
            else
                data.isLeftNodeUpgraded = state;

            SaveGame();
        }
    }

    // ==========================
    // [2] 훈련장 데이터 제어 API
    // ==========================

    /// <summary>
    /// 특정 훈련장의 기록 정보를 반환
    /// </summary>
    public TrainingRoomSaveData GetTrainingRoomRecord(string trainingId)
    {
        if (trainingCache.TryGetValue(trainingId, out var data))
        {
            return data;
        }
        return null;
    }

    /// <summary>
    /// 훈련장 클리어 시 기록 갱신 및 파일 저장
    /// </summary>
    public void UpdateTrainingRecord(RunResult result)
    {
        if (!trainingCache.TryGetValue(result.trainingId, out var data))
        {
            data = new TrainingRoomSaveData { trainingId = result.trainingId };
            trainingCache[result.trainingId] = data;
        }

        if (!result.cleared)
            return; // 실패는 저장 안함 (원하면 제거 가능)

        // 최소 피격
        if (result.hitCount < data.bestHitCount)
            data.bestHitCount = result.hitCount;

        // 최소 시간
        if (result.timeSeconds < data.bestTimeSeconds)
            data.bestTimeSeconds = result.timeSeconds;

        // 최고 성적
        if (GradeRank(result.grade) > GradeRank(data.bestGrade))
            data.bestGrade = result.grade;

        SaveGame(); // 기록 갱신 및 저장
    }
    private int GradeRank(Grade grade) => grade switch
    {
        Grade.Flawless => 4,
        Grade.Excellent => 3,
        Grade.Pass => 2,
        Grade.Poor => 1,
        _ => 0
    };

    // ==========================
    // [3] 훈련 필증(재화) API
    // ==========================

    // 지금 세이브에 줄 필증 소급분을 아직 확인하지 않았는가. 세이브를 새로 읽을 때마다 켜진다(GenerateCache).
    private bool certificateBackfillPending;

    /// <summary>보유한 훈련 필증 수.</summary>
    public int TrainingCertificates
    {
        get
        {
            EnsureCertificateBackfill();
            return CurrentSaveData != null ? CurrentSaveData.trainingCertificates : 0;
        }
    }

    // 휴대용 단말기(InventoryTerminalMenu)의 재화 칸이 읽는 호환용 이름이다. 훈련 필증 수를 돌려준다. 단말기 개편 때 삭제한다.
    public int CurrentGold => TrainingCertificates;

    public bool HasEncounteredEnemy(string enemyId) =>
        HasSelectedSlot && !string.IsNullOrEmpty(enemyId) && CurrentSaveData?.encounteredEnemies?.Contains(enemyId) == true;

    public void RecordEnemyEncounter(string enemyId)
    {
        if (!HasSelectedSlot || CurrentSaveData == null || string.IsNullOrEmpty(enemyId)) return;
        CurrentSaveData.encounteredEnemies ??= new List<string>();
        if (CurrentSaveData.encounteredEnemies.Contains(enemyId)) return;
        CurrentSaveData.encounteredEnemies.Add(enemyId);
        SaveGame();
    }

    /// <summary>이 훈련의 필증을 이미 받았는가.</summary>
    public bool HasTrainingCertificate(string trainingId)
    {
        EnsureCertificateBackfill();
        return !string.IsNullOrEmpty(trainingId) && CurrentSaveData != null && CurrentSaveData.certifiedTrainings != null
            && CurrentSaveData.certifiedTrainings.Contains(trainingId);
    }

    public bool TryAwardTrainingCertificate(string trainingId) => AwardTrainingCertificates(trainingId) > 0;

    /// <summary>처음 수료한 훈련의 보상을 지급하고 실제 지급 수량을 돌려준다.</summary>
    public int AwardTrainingCertificates(string trainingId)
    {
        if (CurrentSaveData == null || string.IsNullOrEmpty(trainingId) || HasTrainingCertificate(trainingId)) return 0;
        int reward = TrainingCatalogSO.Load()?.CertificateReward(trainingId) ?? 0;
        if (reward == 0) return 0;

        AddCertificateReward(trainingId, reward, alreadyGranted: false);
        SaveGame();
        Debug.Log($"[DataManager] 훈련 필증 지급: {trainingId} +{reward} (잔액 {CurrentSaveData.trainingCertificates})");
        return reward;
    }

    /// <summary>필증을 쓰고 저장한다. 모자라면 쓰지 않고 false.</summary>
    public bool TrySpendCertificates(int amount)
    {
        EnsureCertificateBackfill();
        if (CurrentSaveData == null || amount < 0 || CurrentSaveData.trainingCertificates < amount) return false;
        if (amount == 0) return true;
        CurrentSaveData.trainingCertificates -= amount;
        SaveGame();
        return true;
    }

    // 필증이 생기기 전의 세이브: 수료 기록은 있는데 지급 기록이 없는 훈련(훈련 목록의 지급 대상만)의 필증을 한 번 준다.
    // 지급 기록이 함께 남아 다시 읽어도 늘지 않고, 파일에는 다음 저장 때 남는다.
    // 세이브를 읽는 자리(타이틀의 세이브 요약, 슬롯 선택)가 아니라 필증을 처음 읽거나 쓰기 직전에 한다. 소급에 필요한 훈련 목록은
    // 모든 훈련의 WaveData를 참조하므로, 타이틀에서 불러오면 그 에셋들이 진행 표시 없이 한꺼번에 읽힌다. 줄 것이 없으면 목록을 불러오지 않는다.
    private void EnsureCertificateBackfill()
    {
        if (!certificateBackfillPending) return;
        certificateBackfillPending = false;
        if (CurrentSaveData == null) return;

        CurrentSaveData.certifiedTrainings ??= new List<string>();
        TrainingCatalogSO catalog = null;
        foreach (var record in trainingCache.Values)
        {
            if (!IsCleared(record)) continue;
            bool alreadyGranted = CurrentSaveData.certifiedTrainings.Contains(record.trainingId);
            if (alreadyGranted && CurrentSaveData.bonusCertifiedTrainings?.Contains(record.trainingId) == true) continue;
            catalog ??= TrainingCatalogSO.Load();
            if (catalog == null) return;

            int reward = catalog.CertificateReward(record.trainingId);
            if (reward > (alreadyGranted ? 1 : 0)) AddCertificateReward(record.trainingId, reward, alreadyGranted);
        }
    }

    private void AddCertificateReward(string trainingId, int reward, bool alreadyGranted)
    {
        CurrentSaveData.certifiedTrainings ??= new List<string>();
        if (!alreadyGranted) CurrentSaveData.certifiedTrainings.Add(trainingId);
        // 기존 세이브에는 최초 보상 1개를 지급한 기록이 있으므로 늘어난 수량만 한 번 보충한다.
        if (reward > 1)
        {
            CurrentSaveData.bonusCertifiedTrainings ??= new List<string>();
            CurrentSaveData.bonusCertifiedTrainings.Add(trainingId);
        }
        CurrentSaveData.trainingCertificates += reward - (alreadyGranted ? 1 : 0);
    }

    // ==========================
    // [4] 무장 해금(훈련 필증) API
    // ==========================

    /// <summary>훈련 필증으로 해금한 기록이 있는가(Weapon = weaponName, Armament = armamentId). 기본 해금 여부는 ArmamentUnlocks가 판단한다.</summary>
    public bool HasCertificateUnlock(ArmamentUnlockKind kind, string key)
    {
        if (string.IsNullOrEmpty(key) || CurrentSaveData == null) return false;
        var list = kind == ArmamentUnlockKind.Weapon ? CurrentSaveData.certificateUnlockedWeapons : CurrentSaveData.certificateUnlockedArmaments;
        return list != null && list.Contains(key);
    }

    /// <summary>
    /// 필증 price개를 쓰고 해금 기록을 남긴 뒤 한 번만 저장한다(차감과 기록 사이에 꺼져 필증만 사라지는 일이 없게).
    /// 슬롯을 고르기 전, 이미 기록이 있음, 필증 부족이면 아무것도 바꾸지 않고 false.
    /// </summary>
    public bool TryPurchaseCertificateUnlock(ArmamentUnlockKind kind, string key, int price)
    {
        if (!HasSelectedSlot || CurrentSaveData == null || string.IsNullOrEmpty(key) || price < 0) return false;
        EnsureCertificateBackfill();
        var list = CertificateUnlockList(kind);
        if (list.Contains(key) || CurrentSaveData.trainingCertificates < price) return false;
        CurrentSaveData.trainingCertificates -= price;
        list.Add(key);
        SaveGame();
        Debug.Log($"[DataManager] 무장 해금: {kind} {key} (필증 {price}개 사용, 보유 {CurrentSaveData.trainingCertificates})");
        return true;
    }

    /// <summary>검증·개발용: 해금 기록 두 목록을 통째로 바꾸고 저장한다(필증은 그대로).</summary>
    public void SetCertificateUnlocks(IEnumerable<string> weapons, IEnumerable<string> armaments)
    {
        if (CurrentSaveData == null) return;
        CurrentSaveData.certificateUnlockedWeapons = weapons != null ? new List<string>(weapons) : new List<string>();
        CurrentSaveData.certificateUnlockedArmaments = armaments != null ? new List<string>(armaments) : new List<string>();
        SaveGame();
    }

    private List<string> CertificateUnlockList(ArmamentUnlockKind kind)
    {
        if (kind == ArmamentUnlockKind.Weapon) return CurrentSaveData.certificateUnlockedWeapons ??= new List<string>();
        return CurrentSaveData.certificateUnlockedArmaments ??= new List<string>();
    }

    // ==========================
    // [5] 훈련 메달 및 훈련전 점검표 API
    // ==========================

    /// <summary>훈련 메달 보유량이 바뀔 때 알린다(인자: 변경 후 보유량).</summary>
    public event Action<int> TrainingMedalsChanged;

    /// <summary>전투 훈련을 마치고 복귀한 횟수에서 실제 사용한 장수를 뺀 잔량.</summary>
    public int CombatPasses => Mathf.Max(0, CurrentSaveData?.combatPasses ?? 0);

    internal void AwardCombatPass()
    {
        CurrentSaveData.combatPasses = CombatPasses + 1;
        SaveGame();
    }

    internal bool TrySpendCombatPass()
    {
        if (CombatPasses == 0) return false;
        CurrentSaveData.combatPasses--;
        SaveGame();
        return true;
    }

    /// <summary>점검표 항목의 잠금 해제·체크·해제·초기화가 일어날 때 알린다(전체 초기화 시 빈 문자열).</summary>
    public event Action<string> ChecklistStateChanged;

    /// <summary>보유한 훈련 메달 수. 초기화되지 않은 세이브에는 테스트 초기 지급량을 1회 반영한다.</summary>
    public int TrainingMedals
    {
        get
        {
            EnsureTrainingMedalsInitialized();
            return CurrentSaveData != null ? CurrentSaveData.trainingMedals : 0;
        }
    }

    /// <summary>훈련 메달을 추가하고 저장한다.</summary>
    public void AddTrainingMedals(int amount)
    {
        if (CurrentSaveData == null || amount <= 0) return;
        EnsureTrainingMedalsInitialized();
        CurrentSaveData.trainingMedals += amount;
        SaveGame();
        TrainingMedalsChanged?.Invoke(CurrentSaveData.trainingMedals);
        Debug.Log($"[DataManager] 훈련 메달 지급: +{amount} (보유 {CurrentSaveData.trainingMedals})");
    }

    /// <summary>훈련 메달 보유량을 직접 설정하고 저장한다(검증·테스트용).</summary>
    public void SetTrainingMedals(int amount)
    {
        if (CurrentSaveData == null) return;
        CurrentSaveData.trainingMedalsInitialized = true;
        CurrentSaveData.trainingMedals = Mathf.Max(0, amount);
        SaveGame();
        TrainingMedalsChanged?.Invoke(CurrentSaveData.trainingMedals);
    }

    /// <summary>해당 점검표 항목이 영구 잠금 해제되었는가.</summary>
    public bool IsChecklistUnlocked(string itemId)
    {
        if (string.IsNullOrEmpty(itemId) || CurrentSaveData?.unlockedChecklistItems == null) return false;
        return CurrentSaveData.unlockedChecklistItems.Contains(itemId);
    }

    /// <summary>해당 점검표 항목이 잠금 해제되었고 현재 체크(활성화) 상태인가.</summary>
    public bool IsChecklistChecked(string itemId)
    {
        if (string.IsNullOrEmpty(itemId) || CurrentSaveData?.checkedChecklistItems == null) return false;
        return IsChecklistUnlocked(itemId) && CurrentSaveData.checkedChecklistItems.Contains(itemId);
    }

    /// <summary>현재 활성화된(잠금 해제 + 체크됨) 점검표 항목 ID 목록을 돌려준다.</summary>
    public IReadOnlyList<string> GetActiveChecklistIds()
    {
        var active = new List<string>();
        if (CurrentSaveData?.checkedChecklistItems == null || CurrentSaveData.unlockedChecklistItems == null)
            return active;
        for (int i = 0; i < CurrentSaveData.checkedChecklistItems.Count; i++)
        {
            string id = CurrentSaveData.checkedChecklistItems[i];
            if (!string.IsNullOrEmpty(id) && CurrentSaveData.unlockedChecklistItems.Contains(id) && !active.Contains(id))
                active.Add(id);
        }
        return active;
    }

    /// <summary>현재 체크박스에 투입 중인 훈련 메달 합계를 계산한다.</summary>
    public int GetInvestedChecklistMedals(PreTrainingChecklistCatalogSO catalog)
    {
        if (catalog == null || catalog.entries == null) return 0;
        int total = 0;
        for (int i = 0; i < catalog.entries.Length; i++)
        {
            var entry = catalog.entries[i];
            if (entry != null && IsChecklistChecked(entry.id))
                total += Mathf.Max(0, entry.equipCost);
        }
        return total;
    }

    /// <summary>훈련 메달 unlockCost개를 소모해 점검표 항목의 잠금을 영구 해제한다.</summary>
    public bool TryUnlockChecklistItem(string itemId, int unlockCost)
    {
        if (CurrentSaveData == null || string.IsNullOrEmpty(itemId) || unlockCost < 0) return false;
        EnsureTrainingMedalsInitialized();
        CurrentSaveData.unlockedChecklistItems ??= new List<string>();
        if (CurrentSaveData.unlockedChecklistItems.Contains(itemId)) return false;
        var checklistCatalog = PreTrainingChecklistCatalogSO.Load();
        if (checklistCatalog != null && !checklistCatalog.IsItemRevealed(itemId, this)) return false;
        if (CurrentSaveData.trainingMedals < unlockCost) return false;

        CurrentSaveData.trainingMedals -= unlockCost;
        CurrentSaveData.unlockedChecklistItems.Add(itemId);
        SaveGame();
        TrainingMedalsChanged?.Invoke(CurrentSaveData.trainingMedals);
        ChecklistStateChanged?.Invoke(itemId);
        Debug.Log($"[DataManager] 훈련전 점검표 잠금 해제: {itemId} (메달 -{unlockCost}, 보유 {CurrentSaveData.trainingMedals})");
        return true;
    }

    /// <summary>
    /// 잠금 해제된 점검표 항목의 체크박스를 켜거나 끈다.
    /// 켤 때는 equipCost만큼 훈련 메달을 소모하고, 끌 때는 equipCost를 전액 돌려준다.
    /// </summary>
    public bool TryToggleChecklistItem(string itemId, int equipCost, out bool isNowChecked)
    {
        isNowChecked = false;
        if (CurrentSaveData == null || string.IsNullOrEmpty(itemId) || equipCost < 0) return false;
        EnsureTrainingMedalsInitialized();
        if (!IsChecklistUnlocked(itemId)) return false;

        CurrentSaveData.checkedChecklistItems ??= new List<string>();
        if (CurrentSaveData.checkedChecklistItems.Contains(itemId))
        {
            CurrentSaveData.checkedChecklistItems.Remove(itemId);
            CurrentSaveData.trainingMedals += equipCost;
            isNowChecked = false;
            SaveGame();
            TrainingMedalsChanged?.Invoke(CurrentSaveData.trainingMedals);
            ChecklistStateChanged?.Invoke(itemId);
            Debug.Log($"[DataManager] 훈련전 점검표 체크 해제(환불): {itemId} (메달 +{equipCost}, 보유 {CurrentSaveData.trainingMedals})");
            return true;
        }

        if (CurrentSaveData.trainingMedals < equipCost)
        {
            isNowChecked = false;
            return false;
        }

        CurrentSaveData.trainingMedals -= equipCost;
        CurrentSaveData.checkedChecklistItems.Add(itemId);
        isNowChecked = true;
        SaveGame();
        TrainingMedalsChanged?.Invoke(CurrentSaveData.trainingMedals);
        ChecklistStateChanged?.Invoke(itemId);
        Debug.Log($"[DataManager] 훈련전 점검표 체크 활성화: {itemId} (메달 -{equipCost}, 보유 {CurrentSaveData.trainingMedals})");
        return true;
    }

    /// <summary>체크된 모든 점검표 항목을 해제하고 투입했던 훈련 메달을 전액 환불한다. 돌려받은 메달 수를 반환한다.</summary>
    public int UncheckAllChecklistItems(PreTrainingChecklistCatalogSO catalog)
    {
        if (CurrentSaveData == null || catalog == null || catalog.entries == null) return 0;
        EnsureTrainingMedalsInitialized();
        CurrentSaveData.checkedChecklistItems ??= new List<string>();
        if (CurrentSaveData.checkedChecklistItems.Count == 0) return 0;

        int refund = 0;
        int removed = 0;
        for (int i = 0; i < catalog.entries.Length; i++)
        {
            var entry = catalog.entries[i];
            if (entry == null || string.IsNullOrEmpty(entry.id)) continue;
            if (CurrentSaveData.checkedChecklistItems.Remove(entry.id))
            {
                refund += Mathf.Max(0, entry.equipCost);
                removed++;
            }
        }
        if (removed == 0) return 0;

        CurrentSaveData.trainingMedals += refund;
        SaveGame();
        TrainingMedalsChanged?.Invoke(CurrentSaveData.trainingMedals);
        ChecklistStateChanged?.Invoke(string.Empty);
        Debug.Log($"[DataManager] 훈련전 점검표 전체 해제: {removed}개 해제, 메달 +{refund} 환불 (보유 {CurrentSaveData.trainingMedals})");
        return refund;
    }

    /// <summary>검증·테스트용: 점검표 잠금·체크 기록과 훈련 메달을 지정 상태로 초기화한다.</summary>
    public void ResetChecklistProgress(int medals)
    {
        if (CurrentSaveData == null) return;
        CurrentSaveData.trainingMedals = Mathf.Max(0, medals);
        CurrentSaveData.trainingMedalsInitialized = true;
        CurrentSaveData.unlockedChecklistItems ??= new List<string>();
        CurrentSaveData.checkedChecklistItems ??= new List<string>();
        CurrentSaveData.unlockedChecklistItems.Clear();
        CurrentSaveData.checkedChecklistItems.Clear();
        SaveGame();
        TrainingMedalsChanged?.Invoke(CurrentSaveData.trainingMedals);
        ChecklistStateChanged?.Invoke(string.Empty);
    }

    private void EnsureTrainingMedalsInitialized()
    {
        if (CurrentSaveData == null || CurrentSaveData.trainingMedalsInitialized) return;
        CurrentSaveData.trainingMedalsInitialized = true;
        if (PreTrainingChecklistCatalogSO.ShouldGrantInitialTestMedals)
        {
            int initial = PreTrainingChecklistCatalogSO.InitialTestMedals;
            if (initial > 0 && CurrentSaveData.trainingMedals == 0)
            {
                CurrentSaveData.trainingMedals = initial;
                if (HasSelectedSlot) SaveGame();
                Debug.Log($"[DataManager] 테스트용 훈련 메달 초기 지급: {initial}개");
            }
        }
    }

    #endregion
}

#endregion
