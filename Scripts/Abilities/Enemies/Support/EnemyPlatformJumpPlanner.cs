using UnityEngine;

/// <summary>발판 도약 한계값(칸). 도약 패턴 데이터가 만들어 넘긴다.</summary>
public readonly struct EnemyPlatformJumpLimits
{
    public readonly float MinHeightDifference, MaxRise, MaxDrop, MaxDistance, HorizontalSpeed, ApexClearance, LandingOffset;
    /// <summary>
    /// 탄도 궤적(선택, 기본 꺼짐): 가로는 비행 내내 같은 속도, 세로는 중력 포물선 — 발사 속도 한 번 + 컨트롤러 중력으로 날 때 쓴다.
    /// 켜면 HorizontalSpeed는 '최대 가로 속도'이고, 먼 발판·발판 모서리는 꼭대기를 ApexStep씩 MaxExtraApex까지 올려 다시 확인한다.
    /// </summary>
    public readonly bool Ballistic;
    public readonly float MaxExtraApex, ApexStep;

    public EnemyPlatformJumpLimits(float minHeightDifference, float maxRise, float maxDrop, float maxDistance, float horizontalSpeed,
        float apexClearance, float landingOffset, bool ballistic = false, float maxExtraApex = 0f, float apexStep = .5f)
    {
        MinHeightDifference = minHeightDifference;
        MaxRise = maxRise;
        MaxDrop = maxDrop;
        MaxDistance = maxDistance;
        HorizontalSpeed = horizontalSpeed;
        ApexClearance = apexClearance;
        LandingOffset = landingOffset;
        Ballistic = ballistic;
        MaxExtraApex = Mathf.Max(0f, maxExtraApex);
        ApexStep = Mathf.Max(.05f, apexStep);
    }
}

/// <summary>
/// Player와 다른 높이의 발판으로 건너가는 도약 궤적. 출발점에서 시간에 따른 위치를 돌려준다.
/// 위는 중력 포물선, 가로는 crossStart부터 crossTime 동안 목표 x로 옮긴다(높은 발판 옆면에 닿지 않게 발이 먼저 오른 뒤 건너가는 궤적도 같은 식).
/// 탄도 궤적은 crossStart 0·crossTime = Duration이라 가로가 시간에 비례하는 진짜 포물선이다(InitialVelocity로 한 번 쏘고 중력에 맡길 수 있다).
/// </summary>
public readonly struct EnemyPlatformJumpPath
{
    private readonly Vector2 origin;
    private readonly float targetX, launchSpeed, gravity, crossStart, crossTime;
    public readonly float Duration;

    public EnemyPlatformJumpPath(Vector2 origin, float targetX, float launchSpeed, float gravity, float duration, float crossStart, float crossTime)
    {
        this.origin = origin;
        this.targetX = targetX;
        this.launchSpeed = launchSpeed;
        this.gravity = gravity;
        Duration = duration;
        this.crossStart = crossStart;
        this.crossTime = crossTime;
    }

    public float TargetX => targetX;
    public int Direction => targetX >= origin.x ? 1 : -1;
    /// <summary>중력 크기(칸/초², 양수)</summary>
    public float Gravity => gravity;
    /// <summary>출발 속도(가로 = 건너는 평균 속도, 세로 = 발사 속도). 탄도 궤적이면 이 속도로 쏜 포물선이 곧 이 궤적이다.</summary>
    public Vector2 InitialVelocity => new((targetX - origin.x) / Mathf.Max(1e-4f, crossTime), launchSpeed);

    public Vector2 PositionAt(float time) => new(
        Mathf.Lerp(origin.x, targetX, (time - crossStart) / crossTime),
        origin.y + (launchSpeed - gravity * .5f * time) * time);
}

// 적의 발판 도약 경로 계산(HeavyFencer 발판 도약에서 옮김 — 2026-12-18 광학병기훈련 새 적도 같은 판정을 쓴다).
// Player가 딛고 있는 발판 위 Player 앞자리(없으면 Player 발밑)에 착지하는 포물선을 만들고, 모터 몸 쓸기(CastBody)로 경로 전체가 비었는지 확인한다.
// 단단한 발판 옆면에 닿는 경로는 발이 먼저 올라간 뒤 건너가는 경로로 한 번 더 확인한다. 경사 레일은 대상이 아니다.
// 탄도 궤적(limits.Ballistic, 2026-12-19 굴착 휠 도약 강습)은 발이 먼저 오르는 경로를 쓰지 않고 꼭대기를 올려 다시 확인한다(기본 꺼짐 — 다른 적은 그대로).
public static class EnemyPlatformJumpPlanner
{
    private const float PathStep = .06f;
    private const float LandingSlack = .12f;
    /// <summary>착지 판정 여유 시간(초). 경로 시간 + 이 값이 실행 시간 안이어야 한다.</summary>
    public const float LandingTime = .08f;

    public static bool TryBuild(EnemyController controller, Collider2D body, PlayerController player, in EnemyPlatformJumpLimits limits,
        float maxFlightTime, out EnemyPlatformJumpPath result)
    {
        result = default;
        if (controller == null || !controller.IsGrounded || !controller.GravityOn || controller.Gravity >= 0f || controller.Motor == null || body == null
            || player == null || !player.isActiveAndEnabled || !player.IsGrounded || player.Motor == null
            || !player.TryGetComponent(out Collider2D playerBody))
            return false;

        Collider2D platform = player.Motor.GroundCollider;
        if (platform == null) return false;
        // [경사] 레일은 발판 점프 대상이 아니다(착지 판정 CastBody가 상자 모서리 기준이라 경사 레일에서 착지 높이가 어긋난다).
        if (RaycastMotor2D.IsRailSurface(platform)) return false;
        Vector2 origin = controller.transform.position;
        float playerX = player.transform.position.x;
        float offset = playerX - origin.x;
        if (Mathf.Abs(offset) > limits.MaxDistance + limits.LandingOffset) return false;

        RaycastMotor2D.PrepareAttackQueries();
        float playerFeet = playerBody.bounds.min.y;
        float feetOffset = body.bounds.min.y - origin.y;
        float height = playerFeet - (origin.y + feetOffset);
        if (Mathf.Abs(height) < limits.MinHeightDifference || height > limits.MaxRise || height < -limits.MaxDrop)
            return false;

        // 같은 발판의 Player 앞자리를 먼저 찾고, 가장자리에 서 있으면 Player 발밑도 확인한다.
        float nearX = playerX - Mathf.Sign(offset) * Mathf.Min(limits.LandingOffset, Mathf.Abs(offset) * .7f);
        if (Mathf.Abs(playerX - nearX) > .05f && TryLanding(controller, origin, feetOffset, nearX, playerFeet, platform, limits, maxFlightTime, out result))
            return true;
        return TryLanding(controller, origin, feetOffset, playerX, playerFeet, platform, limits, maxFlightTime, out result);
    }

    private static bool TryLanding(EnemyController controller, Vector2 origin, float feetOffset, float x, float playerFeet, Collider2D platform,
        in EnemyPlatformJumpLimits limits, float maxFlightTime, out EnemyPlatformJumpPath result)
    {
        result = default;
        float distance = Mathf.Abs(x - origin.x);
        if (distance > limits.MaxDistance) return false;

        var motor = controller.Motor;
        var feet = new Vector2(x, playerFeet + LandingSlack);
        var floor = motor.RaycastFloorBelow(feet, LandingSlack, LandingSlack * 3f);
        if (floor.collider != platform || floor.normal.y < .55f) return false;

        float targetY = floor.point.y - feetOffset + .04f;
        float gravity = -controller.Gravity;
        if (limits.Ballistic) return TryBallistic(motor, origin, x, targetY, gravity, distance, platform, limits, maxFlightTime, out result);
        float rise = Mathf.Max(0f, targetY - origin.y) + limits.ApexClearance;
        float launchSpeed = Mathf.Sqrt(2f * gravity * rise);
        float descent = Mathf.Sqrt(2f * (origin.y + rise - targetY) / gravity);
        float duration = launchSpeed / gravity + descent;
        float crossTime = Mathf.Max(.05f, distance / limits.HorizontalSpeed);
        float latestStart = duration - crossTime - .06f;
        if (latestStart < 0f || duration + LandingTime > maxFlightTime) return false;

        var candidate = new EnemyPlatformJumpPath(origin, x, launchSpeed, gravity, duration, 0f, crossTime);
        if (PathIsClear(motor, candidate, platform))
        {
            result = candidate;
            return true;
        }

        // 단단한 발판의 옆면에 닿는다면 발이 먼저 올라갈 수 있는지 확인한다.
        if (targetY <= origin.y || latestStart < PathStep) return false;
        candidate = new EnemyPlatformJumpPath(origin, x, launchSpeed, gravity, duration, latestStart, crossTime);
        if (!PathIsClear(motor, candidate, platform)) return false;
        result = candidate;
        return true;
    }

    // 탄도: 꼭대기 여유를 ApexClearance부터 ApexStep씩 올리며, 가로 속도 한도·비행 시간·경로(몸 쓸기)를 처음 통과하는 포물선을 쓴다.
    private static bool TryBallistic(RaycastMotor2D motor, Vector2 origin, float x, float targetY, float gravity, float distance, Collider2D platform,
        in EnemyPlatformJumpLimits limits, float maxFlightTime, out EnemyPlatformJumpPath result)
    {
        result = default;
        int tries = Mathf.FloorToInt(limits.MaxExtraApex / limits.ApexStep + 1e-3f);
        for (int i = 0; i <= tries; i++)
        {
            float rise = Mathf.Max(0f, targetY - origin.y) + limits.ApexClearance + limits.ApexStep * i;
            float launchSpeed = Mathf.Sqrt(2f * gravity * rise);
            float duration = launchSpeed / gravity + Mathf.Sqrt(2f * Mathf.Max(0f, origin.y + rise - targetY) / gravity);
            if (duration + LandingTime > maxFlightTime) return false;   // 더 올리면 더 길어진다
            if (distance / duration > limits.HorizontalSpeed) continue;   // 더 올리면 더 오래 날아 가로가 느려진다
            var candidate = new EnemyPlatformJumpPath(origin, x, launchSpeed, gravity, duration, 0f, duration);
            if (!PathIsClear(motor, candidate, platform)) continue;
            result = candidate;
            return true;
        }
        return false;
    }

    private static bool PathIsClear(RaycastMotor2D motor, EnemyPlatformJumpPath path, Collider2D platform)
    {
        Vector2 from = path.PositionAt(0f);
        int steps = Mathf.CeilToInt(path.Duration / PathStep);
        for (int i = 1; i <= steps; i++)
        {
            Vector2 to = path.PositionAt(path.Duration * i / steps);
            Vector2 delta = to - from;

            // 모터의 이동 순서와 같이 가로를 확인한 뒤, 옮긴 x에서 위·아래를 확인한다.
            if (Mathf.Abs(delta.x) > .001f && motor.CastBody(from, Vector2.right * Mathf.Sign(delta.x), Mathf.Abs(delta.x)).collider != null)
                return false;
            if (Mathf.Abs(delta.y) > .001f)
            {
                Vector2 verticalStart = new(to.x, from.y);
                var hit = motor.CastBody(verticalStart, Vector2.up * Mathf.Sign(delta.y), Mathf.Abs(delta.y));
                if (hit.collider != null) return false;
            }
            from = to;
        }

        var landing = motor.CastBody(from, Vector2.down, LandingSlack * 2f);
        return landing.collider == platform && landing.normal.y >= .55f;
    }
}
