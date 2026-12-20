using UnityEngine;

// 굴착 휠 칼날 돌진(2026-12-19 광산 새 적).
// - 준비: 멈춰 서서 탐조등 팔을 접고(공격을 가리지 않게) 칼날을 편다. 잠깐 뒤로 감았다가 제자리에서 헛돌며 뒤로 자갈을 튀긴다.
// - 실행: 바닥을 따라 빠르게 구른다. 칼날 원 안의 대상을 한 번씩 맞힌다.
//   벽에 부딪히면 튕겨 나오고, maxDistance를 가거나 Player를 overshoot만큼 지나치면 멈춘다(발판 끝은 보지 않는다 — 공격은 낭떠러지와 무관).
// - 회수: 미끄러지며 멈추고 칼날을 접은 뒤 팔을 다시 편다.
public sealed class BurrowWheelChargeAbility : BurrowWheelAbility
{
    private BurrowWheelChargeDataSO settings;
    private float startX, targetX, speed, nextGravel, nextSkid, bounce;
    private bool wallHit, subscribed;

    public bool WallHit => wallHit;
    public float Travelled => Mathf.Abs(transform.position.x - startX);

    protected override void Awake()
    {
        base.Awake();
        settings = (BurrowWheelChargeDataSO)data;
    }

    public override bool CanBegin()
    {
        if (rig == null || controller.Motor == null || !controller.IsGrounded || !AcquireTarget()) return false;
        Vector2 from = transform.position;
        float dx = target.position.x - from.x;
        float distance = Mathf.Abs(dx);
        if (distance < settings.startDistance.x || distance > settings.startDistance.y) return false;
        if (Mathf.Abs(target.position.y - from.y) > settings.maxHeight) return false;
        // 바퀴 가운데 높이에서 Player까지 벽이 없어야 한다.
        return controller.Motor.RaycastEnvironment(from, Vector2.right * Mathf.Sign(dx), distance).collider == null;
    }

    protected override void OnWindupStart()
    {
        AcquireTarget();
        FaceTarget();
        BeginStrike();
        wallHit = false;
        speed = 0f;
        bounce = 0f;
        nextGravel = Time.time + .1f;
    }

    protected override void OnWindup(float t)
    {
        float u = Mathf.Clamp01(t / Mathf.Max(.01f, data.windupTime));
        controller.Velocity.x = Mathf.MoveTowards(controller.Velocity.x, 0f, 30f * Time.deltaTime);
        rig.Fold(1f);
        rig.Deploy(Smooth(u / .55f));
        // 뒤로 감기 → 앞으로 헛돌기(점점 빨라짐)
        float spin = u < settings.backSpinPortion
            ? -settings.backSpin * Mathf.Sin(u / settings.backSpinPortion * Mathf.PI)
            : settings.revSpin * Smooth((u - settings.backSpinPortion) / (1f - settings.backSpinPortion));
        rig.Spin(spin);
        rig.Tilt(u > settings.backSpinPortion ? -3f * Mathf.Sin(Time.time * 60f) * u : 0f);
        if (u > settings.backSpinPortion && Time.time >= nextGravel)
        {
            nextGravel = Time.time + settings.gravelInterval;
            // 헛도는 바퀴 뒤로 자갈이 튄다(효과 +x = 튀는 쪽).
            Play(settings.gravelFeedback, rig.SurfacePoint(Vector2.up) - Vector2.right * FacingSign * .35f, Quaternion.Euler(0f, controller.Facing >= 0 ? 180f : 0f, 0f));
        }
    }

    protected override void OnExecuteStart()
    {
        startX = transform.position.x;
        targetX = target != null ? target.position.x : transform.position.x + FacingSign * settings.maxDistance;
        nextSkid = 0f;
        Subscribe(true);
        Play(settings.launchFeedback, rig.SurfacePoint(Vector2.up), FacingRotation);
    }

    protected override void OnExecute(float t)
    {
        rig.Fold(1f);
        rig.Deploy(1f);
        if (wallHit)
        {
            // 튕겨 나와 뒤로 구르다 멈춘다.
            bounce = Mathf.MoveTowards(bounce, 0f, 14f * Time.deltaTime);
            controller.Velocity.x = -FacingSign * bounce;
            rig.Spin(-bounce / rig.RollRadius * Mathf.Rad2Deg);
            return;
        }
        speed = Mathf.MoveTowards(speed, settings.chargeSpeed, settings.chargeSpeed / settings.accelerationTime * Time.deltaTime);
        controller.Velocity.x = FacingSign * speed;
        // 바닥 속도보다 빨리 헛돌며 구른다.
        rig.Spin(Mathf.Max(settings.revSpin, speed / rig.RollRadius * Mathf.Rad2Deg * 1.15f));
        if (controller.IsGrounded && Time.time >= nextSkid)
        {
            nextSkid = Time.time + settings.skidInterval;
            Play(settings.skidFeedback, rig.SurfacePoint(Vector2.up), FacingRotation);
        }
        rig.ApplyPose();
        Strike(rig.CenterWorld, settings.hitRadius, settings.damage, settings.hitFeedback);
    }

    protected override bool CanFinishExecute(float elapsed)
    {
        if (wallHit) return bounce <= .05f || elapsed >= 2.5f;
        if (elapsed >= 2.5f || Travelled >= settings.maxDistance) return true;
        return (transform.position.x - targetX) * FacingSign >= settings.overshoot && elapsed >= .15f;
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
        if (controller.Velocity.x * FacingSign <= 0f || speed < 1f) return;
        wallHit = true;
        bounce = settings.wallBounce;
        controller.Velocity.x = 0f;
        Play(settings.wallFeedback, (Vector2)transform.position + Vector2.right * FacingSign * rig.BladeTipRadius, FacingRotation);
    }

    protected override void OnRecoverStart()
    {
        Subscribe(false);
    }

    protected override void OnRecover(float t)
    {
        float u = Mathf.Clamp01(t / Mathf.Max(.01f, data.recoverTime));
        float v = wallHit ? 0f : FacingSign * speed * Mathf.Max(0f, 1f - u / .35f);
        controller.Velocity.x = v;
        rig.Spin(Mathf.Lerp(settings.revSpin, 0f, Smooth(u / .6f)));
        rig.Deploy(1f - Smooth((u - .15f) / .45f));
        rig.Fold(u < .7f ? 1f : 1f - Smooth((u - .7f) / .3f));
        // 멈추며 한 번 출렁인다.
        rig.Tilt(-5f * Mathf.Sin(u * Mathf.PI * 2f) * (1f - u));
    }

    protected override void OnStop()
    {
        Subscribe(false);
        base.OnStop();
    }

    private void OnDisable() => Subscribe(false);
}
