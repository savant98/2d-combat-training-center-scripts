using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public enum SelfTrainingPhase { Free, Countdown, Measuring, Results }

/// <summary>Room의 활성 Root 수명을 따라 동적 표적과 한 번의 분석 구간을 관리한다.</summary>
public class SelfTrainingController : MonoBehaviour
{
    public const float CountdownSeconds = 3f;
    // 정식 분석 측정 시간(2026-12-04 사용자 요청으로 10초 → 7초). 초별 피해 칸 수·진행 막대·결과 평균 분모가 모두 이 값을 따른다.
    public const float MeasurementSeconds = 7f;

    [SerializeField] private EnemyController dummyPrefab;
    [SerializeField] private EnemyController shieldDummyPrefab;
    [SerializeField] private Transform[] spawnPoints;
    [SerializeField, Range(1, 3)] private int dummyCount = 1;
    [SerializeField] private bool useShield;
    [SerializeField] private int shieldCapacity = 100;

    private readonly List<TrainingDummyHealth> dummies = new List<TrainingDummyHealth>(3);
    private readonly List<TrainingDummyShockAbility> shocks = new List<TrainingDummyShockAbility>(3);
    private double nextAttackAt;
    private int nextAttacker;
    private bool attacksRunning;
    private double countdownEnd;
    private double measurementStart;
    private bool spawning;

    public SelfTrainingPhase Phase { get; private set; }
    public SelfTrainingStatistics Statistics { get; } = new SelfTrainingStatistics();
    public int DummyCount => dummyCount;
    public bool UseShield => useShield;
    public int ShieldCapacity => shieldCapacity;
    public bool DummyAttack { get; private set; }
    public float ShockRadius { get; private set; } = 4f;
    public float WarningSeconds { get; private set; } = 1.2f;
    public float AttackPeriod { get; private set; } = 3.5f;
    internal bool CanAttack => DummyAttack && isActiveAndEnabled && Phase != SelfTrainingPhase.Countdown
        && TargetsReady && GameManager.Instance != null && GameManager.Instance.Player != null
        && GameManager.Instance.Player.Health != null && !GameManager.Instance.Player.Health.IsDead
        && RoomTransitionManager.Instance != null && !RoomTransitionManager.Instance.IsTransitioning
        && UIManager.Instance != null && !UIManager.Instance.BlocksGameplayInput;
    public IReadOnlyList<TrainingDummyHealth> Dummies => dummies;
    public bool IsAnalysisRunning => Phase == SelfTrainingPhase.Countdown || Phase == SelfTrainingPhase.Measuring;
    public float CountdownRemaining => Phase == SelfTrainingPhase.Countdown ? Mathf.Max(0f, (float)(countdownEnd - Time.timeAsDouble)) : 0f;
    public float Elapsed => Phase == SelfTrainingPhase.Measuring ? Mathf.Clamp((float)(Time.timeAsDouble - measurementStart), 0f, MeasurementSeconds) : Statistics.Duration;
    public float Remaining => Mathf.Max(0f, MeasurementSeconds - Elapsed);
    public bool TargetsReady
    {
        get
        {
            if (spawning || dummies.Count != dummyCount) return false;
            foreach (var dummy in dummies)
                if (dummy == null || !dummy.gameObject.activeInHierarchy || dummy.IsInvincible) return false;
            return true;
        }
    }

    private void OnEnable()
    {
        Phase = SelfTrainingPhase.Free;
        Statistics.Begin(Time.timeAsDouble);
        StartCoroutine(SpawnWhenReady());
    }

    private IEnumerator SpawnWhenReady()
    {
        spawning = true;
        // 최초 Scene 로딩 시 Pool의 Awake와 Room의 비활성화가 먼저 완료되도록 한다.
        yield return null;
        if (EnemyPool.Instance != null) SpawnTargets();
        spawning = false;
    }

    private void Update()
    {
        SynchronizeTime(Time.timeAsDouble);
        if (!CanAttack)
        {
            if (attacksRunning) StopAttacks();
            return;
        }
        double now = Time.timeAsDouble;
        if (!attacksRunning)
        {
            attacksRunning = true;
            nextAttackAt = now;
            nextAttacker = 0;
        }
        if (now < nextAttackAt || shocks.Count == 0) return;
        // 각 표적은 같은 주기로 한 번씩 방전한다. 경직·브레이크로 건너뛴 공격은 몰아서 쓰지 않는다.
        var shock = shocks[nextAttacker];
        if (shock != null) shock.Request(this);
        nextAttacker = (nextAttacker + 1) % shocks.Count;
        nextAttackAt += AttackPeriod / shocks.Count;
    }

    /// <summary>분석기에서 정한 공격 설정은 이 훈련장의 재배치·쉴드 교체에도 유지한다.</summary>
    public bool ConfigureShock(bool enabled, float radius, float warning, float period)
    {
        if (IsAnalysisRunning || !float.IsFinite(radius) || !float.IsFinite(warning) || !float.IsFinite(period))
            return false;
        DummyAttack = enabled;
        ShockRadius = Mathf.Clamp(Mathf.Round(radius * 2) * .5f, 2.5f, 5f);
        WarningSeconds = Mathf.Clamp(Mathf.Round(warning * 10) * .1f, .5f, 2f);
        AttackPeriod = Mathf.Clamp(Mathf.Round(period * 2) * .5f, 2.5f, 6f);
        StopAttacks();
        return true;
    }

    private void StopAttacks()
    {
        attacksRunning = false;
        foreach (var shock in shocks)
            if (shock != null) shock.Cancel();
    }

    public void SynchronizeTime(double now)
    {
        if (Phase == SelfTrainingPhase.Countdown && now >= countdownEnd)
        {
            measurementStart = countdownEnd;
            Statistics.Begin(measurementStart);
            ResetTargets();
            Phase = SelfTrainingPhase.Measuring;
        }
        if (Phase != SelfTrainingPhase.Measuring) return;
        double end = measurementStart + MeasurementSeconds;
        if (now >= end)
        {
            Statistics.Complete(end);
            Phase = SelfTrainingPhase.Results;
        }
        else Statistics.Advance(now);
    }

    public bool StartAnalysis()
    {
        if (!isActiveAndEnabled || IsAnalysisRunning || !TargetsReady) return false;
        ResetTargets();
        Statistics.Begin(Time.timeAsDouble);
        countdownEnd = Time.timeAsDouble + CountdownSeconds;
        Phase = SelfTrainingPhase.Countdown;
        return true;
    }

    public void CancelAnalysis()
    {
        Phase = SelfTrainingPhase.Free;
        Statistics.Begin(Time.timeAsDouble);
        ResetTargets();
    }

    public bool Configure(int count, bool shield, int capacity)
    {
        if (IsAnalysisRunning || count < 1 || count > 3 ||
            (capacity != 10 && capacity != 100 && capacity != 300 && capacity != 500)) return false;
        if ((shield ? shieldDummyPrefab : dummyPrefab) == null || spawnPoints == null || spawnPoints.Length < count) return false;
        dummyCount = count;
        useShield = shield;
        shieldCapacity = capacity;
        Phase = SelfTrainingPhase.Free;
        Statistics.Begin(Time.timeAsDouble);
        if (isActiveAndEnabled && EnemyPool.Instance != null)
        {
            DespawnTargets();
            SpawnTargets();
        }
        return true;
    }

    public void ResetPractice()
    {
        if (IsAnalysisRunning) return;
        CancelAnalysis();
    }

    private void SpawnTargets()
    {
        if (dummies.Count > 0) return;
        EnemyController prefab = useShield ? shieldDummyPrefab : dummyPrefab;
        if (prefab == null || spawnPoints == null) return;
        for (int i = 0; i < dummyCount && i < spawnPoints.Length; i++)
        {
            if (spawnPoints[i] == null) continue;
            EnemyController enemy = EnemyPool.Instance.Spawn(prefab, spawnPoints[i].position);
            TrainingDummyHealth health = enemy.Health as TrainingDummyHealth;
            if (health == null)
            {
                EnemyPool.Instance.Despawn(enemy);
                Debug.LogError("자율훈련 표적 Prefab에 TrainingDummyHealth가 필요합니다.", prefab);
                continue;
            }
            health.InitializePractice(this, shieldCapacity);
            health.Damaged += HandleDamage;
            enemy.CanTouchDamageActive(false);
            dummies.Add(health);
            shocks.Add(enemy.GetComponent<TrainingDummyShockAbility>());
        }
    }

    private void HandleDamage(TrainingDummyHealth dummy, WeaponBaseSO.DamageInfo info)
    {
        double now = Time.timeAsDouble;
        SynchronizeTime(now);
        if (Phase == SelfTrainingPhase.Measuring)
            Statistics.Record(info, now);
    }

    private void ResetTargets()
    {
        StopAttacks();
        foreach (var dummy in dummies)
            if (dummy != null) dummy.ResetPractice();
    }

    private void DespawnTargets()
    {
        StopAttacks();
        shocks.Clear();
        foreach (var dummy in dummies)
        {
            if (dummy == null) continue;
            dummy.Damaged -= HandleDamage;
            EnemyController enemy = dummy.GetComponentInParent<EnemyController>(true);
            if (EnemyPool.Instance != null && enemy != null)
                EnemyPool.Instance.Despawn(enemy);
        }
        dummies.Clear();
    }

    private void OnDisable()
    {
        StopAllCoroutines();
        spawning = false;
        Phase = SelfTrainingPhase.Free;
        DespawnTargets();
    }
}
