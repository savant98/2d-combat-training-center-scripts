using UnityEngine;
using static UnityEngine.Mathf;
using static SwordGearChargeCanvas;

// 사격실 v5의 총열·고정쇠·광학부. 몸 중심의 원형 표시는 고정하고 총에 붙는 부분만 조준축과 반동을 따른다.
// 도형은 기존 무기용 HDR 메시를 재사용한다. 두 레이어와 고정쇠 조각은 풀 개체마다 한 번만 만든다.
internal sealed class MachineGunAssembly
{
    internal const float Latch = .42f;
    private const float Ready = .79f;
    private const int Aqua = 0x55faff, Ice = 0xdeffff, Amber = 0xffc463;
    private readonly SwordGearChargeCanvas back, front;
    private readonly SpriteRenderer[] clamps = new SpriteRenderer[4];
    private readonly Sprite upper, lower;
    private Vector2 origin, axis, up;
    private float angle, opacity;
    internal int RisingCount { get; private set; }

    internal MachineGunAssembly(Transform root, Transform mount, Shader shader)
    {
        back = Layer("MachineGunAura", -1);
        front = Layer("MachineGunVisor", 6);
        SwordGearChargeCanvas Layer(string name, int order)
        {
            var layer = new SwordGearChargeCanvas(root, shader);
            var node = root.GetChild(root.childCount - 1);
            node.name = name;
            var renderer = node.GetComponent<MeshRenderer>();
            renderer.sortingLayerName = "Player";
            renderer.sortingOrder = order;
            return layer;
        }

        clamps[0] = mount.Find("ClampRear").GetComponent<SpriteRenderer>();
        clamps[2] = mount.Find("ClampFront").GetComponent<SpriteRenderer>();
        var whole = clamps[0].sprite;
        var rect = whole.rect;
        rect.height *= .5f;
        lower = Half(rect);
        rect.y += rect.height;
        upper = Half(rect);
        Sprite Half(Rect area) => Sprite.Create(whole.texture, area, Vector2.one * .5f,
            whole.pixelsPerUnit, 0, SpriteMeshType.FullRect);
        for (int i = 0; i < clamps.Length; i += 2)
        {
            var piece = clamps[i + 1] = Object.Instantiate(clamps[i], mount);
            piece.name = clamps[i].name + "Lower";
            piece.sprite = lower;
            clamps[i].sprite = upper;
        }
    }

    internal void Hide()
    {
        back.Hide();
        front.Hide();
        RisingCount = 0;
    }

    internal void Dispose()
    {
        back.Dispose();
        front.Dispose();
        Object.Destroy(upper);
        Object.Destroy(lower);
    }

    private static float S(float a, float b, float t) => SmoothStep(0f, 1f, InverseLerp(a, b, t));
    private static float Out(float t) => 1f - (1f - t) * (1f - t) * (1f - t);
    private Vector2 At(float x, float y) => origin + axis * x + up * y;

    // 전투의 탄 퍼짐이나 다른 파티클의 난수열에 영향을 주지 않는다.
    private static float Sample(int i)
    {
        uint n = unchecked((uint)i * 747796405u + 2891336453u);
        n = unchecked(((n >> ((int)(n >> 28) + 4)) ^ n) * 277803737u);
        return ((n >> 22) ^ n) * (1f / 4294967296f);
    }

    private static void Arc(SwordGearChargeCanvas canvas, Vector2 p, float r, float width, int rgb,
        float alpha, float start = 0f, float span = 2f * PI)
    {
        if (alpha < .004f) return;
        int steps = Clamp(CeilToInt(span * Sqrt(r) * 11f), 5, 192);
        Vector2 a = p + Unit(start) * r;
        for (int i = 1; i <= steps; i++)
        {
            Vector2 b = p + Unit(start + i * span / steps) * r;
            canvas.Line(a, b, width, rgb, alpha, false);
            a = b;
        }
    }

    private void Rail(Vector2 center, Vector2 dir, float length, float width, int rgb, float alpha)
    {
        Vector2 end = dir * length, n = Vector2.Perpendicular(dir) * (.5f * width);
        var core = Ink(rgb, alpha);
        var edge = Ink(rgb, 0);
        front.Band(center - end - n, center - end + n, center + n, center - n, edge, core);
        front.Band(center - n, center + n, center + end + n, center + end - n, core, edge);
    }

    internal void Aura(float t, float heat, float visibility)
    {
        RisingCount = 0;
        if (visibility <= .001f) { back.Hide(); return; }
        float load = S(0f, .34f, t), charge = load * (1f - S(Latch, .58f, t)) * visibility;
        back.Glow(Vector2.zero, 2.24f, 2.24f, 0x08caca, (.1f + .1f * load + .16f * heat) * visibility);
        if (charge > 0f)
        {
            for (int i = 0; i < 3; i++)
                Arc(back, Vector2.zero, 1.41f - .46f * load, .026f, 0x8ffcff, charge,
                    -(i * 2f * PI / 3f + load * 1.68f + .82f), .82f);
            for (int i = 0; i < 24; i++)
            {
                float p = Repeat(1.28f * load + Sample(3 * i), 1f);
                Vector2 d = Unit(Sample(3 * i + 1) * 2f * PI);
                Vector2 a = d * (.55f + (1f - p) * (1.45f + Sample(3 * i + 2) * .76f));
                back.Line(a, a + d * .26f, .018f, 0x67fcff, .75f * charge * Sin(p * PI));
            }
        }
        if (t >= Latch)
        {
            float pulse = Repeat((t - Ready) / .38f, 1f);
            Arc(back, Vector2.zero, .8f + pulse * .74f, .04f * (1f - pulse) + .008f, 0x26ecd5,
                .52f * (1f - pulse) * heat * visibility);
            float intensity = (.22f + .43f * heat) * S(Latch, .56f, t) * visibility;
            for (int i = 0; i < 24; i++)
            {
                float c = Sample(110 + i), p = Repeat((t - Latch) * (1.1f + Sample(140 + i)) + c, 1f);
                float f = Sin(p * PI);
                Vector2 a = new((Sample(170 + i) - .5f) * 2f, -.91f + p * 1.7f);
                back.Line(a, a + Vector2.up * ((.07f + .24f * c) * f), .014f + c * .014f, Aqua, f * intensity);
                if (f * intensity > .004f) RisingCount++;
            }
        }
        back.Present(1, Vector2.up * CenterY, 1f);
    }

    internal void Draw(float t, Vector2 gun, Vector2 forward, float size, float range, SpriteRenderer[] barrels,
        float spin, float offset, float radius, int frontOrder, int backOrder)
    {
        if (size < .001f) { front.Hide(); return; }
        origin = gun;
        axis = forward * size;
        up = Vector2.Perpendicular(axis) * (forward.x < 0f ? -1f : 1f);
        angle = Atan2(forward.y, forward.x);
        opacity = size;
        float slide = S(.09f, .31f, t) * (1f - S(.36f, Latch, t));
        if (slide > 0f)
        {
            for (int side = -1; side <= 1; side += 2)
            {
                front.Line(At(.43f, .157f * side), At(1.86f, .157f * side), .009f, Aqua, slide * .68f);
                for (int j = 0; j < 4; j++)
                    front.Line(At(.67f + j * .24f, .176f * side), At(.74f + j * .24f, .176f * side), .016f, Ice, slide * .7f);
            }
        }
        for (int i = 0; i < barrels.Length; i++)
        {
            var barrel = barrels[i];
            float a = (spin + (float)i / barrels.Length) * 2f * PI, depth = Cos(a);
            float fade = S(.075f + i * .019f, .168f + i * .019f, t);
            float fold = 1f - S(.105f + i * .021f, .307f + i * .02f, t);
            float side = i % 2 == 0 ? 1f : -1f;
            float x = .95f + .46f * (1f - S(.22f, Latch, t)) + .42f * fold;
            float y = -radius * Sin(a) + side * (i < 2 ? .59f : 1.06f) * fold;
            float tilt = -side * .28f * fold;
            // 총열 스프라이트의 피벗은 중심에서 0.5칸 뒤에 있다.
            Vector2 dir = Unit(tilt);
            barrel.transform.localPosition = new Vector2(x - offset, y) - dir * barrel.sprite.bounds.center.x;
            barrel.transform.localRotation = Quaternion.Euler(0f, 0f, tilt * Rad2Deg);
            barrel.transform.localScale = new Vector3(1f, .95f + .13f * depth, 1f);
            barrel.color = new Color(1f, 1f, 1f, fade * (.83f + .17f * depth));
            barrel.enabled = fade > 0f;
            barrel.sortingOrder = depth >= 0f ? frontOrder : backOrder;
            if (fold * fade > 0f)
            {
                Vector2 d = axis * dir.x + up * dir.y;
                Rail(At(x, y) + d * .39f, d, .97f, .044f, Aqua, fade * fold * .74f);
                front.Glow(At(x, y) + d * .12f, .87f, .19f, 0x11c8ff, fade * fold * .48f, Atan2(d.y, d.x));
            }
        }
        ClampPair(0, .51f, .215f, .378f, .25f, t, offset);
        ClampPair(2, 1.27f, .254f, Latch, .67f, t, offset);
        Optic(t);
        if (t >= Latch && t < Latch + .38f) Flash(t - Latch);
        if (t >= .24f && t <= Ready + .11f) Visor(t, range);
        front.Present(1, Vector2.up * CenterY, 1f);
    }

    private void ClampPair(int first, float x, float start, float end, float travel, float t, float offset)
    {
        float open = 1f - S(start, end, t), fade = S(start - .04f, start + .043f, t);
        x += travel * open;
        for (int i = 0; i < 2; i++)
        {
            float side = i == 0 ? 1f : -1f;
            var piece = clamps[first + i];
            piece.transform.localPosition = new Vector3(x - offset, side * (.11f + open * .61f), 0f);
            piece.color = new Color(1f, 1f, 1f, fade);
            piece.enabled = fade > 0f;
            if (open > 0f) front.Line(At(x - .06f, side * open * .61f), At(x + .06f, side * open * .61f), .019f, Ice, fade);
        }
        if (t >= end) front.Glow(At(x, 0), .14f, .53f, Amber, 1f - S(end, end + .12f, t), angle);
    }

    private static readonly Vector2[] Stand = { new(-.24f, -.113f), new(-.185f, -.002f), new(.175f, -.002f), new(.246f, -.113f) };
    private static readonly Vector2[] Housing =
    {
        new(-.36f, .19f), new(-.28f, .25f), new(.18f, .25f), new(.23f, .305f), new(.34f, .305f),
        new(.39f, .25f), new(.39f, .03f), new(.31f, -.02f), new(-.29f, -.02f), new(-.36f, .04f)
    };
    private static readonly Vector2[] Plate = { new(-.28f, .21f), new(.16f, .21f), new(.16f, .08f), new(-.31f, .08f), new(-.31f, .18f) };

    private void Optic(float t)
    {
        if (t < .205f) return;
        float alpha = S(.205f, .30f, t) * opacity, seat = S(.295f, .507f, t);
        float power = S(.482f, .565f, t), pulse = power * (1f - S(.57f, Ready, t));
        Vector2 center = At(.724f, .32f);
        Vector2 P(float x, float y) => center + axis * x + up * y;
        void Box(float x, float y, float w, float h, int rgb)
        {
            var color = Ink(rgb, alpha);
            Vector2 a = P(x, y), b = P(x + w, y), c = P(x + w, y - h), d = P(x, y - h);
            front.Triangle(a, b, c, color, false);
            front.Triangle(a, c, d, color, false);
        }
        void Shell(Vector2[] points, int fill, int edge, float width, float scale = 1f)
        {
            Vector2 pivot = P(0f, points[0].y * .5f * scale);
            Vector2 previous = P(points[^1].x, points[^1].y * scale);
            foreach (Vector2 point in points)
            {
                Vector2 next = P(point.x, point.y * scale);
                front.Triangle(pivot, previous, next, Ink(fill, alpha), false);
                if (width > 0f) front.Line(previous, next, width, edge, alpha, false);
                previous = next;
            }
        }
        Shell(Stand, 0x122037, 0x62dafa, .018f, S(.228f, .405f, t));
        center += axis * (-.15f * (1f - seat)) + up * (1.18f * (1f - seat) - .037f * Sin(PI * S(.507f, .57f, t)));
        if (seat < 1f)
        {
            for (int s = -1; s <= 1; s += 2)
                front.Line(P(.18f * s, -.018f), P(.18f * s, -1.18f * (1f - seat)), .008f, Aqua, .32f * alpha);
            front.Glow(P(0f, .12f), .46f, .32f, 0x2cecff, .36f * alpha);
        }
        Shell(Housing, 0x080e1e, 0x060b17, .049f);
        Shell(Housing, 0x19394e, 0x77e8fb, .02f);
        Shell(Plate, 0x315971, 0, 0f);
        Box(-.196f, .19f, .308f, .12f, 0x071726);
        for (int i = 0; i < 3; i++) Box(-.16f + .084f * i, .163f, .055f, .06f, t > .40f + .046f * i ? Aqua : 0x2e6e7d);
        Box(.203f, .24f, .155f, .193f, 0x090e21);
        Box(.234f, .221f, .101f, .156f, power > .12f ? 0xfc4339 : 0x842c40);
        if (power <= 0f) return;
        front.Line(P(.275f, .2f), P(.275f, .094f), .033f, 0xfff2cf, power * opacity);
        Vector2 lens = P(.29f, .135f);
        front.Glow(lens, .26f, .23f, 0xff2420, .78f * power * opacity, angle);
        if (pulse <= 0f) return;
        front.Glow(lens, .69f, .23f, 0xff202f, .66f * pulse, angle);
        Rail(lens, axis, 1.52f, .026f, 0xff553d, pulse);
        Rail(lens, up, .42f, .016f, Ice, pulse * .9f);
    }

    private void Flash(float t)
    {
        float kick = Exp(-25f * t), fade = 1f - S(.004f, .26f, t);
        front.Glow(Vector2.zero, 2.3f, 2.3f, 0x0ee4ff, .42f * fade);
        Arc(front, Vector2.zero, .45f + 2.17f * (1f - Exp(-12f * t)), .096f * kick + .012f, 0x54f6ff, fade * .86f);
        Arc(front, Vector2.zero, .78f + 1.11f * (1f - Exp(-18f * t)), .038f, 0xfff5cf, fade * .55f);
        float sign = axis.x < 0f ? -1f : 1f;
        for (int j = 0; j < 26; j++)
        {
            float u = t / (.115f + .26f * Sample(j * 4 + 202));
            if (u >= 1f) continue;
            float x = sign * (j % 2 == 0 ? 1.27f : .51f), side = j % 4 < 2 ? -1f : 1f;
            if (j < 2)
            {
                front.Glow(new Vector2(x, 0), .65f, .67f, 0xffab3c, .83f * kick);
                front.Glow(new Vector2(x, 0), .082f, .89f, 0xfff4b8, .93f * kick);
            }
            Vector2 p = new(x, side * .124f - 2.68f * t * t);
            Vector2 d = Unit((.27f + Sample(j * 4 + 203) * 2.6f) * side) * (.34f + 1.49f * Sample(j * 4 + 204));
            d.x *= sign;
            Vector2 head = p + d * Out(u);
            int color = j % 3 == 0 ? Aqua : u < .2f ? 0xfffbd4 : u < .56f ? Amber : 0xff782f;
            front.Line(p + d * Out(Max(0f, u - .114f)), head, (.011f + .026f * Sample(j * 4 + 205)) * (1f - .65f * u), color, Pow(1f - u, .85f));
            if (j % 2 != 0) front.Glow(head, .095f, .095f, color, .52f * (1f - u));
        }
    }

    private void Visor(float t, float range)
    {
        var camera = Camera.main;
        float pixel = camera != null && camera.orthographic ? 2f * camera.orthographicSize / Max(1, camera.pixelHeight) : .014f;
        float k = S(.24f, .39f, t) * (1f - S(.743f, Ready + .11f, t)) * opacity;
        float loose = 1f - S(Latch, .702f, t), r = 1.72f + .64f * loose, turn = loose * .63f;
        for (int i = 0; i < 4; i++)
        {
            float a = i * PI * .5f - PI * .25f - turn;
            Arc(front, Vector2.zero, r, .032f + pixel, Aqua, k * .87f, a - .39f, .78f);
            Arc(front, Vector2.zero, r - .075f, pixel, Ice, k * .7f, a - .37f, .74f);
            Arc(front, Vector2.zero, r - .142f, .055f, 0xff493d, k * S(.44f, .59f, t), a - .145f, .29f);
            for (int side = -1; side <= 1; side += 2)
            {
                Vector2 d = Unit(a + .39f * side);
                front.Line(d * (r - .15f), d * (r + .04f), .028f + pixel, Ice, k, false);
            }
            for (int j = -3; j <= 3; j++)
            {
                Vector2 d = Unit(a + j * .093f);
                front.Line(d * (r + .076f), d * (r + (j == 0 ? .245f : .139f)), pixel + .012f, Aqua, k * (j == 0 ? 1f : .53f), false);
            }
            float heading = i * PI * .5f + turn * .6f;
            Vector2 v = Unit(heading), pos = v * (r + .38f * loose);
            var ink = Ink(i % 2 == 0 ? Amber : Ice, k);
            for (int s = -1; s <= 1; s += 2)
            {
                Vector2 n = Vector2.Perpendicular(v) * s;
                Vector2 tip = pos + v * .012f + n * .118f, inner = pos - v * .063f;
                front.Triangle(pos - v * .17f, tip, inner, ink, false);
                front.Triangle(inner, tip, pos + v * .012f + n * .056f, ink, false);
            }
            Arc(front, Vector2.zero, r, Max(.014f, pixel), Aqua, k * .51f, heading - .26f, .52f);
        }
        float sweep = S(.424f, .752f, t);
        if (sweep <= 0f || sweep >= 1f) return;
        float x = (2f * sweep - 1f) * 1.91f, height = Sqrt(Max(0f, r * r - x * x)), f = Sin(sweep * PI) * opacity;
        Rail(new Vector2(x, 0), Vector2.up, height, .024f, 0xa4ffff, f * .93f);
        front.Glow(new Vector2(x, 0), .134f, height, 0x48e7ff, f * .46f);
        Arc(front, Vector2.zero, Mathf.Lerp(1.14f, range, S(.489f, Ready, t)), 1.5f * pixel, 0x72eafd, .52f * f);
    }
}
