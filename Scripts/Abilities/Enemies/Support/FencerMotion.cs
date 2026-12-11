using UnityEngine;

// Fencer 패턴들이 함께 쓰는 이동 판단 도우미. 이동은 controller.Velocity만 바꾸고, 지형 질의는 모두 기존 모터(RaycastMotor2D)를 쓴다.
// '플레이어'는 적이 노리는 대상이다(EnemyTargeting.TargetOf — 기본 Player, 습격 적은 재정의된 서버 코어·광차 조준점).
public static class FencerMotion
{
    /// <summary>플레이어 쪽을 바라보고 그 방향(+1 오른쪽, -1 왼쪽)을 돌려준다. 플레이어가 없거나 바로 위·아래면 지금 방향을 유지한다.</summary>
    public static int FacePlayer(EnemyController controller)
    {
        int direction = controller.Facing >= 0 ? 1 : -1;
        var target = EnemyTargeting.TargetOf(controller);
        if (target != null)
        {
            float dx = target.position.x - controller.transform.position.x;
            if (Mathf.Abs(dx) > .01f) direction = dx > 0f ? 1 : -1;
        }
        controller.FacingUpdate(direction);
        return direction;
    }

    /// <summary>플레이어까지의 수평 거리(칸). 플레이어가 없으면 무한대.</summary>
    public static float PlayerDistanceX(EnemyController controller)
    {
        var target = EnemyTargeting.TargetOf(controller);
        return target != null ? Mathf.Abs(target.position.x - controller.transform.position.x) : float.PositiveInfinity;
    }

    /// <summary>플레이어 x − 적 x(칸, 부호 있음). 플레이어가 없으면 NaN.</summary>
    public static float PlayerOffsetX(EnemyController controller)
    {
        var target = EnemyTargeting.TargetOf(controller);
        return target != null ? target.position.x - controller.transform.position.x : float.NaN;
    }

    /// <summary>
    /// 계획해 둔 이동(돌진·백스텝·2연타 전진)을 이어 가도 되는지. 계획(ClearDistance)이 이미 같은 깊이의 바닥을 확인했으므로,
    /// 공중(계획한 작은 턱을 내려가는 중)이면 이어 가고 바닥에서는 진행 방향 발밑에 바닥이 있을 때만 이어 간다.
    /// </summary>
    public static bool CanContinue(EnemyController controller, int direction, float lookAhead, float depth)
    {
        if (!controller.IsGrounded) return true;
        return controller.Motor == null || controller.Motor.HasFloorAhead(direction, lookAhead, depth);
    }

    /// <summary>바닥에 서 있을 때 direction 쪽으로 걸어도 발판 끝에서 떨어지지 않는지. 공중이면 false(지상 적은 공중에서 스스로 움직이지 않는다).</summary>
    public static bool CanStep(EnemyController controller, int direction, float lookAhead, float depth)
    {
        if (!controller.IsGrounded) return false;
        return controller.Motor == null || controller.Motor.HasFloorAhead(direction, lookAhead, depth);
    }

    /// <summary>
    /// 바닥에 서 있을 때 direction 쪽으로 걸어도 되는지: 발판 끝에서 떨어지지 않고(CanStep), 몸 앞 끝에서 wallDistance 안에 벽이 없다
    /// (몸 가운데 높이의 모터 수평 광선 — 모터 상자 앞면 기준). 공중이면 false.
    /// </summary>
    public static bool CanWalk(EnemyController controller, int direction, float lookAhead, float depth, float wallDistance)
    {
        if (!CanStep(controller, direction, lookAhead, depth)) return false;
        var motor = controller.Motor;
        if (motor == null || wallDistance <= 0f) return true;
        var box = controller.GetComponent<BoxCollider2D>();
        Vector2 scale = controller.transform.lossyScale;
        Vector2 center = box != null
            ? (Vector2)controller.transform.position + new Vector2(box.offset.x * scale.x, box.offset.y * Mathf.Abs(scale.y))
            : (Vector2)controller.transform.position;
        float halfWidth = box != null ? box.size.x * .5f * Mathf.Abs(scale.x) : .5f;
        Vector2 dir = direction >= 0 ? Vector2.right : Vector2.left;
        return motor.RaycastEnvironment(center, dir, halfWidth + wallDistance).collider == null;
    }

    /// <summary>
    /// 지상 Fencer가 원하는 수평 속도(desired)를 가속도 안에서 따라가되, 벽(몸 앞 wallDistance 안)·발판 끝 쪽으로는 움직이지 않는다(CanWalk).
    /// 그쪽으로 가려 하면 원하는 속도를 0으로 두고, 바닥에서 이미 그쪽으로 미끄러지는 중이면 바로 멈춘다(감속하는 동안 발판 밖으로 밀려 떨어지지 않게).
    /// 공중에서는 스스로 움직이지 않고 감속만 한다. 실제로 원한 속도(막혔으면 0)를 돌려준다. 이동은 controller.Velocity.x만 바꾼다.
    /// </summary>
    public static float WalkTowards(EnemyController controller, float desired, float acceleration, float lookAhead, float depth, float wallDistance)
    {
        int want = desired > 0f ? 1 : desired < 0f ? -1 : 0;
        bool wantBlocked = want != 0 && !CanWalk(controller, want, lookAhead, depth, wallDistance);
        if (wantBlocked) desired = 0f;
        float vx = Mathf.MoveTowards(controller.Velocity.x, desired, acceleration * Time.deltaTime);
        int moving = vx > .001f ? 1 : vx < -.001f ? -1 : 0;
        if (moving != 0 && controller.IsGrounded && (moving == want ? wantBlocked : !CanWalk(controller, moving, lookAhead, depth, wallDistance)))
            vx = 0f;
        controller.Velocity.x = vx;
        return desired;
    }

    /// <summary>
    /// direction 쪽으로 wanted칸 움직일 때 벽·발판 끝에 막히지 않는 거리(칸)를 잰다.
    /// 벽은 rayOrigin에서 수평 광선으로 찾고, 막는 점(앞 끝)이 frontOffset만큼 앞에 있다고 보고 wallMargin을 남긴다.
    /// 바닥은 몸 앞 끝 아래를 probeStep 간격으로 확인해, floorDepth보다 깊게 끊기기 직전까지로 줄인다(공중이면 바닥은 보지 않는다).
    /// floorDepth는 실행 중 발판 끝 판정(HasFloorAhead 깊이)과 같게 줘야 계획과 실제 멈춤이 맞는다.
    /// 경사·레일 바닥은 앞 탐침의 바닥에서 이어 보는 사슬(RaycastMotor2D.SlopeFloorAt의 from)로 실행 중 판정과 같은 이음 규칙을 쓴다.
    /// hitsWall은 벽이 최종 제한일 때만 true다(발판 끝이 먼저 막으면 false).
    /// </summary>
    public static float ClearDistance(EnemyController controller, int direction, float wanted, Vector2 rayOrigin, float frontOffset,
        float wallMargin, float probeStep, float floorDepth, out bool hitsWall, out Vector2 wallPoint)
    {
        hitsWall = false;
        wallPoint = rayOrigin;
        float limit = Mathf.Max(0f, wanted);
        var motor = controller.Motor;
        if (motor == null || limit <= 0f) return limit;
        Vector2 dir = direction >= 0 ? Vector2.right : Vector2.left;
        var wall = motor.RaycastEnvironment(rayOrigin, dir, limit + frontOffset + wallMargin);
        if (wall.collider != null)
        {
            float wallLimit = Mathf.Max(0f, wall.distance - frontOffset - wallMargin);
            if (wallLimit < limit)
            {
                limit = wallLimit;
                hitsWall = true;
                wallPoint = wall.point;
            }
        }
        if (!controller.IsGrounded || probeStep <= 0f) return limit;
        var box = controller.GetComponent<BoxCollider2D>();
        float halfWidth = box != null ? box.size.x * .5f * Mathf.Abs(controller.transform.lossyScale.x) : .5f;
        float feetY = box != null
            ? controller.transform.position.y + (box.offset.y - box.size.y * .5f) * Mathf.Abs(controller.transform.lossyScale.y)
            : controller.transform.position.y;
        Vector2 feet = new(controller.transform.position.x, feetY);
        // [경사] 경사·레일 바닥은 앞 탐침이 찾은 바닥에서 사슬로 이어 본다(실행 중 HasFloorAhead와 같은 규칙). 사슬에 들어서면 처음 발 높이의 광선은 쓰지 않는다.
        RaycastHit2D link = default;
        bool chained = false;
        for (float s = probeStep; s <= limit + .001f; s += probeStep)
        {
            var floor = chained ? default : motor.RaycastFloorBelow(feet + dir * (halfWidth + s), .1f, Mathf.Max(.05f, floorDepth));
            // [경사] 경사·레일이 있는 장면에서만 이어 본다(평지 장면에서는 질의 없이 빈 결과라 기존과 같다).
            if (floor.collider == null)
            {
                floor = motor.SlopeFloorAt(feet.x + dir.x * (halfWidth + s), Mathf.Max(.05f, floorDepth), link);
                if (floor.collider != null) chained = true;
            }
            if (floor.collider == null)
            {
                limit = Mathf.Max(0f, s - probeStep);
                hitsWall = false;
                break;
            }
            link = floor;
        }
        return limit;
    }

    /// <summary>방향이 있는 효과는 오른쪽 기준으로 만들고, 왼쪽을 볼 때 뒤집어 재생한다.</summary>
    public static void Play(FeedbackPlayer player, FeedbackDataSO feedback, Vector2 position, int direction, EnemyController owner)
    {
        if (feedback == null || player == null) return;
        var rotation = direction >= 0 ? Quaternion.identity : Quaternion.Euler(0f, 180f, 0f);
        player.PlayExact(feedback, position, rotation, owner);
    }
}
