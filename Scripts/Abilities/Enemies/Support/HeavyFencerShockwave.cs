using System.Collections.Generic;
using UnityEngine;

// 헤비 펜서(HeavyFencer) 바닥 충격파(2026-12-04 2차 — 거짓된 기사 충격파처럼 느리게 출발해 가속한다).
// 4차(2026-12-05)에 두 내려찍기에서 지웠다가, 5차(같은 날 사용자 요청 — 기 모아 내려찍기는 내려찍을 때 바닥에서 충격파가 양옆으로 퍼짐)에
// 기 모아 내려찍기에만 되살렸다(앞뒤 거리를 같게 둔다). 도약 내려꽂기에는 쓰지 않는다.
// 칼이 바닥을 친 자리(origin)에서 바닥을 따라 앞뒤 양쪽으로 퍼진다. 두 파면은 startOffset에서 출발해 최고 속도까지 가속하고,
// 벽이나 발판 끝에 닿으면 그 자리에서 사라진다. 퍼질 수 있는 거리는 터지는 순간 모터 질의로 한 번 잰다(걸음마다 수평 광선·바닥 광선).
// 판정: 고정 틱마다 두 파면이 이번 틱에 지나간 구간(바닥 위 height 높이)을 모터 OverlapAttackBox로 덮는다. 적중 기록(struck)은
// 부른 패턴과 함께 써서 한 번의 공격에서 Player를 한 번만 맞힌다. 표시는 HeavyFencerShockwaveVisual이 같은 이동 식(Front)으로 그린다.
public sealed class HeavyFencerShockwave
{
    private readonly Collider2D[] hits = new Collider2D[8];
    private Vector2 origin;
    private float backLimit, forwardLimit, startOffset, startSpeed, acceleration, maxSpeed, height, launchedAt, lastBack, lastForward;
    private int facing = 1;
    private bool active;

    public bool Active => active;
    public Vector2 Origin => origin;
    public int Facing => facing;
    /// <summary>바라보는 반대쪽·쪽으로 파면이 갈 수 있는 거리(칸, origin 기준 — 벽·발판 끝에서 줄어듦).</summary>
    public float BackLimit => backLimit;
    public float ForwardLimit => forwardLimit;
    public float StartOffset => startOffset;
    public float StartSpeed => startSpeed;
    public float Acceleration => acceleration;
    public float MaxSpeed => maxSpeed;
    public float Height => height;
    public float LaunchedAt => launchedAt;
    public int Hits { get; private set; }
    /// <summary>검증용: 마지막 판정 때 두 파면의 거리(칸, origin 기준).</summary>
    public float BackReached => lastBack;
    public float ForwardReached => lastForward;

    /// <summary>출발 속도·가속도·최고 속도로 elapsed초 동안 간 거리(칸).</summary>
    public static float TravelDistance(float elapsed, float startSpeed, float acceleration, float maxSpeed)
    {
        if (elapsed <= 0f) return 0f;
        float speed0 = Mathf.Min(startSpeed, maxSpeed);
        if (acceleration <= 0f) return speed0 * elapsed;
        float rampTime = Mathf.Max(0f, (maxSpeed - speed0) / acceleration);
        if (elapsed <= rampTime) return speed0 * elapsed + .5f * acceleration * elapsed * elapsed;
        return speed0 * rampTime + .5f * acceleration * rampTime * rampTime + maxSpeed * (elapsed - rampTime);
    }

    /// <summary>elapsed초 뒤 파면의 거리(칸, origin 기준): startOffset에서 출발해 limit에서 멈춘다.</summary>
    public static float Front(float elapsed, float startOffset, float limit, float startSpeed, float acceleration, float maxSpeed)
        => Mathf.Min(limit, startOffset + TravelDistance(elapsed, startSpeed, acceleration, maxSpeed));

    /// <summary>
    /// 바닥 점 floorPoint에서 충격파를 일으킨다. 바라보는 쪽(facing)으로 forwardDistance, 반대쪽으로 backDistance까지
    /// 벽·발판 끝을 재어 둔다(step칸 간격, 모터 질의). 파면은 startOffset에서 출발한다.
    /// </summary>
    public void Launch(RaycastMotor2D motor, Vector2 floorPoint, int facing, float forwardDistance, float backDistance, float startOffset,
        float startSpeed, float acceleration, float maxSpeed, float height, float step)
    {
        origin = floorPoint;
        this.facing = facing >= 0 ? 1 : -1;
        this.startOffset = Mathf.Max(0f, startOffset);
        this.startSpeed = Mathf.Max(.1f, startSpeed);
        this.acceleration = Mathf.Max(0f, acceleration);
        this.maxSpeed = Mathf.Max(this.startSpeed, maxSpeed);
        this.height = Mathf.Max(.1f, height);
        forwardLimit = Measure(motor, this.facing, Mathf.Max(this.startOffset, forwardDistance), step);
        backLimit = Measure(motor, -this.facing, Mathf.Max(this.startOffset, backDistance), step);
        launchedAt = Time.time;
        lastBack = Mathf.Min(this.startOffset, backLimit);
        lastForward = Mathf.Min(this.startOffset, forwardLimit);
        Hits = 0;
        active = forwardLimit > this.startOffset + .05f || backLimit > this.startOffset + .05f;
    }

    // 바닥을 따라 step칸씩 나아가며 벽(파면 아래쪽 높이의 수평 광선)과 발판 끝(바닥 아래 광선)을 찾는다.
    private float Measure(RaycastMotor2D motor, int direction, float distance, float step)
    {
        if (motor == null || distance <= 0f) return Mathf.Max(0f, distance);
        step = Mathf.Max(.2f, step);
        float probeY = origin.y + Mathf.Min(.45f, height * .4f);
        float travelled = 0f;
        while (travelled < distance - 1e-4f)
        {
            float next = Mathf.Min(distance, travelled + step);
            var wall = motor.RaycastEnvironment(new Vector2(origin.x + direction * travelled, probeY), Vector2.right * direction, next - travelled);
            if (wall.collider != null) return travelled + wall.distance;
            var floor = motor.RaycastEnvironment(new Vector2(origin.x + direction * next, origin.y + .3f), Vector2.down, .7f);
            if (floor.collider == null || floor.normal.y < .5f) return next;
            travelled = next;
        }
        return distance;
    }

    /// <summary>
    /// 이번 고정 틱에 두 파면이 지나간 구간을 판정한다(struck에 이미 있는 Player는 다시 맞히지 않는다). 두 파면이 다 가면 멈춘다.
    /// </summary>
    public void Step(EnemyController controller, LayerMask playerLayer, float damage, HashSet<PlayerHealth> struck)
    {
        if (!active) return;
        float elapsed = Time.time - launchedAt;
        float forward = Front(elapsed, startOffset, forwardLimit, startSpeed, acceleration, maxSpeed);
        float back = Front(elapsed, startOffset, backLimit, startSpeed, acceleration, maxSpeed);
        if (controller != null && controller.Motor != null && controller.CanDealContactDamage && damage > 0f)
        {
            RaycastMotor2D.InvalidateAttackQuerySync();
            Hit(controller, origin.x + facing * lastForward, origin.x + facing * forward, playerLayer, damage, struck);
            Hit(controller, origin.x - facing * lastBack, origin.x - facing * back, playerLayer, damage, struck);
        }
        lastForward = forward;
        lastBack = back;
        if (forward >= forwardLimit - 1e-4f && back >= backLimit - 1e-4f) active = false;
    }

    private void Hit(EnemyController controller, float fromX, float toX, LayerMask layer, float damage, HashSet<PlayerHealth> struck)
    {
        float width = Mathf.Abs(toX - fromX);
        if (width < 1e-4f) return;
        // 파면 두께만큼 여유를 둬 짧은 틱에도 빈틈이 없게 한다.
        var center = new Vector2((fromX + toX) * .5f, origin.y + height * .5f);
        int count = controller.Motor.OverlapAttackBox(center, new Vector2(width + .3f, height), 0f, hits, layer);
        for (int i = 0; i < count; i++)
        {
            var health = hits[i] != null ? hits[i].GetComponentInParent<PlayerHealth>() : null;
            if (health == null || !struck.Add(health)) continue;
            controller.RequestTouchDamage(health, damage, false);
            Hits++;
        }
    }

    public void Stop() => active = false;
}
