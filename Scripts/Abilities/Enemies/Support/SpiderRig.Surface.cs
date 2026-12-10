using UnityEngine;

// SpiderRig 표면 부분: 배·등 쪽 간격 광선(캐시)과 표면 Up 추정(시안 D updateUp 이식).
// - Up 목표는 다음 순서로 정한다. 목표가 없으면 Up을 그대로 유지한다((0,1)로 되돌리지 않는다).
//   1) 머리 우선(강): |v| > 2, dot(v̂, Forward) > −.2, |dot(v̂, Up)| > .6이면 목표 = facing·(−v̂.y, v̂.x). 진행이 등·배 쪽이면 머리·톱날부터 나아간다.
//   2) 디딘 발 법선 묶음: 반대 면(u < −.5)을 버리고 떠나는 면을 감쇠한다. 좁은 곳(IsNarrow)이면 가장 강한 묶음 하나에 맞춘다.
//   3) 머리 우선(약): 묶음이 목표를 내지 못하고 |v| > 2, dot(v̂, Forward) > −.2이면 같은 머리 우선 목표.
//   4) 디딘 발이 0이고 |v| ≤ 2일 때만 upCheckInterval마다 8방향 가장 가까운 표면 법선. 좁은 곳에서는 그 면이 반대 면(u < −.5)이면 버리고 Up을 유지한다.
//   강제 Up(SetForcedUp)이 있으면 그것이 이긴다(soft면 위 추정값과 반반).
// - 회전: 각 차이 da를 [−π, π]로 감고, 거의 180°이면 da = .98π × facing으로 회전 방향을 고정한다(낙하 중 머리가 아래를 지나간다).
// - 간격 광선은 Root가 .05칸 넘게 움직였거나 Up이 2° 넘게 바뀌었거나 속도가 .5 넘게 바뀌었거나 돌아서는 중일 때만 다시 쏜다.
public sealed partial class SpiderRig
{
    private const float GapDownSearch = 6f, GapUpSearch = 3f, HeadGapOffset = 1.6f;

    private float gapDown = float.PositiveInfinity, gapUp = float.PositiveInfinity, gapUpMin = float.PositiveInfinity;
    private bool gapDownOk, isNarrow;
    private Vector2 cacheRoot = new(float.NaN, float.NaN), cacheUp = Vector2.up, cacheVelocity;
    private bool nearestOk;
    private Vector2 nearestNormal = Vector2.up;
    private float nextUpCheck;

    private readonly Vector2Int[] groupKey = new Vector2Int[LegCount];
    private readonly Vector2[] groupSum = new Vector2[LegCount];
    private readonly int[] groupCount = new int[LegCount];

    /// <summary>캐시 조건을 넘었으면 간격 광선을 다시 쏘고 true(이번 프레임 다리 이상 디딤점도 다시 찾는다).</summary>
    private bool RefreshSurfaceCache(bool force)
    {
        Vector2 rootPos = transform.position;
        bool refresh = force || turning || float.IsNaN(cacheRoot.x)
            || (rootPos - cacheRoot).sqrMagnitude > .05f * .05f
            || Vector2.Angle(up, cacheUp) > 2f
            || (velocity - cacheVelocity).sqrMagnitude > .25f;
        if (!refresh) return false;
        cacheRoot = rootPos;
        cacheUp = up;
        cacheVelocity = velocity;
        MeasureGaps(rootPos);
        return true;
    }

    // 배 쪽(−Up)·등 쪽(+Up, 몸 중심과 머리 쪽 두 곳) 간격. 원점이 벽 안이면 그 광선은 없는 것으로 본다.
    private void MeasureGaps(Vector2 rootPos)
    {
        gapDownOk = SpiderSurface.Ray(controller, rootPos, -up, GapDownSearch, out var down);
        gapDown = gapDownOk ? down.distance : float.PositiveInfinity;
        gapUp = SpiderSurface.Ray(controller, rootPos, up, GapUpSearch, out var over) ? over.distance : float.PositiveInfinity;
        float head = SpiderSurface.Ray(controller, rootPos + Forward * HeadGapOffset, up, GapUpSearch, out var overHead)
            ? overHead.distance : float.PositiveInfinity;
        gapUpMin = Mathf.Min(gapUp, head);
        isNarrow = gapDown + gapUp < 2.6f;
    }

    private void UpdateUp(float dt)
    {
        float speed = velocity.magnitude;
        Vector2 dir = speed > 1e-4f ? velocity / speed : Vector2.zero;
        Vector2 forward = Forward;
        bool headBasic = !Staggered && speed > 2f && Vector2.Dot(dir, forward) > -.2f;
        bool headStrong = headBasic && Mathf.Abs(Vector2.Dot(dir, up)) > .6f;
        Vector2 headTarget = FacingSign * new Vector2(-dir.y, dir.x);

        bool has = false;
        Vector2 target = up;
        float rate = layout.upRateSurface;
        if (headStrong)
        {
            has = true;
            target = headTarget;
            rate = layout.upRateHeadFirst;
        }
        else if (SurfaceEstimate(speed, dir, out var estimate))
        {
            has = true;
            target = estimate;
            rate = layout.upRateSurface;
        }
        else if (headBasic)
        {
            has = true;
            target = headTarget;
            rate = layout.upRateHeadFirst;
        }
        else if (plantedCount == 0 && speed <= 2f)
        {
            if (Time.time >= nextUpCheck)
            {
                nextUpCheck = Time.time + Mathf.Max(.02f, layout.upCheckInterval);
                nearestOk = SpiderSurface.Nearest(controller, transform.position, layout.legReach, out _, out nearestNormal);
            }
            // 좁은 통로에서 가장 가까운 면이 반대 면(등 쪽 천장 등)이면 목표로 삼지 않는다(디딘 발 묶음과 같은 보호 — 바닥에 거꾸로 붙는 뒤집힘 방지).
            if (nearestOk && !(isNarrow && Vector2.Dot(nearestNormal, up) < -.5f))
            {
                has = true;
                target = nearestNormal;
                rate = layout.upRateSurface;
            }
        }

        if (forcedUpOn)
        {
            if (forcedUpSoft && has)
            {
                Vector2 mixed = forcedUp + target.normalized;
                target = mixed.sqrMagnitude > 1e-6f ? mixed.normalized : forcedUp;
            }
            else target = forcedUp;
            has = true;
            rate = forcedUpRate;
        }
        if (has) RotateUp(target, rate, dt);
    }

    // 디딘 발 법선 묶음(D updateUp). 반대 면 제외, 떠나는 면 감쇠, 진행 방향과 나란한 면 가중, 좁은 곳은 가장 강한 묶음.
    private bool SurfaceEstimate(float speed, Vector2 dir, out Vector2 estimate)
    {
        estimate = up;
        int groups = 0;
        for (int i = 0; i < LegCount; i++)
        {
            if (!legs[i].planted) continue;
            Vector2 n = legs[i].normal;
            var key = new Vector2Int(Mathf.RoundToInt(n.x * 4f), Mathf.RoundToInt(n.y * 4f));
            int g = -1;
            for (int j = 0; j < groups; j++)
            {
                if (groupKey[j] != key) continue;
                g = j;
                break;
            }
            if (g < 0)
            {
                g = groups++;
                groupKey[g] = key;
                groupSum[g] = Vector2.zero;
                groupCount[g] = 0;
            }
            groupSum[g] += n;
            groupCount[g]++;
        }
        if (groups == 0) return false;

        bool useWant = wantDir != Vector2.zero && speed > .5f;
        Vector2 sum = Vector2.zero, best = up;
        float bestWeight = 0f;
        int total = 0;
        for (int g = 0; g < groups; g++)
        {
            if (groupSum[g].sqrMagnitude < 1e-8f) continue;
            Vector2 n = groupSum[g].normalized;
            float u = Vector2.Dot(n, up);
            if (u < -.5f) continue;
            float leave = speed > 1.5f ? Mathf.Clamp01(1f - 1.5f * Mathf.Max(0f, Vector2.Dot(dir, n))) : 1f;
            float along = useWant ? .2f + Mathf.Abs(Vector2.Dot(new Vector2(-n.y, n.x), wantDir)) : 1f;
            float weight = groupCount[g] * (1f + .6f * u) * along * leave;
            if (weight <= .01f) continue;
            sum += n * weight;
            total += groupCount[g];
            if (weight > bestWeight)
            {
                bestWeight = weight;
                best = n;
            }
        }
        if (total < 2 || sum.magnitude <= .4f) return false;
        estimate = IsNarrow ? best : sum.normalized;
        return true;
    }

    private void RotateUp(Vector2 target, float rate, float dt)
    {
        if (target.sqrMagnitude < 1e-8f || float.IsNaN(target.x) || float.IsNaN(target.y)) return;
        float current = Mathf.Atan2(up.y, up.x), goal = Mathf.Atan2(target.y, target.x);
        float da = Mathf.Repeat(goal - current + Mathf.PI, 2f * Mathf.PI) - Mathf.PI;
        if (Mathf.Abs(Mathf.Abs(da) - Mathf.PI) < .05f) da = .98f * Mathf.PI * FacingSign;
        current += da * SpiderIK.Ease(rate, dt);
        up = new Vector2(Mathf.Cos(current), Mathf.Sin(current));
    }
}
