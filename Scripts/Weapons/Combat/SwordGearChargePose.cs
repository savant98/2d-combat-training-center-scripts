using UnityEngine;
using static UnityEngine.Mathf;

// PlayerSwordGearChargePreview의 단계별 당김. 시계는 입력 판정이 확정한 단계와 진행률을 따른다.
internal sealed class SwordGearChargeTiming
{
    private const float PullLead = .09f, BodyLead = .032f;
    internal const float GlowDuration = .235f;
    private static readonly float[] Portions = { .25f, .23f, .245f, .275f };
    private static readonly float[] Rates = { 43f, 103f, 184f, 292f };
    private readonly float[] locks = new float[4], durations = new float[4];
    private int previousStage;
    private float clock;
    private bool held;

    internal SwordGearChargeTiming(PlayerWeaponDataSO data)
    {
        durations[0] = data.gearTapGraceTime;
        for (int i = 1; i < 4; i++) durations[i] = data.GetGearChargeDuration(i + 1);
        Reset();
    }

    internal void Reset()
    {
        previousStage = 0;
        clock = 0f;
        held = false;
        locks[0] = durations[0];
        for (int i = 1; i < 4; i++) locks[i] = locks[i - 1] + durations[i];
    }

    internal void Advance(int stage, float progress, bool atCap, float dt)
    {
        // 게이지 상한에서 유지한 시간만큼 이후 단계의 체결 시점을 미룬다.
        // 이미 재생한 첫 당김·섬광을 다시 시작하거나 다음 단계를 미리 보여 주지 않는다.
        atCap |= stage >= locks.Length;
        if (held && !atCap && previousStage == stage)
        {
            float extra = Max(0f, clock - locks[stage - 1]);
            for (int i = stage; i < 4; i++) locks[i] += extra;
        }
        float start = locks[stage - 1];
        clock = atCap ? (previousStage == 0 ? start : Max(start, clock + dt))
            : locks[stage] - durations[stage] * (1f - progress);
        previousStage = stage;
        held = atCap;
    }

    internal SwordGearChargePose Frame(float release) => Sample(clock, previousStage, held, release);

    // 발도 시에는 다음 단계의 당김을 예약하지 않고, 현재 단계의 회전만 이어 간다.
    internal SwordGearChargePose Link(float elapsed, in Matrix4x4 space, SwordGearChargeRig rig)
    {
        int stage = previousStage;
        float age = Max(0f, elapsed);
        float duration = SwordGearChargePose.BlendTime(stage);
        float blend = Smooth(age, 0f, duration);
        float step = Min(.11f, age) * .58f;
        // 다음 단계를 예비 동작으로 이미 당긴 채 키를 놓으면 그 자세를 연결의 출발점으로 고정한다.
        bool anticipating = !held && stage < locks.Length && clock >= locks[stage] - PullLead - BodyLead;
        var pose = anticipating ? Frame(0f) : Sample(clock + step, stage, true, 0f);
        pose.clock = clock + elapsed;
        pose.age = pose.clock - locks[stage - 1];
        float tail = 1f - Smooth(age, 0f, GlowDuration);
        if (stage == 3) tail *= 1f - Smooth(elapsed, .184f, .235f);
        pose.wind *= tail;
        pose.flash *= tail;
        pose.power *= tail;
        pose.force *= tail;
        pose.settle *= tail;
        pose.shake *= tail;
        if (blend <= 0f) return pose;
        float terminal = Motion(clock + Min(.11f, duration) * .58f, stage).spin;
        pose.Join(rig, space, blend, terminal, elapsed);
        return pose;
    }

    internal SwordGearChargePose Finisher(float elapsed, float opacity, SwordFinisherMotion motion)
    {
        const float first = SwordFinisherSlash.First, wind = SwordFinisherSlash.Wind;
        const float strike = SwordFinisherMotion.Strike, start = SwordFinisherSlash.SwingStart;
        bool opening = elapsed < strike;
        float t = !opening ? elapsed : elapsed < first ? Lerp(wind, strike, elapsed / first) : strike + elapsed - first;
        motion.Read(t);
        float step = Min(.11f, Max(0f, t - wind)) * .58f;
        var pose = Sample(clock + step, 4, true, 0f);
        pose.finisher = true;
        pose.opacity = opacity;
        pose.clock = clock + elapsed;
        pose.age = pose.clock - locks[3];
        pose.shake = Vector2.zero;
        float tail = opening ? 1f - Smooth(elapsed, 0f, first) : 1f - Smooth(t, .57f, strike + GlowDuration);
        pose.wind *= tail;
        pose.flash *= tail;
        pose.power *= tail;
        pose.force *= tail;
        pose.settle *= tail;
        // 몸이 먼저 일어나고 손은 64ms 늦게 검을 끌어온다.
        pose.Join(null, Matrix4x4.identity, Smooth(t, wind, start), Motion(clock + .11f * .58f, 4).spin,
            t, motion, Smooth(t, wind + .064f, start));
        return pose;
    }

    private struct Action
    {
        internal float power, pull, kick, press, spin;
    }

    private Action Motion(float time, int limit)
    {
        Action a = default;
        for (int i = 0; i < limit; i++)
        {
            float dt = time - locks[i], delay = i == 0 ? 0f : PullLead;
            // 단계 경계의 부동소수점 오차로 첫 체결이 한 프레임 늦어지지 않게 한다.
            if (Abs(dt) < .000001f) dt = 0f;
            if (dt < -delay) break;
            float next = i == 3 ? .1f : durations[i + 1];
            float rise = .8f * Smooth(dt, -delay, .085f) + .2f * Smooth(dt, .08f, next * .85f);
            a.pull += Portions[i] * rise;
            a.power += .25f * rise;
            if (dt < 0f) continue;
            float ramp = i == 0 ? 1f : .35f + .65f * Smooth(time, locks[0], locks[3]);
            float pulse = (dt - .048f) / .05f;
            a.kick += Sin(dt * 33f) * Exp(-dt * 12f) * (.64f + i * .17f);
            a.press += Exp(-pulse * pulse) * (.54f + i * .18f);
            a.spin += Rates[i] * (i == limit - 1 ? dt : Min(dt, locks[i + 1] - locks[i]))
                + 34f * Ease(dt / .17f) * ramp;
        }
        return a;
    }

    private static float Smooth(float t, float from, float to) => SmoothStep(0f, 1f, (t - from) / (to - from));
    internal static float Ease(float progress)
    {
        float u = 1f - Clamp01(progress);
        return 1f - u * u * u;
    }

    // 시간 적분 대신 누적 회전각을 직접 구해 프레임 간격에 따른 오차를 없앤다.
    private static float SpinTime(float age, float ramp)
    {
        if (age <= 0f) return 0f;
        if (age >= ramp) return age - ramp * .5f;
        float u = age / ramp;
        return ramp * u * u * u * (1f - u * .5f);
    }

    internal SwordGearChargePose Sample(float at, int stage, bool cap, float release)
    {
        int limit = cap ? stage : 4;
        var a = Motion(at, limit);
        var lead = Motion(at + BodyLead, limit);
        var sword = Motion(Max(0f, at - .021f), limit);
        float now = at + release, age = at - locks[stage - 1];
        float settle = 1f - Smooth(release, .014f, .425f);
        float bodyReturn = 1f - Smooth(release, 0f, .364f);
        float power = Clamp01(a.power) * settle;
        float kick = a.kick * settle, turn = a.press * settle;
        float pull = (a.pull + .097f * kick) * settle;
        float vibration = 1.5f * power;
        float jitter = Sin(now * 96f) * .012f * vibration;
        float brace = (.26f * lead.pull + .038f * lead.kick) * bodyReturn;
        float idle = .012f * Sin(3.9f * now) * (1f - power);
        float grip = (sword.pull + .097f * sword.kick) * settle;
        float burst = Exp(-Max(0f, age - .022f) * 12f) * Ease(age / .023f) * settle;
        float force = (.21f + .79f * power) * burst;
        float rollback = Ease(release / .44f);
        float idleSpin = (1f - power) * Sin(2.2f * now) * 1.3f * (1f - rollback);
        float shake = .013f * vibration + .046f * force * 1.5f;
        float third = stage >= 3 ? now - locks[2] : 0f;
        float fourth = stage >= 4 ? now - locks[3] : 0f;
        Vector2 body = new(-brace + .024f * turn + jitter * .34f,
            SwordGearChargeCanvas.CenterY - .16f * lead.pull * bodyReturn - .026f * turn + idle);
        var pose = new SwordGearChargePose
        {
            stage = stage,
            clock = now,
            age = age + release,
            settle = settle,
            power = power,
            turn = turn,
            force = force,
            wind = 1.6f * power,
            flash = 1.6f * settle,
            shimmer = .5f + .5f * Cos(12f * now),
            body = body,
            pommel = body + new Vector2(.8f - .85f * grip + jitter,
                -.26f + .047f * pull + .027f * turn + .012f * vibration * Cos(now * 123f)),
            angle = (184f - 20f * grip - 2.3f * turn) * Deg2Rad,
            tilt = (-18f * power - 6f * turn + 2f * kick) * Deg2Rad,
            squash = (.16f * power + .025f * turn) / SwordGearChargeCanvas.CenterY,
            spin = Coast(a.spin, 30f, rollback) + idleSpin,
            core = Coast(a.spin * 1.32f, 60f, rollback) + idleSpin * 1.32f,
            flareSpin = 2f * PI * (.84f * SpinTime(third, .16f) + .42f * SpinTime(fourth, .18f)),
            open = Smooth(third, 0f, .09f),
            full = Smooth(fourth, 0f, .12f),
            shake = shake * new Vector2(Sin(now * 79f) + .26f * Sin(now * 122f), -.66f * Cos(88f * now))
        };
        pose.Orient((14f + 31f * pull + 6f * kick + power * Sin(now * 4.7f) * 2.1f) * Deg2Rad,
            (-15.2f * pull + 2.6f * kick) * Deg2Rad);
        return pose;
    }

    private static float Coast(float degrees, float unit, float t) =>
        Lerp(degrees, Ceil((degrees + 28f) / unit) * unit, t);
}

// 시안과 같은 오른쪽 기준 좌표계. 바닥이 0이며, 손잡이 끝을 축으로 검집과 손잡이를 함께 투영한다.
internal struct SwordGearChargePose
{
    internal const float Mouth = .405f, Tip = 1.375f;
    internal int stage;
    internal float clock, age, settle, power, turn, force, wind, flash, shimmer;
    internal float angle, tilt, squash, spin, core, flareSpin, open, full;
    internal Vector2 body, pommel, shake, guard;
    private float cs, sn, ca, sa, cp, sp;
    internal float blend, drawn, opacity;
    internal bool finisher;
    internal SwordGearAxes gearLayer, hubLayer, coreLayer, blade;
    private SwordGearAxes sheath;

    // 검 차징 시안 4판의 연결 시간 기본값 140. 첫 타격 시각과 기술별 이동 시간은 바꾸지 않는다.
    internal static float BlendTime(int stage)
    {
        const float remaining = 1f - 140f / 240f;
        float span = stage switch { 1 => .10f, 2 => .154f, 3 => .171f, _ => .21f };
        return (1f - remaining * remaining) * span;
    }

    internal SwordGearAxes Layer(float radius, float degrees)
    {
        Vector2 axis = SwordGearChargeCanvas.Unit(degrees * Deg2Rad);
        Vector2 scale = new(1f + .58f * squash, 1f - squash);
        var layer = new SwordGearAxes
        {
            origin = body,
            side = Vector2.Scale(axis, scale) * radius,
            along = Vector2.Scale(Vector2.Perpendicular(axis), scale) * radius
        };
        layer.Rotate(tilt);
        return layer;
    }

    private static SwordGearAxes SpinTo(SwordGearAxes from, SwordGearAxes to, float t,
        float degrees, float terminal, float symmetry)
    {
        from.Rotate(-degrees * Deg2Rad);
        var result = SwordGearAxes.Blend(from, to, t);
        result.Rotate(Lerp(degrees, Ceil(terminal / symmetry) * symmetry, t) * Deg2Rad);
        return result;
    }

    internal void Join(SwordGearChargeRig rig, Matrix4x4 space, float t, float terminal, float elapsed,
        SwordFinisherMotion motion = null, float hand = 0f)
    {
        SwordGearAxes Axis(int i) => motion == null ? rig.Read(i, space) : motion[i];
        if (motion == null) hand = t;
        gearLayer = SpinTo(Layer(SwordGearChargeCanvas.CenterY, spin), Axis(0), t, spin, terminal, 30f);
        hubLayer = SwordGearAxes.Blend(Layer(.48f, 0f), Axis(1), t);
        coreLayer = SpinTo(Layer(.28f, core), Axis(2), t, core, terminal * 1.32f, 60f);
        body = gearLayer.origin;
        var start = new SwordGearAxes
        {
            origin = pommel,
            side = (Point(.05f, 0f) - pommel) * 20f,
            along = (Point(0f, .05f) - pommel) * 20f,
            depth = (Point(0f, 0f, .05f) - pommel) * 20f
        };
        sheath = SwordGearAxes.Blend(start, Axis(3), hand);
        blade = SwordGearAxes.Blend(start, Axis(4), hand);
        drawn = stage switch
        {
            1 => SmoothStep(0f, 1f, InverseLerp(.006f, .08f, elapsed)),
            2 => 0f, // 도약 후 실제 회전 클립이 발도한다.
            3 => SmoothStep(0f, 1f, InverseLerp(.009f, .092f, elapsed)),
            _ => SmoothStep(0f, 1f, InverseLerp(.608f, .741f, elapsed))
        };
        var handle = finisher ? Vector2.Lerp(sheath.Point(0f, .345f), blade.Point(0f, .345f), drawn)
            : SwordGearAxes.Blend(sheath, blade, drawn).Point(0f, .345f);
        guard = Vector2.Lerp(guard, handle, hand);
        blend = hand;
        var axis = Point(0f, 1f) - Point(0f, 0f);
        angle = Atan2(axis.y, axis.x);
    }

    internal void Orient(float roll, float pitch)
    {
        cs = Cos(angle); sn = Sin(angle);
        ca = Cos(roll); sa = Sin(roll);
        cp = Cos(pitch); sp = Sin(pitch);
        guard = Point(0f, .345f);
    }

    internal Vector2 Point(float side, float along, float depth = 0f)
    {
        float sx = side * ca + depth * sa, sz = depth * ca - side * sa;
        float d = along * cp - sz * sp, z = (along * sp + sz * cp) * 1.60f;
        var charge = pommel + (1.60f * 14f / (14f + z * .55f)) * new Vector2(sn * sx + cs * d, -cs * sx + sn * d);
        return blend > 0f ? Vector2.Lerp(charge, sheath.Point(side, along, depth), blend) : charge;
    }
}
