using UnityEngine;
using static UnityEngine.Mathf;
using static SwordFinisherSlash;

// 시안의 화면 높이 12를 현재 카메라에 맞춘다. 판정에는 검흔의 굵기나 각도를 쓰지 않는다.
internal sealed class SwordFinisherMarks
{
    private sealed class Mark
    {
        internal SpriteRenderer line, light;
        internal Vector2 point, dir, start;
        internal float length, angle;
    }

    // 화면 반폭·반높이 기준 위치와 각도. 첫 선과 여덟 번째 선은 플레이어의 발도 위치에 고정한다.
    private static readonly Vector3[] Shots =
    {
        new(0, 0, -20), new(.37f, .18f, 143), new(-.15f, -.37f, 6), new(.49f, -.02f, 245),
        new(-.52f, .03f, -54), new(.11f, .43f, 191), new(.04f, -.24f, 46), new(0, 0, -143)
    };
    private static readonly int RectId = Shader.PropertyToID("_Rect");
    private static readonly int SpanId = Shader.PropertyToID("_Span");
    private static readonly int FullSpanId = Shader.PropertyToID("_FullSpan");
    private static readonly int HeadId = Shader.PropertyToID("_Head");
    private static readonly int AgeId = Shader.PropertyToID("_Age");
    private static readonly int ClockId = Shader.PropertyToID("_Clock");
    private static readonly int CutClockId = Shader.PropertyToID("_CutClock");
    private static readonly int LifeId = Shader.PropertyToID("_MarkLife");
    private readonly Mark[] lines = new Mark[HitCount];
    private readonly MaterialPropertyBlock block = new();
    private readonly SwordGearChargeCanvas fx;
    private readonly float height, padBack, padFront;
    private readonly Vector2 spriteSize;
    private float unit, diagonal;
    private Vector2 center;
    private int facing;

    internal SwordFinisherMarks(Transform parent, SpriteRenderer trail, float halfHeight, float back, float front)
    {
        padBack = back;
        padFront = front;
        height = 2f * halfHeight;
        spriteSize = trail.sprite.bounds.size;
        for (int i = 0; i < HitCount; i++)
        {
            var line = i == HitCount - 1 ? trail : Object.Instantiate(trail, parent);
            var light = Object.Instantiate(trail, parent);
            line.enabled = light.enabled = false;
            lines[i] = new Mark { line = line, light = light };
        }
        // 기어 프리팹에서 참조하는 동일한 발광 셰이더를 사용한다.
        var shader = Shader.Find("Player/SwordGearCharge");
        if (shader != null && shader.isSupported) fx = new SwordGearChargeCanvas(parent, shader);
    }

    internal Vector2 Point(int i) => lines[i].point;
    internal Vector2 Direction(int i) => lines[i].dir;

    internal void Prepare(Rect view, SwordFinisherSlash slash, Vector2 first, Vector2 held)
    {
        center = view.center;
        facing = slash.Facing;
        unit = view.height / 12f;
        diagonal = view.size.magnitude * .5f;
        for (int i = 0; i < HitCount; i++)
        {
            var m = lines[i];
            if (i == HitCount - 1)
            {
                m.point = center;
                m.dir = slash.LineDirection;
                m.length = slash.Length;
                m.start = center + m.dir * slash.LineStart;
            }
            else
            {
                var shot = Shots[i];
                m.dir = SwordGearChargeCanvas.Unit(shot.z * Deg2Rad);
                m.dir.x *= facing;
                m.point = center + new Vector2(view.width * shot.x * facing, view.height * shot.y) * .5f;
                // 발도 중 손잡이와 납도 자세의 손잡이 위치는 실제로 샘플한 두 자세에서 가져온다.
                if (i == 0) m.point = first;
                if (i == HitCount - 2)
                    m.point = held
                        + Vector2.Perpendicular(m.dir) * (.44f * unit * facing);
                if (!ClipLine(m.point, m.dir, view, out float a, out float b))
                {
                    m.point = center;
                    ClipLine(m.point, m.dir, view, out a, out b);
                }
                m.start = m.point + m.dir * (a - .57f * unit);
                m.length = b - a + 1.14f * unit;
            }
            m.angle = Atan2(m.dir.y, m.dir.x);
            m.line.transform.rotation = m.light.transform.rotation = Quaternion.Euler(0f, 0f, m.angle * Rad2Deg);
        }
    }

    // 일반 칼자국은 재질의 자동 연타를 끄고 같은 셰이더를 두께가 다른 검흔과 순간 섬광으로 겹친다.
    private void Stamp(Mark mark, SpriteRenderer renderer, float rise, float width, float alpha,
        float age, float clock, float cutClock, bool stored)
    {
        renderer.enabled = alpha > .003f && rise > .0001f;
        if (!renderer.enabled) return;
        float span = stored ? 24f : mark.length / unit;
        float back = stored ? 0f : padBack, front = stored ? 0f : padFront;
        float length = mark.length * rise + unit * (back + front);
        renderer.transform.position = mark.start + mark.dir * (length * .5f - back * unit);
        renderer.transform.localScale = new Vector3(length / spriteSize.x, unit * height * width / spriteSize.y, 1f);
        renderer.color = new Color(1f, 1f, 1f, alpha);
        block.SetVector(RectId, new Vector4(-back, -height * .5f, span * rise + back + front, height));
        block.SetFloat(SpanId, span);
        block.SetFloat(FullSpanId, span);
        block.SetFloat(HeadId, span);
        block.SetFloat(AgeId, age);
        block.SetFloat(ClockId, clock);
        block.SetFloat(CutClockId, cutClock);
        block.SetFloat(LifeId, 0f);
        renderer.SetPropertyBlock(block);
    }

    internal void Paint(SwordFinisherSlash slash)
    {
        for (int i = 0; i < slash.MarkCount; i++)
        {
            var m = lines[i];
            bool last = i == HitCount - 1;
            float size = last ? 1f : Width;
            float remaining = slash.SplitAt(i) - slash.Clock;
            float elapsed = last ? slash.Clock : slash.CastTime - slash.MarkAt(i);
            if (i < slash.StrikeCount)
            {
                m.light.enabled = false;
                if (i + 1 < slash.StrikeCount || !slash.IsSplitting)
                {
                    m.line.enabled = false;
                    continue;
                }
                float age = slash.SplitAge(i);
                Stamp(m, m.line, 1f, size, 1f, age, slash.CutDelay + age, slash.CutDelay, false);
                if (fx != null) Sever(m, size, age, slash);
                continue;
            }

            float rise = last ? slash.Head / slash.Length : SmoothStep(0f, 1f, elapsed / (Min(Beat, slash.MarkGap(i)) * .89f));
            float onset = 1f - SmoothStep(0f, 1f, InverseLerp(.018f, .114f, elapsed));
            float surge = 1f - SmoothStep(0f, 1f, remaining / .075f);
            float power = Max(onset, surge);
            Stamp(m, m.line, rise, size * .74f, .4f + .55f * power, -1f, slash.CutDelay, slash.CutDelay, true);
            Stamp(m, m.light, rise, size * (.45f + .55f * surge), .77f * power, 0f, slash.CutDelay, slash.CutDelay, true);
            if (fx == null) continue;
            int color = i % 2 == 1 ? 0x71eeff : 0xff79d4;
            Vector2 start = m.start - center, tip = start + m.dir * (m.length * rise);
            fx.Glow((start + tip) * .5f, .74f * m.length * rise, (.24f + power * .46f) * size * unit,
                color, .12f + .37f * power, m.angle);
            if (rise < 1f)
            {
                fx.Glow(tip, 1.45f * unit, .33f * unit, 0xf07dff, 1f, m.angle);
                fx.Glow(tip, .17f * unit, .75f * unit, 0xe1feff, 1f, m.angle);
            }
            if (elapsed >= slash.DrawTime)
            {
                float k = .62f + .2f * Cos(elapsed * 7f - i);
                fx.Glow(m.point - center, (.58f + surge * 1.65f) * unit, .12f * unit, color, k, m.angle);
                fx.Glow(m.point - center, .1f * unit, (.25f + surge * .34f) * unit, 0xfffafa, k, m.angle);
                float u = Repeat(elapsed * .68f + .13f * i, 1f);
                fx.Glow(start + m.dir * (m.length * u), 1.45f * unit, .069f * unit, color, Sin(u * PI) * .8f, m.angle);
            }
            if (remaining < Lead) Crack(m, 1f - remaining / Lead, size);
        }
        if (fx == null) return;
        if (slash.Clock >= 0f && slash.Clock < SwordGearChargeTiming.GlowDuration)
        {
            var final = lines[HitCount - 1];
            float flash = Exp(-Pow(slash.Clock / .061f, 2f));
            float shine = 1f - SmoothStep(0f, 1f, slash.Clock / SwordGearChargeTiming.GlowDuration);
            float reach = .13f + 8.8f * SwordGearChargeTiming.Ease((slash.Clock + .061f) / .111f);
            fx.Glow(Vector2.zero, reach, .09f + flash * .19f, 0xff50a7, shine * .84f, final.angle);
            fx.Glow(Vector2.zero, reach * .87f, .042f, 0xe3f8ff, shine, final.angle);
            fx.Line(-final.dir * reach, final.dir * reach, .015f, 0xfff9ea, shine);
        }
        fx.Present(1, Vector2.up * SwordGearChargeCanvas.CenterY, 1f);
    }

    // 각 면이 열리기 직전 0.2초 동안만 중심에서 양쪽 끝으로 균열과 가지를 뻗는다.
    private void Crack(Mark mark, float progress, float size)
    {
        Vector2 dir = mark.dir, normal = Vector2.Perpendicular(dir) * (unit * size * facing);
        Vector2 origin = mark.start - center;
        Vector2 Seam(int i) => origin + dir * (mark.length * i / 44f)
            + normal * (Sin(i * 8.91f) * .065f + Sin(i * 3.27f) * .036f);
        void Stroke(Vector2 a, Vector2 b, float part, float width, int color)
        {
            if (part <= 0f) return;
            var end = Vector2.Lerp(a, b, part);
            fx.Line(a, end, width * unit * 2.7f, 0x63bbff, .23f);
            fx.Line(a, end, width * unit, color, .95f);
        }
        for (int side = -1; side <= 1; side += 2)
        {
            float limit = progress * 22f / .74f;
            for (int j = 0; j < 22 && j < limit; j++)
                Stroke(Seam(22 + side * j), Seam(22 + side * (j + 1)), limit - j, Lerp(.046f, .03f, j / 22f), 0xbde8ff);
        }
        for (int i = 0; i < 20; i++)
        {
            int index = (i * 44 + 22) / 20, side = i % 2 == 0 ? 1 : -1;
            float start = Abs(index - 22) / 22f * .74f + .034f + i % 3 * .028f;
            if (progress < start) continue;
            float end = Min(1f, start + .25f + i % 4 * .035f);
            float u = InverseLerp(start, end, progress) * 4f;
            Vector2 root = Seam(index);
            Vector2 Branch(int j) => root + normal * (side * j * (.21f + i % 5 * .078f))
                + dir * ((Sin(i * 7 + j * 3) * j * .13f + side * j * .19f) * unit);
            for (int j = 0; j < 4; j++)
                Stroke(Branch(j), Branch(j + 1), u - j, Lerp(.031f, .008f, j * .25f), 0xccedff);
            if (i % 3 != 0) continue;
            float fork = Lerp(start, end, .67f);
            float v = InverseLerp(fork, Min(1f, fork + .22f), progress) * 2f;
            Vector2 p = Branch(2), q = p + side * (dir * (.24f * unit) + normal * .20f);
            Stroke(p, q, v, .019f, 0xaacbff);
            Stroke(q, p + side * (dir * (.55f * unit) + normal * .28f), v - 1f, .012f, 0xaacbff);
        }
    }

    private void Sever(Mark m, float size, float age, SwordFinisherSlash slash)
    {
        if (age >= .205f) return;
        var mid = m.start - center + m.dir * (m.length * .5f);
        float flash = Exp(-age / .063f);
        float fade = 1f - SmoothStep(0f, 1f, InverseLerp(.145f, .205f, age));
        float gap = 12f * unit * size * slash.SplitGap * slash.SplitAmount(age);
        float head = Lerp(-diagonal, diagonal, 1f - Pow(1f - Clamp01(age / .051f), 3f));
        float width = (.13f + .45f * flash) * size * unit;
        fx.Glow(mid, diagonal * 1.75f, (.24f + flash * 1.4f) * unit * size, 0xff36ab, (.31f + .56f * flash) * fade, m.angle);
        for (int s = -1; s <= 1; s += 2)
        {
            var origin = mid + Vector2.Perpendicular(m.dir) * (gap * s * facing);
            Vector2 a = origin - m.dir * (diagonal * 1.15f * s), b = origin + m.dir * (head * s);
            int tint = s > 0 ? 0x60e8ff : 0xfa39ae;
            fx.Line(a, b, width, tint, .92f * fade);
            fx.Line(a, b, width * .34f, 0xfffffa, fade);
            fx.Glow(b, 2.1f * unit, .47f * size * unit, 0xfff9ff, fade, m.angle);
            fx.Glow(origin, diagonal, .34f * unit * size, tint, flash * .88f, m.angle);
        }
    }

    internal void Hide()
    {
        foreach (var m in lines)
        {
            if (m.line != null) m.line.enabled = false;
            if (m.light != null) m.light.enabled = false;
        }
        fx?.Hide();
    }

    internal void Dispose() => fx?.Dispose();
}
