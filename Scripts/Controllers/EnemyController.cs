using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class EnemyController : CharacterController2D
{
    [Header("Physics Setting")]
    public bool GravityOn = false;
    public float Gravity = -30f;

    [Header("Health")]
    public EnemyHealth enemyHealth;

    [Header("Display")]
    [Tooltip("화면에 보이는 표준 이름(보스 등장 이름표·보스 체력바). 비우면 오브젝트 이름을 쓴다.")]
    [SerializeField] private string displayName;
    public string DisplayName => !string.IsNullOrWhiteSpace(displayName) ? displayName : name.Replace("(Clone)", string.Empty).Trim();

    public EnemyController Poolkey { get; set; }
    /// <summary>
    /// 노릴 대상 재정의(연구소 서버 방어 습격 적 -> 서버 조준점). null이면 Player를 노린다(EnemyTargeting.TargetOf).
    /// 풀로 돌아갈 때(OnDisable) 비운다.
    /// </summary>
    public Transform TargetOverride { get; set; }

    // 자율훈련장과 전투 훈련은 외형이 같은 훈련 표적을 공유합니다.
    public string CodexId => name switch
    {
        "SelfTrainingDummy" => "TrainingDummy",
        "SelfTrainingDummy_Shield" => "TrainingDummy_Shield",
        _ => name
    };
    public EnemyHealth Health => enemyHealth;
    public AiBrain Brain => brain;
    /// <summary>엘리트 속성(2026-12-14). 엘리트로 한 번이라도 등장한 개체에만 있다(일반 등장 때는 속성 None).</summary>
    public EnemyEliteAffix Elite { get; internal set; }
    [SerializeField, Tooltip("TrainingDummy는 종류와 쉴드 상태에 관계없이 끕니다.")]
    private bool weaponKnockbackEnabled = true;
    public bool CanReceiveWeaponKnockback => weaponKnockbackEnabled && !(enemyHealth is TrainingDummyHealth);
    [SerializeField, Tooltip("풀에서 다시 등장할 때 첫 렌더링 전에 Animator의 기본 포즈를 복구합니다.")]
    private bool rebindAnimatorOnSpawn;
    private AnimatorOverrideController animatorOverride;
    // 패턴 Animation 교체용 캐시. Attack0_Windup·Execute·Recover 원본 Clip을 처음 교체할 때 한 번만 이름으로 찾아 둔다.
    private AnimationClip[] attackOriginals;
    // ApplyOverrides에 넘길 (원본, 새 Clip) 3쌍. 매번 비우고 다시 채워 할당하지 않는다.
    private readonly List<KeyValuePair<AnimationClip, AnimationClip>> attackOverrides = new(3);
    [Header("몸통 접촉 피해")]
    [Tooltip("Swarmer·Bulwark처럼 몸통 접촉 자체가 공격인 적만 켭니다.")]
    [SerializeField] private bool continuousBodyDamage;
    public bool ContinuousBodyDamage => continuousBodyDamage;
    public bool CanDealContactDamage => canTouchDamage && isActiveAndEnabled
        && (brain == null || !brain.IsPaused) && (enemyHealth == null || enemyHealth.currentHP > 0f);
    private TouchDamage[] contactSources;
    private bool canTouchDamage = true;
    private EnemyShieldSystem shieldSystem;
    private EnemySpawnController spawnController;
    private EnemyTeleporter teleporter;
    private WeaponBaseSO.DamageInfo damageInfo;
    private AiBrain brain;
    private Action waveDeathHandler;
    private float initialGravity = 0f;

    [Header("쉴드 브레이크 낙하")]
    [SerializeField, Tooltip("중력 없이 나는 적이 쉴드 브레이크 동안 중력(-55)으로 바닥이나 통과 발판에 떨어집니다. 평소 비행 규칙은 그대로입니다.")]
    private bool fallOnShieldBreak;
    [SerializeField, Min(0f), Tooltip("브레이크로 바닥에 떨어진 비행 적이 브레이크가 끝날 때 되찾을 대기 높이(바닥에서 몸 원점까지, 칸)입니다. 0이면 누운 높이에 그대로 남습니다.")]
    private float breakRecoverHeight;
    [SerializeField, Min(.05f), Tooltip("브레이크가 끝나기 전 이 시간(초) 동안 대기 자세로 일어서며 breakRecoverHeight까지 떠오릅니다.")]
    private float breakRecoverTime = .6f;
    private bool breakFalling;
    private bool heavyStaggered;
    private bool heavyFalling;
    // 공중 적 강경직 낙하(2026-12-16 사용자: 강경직이면 땅까지 떨어져야 함). 바닥에 닿을 때까지 경직을 늘리고, 닿은 뒤 잠깐 누웠다가 회복한다.
    private const float HeavyFallMaxTime = 3f;   // 바닥이 없는 곳(구덩이 위 등)에서 끝없이 경직되지 않게 하는 상한
    private const float HeavyLandHold = .3f;
    private float heavyFallDeadline;
    private float heavyLandEndTime = -1f;
    private bool touchSuppressedByFreeze;
    private bool touchSuppressedByBreak;
    private bool touchSuppressedByHeavyStagger;
    private bool oneWayLandingRequested;
    private bool baseOneWayLanding;
    private bool baseFloorDetection;
    public bool FallOnShieldBreak => fallOnShieldBreak;
    // 검증용: 브레이크로 떨어지는 중인지, 패턴이 통과 발판 착지를 요청했는지
    public bool IsBreakFalling => breakFalling;
    // 검증용: 브레이크가 끝나기 전에 일어서며 대기 높이로 떠오르는 중인지
    public bool IsBreakRising => breakRising;
    public float BreakRecoverHeight => breakRecoverHeight;
    /// <summary>경직: 강(Heavy)으로 브레이크처럼 날아가 약 0.5초 회복 대기 중인지.</summary>
    public bool IsHeavyStaggered => heavyStaggered;
    /// <summary>쉴드 브레이크 또는 강경직 다운 상태인지(물리·접촉피해 공통 소유자 판정).</summary>
    public bool IsKnockedDown => (shieldSystem != null && shieldSystem.IsBreaking) || heavyStaggered;
    public bool IsOneWayLandingRequested => oneWayLandingRequested;
    private bool plungeDragged;
    private float plungeDragTargetY;
    private float plungeDragMaxSpeed = 48f;
    private bool plungeDragTouchSuppressed;
    public bool IsPlungeDragged => plungeDragged;
    /// <summary>슈퍼아머(쉴드를 쓰는 적, 쉴드 속성 엘리트 포함)가 없고 강제 이동이 허용된 생존 적만 공중 내려찍기 동반 하강 대상이 됩니다.</summary>
    public bool CanBePlungeDragged => isActiveAndEnabled && CanReceiveWeaponKnockback && enemyHealth != null
        && enemyHealth.currentHP > 0f && !enemyHealth.IsDamageBlocked && !enemyHealth.HasSuperArmor
        && (brain == null || !brain.isPaused);    private bool forwardPushed;
    private float forwardPushTargetX;
    private int forwardPushFacing = 1;
    private float forwardPushMaxSpeed = 38f;
    public bool IsForwardPushed => forwardPushed;
    /// <summary>쉴드가 없고 강제 이동이 허용된 생존 적만 전방 투척 밀기 대상이 됩니다.</summary>
    public bool CanBeForwardPushed => CanBePlungeDragged && !plungeDragged;
    private bool mobileStrikeCarried;
    private Vector2 mobileStrikeTarget;
    private float mobileStrikeMaxSpeed = 48f;
    private float mobileStrikeCarryExpireTime;
    private bool mobileStrikeAllowOneWay;
    private bool mobileStrikeTouchSuppressed;
    private bool mobileStrikeHoldApplied;
    public bool IsMobileStrikeCarried => mobileStrikeCarried;
    /// <summary>본래 쉴드 적(BaseUsesShield)을 제외한 생존 적(추가 속성 엘리트 포함)만 기동타격 강제 이동·경직 대상이 됩니다.</summary>
    public bool CanBeMobileStrikeCarried => isActiveAndEnabled && CanReceiveWeaponKnockback && enemyHealth != null
        && enemyHealth.currentHP > 0f && !enemyHealth.IsDamageBlocked && !enemyHealth.HasInnateShield
        && (EnemyPool.Instance == null || !EnemyPool.Instance.IsSpawning(this))
        && (brain == null || !brain.isPaused || enemyHealth.IsBreakStaggerable);

    protected override void Awake()
    {
        base.Awake();
        OnWallHit += EndForwardPush;
        initialGravity = Gravity;
        // 평소 값은 Awake에서 정한 그대로 둔다(브레이크 낙하·패턴 요청이 끝나면 이 값으로 돌아간다).
        baseOneWayLanding = motor.SupportsOneWayPlatforms;
        baseFloorDetection = floorDetectionSpeedControl;
        brain = GetComponent<AiBrain>();
        spawnController = GetComponent<EnemySpawnController>();
        teleporter = GetComponent<EnemyTeleporter>();
        contactSources = GetComponentsInChildren<TouchDamage>(true);

        if (overrideAnimator != null)
        {
            animatorOverride = Instantiate(overrideAnimator);
            animator.runtimeAnimatorController = animatorOverride;
        }

        if (enemyHealth == null)
            return;

        shieldSystem = enemyHealth.ShieldComponent;
        if (shieldSystem == null) return;
        shieldSystem.OnBreak += HandleBreak;
        shieldSystem.OnBreakEnd += HandleBreakEnd;
    }
    // 순간이동 연출의 고속 이동(EnemyTeleporter 연출 모듈이 시작한다). 물리 단계마다 곡선 위 다음 자리까지 가는 속도를 정하므로
    // 패턴이 Update에서 Velocity를 지워도 끊기지 않고, 벽과 바닥은 RaycastMotor2D가 그대로 막는다.
    private bool travelling;
    private Vector2 travelFrom, travelTo;
    private float travelDuration, travelElapsed;
    private AnimationCurve travelCurve;
    public bool IsTravelling => travelling;

    /// <summary>지금 자리에서 target까지 duration초 동안 곡선(시간 0~1에 대한 진행 0~1, 비우면 일정 속도)을 따라 옮긴다. 도착한 다음 물리 단계에 멈추고 IsTravelling이 꺼진다.</summary>
    public void BeginTravel(Vector2 target, float duration, AnimationCurve curve = null)
    {
        travelling = true;
        travelFrom = transform.position;
        travelTo = target;
        travelDuration = Mathf.Max(duration, Time.fixedDeltaTime);
        travelElapsed = 0f;
        travelCurve = curve;
        externalForce = Vector2.zero;
    }

    /// <summary>고속 이동을 바로 멈춘다(취소).</summary>
    public void EndTravel()
    {
        if (!travelling) return;
        travelling = false;
        Velocity = Vector2.zero;
    }

    protected override Vector2 CalculateVelocity()
    {
        if (mobileStrikeCarried)
        {
            if (!isActiveAndEnabled || enemyHealth == null || enemyHealth.currentHP <= 0f || enemyHealth.HasInnateShield || Time.time >= mobileStrikeCarryExpireTime)
            {
                EndMobileStrikeCarry(false);
            }
            else
            {
                externalForce = Vector2.zero;
                float fixedDt = Mathf.Max(Time.fixedDeltaTime, 1e-4f);
                Vector2 delta = mobileStrikeTarget - (Vector2)transform.position;
                if (mobileStrikeAllowOneWay && IsGrounded && delta.y < 0f) delta.y = 0f;
                Vector2 desiredVel = delta / fixedDt;
                if (desiredVel.sqrMagnitude > mobileStrikeMaxSpeed * mobileStrikeMaxSpeed)
                    desiredVel = desiredVel.normalized * mobileStrikeMaxSpeed;
                Velocity = desiredVel;
                return Velocity;
            }
        }
        if (plungeDragged)
        {
            if (!isActiveAndEnabled || enemyHealth == null || enemyHealth.currentHP <= 0f || enemyHealth.HasSuperArmor)
            {
                EndPlungeDrag(false);
            }
            else
            {
                externalForce = Vector2.zero;
                float fixedDt = Mathf.Max(Time.fixedDeltaTime, 1e-4f);
                float deltaY = plungeDragTargetY - transform.position.y;
                // Y축 하강만 동반하며 X축 몹 모으기·상향 견인은 하지 않는다.
                if (IsGrounded || deltaY > 0f) deltaY = 0f;
                float vy = Mathf.Clamp(deltaY / fixedDt, -plungeDragMaxSpeed, 0f);
                Velocity = new Vector2(0f, vy);
                return Velocity;
            }
        }
        if (forwardPushed)
        {
            if (!isActiveAndEnabled || enemyHealth == null || enemyHealth.currentHP <= 0f || enemyHealth.HasSuperArmor)
            {
                EndForwardPush();
            }
            else
            {
                externalForce = Vector2.zero;
                float fixedDt = Mathf.Max(Time.fixedDeltaTime, 1e-4f);
                float signedRemaining = (forwardPushTargetX - transform.position.x) * forwardPushFacing;
                // 전방(해머 진행 방향)으로만 밀며, 이미 회전 위치 앞쪽에 있는 적은 절대 뒤로 당기지 않는다.
                if (signedRemaining <= 0.04f)
                {
                    EndForwardPush();
                }
                else
                {
                    float vx = forwardPushFacing * Mathf.Min(forwardPushMaxSpeed, signedRemaining / fixedDt);
                    float vy = GravityOn || breakFalling || heavyFalling ? Velocity.y + Gravity * Time.deltaTime : 0f;
                    Velocity = new Vector2(vx, vy);
                    return Velocity;
                }
            }
        }
        if (travelling)
        {
            externalForce = Vector2.zero;
            // 마지막 단계로 도착한 다음 단계: 멈추고 끝낸다(남은 속도로 더 가지 않게).
            if (travelElapsed >= travelDuration)
            {
                travelling = false;
                Velocity = Vector2.zero;
                return Velocity;
            }
            float fixedDt = Mathf.Max(Time.fixedDeltaTime, 1e-4f);
            travelElapsed = Mathf.Min(travelElapsed + fixedDt, travelDuration);
            float progress = travelElapsed >= travelDuration ? 1f : travelElapsed / travelDuration;
            if (travelCurve != null && progress < 1f) progress = travelCurve.Evaluate(progress);
            Vector2 point = Vector2.LerpUnclamped(travelFrom, travelTo, progress);
            Velocity = (point - (Vector2)transform.position) / fixedDt;
            return Velocity;
        }
        if (breakRecoverHeight > 0f && RiseFromBreak()) return Velocity;
        Velocity.y += GravityOn || breakFalling || heavyFalling ? Gravity * Time.deltaTime : 0;
        // 착지 콜백이 Recover로 바꾸기 전에 이번 물리 이동의 공격 구간과 피해량을 보존한다.
        foreach (var source in contactSources)
            if (source != null) source.CaptureBodyContactStep();
        return Velocity;
    }
    public const float HitDuration = 0.32f;
    public const float HeavyHitDuration = 0.50f;
    private static readonly int HitState = Animator.StringToHash("Base Layer.Hit");
    private static readonly int IdleState = Animator.StringToHash("Base Layer.Idle");
    private static readonly int BreakState = Animator.StringToHash("Base Layer.Break");
    // 엘리트 쉴드 속성 적의 브레이크 중 경직(2026-12-15). AI는 브레이크로 이미 멈춰 있어 경직 자세만 보이고, 끝나면 Break 자세로 돌아간다.
    private float breakHitEndTime;
    private Coroutine breakHitRoutine;

    internal void EnterHit() => EnterHit(StaggerStrength.Light, Vector2.zero, 0);

    /// <summary>
    /// 경직 강도에 따라 피격 경직에 진입한다.
    /// - 약(Light): 기존 짧은 경직(0.32s, Hit 자세).
    /// - 강(Heavy): 쉴드 브레이크와 같은 발사 물리(knockbackForce, Gravity -55, 접촉피해 비활성)를 적용하고 약 0.5초 뒤 회복한다.
    /// 쉴드 브레이크와 중첩될 때는 각 소유자 플래그로 물리·접촉피해를 합산 관리해 브레이크 종료/중력을 침범하지 않는다.
    /// 브레이크 방식 발사 넉백을 적용했으면 true를 반환한다.
    /// </summary>
    internal bool EnterHit(StaggerStrength strength, Vector2 knockbackOrigin, int knockbackFacing)
    {
        if (!isActiveAndEnabled || plungeDragged || forwardPushed || mobileStrikeCarried || brain == null)
            return false;
        bool isHeavy = strength == StaggerStrength.Heavy;
        if (brain.isPaused)
        {
            // 등장 정지·본래 쉴드 적의 브레이크는 그대로 무시한다.
            // 엘리트 쉴드 속성 적의 브레이크 중에는 브레이크 소유권을 건드리지 않고 경직 자세·강경직 발사만 겹친다.
            if (enemyHealth != null && enemyHealth.IsBreakStaggerable)
            {
                EnterBreakHit(isHeavy, knockbackOrigin, knockbackFacing);
                return isHeavy && CanReceiveWeaponKnockback;
            }
            return false;
        }
        if (isHeavy)
        {
            EnterHeavyStagger(knockbackOrigin, knockbackFacing);
            return CanReceiveWeaponKnockback;
        }
        // 이미 강경직으로 날아가는 중에는 약경직이 강경직 자세·속도·남은 시간을 덮어쓰지 않는다.
        if (heavyStaggered)
        {
            brain.EnterHit(HitDuration);
            return false;
        }
        brain.EnterHit(HitDuration);
        // 행동 종료 후에도 남을 수 있는 순간이동 예약을 취소한다.
        if (teleporter != null && teleporter.IsTeleporting) teleporter.Cancel();
        Velocity = Vector2.zero;
        animator.ResetTrigger("Idle");
        animator.ResetTrigger("Spawn");
        animator.SetInteger("Attack0", 0);
        animator.Play(HitState, 0, 0f);
        return false;
    }

    private void EnterHeavyStagger(Vector2 knockbackOrigin, int knockbackFacing)
    {
        brain.EnterHit(HeavyHitDuration);
        if (teleporter != null && teleporter.IsTeleporting) teleporter.Cancel();
        heavyStaggered = true;
        touchSuppressedByHeavyStagger = true;
        if (CanReceiveWeaponKnockback && !GravityOn)
        {
            heavyFalling = true;
            heavyFallDeadline = Time.time + HeavyFallMaxTime;
            heavyLandEndTime = -1f;
        }

        animator.ResetTrigger("Idle");
        animator.ResetTrigger("Spawn");
        animator.SetInteger("Attack0", 0);
        if (animator.isActiveAndEnabled)
        {
            if (animator.HasState(0, BreakState)) animator.Play(BreakState, 0, 0f);
            else if (animator.HasState(0, HitState)) animator.Play(HitState, 0, 0f);
        }

        ApplyBreakStyleLaunch(knockbackOrigin, knockbackFacing);
        RefreshKnockdownAndTouchState();
    }

    /// <summary>
    /// 공중 적 강경직: 아직 떨어지는 중이거나 막 착지해 누워 있는 동안 true(AiBrain이 경직을 끝내지 않는다, 2026-12-16).
    /// 예전에는 경직 0.5초가 끝나면 떨어지던 중에도 그 자리에서 멈춰 다시 떴다.
    /// </summary>
    internal bool HoldsHeavyFall()
    {
        if (!heavyFalling || !isActiveAndEnabled || enemyHealth == null || enemyHealth.currentHP <= 0f || Time.time >= heavyFallDeadline)
            return false;
        if (!IsGrounded) { heavyLandEndTime = -1f; return true; }
        if (heavyLandEndTime < 0f) heavyLandEndTime = Time.time + HeavyLandHold;
        return Time.time < heavyLandEndTime;
    }

    internal void ExitHit()
    {
        bool wasHeavyFalling = heavyFalling;
        heavyStaggered = false;
        heavyFalling = false;
        touchSuppressedByHeavyStagger = false;
        if (wasHeavyFalling && !breakFalling) { Velocity = Vector2.zero; externalForce.y = 0f; }
        RefreshKnockdownAndTouchState();
        // 쉴드 브레이크 진입(PauseBrain) 중 호출된 ExitHit이면 방금 재생한 Break 자세를 Idle로 덮지 않는다.
        if (shieldSystem == null || !shieldSystem.IsBreaking)
            ReleaseAnimatorPose();
    }

    /// <summary>
    /// 지금 자세를 Idle로 평가해 둔다(2026-12-15). 패턴 시작의 Override 다시 바인딩과 풀 재등장은 그 순간 자세를 Write Defaults 기본값으로 잡으므로,
    /// 경직·브레이크처럼 Idle이 기록하지 않는 값을 바꾼 자세가 남은 채 바인딩되면 그 값을 기록하지 않는 이후 모든 상태에 남는다.
    /// </summary>
    internal void ReleaseAnimatorPose()
    {
        if (animator == null || !animator.isActiveAndEnabled) return;
        animator.Play(IdleState, 0, 0f);
        animator.Update(0f);
    }

    private void EnterBreakHit(bool isHeavy = false, Vector2 knockbackOrigin = default, int knockbackFacing = 0)
    {
        // 브레이크 소유권(isBreaking, breakEndTime, Gravity, 접촉피해 비활성)은 그대로 두고 경직 자세와 강경직 발사만 겹친다.
        if (teleporter != null && teleporter.IsTeleporting) teleporter.Cancel();
        if (animator.isActiveAndEnabled)
            animator.Play(HitState, 0, 0f);
        if (isHeavy)
            ApplyBreakStyleLaunch(knockbackOrigin, knockbackFacing);
        float dur = isHeavy ? HeavyHitDuration : HitDuration;
        breakHitEndTime = Mathf.Max(breakHitEndTime, Time.time + dur);
        breakHitRoutine ??= StartCoroutine(BreakHitRoutine());
    }

    private IEnumerator BreakHitRoutine()
    {
        while (Time.time < breakHitEndTime) yield return null;
        breakHitRoutine = null;
        // 브레이크가 끝났으면 HandleBreakEnd가 이미 Idle로 풀었다.
        if (shieldSystem != null && shieldSystem.IsBreaking && animator.isActiveAndEnabled && animator.HasState(0, BreakState))
            animator.Play(BreakState, 0, 0f);
    }

    public void ApplyWeaponKnockback(WeaponBaseSO.DamageInfo info)
    {
        // 쉴드를 쓰는 적(슈퍼아머)은 소진·브레이크 중에도 일반 피격 넉백을 받지 않는다(쉴드 속성 엘리트는 브레이크 동안 받음, 다른 엘리트는 일반 적과 같음).
        // 쉴드 브레이크 순간의 기존 전용 외력은 HandleBreak에서 별도로 처리한다.
        if (plungeDragged || forwardPushed || mobileStrikeCarried || !CanReceiveWeaponKnockback || enemyHealth == null || enemyHealth.HasSuperArmorAgainst(info) ||
            IgnoreExternalForces || !isActiveAndEnabled || info.knockbackFacing == 0 ||
            info.sourceWeapon == null)
            return;

        float power = info.sourceWeapon.knockbackPower;
        if (power <= 0f || float.IsNaN(power) || float.IsInfinity(power))
            return;

        float offset = transform.position.x - info.knockbackOrigin.x;
        float direction = Mathf.Abs(offset) > 0.001f ? Mathf.Sign(offset) : info.knockbackFacing;
        // 연타와 방향 전환 모두 마지막 무기 타격을 기준으로 한다. 세로 외력은 보존한다.
        externalForce.x = direction * power;
    }

    // 쉴드 브레이크와 경직: 강(Heavy)이 공용으로 쓰는 날아감 발사 물리(Dummy는 위치 불변).
    private void ApplyBreakStyleLaunch(Vector2 origin, int fallbackFacing)
    {
        Velocity = Vector2.zero;
        externalForce = Vector2.zero;
        if (!CanReceiveWeaponKnockback) return;

        Vector2 sourcePos = origin;
        if (sourcePos == Vector2.zero && GameManager.Instance != null && GameManager.Instance.Player != null)
            sourcePos = GameManager.Instance.Player.transform.position;

        float horiz = Mathf.Abs(knockbackForce.x) > 0.01f ? Mathf.Abs(knockbackForce.x) : 10f;
        float vert = Mathf.Abs(knockbackForce.y) > 0.01f ? Mathf.Abs(knockbackForce.y) : 10f;
        if (heavyFalling && !breakFalling) vert = Mathf.Min(vert, 5f);
        float offset = transform.position.x - sourcePos.x;
        float dir = Mathf.Abs(offset) > 0.05f ? Mathf.Sign(offset) : (fallbackFacing != 0 ? Mathf.Sign(fallbackFacing) : -Facing);
        AddKnockback(new Vector2(dir * horiz, vert));
    }

    // 쉴드 브레이크·강경직·강제 이동·등장 정지의 소유자 플래그를 합산해 중력·지면·접촉 피해를 단일 경로로 결정한다.
    private void RefreshKnockdownAndTouchState()
    {
        if (touchSuppressedByFreeze)
            Gravity = 0f;
        else
            Gravity = IsKnockedDown ? -55f : initialGravity;
        ApplyGroundBody();
        bool anySuppressed = touchSuppressedByFreeze || touchSuppressedByBreak || touchSuppressedByHeavyStagger
            || plungeDragTouchSuppressed || mobileStrikeTouchSuppressed;
        CanTouchDamageActive(!anySuppressed);
    }

    private void HandleBreak()
    {
        touchSuppressedByBreak = true;
        // 비행 적은 브레이크 동안만 중력을 받아 바닥(통과 발판 포함)에 떨어진다. 지상 적은 원래대로 GravityOn을 쓴다.
        // 엘리트 쉴드 속성으로 생긴 쉴드도 브레이크 동안 떨어진다(2026-12-16 사용자: 공중 적은 강경직·브레이크에 땅으로, Swarmer 등 비행 적은 옵션이 꺼져 있었다).
        if (CanReceiveWeaponKnockback && (fallOnShieldBreak || shieldSystem.IsEliteGrantedShield) && !GravityOn)
            breakFalling = true;
        Vector2 playerPos = GameManager.Instance != null && GameManager.Instance.Player != null
            ? (Vector2)GameManager.Instance.Player.transform.position : Vector2.zero;
        ApplyBreakStyleLaunch(playerPos, 0);
        RefreshKnockdownAndTouchState();
    }
    private void HandleBreakEnd()
    {
        // 브레이크 종료시 호출
        // 브레이크 중 경직이 남아 있으면 끝낸다(2026-12-15).
        if (breakHitRoutine != null)
        {
            StopCoroutine(breakHitRoutine);
            breakHitRoutine = null;
        }
        touchSuppressedByBreak = false;
        // Break·경직 자세에서만 바뀐 값(공용 EnemyBreak의 몸 기울기 등)이 다음 패턴의 다시 바인딩 기본값으로 남지 않게 Idle을 먼저 평가한다(2026-12-15).
        ReleaseAnimatorPose();
        // 떨어져 있던 비행 적은 그 자리에서 멈춘 채 다시 뜬다(이후 순찰이 원래 높이로 데려간다).
        if (breakFalling)
        {
            breakFalling = false;
            if (!heavyFalling) Velocity = Vector2.zero;
        }
        if (breakRising)
        {
            breakRising = false;
            Velocity = Vector2.zero;
        }
        RefreshKnockdownAndTouchState();
    }

    // 브레이크 회복 높이(2026-12-22 사용자: Supervisor가 브레이크에서 회복하며 땅에 파묻힘).
    // 평소 중력이 0인 비행 적도 브레이크 동안에는 바닥에 떨어져 눕는다. 끝나면 누운 높이에 그대로 서서 몸이 바닥에 묻혔고,
    // 지금 높이를 그대로 쓰는 다음 패턴(접근 베기·전방 돌진 등)도 묻힌 채 나갔다.
    // 끝나기 breakRecoverTime초 전부터 대기 자세로 일어서며 바닥 + breakRecoverHeight까지 떠올라, 끝나는 순간 등장 때와 같은 자세·높이가 된다.
    private const float BreakFloorProbe = 40f;
    private bool breakRising;
    private float breakRiseFromY;
    private float breakRiseToY;
    private float breakRiseDuration;

    private bool RiseFromBreak()
    {
        if (touchSuppressedByFreeze || shieldSystem == null || !shieldSystem.IsBreaking) return false;
        float remaining = shieldSystem.BreakRemainingTime;
        if (!breakRising)
        {
            if (remaining > breakRecoverTime) return false;
            // 몸 판정 상자 아래에서 가장 높은 면(통과 발판 규칙 포함)이 기준이다. 바닥이 없으면 예전처럼 둔다.
            float clearance = motor.GetGroundClearance(BreakFloorProbe);
            if (float.IsInfinity(clearance)) return false;
            breakRising = true;
            breakRiseFromY = transform.position.y;
            breakRiseToY = col.bounds.min.y - clearance + breakRecoverHeight;
            breakRiseDuration = remaining;
            if (animator != null && animator.isActiveAndEnabled) animator.CrossFadeInFixedTime(IdleState, remaining, 0, 0f);
        }
        // 마지막 두 물리 단계는 도착한 높이에 머문다(끝나는 프레임에 남는 거리가 없게).
        float fixedDt = Mathf.Max(Time.fixedDeltaTime, 1e-4f);
        float hold = fixedDt * 2f;
        float left = Mathf.Clamp01((remaining - hold) / Mathf.Max(fixedDt, breakRiseDuration - hold));
        // 천천히 들썩였다가 빠르게 뜨고 감속한다. 몸이 서는 속도보다 앞서 떠서 아래 끝이 바닥으로 들어가지 않는다.
        float y = Mathf.Lerp(breakRiseToY, breakRiseFromY, left * left * left * (4f - 3f * left));
        externalForce = Vector2.zero;
        Velocity = new Vector2(0f, (y - transform.position.y) / fixedDt);
        return true;
    }
    public void ApplyAttackAnimation(AnimationSetSO set)
    {
        // 예전에는 인덱서(이름)로 3번 넣어 넣을 때마다 다시 바인딩(3회, 비용은 Transform 수에 비례)했다.
        // 같은 원본 Clip에 같은 순서·같은 Clip을 ApplyOverrides로 한 번에 넣어 다시 바인딩을 1회로 줄인다(최종 Override 결과는 같다).
        // 같은 Clip이어도 건너뛰지 않고 늘 다시 바인딩한다. 예전 세 번의 바인딩 사이에는 Animator 평가가 없었으므로
        // 패턴 시작 순간의 자세를 기본값으로 잡는 결과도 예전과 같다.
        if (attackOriginals == null)
            attackOriginals = FindAttackOriginals();
        attackOverrides.Clear();
        AddAttackOverride(attackOriginals[0], set.windup);
        AddAttackOverride(attackOriginals[1], set.execute);
        AddAttackOverride(attackOriginals[2], set.recover);
        // 이름이 맞는 원본이 없으면 인덱서도 바꾸지 않았으므로, 넣을 것이 없을 때는 다시 바인딩하지 않는다.
        if (attackOverrides.Count > 0)
            animatorOverride.ApplyOverrides(attackOverrides);
    }
    private AnimationClip[] FindAttackOriginals()
    {
        var clips = new List<KeyValuePair<AnimationClip, AnimationClip>>();
        animatorOverride.GetOverrides(clips);
        return new[] { FindOriginalClip(clips, "Attack0_Windup"), FindOriginalClip(clips, "Attack0_Execute"), FindOriginalClip(clips, "Attack0_Recover") };
    }
    // 인덱서가 이름으로 찾던 원본 Clip(EnemyBase.controller 안에서 원본 이름은 겹치지 않는다).
    private static AnimationClip FindOriginalClip(List<KeyValuePair<AnimationClip, AnimationClip>> clips, string name)
    {
        foreach (var pair in clips)
            if (pair.Key != null && pair.Key.name == name)
                return pair.Key;
        return null;
    }
    private void AddAttackOverride(AnimationClip original, AnimationClip clip)
    {
        if (original != null)
            attackOverrides.Add(new KeyValuePair<AnimationClip, AnimationClip>(original, clip));
    }
    /// <summary>서버 코어(ServerHealth)에 닿은 근접 판정 피해(같은 적은 ServerHealth.ContactInterval마다 한 번).</summary>
    public void RequestTouchDamage(ServerHealth server, float dmg, bool isBodyContact = true)
    {
        dmg = isBodyContact ? ResolveBodyContactDamage(dmg) : ResolveContactDamage(dmg);
        ApplyContactDamage(server, dmg);
    }

    internal void ApplyBodyContactStep(ServerHealth server, float capturedDamage)
        => ApplyContactDamage(server, capturedDamage);

    private void ApplyContactDamage(ServerHealth server, float dmg)
    {
        if (!CanDealContactDamage || server == null || !float.IsFinite(dmg) || dmg <= 0f) return;
        damageInfo.damageType = DamageType.Normal;
        // 엘리트 공격 배율(2026-12-14). 몸통·근접 접촉 피해는 모두 여기를 지난다.
        damageInfo.damage = dmg * EnemyEliteAffix.DamageScaleOf(this);
        server.TakeContactDamage(this, damageInfo, transform.position);
    }

    private void OnDisable()
    {
        TargetOverride = null;
        ClearPlungeDragSilent();
        // 비활성화로 멈춘 브레이크 중 경직 코루틴을 잊는다(2026-12-15).
        breakHitRoutine = null;
    }

    public void RequestTouchDamage(PlayerHealth player, float dmg, bool isBodyContact = true)
    {
        dmg = isBodyContact ? ResolveBodyContactDamage(dmg) : ResolveContactDamage(dmg);
        ApplyContactDamage(player, dmg);
    }

    // 같은 물리 이동의 마지막 착지 타격만 보존하며 다음 Recover 틱에는 다시 0으로 수집된다.
    internal void ApplyBodyContactStep(PlayerHealth player, float capturedDamage)
        => ApplyContactDamage(player, capturedDamage);

    private void ApplyContactDamage(PlayerHealth player, float dmg)
    {
        if (!CanDealContactDamage || player == null || !float.IsFinite(dmg) || dmg <= 0f) return;
        damageInfo.damageType = DamageType.Normal;
        // 엘리트 공격 배율(2026-12-14). 몸통·근접 접촉 피해는 모두 여기를 지난다.
        damageInfo.damage = dmg * EnemyEliteAffix.DamageScaleOf(this);
        player.TakeDamage(damageInfo, transform.position);
    }

    /// <summary>검·다리 등 별도 무기 판정의 기존 패턴별 피해 설정을 보존한다.</summary>
    public float ResolveContactDamage(float defaultDamage)
    {
        var pattern = brain != null ? brain.current : null;
        var settings = pattern != null && pattern.IsRunning ? pattern.Data : null;
        return settings != null && settings.overrideContactDamage ? Mathf.Max(0f, settings.contactDamage) : defaultDamage;
    }

    /// <summary>상시 접촉 적 외에는 실제 몸통 공격 구간에서만 별도 피해를 허용한다.</summary>
    public float ResolveBodyContactDamage(float defaultDamage)
    {
        if (!CanDealContactDamage) return 0f;
        if (continuousBodyDamage) return Mathf.Max(0f, defaultDamage);
        var pattern = brain != null ? brain.current : null;
        return pattern != null && pattern.isActiveAndEnabled && pattern.IsRunning
            && pattern.Data != null && pattern.Data.bodyAttackEnabled && pattern.IsBodyAttackActive
            ? Mathf.Max(0f, pattern.Data.bodyAttackDamage) : 0f;
    }

    public void FacingUpdate(int value)
    {
        Facing = value;
        facingModel.transform.localScale = new Vector3(Facing, 1, 1);
    }

    /// <summary>공중 해머 급강하 낙하 타격에 맞은 비쉴드 적을 RaycastMotor2D 경로로 Y축만 바닥까지 동반 하강시킵니다(X축 몹 모으기 없음).</summary>
    public bool BeginPlungeDrag(float targetY, float maxSpeed = 48f)
    {
        if (!CanBePlungeDragged) return false;
        plungeDragged = true;
        plungeDragTargetY = targetY;
        plungeDragMaxSpeed = Mathf.Max(10f, maxSpeed);
        externalForce = Vector2.zero;
        if (teleporter != null && teleporter.IsTeleporting) teleporter.Cancel();
        brain?.SetExternalHold(true);
        if (!plungeDragTouchSuppressed)
        {
            plungeDragTouchSuppressed = true;
            CanTouchDamageActive(false);
        }
        ApplyGroundBody();
        return true;
    }
    public void UpdatePlungeDragTargetY(float targetY)
    {
        if (!plungeDragged) return;
        plungeDragTargetY = targetY;
    }
    public void EndPlungeDrag(bool applyLandingStagger = false)
    {
        if (!plungeDragged) return;
        plungeDragged = false;
        Velocity = Vector2.zero;
        externalForce = Vector2.zero;
        ApplyGroundBody();
        brain?.SetExternalHold(false);
        if (plungeDragTouchSuppressed)
        {
            plungeDragTouchSuppressed = false;
            RefreshKnockdownAndTouchState();
        }
        if (applyLandingStagger && isActiveAndEnabled && enemyHealth != null && enemyHealth.currentHP > 0f && brain != null && !brain.isPaused)
            EnterHit();
    }
    /// <summary>해머 3타 전방 투척에 맞은 비쉴드 적을 RaycastMotor2D 경로로 회전 중심 위치까지 전방으로만 밀어냅니다.</summary>
    public bool BeginForwardPush(float targetX, int facing, float maxSpeed = 38f)
    {
        if (!CanBeForwardPushed) return false;
        int dir = facing >= 0 ? 1 : -1;
        if ((targetX - transform.position.x) * dir <= 0.12f) return false;
        forwardPushed = true;
        forwardPushTargetX = targetX;
        forwardPushFacing = dir;
        forwardPushMaxSpeed = Mathf.Max(8f, maxSpeed);
        externalForce = Vector2.zero;
        if (teleporter != null && teleporter.IsTeleporting) teleporter.Cancel();
        brain?.SetExternalHold(true);
        return true;
    }
    public void UpdateForwardPushTargetX(float targetX)
    {
        if (!forwardPushed) return;
        // 진행 방향 앞쪽으로만 갱신해 역방향 당김을 막는다.
        if ((targetX - forwardPushTargetX) * forwardPushFacing > 0f)
            forwardPushTargetX = targetX;
    }
    public void EndForwardPush()
    {
        if (!forwardPushed) return;
        forwardPushed = false;
        Velocity.x = 0f;
        externalForce = Vector2.zero;
        if (!plungeDragged) brain?.SetExternalHold(false);
    }
    /// <summary>해머 기어 2단계 [기동타격]에 맞은 적(추가 속성 엘리트 포함, 본래 쉴드 적 제외)을 RaycastMotor2D 경로로 경직·동반 이동시킵니다.</summary>
    public bool BeginMobileStrikeCarry(Vector2 targetPos, float maxSpeed = 48f, bool allowOneWayLanding = false)
    {
        if (!CanBeMobileStrikeCarried) return false;
        if (plungeDragged) EndPlungeDrag(false);
        if (forwardPushed) EndForwardPush();
        heavyStaggered = false;
        heavyFalling = false;
        touchSuppressedByHeavyStagger = false;
        mobileStrikeCarried = true;
        mobileStrikeTarget = targetPos;
        mobileStrikeMaxSpeed = Mathf.Max(10f, maxSpeed);
        mobileStrikeAllowOneWay = allowOneWayLanding;
        mobileStrikeCarryExpireTime = Time.time + 0.35f;
        externalForce = Vector2.zero;
        if (teleporter != null && teleporter.IsTeleporting) teleporter.Cancel();
        if (brain != null && !brain.isPaused)
        {
            brain.SetExternalHold(true);
            mobileStrikeHoldApplied = true;
        }
        if (!mobileStrikeTouchSuppressed)
        {
            mobileStrikeTouchSuppressed = true;
            CanTouchDamageActive(false);
        }
        if (animator != null && animator.isActiveAndEnabled && animator.HasState(0, HitState))
        {
            animator.ResetTrigger("Idle");
            animator.SetInteger("Attack0", 0);
            animator.Play(HitState, 0, 0f);
        }
        ApplyGroundBody();
        return true;
    }
    public void UpdateMobileStrikeCarry(Vector2 targetPos, float maxSpeed = 48f, bool allowOneWayLanding = false)
    {
        if (!mobileStrikeCarried) return;
        mobileStrikeTarget = targetPos;
        mobileStrikeMaxSpeed = Mathf.Max(10f, maxSpeed);
        mobileStrikeCarryExpireTime = Time.time + 0.35f;
        if (mobileStrikeAllowOneWay != allowOneWayLanding)
        {
            mobileStrikeAllowOneWay = allowOneWayLanding;
            ApplyGroundBody();
        }
    }
    public void EndMobileStrikeCarry(bool applyStagger = false)
    {
        if (!mobileStrikeCarried) return;
        mobileStrikeCarried = false;
        mobileStrikeAllowOneWay = false;
        Velocity = Vector2.zero;
        externalForce = Vector2.zero;
        ApplyGroundBody();
        if (mobileStrikeHoldApplied)
        {
            mobileStrikeHoldApplied = false;
            brain?.SetExternalHold(false);
        }
        if (mobileStrikeTouchSuppressed)
        {
            mobileStrikeTouchSuppressed = false;
            RefreshKnockdownAndTouchState();
        }
        if (applyStagger && isActiveAndEnabled && enemyHealth != null && enemyHealth.currentHP > 0f)
            EnterHit();
    }
    private void ClearPlungeDragSilent()
    {
        bool hadHold = plungeDragged || forwardPushed || mobileStrikeHoldApplied;
        plungeDragged = false;
        forwardPushed = false;
        mobileStrikeCarried = false;
        mobileStrikeAllowOneWay = false;
        mobileStrikeHoldApplied = false;
        heavyStaggered = false;
        heavyFalling = false;
        breakRising = false;
        touchSuppressedByBreak = false;
        touchSuppressedByHeavyStagger = false;
        plungeDragTouchSuppressed = false;
        mobileStrikeTouchSuppressed = false;
        if (hadHold) brain?.SetExternalHold(false);
        RefreshKnockdownAndTouchState();
    }
    // 패턴이 잠시 통과 발판 위에 내려앉아야 할 때(Aegis 내려찍기) 켠다. 패턴이 끝나거나 멈출 때 반드시 끈다.
    public void SetOneWayLanding(bool value)
    {
        oneWayLandingRequested = value;
        ApplyGroundBody();
    }
    private void SetBreakFalling(bool value)
    {
        breakFalling = value;
        ApplyGroundBody();
    }
    private void ResetGroundBody()
    {
        ClearPlungeDragSilent();
        breakFalling = false;
        oneWayLandingRequested = false;
        ApplyGroundBody();
    }
    // 평소 값에 브레이크 낙하·패턴 요청·동반 하강을 더해 통과 발판 착지와 착지 때 세로 속도 정리를 정한다.
    // 위로 오를 때는 통과 발판을 늘 지나가므로(모터 규칙) 바닥에서 다시 떠오를 때 걸리지 않는다.
    private void ApplyGroundBody()
    {
        if (motor != null)
        {
            motor.SupportsOneWayPlatforms = baseOneWayLanding || breakFalling || heavyFalling || oneWayLandingRequested || plungeDragged || (mobileStrikeCarried && mobileStrikeAllowOneWay);
            motor.SupportsSlopes = motor.SupportsOneWayPlatforms;   // [경사] 통과 발판에 서는 동안(브레이크·강경직 낙하 포함)만 경사·레일을 걷는다
        }
        floorDetectionSpeedControl = baseFloorDetection || breakFalling || heavyFalling || plungeDragged || (mobileStrikeCarried && mobileStrikeAllowOneWay);
    }
    public void CanTouchDamageActive(bool value)
    {
        canTouchDamage = value;
    }
    public void EnterFreeze()
    {
        // 위치, Velocity, 애니메이션 리셋
        brain.PauseBrain();

        if (shieldSystem != null)
            shieldSystem.IsSpawnLocked = true;

        //animator.speed = 0f;
        animator.SetTrigger("Spawn");
        Velocity = Vector2.zero;
        // 브레이크 중 사망·풀 반환처럼 브레이크 종료가 오지 않는 경로도 평소 비행 상태로 되돌린다.
        ResetGroundBody();

        touchSuppressedByFreeze = true;
        ColliderActive(false);
        RefreshKnockdownAndTouchState();
        enemyHealth.IsInvincible = true;
    }
    public void ExitFreeze()
    {
        animator.speed = 1f;
        animator.SetTrigger("Idle");
        // Spawn Animation이 끝나고나면 무적 해제, AiBrain 동작, 몸통 데미지 활성화
        brain.ResumeBrain();

        if (shieldSystem != null)
            shieldSystem.IsSpawnLocked = false;

        // 물리 복구
        touchSuppressedByFreeze = false;
        model.SetActive(true);
        ColliderActive(true);
        RefreshKnockdownAndTouchState();
        enemyHealth.IsInvincible = false;
    }
    public IEnumerator OnSpawn() => OnSpawn(false);
    // instant: 기본 등장 연출(마스크 드러남)을 건너뛰고 한 프레임 뒤 바로 움직인다(2026-12-01 연구소 서버 습격 - 격리 해치 문 연출이 등장을 맡는다).
    public IEnumerator OnSpawn(bool instant)
    {
        motor.ResetOneWayState();
        spawnController.ResetSpawnSequence();
        if (enemyHealth is TrainingDummyHealth trainingDummy)
        {
            // 비키 관절도 Prefab 기준으로 돌린 뒤 새 등장 상태를 시작한다.
            trainingDummy.RestoreSpawnPose();
        }
        if (rebindAnimatorOnSpawn || enemyHealth is TrainingDummyHealth)
        {
            animator.Rebind();
            animator.Update(0f);
        }
        EnterFreeze();
        brain.ResetForSpawn();

        enemyHealth.ResetHealth();
        if (shieldSystem != null)
            shieldSystem.ResetShield();

        if (teleporter != null)
            teleporter.Cancel();
        EndTravel();

        if (instant)
        {
            // 등장 연출을 건너뛰어도 연출이 끝난 뒤의 표시 상태(마스크 해제)는 맞춘다 - 없으면 적이 보이지 않는다(2026-12-01 연구소 습격 적 버그).
            spawnController.CompleteRevealInstantly();
            yield return null;
        }
        else yield return spawnController.PlaySpawnSequence();

        ExitFreeze();
    }
    public void OnDespawn()
    {
        ClearWaveDeathHandler();
        brain.PauseBrain();
        ResetGroundBody();
        spawnController.ResetSpawnSequence();
        if (enemyHealth is TrainingDummyHealth trainingDummy)
            trainingDummy.RestoreSpawnPose();
    }
    public void SetWaveDeathHandler(Action handler)
    {
        // 기존 핸들러 제거
        if (waveDeathHandler != null)
            Health.OnDeath -= handler;

        waveDeathHandler = handler;
        Health.OnDeath += waveDeathHandler;
    }
    public void ClearWaveDeathHandler()
    {
        if (waveDeathHandler == null)
            return;

        Health.OnDeath -= waveDeathHandler;
        waveDeathHandler = null;
    }
}
