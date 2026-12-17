using UnityEngine;
using static SwordPursuit;

// 시안의 몸체와 손잡이, 칼끝을 같은 시간에서 구한다. 판정에는 화면용 원근 보정을 쓰지 않는다.
internal readonly struct SwordPursuitPose
{
    internal readonly Vector2 Body;
    internal readonly Vector3 Grip, Tip, Blade;
    internal readonly Quaternion Rotation;
    internal readonly float Tilt, Gear, Lean, Scale, Flash;
    internal readonly int Facing;
    internal readonly bool Returning;

    private SwordPursuitPose(Vector2 body, int facing, bool returning, float tilt, float gear, float lean,
        float angle, float yaw, float bank, float depth, float reach, float flash)
    {
        Body = body;
        Facing = facing;
        Returning = returning;
        Tilt = tilt;
        Gear = gear;
        Lean = lean;
        Flash = flash;
        Scale = 1.41f * reach;
        var turn = Quaternion.AngleAxis(facing > 0 ? 0f : 180f, Vector3.up)
                 * Quaternion.AngleAxis(bank, Vector3.right)
                 * Quaternion.AngleAxis(yaw, Vector3.up)
                 * Quaternion.AngleAxis(angle - 90f, Vector3.forward)
                 * Quaternion.AngleAxis(depth, Vector3.right);
        Grip = (Vector3)body + Vector3.up * .05f + turn * (Vector3.up * (returning ? .56f : .34f));
        Blade = Grip - turn * (Vector3.up * (.2f * Scale));
        Rotation = turn * Quaternion.AngleAxis(16f + tilt * .11f, Vector3.up);
        Tip = Blade + Rotation * (Vector3.up * (1.326f * Scale));
    }

    private static float Ramp(float t, float a, float b) => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(a, b, t));
    internal static float Pulse(float t, float a, float b, float c) => Ramp(t, a, b) * (1f - Ramp(t, b, c));

    internal static SwordPursuitPose Entry(Vector2 origin, Vector2 target, int facing, float time)
    {
        float pull = Ramp(time, 0f, Approach);
        float travel = Ramp(time, Approach, StormStart);
        float bob = Mathf.Sin(time * 2.8f);
        origin.y += .046f * bob;
        var body = Vector2.Lerp(origin - new Vector2(.32f * facing, .15f) * pull,
            target - Vector2.right * (.19f * facing), travel);
        body.y += .12f * Mathf.Sin(travel * Mathf.PI);
        return new SwordPursuitPose(body, facing, false, 10f * pull - 36f * travel, time * 13f - 48f * pull - 185f * travel,
            .47f * Pulse(time, .08f, .17f, .242f), Mathf.Lerp(25f + 2.6f * bob + 126f * pull, 164f, travel),
            0f, 0f, 8f + 20f * travel, 1f, .9f * Pulse(time, .015f, .089f, .24f) + .22f * Ramp(time, .2f, StormStart));
    }

    internal static SwordPursuitPose Draw(Vector2 center, Vector2 contact, int facing, float t)
    {
        const float start = StormEnd + .082f, forward = StormEnd + .094f;
        const float end = start + (Impact - start) / .6f;
        float gather = Ramp(t, StormEnd, start), swing = Ramp(t, start, end);
        float advance = Mathf.InverseLerp(forward, Impact, t);
        var body = center + Vector2.right * (facing * (3.14f - .31f * (1f - Ramp(t, StormEnd, forward))));
        body = Vector2.Lerp(body, contact, advance * advance);
        body.y += .18f * (1f - gather) - .05f;
        return new SwordPursuitPose(body, facing, true, 146f - 38f * gather + 105f * swing,
            (StormStart + t) * 13f + 916f + 114f * gather + 277f * swing, .31f * Ramp(t, forward, Impact + .036f),
            19f * (1f - gather), 29f * (1f - gather) + 180f * swing / Mathf.SmoothStep(0f, 1f, .6f), 12.5f, 0f,
            1f + .33f * Ramp(t, StormEnd, Impact), .25f * (1f - gather) + Pulse(t, StormEnd, forward, Impact + .157f));
    }

    internal static float Progress(float t, float span)
    {
        float u = Mathf.Clamp01(t / span);
        float brake = Mathf.Max(0f, u - .54f);
        return Mathf.Clamp01((u - brake * brake / .92f) / .77f);
    }

    internal static SwordPursuitPose Return(Vector2 at, int facing, float t, float span)
    {
        float start = span - ReturnSwing(span);
        float back = 1f - Mathf.Pow(1f - Mathf.Clamp01(t / start), 2f);
        float slice = Ramp(t, start, span);
        float release = Ramp(t, span + .074f, span + FollowTime);
        const float end = .092f / .6f - .092f;
        float swing = Ramp(t, -.092f, end), coast = Ramp(t, end, end + .092f);
        float recovery = Ramp(t, span + .014f, .59f);
        float tilt = 108f + 105f * swing + 19f * coast - 52f * recovery + 25f * back - 68f * slice + 43f * release;
        float gear = (StormStart + Impact + t) * 13f + 1030f + 277f * swing + 74f * coast + 29f * recovery + 268f * slice;
        float lean = .31f * Pulse(t, -.08f, .036f, span + .026f) + .14f * Pulse(t, 0f, start, span + FollowTime);
        float flash = Mathf.Max(1f - Ramp(t, -.08f, .157f), .66f * Pulse(t, start, span, span + FollowTime));
        return new SwordPursuitPose(at - Vector2.up * .05f, facing, true, tilt, gear, lean,
            25f * release, 180f + 126f * (back - slice), Mathf.Lerp(12.5f, -21f, back) * (1f - release), 0f,
            1.33f - .17f * back + .51f * slice - .67f * release, flash);
    }
}
