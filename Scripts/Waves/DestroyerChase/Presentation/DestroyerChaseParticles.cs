using UnityEngine;

/// <summary>추격전의 파편·먼지·불꽃. 개체를 만들지 않고 배열로만 움직여, 지형이 한꺼번에 부서져도 부담이 일정하다.</summary>
public sealed class DestroyerChaseParticles
{
    private const int Capacity = 760;
    private const float HotTime = 0.35f;

    private enum Kind : byte { Shard, Dust, Spark }

    private struct Particle
    {
        public Kind kind;
        /// <summary>Player 앞에 그린다 / 레이저에 달궈졌다.</summary>
        public bool front, hot;
        public float x, y, vx, vy, width, height, angle, spin, grow, alpha, time, life, gravity, drag, bounce;
        public Color32 color, edge;
    }

    private readonly Particle[] items = new Particle[Capacity];
    private readonly DestroyerChaseGrid grid;
    private readonly DestroyerChaseTheme[] rowThemes;
    private int count, oldest;
    private uint random = 2463534242;

    public DestroyerChaseParticles(DestroyerChaseGrid grid, DestroyerChaseTheme[] rowThemes)
    {
        this.grid = grid;
        this.rowThemes = rowThemes;
    }

    public int Count => count;
    public void Clear() => count = oldest = 0;

    /// <summary>0~1.</summary>
    public float Random01()
    {
        random ^= random << 13;
        random ^= random >> 17;
        random ^= random << 5;
        return random / 4294967296f;
    }

    /// <summary>−1~1.</summary>
    public float Random11() => Random01() * 2f - 1f;

    public DestroyerChaseTheme ThemeAt(float y) => rowThemes[Mathf.Clamp(Mathf.FloorToInt(y), 0, rowThemes.Length - 1)];

    private void Add(in Particle particle)
    {
        if (count < Capacity) items[count++] = particle;
        else
        {
            oldest = (oldest + 1) % Capacity;
            items[oldest] = particle;
        }
    }

    // ------------------------------------------------------------------ 내기

    public void Dust(float x, float y, int amount, float spread, float alpha, float up = 0.6f)
    {
        Color32 color = ThemeAt(y).dust;
        for (int i = 0; i < amount; i++)
            Add(new Particle
            {
                kind = Kind.Dust, x = x + Random11() * spread, y = y + Random11() * spread * 0.6f, vx = Random11() * 2.2f, vy = up * Random01() * 2f,
                width = 0.35f + Random01() * 0.7f, grow = 0.9f + Random01(), alpha = alpha, life = 0.55f + Random01() * 0.7f,
                color = color, drag = 2.2f, gravity = -0.4f, front = Random01() < 0.35f,
            });
    }

    /// <summary>방향과 빠르기를 정한 연기·증기 한 덩어리.</summary>
    public void Puff(Vector2 at, Vector2 velocity, float size, float grow, float alpha, float life, float drag, float rise, Color32 color) =>
        Add(new Particle
        {
            kind = Kind.Dust, x = at.x, y = at.y, vx = velocity.x, vy = velocity.y, width = size, grow = grow, alpha = alpha, life = life,
            color = color, drag = drag, gravity = -rise, front = true,
        });

    public void Sparks(float x, float y, int amount, float speed)
    {
        for (int i = 0; i < amount; i++) Spark(x, y, Random01() * Mathf.PI * 2f, speed);
    }

    public void Sparks(float x, float y, int amount, float speed, float angle, float spread)
    {
        for (int i = 0; i < amount; i++) Spark(x, y, angle + Random11() * spread, speed);
    }

    private void Spark(float x, float y, float angle, float speed)
    {
        float v = speed * (0.4f + Random01() * 0.8f);
        Add(new Particle { kind = Kind.Spark, x = x, y = y, vx = Mathf.Cos(angle) * v, vy = Mathf.Sin(angle) * v, life = 0.22f + Random01() * 0.35f, gravity = 22f, drag = 0.6f, front = true });
    }

    /// <summary>입 앞으로 빨려 드는 불꽃.</summary>
    public void Gather(Vector2 from, Vector2 to, float rate, float life) =>
        Add(new Particle { kind = Kind.Spark, x = from.x, y = from.y, vx = (to.x - from.x) * rate, vy = (to.y - from.y) * rate, life = life, front = true });

    public void Shard(float x, float y, byte code, ChaseBreakCause cause, float vx, float vy)
    {
        DestroyerChaseTheme theme = ThemeAt(y);
        ChaseCellSkin skin = ChaseCell.Skin(code);
        Color32 fill = DestroyerChaseTheme.Rgb(0x191d24), edge = Dim(theme.line, 0.5f);
        if (skin == ChaseCellSkin.Rubble)
        {
            fill = DestroyerChaseTheme.Rgb(0x2a231f);
            edge = Dim(DestroyerChasePalette.RubbleEdge, 0.6f);
        }
        else if (skin == ChaseCellSkin.Plank) edge = Dim(DestroyerChasePalette.PlankEdge, 0.7f);
        else if (skin == ChaseCellSkin.Glass) edge = Dim(DestroyerChasePalette.GlassEdge, 0.8f);
        bool platform = ChaseCell.Kind(code) == ChaseCellKind.Platform;
        Add(new Particle
        {
            kind = Kind.Shard, x = x + Random11() * 0.35f, y = y + Random11() * 0.35f, vx = vx + Random11() * 4.5f, vy = vy + Random11() * 3.5f,
            width = 0.2f + Random01() * 0.28f, height = platform ? 0.16f : 0.18f + Random01() * 0.24f, angle = Random01() * Mathf.PI * 2f, spin = Random11() * 11f,
            life = cause == ChaseBreakCause.Crumble ? 1.2f : 1f + Random01() * 1.1f, gravity = 34f, drag = 0.5f, bounce = 0.3f,
            hot = cause == ChaseBreakCause.Laser, front = Random01() < 0.55f, color = fill, edge = edge,
        });
    }

    /// <summary>진동에 떨어지는 부스러기.</summary>
    public void Crumb(float x, float y)
    {
        float s = 0.12f + Random01() * 0.16f;
        Add(new Particle
        {
            kind = Kind.Shard, x = x, y = y, vx = Random11(), vy = -1f, width = s * 1.3f, height = s, angle = Random01() * Mathf.PI * 2f, spin = Random11() * 8f,
            life = 1.3f, gravity = 28f, drag = 0.2f, bounce = 0.25f, color = DestroyerChaseTheme.Rgb(0x191d24), edge = Dim(ThemeAt(y).line, 0.4f),
        });
    }

    private static Color32 Dim(Color32 c, float k) => new Color32((byte)(c.r * k), (byte)(c.g * k), (byte)(c.b * k), 255);

    // ------------------------------------------------------------------ 움직이고 그리기

    public void Update(float dt)
    {
        if (dt <= 0f) return;
        for (int i = count - 1; i >= 0; i--)
        {
            ref Particle p = ref items[i];
            p.time += dt;
            if (p.time >= p.life)
            {
                items[i] = items[--count];
                continue;
            }
            float slow = Mathf.Exp(-p.drag * dt);
            p.vx *= slow;
            p.vy = p.vy * slow - p.gravity * dt;
            float next = p.y + p.vy * dt;
            p.x += p.vx * dt;
            if (p.kind != Kind.Shard)
            {
                p.y = next;
                continue;
            }
            p.angle += p.spin * dt;
            int column = Mathf.FloorToInt(p.x);
            float half = p.height * 0.4f;
            if (p.vy >= 0f || grid.IsEmpty(column, Mathf.FloorToInt(next - half)) || !grid.IsEmpty(column, Mathf.FloorToInt(p.y - half)))
            {
                p.y = next;
                continue;
            }
            // 바닥에 튄다.
            p.vy = -p.vy * p.bounce;
            p.vx *= 0.6f;
            p.spin *= 0.5f;
            if (Mathf.Abs(p.vy) < 1.2f) p.vy = p.vx = p.spin = p.gravity = 0f;
        }
    }

    public void Draw(ChaseMeshBuilder mesh, bool front, Rect view)
    {
        for (int i = 0; i < count; i++)
        {
            ref Particle p = ref items[i];
            if (p.front != front || p.x < view.xMin || p.x > view.xMax || p.y < view.yMin || p.y > view.yMax) continue;
            float left = 1f - p.time / p.life;
            var at = new Vector2(p.x, p.y);
            switch (p.kind)
            {
                case Kind.Shard:
                    float alpha = Mathf.Min(1f, left * 3f);
                    mesh.Tile(at, p.width, p.height, p.angle, ChaseMeshBuilder.Fade(p.edge, alpha));
                    mesh.Tile(at, p.width - 0.07f, p.height - 0.07f, p.angle, ChaseMeshBuilder.Fade(p.color, alpha));
                    if (p.hot && p.time < HotTime) mesh.Tile(at, p.width, p.height, p.angle, ChaseMeshBuilder.Fade(new Color32(255, 120, 50, 255), 0.45f * (1f - p.time / HotTime)), true);
                    break;
                case Kind.Dust:
                    mesh.Disc(at, p.width + p.time * p.grow, ChaseMeshBuilder.Fade(p.color, left * p.alpha), ChaseMeshBuilder.Fill.Dust, false);
                    break;
                default:
                    mesh.Line(at, at - new Vector2(p.vx, p.vy) * 0.022f, 0.045f, new Color32(255, (byte)(150 + 80 * left), 90, (byte)(left * 216f)), true);
                    break;
            }
        }
    }
}
