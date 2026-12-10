using UnityEngine;

// 거미 리그(SpiderRig)의 정적 수학. 상태가 없고 물리 질의를 하지 않는다.
// - Solve: 두 관절 IK. FencerRig.SolveArm과 같은 식(팔 길이 안으로 당긴 끝점 + 굽힘 쪽 관절)을 2D로 옮겼다.
// - W3: 빠른 돌아서기 중 3D 몸 기준점을 옆모습에 투영한다(yaw = 머리가 화면 쪽으로 도는 각, obl = 먼 쪽이 뒤·위로 어긋나는 의사 깊이).
// - StepArc: 걸음 호(보간 + 사인 들림).
public static class SpiderIK
{
    /// <summary>
    /// 두 관절 IK. root에서 target으로 upper·lower 길이의 두 마디를 뻗는다. 닿지 않으면 끝점을 닿는 거리로 당긴다.
    /// bendSign ≥ 0이면 root → target 방향의 왼쪽(반시계 90°)으로, 음수면 오른쪽으로 관절이 굽는다. 당기지 않고 닿았으면 true.
    /// </summary>
    public static bool Solve(Vector2 root, Vector2 target, float upper, float lower, float bendSign, out Vector2 joint, out Vector2 end)
    {
        upper = Mathf.Max(1e-4f, upper);
        lower = Mathf.Max(1e-4f, lower);
        Vector2 delta = target - root;
        float distance = delta.magnitude;
        Vector2 n = distance > 1e-5f ? delta / distance : Vector2.right;
        float min = Mathf.Abs(upper - lower) + .01f, max = (upper + lower) * .999f;
        float reach = Mathf.Clamp(distance, min, max);
        end = root + n * reach;
        float a = (upper * upper - lower * lower + reach * reach) / (2f * reach);
        float h = Mathf.Sqrt(Mathf.Max(0f, upper * upper - a * a));
        var side = new Vector2(-n.y, n.x);
        joint = root + n * a + side * (bendSign >= 0f ? h : -h);
        return distance >= min - 1e-4f && distance <= max + 1e-4f;
    }

    /// <summary>극 벡터 pole 쪽으로 굽는 두 관절 IK(두 해 중 관절이 pole 쪽에 더 가까운 것).</summary>
    public static bool SolvePole(Vector2 root, Vector2 target, float upper, float lower, Vector2 pole, out Vector2 joint, out Vector2 end)
    {
        Vector2 delta = target - root;
        var side = new Vector2(-delta.y, delta.x);
        return Solve(root, target, upper, lower, Vector2.Dot(side, pole) >= 0f ? 1f : -1f, out joint, out end);
    }

    /// <summary>
    /// 3D 몸 기준점 p(x = 머리 쪽, y = 등 쪽, z = 화면 쪽)를 옆모습 월드 점으로 투영한다.
    /// pos·fwd·up = 몸 중심과 앞·위 단위 벡터, obl = (먼 쪽이 뒤로, 위로) 어긋나는 비율, yawDeg = 머리가 화면 쪽으로 도는 각(0~90).
    /// </summary>
    public static Vector2 W3(Vector2 pos, Vector2 fwd, Vector2 up, Vector2 obl, float yawDeg, Vector3 p)
    {
        float a = yawDeg * Mathf.Deg2Rad, c = Mathf.Cos(a), s = Mathf.Sin(a);
        float u = p.x * c - p.z * s, zz = p.x * s + p.z * c;
        return pos + fwd * (u + obl.x * zz) + up * (p.y - obl.y * zz);
    }

    /// <summary>W3 투영의 깊이(클수록 화면 쪽).</summary>
    public static float Depth3(float yawDeg, float x, float z)
    {
        float a = yawDeg * Mathf.Deg2Rad;
        return x * Mathf.Sin(a) + z * Mathf.Cos(a);
    }

    /// <summary>걸음 호: from → to를 부드럽게 보간하고 up 방향으로 lift × sin(π·t)만큼 든다(up은 단위 벡터로 준다).</summary>
    public static Vector2 StepArc(Vector2 from, Vector2 to, Vector2 up, float t01, float lift)
    {
        float t = Mathf.Clamp01(t01);
        float s = t * t * (3f - 2f * t);
        return Vector2.Lerp(from, to, s) + up * (lift * Mathf.Sin(Mathf.PI * t));
    }

    /// <summary>
    /// 바늘 발의 발목: 발끝 foot에서 표면 법선 쪽으로, 엉덩이 쪽으로 tilt만큼 기운 방향 × 발톱 길이.
    /// </summary>
    public static Vector2 AnkleFromFoot(Vector2 foot, Vector2 normal, Vector2 hip, float clawLength, float tilt = .32f)
    {
        Vector2 toHip = hip - foot;
        toHip -= normal * Vector2.Dot(toHip, normal);
        Vector2 direction = toHip.sqrMagnitude > 1e-12f ? (normal + toHip.normalized * tilt).normalized : normal;
        return foot + direction * clawLength;
    }

    /// <summary>origin에서 point까지를 최대 maxLength로 자른 점.</summary>
    public static Vector2 ClampReach(Vector2 origin, Vector2 point, float maxLength)
    {
        Vector2 delta = point - origin;
        float length = delta.magnitude;
        return length > maxLength && length > 1e-6f ? origin + delta * (maxLength / length) : point;
    }

    /// <summary>벡터 각도(도, +x = 0, 반시계 +).</summary>
    public static float Angle(Vector2 v) => Mathf.Atan2(v.y, v.x) * Mathf.Rad2Deg;

    /// <summary>벡터를 deg도 반시계로 돌린다.</summary>
    public static Vector2 Rotate(Vector2 v, float deg)
    {
        float r = deg * Mathf.Deg2Rad, c = Mathf.Cos(r), s = Mathf.Sin(r);
        return new Vector2(c * v.x - s * v.y, s * v.x + c * v.y);
    }

    /// <summary>프레임률과 무관한 지수 보간 계수 1 − e^(−rate·dt).</summary>
    public static float Ease(float rate, float dt) => 1f - Mathf.Exp(-Mathf.Max(0f, rate) * Mathf.Max(0f, dt));

    /// <summary>0~1 부드러운 계단(smoothstep).</summary>
    public static float Smooth(float t)
    {
        t = Mathf.Clamp01(t);
        return t * t * (3f - 2f * t);
    }
}
