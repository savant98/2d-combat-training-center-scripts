using UnityEngine;

// 쇄석 크러셔 무한궤도 돌진 공통(3차 검수 — 배토판 밀어붙이기 Direction +1 · 후진 돌진 Direction -1).
// - 실행: Direction 쪽(바라보는 쪽 기준)으로 chargeSpeed까지 가속하며 패턴의 판정 상자(차체 기준) 안의 대상을 한 번씩 맞혀 진행 쪽으로 밀어낸다.
//   벽에 부딪히거나 maxDistance를 가거나 시작 때 대상 자리를 overshoot만큼 지나치면 멈춘다(발판 끝은 보지 않는다 — 공격은 낭떠러지와 무관).
// - 회수: 앞 SlidePortion 동안 미끄러지며 멈춘다(벽이면 바로). 자세·차체 출렁임은 패턴이 정한다.
// 몸통 접촉 피해는 없다(판정 상자만 — IsBodyAttackActive false, 데이터 bodyAttackEnabled false, Prefab continuousBodyDamage false).
public abstract class RockCrusherChargeAbility : RockCrusherAbility
{
    const float SlidePortion = .4f;

    protected RockCrusherChargeDataSO charge;
    protected float speed;
    private float startX, targetX, nextSkid;
    private bool wallHit, subscribed;

    public bool WallHit => wallHit;
    public float Travelled => Mathf.Abs(transform.position.x - startX);
    public float Speed => speed;

    /// <summary>돌진 방향(바라보는 쪽 기준 +1 앞 · -1 뒤)</summary>
    protected abstract int Direction { get; }
    /// <summary>판정 상자(차체 기준 x 범위·높이 범위, 칸)</summary>
    protected abstract Vector2 HitX { get; }
    protected abstract Vector2 HitY { get; }
    /// <summary>월드 진행 부호(+1 = 오른쪽)</summary>
    protected int MoveSign => FacingSign * Direction;
    /// <summary>진행 쪽을 향하는 회전(먼지·불꽃 효과)</summary>
    protected Quaternion MoveRotation => MoveSign >= 0 ? Quaternion.identity : Quaternion.Euler(0f, 180f, 0f);

    protected override void Awake()
    {
        base.Awake();
        charge = (RockCrusherChargeDataSO)data;
    }

    /// <summary>차체 가운데 높이에서 대상까지 지형(벽)이 없는지(모터 질의)</summary>
    protected bool ClearPathToTarget()
    {
        Vector2 from = transform.position;
        float dx = target.position.x - from.x;
        if (Mathf.Abs(dx) < .01f) return true;
        return controller.Motor.RaycastEnvironment(from, Vector2.right * Mathf.Sign(dx), Mathf.Abs(dx)).collider == null;
    }

    /// <summary>준비 시작 때 부른다(명중 기록·벽·속도 초기화).</summary>
    protected void BeginCharge()
    {
        BeginStrike();
        wallHit = false;
        speed = 0f;
    }

    protected override void OnExecuteStart()
    {
        startX = transform.position.x;
        targetX = target != null ? target.position.x : transform.position.x + MoveSign * charge.maxDistance;
        nextSkid = 0f;
        Subscribe(true);
        // 궤도가 박차는 쪽(진행 반대쪽 끝)에서 흙이 튄다.
        Play(charge.launchFeedback, rig.BodyToWorld(new Vector2(-1.9f * Direction, 0f)), MoveRotation);
    }

    protected override void OnExecute(float t)
    {
        speed = Mathf.MoveTowards(speed, charge.chargeSpeed, charge.chargeSpeed / charge.accelerationTime * Time.deltaTime);
        controller.Velocity.x = wallHit ? 0f : MoveSign * speed;
        ChargePose(t);
        if (Time.time >= nextSkid)
        {
            nextSkid = Time.time + charge.skidInterval;
            Play(charge.skidFeedback, rig.BodyToWorld(new Vector2(-1.6f * Direction, .05f)), MoveRotation);
        }
        // 이번 프레임 이동만큼 상자를 넓혀 빠르게 지나치는 대상도 놓치지 않는다.
        Vector2 hx = HitX, hy = HitY;
        Vector2 center = rig.BodyToWorld(new Vector2((hx.x + hx.y) * .5f, (hy.x + hy.y) * .5f));
        Vector2 size = new(Mathf.Abs(hx.y - hx.x) + speed * Time.deltaTime, hy.y - hy.x);
        Strike(center, size, 0f, charge.damage, transform.position, charge.hitFeedback);
    }

    /// <summary>실행 중 매 프레임 자세·차체 기울기(패턴마다)</summary>
    protected abstract void ChargePose(float t);

    protected override bool CanFinishExecute(float elapsed)
    {
        if (wallHit || elapsed >= 3f) return true;
        if (Travelled >= charge.maxDistance) return true;
        return (transform.position.x - targetX) * MoveSign >= charge.overshoot && elapsed >= .15f;
    }

    private void Subscribe(bool on)
    {
        if (subscribed == on || controller == null) return;
        subscribed = on;
        if (on) controller.OnWallHit += HandleWall;
        else controller.OnWallHit -= HandleWall;
    }

    private void HandleWall()
    {
        if (State != AbilityState.Execute || wallHit) return;
        // 진행 방향 벽에만 반응한다(이번 프레임 속도가 그쪽).
        if (controller.Velocity.x * MoveSign <= 0f && speed < 1f) return;
        wallHit = true;
        controller.Velocity.x = 0f;
        // 부딪힌 충격으로 팔·드릴이 진행 쪽으로 쏠린다.
        rig.Kick(-30f * Direction, -60f * Direction);
        Vector2 hx = HitX;
        Play(charge.wallFeedback, rig.BodyToWorld(new Vector2(Direction > 0 ? hx.y : hx.x, 1.1f)), MoveRotation);
    }

    protected override void OnRecoverStart()
    {
        Subscribe(false);
    }

    protected override void OnRecover(float t)
    {
        float u = Mathf.Clamp01(t / Mathf.Max(.01f, data.recoverTime));
        controller.Velocity.x = wallHit ? 0f : MoveSign * speed * Mathf.Max(0f, 1f - u / SlidePortion);
        RecoverPose(u);
    }

    /// <summary>회수 중 자세·차체 출렁임(u = 회수 진행 0~1)</summary>
    protected abstract void RecoverPose(float u);

    protected override void OnStop()
    {
        Subscribe(false);
        base.OnStop();
    }

    protected virtual void OnDisable() => Subscribe(false);
}
