using UnityEngine;
using static UnityEngine.Mathf;

internal sealed partial class EnemySpawnDevice
{
    // 한 줄기 예광이 먼저 솟고, 흰 중심부가 최대 폭이 될 때 비행체가 드러난다.
    internal void Beam(float t, float width, float height, float bottom, float top)
    {
        float center = height * .5f, length = top - bottom;
        float age = t - .12f;
        float flare = Ease(age, 0, .083f) * (1 - Ease(age, .083f, .25f));
        float fade = Ease(t, 0, .12f) * (1 - Ease(age, .12f, .48f));
        float mark = Ease(t, 0, .105f) * (1 - Ease(t, .24f, .46f));
        Glow(0, bottom, 115, 21, Blue * fade);
        for (int s = -1; s <= 1; s += 2)
        {
            float x = s * (55 - 32 * mark);
            Line(x, bottom + 5, x + s * 12, bottom, 2, Cyan * mark);
            Line(x, bottom + 5, x + s * 12, bottom + 10, 2, Cyan * mark);
        }
        if (age < 0)
        {
            float h = length * Ease(t, 0, .12f);
            Glow(0, bottom + h * .5f, 12, h, Blue);
            Box(0, bottom + h * .5f, 2, h, Ice);
            return;
        }
        float mid = (top + bottom) * .5f;
        for (int i = 1; i <= 26; i++)
        {
            float x = (Noise(i) - .5f) * (width + 44);
            float p = Repeat(t * (1 + Noise(i)) + Noise(i + 14), 1);
            float h = Min(p * length, 13 + Noise(i) * 75);
            Box(x, bottom + p * length - h * .5f, 1 + Noise(i + 1) * 2, h,
                Cyan * (fade * (.14f + .34f * Noise(i + 18))));
        }
        if (flare > 0)
        {
            float r = flare * Max(23, width * .25f);
            Glow(0, mid, 48 + r * 3.7f, length * 1.5f, Blue * (.72f * flare));
            Box(0, mid, r * 2, length, Blue * .9f);
            Box(0, mid, r * .57f, length, Ice);
            Glow(0, bottom, 194 * flare, 21, Ice);
        }
        Pulse(age - .084f, center, Blue);
        Sparks((age - .084f) * 1.65f, 0, center, 158, 39, Cyan, 23);
        float ring = Ease(age, .036f, .4f);
        Ring(0, bottom, 159 * ring, 10 * ring, 2, Cyan * (1 - ring));
    }

    // 상부 인양 빔과 두 문은 잠금 해제 뒤에만 분리된다. 케이블은 카메라 위에서 이어진다.
    internal void Carrier(float t, float width, float height, float top, float floor)
    {
        float half = Max(73, width * .5f + 25), h = height + 43;
        float p = Ramp(t, .01f, .43f);
        float down = (1 - p * p) * (1 - p * p);
        float bottom = (top + 22) * (down + Ease(t, .91f, 1.34f)) + 3.5f * Sin(PI * Ramp(t, .43f, .53f));
        float release = Ease(t, .48f, .58f), open = Ease(t, .56f, .91f);
        float power = Ease(t, .05f, .31f) * (1 - Ease(t, .87f, 1.24f));
        float hit = Ease(t, .34f, .43f) * (1 - Ease(t, .43f, .78f));
        Frame(0, floor);
        Glow(0, 2, half + 74, 22, Blue * (.55f * power));
        Glow(0, bottom + h * .5f, half * 1.8f, h, Blue * (.23f * power));
        for (int s = -1; s <= 1; s += 2)
        {
            Frame(0, floor, s);
            float mark = half + 32 - 24 * Ease(t, .1f, .41f);
            Box(mark, 6, 13, 2, Cyan * power);
            Glow(half, 6, 53, 12, Ice * hit);
            Sparks(t - .43f, half, 7, 62, 17, Cyan, 42);
            Frame(0, floor + bottom + h, s);
            float span = half + open * (half + 9);
            float pulley = half * .64f;
            for (int i = -1; i <= 1; i += 2)
            {
                float x = pulley + i * 6;
                Box(x, 26 + top * .5f, 6, top, Ink);
                Box(x, 26 + top * .5f, 2, top, Rim);
                for (float y = 38; y < top - bottom - h; y += 17)
                    Box(x, y, 4, 4, Dark);
            }
            Plate(pulley, 29, 29, 42, 7, Ink);
            Plate(pulley, 30, 24, 37, 6, Steel);
            Gear(pulley, 34, 11, -bottom * .05f, Cyan * .36f);
            Box(span * .5f, 5, span + 6, 21, Ink);
            Box(span * .5f, 10, span, 4, Rim);
            Box(span * .5f, 4, span, 3, Steel);
            Box(span - 4, 6, 20, 22, Steel);
            Ring(span - 4, 7, 4, 4, 3, Dark, 8);
            Plate(half * .5f, 17, half + 5, 19, 4, Dark);
            Box(half * .5f, 19, half - 4, 5, Steel);
            Box(half * .5f, 25, half - 10, 2, Ice);
            Box(half - 12, 15, 3, 10, Cyan);
            Glow(half - 12, 15, 24, 28, Blue);
            Frame(s * open * (half + 9), floor + bottom, s);
            Shutter(half, h, t, release);
        }
        Frame(0, floor);
        Glow(0, bottom + h + 13, half + 17, 25, Blue * .52f);
        Pulse(t - .565f, h * .5f, Cyan * .64f);
        Sparks(t - .57f, 0, h * .5f, 73, 18, Ice, 26);
        float q = Ease(t, .43f, .84f);
        if (q > 0 && q < 1) Ring(0, 2, half + q * 110, 6 + q * 10, 2, Cyan * (1 - q));
        // 착지 직후 압축 공기가 양쪽으로 흩어진다.
        if (t <= .43f || t >= 1.13f) return;
        float u = (t - .43f) / .7f;
        for (int i = 0; i < 30; i++)
        {
            float x = (i % 2 == 0 ? -1 : 1) * (half + u * (2 - u) * Noise(i) * 122);
            Glow(x, 9 + 48 * u * Noise(i + 31), 10 + 35 * u, 5 + 22 * u, Ice * (.07f * (1 - u) * (1 - u)));
        }
    }

    private void Shutter(float half, float h, float t, float release)
    {
        float mid = h * .5f, panel = half - 15;
        Plate(half * .5f, mid, half, h, 10, Rim);
        Plate(half * .5f, mid, half - 3, h - 3, 9, Ink);
        // 훈련장 셔터의 가로 살, 가이드 레일, 이중 경첩.
        for (float y = 9; y < h - 8; y += 27)
        {
            float size = Min(27, h - 8 - y);
            Box(panel * .5f, y + size * .5f, panel - 8, size - 1, Dark);
            Box(panel * .5f, y + size * .5f, panel - 9, Max(1, size - 6), Steel);
            Box(panel * .5f, y + size - 3, panel - 9, 1.8f, Rim);
            Box(panel * .5f, y + 4, panel - 9, 3, Dark);
        }
        Box(panel, mid, 12, h - 15, Dark);
        Box(panel - 3, mid, 3, h - 20, Rim);
        Box(panel + 3, mid, 3, h - 20, Steel);
        for (int s = -1; s <= 1; s += 2)
        {
            float y = mid + s * (mid - 8);
            Box(panel, y - s * 10, 20, 12, Steel);
            Ring(panel, y - s * 10, 3, 3, 3, Ink, 8);
            Line(7, y, half - 14, y, 2.4f, Ice);
            Line(half - 14, y, half - 8, y - s * 6, 2.4f, Ice);
            Line(half - 8, y - s * 6, half - 8, y - s * 20, 2.4f, Cyan);
            Glow(half * .5f, y, half * .78f, 13, Blue * .7f);
        }
        Box(3, mid, 3, h - 15, Cyan);
        Box(half - 6, mid, 2.5f, h - 68, Cyan);
        Box(panel * .5f, mid, panel, 30, Ink);
        Box(panel * .5f, mid, panel, 26, Steel);
        Box(panel * .5f, mid, panel, 20, Dark);
        for (int i = 0; 23 + i * 14 < panel - 4; i++)
        {
            float x = 22 + i * 14;
            var c = Cyan * (.55f + .45f * Cos(t * 19 - i * 1.1f));
            Line(x, mid - 6, x + 7, mid, 3.6f, c);
            Line(x, mid + 6, x + 7, mid, 3.6f, c);
        }
        float bolt = release * 7;
        Plate(9 + bolt, mid, 20, 44, 6, Rim);
        Plate(9 + bolt, mid, 17, 41, 5, Ink);
        Box(4 + bolt, mid, 4, 30, release > .6f ? Ice : Cyan);
        Glow(4 + bolt, mid, 27, 38, Blue * .83f);
        for (int s = -1; s <= 1; s += 2) Ring(13 + bolt, mid + s * 8, 2, 2, 2, Rim, 8);
    }
}
