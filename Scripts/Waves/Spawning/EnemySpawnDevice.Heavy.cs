using UnityEngine;
using static UnityEngine.Mathf;

internal sealed partial class EnemySpawnDevice
{
    // 조립선의 실제 높이는 SpriteMask의 윗변이 결정한다. 공중과 지상은 같은 노즐을 공유한다.
    internal void Fabricate(float t, float width, float height, float floor, float top, bool air, float scanY)
    {
        float half = width * .5f, post = half + 28;
        float rise = Ease(t, 0, .19f) * (1 - Ease(t, 2.86f, 3));
        float spread = Ease(t, .095f, .43f) * (1 - Ease(t, 2.78f, 2.97f));
        float locked = Ease(t, .28f, .49f) * (1 - Ease(t, 2.76f, 2.88f));
        float rail = air ? post : Lerp(27, post, spread);
        float power = Ease(t, air ? .4f : .3f, .55f) * (1 - Ease(t, 2.55f, 2.69f));
        float socket = floor - 6 - 38 * (1 - rise);
        float y = air ? scanY : Lerp(scanY, socket + 9, 1 - Ease(t, .19f, .48f) + Ease(t, 2.61f, 2.85f));

        if (!air) Glow(0, floor, rail + 58, 26, Red * (.38f * rise));
        Glow(0, 0, half * 1.22f, 19, Red * (.4f * power));
        if (air)
        {
            float charge = power * (1 - Ease(t, 1.4f, 2.65f));
            Ring(0, 0, half + 4, 6, 1.5f, Red * (.5f * charge));
            Glow(0, 0, half + 8, 5, Red * charge);
        }
        else
        {
            Frame(0, socket, 1, 0, rise);
            Box(0, 2, 2 * rail, 14, Ink);
            Box(0, 3, 2 * rail, 9, Steel);
            Box(0, 8, 2 * rail, 2, Hot);
            for (float x = -rail + 12; x < rail - 12; x += 16)
                Line(x, 0, x + 5, 6, 5, Abs(x) < rail * Ramp(t, .55f, 2.55f) ? Red : Dark);
            Plate(0, 3, 46, 18, 6, Ink);
            for (int j = -1; j <= 1; j++) Line(j * 8 - 2, 0, j * 8 + 2, 6, 3, Red);
        }
        for (int s = -1; s <= 1; s += 2)
        {
            if (air) AirHead(t, rail, y, top, s, power);
            else Mast(t, rail, y, socket, s, rise, locked, power);
            Frame(0, 0, s);
            Sparks((t - .42f) * 1.6f, half + 5, 3, 38, 12, Red, 24);
            Sparks((t - 2.55f) * 1.6f, half + 5, height, 46, 16, Red, 37);
        }
        Frame();
        float flash = Ease(t, 2.48f, 2.56f) * (1 - Ease(t, 2.56f, 2.79f));
        Glow(0, height, half * 1.5f, 14, Red * flash);
        Glow(0, height * .5f, width * .73f, height * .72f, Red * (.14f * flash));
        if (power <= 0) return;

        float r = (rail - 22) * Ease(t, air ? .41f : .36f, .55f);
        Box(0, y * .5f, 2 * half, y, Red * (.035f * power));
        Glow(0, y, r * 1.5f, 24, Red * (.53f * power));
        Glow(0, y, r * 1.32f, 6, Red * power);
        Box(0, y, r * 2, 6, Red * (.46f * power));
        Box(0, y, r * 2, 2, Hot * power);

        // 상승 입자와 양끝의 불꽃은 Prefab의 LaserParticle을 사용하고, 조립선 아래에 잔불을 더한다.
        for (int i = 0; i < 36; i++)
        {
            float cycle = t * (1.85f + Noise(i + 7) * 2.1f) + Noise(i + 17);
            float u = Repeat(cycle, 1);
            int seed = 71 * i + FloorToInt(cycle);
            float x = (Noise(seed) * 2 - 1) * r;
            float h = y - (8 + 38 * Noise(seed + 19)) * u * u;
            if (h < 0) continue;
            float fade = (1 - u) * power;
            Line(x, h, x - 3 + 6 * Noise(seed + 4), Min(h + 9 * u, y), 1.6f, Red * fade);
            Box(x, h, 1.8f, 2, Hot * fade);
        }
    }

    private void AirHead(float t, float rail, float y, float top, int side, float power)
    {
        float enter = Ease(t, .005f, .41f), exit = Ease(t, 2.67f, 3);
        float brake = Sin(PI * Ramp(t, .26f, .49f)), loose = 1 - enter + exit;
        float x = rail + 70 * (1 - enter) + 153 * exit;
        float headY = Lerp(top + 66, y, enter) - 6 * brake + 195 * exit;
        Frame(x * side, headY, side, -.31f * (1 - enter) + .09f * brake - .49f * exit, 1 - Ease(t, 2.91f, 3));
        float wing = 1 - .6f * loose;
        for (int s = -1; s <= 1; s += 2)
        {
            float end = s * (7 + 23 * wing);
            Quad(new(9, s * 7), new(21, s * 3), new(40, end), new(24, end - s * 3), Rim);
            Quad(new(11, s * 7), new(21, s * 5), new(36, end - s * 2), new(25, end - s * 5), Dark);
            Line(21, s * 8, 31, s * (8 + 10 * wing), 2.6f, Red);
        }
        float thrust = 14 + 10 * brake + 16 * exit + 3 * Sin(t * 52);
        Box(2, -14, 20, 12, Ink);
        Box(2, -16, 16, 3, Rim);
        Glow(2, -17, 36, 34, Red * .38f);
        Quad(new(-5, -20), new(9, -20), new(3, -20 - thrust), new(1, -20 - thrust), Red * .8f);
        Glow(2, -21, 12, thrust, Hot * .74f);
        Box(2, -21, 12, 2, Hot);
        Nozzle(t, power);
    }

    private void Mast(float t, float rail, float y, float socket, int side, float rise, float locked, float power)
    {
        Frame(side * rail, socket, side, 0, rise);
        float step = Max(0, y - socket) / 3;
        for (int i = 0; i < 3; i++)
        {
            float center = (i + .5f) * step, r = 12 - 2.7f * i;
            Box(0, center, 2 * r, step + 1, Ink);
            Box(0, center, 2 * r - 4, step, Steel);
            Box(4 - r, center, 2, step, Rim);
            Box(r * .5f, center, r - 4, step, Dark);
            if (step < 10) continue;
            Box(0, center + step * .5f, 2 * r + 2, 7, Dark);
            Box(0, center + step * .5f, 2 * r, 2, Rim);
            Box(2 - r, center, 1.5f, step - 8, Red);
        }
        Frame(side * rail, y, side, 0, rise);
        Nozzle(t, power);
        Frame(side * rail, socket, side, 0, rise);
        float foot = 16 + 26 * locked;
        Line(10, 12, foot, 0, 13, Rim);
        Line(10, 12, foot, 0, 10, Dark);
        Line(16, 12, foot, 2, 2, Red);
        Box(foot, 0, 17, 5, Ink);
        Plate(0, 7, 46, 29, 9, Rim);
        Plate(0, 7, 42, 25, 8, Steel);
        Box(0, 7, 30, 12, Ink);
        Gear(0, 7, 12, locked * 2.5f + t, Red);
        Box(-17, 7, 2, 10, Red);
        Box(17, 7, 2, 10, Red);
        Glow(0, 13, 55, 48, Red * .14f);
    }

    private void Nozzle(float t, float power)
    {
        Plate(3, 0, 35, 31, 8, Rim);
        Plate(3, 0, 32, 28, 7, Dark);
        Box(-14, 0, 17, 14, Rim);
        Box(-14, 0, 17, 10, Steel);
        Box(-21, 0, 7, 9, Ink);
        Gear(4, 0, 11, t * 6, Red);
        Box(-22, 0, 3, 9, Hot);
        Box(17, 0, 2, 12, Red);
        Glow(-22, 0, 28, 21, Red * (.2f + power * .65f));
        Glow(-22, 0, 16, 5, Hot * power);
    }
}
