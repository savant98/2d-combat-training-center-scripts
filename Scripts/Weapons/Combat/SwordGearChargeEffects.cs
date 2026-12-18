using UnityEngine;
using static UnityEngine.Mathf;
using static SwordGearChargeCanvas;
using static SwordGearChargePose;

// 단계별 색·궤적·속도는 PlayerSwordGearChargePreview의 월드 단위로 유지한다.
internal sealed class SwordGearChargeEffects
{
    private const float Tau = 2f * PI;
    private static readonly int[][] Palette =
    {
        new[] { 0x1488db, 0x56e8ff, 0xc46bff },
        new[] { 0x26c6ff, 0x9c4dff, 0xff4fd2 },
        new[] { 0x7d34ff, 0xff24a8, 0xff8be6 },
        new[] { 0xc61898, 0xff3cc8, 0x5ef2ff }
    };
    private static readonly float[] Noise = MakeNoise();
    private readonly SwordGearChargeCanvas canvas;
    private readonly SwordGearChargeModel sheath, hilt, blade;
    private SwordGearChargePose pose;
    private int[] colors;
    private float time;

    internal SwordGearChargeEffects(SwordGearChargeCanvas target, Mesh sheathMesh, Mesh hiltMesh, Mesh bladeMesh)
    {
        canvas = target;
        sheath = new SwordGearChargeModel(sheathMesh);
        hilt = new SwordGearChargeModel(hiltMesh);
        blade = new SwordGearChargeModel(bladeMesh);
    }

    // 시안의 입자 배치를 그대로 재현하며 게임의 난수 발생기는 건드리지 않는다.
    private static float[] MakeNoise()
    {
        var values = new float[72 * 47 + 2];
        for (int i = 0; i < values.Length; i++)
        {
            double n = 43758.5453 * System.Math.Sin(i * 16.781 + 37.41);
            values[i] = (float)(n - System.Math.Floor(n));
        }
        return values;
    }

    private static float Fract(float f) => f - Floor(f);
    private static Vector2 Rotate(Vector2 v, float angle) =>
        new(v.x * Cos(angle) - v.y * Sin(angle), v.x * Sin(angle) + v.y * Cos(angle));

    internal void Draw(in SwordGearChargePose frame, bool grounded)
    {
        pose = frame;
        colors = Palette[pose.stage - 1];
        time = pose.clock;
        bool drawActor = pose.finisher || pose.blend < 1f;
        float alpha = pose.finisher ? pose.opacity : 1f;
        if (grounded && drawActor && pose.blend < 1f) Ground();
        if (pose.wind >= .001f) Influx();
        if (drawActor)
        {
            sheath.Project(pose);
            if (pose.drawn < 1f) hilt.Project(pose);
            if (!pose.finisher) for (int echo = 1; echo < pose.stage; echo++) Weapon(echo);
            Body();
        }
        Spiral(false);
        if (drawActor) Weapon(0);
        Spiral(true);
        if (drawActor && pose.drawn > .001f)
        {
            blade.Project(pose, blade: true);
            blade.Draw(canvas, pose, colors[2], 0, pose.drawn * alpha);
            var tip = pose.blade.Point(-.085f, 1.33f);
            canvas.Line(pose.blade.Point(0f, .41f), tip, .012f, 0xfff4ff, pose.drawn * alpha * .76f);
            canvas.Glow(tip, .26f, .18f, 0xff6dc0, pose.drawn * alpha * .77f);
        }
        Glint();
    }

    // 암전 직후에는 손잡이의 회전광을 줄이고, 복귀 발도에는 실제 검끝의 궤적과 15도 빛을 잇는다.
    internal void Transfer(SwordFinisherMotion motion, float t, in SwordGearChargePose frame)
    {
        const float strike = SwordFinisherMotion.Strike;
        const float angle = 15f * Deg2Rad;
        Vector2 guard = frame.guard;
        if (t < strike)
        {
            float strength = 1f - SwordFinisherMotion.Ramp(t, 0f, SwordFinisherSlash.First);
            if (strength <= 0f) return;
            float gather = SwordFinisherMotion.Ramp(t / SwordFinisherSlash.First, 0f, .68f);
            float radius = (1f - gather) * 1.4f + .045f;
            for (int i = 0; i < 4; i++)
            {
                int tint = i % 2 == 0 ? 0xff70bc : 0x68dfff;
                Vector2 last = default;
                for (int j = 0; j <= 28; j++)
                {
                    float q = j / 28f;
                    float theta = frame.flareSpin + .3f + t * 2.7f + 1.7f * gather + i * PI / 2f - 1.6f * (1f - q);
                    float r = radius * (1.08f - .38f * q) + .15f * (1f - q);
                    var p = guard + Rotate(new Vector2(Cos(theta) * r, Sin(theta) * r * .57f), angle);
                    if (j > 0) canvas.Line(last, p, .018f + .018f * gather, tint, strength * .55f);
                    last = p;
                }
                canvas.Glow(last, .12f, .08f, tint, strength * .65f);
            }
            return;
        }
        float since = t - strike;
        float flash = Exp(-Pow(since / .061f, 2f));
        float glow = 1f - SwordFinisherMotion.Ramp(t, strike, strike + SwordGearChargeTiming.GlowDuration);
        Vector2 tip = motion.Tip(t);
        Vector2 prev = tip;
        for (int i = 1; i <= 16 && since >= .0085f * i; i++)
        {
            Vector2 p = motion.Tip(t - .0085f * i);
            float tail = glow * (1f - i / 17f);
            canvas.Line(prev, p, .16f, 0xf7369a, tail);
            canvas.Line(prev, p, .05f, 0xd6f7ff, tail);
            prev = p;
        }
        canvas.Line(guard, tip, .055f, 0xff78c9, glow);
        canvas.Line(guard, tip, .02f, 0xfffcff, glow);
        canvas.Glow(tip, 1.99f + flash * 1.35f, .094f, 0xff409f, glow, angle);
        canvas.Glow(tip, .21f, .21f, 0x80ebff, glow);
        canvas.Glow(tip, .083f, .083f, 0xffffff, glow);
        for (int i = 0; i < 24; i++)
        {
            float u = Clamp01((t - .78f) / .27f);
            var ray = Unit(Tau * Noise[32 + i]);
            Vector2 p = tip + ray * ((.28f + 1.47f * Noise[i + 76]) * SwordGearChargeTiming.Ease(u));
            canvas.Line(p, p + ray * (.11f * (1f - u)), .018f, 0xfff2d9, glow);
        }
    }

    private void Weapon(int echo)
    {
        float alpha = pose.finisher ? pose.opacity : 1f;
        sheath.Draw(canvas, pose, colors[2], echo, alpha);
        hilt.Draw(canvas, pose, colors[2], echo, (1f - pose.drawn) * alpha);
    }

    private void Body()
    {
        if (pose.finisher || pose.blend > 0f)
            canvas.Body(pose.gearLayer, pose.hubLayer, pose.coreLayer, pose.finisher ? pose.opacity : 1f);
        else
            canvas.Body(pose.Layer(CenterY, pose.spin), pose.Layer(.48f, 0f), pose.Layer(.28f, pose.core));
    }

    private void Spiral(bool front)
    {
        if (pose.wind <= .004f) return;
        var normal = Vector2.Perpendicular(Unit(pose.angle));
        for (int j = 0; j <= pose.stage; j++)
        {
            float phase = time * (2.14f + .14f * j) + j * 2.04f;
            float weight = j == 0 ? .027f : .014f;
            Vector2 previous = default;
            for (int i = 0; i <= 35; i++)
            {
                float f = i / 35f, theta = phase - f * Tau * (1.08f + .12f * j);
                var axis = pose.Point(-.08f * f * f, Lerp(Mouth, Tip + .038f, f));
                var p = axis + normal * ((.095f + .28f * f + .08f * pose.power) * Sin(theta));
                if (i > 0 && front == (Cos(theta) < 0f))
                {
                    float amp = pose.wind * (Sin(PI * f) * (.55f + .35f * Cos(theta - .9f)) + .025f);
                    canvas.Line(previous, p, weight * 2.1f, colors[j % 3], amp * .32f);
                    canvas.Line(previous, p, weight, colors[j % 3], amp);
                }
                previous = p;
            }
        }
    }

    private void Ground()
    {
        float wind = pose.wind, x = pose.body.x;
        canvas.Shadow(new Vector2(x, -.023f));
        if (wind <= 0f) return;
        canvas.Glow(new Vector2(x, -.048f), 1.32f + .7f * pose.power, .19f, colors[0], .5f * wind);
        canvas.Glow(new Vector2(x - .12f, .022f), .71f, .045f, colors[2], .27f * wind);
        for (int i = 0; i < 24; i++)
        {
            float f = Fract(time * (.76f + .55f * Noise[i + 3]) + Noise[i * 6]);
            float side = i % 2 == 1 ? 1f : -1f;
            var p = new Vector2(x + side * (.31f + (1f - f) * (1.2f + Noise[i + 2] * 2.15f)), Noise[i * 9] * .14f - .065f);
            float amp = wind * Sin(f * PI) * (.16f + .48f * Noise[i * 7]);
            canvas.Line(p, p + new Vector2(.52f * side * (1f - f), -.012f), .008f + .01f * Noise[i], colors[i % 3], amp);
            if (i % 3 == 0) canvas.Glow(p, .12f, .035f, colors[2], amp);
        }
        for (int i = 1; i <= 17; i++)
        {
            float f = Fract(time * .62f + Noise[37 * i]);
            Vector2 p = new(x + (Noise[i] - .5f) * 2f * (1.8f - f * .37f), .02f + f * f * (.34f + Noise[i + 7] * .93f));
            Vector2 u = Unit(i + time * 3f), v = Vector2.Perpendicular(u);
            var tint = Ink(colors[i % 3], Sin(f * PI) * wind * .59f);
            p -= .012f * (u + v);
            u *= .022f + .03f * Noise[i];
            v *= .021f;
            canvas.Band(p, p + u, p + u + v, p + v, tint, tint);
        }
        if (pose.force > .03f)
            canvas.Glow(new Vector2(x, .075f), 3f, .11f, colors[2], pose.force * wind * .61f);
    }

    private void Influx()
    {
        float reach = 1.36f + 1.72f * pose.power;
        canvas.Glow(pose.guard, reach * .91f, reach * .64f, colors[0], .23f * pose.wind);
        for (int j = 0; j < pose.stage; j++)
        {
            float f = Fract(pose.age * .93f + (float)j / pose.stage + .07f);
            float r = (.25f + 1.53f * Pow(1f - f, 1.45f)) * (.78f + .28f * pose.power);
            float alpha = (.23f + .32f * pose.force) * pose.wind * Sin(PI * f);
            for (int side = 0; side < 2; side++)
            {
                float start = side * PI + time * 1.55f + j * .61f;
                int tint = colors[(j + side) % 3];
                Ring(r, start, 2.38f, .008f + .012f * f, tint, alpha);
                Ring(r + .044f, start + .35f, 1.07f, .026f, tint, alpha * .45f);
            }
        }
        for (int i = 0; i < 20 + pose.stage * 13; i++)
        {
            float f = Fract(time * (.49f + .76f * Noise[234 + i]) + Noise[i + 72]);
            float axis = Tau * Noise[11 * i + 1] + f * f * .49f;
            float r = (1f - Pow(f, 1.62f)) * (.53f + .69f * Noise[8 * i]) * reach;
            var p = pose.guard + new Vector2(Cos(axis) * r, Sin(axis) * r * .7f);
            if (p.y < .064f) continue;
            float amp = Sin(f * PI) * pose.wind * (.45f + .5f * Noise[i * 33]);
            float len = .015f + f * f * (.14f + .64f * Noise[i * 47 + 1]);
            var direction = new Vector2(Cos(axis - .19f), .68f * Sin(axis - .19f));
            canvas.Line(p, p + direction * len, .008f + .013f * Noise[i + 7], colors[i % 3], amp);
            canvas.Glow(p, .068f + .12f * f, .035f, colors[i % 3], amp * .82f, axis);
            if (i % 4 == 0)
                canvas.Line(p, p + new Vector2(.04f * Cos(axis), .032f * Sin(axis)), .017f, 0xfff9fb, amp);
        }
        for (int i = 0; i < 7; i++)
        {
            float f = Fract(time * .96f + 1.37f * i), side = i % 2 == 1 ? 1f : -1f;
            float x = side * reach * (1.52f - f), y = (Noise[i] * .7f + .36f) * (1f - f) * .84f;
            var p = pose.guard + new Vector2(x, y);
            var q = pose.guard + new Vector2(.6f * x, y - .21f);
            var r = pose.guard + new Vector2(.36f * side, .37f - .51f * f);
            var end = pose.guard + new Vector2(.17f * side, 0f);
            var previous = p;
            for (int j = 1; j <= 14; j++)
            {
                float t = j / 14f, u = 1f - t;
                Vector2 next = u * u * u * p + 3f * u * u * t * q + 3f * u * t * t * r + t * t * t * end;
                canvas.Line(previous, next, .007f + .008f * pose.power, colors[(i + 1) % 3], Sin(PI * f) * pose.wind * .42f);
                previous = next;
            }
        }
    }

    private void Ring(float radius, float start, float arc, float width, int color, float alpha)
    {
        Vector2 previous = default;
        int steps = CeilToInt(arc * 12f);
        for (int i = 0; i <= steps; i++)
        {
            float theta = start + arc * i / steps;
            var p = pose.guard + Rotate(new Vector2(.67f * Cos(theta), 1.02f * Sin(theta)) * radius, pose.angle);
            if (i > 0) canvas.Line(previous, p, width, color, alpha);
            previous = p;
        }
    }

    private void Glint()
    {
        float force = pose.force, power = pose.power, angle = pose.angle;
        float hot = pose.flash * (power * (.36f + .36f * pose.shimmer) + force * .95f);
        Vector2 guard = pose.guard;
        int cold = colors[2], warm = colors[1];
        float p = Fract(time * 1.58f);
        Vector2 streak = pose.Point(-.082f * (1f - p) * (1f - p), Lerp(Tip, Mouth, p));
        canvas.Glow(streak, .43f, .096f, warm, pose.wind * Sin(p * PI) * .7f, angle);
        canvas.Glow(streak, .19f, .029f, 0xfff3ff, pose.wind * Sin(p * PI) * .79f, angle);
        canvas.Glow(guard, .52f + .82f * force, .3f + force * .6f, colors[0], hot * .73f, angle);
        canvas.Glow(guard, .28f, .22f, warm, hot * .8f);
        Vector2 u = Unit(angle), v = Vector2.Perpendicular(u);
        for (int side = -1; side <= 1; side += 2)
        {
            float gap = (.167f - .058f * pose.turn + .008f * Cos(time * 12f)) * side;
            float alpha = (power * .42f + force * .63f) * pose.flash;
            float w = .009f + .008f * force;
            var b = guard - u * .33f + v * (gap * .72f);
            var c = guard - u * .28f + v * gap;
            canvas.Line(guard - u * .58f + v * (gap * .75f), b, w, cold, alpha);
            canvas.Line(b, c, w, cold, alpha);
            canvas.Line(c, guard - u * .14f + v * gap, w, cold, alpha);
        }
        for (int i = 0; i < 4; i++)
            canvas.Glow(guard - u * (.126f + i * .108f), .034f, .11f, i % 2 == 1 ? warm : cold,
                hot * (.34f + .3f * Cos(time * 10f + i)), angle);

        float spin = pose.flareSpin, full = pose.full, open = pose.open;
        float strength = (.31f + .21f * pose.shimmer) * power + 1.16f * force + (.46f * open + .14f * full) * pose.settle;
        float light = Clamp01(pose.flash * (.36f + .36f * power + .19f * force) * open);
        float cross = angle + spin + .22f + Sin(time * 2.9f) * .047f;
        if (light > 0f)
        {
            float reach = (.84f + .24f * full + .11f * pose.shimmer + .29f * force) * pose.settle;
            FlareTrails(cross, reach, light);
            if (full > 0f)
            {
                for (int i = 0; i < 4; i++)
                {
                    float reverse = angle + PI * .25f - .62f * spin + (i + 1) * PI * .5f;
                    Vector2 axis = Unit(reverse);
                    float len = reach * (i % 2 == 1 ? .54f : .72f);
                    float intensity = light * full;
                    canvas.Glow(guard + axis * (len * .5f), len * .58f, .026f,
                        i % 2 == 1 ? warm : cold, intensity * .83f, reverse);
                    canvas.Line(guard + axis * .12f, guard + axis * len, .009f, 0xe6ffff, intensity * .8f);
                    canvas.Glow(guard + axis * len, .095f, .045f, cold, intensity * .95f, reverse);
                }
            }
        }
        canvas.Glow(guard, .5f + strength * .94f, .044f + .024f * force, cold, hot * .92f, angle + spin);
        canvas.Glow(guard, .23f, .155f, 0xfff2fc, hot * .92f, angle + spin);
        float width = .04f + (.029f * open + .013f * full) * pose.settle;
        for (int i = 0; i < 4; i++)
        {
            float radius = (i % 2 == 1 ? .47f : 1.16f) * strength;
            float axis = cross + (i + 2) * PI * .5f;
            Vector2 dir = Unit(axis);
            if (light > 0f)
                canvas.Glow(guard + dir * (radius * .37f), radius * .7f, .052f, i % 2 == 1 ? warm : cold, .68f * light, axis);
            Spike(dir, radius, width, Ink(i % 2 == 1 ? 0xfff0fc : 0xebffff, hot * 1.31f + .48f * light));
        }
        if (force <= .016f) return;
        float speed = .14f + 1.07f * SwordGearChargeTiming.Ease(pose.age / .24f);
        for (int i = 0; i < 18; i++)
        {
            Vector2 dir = Unit(Noise[181 + i] * Tau);
            var start = guard + dir * (speed * (.4f + Noise[i + 52]));
            if (start.y >= .025f) canvas.Line(start, start + .12f * dir, .014f, colors[i % 3], force * pose.flash * .83f);
        }
    }

    private void Spike(Vector2 axis, float radius, float width, Color32 color)
    {
        Vector2 side = Vector2.Perpendicular(axis);
        Vector2 previous = pose.guard;
        float lastWidth = width;
        for (int j = 1; j <= 10; j++)
        {
            float t = j * .1f, u = 1f - t;
            var center = pose.guard + axis * (.048f * u * t + radius * t * t);
            float halfWidth = width * u * u + .024f * u * t;
            canvas.RaySegment(previous, center, side, lastWidth, halfWidth, color);
            previous = center;
            lastWidth = halfWidth;
        }
    }

    private void FlareTrails(float axis, float reach, float light)
    {
        float sweep = 1.18f + .49f * pose.full;
        for (int side = 0; side < 2; side++)
        {
            float angle = axis + (side + 1) * PI;
            int tint = side == 0 ? colors[2] : colors[1];
            float r = reach * (.83f + .04f * Cos(time * 6f + side * PI));
            var head = pose.guard + Unit(angle) * r;
            for (int band = 0; band < 2; band++)
            {
                float outer = band == 0 ? r : r + .0685f;
                float inner = band == 0 ? r * (.966f - .009f * pose.full) : outer - .011f;
                Vector2 prev = default;
                Color32 color = default;
                for (int i = 0; i <= 28; i++)
                {
                    float theta = band == 0 ? sweep * i / 28f : Lerp(.14f, sweep * .8f, i / 28f);
                    Vector2 dir = Unit(angle - theta);
                    float f = .5f + (Cos(sweep - theta) - Cos(theta)) / (2f * (1f - Cos(sweep)));
                    var next = TrailColor(f, tint, light * .82f);
                    if (i > 0)
                        canvas.Band(pose.guard + prev * outer, pose.guard + prev * inner,
                            pose.guard + dir * inner, pose.guard + dir * outer, color, next);
                    prev = dir;
                    color = next;
                }
            }
            canvas.Glow(head, .105f, .18f, tint, light * .82f * .88f, angle);
            canvas.Glow(head, .05f, .062f, 0xfffaff, light * .82f * .95f, angle);
            for (int i = 1; i <= 6; i++)
            {
                float f = i / 7f, d = r + (.05f + .098f * pose.full) * Sin(i * 3.91f + side);
                var center = pose.guard + Unit(angle - sweep * f) * d;
                Vector2 x = Unit(angle) * (.035f * (1f - f * .74f)), y = Vector2.Perpendicular(x);
                canvas.Line(center - y, center + y, .011f, tint, (1f - f) * light * .82f);
                canvas.Line(center - x, center + x, .009f, 0xfffaff, (1f - f) * light * .82f);
            }
        }
    }

    private Color32 TrailColor(float f, int tint, float alpha)
    {
        if (f < .22f) return Color32.Lerp(Ink(0xfff6ff, alpha), Ink(tint, alpha), f / .22f);
        if (f < .73f) return Color32.Lerp(Ink(tint, alpha), Ink(colors[0], alpha * .6f), (f - .22f) / .51f);
        return Ink(colors[0], alpha * .6f * (1f - f) / .27f);
    }
}
