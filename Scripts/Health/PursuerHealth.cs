using DG.Tweening;
using UnityEngine;

// 추적자(Pursuer) 체력: 파괴되지 않는다. 맞으면 기존 피격 표시(피해 숫자·번쩍임)는 그대로 나오지만 체력은 곧바로 가득 찬 상태로 돌아간다
// (TrainingDummyHealth 선례: base.TakeDamage로 피드백을 낸 뒤 체력 복구, Die는 사망 처리 없이 체력만 복구 — 처치 알림이 나가지 않는다).
// 실제로 잃을 뻔한 체력을 경직 게이지에 쌓는다. 게이지는 초당 일정량씩 줄고, 문턱에 닿으면 경직한다.
//   문턱: 이번 생성의 첫 경직은 staggerThreshold, 한 번 이상 경직한 뒤에는 staggerThresholdAfterStagger.
//   단계: Down(주저앉음, staggerSeconds) → Reboot(재기동, staggerRebootSeconds) → None(그 뒤 staggerImmunitySeconds 동안 면역).
//   시작 순서: 단계(Stage)를 먼저 정하고 AI를 멈춘다(PauseBrain이 멈추는 패턴의 OnStop이 경직 중임을 보고 판단하게).
//   낙하: 모터 4방향 광선(staggerAttachReach) 안에 표면이 하나라도 있으면 그 자리에 주저앉고, 모두 비었을 때만 staggerFallSeconds 동안 떨어진다.
// 게임플레이 쪽은 읽기 전용 상태(Stage·StageTime·CurrentThreshold·GaugeRatio)만 낸다. 머리 위 막대의 주기 갱신·위치는 UI 쪽(PursuerHudAnchor)이 맡고,
// 여기서는 피격 순간에만 막대를 경직 게이지 기준으로 한 번 다시 그린다. 경직 표시는 EnemyUI의 기존 브레이크 표시(ShowKnockDown·HideKnockDown)를 쓴다.
// 수치는 추격 패턴 데이터(PursuerHuntDataSO, Enemy Tool 편집)다. 체력 SO의 최대 체력은 한 번에 잃을 수 있는 양(경직 게이지에 들어가는 한 타 상한)으로만 쓰인다.
public class PursuerHealth : EnemyHealth
{
    /// <summary>경직 단계: None(평상) → Down(주저앉음) → Reboot(재기동) → None.</summary>
    public enum StaggerStage { None, Down, Reboot }

    // 추격 SO가 없을 때의 문턱(PursuerHuntDataSO 코드 기본값과 같다). 이때는 게이지가 쌓이지 않으므로 표시값 계산에만 쓰인다.
    private const float DefaultStaggerThreshold = 220f;
    private const float DefaultStaggerThresholdAfterStagger = 120f;
    private static readonly Vector2[] AttachDirections = { Vector2.down, Vector2.up, Vector2.left, Vector2.right };

    [Header("Pursuer")]
    [Tooltip("경직 수치를 읽는 추격 패턴입니다(비우면 같은 적에서 찾는다).")]
    [SerializeField] private PursuerHuntAbility hunt;
    [Tooltip("경직 표시(EnemyUI의 브레이크 표시 묶음). 풀 재사용 때 남은 표시를 바로 숨기는 데 씁니다.")]
    [SerializeField] private CanvasGroup staggerDisplay;

    private EnemyController owner;
    private EnemyUI ui;
    private bool baseGravityOn;
    private bool diedThisHit;
    private bool falling;
    private bool displayShown;
    private float gauge;
    private float gaugeTime;
    private float staggerStart;
    private float stageStart;
    private float downEnd;
    private float staggerEnd;
    private float fallEnd;
    private float immuneUntil = float.NegativeInfinity;

    /// <summary>지금의 경직 단계(읽기 전용). None이 아니면 경직 중이다.</summary>
    public StaggerStage Stage { get; private set; }
    public bool IsStaggered => Stage != StaggerStage.None;
    /// <summary>지금 단계가 시작된 뒤 지난 시간(초). 평상(None)이면 0.</summary>
    public float StageTime => Stage != StaggerStage.None ? Mathf.Max(0f, Time.time - stageStart) : 0f;
    /// <summary>이번 생성에서 끝까지 마친 경직 횟수(재기동이 끝날 때 오른다).</summary>
    public int StaggerCount { get; private set; }
    public float LastLostHealth { get; private set; }
    public bool IsStaggerImmune => !IsStaggered && Time.time < immuneUntil;
    /// <summary>경직이 끝날 때까지(주저앉음 + 재기동) 남은 시간(초).</summary>
    public float StaggerRemaining => IsStaggered ? Mathf.Max(0f, staggerEnd - Time.time) : 0f;
    public PursuerHuntDataSO Settings => hunt != null ? hunt.Settings : null;

    /// <summary>지금 적용되는 경직 문턱: 이번 생성의 첫 경직이면 staggerThreshold, 그 뒤면 staggerThresholdAfterStagger.</summary>
    public float CurrentThreshold
    {
        get
        {
            var settings = Settings;
            bool first = StaggerCount == 0;
            float threshold = settings != null
                ? (first ? settings.staggerThreshold : settings.staggerThresholdAfterStagger)
                : (first ? DefaultStaggerThreshold : DefaultStaggerThresholdAfterStagger);
            return Mathf.Max(1f, threshold);
        }
    }

    /// <summary>경직 게이지 ÷ 지금 문턱(0~1, 감쇠 반영). 경직 중에는 0.</summary>
    public float GaugeRatio => Mathf.Clamp01(StaggerGauge / CurrentThreshold);

    /// <summary>지금의 경직 게이지(감쇠 반영, 읽기만 한다).</summary>
    public float StaggerGauge
    {
        get
        {
            var settings = Settings;
            if (settings == null || IsStaggered) return 0f;
            return Mathf.Max(0f, gauge - settings.staggerDecayPerSecond * Mathf.Max(0f, Time.time - gaugeTime));
        }
    }

    protected override void Awake()
    {
        base.Awake();
        owner = GetComponentInParent<EnemyController>(true);
        if (hunt == null && owner != null) hunt = owner.GetComponent<PursuerHuntAbility>();
        ui = owner != null ? owner.GetComponentInChildren<EnemyUI>(true) : null;
        baseGravityOn = owner != null && owner.GravityOn;
    }

    public override void TakeDamage(WeaponBaseSO.DamageInfo damageInfo, Vector3 hitPosition)
    {
        // 피드백(숫자·번쩍임)은 기존 처리 그대로 내고, 줄어든 체력만큼을 경직 게이지에 넣은 뒤 체력을 되돌린다.
        currentHP = maxHP;
        diedThisHit = false;
        try { base.TakeDamage(damageInfo, hitPosition); }
        finally
        {
            float lost = diedThisHit ? maxHP : Mathf.Max(0f, maxHP - currentHP);
            currentHP = maxHP;
            if (lost > 0f)
            {
                LastLostHealth = lost;
                AddStagger(lost);
                // 기존 처리가 그린 체력 막대(늘 거의 가득)를 경직 게이지 막대로 한 번 다시 그린다. 유지·경직 중 차오름은 PursuerHudAnchor가 한다.
                if (ui != null) ui.ShowHP(BarRatio(), IsBossEnemy);
            }
        }
    }

    // 사망 처리(처치 알림·파괴 피드백) 없이 체력만 되돌린다.
    protected override void Die()
    {
        diedThisHit = true;
        currentHP = maxHP;
    }

    public override void ResetHealth()
    {
        base.ResetHealth();
        ClearStagger(true);
        LastLostHealth = 0f;
    }

    /// <summary>경직 단계·횟수·게이지·면역을 지운다(풀 재사용·등장). AI는 재개하지 않는다(등장 처리가 재개한다).</summary>
    public void ClearStagger(bool resetDisplay)
    {
        Stage = StaggerStage.None;
        StaggerCount = 0;
        falling = false;
        gauge = 0f;
        gaugeTime = 0f;
        staggerStart = 0f;
        stageStart = 0f;
        downEnd = 0f;
        staggerEnd = 0f;
        fallEnd = 0f;
        immuneUntil = float.NegativeInfinity;
        if (owner != null) owner.GravityOn = baseGravityOn;
        if (!resetDisplay || !displayShown) return;
        displayShown = false;
        if (ui != null) ui.HideKnockDown();
        if (staggerDisplay != null)
        {
            staggerDisplay.DOKill();
            staggerDisplay.alpha = 0f;
        }
    }

    // 피격 순간의 막대 값: 평상이면 1 − 게이지 비율(남은 여유), 경직 중이면 주저앉음 + 재기동 진행률(PursuerHudAnchor와 같은 식 — 다시 차오른다).
    private float BarRatio()
    {
        if (!IsStaggered) return 1f - GaugeRatio;
        float total = staggerEnd - staggerStart;
        return total > 0f ? Mathf.Clamp01((Time.time - staggerStart) / total) : 1f;
    }

    private void AddStagger(float amount)
    {
        var settings = Settings;
        if (settings == null || owner == null || IsStaggered || Time.time < immuneUntil) return;
        // 등장·다른 정지 중에는 쌓지 않는다(정지를 경직 종료가 풀어 버리지 않게).
        var brain = owner.Brain;
        // 짧은 피격 경직 중에도 게이지는 쌓이고, 문턱을 넘으면 고유 경직이 우선한다.
        if (brain == null || brain.isPaused || !owner.isActiveAndEnabled) return;
        float now = Time.time;
        gauge = StaggerGauge + amount;
        gaugeTime = now;
        if (gauge >= CurrentThreshold) BeginStagger(settings);
    }

    private void BeginStagger(PursuerHuntDataSO settings)
    {
        float now = Time.time;
        // 단계를 PauseBrain보다 먼저 정한다: 멈추는 패턴의 OnStop이 경직 중임을 보고(예: 광폭 재덮치기 예약을 건너뜀) 판단한다.
        Stage = StaggerStage.Down;
        staggerStart = now;
        stageStart = now;
        downEnd = now + Mathf.Max(0f, settings.staggerSeconds);
        staggerEnd = downEnd + Mathf.Max(0f, settings.staggerRebootSeconds);
        gauge = 0f;
        gaugeTime = now;
        owner.Brain.PauseBrain();
        owner.Velocity = Vector2.zero;
        owner.externalForce = Vector2.zero;
        // 표면(바닥·천장·벽)에 붙어 있으면 그 자리에 주저앉는다. 4방향이 모두 비었을 때만 잠깐 떨어진다.
        falling = settings.staggerFallSeconds > 0f && !IsAttachedToSurface(settings.staggerAttachReach);
        fallEnd = now + settings.staggerFallSeconds;
        if (falling) owner.GravityOn = true;
        if (ui != null)
        {
            ui.ShowKnockDown();
            displayShown = true;
        }
        if (FeedbackPlayer.Instance != null) FeedbackPlayer.Instance.Play(settings.staggerFeedback, transform, owner);
    }

    // 몸 중심(루트)에서 모터의 기존 환경 광선을 4방향으로 쏴 reach 안에 표면이 하나라도 있으면 붙어 있다고 본다.
    private bool IsAttachedToSurface(float reach)
    {
        var motor = owner != null ? owner.Motor : null;
        if (motor == null || reach <= 0f) return false;
        Vector2 origin = owner.transform.position;
        foreach (var direction in AttachDirections)
            if (motor.RaycastEnvironment(origin, direction, reach).collider != null) return true;
        return false;
    }

    private void Update()
    {
        float now = Time.time;
        if (!IsStaggered)
        {
            // 평상: 쌓인 게이지만 시간에 따라 줄인다(읽기 값 GaugeRatio가 같은 감쇠를 따른다).
            if (gauge > 0f)
            {
                gauge = StaggerGauge;
                gaugeTime = now;
            }
            return;
        }
        if (owner == null) return;
        if (falling && now >= fallEnd)
        {
            falling = false;
            owner.GravityOn = baseGravityOn;
        }
        // 경직 중에는 스스로 움직이지 않는다(떨어지는 동안은 세로 속도만 남긴다).
        owner.Velocity = falling ? new Vector2(0f, owner.Velocity.y) : Vector2.zero;
        if (Stage == StaggerStage.Down && now >= downEnd)
        {
            Stage = StaggerStage.Reboot;
            stageStart = downEnd;
        }
        if (Stage == StaggerStage.Reboot && now >= staggerEnd) EndStagger();
    }

    private void EndStagger()
    {
        var settings = Settings;
        Stage = StaggerStage.None;
        StaggerCount++;
        falling = false;
        owner.GravityOn = baseGravityOn;
        owner.Velocity = Vector2.zero;
        gauge = 0f;
        gaugeTime = Time.time;
        immuneUntil = Time.time + (settings != null ? settings.staggerImmunitySeconds : 0f);
        if (ui != null && displayShown) ui.HideKnockDown();
        displayShown = false;
        var brain = owner.Brain;
        if (brain != null && brain.IsPaused && owner.isActiveAndEnabled) brain.ResumeBrain();
        if (settings != null && FeedbackPlayer.Instance != null) FeedbackPlayer.Instance.Play(settings.staggerEndFeedback, transform, owner);
    }
}
