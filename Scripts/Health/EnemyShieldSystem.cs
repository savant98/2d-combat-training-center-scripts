using UnityEngine;
using System.Collections;
using System;

public class EnemyShieldSystem : MonoBehaviour
{
    [Header("ShieldSystem Settings")]
    [SerializeField] private EnemyShieldDataSO data;
    [SerializeField] private SpriteRenderer[] sprites;

    // 에셋에서는 설정을 그대로 읽고, 실행 중에는 한 번 등장한 동안 같은 정책을 유지한다.
    private bool? useShield;
    public bool UsesShield => useShield ?? (data != null && data.useShield);
    // 엘리트 속성(2026-12-14): 쉴드 속성이면 꺼진 프리셋(체력 40%·재생 0)을 켜고, 엘리트는 용량에 체력 배율을 곱한다(다음 ResetShield부터).
    private bool eliteShield;
    private float eliteCapacityScale = 1f;
    /// <summary>Prefab 데이터 기준 쉴드 사용 여부(엘리트 쉴드 속성은 빼고 본다).</summary>
    public bool BaseUsesShield => data != null && data.useShield;
    /// <summary>엘리트 쉴드 속성으로만 생긴 쉴드인지(Prefab 기본 쉴드 없음). 이 적은 브레이크 동안 일반 적처럼 경직·넉백을 받는다(2026-12-15).</summary>
    public bool IsEliteGrantedShield => eliteShield && !BaseUsesShield && UsesShield;
    public bool HasShieldData => data != null;
    internal void SetElite(bool forceShield, float capacityScale)
    {
        eliteShield = forceShield;
        eliteCapacityScale = Mathf.Max(.01f, capacityScale);
    }
    public float CurrentShield { get; private set; }
    public bool IsSpawnLocked { get; set; }

    public event Action OnBreak;
    public event Action OnBreakEnd;

    public event Action<WeaponBaseSO.DamageInfo> OnShieldDamaged;
    // 쉴드가 실제로 잃은 양(남은 쉴드를 넘는 피해는 뺀다). 훈련 기록이 읽기만 한다.
    public static event Action<EnemyHealth, WeaponBaseSO.DamageInfo, float> ShieldDamageApplied;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetShieldDamageApplied() => ShieldDamageApplied = null;
    private float initialMaximumShield;
    public float InitialMaximumShield
    {
        get => !UsesShield ? 0f : initialMaximumShield > 0f ? initialMaximumShield : data != null ? Mathf.Max(1f, data.maxShield) : 1f;
        private set => initialMaximumShield = value;
    }
    public int SuccessfulBreakCount { get; private set; }
    public float CapacityRatio => Mathf.Max(.5f, 1f - SuccessfulBreakCount * .1f);
    public float MaximumShield => InitialMaximumShield * CapacityRatio;

    // 화면 표시(보스 체력바 등)가 읽기만 하는 상태. 쉴드가 0이 된 뒤 Skill 피해를 기다리는 '브레이크 가능'과, 행동이 멈춘 '브레이크'.
    // 쉴드가 새로 소진될 때만 갱신한다. 브레이크 가능 상태와 이어지는 브레이크는 같은 기회다.
    public uint BreakWindowVersion { get; private set; }
    public bool IsBreakable => breakable;
    public bool IsBreaking => isBreaking;
    // 남은 시간 비율(1 → 0). 그 상태가 아니면 0이다.
    public float BreakableRemaining01 => breakable && data.breakableDuration > 0f ? Mathf.Clamp01((breakableEndTime - Time.time) / data.breakableDuration) : 0f;
    public float BreakRemaining01 => isBreaking && data.breakDuration > 0f ? Mathf.Clamp01((breakEndTime - Time.time) / data.breakDuration) : 0f;
    /// <summary>브레이크가 끝날 때까지 남은 시간(초). 브레이크가 아니면 0이다.</summary>
    public float BreakRemainingTime => isBreaking ? Mathf.Max(0f, breakEndTime - Time.time) : 0f;
    private EnemyShieldDataSO trainingData;

    // 공유 SO를 수정하지 않고 자율훈련용 인스턴스의 용량만 조절한다.
    public void ConfigureTrainingCapacity(float capacity)
    {
        if (trainingData == null)
        {
            trainingData = Instantiate(data);
            data = trainingData;
        }
        data.maxShield = Mathf.Max(1f, capacity);
        ResetTrainingShield();
    }

    public void ResetTrainingShield()
    {
        if (isBreaking)
        {
            aiBrain.ResumeBrain();
            OnBreakEnd?.Invoke();
        }
        ResetShield();
    }

    private void OnDestroy()
    {
        if (trainingData != null) Destroy(trainingData);
        if (shieldMaterials == null) return;
        foreach (var material in shieldMaterials)
            if (material != null) Destroy(material);
    }

    private EnemyHealth health;
    private EnemyUI enemyUI;
    private AiBrain aiBrain;
    private Animator animator;
    private Material[] shieldMaterials;

    private int breakAnimHash;
    private float regenTimer;
    private float breakEndTime;
    private float breakableEndTime;
    private bool breakable = false;
    private bool isBreaking = false;
    // 재생 중 표시 갱신의 주기 확인과 마지막으로 보낸 칸 수(칸 막대가 없으면 -1).
    private EnemyCheckTimer regenDisplayTimer;
    private int regenDisplayCells = -1;

    private Coroutine coroutine;
    private void Awake()
    {
        InitializeCapacity();
    }

    private void InitializeCapacity()
    {
        useShield = data != null && (data.useShield || eliteShield);
        enabled = UsesShield;
        InitialMaximumShield = UsesShield ? Mathf.Max(1f, data.maxShield * eliteCapacityScale) : 0f;
        SuccessfulBreakCount = 0;
        CurrentShield = MaximumShield;
        if (UsesShield && shieldMaterials == null && sprites != null)
        {
            shieldMaterials = new Material[sprites.Length];
            for (int i = 0; i < sprites.Length; i++)
            {
                if (sprites[i] != null)
                {
                    shieldMaterials[i] = Instantiate(sprites[i].sharedMaterial);
                    sprites[i].material = shieldMaterials[i];
                    // 맞을 때만 켜지는 쉴드 발광은 어두운 맵에서도 광원과 관계없이 보인다.
                    AboveDarkness.Include(sprites[i]);
                }
            }
        }
    }
    public void ResetShield()
    {
        bool wasEnabled = UsesShield;
        InitializeCapacity();
        if (!wasEnabled && !UsesShield) return;
        breakable = false;
        isBreaking = false;
        regenTimer = 0f;
        breakEndTime = 0f;
        breakableEndTime = 0f;
        if (coroutine != null)
        {
            StopCoroutine(coroutine);
            coroutine = null;
        }
        SetShieldEmission(Color.black);
        if (sprites != null)
            foreach (var sprite in sprites)
                if (sprite != null) sprite.enabled = false;

        enemyUI.ResetEnemyHUD();
    }
    public void SetShieldSystem(EnemyHealth health, EnemyUI enemyUI, AiBrain aiBrain)
    {
        this.health = health;
        this.enemyUI = enemyUI;
        this.aiBrain = aiBrain;
        animator = aiBrain.gameObject.GetComponent<EnemyController>().animator;
        breakAnimHash = Animator.StringToHash(data != null ? data.breakAnimTrigger : "Break");
    }
    private void Update()
    {
        if (isBreaking)
        {
            if (Time.time >= breakEndTime)
            {
                ExitBreakState();
            }
            return;
        }

        // 브레이크 가능 상태에서는 재생(regen) 안함
        if (breakable)
        {
            // 일정 시간까지 Break시키 못하면 쉴드재생
            if (Time.time >= breakableEndTime)
            {
                breakable = false;
                RecoverShield(data.breakFailedRecoveryValue);
            }

            return;
        }

        // 피해 직후 regenDelay 동안 재생 안함
        if (regenTimer > 0)
        {
            regenTimer -= Time.deltaTime;
            return;
        }

        // 재생을 끈 적은 값이 변하지 않는다. 피해와 브레이크 회복은 각 처리 시점에 표시한다.
        if (CurrentShield < MaximumShield && data.shieldRegenRate != 0f)
        {
            CurrentShield = Mathf.Min(MaximumShield, CurrentShield + data.shieldRegenRate * Time.deltaTime);
            ShowRegenShield();
        }
    }

    // 재생 표시는 매 프레임이 아니라 regenDisplayInterval마다 보낸다. 칸 막대의 칸 수가 바뀌거나 가득 차면 바로 보낸다.
    // 막대는 받은 값을 fillTime 동안 따라가므로 0.1초 간격에서도 끊겨 보이지 않는다. 피해·회복(Break 실패·종료)은 지금처럼 바로 보낸다.
    private void ShowRegenShield()
    {
        float normalized = CurrentShield / MaximumShield;
        int cells = enemyUI.ShieldCellIndex(normalized);
        bool full = CurrentShield >= MaximumShield;
        bool cellChanged = cells >= 0 && cells != regenDisplayCells;
        if (!full && !cellChanged && !regenDisplayTimer.Due(data.regenDisplayInterval))
        {
            EnemyCheckStats.Add(EnemyCheckKind.ShieldRegenUiSkipped);
            return;
        }
        if (full || cellChanged) regenDisplayTimer.Restart(data.regenDisplayInterval);
        regenDisplayCells = cells;
        EnemyCheckStats.Add(EnemyCheckKind.ShieldRegenUi);
        enemyUI.ShowShield(normalized, health.IsBossEnemy);
    }

    public void TakeDamage(WeaponBaseSO.DamageInfo info, Vector3 hitPosition)
    {
        if (!UsesShield || IsSpawnLocked || health.IsDamageBlocked)
            return;

        if (isBreaking)
        {
            // 브레이크 상태에서는 HP 데미지
            health.TakeDamage(info, hitPosition);
            return;
        }

        if (CurrentShield > 0)
        {
            ApplyShieldDamage(info, hitPosition);
            return;
        }

        if (breakable && info.damageType == DamageType.Skill)
        {
            EnterBreakState();
            return;
        }
    }
    private void ApplyShieldDamage(WeaponBaseSO.DamageInfo dmgInfo, Vector3 hitPosition)
    {
        TrainingChecklistEffects.AdjustOutgoingDamage(ref dmgInfo, againstShield: true);
        OnShieldDamaged?.Invoke(dmgInfo);
        float shieldApplied = Mathf.Clamp(dmgInfo.damage, 0f, Mathf.Max(0f, CurrentShield));
        if (shieldApplied > 0f) ShieldDamageApplied?.Invoke(health, dmgInfo, shieldApplied);
        CurrentShield -= dmgInfo.damage;
        regenTimer = data.regenDelay;

        // UI 표시
        enemyUI.ShowShield(CurrentShield / MaximumShield, health.IsBossEnemy);
        FloatingTextManager.Instance.ShowDamage(dmgInfo, (dmgInfo.popupPathPoint ?? hitPosition) + Vector3.up * 0.5f,
            target: health, targetLife: health.LifeVersion);

        if (CurrentShield > 0)
        {
            if (coroutine != null)
                StopCoroutine(coroutine);

            coroutine = StartCoroutine(ShieldHitFlash());
            if ((dmgInfo.bypassEliteSuperArmor || dmgInfo.staggerStrength == StaggerStrength.Heavy) && IsEliteGrantedShield && health != null)
                health.ApplyEliteBypassStaggerAndKnockback(dmgInfo);
            return;
        }

        // 쉴드 완전 파괴
        CurrentShield = 0;
        BreakWindowVersion++;
        breakable = true;

        // 일정 시간 동안만 Break 가능
        breakableEndTime = Time.time + data.breakableDuration;

        // 피드백 재생
        enemyUI.ShowBreakable(data.breakableDuration);
        UIManager.Instance.StartShieldBreakEffect();
        FeedbackPlayer.Instance.Play(data.shieldBreakFeedback, transform);
        if ((dmgInfo.bypassEliteSuperArmor || dmgInfo.staggerStrength == StaggerStrength.Heavy) && IsEliteGrantedShield && health != null)
            health.ApplyEliteBypassStaggerAndKnockback(dmgInfo);
    }
    private void EnterBreakState()
    {
        // 쉴드 소진이 아닌 실제 Skill 브레이크 성공 때 최초 용량의 10%를 잃는다.
        SuccessfulBreakCount++;
        isBreaking = true;
        breakable = false;

        aiBrain.PauseBrain();

        breakEndTime = Time.time + data.breakDuration;

        // Break 애니메이션
        if (animator)
            animator.SetTrigger(breakAnimHash);

        //물리 중지 & 넉백 트리거
        OnBreak?.Invoke();

        //피드백 재생
        enemyUI.ShowKnockDown();
        UIManager.Instance.StartBreakEffect();
        FeedbackPlayer.Instance.Play(data.breakFeedback, transform);
    }
    private void ExitBreakState()
    {
        isBreaking = false;

        //쉴드 완전 회복
        RecoverShield(1f);

        aiBrain.ResumeBrain();

        // Break 종료 트리거
        OnBreakEnd?.Invoke();

        // enemy 상태 UI 숨기기
        enemyUI.HideKnockDown();
        enemyUI.HideBreakable();
    }
    private void RecoverShield(float recoveryValue)
    {
        CurrentShield = MaximumShield * Mathf.Clamp01(recoveryValue);
        regenTimer = data.regenDelay;

        // 선택적으로 브레이크 실패 피드백
        if (data.shieldRegenFeedback != null)
            FeedbackPlayer.Instance.Play(data.shieldRegenFeedback, transform);

        enemyUI.ShowShield(CurrentShield / MaximumShield, health.IsBossEnemy);
        enemyUI.HideBreakable();
    }

    private IEnumerator ShieldHitFlash()
    {
        // 타격 직후 모든 쉴드 스프라이트 활성화
        if (sprites != null)
        {
            foreach (var s in sprites)
            {
                if (s != null) s.enabled = true;
            }
        }

        SetShieldEmission(Color.cyan * 2f);
        float intensityValue = 2f;

        while (intensityValue >= 0f)
        {
            SetShieldEmission(Color.cyan * intensityValue);
            intensityValue -= Time.deltaTime * 5f;
            yield return null;
        }

        // 연출 종료 후 모든 쉴드 스프라이트 비활성화
        if (sprites != null)
        {
            foreach (var s in sprites)
            {
                if (s != null) s.enabled = false;
            }
        }
    }

    // 배열 내 모든 쉴드 재질의 색상을 일괄 업데이트하는 헬퍼 함수
    private void SetShieldEmission(Color color)
    {
        if (shieldMaterials == null) return;

        foreach (var mat in shieldMaterials)
        {
            if (mat != null) mat.SetColor("_EmissionColor", color);
        }
    }
}
