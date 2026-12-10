using UnityEngine;

// SpiderRig 다리 부분: 세 다리 교대 보행·이상 디딤점 광선·접기·경직 주저앉음·IK 쓰기.
// - 다리 순서: near1(0), near2(1), near3(2), far1(3), far2(4), far3(5). 묶음 g0 = {far1, near2, far3}, g1 = {near1, far2, near3}.
// - 이상 디딤점: 몸 프레임 쉬는 자리(rest, 돌아서는 중에는 W3 투영 3D 디딤) + 속도 × cycle × .325(최대 1.4칸)를 목표로,
//   엉덩이 → 목표 방향 광선(다리 길이 합 × .98)이 맞은 점. 빗나가면 엉덩이 → −Up 광선. 반대 면(dot(n, Up) < −.5)과 닿지 않는 점은 버린다.
// - 걸음: 디딘 발이 이상 디딤점에서 문턱(평소 .85, 돌아서는 중 .3)을 넘게 벗어나거나 닿지 않으면 그 다리 묶음 전체가 걷는다(다른 묶음이 모두 디뎌 있을 때).
//   디딤점이 없는 다리는 접고, 디딘 발이 0인 상태가 airborneTuckDelay를 넘으면 Airborne.
// - 보간 보정: 월드에 고정한 발은 IK 점을 F − (PresentationPosition − Root)로 쓴다(그리기 직전 Renderer가 보간 위치로 옮겨지므로).
public sealed partial class SpiderRig
{
    private struct LegState
    {
        public Vector2 foot, normal, from, to, toNormal, idealPoint, idealNormal;
        public bool planted, stepping, anchored, idealOk;
        public float t, duration, lift;
    }

    private readonly LegState[] legs = new LegState[LegCount];
    private readonly Vector2[] hipWorld = new Vector2[LegCount];
    private readonly bool[] wantStep = new bool[LegCount];
    private readonly float[] stepOffset = new float[LegCount];
    private int plantedCount, ceilingFeet, steppingCount, nextGroup;
    private float airTime;
    private bool airborne, idealsValid;
    private Vector2 lastBodyPos;

    private static int GroupOf(int leg) => (leg + 1) % 2;

    private Vector3 Hip3(int i)
    {
        Vector3 h = Vec3(layout.hip3, i);
        if (h == Vector3.zero)
        {
            Vector2 flat = Vec(layout.hips, i);
            h = new Vector3(flat.x, flat.y, i < 3 ? .3f : -.3f);
        }
        return h;
    }

    private void ComputeHips()
    {
        if (turning)
        {
            BodyAxes(out var forward, out var back);
            Vector2 bodyPos = body.position;
            float yaw = VisibleYaw;
            for (int i = 0; i < LegCount; i++) hipWorld[i] = SpiderIK.W3(bodyPos, forward, back, layout.obl, yaw, Hip3(i));
            return;
        }
        for (int i = 0; i < LegCount; i++) hipWorld[i] = body.TransformPoint(Vec(layout.hips, i));
    }

    // 쉬는 디딤 자리(월드). 돌아서는 중에는 W3(rest.x − obl.x·zf, rest.y, zf), zf = sign(hip3.z)·footZ.
    private Vector2 RestTarget(int i)
    {
        Vector2 rest = Vec(layout.rest, i);
        if (!turning) return body.TransformPoint(rest);
        BodyAxes(out var forward, out var back);
        Vector3 h = Hip3(i);
        float zf = (h.z >= 0f ? 1f : -1f) * layout.footZ;
        return SpiderIK.W3(body.position, forward, back, layout.obl, VisibleYaw, new Vector3(rest.x - layout.obl.x * zf, rest.y, zf));
    }

    private bool FindIdeal(int i, Vector2 lead, out Vector2 point, out Vector2 normal)
    {
        point = default;
        normal = up;
        if (controller == null) return false;
        Vector2 hip = hipWorld[i];
        Vector3 segs = LegSegs(layout, i);
        float reach = (segs.x + segs.y + segs.z) * .98f;
        Vector2 toGoal = RestTarget(i) + lead - hip;
        if (toGoal.sqrMagnitude > 1e-6f && SpiderSurface.Ray(controller, hip, toGoal, reach, out var hit) && ValidFoot(hip, hit.point, hit.normal, segs))
        {
            point = hit.point;
            normal = hit.normal;
            return true;
        }
        if (SpiderSurface.Ray(controller, hip, -up, reach, out hit) && ValidFoot(hip, hit.point, hit.normal, segs))
        {
            point = hit.point;
            normal = hit.normal;
            return true;
        }
        return false;
    }

    private bool ValidFoot(Vector2 hip, Vector2 point, Vector2 normal, Vector3 segs)
    {
        if (Vector2.Dot(normal, up) < -.5f) return false;
        Vector2 ankle = SpiderIK.AnkleFromFoot(point, normal, hip, segs.z, .32f);
        return (ankle - hip).magnitude <= segs.x + segs.y - .01f;
    }

    private void UpdateLegs(float dt, bool refresh)
    {
        Vector2 bodyPos = body.position;
        Vector2 bodyDelta = bodyPos - lastBodyPos;
        lastBodyPos = bodyPos;
        ComputeHips();

        // 디디지 않은 다리는 몸이 움직인 만큼 함께 옮긴다.
        for (int i = 0; i < LegCount; i++)
            if (!legs[i].planted && !legs[i].stepping) legs[i].foot += bodyDelta;

        if (staggerStage == PursuerHealth.StaggerStage.Down)
        {
            SlumpLegs(dt);
            FinishLegs(dt);
            return;
        }
        if (stanceExplicit && stance == Stance.Tuck)
        {
            PoseFreeLegs(dt, false, 22f);
            FinishLegs(dt);
            return;
        }
        if (stance == Stance.Land)
        {
            PoseFreeLegs(dt, true, 16f);
            FinishLegs(dt);
            return;
        }

        var gait = CurrentGait();
        float speed = velocity.magnitude;
        bool bracing = turning && turnTime < TurnBrace;
        float threshold = turning ? layout.turnStepThreshold : layout.stepThreshold;
        float duration = turning
            ? layout.turnStepSeconds
            : .5f * Mathf.Max(.05f, gait.cycle) * Mathf.Clamp(gait.speed / Mathf.Max(speed, .01f), .7f, 1.6f);
        Vector2 lead = turning ? Vector2.zero : Vector2.ClampMagnitude(velocity * (gait.cycle * .325f), 1.4f);

        if (refresh || !idealsValid)
        {
            for (int i = 0; i < LegCount; i++)
                legs[i].idealOk = FindIdeal(i, lead, out legs[i].idealPoint, out legs[i].idealNormal);
            idealsValid = true;
        }

        // 걸음 진행
        steppingCount = 0;
        for (int i = 0; i < LegCount; i++)
        {
            ref var leg = ref legs[i];
            if (!leg.stepping) continue;
            // 걷는 동안 몸이 나아간 만큼 착지점을 지금 이상 디딤점으로 옮긴다(같은 면에서 1칸 안일 때만 — 다른 면으로 튀지 않게).
            if (leg.idealOk && (leg.idealPoint - leg.to).sqrMagnitude < 1f)
            {
                leg.to = leg.idealPoint;
                leg.toNormal = leg.idealNormal;
            }
            leg.t += dt / Mathf.Max(.01f, leg.duration);
            if (leg.t >= 1f)
            {
                leg.stepping = false;
                leg.planted = true;
                leg.foot = leg.to;
                leg.normal = leg.toNormal;
                continue;
            }
            Vector2 arcUp = up + leg.toNormal;
            arcUp = arcUp.sqrMagnitude > 1e-6f ? arcUp.normalized : up;
            leg.foot = SpiderIK.StepArc(leg.from, leg.to, arcUp, leg.t, leg.lift);
            steppingCount++;
        }

        // 걸음이 필요한 다리
        for (int i = 0; i < LegCount; i++)
        {
            ref var leg = ref legs[i];
            wantStep[i] = false;
            stepOffset[i] = 0f;
            if (leg.stepping) continue;
            if (leg.planted)
            {
                Vector3 segs = LegSegs(layout, i);
                bool over = (leg.foot - hipWorld[i]).magnitude > (segs.x + segs.y + segs.z) * .995f;
                bool opposite = Vector2.Dot(leg.normal, up) < -.5f;
                if (leg.idealOk)
                {
                    stepOffset[i] = (leg.foot - leg.idealPoint).magnitude;
                    wantStep[i] = stepOffset[i] > threshold || over || opposite;
                }
                else if (over || opposite)
                {
                    leg.planted = false;
                    leg.anchored = false;
                }
            }
            if (!leg.planted && !leg.idealOk)
            {
                leg.anchored = false;
                leg.normal = up;
                leg.foot = Vector2.Lerp(leg.foot, FoldPoint(i), SpiderIK.Ease(14f, dt));
            }
        }

        if (!bracing)
        {
            int walking = -1;
            for (int i = 0; i < LegCount; i++)
            {
                if (!legs[i].stepping) continue;
                walking = GroupOf(i);
                break;
            }
            if (walking >= 0)
            {
                for (int i = 0; i < LegCount; i++)
                    if (GroupOf(i) == walking && !legs[i].stepping && wantStep[i]) StartStep(i, duration, gait);
            }
            else
            {
                int pick = GroupReady(nextGroup) ? nextGroup : GroupReady(1 - nextGroup) ? 1 - nextGroup : -1;
                if (pick >= 0)
                {
                    for (int i = 0; i < LegCount; i++)
                    {
                        if (GroupOf(i) != pick || legs[i].stepping || !legs[i].idealOk) continue;
                        if (wantStep[i] || (legs[i].planted && stepOffset[i] > .1f)) StartStep(i, duration, gait);
                    }
                    nextGroup = 1 - pick;
                }
            }
            // 디딤점이 생긴 비접지 다리는 묶음과 관계없이 바로 디딘다.
            for (int i = 0; i < LegCount; i++)
                if (!legs[i].planted && !legs[i].stepping && legs[i].idealOk) StartStep(i, duration, gait);
        }
        FinishLegs(dt);
    }

    // 묶음 g가 걸을 수 있다: 걸음이 필요한 다리가 있고, 다른 묶음의 디딤 가능한 다리가 모두 디뎌 있다.
    private bool GroupReady(int g)
    {
        bool any = false;
        for (int i = 0; i < LegCount; i++)
        {
            if (GroupOf(i) == g)
            {
                if (wantStep[i]) any = true;
            }
            else if (legs[i].idealOk && !legs[i].planted) return false;
        }
        return any;
    }

    private void StartStep(int i, float duration, SpiderGait gait)
    {
        ref var leg = ref legs[i];
        leg.from = leg.foot;
        leg.to = leg.idealPoint;
        leg.toNormal = leg.idealNormal;
        leg.t = 0f;
        leg.duration = Mathf.Max(.01f, duration);
        float liftScale = Val(layout.legLift, i, 1f);
        leg.lift = turning ? layout.turnStepLift : gait.lift * (liftScale > 0f ? liftScale : 1f);
        leg.stepping = true;
        leg.planted = false;
        leg.anchored = true;
        StepCount++;
    }

    // 접는 자리(Body 로컬): 다리를 배 아래로 모은다.
    private Vector2 FoldPoint(int i)
    {
        Vector2 rest = Vec(layout.rest, i);
        return body.TransformPoint(new Vector2(rest.x * .35f + .2f, -.55f - .04f * (i % 3)));
    }

    // 명시적 Tuck(접기)·Land(착지 직전 펼침): 디디지 않고 몸 기준 자리로 모은다.
    private void PoseFreeLegs(float dt, bool spread, float rate)
    {
        float k = SpiderIK.Ease(rate, dt);
        for (int i = 0; i < LegCount; i++)
        {
            ref var leg = ref legs[i];
            Vector2 rest = Vec(layout.rest, i);
            Vector2 target = spread ? (Vector2)body.TransformPoint(new Vector2(rest.x * .9f, rest.y * .85f)) : FoldPoint(i);
            leg.foot = Vector2.Lerp(leg.foot, target, k);
            leg.planted = leg.stepping = leg.anchored = false;
            leg.normal = up;
        }
        steppingCount = 0;
        idealsValid = false;
    }

    // 경직 Down: 표면이 있으면 다리를 바깥으로 뻗어 주저앉는다(near2는 경련). 표면이 없으면 접는다.
    private void SlumpLegs(float dt)
    {
        bool surface = gapDownOk && gapDown <= layout.ride + 1.2f;
        if (!surface)
        {
            PoseFreeLegs(dt, false, 14f);
            return;
        }
        Vector2 rootPos = transform.position;
        Vector2 floor = rootPos - up * gapDown;
        Vector2 forward = Forward;
        float k = SpiderIK.Ease(10f, dt);
        for (int i = 0; i < LegCount; i++)
        {
            Vector3 segs = LegSegs(layout, i);
            int index = i % 3;
            bool far = i >= 3;
            float reach = (segs.x + segs.y) * (index == 2 ? .9f : .82f) - (far ? .15f : 0f);
            Vector2 hip = hipWorld[i];
            float height = Mathf.Max(0f, Vector2.Dot(hip - floor, up));
            float horizontal = Mathf.Sqrt(Mathf.Max(.09f, reach * reach - height * height));
            float side = Vec(layout.rest, i).x - Vec(layout.hips, i).x >= 0f ? 1f : -1f;
            Vector2 target = hip - up * height + forward * (side * horizontal);
            ref var leg = ref legs[i];
            leg.stepping = false;
            leg.anchored = true;
            leg.normal = up;
            if (i == 1)
            {
                target += up * (.05f + .07f * Mathf.Abs(Mathf.Sin(Time.time * 23f)));
                leg.planted = false;
            }
            else leg.planted = true;
            leg.foot = Vector2.Lerp(leg.foot, target, k);
        }
        steppingCount = 0;
        idealsValid = false;
    }

    private void FinishLegs(float dt)
    {
        CountPlanted();
        bool slumpedOnSurface = Staggered && gapDownOk && gapDown <= layout.ride + 1.2f;
        if (plantedCount > 0 || slumpedOnSurface)
        {
            airTime = 0f;
            airborne = false;
        }
        else
        {
            airTime += dt;
            airborne = airTime > layout.airborneTuckDelay;
        }
    }

    private void CountPlanted()
    {
        plantedCount = ceilingFeet = 0;
        for (int i = 0; i < LegCount; i++)
        {
            if (!legs[i].planted) continue;
            plantedCount++;
            if (legs[i].normal.y < -.5f) ceilingFeet++;
        }
    }

    private Vector2 PresentationShift()
    {
        if (motionBody == null || !motionBody.isActiveAndEnabled) return Vector2.zero;
        return (Vector2)(motionBody.PresentationPosition - transform.position);
    }

    // 다리·팔 IK를 마디에 쓴다(루트 localPosition + 마디 localRotation만).
    private void SolveLimbs()
    {
        Vector2 shift = PresentationShift();
        Vector2 forward = Forward;
        float cosYaw = Mathf.Cos(VisibleYaw * Mathf.Deg2Rad);
        if (parts.legs != null)
        {
            for (int i = 0; i < LegCount && i < parts.legs.Length; i++)
            {
                var part = parts.legs[i];
                if (part == null || part.root == null) continue;
                ref var leg = ref legs[i];
                Vector2 n = leg.planted ? leg.normal : leg.stepping ? (leg.t > .5f ? leg.toNormal : leg.normal) : up;
                if (n.sqrMagnitude < 1e-6f) n = up;
                Vector2 foot = leg.anchored ? leg.foot - shift : leg.foot;
                Vector2 pole = n + forward * (Val(layout.legBias, i, 0f) * cosYaw);
                WriteLeg(limbs, part, LegSegs(layout, i), hipWorld[i], foot, n, pole);
            }
        }
        if (parts.arms != null && armsReady)
        {
            Vector2 elbowPole = up + forward * .35f;
            for (int a = 0; a < ArmCount && a < parts.arms.Length; a++)
            {
                var part = parts.arms[a];
                if (part == null || part.root == null) continue;
                WriteArm(limbs, part, layout.armSegs, shoulderWorld[a], wristWorld[a], elbowPole);
            }
        }
    }
}
