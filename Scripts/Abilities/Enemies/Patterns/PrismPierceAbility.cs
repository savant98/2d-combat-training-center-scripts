using System.Collections.Generic;
using UnityEngine;

// 프리즘(Prism) 송곳 돌진(2026-12-18 사용자 리메이크 — 옛 도약·착지 굴절파를 대신한다).
// "Jumper처럼 포물선 움직임 말고, 공중에 직선으로 떠오른 뒤 0.5초간 회전하며 Player를 조준하고, Player에게 송곳처럼 날아가도록."
// 2차(2026-12-18): "처음 떠오를 때부터 회전하며 부유 + 관련 효과, 날아갈 때 삼각형을 감싸는 노랑·주황 Trail,
//   Player나 발판에 부딪히면 폭발 효과로 회수 Animation이 돌아오는 동안 어색한 것을 가림."
// - 준비: 중력을 끄고 곧게 떠오르며(riseTime, 천장 아래까지만) 떠오르기 시작부터 돈다. 준비 끝(떠오름 + aimTime)에 꼭짓점이 Player 쪽에서 멈춘다
//   (끝 aimLockTime은 방향 고정). 방향은 FacingObject 기준 각도(PoseAngle)로 PrismRig가 몸을 돌린다.
//   떠오를 때 바닥에서 이륙 효과(liftoffFeedback)를 내고, 준비 동안 몸 둘레 소용돌이·아래 부유 빛(spinFx)을 켠다.
// - 실행: 고정한 방향으로 곧게 돌진한다(몸통 공격, pierceTrail을 그린다). 바닥·벽·천장에 막히거나(모터가 덜 옮김 또는 착지·벽 알림)
//   Player(또는 서버 코어)에 닿으면 몸 가운데에서 폭발(explosionFeedback — 피해 없음, 몸통 피해는 기존 접촉 판정)하고 회수로 넘어간다.
//   Player에 닿았는지는 다음 고정 틱 시작에 몸통 판정 Collider를 모터 질의로 본다(지난 틱의 접촉 피해 판정이 끝난 뒤라 피해를 먼저 준다).
//   최대 거리까지 닿지 않으면 폭발 없이 회수로 넘어간다.
// - 회수: 지형에 박혔으면 stuckTime 동안 떨다가 위로 튀어나오고, Player에 부딪혔으면 바로 뒤로 튕겨 나온다(중력 다시 켬).
//   가장 가까운 바로 선 각도(120도 배수 — 정삼각형은 같은 모양)로 돌고 바닥에 닿아야 끝난다.
// 이동은 controller.Velocity만 바꾸고, 천장 확인은 모터 광선(RaycastEnvironment)·Player 닿음은 모터 공격 질의를 쓴다. 준비·실행 동안은 외부 힘(넉백)을 받지 않는다.
[DefaultExecutionOrder(-50)]
public sealed class PrismPierceAbility : AiAbility
{
    private const float FaceAngle = 120f;
    // 이번 고정 틱에 기대한 거리의 이 비율보다 덜 옮겨졌으면 지형에 막힌 것으로 본다.
    private const float BlockedRatio = .35f;

    [Tooltip("천장까지 거리를 잴 몸 충돌 상자(모터 Collider)입니다.")]
    [SerializeField] private Collider2D bodyCollider;
    [Tooltip("돌진하는 꼭짓점의 무게중심 기준 거리(칸)입니다. 박힌 자리 효과 위치에 씁니다.")]
    [SerializeField] private float tipReach = 1.1f;
    [Tooltip("무게중심(몸을 돌리는 축)의 루트 기준 위치(칸, FacingObject 기준)입니다.")]
    [SerializeField] private Vector2 centroidOffset = new(0f, -.27f);
    [Tooltip("Player에 닿았는지 볼 몸통 공격 판정(TouchDamage의 Collider)입니다. 비우면 자식 TouchDamage에서 찾습니다.")]
    [SerializeField] private Collider2D touchCollider;
    [Tooltip("준비(떠오름 + 회전 조준) 동안 켜는 회전 부유 효과(소용돌이·아래 부유 빛)입니다.")]
    [SerializeField] private ParticleSystem[] spinFx = new ParticleSystem[0];
    [Tooltip("돌진 동안 그리는 Trail(무게중심, 삼각형 전체를 감싸는 폭)입니다.")]
    [SerializeField] private TrailRenderer pierceTrail;

    private PrismPierceDataSO settings;
    private float poseAngle, targetAngle, uprightFrom, uprightTo, popTime;
    private float riseClock, riseLimit, startY, recoverClock, expectedStep;
    private Vector2 direction, lastPosition;
    private bool ownsGravity, subscribed, popped, settled;
    private ContactFilter2D targetFilter;
    private readonly List<Collider2D> contacts = new(8);

    /// <summary>몸 회전(도, FacingObject 기준 반시계 +). 0 = 꼭짓점이 위. PrismRig가 읽는다.</summary>
    public float PoseAngle => poseAngle;
    /// <summary>돌진 방향(월드, 길이 1)과 지금까지 돌진한 거리(칸).</summary>
    public Vector2 Direction => direction;
    public float Traveled { get; private set; }
    /// <summary>이번 돌진이 지형·Player에 부딪혀 끝났는지와 부딪힌 꼭짓점 위치, Player(서버 코어)에 부딪혔는지, 폭발 위치와 횟수(누적).</summary>
    public bool Impacted { get; private set; }
    public Vector2 ImpactPoint { get; private set; }
    public bool HitTarget { get; private set; }
    public Vector2 ExplosionPoint { get; private set; }
    public int ExplosionCount { get; private set; }
    public bool TrailEmitting => pierceTrail != null && pierceTrail.emitting;
    public bool SpinFxPlaying
    {
        get
        {
            foreach (var ps in spinFx) if (ps != null && ps.isEmitting) return true;
            return false;
        }
    }
    /// <summary>검증용: 이번 준비에서 실제로 오를 높이(칸, 천장에 막히면 줄어듦).</summary>
    public float RiseLimit => riseLimit;

    private int FacingSign => controller != null && controller.Facing < 0 ? -1 : 1;

    private void Awake()
    {
        settings = (PrismPierceDataSO)data;
        if (bodyCollider == null) bodyCollider = GetComponentInChildren<BoxCollider2D>();
        if (touchCollider == null)
        {
            var touch = GetComponentInChildren<TouchDamage>(true);
            if (touch != null) touchCollider = touch.GetComponent<Collider2D>();
        }
        targetFilter = new ContactFilter2D();
        targetFilter.SetLayerMask(LayerMask.GetMask("Player"));
        targetFilter.useTriggers = true;
        SetSpinFx(false, true);
        SetTrail(false);
    }

    private void OnDisable()
    {
        if (IsRunning) StopAbility();
        Release();
        SetSpinFx(false, true);
        SetTrail(false);
    }

    protected override void OnWindupStart()
    {
        var target = EnemyTargeting.TargetOf(controller);
        if (target != null && Mathf.Abs(target.position.x - transform.position.x) > .01f)
            controller.FacingUpdate(target.position.x > transform.position.x ? 1 : -1);
        controller.Velocity = Vector2.zero;
        controller.IgnoreExternalForces = true;
        ownsGravity = true;
        controller.GravityOn = false;
        poseAngle = targetAngle = 0f;
        riseClock = recoverClock = 0f;
        Traveled = 0f;
        Impacted = HitTarget = popped = settled = false;
        startY = transform.position.y;
        riseLimit = settings.riseHeight;
        if (controller.Motor != null)
        {
            float top = bodyCollider != null ? bodyCollider.bounds.max.y : transform.position.y + 1f;
            var ceiling = controller.Motor.RaycastEnvironment(new Vector2(transform.position.x, top - .05f), Vector2.up,
                settings.riseHeight + settings.ceilingMargin + .05f);
            if (ceiling.collider != null)
                riseLimit = Mathf.Clamp(ceiling.distance - .05f - settings.ceilingMargin, 0f, settings.riseHeight);
        }
        // 이륙: 몸 아래 변(충돌 상자 바닥) 가운데에서 바닥 고리·먼지·불꽃, 준비 동안 회전 부유 빛.
        float floor = bodyCollider != null ? bodyCollider.bounds.min.y : transform.position.y;
        PlayFeedback(settings.liftoffFeedback, new Vector2(transform.position.x, floor));
        SetSpinFx(true, false);
    }

    protected override void OnWindup(float t)
    {
        // 떠오르기 시작부터 돌며 조준한다: 끝 aimLockTime 전까지 Player 방향을 따라가고, 바퀴 수만큼 돌다가 그 방향에서 멈춘다.
        if (t < data.windupTime - settings.aimLockTime) targetAngle = AimAngle();
        float u = Mathf.Clamp01(t / Mathf.Max(.01f, settings.riseTime + settings.aimTime));
        // 바퀴 수는 정수로 쓴다(반 바퀴가 남으면 Player 쪽이 아닌 꼭짓점이 앞을 향한다).
        poseAngle = Ease(u) * (targetAngle - 360f * Mathf.Round(settings.aimSpinTurns));
    }

    // Player(몸 가운데)를 향하는 FacingObject 기준 각도(도, 꼭짓점 위 = 0, 반시계 +, -180~180).
    private float AimAngle()
    {
        var target = EnemyTargeting.TargetOf(controller);
        if (target == null) return targetAngle;
        Vector2 from = (Vector2)transform.position + new Vector2(centroidOffset.x * FacingSign, centroidOffset.y);
        Vector2 delta = (Vector2)target.position - from;
        if (delta.sqrMagnitude < .0001f) return targetAngle;
        float local = Mathf.Atan2(delta.y, delta.x * FacingSign) * Mathf.Rad2Deg;
        return Mathf.DeltaAngle(0f, local - 90f);
    }

    protected override void OnExecuteStart()
    {
        // 꼭짓점 방향(FacingObject 기준 위 벡터를 poseAngle만큼 돌림)을 월드 방향으로 바꾼다.
        float radians = (poseAngle + 90f) * Mathf.Deg2Rad;
        direction = new Vector2(Mathf.Cos(radians) * FacingSign, Mathf.Sin(radians)).normalized;
        lastPosition = transform.position;
        expectedStep = 0f;
        Subscribe(true);
        SetSpinFx(false, false);
        SetTrail(true);
        controller.Velocity = direction * settings.pierceSpeed;
    }

    private void FixedUpdate()
    {
        if (!IsRunning || brain == null || brain.IsPaused) return;
        float dt = Time.fixedDeltaTime;
        switch (State)
        {
            case AbilityState.Windup:
            {
                // 곧게 떠오른다: 오른 높이 = 한계 × Ease(시간 비율). 이번 틱 끝 목표까지 가는 속도만 넣는다.
                riseClock += dt;
                float goal = startY + riseLimit * Ease(riseClock / settings.riseTime);
                controller.Velocity = new Vector2(0f, (goal - transform.position.y) / dt);
                break;
            }
            case AbilityState.Execute:
            {
                if (Impacted) return;
                if (settings.explodeOnTarget && TouchesTarget())
                {
                    Impact(true);
                    return;
                }
                Vector2 position = transform.position;
                float moved = Vector2.Distance(position, lastPosition);
                if (expectedStep > 0f && moved < expectedStep * BlockedRatio)
                {
                    Impact(false);
                    return;
                }
                Traveled += moved;
                if (Traveled >= settings.maxDistance)
                {
                    SetTrail(false);
                    ForceRecover();
                    return;
                }
                lastPosition = position;
                expectedStep = settings.pierceSpeed * dt;
                controller.Velocity = direction * settings.pierceSpeed;
                break;
            }
            case AbilityState.Recover:
            {
                recoverClock += dt;
                if (!popped && (!Impacted || HitTarget || recoverClock >= settings.stuckTime)) Pop();
                else if (!popped) controller.Velocity = Vector2.zero;
                else controller.Velocity.x = Mathf.MoveTowards(controller.Velocity.x, 0f, settings.reboundDrag * dt);
                break;
            }
        }
    }

    // 부딪힘(지형에 막힘 또는 Player 닿음): 그 자리에 멈추고 몸 가운데(조금 꼭짓점 쪽)에서 폭발한다. 폭발이 회수 자세를 가린다.
    private void Impact(bool onTarget)
    {
        if (Impacted || State != AbilityState.Execute) return;
        Impacted = true;
        HitTarget = onTarget;
        controller.Velocity = Vector2.zero;
        Vector2 center = (Vector2)transform.position + new Vector2(centroidOffset.x * FacingSign, centroidOffset.y);
        ImpactPoint = center + direction * tipReach;
        ExplosionPoint = center + direction * settings.explosionForward;
        ExplosionCount++;
        SetTrail(false);
        PlayFeedback(settings.explosionFeedback, ExplosionPoint);
        ForceRecover();
    }

    private void HandleWallHit() => Impact(false);
    private void HandleLanded() => Impact(false);

    // 몸통 공격 판정이 Player(또는 연구소 서버 코어 돔 — Player 레이어)에 겹쳐 있는지(모터 공격 질의, 몸통 판정 형상 그대로).
    private bool TouchesTarget()
    {
        if (touchCollider == null || !touchCollider.enabled || controller.Motor == null) return false;
        RaycastMotor2D.InvalidateAttackQuerySync();
        controller.Motor.OverlapAttackCollider(touchCollider, targetFilter, contacts);
        foreach (var other in contacts)
        {
            if (other == null) continue;
            var health = other.GetComponentInParent<HealthBase>();
            if (health is PlayerHealth || health is ServerHealth) return true;
        }
        return false;
    }

    protected override void OnRecoverStart()
    {
        Subscribe(false);
        controller.Velocity = Vector2.zero;
        recoverClock = 0f;
        uprightFrom = poseAngle;
        uprightTo = Mathf.Round(poseAngle / FaceAngle) * FaceAngle;
        popTime = float.PositiveInfinity;
    }

    // 박힌 곳에서 튀어나온다(박히지 않았으면 그냥 떨어진다). Player에 부딪혔으면 돌진 반대쪽으로 튕겨 나온다. 중력과 외부 힘을 되돌린다.
    private void Pop()
    {
        popped = true;
        popTime = Time.time;
        Release();
        float back = HitTarget ? -direction.x * settings.reboundSpeed : 0f;
        controller.Velocity = new Vector2(back, Impacted ? settings.popSpeed : 0f);
    }

    protected override void OnRecover(float t)
    {
        if (!popped)
        {
            // 박힌 채 파르르 떤다.
            poseAngle = uprightFrom + 2.5f * Mathf.Sin(t * 70f) * (1f - Mathf.Clamp01(t / Mathf.Max(.01f, settings.stuckTime)));
            return;
        }
        float u = Mathf.Clamp01((Time.time - popTime) / settings.uprightTime);
        poseAngle = Mathf.Lerp(uprightFrom, uprightTo, Ease(u));
        if (u >= 1f)
        {
            poseAngle = 0f;   // 120도 배수는 바로 선 모양과 같다.
            settled = true;
        }
    }

    protected override bool CanFinishRecover(float elapsed)
        => (elapsed >= data.recoverTime && popped && settled && controller.IsGrounded) || elapsed >= data.recoverTime + 2.5f;

    protected override void OnStop()
    {
        Subscribe(false);
        Release();
        SetSpinFx(false, false);
        SetTrail(false);
        poseAngle = 0f;
        if (brain != null && brain.IsPaused) controller.Velocity = Vector2.zero;
        else controller.Velocity.x = 0f;
    }

    private void Release()
    {
        if (controller == null) return;
        controller.IgnoreExternalForces = false;
        if (!ownsGravity) return;
        controller.GravityOn = true;
        ownsGravity = false;
    }

    private void Subscribe(bool value)
    {
        if (controller == null || subscribed == value) return;
        subscribed = value;
        if (value)
        {
            controller.OnWallHit += HandleWallHit;
            controller.OnLanded += HandleLanded;
        }
        else
        {
            controller.OnWallHit -= HandleWallHit;
            controller.OnLanded -= HandleLanded;
        }
    }

    private void PlayFeedback(FeedbackDataSO feedback, Vector2 position)
    {
        if (feedback != null && feedbackPlayer != null)
            feedbackPlayer.PlayExact(feedback, position, Quaternion.identity, controller);
    }

    // 회전 부유 효과: 켜면 처음부터 방출, 끄면 방출만 멈추고 남은 입자는 사라질 때까지 둔다(clear면 바로 지움).
    private void SetSpinFx(bool on, bool clear)
    {
        foreach (var ps in spinFx)
        {
            if (ps == null) continue;
            if (on)
            {
                ps.Clear(true);
                ps.Play(true);
            }
            else ps.Stop(true, clear ? ParticleSystemStopBehavior.StopEmittingAndClear : ParticleSystemStopBehavior.StopEmitting);
        }
    }

    // 돌진 Trail: 켤 때 지난 점을 지우고 그린다. 끄면 남은 꼬리는 시간이 지나며 사라진다.
    private void SetTrail(bool on)
    {
        if (pierceTrail == null) return;
        if (on)
        {
            pierceTrail.Clear();
            pierceTrail.emitting = true;
        }
        else pierceTrail.emitting = false;
    }

    private static float Ease(float value)
    {
        value = Mathf.Clamp01(value);
        return value * value * (3f - 2f * value);
    }
}
