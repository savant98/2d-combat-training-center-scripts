using UnityEngine;

// SkyFencer(스카이 펜서) 패턴들이 함께 쓰는 비행 이동 도우미. 지상 펜서의 FencerMotion(수평 이동·발판 끝)을 비행용(2D 방향·몸 쓸기)으로 바꾼 것이다.
// 이동은 controller.Velocity만 바꾸고, 지형 질의는 모두 기존 모터(RaycastMotor2D의 CastBody·RaycastEnvironment)를 쓴다.
public static class SkyFencerFlight
{
    /// <summary>
    /// 노리는 대상 위치(월드)를 읽는다(EnemyTargeting.TargetOf — 기본 Player, 습격 적은 재정의된 서버 코어·광차 조준점).
    /// 대상이 없거나 꺼져 있으면 false.
    /// </summary>
    public static bool TryGetPlayer(EnemyController controller, out Vector2 position)
    {
        var target = EnemyTargeting.TargetOf(controller);
        bool active = target != null && target.gameObject.activeInHierarchy;
        position = active ? (Vector2)target.position : Vector2.zero;
        return active;
    }

    /// <summary>
    /// 몸(이동 상자)을 from(Transform 위치)에서 direction으로 wanted칸 옮길 때 지형 앞에 margin을 남기고 갈 수 있는 거리(칸).
    /// 막히면 blocked가 true다. 모터가 없으면 wanted를 그대로 돌려준다.
    /// </summary>
    public static float ClearBody(EnemyController controller, Vector2 from, Vector2 direction, float wanted, float margin, out bool blocked)
    {
        blocked = false;
        float limit = Mathf.Max(0f, wanted);
        var motor = controller != null ? controller.Motor : null;
        if (motor == null || limit <= 0f || direction.sqrMagnitude < 1e-8f) return limit;
        var hit = motor.CastBody(from, direction.normalized, limit + margin);
        if (hit.collider == null) return limit;
        float allowed = Mathf.Max(0f, hit.distance - margin);
        if (allowed >= limit) return limit;
        blocked = true;
        return allowed;
    }

    /// <summary>
    /// 손(hand)에서 tipReach 앞에 있는 칼끝이 direction으로 wanted칸 나아갈 때 지형 앞에 margin을 남기는 거리(칸).
    /// 막히면 blocked가 true이고 point는 칼끝이 닿는 지형 자리다.
    /// </summary>
    public static float ClearTip(EnemyController controller, Vector2 hand, Vector2 direction, float wanted, float tipReach, float margin,
        out bool blocked, out Vector2 point)
    {
        blocked = false;
        float limit = Mathf.Max(0f, wanted);
        direction = direction.sqrMagnitude > 1e-8f ? direction.normalized : Vector2.right;
        point = hand + direction * (limit + tipReach);
        var motor = controller != null ? controller.Motor : null;
        if (motor == null) return limit;
        var hit = motor.RaycastEnvironment(hand, direction, limit + tipReach + margin);
        if (hit.collider == null) return limit;
        float allowed = Mathf.Max(0f, hit.distance - tipReach - margin);
        if (allowed >= limit) return limit;
        blocked = true;
        point = hit.point;
        return allowed;
    }

    /// <summary>
    /// from에서 path만큼을 duration초에 고르게 나아가는 속도(FencerSlashComboAbility.Advance의 2D판). 지금 정한 속도는 다음 프레임까지
    /// 유지되므로 다음 프레임 시각의 목표 위치까지 남은 만큼을 그 시간으로 나눈다. 긴 프레임에서도 덜 가거나 넘어가지 않고, 최고 속도는 평균의 2배다.
    /// </summary>
    public static Vector2 Advance(Vector2 position, Vector2 from, Vector2 path, float duration, float elapsed)
    {
        float length = path.magnitude;
        if (length < 1e-4f) return Vector2.zero;
        float frame = Mathf.Max(Time.deltaTime, Time.fixedDeltaTime);
        float span = Mathf.Max(.01f, duration);
        Vector2 goal = from + path * Mathf.Clamp01((elapsed + frame) / span);
        Vector2 need = goal - position;
        float distance = need.magnitude;
        if (distance <= .005f) return Vector2.zero;
        return need / distance * Mathf.Min(distance / frame, 2f * length / span);
    }

    /// <summary>
    /// 지형에 막혀 거의 나아가지 못한 시간을 잰다(바닥·천장은 모터 벽 알림이 없다). 이번 프레임 전진(advanced)이 기대 전진(속도 × 프레임)의
    /// 20%보다 작으면 stall에 시간을 더하고, 충분히 나아가면 0으로 되돌린다. 고정 틱이 없는 프레임이 이어져도 오판하지 않게 3틱 이상을 본다.
    /// </summary>
    public static bool IsStalled(ref float stall, float advanced, float speed)
    {
        float expected = speed * Time.deltaTime;
        if (expected < .005f || advanced > expected * .2f)
        {
            stall = 0f;
            return false;
        }
        stall += Time.deltaTime;
        return stall >= Mathf.Max(.06f, Time.fixedDeltaTime * 3f);
    }

    /// <summary>방향의 높이각(도, 수평 0, 위 +).</summary>
    public static float Elevation(Vector2 direction) => Mathf.Atan2(direction.y, Mathf.Abs(direction.x)) * Mathf.Rad2Deg;

    /// <summary>side 쪽(+1 오른쪽, -1 왼쪽)으로 높이각 elevation(도, 위 +)만큼 기운 단위 방향(월드).</summary>
    public static Vector2 FromElevation(int side, float elevation)
    {
        float rad = elevation * Mathf.Deg2Rad;
        return new Vector2(Mathf.Cos(rad) * (side >= 0 ? 1f : -1f), Mathf.Sin(rad));
    }

    /// <summary>
    /// 월드 방향을 큰 검 각도(Model 좌표, 0 = 칼끝 위, + = 반시계)로 바꾼다. 바라보는 방향(좌우 반전)과 몸 기울기(tilt)를 뺀다.
    /// 겨눔 준비 중 각도를 보간할 때 쓰고, 고정된 뒤에는 FencerRig.BladeWorldAim이 같은 식으로 매 자세마다 정한다.
    /// </summary>
    public static float BladeAngleFor(Vector2 worldDirection, int face, float tilt)
        => Mathf.Atan2(-worldDirection.x * (face >= 0 ? 1f : -1f), worldDirection.y) * Mathf.Rad2Deg - tilt;
}
