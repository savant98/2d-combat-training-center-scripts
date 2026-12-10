using UnityEngine;

// 거미형 추적자의 정적 표면 질의. 물리 질의는 이동 모터의 RaycastEnvironment(이동 충돌 레이어, 통과 발판 규칙 포함)만 쓴다.
// - 광선 원점이 이미 벽 안이면(거리 0 적중) 표면으로 보지 않는다(IsAttached만 붙어 있는 것으로 본다).
// - QueryCount는 이 클래스를 거친 광선 수의 누적값이다(성능 계측: 구간 앞뒤 값의 차이로 센다).
public static class SpiderSurface
{
    private const float InsideDistance = 1e-4f;

    private static readonly Vector2[] Directions8 =
    {
        new(0f, -1f), new(1f, 0f), new(-1f, 0f), new(0f, 1f),
        new(.70710678f, -.70710678f), new(-.70710678f, -.70710678f), new(.70710678f, .70710678f), new(-.70710678f, .70710678f),
    };
    private static readonly Vector2[] Directions4 = { Vector2.down, Vector2.right, Vector2.left, Vector2.up };

    /// <summary>이 클래스(와 리그)가 쏜 모터 광선 수의 누적값.</summary>
    public static int QueryCount { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() => QueryCount = 0;

    /// <summary>모터 광선 하나. 맞았고 원점이 표면 밖이면 true(거리 0 적중은 false, hit에는 그대로 담긴다).</summary>
    public static bool Ray(EnemyController controller, Vector2 origin, Vector2 direction, float distance, out RaycastHit2D hit)
    {
        hit = default;
        var motor = controller != null ? controller.Motor : null;
        if (motor == null || distance <= 0f || direction.sqrMagnitude < 1e-10f) return false;
        QueryCount++;
        hit = motor.RaycastEnvironment(origin, direction.normalized, distance);
        return hit.collider != null && hit.distance > InsideDistance;
    }

    /// <summary>from에서 8방향 search 거리 안의 가장 가까운 표면 점과 법선.</summary>
    public static bool Nearest(EnemyController controller, Vector2 from, float search, out Vector2 point, out Vector2 normal)
    {
        point = from;
        normal = Vector2.up;
        float best = float.PositiveInfinity;
        for (int i = 0; i < Directions8.Length; i++)
        {
            if (!Ray(controller, from, Directions8[i], search, out var hit) || hit.distance >= best) continue;
            best = hit.distance;
            point = hit.point;
            normal = hit.normal;
        }
        return !float.IsPositiveInfinity(best);
    }

    /// <summary>
    /// goal에서 가장 가까운 표면(8방향, search 안) 위 몸 높이 자리: 표면점 + 법선 × ride.
    /// 맞은편 면이 가까우면(좁은 통로) 두 면 사이 가운데를 넘지 않게 높이를 줄인다(광선 1개 추가).
    /// </summary>
    public static bool Anchor(EnemyController controller, Vector2 goal, float ride, float search, out Vector2 anchored)
    {
        anchored = goal;
        if (!Nearest(controller, goal, search, out var point, out var normal)) return false;
        float height = Mathf.Max(0f, ride);
        if (Ray(controller, point + normal * .02f, normal, height * 2f + .1f, out var across))
            height = Mathf.Min(height, (across.distance + .02f) * .5f);
        anchored = point + normal * height;
        return true;
    }

    /// <summary>from에서 위로 maxHeight 안의 천장 점(통과 발판은 위로 쏘는 모터 광선이 이미 건너뛴다).</summary>
    public static bool CeilingAbove(EnemyController controller, Vector2 from, float maxHeight, out Vector2 point)
    {
        point = from;
        if (!Ray(controller, from, Vector2.up, maxHeight, out var hit)) return false;
        point = hit.point;
        return true;
    }

    /// <summary>from에서 아래로 maxDistance 안의 바닥 점.</summary>
    public static bool FloorBelow(EnemyController controller, Vector2 from, float maxDistance, out Vector2 point)
    {
        point = from;
        if (!Ray(controller, from, Vector2.down, maxDistance, out var hit)) return false;
        point = hit.point;
        return true;
    }

    /// <summary>center에서 4방향 중 하나라도 reach 안에 표면이 있으면 true(원점이 벽 안이어도 붙은 것으로 본다).</summary>
    public static bool IsAttached(EnemyController controller, Vector2 center, float reach)
    {
        for (int i = 0; i < Directions4.Length; i++)
        {
            if (Ray(controller, center, Directions4[i], reach, out var hit) || hit.collider != null) return true;
        }
        return false;
    }
}
