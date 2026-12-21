using System;
using UnityEngine;
using static UnityEngine.Mathf;
using Tint = RailFxCanvas.Tint;

// 사격실 실사풍 시안(tools/Art/RailgunPreview/styles/real.js)의 그리기 도구 묶음을 같은 이름·같은 식으로 옮긴 것.
// 좌표·각도·시간(ms)은 시안과 같고(y 아래 +), 난수 H는 시안 hash01과 같은 값을 낸다 — 같은 시드면 같은 불꽃이 같은 자리로 튄다.
// 바닥(floor)은 NaN이면 없음(튕기지 않고 떨어진다).
internal static class RailFxKit
{
    internal const float TAU = 2f * PI;
    internal const uint HOT = 0xfff3d6, ORANGE = 0xffb060, EMBER = 0xc8401a;
    internal const uint RoseLight = 0xfff2fd, RoseEdge = 0xff99d1, RoseAura = 0xc055b5;
    // 식어 가는 금속 온도(백열 → 주황 → 암적)
    private static readonly uint[] TEMP = { 0xfff3d6, 0xffe0a6, 0xffb060, 0xf08038, 0xd85524, 0xc8401a, 0x8f2c14 };
    // 달아오른 파편이 식어 회색 금속이 되는 색
    private static readonly uint[] FRAG = { 0xffd394, 0xf09048, 0xa8502c, 0x5e4038, 0x44403e, 0x3a3b3f };
    internal const uint SmokeLit = 0xe0dad4, SmokeSoot = 0x4c4846, SmokeFire = 0xff9440;
    private static readonly Vector2[] points = new Vector2[64];
    private static readonly float[] fades = new float[64];
    private static readonly float[] shard = new float[8];

    // ---------- 수식 ----------
    /// <summary>시안 hash01(...n)과 같은 결정적 난수(0~1).</summary>
    internal static float H(double a) => Finish(Mix(2166136261u, a));
    internal static float H(double a, double b) => Finish(Mix(Mix(2166136261u, a), b));
    internal static float H(double a, double b, double c) => Finish(Mix(Mix(Mix(2166136261u, a), b), c));
    internal static float H(double a, double b, double c, double d) => Finish(Mix(Mix(Mix(Mix(2166136261u, a), b), c), d));

    private static uint Mix(uint h, double v)
    {
        unchecked
        {
            h ^= (uint)(long)Math.Floor(v * 1000.0 + .5);   // Math.round(v*1000)>>>0
            h *= 16777619u;
            h ^= h >> 13;
            h *= 1274126177u;
            return h;
        }
    }
    private static float Finish(uint h) => (float)(h / 4294967296.0);

    /// <summary>시안 smooth(a,b,x): 매끄러운 계단(a > b여도 된다).</summary>
    internal static float Smooth(float a, float b, float x)
    {
        float u = Clamp01((x - a) / (b - a));
        return u * u * (3f - 2f * u);
    }
    internal static float UnitT(float x) => Clamp01(x);
    internal static float Ease(float t)
    {
        float u = 1f - Clamp01(t);
        return 1f - u * u * u;
    }
    // 시안 coils: 마주 보는 두 쌍의 호(옆에서 본 납작한 고리)
    internal static void Coils(RailFxCanvas c, float r, float rotation, float p, float aspect, uint aura, uint edge, uint light)
    {
        for (int k = 0; k < 2; k++)
        {
            float a = rotation + k * PI;
            c.Ring(0f, 0f, r, .075f, aura, p * .83f, aspect, a - .95f, a + .95f);
            c.Ring(0f, 0f, r, .03f, edge, p, aspect, a - .92f, a + .92f);
            c.Ring(0f, 0f, r * 1.12f, .024f, light, p, aspect, a - .8f, a - .28f);
            c.Ring(0f, 0f, r * 1.12f, .024f, light, p, aspect, a + .28f, a + .8f);
        }
    }

    internal static float Bump(float x, float c, float w)
    {
        float d = (x - c) / w;
        return Exp(-d * d);
    }
    private static uint Pick(uint[] list, float u) => list[Min(list.Length - 1, Max(0, FloorToInt(u * list.Length)))];
    /// <summary>시안 Math.round(반올림 — 0.5는 올림).</summary>
    internal static int Nearest(float x) => FloorToInt(x + .5f);

    // ---------- 아지랑이·아크 ----------
    /// <summary>시안 haze: 축(+x) 방향으로 미세하게 흔들리는 가는 열 아지랑이 한 가닥(양 끝은 투명).</summary>
    internal static void Haze(this RailFxCanvas c, float x0, float len, float off, float amp, float freq, float phase, float a, uint color, float w)
    {
        if (!(a > .004f) || len <= .05f) return;
        int n = Min(56, Max(6, CeilToInt(len / .3f)));
        float step = len / n;
        for (int j = 0; j <= n; j++)
        {
            float x = x0 + j * step, t = (float)j / n;
            points[j] = new Vector2(x, off + amp * (Sin(x * freq + phase) + .42f * Sin(x * freq * 2.3f - phase * 1.7f)));
            fades[j] = Clamp01(Min(t, 1f - t) / .12f);
        }
        c.Polyline(points.AsSpan(0, n + 1), w, color, Min(1f, a), fades.AsSpan(0, n + 1), glow: false);
    }

    /// <summary>시안 hazeBits: 끊어진 짧은 굴절선 여러 개로 그리는 열 아지랑이.</summary>
    internal static void HazeBits(this RailFxCanvas c, float x0, float len, float off, float spread, float amp, float freq, float phase,
        float a, uint color, float w, float seed, float seg = .85f)
    {
        if (!(a > .004f) || len <= .1f) return;
        int n = Min(24, Max(1, Nearest(len / seg)));
        for (int j = 0; j < n; j++)
        {
            float sx = x0 + (j + H(seed, j, 1) * .45f) * len / n, sl = len / n * (.4f + .5f * H(seed, j, 2));
            if (sx + sl > x0 + len) continue;
            float o = off + (H(seed, j, 3) - .5f) * spread, flick = .5f + .5f * Sin(phase * 1.9f + j * 2.3f + H(seed, j, 6) * 4f);
            float edge = Smooth(0f, .6f, sx - x0) * Smooth(0f, .6f, x0 + len - sx - sl);
            float alpha = Min(1f, a * flick * edge * (.45f + .55f * H(seed, j, 4)));
            if (alpha < .004f) continue;
            float shift = H(seed, j, 5) * 6f;
            for (int q = 0; q <= 5; q++)
            {
                float x = sx + sl * q / 5f;
                points[q] = new Vector2(x, o + amp * Sin(x * freq + phase + shift));
            }
            c.Polyline(points.AsSpan(0, 6), w, color, alpha, glow: false);
        }
    }

    /// <summary>시안 arc: 잘게 꺾이는 전기 아크 한 줄기 + 짧은 가지 하나. 시드로만 모양이 정해진다.</summary>
    internal static void Arc(this RailFxCanvas c, float x0, float y0, float x1, float y1, float seed, float a, float w = .016f)
    {
        if (!(a > .004f)) return;
        const int n = 12;
        float dx = x1 - x0, dy = y1 - y0, len = Sqrt(dx * dx + dy * dy);
        if (len <= 0f) len = 1f;
        float nx = -dy / len, ny = dx / len, o = 0f;
        for (int j = 0; j <= n; j++)
        {
            float f = (float)j / n;
            o += (H(seed, j) - .5f) * len * .15f;
            float off = j > 0 && j < n ? o * Sin(PI * f) + (H(seed, j, 2) - .5f) * len * .035f : 0f;
            points[j] = new Vector2(x0 + dx * f + nx * off, y0 + dy * f + ny * off);
        }
        int b = 3 + FloorToInt(H(seed, 30) * 6f);
        float bx = points[b].x, by = points[b].y;
        float ba = Atan2(dy, dx) + (H(seed, 31) < .5f ? -1f : 1f) * (.45f + .6f * H(seed, 32)), bl = len * (.18f + .22f * H(seed, 33));
        const int forkAt = n + 1;
        points[forkAt] = new Vector2(bx, by);
        for (int j = 1; j <= 4; j++)
        {
            float f = j / 4f, jo = (H(seed, 40 + j) - .5f) * bl * .3f;
            points[forkAt + j] = new Vector2(bx + Cos(ba) * bl * f - Sin(ba) * jo, by + Sin(ba) * bl * f + Cos(ba) * jo);
        }
        var main = points.AsSpan(0, n + 1);
        var fork = points.AsSpan(forkAt, 5);
        if (c.Neon > 0)
        {
            // 인게임 발광 방식: 굵은 흰 심 + 바깥으로 짙어지는 파란 번짐(셰이더가 계산)
            c.Polyline(main, w * 1.9f, 0xf4f8ff, a, halo: 0x8fc0ff, arc: true);
            c.Polyline(fork, w * 1.9f * .6f, 0xf4f8ff, a * .65f, halo: 0x8fc0ff, arc: true);
            return;
        }
        c.Polyline(main, w * 3.5f, 0x6fa8ff, a * .18f);
        c.Polyline(fork, w * 3.5f * .6f, 0x6fa8ff, a * .18f * .65f);
        c.Polyline(main, w, 0xe8f0ff, a);
        c.Polyline(fork, w * .6f, 0xe8f0ff, a * .65f);
    }

    /// <summary>시안 arcRing: 원 둘레를 여러 토막의 아크로 잇는 들쭉날쭉한 방전 고리(군데군데 끊긴다).</summary>
    internal static void ArcRing(this RailFxCanvas c, float x, float y, float r, float seed, float a, float w = .016f, int n = 7, float aspect = 1f)
    {
        if (!(a > .004f) || r <= .02f) return;
        for (int j = 0; j < n; j++)
        {
            if (H(seed, j, 7) < .18f) continue;
            float p = TAU * (j + .12f * H(seed, j, 1)) / n, q = TAU * (j + 1 - .12f * H(seed, j, 2)) / n;
            c.Arc(x + Cos(p) * r * aspect, y + Sin(p) * r, x + Cos(q) * r * aspect, y + Sin(q) * r, seed * 13f + j, a, w);
        }
    }

    /// <summary>시안 frame: 네 귀의 꺾쇠만 그리는 사각 틀.</summary>
    internal static void Frame(this RailFxCanvas c, float cx, float cy, float hw, float hh, float arm, uint aura, uint edge, float p)
    {
        if (!(p > .004f)) return;
        bool cap = c.RoundCap;
        c.RoundCap = true;
        for (int sx = -1; sx <= 1; sx += 2)
            for (int sy = -1; sy <= 1; sy += 2)
            {
                float x = cx + sx * hw, y = cy + sy * hh;
                c.Line(x, y, x - sx * arm, y, .07f, aura, p * .45f);
                c.Line(x, y, x, y - sy * arm, .07f, aura, p * .45f);
                c.Line(x, y, x - sx * arm, y, .024f, edge, p);
                c.Line(x, y, x, y - sy * arm, .024f, edge, p);
            }
        c.RoundCap = cap;
    }

    /// <summary>시안 shockRing: 압력파 고리. 인게임 발광 방식이면 빛나는 고리, 아니면 밝은 선 + 안쪽 어두운 선 한 쌍.</summary>
    internal static void ShockRing(this RailFxCanvas c, float x, float y, float r, float a, float aspect = 1f, float from = 0f, float to = TAU)
    {
        if (c.Neon > 0)
        {
            c.Ring(x, y, r, .03f, 0xbcd8ff, a * .75f, aspect, from, to);
            c.Ring(x, y, r, .012f, 0xffffff, a * .8f, aspect, from, to);
            return;
        }
        c.Ring(x, y, r, .015f, 0xe9f1ff, a * .4f, aspect, from, to);
        c.Lighter = false;
        c.Ring(x, y, Max(.01f, r - .03f), .02f, 0x03070d, a * .17f, aspect, from, to);
        c.Lighter = true;
    }

    /// <summary>시안 floorBand: (x, y)의 빛이 바닥(floor)에 드리우는 띠. 바닥이 없으면(NaN) 그리지 않는다.</summary>
    internal static void FloorBand(this RailFxCanvas c, float floor, float x, float y, float rx, Tint key, float a)
    {
        if (float.IsNaN(floor)) return;
        float lift = Max(0f, floor - y), fall = 1f / (1f + lift * .38f);
        c.Dot(key, x, floor + .05f, rx * (1f + lift * .22f), .07f + .025f * lift, a * fall);
        c.Dot(key, x, floor + .02f, rx * .6f, .03f, a * fall * .6f);
        c.Dot(key, x, floor - .4f, rx * .85f, .55f, a * fall * .1f);
    }

    // ---------- 입자 ----------
    /// <summary>불꽃·파편·연기의 방출 조건(시안의 o 객체). 적지 않은 값은 시안 기본값이다.</summary>
    internal struct Emitter
    {
        internal float seed, n, x, y, jx, jy, dir, cone, speed0, speed1, life0, life1, k, g, delay, w, floor, tail, cool, warm, size;
        // 연기 전용
        internal float rise, lift, wind, grow0, grow1, alpha, every, until;
        internal uint tiles;
        internal bool lighter;
        /// <summary>연기 전용: 방출 자리가 움직일 때의 자리 기록. 있으면 덩어리마다 태어난 순간의 자리에 (x, y)를 더한 곳에서 나온다.</summary>
        internal Track track;

        /// <summary>시안 기본값: 중력 24, 꼬리 15ms, 바닥 없음, 연기 감속 7, 그을음 타일.</summary>
        internal static Emitter New(float seed) => new()
        {
            seed = seed, g = 24f, tail = 15f, floor = float.NaN, k = float.NaN, until = float.NaN, tiles = SmokeSoot
        };

        /// <summary>불꽃·파편 방출 조건(시안 sparks·fragments의 o). speed·life는 [최소, 최대].</summary>
        internal static Emitter Sparks(float seed, float n, float x, float y, float dir, float cone, float speed0, float speed1, float life0, float life1,
            float k, float g, float delay, float w, float floor, float tail = 15f, float cool = 0f, float warm = 0f, float size = 0f)
        {
            Emitter o = New(seed);
            o.n = n; o.x = x; o.y = y; o.dir = dir; o.cone = cone; o.speed0 = speed0; o.speed1 = speed1; o.life0 = life0; o.life1 = life1;
            o.k = k; o.g = g; o.delay = delay; o.w = w; o.floor = floor; o.tail = tail; o.cool = cool; o.warm = warm; o.size = size;
            return o;
        }

        /// <summary>연기 방출 조건(시안 smokes의 o). tiles = 연기 타일에 곱할 색, lighter = 가산(화염).</summary>
        internal static Emitter Smoke(float seed, float n, float x, float y, float dir, float cone, float speed0, float speed1, float life0, float life1,
            float k, float rise, float grow0, float grow1, float alpha, uint tiles, float delay = 0f, float jx = 0f, float jy = 0f, bool lighter = false)
        {
            Emitter o = New(seed);
            o.n = n; o.x = x; o.y = y; o.dir = dir; o.cone = cone; o.speed0 = speed0; o.speed1 = speed1; o.life0 = life0; o.life1 = life1;
            o.k = k; o.rise = rise; o.grow0 = grow0; o.grow1 = grow1; o.alpha = alpha; o.tiles = tiles; o.delay = delay; o.jx = jx; o.jy = jy;
            o.lighter = lighter;
            return o;
        }
    }

    /// <summary>
    /// 움직이는 방출 자리의 기록(시안은 자리가 고정이지만 인게임에서는 총 · 표적 · 광선 끝이 움직인다).
    /// 방출기의 시계(ms)를 step 간격으로 나눠 그때의 자리를 적어 두고, 입자가 태어난 시각의 자리를 돌려준다 — 이미 나온 불꽃 · 연기가 방출 자리를 따라 끌려가지 않는다.
    /// </summary>
    internal sealed class Track
    {
        private readonly Vector2[] points;
        private readonly float step;
        private int head = -1;

        internal Track(int size, float step)
        {
            points = new Vector2[Max(2, size)];
            this.step = Max(1f, step);
        }

        internal void Reset() => head = -1;

        /// <summary>기록이 하나라도 있는가.</summary>
        internal bool Any => head >= 0;

        /// <summary>방출기의 시계 ms에 지금 자리를 적는다(지난 기록 뒤의 빈 칸도 지금 자리로 채운다).</summary>
        internal void Record(float ms, Vector2 point)
        {
            int size = points.Length, bucket = Max(0, FloorToInt(ms / step));
            if (head < 0 || bucket - head >= size)
            {
                for (int i = 0; i < size; i++) points[i] = point;
                head = bucket;
                return;
            }
            for (int i = head + 1; i <= bucket; i++) points[i % size] = point;
            if (bucket > head) head = bucket;
            else points[head % size] = point;
        }

        /// <summary>born(ms)에 태어난 입자의 방출 자리. 기록보다 오래된 시각은 가장 오래된 기록, 앞선 시각은 가장 새 기록이다.</summary>
        internal Vector2 At(float born)
        {
            if (head < 0) return default;
            int size = points.Length, bucket = Clamp(FloorToInt(born / step), Max(0, head - size + 1), head);
            return points[bucket % size];
        }
    }

    internal struct Particle
    {
        internal float seed, life, delay, x, y, vx, vy, k, g, e;
        internal int index;
        internal float R(int key) => H(seed, index, key);
    }

    // 공기 저항(선형)과 중력을 받는 입자의 위치·속도
    private static void At(float x, float y, float vx, float vy, float k, float g, float t, out float px, out float py, out float pvx, out float pvy)
    {
        float e = Exp(-k * t), f = (1f - e) / k;
        px = x + vx * f;
        py = y + vy * f + g / k * (t - f);
        pvx = vx * e;
        pvy = vy * e + g / k * (1f - e);
    }

    /// <summary>시안 fly: 바닥에 닿으면 한 번 튕긴 뒤 미끄러진다.</summary>
    internal static void Fly(in Particle p, float t, float floor, out float x, out float y)
    {
        At(p.x, p.y, p.vx, p.vy, p.k, p.g, t, out x, out y, out _, out _);
        if (float.IsNaN(floor) || y <= floor) return;
        float lo = 0f, hi = t;
        for (int i = 0; i < 9; i++)
        {
            float m = (lo + hi) / 2f;
            At(p.x, p.y, p.vx, p.vy, p.k, p.g, m, out _, out float my, out _, out _);
            if (my > floor) hi = m; else lo = m;
        }
        At(p.x, p.y, p.vx, p.vy, p.k, p.g, lo, out float bx, out _, out float bvx, out float bvy);
        At(bx, floor, bvx * .42f, -Abs(bvy) * p.e, p.k * 1.6f, p.g, t - lo, out x, out y, out _, out _);
        if (y > floor) y = floor;
    }

    /// <summary>시안 launch: 입자 하나의 초기 상태. dir·cone은 라디안(y 아래가 +).</summary>
    internal static Particle Launch(in Emitter o, int i)
    {
        var p = new Particle { seed = o.seed, index = i };
        float a = o.dir + (p.R(3) - .5f) * o.cone;
        float sp = Lerp(o.speed0, o.speed1, Pow(p.R(4), 1.5f));
        p.life = Lerp(o.life0, o.life1, p.R(2));
        p.delay = o.delay * p.R(1);
        p.x = o.x + (p.R(6) - .5f) * o.jx;
        p.y = o.y + (p.R(7) - .5f) * o.jy;
        p.vx = Cos(a) * sp;
        p.vy = Sin(a) * sp;
        p.k = o.k * (.7f + .6f * p.R(5));
        p.g = o.g;
        p.e = .22f + .2f * p.R(8);
        return p;
    }

    /// <summary>시안 spark: 백열 불꽃 하나(짧은 꼬리 + 뜨거울 때만 밝은 머리).</summary>
    internal static void Spark(this RailFxCanvas c, in Particle p, float age, float floor, float w, float light, float tail = 15f, float cool = 0f, float warm = 0f) =>
        c.Spark(p, age, floor, w, light, tail, cool, warm, p.R(9), p.R(10));

    /// <summary>불꽃 하나를 색·굵기 난수(r9 · r10)를 직접 줘서 그린다(시안에서 입자마다 난수 규칙이 다른 방울 등).</summary>
    internal static void Spark(this RailFxCanvas c, in Particle p, float age, float floor, float w, float light, float tail, float cool, float warm,
        float r9, float r10)
    {
        float u = age / p.life;
        if (u <= 0f || u >= 1f) return;
        float t = age / 1000f, dt = Min(age, tail * (1f - .45f * u)) / 1000f;
        Fly(p, t, floor, out float x1, out float y1);
        Fly(p, t - dt, floor, out float x0, out float y0);
        float a = (1f - Smooth(.62f, 1f, u)) * light;
        float width = w * (1f - .5f * u) * (.6f + .8f * r10);
        uint color = Pick(TEMP, Min(.999f, warm + u * 1.05f + cool * r9));
        c.Line(x0, y0, x1 + (x1 == x0 && y1 == y0 ? .002f : 0f), y1, width, color, a);
        if (u < .28f) c.Dot(Tint.Hot, x1, y1, width * 3.2f, width * 3.2f, a * (1f - u / .28f) * .75f);
    }

    /// <summary>시안 sparks: 방출 조건 o의 불꽃을 amount 비율만큼 그린다.</summary>
    internal static void Sparks(this RailFxCanvas c, in Emitter o, float ms, float amount, float light)
    {
        int n = Nearest(o.n * amount);
        for (int i = 0; i < n; i++)
        {
            Particle p = Launch(o, i);
            // 불꽃은 바닥에서 낮게 튀고 바닥선을 따라 미끄러진다(떠 있는 점처럼 보이지 않게)
            p.e *= .45f;
            c.Spark(p, ms - p.delay, o.floor, o.w, light, o.tail, o.cool, o.warm);
        }
    }

    /// <summary>시안 fragments: 달아오른 금속 조각(불투명)이 회전하며 떨어지고 바닥에서 튕긴다.</summary>
    internal static void Fragments(this RailFxCanvas c, in Emitter o, float ms, float amount, float light)
    {
        int n = Nearest(o.n * amount);
        if (n == 0) return;
        bool keep = c.Lighter, cap = c.RoundCap;
        for (int i = 0; i < n; i++)
        {
            Particle p = Launch(o, i);
            float age = ms - p.delay, u = age / p.life;
            if (u <= 0f || u >= 1f) continue;
            Fly(p, age / 1000f, o.floor, out float x, out float y);
            float size = o.size * (.55f + .9f * p.R(11)), rot = p.R(12) * TAU + (p.R(13) - .5f) * 24f * (age / 1000f) * (1f - .6f * u);
            c.Save();
            c.Translate(x, y);
            c.Rotate(rot);
            c.Lighter = false;
            c.RoundCap = false;
            float heat = UnitT(age / (p.life * .55f)), solid = 1f - Smooth(.78f, 1f, u);
            shard[0] = -size; shard[1] = -.45f * size; shard[2] = .55f * size; shard[3] = -.62f * size;
            shard[4] = size; shard[5] = .28f * size; shard[6] = -.2f * size; shard[7] = .6f * size;
            c.Polygon(Pick(FRAG, heat), solid, shard);
            // 테두리는 시안이 번짐 없이 직접 긋는다.
            int neon = c.Neon;
            c.Neon = 0;
            for (int e = 0; e < 4; e++)
            {
                int next = (e + 1) % 4;
                c.Line(shard[2 * e], shard[2 * e + 1], shard[2 * next], shard[2 * next + 1], .008f, 0x9ba4ae, solid * .7f);
            }
            c.Neon = neon;
            if (heat < .5f)
            {
                c.Lighter = true;
                c.Dot(Tint.Orange, 0f, 0f, size * 2.2f, size * 2.2f, (1f - heat * 2f) * .55f * light);
            }
            c.Restore();
        }
        c.Lighter = keep;
        c.RoundCap = cap;
    }

    /// <summary>시안 smokes: 연기 덩어리. 초기 분출은 공기 저항으로 금방 멈추고 이후 부력으로 떠오르며 퍼진다.</summary>
    internal static void Smokes(this RailFxCanvas c, in Emitter o, float ms, float amount)
    {
        if (!(o.alpha > .003f) || amount <= 0f) return;
        // every가 있으면 그 간격(ms)으로 until까지 계속 방출한다. 순번마다 시드가 고정이라 시각만으로 같은 그림이 나온다.
        int i0 = 0, i1 = Nearest(o.n * amount) - 1;
        float every = o.every > 0f ? o.every / amount : 0f;
        if (every > 0f)
        {
            i0 = Max(0, FloorToInt((ms - o.life1) / every) - 1);
            i1 = FloorToInt(Min(ms, float.IsNaN(o.until) ? ms : o.until) / every);
        }
        if (i1 < i0) return;
        bool keep = c.Lighter;
        c.Lighter = o.lighter;
        float k = float.IsNaN(o.k) ? 7f : o.k;
        int seedOffset = (int)o.seed;
        for (int i = i0; i <= i1; i++)
        {
            float born = every > 0f ? i * every + (H(o.seed, i, 41) - .5f) * every * .6f : o.delay * H(o.seed, i, 41);
            float age = ms - born, life = Lerp(o.life0, o.life1, H(o.seed, i, 42)), u = age / life;
            if (u <= 0f || u >= 1f) continue;
            float a = o.dir + (H(o.seed, i, 43) - .5f) * o.cone, sp = Lerp(o.speed0, o.speed1, H(o.seed, i, 44)), t = age / 1000f;
            float f = (1f - Exp(-k * t)) / k;
            Vector2 from = o.track != null ? o.track.At(born) : default;
            float x = from.x + o.x + (H(o.seed, i, 46) - .5f) * o.jx + Cos(a) * sp * f + o.wind * t + .12f * Sin(t * 3f + i) * t;
            float y = from.y + o.y + (H(o.seed, i, 47) - .5f) * o.jy + Sin(a) * sp * f - o.rise * (.7f + .6f * H(o.seed, i, 45)) * t * t * .5f - o.lift * t;
            float size = Lerp(o.grow0, o.grow1, Ease(u)) * (.8f + .4f * H(o.seed, i, 48));
            float alpha = o.alpha * Smooth(0f, .1f, u) * (1f - Smooth(.3f, 1f, u)) * (.75f + .5f * H(o.seed, i, 49));
            c.Save();
            c.Translate(x, y);
            c.Rotate(H(o.seed, i, 50) * TAU + (H(o.seed, i, 51) - .5f) * u * 2f);
            c.Tile(i + seedOffset, o.tiles, -size / 2f, -size / 2f, size, size, Min(1f, alpha));
            c.Restore();
        }
        c.Lighter = keep;
    }
}
