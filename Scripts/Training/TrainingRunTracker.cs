using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using UnityEngine;

public class TrainingRunTracker : MonoBehaviour
{
    public static TrainingRunTracker Instance { get; private set; }

    /// <summary>기록을 남기는 훈련과 기록을 생략한 Wave, 자율훈련의 분석 진행 여부를 함께 확인한다.</summary>
    public static bool IsTrainingInProgress
    {
        get
        {
            if (Instance != null && Instance.IsRunActive) return true;
            var waves = WaveManager.ActiveInstance;
            if (waves != null && !waves.IsHalted) return true;
            var room = RoomManager.Instance != null ? RoomManager.Instance.CurrentRoom : null;
            if (room == null || room.roomType != RoomType.SelfTraining) return false;
            var practice = room.GetComponentInChildren<SelfTrainingController>();
            return practice != null && practice.IsAnalysisRunning;
        }
    }

    /// <summary>이번 훈련의 피해와 평가에 적용할 시작 시점 난이도.</summary>
    public GameDifficulty RunDifficulty { get; private set; }

    private TrainingDefinitionSO training;
    private TrainingChecklistEffects checklist;
    internal TrainingChecklistEffects ActiveChecklist => IsRunActive ? checklist : null;
    /// <summary>이번 훈련의 부활권 표시 상태.</summary>
    public TrainingReviveState ReviveState => ActiveChecklist?.ReviveState ?? TrainingReviveState.Unavailable;
    public event Action<TrainingReviveState> ReviveStateChanged;

    // HUD는 이 훈련을 시작할 때 확정한 효과와 현재 수치만 읽는다.
    internal bool HasChecklistEffect(string id) => ActiveChecklist?.Has(id) == true;
    internal int ChecklistWarriorDamage => ActiveChecklist?.WarriorDamageProgress ?? 0;
    internal event Action ChecklistStatusChanged;

    /// <summary>특급 전사 포상으로 이번 훈련에 추가된 제한 시간.</summary>
    public float TimeLimitBonus => ActiveChecklist?.TimeLimitBonus ?? 0f;
    /// <summary>등급 한도에 난이도와 점검표의 시간 포상을 적용한다. 제한이 없으면 음수를 유지한다.</summary>
    public float ExtendTimeLimit(float limit, Grade grade = Grade.Pass) =>
        limit >= 0f ? DifficultyRules.TimeLimit(limit, grade, DataManager.Difficulty) + TimeLimitBonus : limit;

    /// <summary>무피해 피해 포상으로 이번 훈련에 추가된 피격 허용 횟수.</summary>
    public int HitLimitBonus => ActiveChecklist?.HitLimitBonus ?? 0;
    /// <summary>등급 한도에 난이도와 점검표의 피격 포상을 적용한다. 제한이 없으면 음수를 유지한다.</summary>
    public int ExtendHitLimit(int limit, Grade grade = Grade.Pass) =>
        limit >= 0 ? (int)Math.Min(int.MaxValue, (long)DifficultyRules.HitLimit(limit, grade, DataManager.Difficulty) + HitLimitBonus) : limit;

    private Grade Evaluate(float elapsed) =>
        training.Evaluate(Mathf.Max(0, hitCount - HitLimitBonus), Mathf.Max(0f, elapsed - TimeLimitBonus), DataManager.Difficulty);

    internal bool TrySpendChecklistRevive(PlayerController player)
    {
        if (TrainingChecklistEffects.For(player)?.TrySpendRevive() != true) return false;
        ReviveStateChanged?.Invoke(ReviveState);
        ChecklistStatusChanged?.Invoke();
        return true;
    }

    public int CurrentHItCount => hitCount;
    public TrainingDefinitionSO TrainingDefinition => training;

    public float CurrentTimeSeconds
    {
        get
        {
            if (ended)
                return lastTimeSeconds;
            return accumulatedTime + (timingRunning ? Mathf.Max(0f, Time.time - startTime) : 0f);
        }
    }

    // 진행 중에는 지금 끝냈을 때의 예상 등급, 끝난 뒤에는 확정 등급이다.
    public Grade CurrentPredictedGrade => training == null ? Grade.Poor
        : ended ? LastRunResult.grade : Evaluate(CurrentTimeSeconds);

    // [추가] Room 등에서 연출 시 가져갈 최근 실행 결과
    public RunResult LastRunResult { get; private set; }

    public event Action<RunResult> OnRunEnded;

    // 기록 중인 판이 있는지(Begin부터 종료까지).
    public bool IsRunActive => training != null && !ended;
    // 이번 판의 전투 기록(가한 피해, 받은 피해, 무장별 피해와 회복). Begin에서 비우고 판이 끝나면 멈춘다. UI는 읽기만 한다.
    public TrainingCombatStats Stats { get; } = new TrainingCombatStats();
    // 마지막 판이 패배로 끝난 이유(클리어했으면 None).
    public TrainingFailReason LastFailReason { get; private set; }

    private PlayerHealth playerHealth;
    private WaveManager boundWaves;      // 이 판을 시작한 WaveManager(없으면 성적 미흡 감시를 하지 않는다)
    private float startTime;
    private float accumulatedTime;
    private bool timingRunning;
    private int timedWaveNumber;
    private float waveTimeAtStart;
    private readonly List<TrainingWaveTimeRecord> waveTimes = new();
    private ReadOnlyCollection<TrainingWaveTimeRecord> waveTimesView;
    /// <summary>이번 판에서 완료되거나 중단된 Wave의 읽기 전용 시간 기록이다. Begin에서 초기화한다.</summary>
    public IReadOnlyList<TrainingWaveTimeRecord> WaveTimes => waveTimesView ??= waveTimes.AsReadOnly();
    public int WaveCount { get; private set; }
    /// <summary>지형과 이동 준비 중 제한시간이 정지했는지 UI와 검증 도구가 읽는다.</summary>
    public bool IsTimerPaused => IsRunActive && !timingRunning;
    private float lastTimeSeconds;
    private int hitCount;
    private bool ended;

    /// <summary>이번 훈련에서 확보한 메달. 수료·패배가 확정되는 한 시점에 정산한다.</summary>
    public int PendingMedals { get; private set; }
    internal void CollectMedals(int amount)
    {
        if (IsRunActive && amount > 0) PendingMedals += amount;
    }

    private bool inHiddenArena;
    private bool resumeClock;
    internal void SetHiddenArena(bool active)
    {
        if (!IsRunActive || inHiddenArena == active) return;
        inHiddenArena = active;
        if (active)
        {
            resumeClock = timingRunning;
            PauseTiming();
        }
        else if (resumeClock)
        {
            startTime = Time.time;
            timingRunning = true;
        }
    }
    private bool killPending;            // 성적 미흡 확정 뒤 사망 처리 대기(피격 처리 도중을 피한다)
    private bool defeatResultPending;    // 패배 결과 화면이 아직 가져가지 않은 결과

    private void Awake()
    {
        if (Instance == null)
        {
            Instance = this;
        }
        else
        {
            Destroy(gameObject);
        }
    }

    public void Begin(TrainingDefinitionSO trainingDefinition)
    {
        CleanupSubscriptions();

        this.training = trainingDefinition;
        inHiddenArena = false;
        PendingMedals = 0;
        RunDifficulty = DataManager.SlotDifficulty;
        hitCount = 0;
        ended = false;
        killPending = false;
        defeatResultPending = false;
        startTime = Time.time;
        boundWaves = WaveManager.ActiveInstance;
        accumulatedTime = 0f;
        lastTimeSeconds = 0f;
        timingRunning = boundWaves == null;
        timedWaveNumber = 0;
        waveTimeAtStart = 0f;
        waveTimes.Clear();
        WaveCount = boundWaves != null && boundWaves.Data != null ? boundWaves.Data.waves?.Length ?? 0 : 0;
        Stats.Reset();

        var player = GameManager.Instance.Player;
        playerHealth = player.Health;

        var selected = DataManager.Instance?.GetActiveChecklistIds();
        if (selected != null && selected.Count > 0)
        {
            checklist = new TrainingChecklistEffects(player, selected);
            checklist.Begin(boundWaves);
            ReviveStateChanged?.Invoke(ReviveState);
            ChecklistStatusChanged?.Invoke();
        }

        playerHealth.OnPlayerDeath += HandlePlayerDeath;
        playerHealth.OnDamaged += HandlePlayerDamaged;
        playerHealth.OnDamageApplied += HandlePlayerDamageApplied;
        playerHealth.OnHealed += HandlePlayerHealed;
        EnemyHealth.DamageApplied += HandleEnemyDamaged;
        EnemyShieldSystem.ShieldDamageApplied += HandleEnemyDamaged;

        if (boundWaves != null)
        {
            boundWaves.OnAllWavesCleared += HandleClear;
            boundWaves.WaveIntroStarted += BeginWaveTiming;
            boundWaves.WaveStarted += HandleWaveStarted;
            boundWaves.WaveEnded += HandleWaveEnded;
            boundWaves.WavesReset += HandleWavesReset;
        }

        // Training 진행 중 체크 UI 켜기
        UIManager.Instance.ShowTrainingScoreBoard(true, this);
    }

    public void CancelRun()
    {
        PauseTiming();
        CleanupSubscriptions();
        training = null;
        ended = true;
        killPending = false;
        defeatResultPending = false;
        if (UIManager.Instance != null)
            UIManager.Instance.ShowTrainingScoreBoard(false, this);
    }

    private void OnDisable()
    {
        PauseTiming();
        CleanupSubscriptions();
    }

    private void HandleWavesReset()
    {
        PauseTiming();
        EndChecklist();
    }

    private void EndChecklist()
    {
        if (checklist == null) return;
        var effects = checklist;
        checklist = null;
        effects.End();
        ReviveStateChanged?.Invoke(TrainingReviveState.Unavailable);
        ChecklistStatusChanged?.Invoke();
    }

    private void CleanupSubscriptions()
    {
        EndChecklist();
        if (playerHealth != null)
        {
            playerHealth.OnPlayerDeath -= HandlePlayerDeath;
            playerHealth.OnDamaged -= HandlePlayerDamaged;
            playerHealth.OnDamageApplied -= HandlePlayerDamageApplied;
            playerHealth.OnHealed -= HandlePlayerHealed;
        }
        EnemyHealth.DamageApplied -= HandleEnemyDamaged;
        EnemyShieldSystem.ShieldDamageApplied -= HandleEnemyDamaged;

        if (WaveManager.ActiveInstance != null)
            WaveManager.ActiveInstance.OnAllWavesCleared -= HandleClear;
        if (boundWaves != null)
        {
            boundWaves.OnAllWavesCleared -= HandleClear;
            boundWaves.WaveIntroStarted -= BeginWaveTiming;
            boundWaves.WaveStarted -= HandleWaveStarted;
            boundWaves.WaveEnded -= HandleWaveEnded;
            boundWaves.WavesReset -= HandleWavesReset;
        }
    }

    private void BeginWaveTiming(int waveNumber)
    {
        if (!IsRunActive || (timingRunning && timedWaveNumber == waveNumber)) return;
        waveTimeAtStart = CurrentTimeSeconds;
        timedWaveNumber = waveNumber;
        startTime = Time.time;
        timingRunning = true;
    }

    // 시작 안내를 생략하는 실행 경로에서도 실제 Wave 시작부터 잰다.
    private void HandleWaveStarted(Wave wave) => BeginWaveTiming(boundWaves.currentWaveIndex + 1);

    private void PauseTiming()
    {
        if (timingRunning) accumulatedTime = CurrentTimeSeconds;
        timingRunning = false;
    }

    private void FinishWaveTiming(bool cleared)
    {
        PauseTiming();
        if (timedWaveNumber == 0) return;
        waveTimes.Add(new TrainingWaveTimeRecord(timedWaveNumber, Mathf.Max(0f, accumulatedTime - waveTimeAtStart), cleared));
        timedWaveNumber = 0;
    }

    private void HandleWaveEnded()
    {
        if (IsRunActive) FinishWaveTiming(true);
    }

    private void Update() => Watch();
    private void LateUpdate() => Watch();

    // 성적이 미흡이 되면 패배를 확정하고 플레이어를 사망시킨다
    // (2026-11-10 사용자 요청 "성적이 미흡이 되면 자동으로 player가 사망. 그 사이에 최종 라운드를 승리해도 패배 시퀀스로").
    // 이 판을 시작한 Wave가 진행 중일 때만 감시한다.
    private void Watch()
    {
        if (killPending)
        {
            killPending = false;
            if (playerHealth != null) playerHealth.ForceDeath();
            return;
        }
        if (inHiddenArena || !IsRunActive || !IsBoundWaveRunning()) return;
        if (Evaluate(CurrentTimeSeconds) == Grade.Poor)
            Fail();
    }

    private bool IsBoundWaveRunning() => boundWaves != null && WaveManager.ActiveInstance == boundWaves;

    // 패배를 먼저 확정해 그 뒤의 Wave 클리어가 결과를 뒤집지 못하게 하고, 사망 처리는 이번 프레임의 Update·LateUpdate로 넘긴다.
    private void Fail()
    {
        // 피격만으로 미흡이면 피격 한도 초과, 아니면 제한 시간 초과다.
        TrainingFailReason reason = Evaluate(0f) == Grade.Poor
            ? TrainingFailReason.HitLimit : TrainingFailReason.TimeLimit;
        EndRun(false, reason);
        killPending = true;
    }

    /// <summary>
    /// 훈련 밖 조건으로 이번 판을 패배로 끝낸다(연구소 서버 파괴 등). 성적 미흡 자동 패배와 같은 경로다:
    /// 결과를 먼저 확정하고(Wave 정지 포함) 사망 처리는 다음 Update·LateUpdate가 한다. 기록 중인 판이 없거나 이미 끝났으면 false.
    /// </summary>
    public bool FailRun(TrainingFailReason reason)
    {
        if (!IsRunActive) return false;
        EndRun(false, reason);
        killPending = true;
        return true;
    }

    // 이번 사망이 기록 중이던 판을 끝냈으면 그 결과를 한 번 넘긴다(패배 결과 화면용). 기록이 없던 사망이면 false.
    public bool TryTakeDefeatResult(out RunResult result)
    {
        result = LastRunResult;
        if (!defeatResultPending) return false;
        defeatResultPending = false;
        return true;
    }

    private void HandlePlayerDamaged(WeaponBaseSO.DamageInfo damageInfo)
    {
        if (ended || inHiddenArena) return;
        hitCount++;
        // 이 피격으로 성적이 미흡이 되면 그 자리에서 패배를 확정한다(같은 프레임에 마지막 적이 쓰러져도 훈련 완료가 되지 않는다).
        if (IsBoundWaveRunning() && Evaluate(CurrentTimeSeconds) == Grade.Poor)
        {
            Fail();
            // 피격 처리 도중이므로 PlayerHealth가 이 피격을 끝내는 자리에서 바로 사망 처리한다(피격 경직·히트스톱·위치 되돌림 없이).
            killPending = false;
            playerHealth.ForceDeath();
        }
    }

    private void HandlePlayerDamageApplied(WeaponBaseSO.DamageInfo damageInfo, float applied)
    {
        if (ended) return;
        Stats.RecordTaken(applied);
        int previousProgress = ChecklistWarriorDamage;
        checklist?.RecordPlayerDamage(applied);
        if (ChecklistWarriorDamage != previousProgress) ChecklistStatusChanged?.Invoke();
    }

    private void HandlePlayerHealed(WeaponBaseSO.DamageInfo damageInfo, float applied)
    {
        if (!ended) Stats.RecordHealing(damageInfo.sourceWeapon, applied);
    }

    private void HandleEnemyDamaged(EnemyHealth target, WeaponBaseSO.DamageInfo damageInfo, float applied)
    {
        if (ended) return;
        Stats.RecordDealt(damageInfo.sourceWeapon, applied);
        int previousProgress = ChecklistWarriorDamage;
        int rewards = checklist?.RecordEnemyDamage(damageInfo, applied) ?? 0;
        if (rewards > 0) checklist.PlayWarriorReward(rewards);
        if (rewards > 0 || ChecklistWarriorDamage != previousProgress) ChecklistStatusChanged?.Invoke();
    }

    private void HandlePlayerDeath()
    {
        if (ended) return;
        EndRun(false, TrainingFailReason.Destroyed);
    }

    private void HandleClear()
    {
        if (ended) return;
        // 클리어한 순간의 성적이 미흡이면(제한 시간, 피격 한도를 넘는 것과 거의 동시) 훈련 완료가 아니라 패배다.
        if (Evaluate(CurrentTimeSeconds) == Grade.Poor)
        {
            Fail();
            return;
        }
        EndRun(true, TrainingFailReason.None);
    }

    private void EndRun(bool cleared, TrainingFailReason failReason)
    {
        float timeSeconds = CurrentTimeSeconds;
        Grade grade = cleared ? Evaluate(timeSeconds) : Grade.Poor;
        FinishWaveTiming(cleared);
        ended = true;
        lastTimeSeconds = timeSeconds;
        EndChecklist();

        // 새 수료 기록을 쓰기 전에 지급한다. 결과 화면에는 실제로 받은 수량을 표시한다.
        int awardedCertificates = cleared ? DataManager.Instance.AwardTrainingCertificates(training.trainingId) : 0;

        RunResult result = new RunResult()
        {
            trainingId = training.trainingId,
            hitCount = hitCount,
            timeSeconds = timeSeconds,
            grade = grade,
            cleared = cleared,
            endedAtIso = DateTime.UtcNow.ToString("O"),
            earnedCertificates = awardedCertificates,
            clearMedals = cleared ? training.ClearMedals(grade) : 0,
            dropMedals = PendingMedals
        };

        // 결과 저장 및 기록
        LastRunResult = result;
        PendingMedals = 0;
        if (result.EarnedMedals > 0) DataManager.Instance.AddTrainingMedals(result.EarnedMedals);
        LastFailReason = cleared ? TrainingFailReason.None : failReason;
        defeatResultPending = !cleared;
        DataManager.Instance.UpdateTrainingRecord(result);
        OnRunEnded?.Invoke(result);

        // 패배하면 Wave 진행을 멈춘다(사망 연출 뒤에서 Wave가 클리어되거나 다음 Wave로 넘어가지 않게).
        if (!cleared && boundWaves != null)
            boundWaves.HaltForPlayerDefeat();

        // Training 진행 중 전용 스코어보드 닫기
        UIManager.Instance.ShowTrainingScoreBoard(false, this);
    }
}