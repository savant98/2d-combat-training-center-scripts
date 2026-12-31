using UnityEngine;
using UnityEngine.Rendering.Universal;

/// <summary>
/// 보스가 쏘는 레이저. 검정에서 빨강으로 이어지는 본체 위에, 번짐까지 구워 둔 빛 조각(발사점·가운데·닿은 자리)을 폭에 맞춰 겹친다.
/// 쏘기 전에는 붉은 화살 띠가 앞으로 흐르다가 마지막에 흰빛으로 깜박이고, 쏘는 동안에는 발사점과 닿은 자리에서 네모 불티가 튄다.
/// 화면에 옮기는 일은 DestroyerChaseBeamPass가 후처리 뒤에 한다. 단위는 칸·초·라디안.
/// </summary>
public sealed class DestroyerChaseBeam : MonoBehaviour
{
    /// <summary>셰이더(DestroyerChaseBeam)의 채우는 방식 번호.</summary>
    private enum Shape { Solid = 0, Halo = 1, Tape = 2, Cap = 3, Disc = 4, Start = 5, Middle = 6, End = 7, Spark = 8 }

    // 빛 조각을 구운 크기: 본체 폭, 발사점 뒤·앞과 위아래로 담은 거리
    private const float BakedWidth = 0.85f, BakedBack = 4f, BakedInner = 3f, BakedUp = 4.6f;
    /// <summary>이보다 짧거나 가늘면 그리지 않는다.</summary>
    private const float ShortestLength = 0.05f, ThinnestWidth = 0.03f, WidthTremble = 0.2f;

    // 예고 띠: 반폭, 펼쳐지는 시간, 흐르는 빠르기, 쏘기 직전 깜박이는 시간과 빠르기
    private const float TapeHalf = 0.18f, TapeOpen = 0.2f, TapeSpeed = 3.5f, BlinkTime = 0.2f, BlinkRate = 18f;

    // 불티: 발사점에서 초당 100개, 닿은 자리에서 0.08초마다 100개
    private const int SparkCapacity = 900, HitBurst = 100;
    private const float MuzzleRate = 100f, MuzzleSpread = 1.309f, MuzzleSpeed = 10f, MuzzleSize = 0.5f, MuzzleLife = 0.3f;
    private const float HitInterval = 0.08f, HitSpeed = 20f, HitSize = 0.48f, HitLife = 0.5f, HitGravity = 49f, HitBounce = 0.45f;
    /// <summary>불티 그림의 크기: 한가운데 네모의 배수(둘레의 번짐까지).</summary>
    private const float SparkFrame = 4.8f;

    private struct Spark
    {
        public Vector2 at, velocity;
        public float time;
        public bool hit;
    }

    private static readonly Color32 White = new(255, 255, 255, 255), Red = new(255, 0, 0, 255), Black = new(0, 0, 0, 255);
    private static readonly Rect Whole = new(0, 0, 1, 1);

    private DestroyerChaseSimulation sim;
    private DestroyerChaseBossRig rig;
    private Material material;
    private ChaseMeshBuilder halo, cover, shine;
    private DestroyerChaseBeamPass pass;
    private readonly Spark[] sparks = new Spark[SparkCapacity];
    private int sparkCount;
    private float clock, tape, muzzleDebt, hitWait;
    private uint random = 88172645;

    /// <summary>검증용: 떠 있는 불티 수와 화면에 그린 횟수.</summary>
    public int SparkCount => sparkCount;
    public int RecordedCount => pass != null ? pass.RecordedCount : 0;
    private bool HasPicture => halo.QuadCount + cover.QuadCount + shine.QuadCount > 0;

    public void Configure(DestroyerChaseSimulation simulation, DestroyerChaseBossRig bossRig, Material beamMaterial)
    {
        sim = simulation;
        rig = bossRig;
        material = beamMaterial;
        var bounds = ChaseMeshBuilder.RoomBounds(sim.Course);
        halo = new ChaseMeshBuilder("ChaseBeamHalo", bounds, 4);
        cover = new ChaseMeshBuilder("ChaseBeamCover", bounds, 8);
        shine = new ChaseMeshBuilder("ChaseBeamLight", bounds, SparkCapacity + 8);
    }

    private void OnDestroy()
    {
        halo?.Dispose();
        cover?.Dispose();
        shine?.Dispose();
        pass?.Dispose();
    }

    public void Clear()
    {
        sparkCount = 0;
        muzzleDebt = hitWait = 0f;
        halo?.Clear();
        cover?.Clear();
        shine?.Clear();
    }

    /// <summary>쏘기 시작했다: 닿은 자리의 불티를 바로 낸다.</summary>
    public void Fired() => hitWait = 0f;

    /// <summary>카메라를 그리기 직전에 부른다. 그릴 것이 있을 때만 패스를 넣는다.</summary>
    public void Enqueue(Camera camera, ScriptableRenderer renderer)
    {
        if (shine == null || !HasPicture) return;
        pass ??= new DestroyerChaseBeamPass();
        if (pass.Setup(camera, material, transform.localToWorldMatrix, Filled(halo), Filled(cover), Filled(shine))) renderer.EnqueuePass(pass);
    }

    private static Mesh Filled(ChaseMeshBuilder builder) => builder.QuadCount > 0 ? builder.Mesh : null;

    public void Present(float dt)
    {
        clock += dt;
        tape = Mathf.Repeat(tape + dt * TapeSpeed, 1f);
        MoveSparks(dt);
        halo.Clear();
        cover.Clear();
        shine.Clear();
        ChaseBeam beam = sim.Beam;
        if (beam != null && !rig.Pose.headHidden)
        {
            Vector2 from = rig.Pose.MouthAt((float)DestroyerChaseBoss.BeamReach), to = new((float)beam.EndX, (float)beam.EndY), along = to - from;
            float length = along.magnitude;
            Vector2 forward = length > 1e-4f ? along / length : Vector2.right;
            if (beam.stage == ChaseBeamStage.Warning) DrawTape(from, forward, length, (float)beam.time);
            else DrawBeam(from, forward, length, Tremble(beam));
            if (beam.Firing && dt > 0f) EmitSparks(from, to, (float)beam.angle, dt);
        }
        DrawSparks();
        if (halo.QuadCount > 0) halo.Upload();
        if (cover.QuadCount > 0) cover.Upload();
        if (shine.QuadCount > 0) shine.Upload();
    }

    private float Tremble(ChaseBeam beam)
    {
        float width = (float)beam.width;
        if (!beam.Firing) return width;
        float shake = 0.5f * Mathf.Sin(clock * 31f) + 0.3f * Mathf.Sin(clock * 47.3f + 1f) + 0.2f * Mathf.Sin(clock * 73.1f + 2f);
        return Mathf.Max(0.05f, width + WidthTremble * shake * Mathf.Min(1f, width));
    }

    // ------------------------------------------------------------------ 본체와 예고

    private void DrawBeam(Vector2 from, Vector2 forward, float length, float width)
    {
        if (length < ShortestLength || width <= ThinnestWidth) return;
        var side = new Vector2(-forward.y, forward.x);
        cover.Shape(from, forward * length, side * (width * 0.5f), Black, Red, (int)Shape.Solid, ChaseMeshBuilder.Centered);

        // 조각은 폭과 같은 비율로 커진다. 짧으면 앞뒤 조각을 가운데에서 만나게 자른다.
        float scale = width / BakedWidth, back = BakedBack * scale, full = BakedInner * scale, inner = Mathf.Min(full, length * 0.5f), cut = (back + inner) / (back + full);
        Vector2 up = side * (BakedUp * scale);
        shine.Shape(from - forward * back, forward * (back + inner), up, White, White, (int)Shape.Start, Rect.MinMaxRect(0, 0, cut, 1));
        shine.Shape(from + forward * (length - inner), forward * (inner + back), up, White, White, (int)Shape.End, Rect.MinMaxRect(1 - cut, 0, 1, 1));
        if (length > inner * 2f) shine.Shape(from + forward * inner, forward * (length - inner * 2f), up, White, White, (int)Shape.Middle, Rect.MinMaxRect(0.5f, 0, 0.5f, 1));
    }

    private void DrawTape(Vector2 from, Vector2 forward, float length, float time)
    {
        float open = 1f - Mathf.Pow(1f - Mathf.Clamp01(time / TapeOpen), 3f), half = TapeHalf * open, left = (float)sim.Rules.beamWarn - time;
        bool white = left > 0f && left <= BlinkTime && Mathf.FloorToInt(clock * BlinkRate) % 2 == 0;
        var side = new Vector2(-forward.y, forward.x);
        if (length > ShortestLength && half > 0.001f)
        {
            Color32 glow = white ? new Color32(255, 236, 220, 158) : new Color32(255, 30, 16, 92);
            halo.Shape(from, forward * length, side * (half * 5f), glow, glow, (int)Shape.Halo, ChaseMeshBuilder.Centered);
            Color32 color = white ? White : Red;
            cover.Shape(from, forward * length, side * half, color, color, (int)Shape.Tape, Rect.MinMaxRect(-tape, -1, length - tape, 1));
        }
        DrawCap(from + forward * length, 0.575f * open * (1f + 0.25f * Mathf.Sin(clock * 8f)) * 0.6f, open);
        DrawCap(from, 0.5f * open * 0.6f, open);
    }

    private void DrawCap(Vector2 at, float radius, float alpha)
    {
        if (radius <= 0.001f) return;
        Color32 color = ChaseMeshBuilder.Fade(White, alpha);
        Square(shine, at, radius * 3.4f, color, Shape.Cap, ChaseMeshBuilder.Centered);
        Square(cover, at, radius, White, Shape.Disc, ChaseMeshBuilder.Centered);
    }

    private static void Square(ChaseMeshBuilder mesh, Vector2 center, float half, Color32 color, Shape shape, Rect uv) =>
        mesh.Shape(center - new Vector2(half, 0), new Vector2(half * 2f, 0), new Vector2(0, half), color, color, (int)shape, uv);

    // ------------------------------------------------------------------ 불티

    private float Random01()
    {
        random ^= random << 13;
        random ^= random >> 17;
        random ^= random << 5;
        return random / 4294967296f;
    }

    private void Emit(Vector2 at, float angle, float speed, bool hit)
    {
        if (sparkCount == SparkCapacity) return;
        sparks[sparkCount++] = new Spark { at = at, velocity = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * speed, hit = hit };
    }

    private void EmitSparks(Vector2 from, Vector2 to, float angle, float dt)
    {
        for (muzzleDebt += dt * MuzzleRate; muzzleDebt >= 1f; muzzleDebt--) Emit(from, angle + (Random01() * 2f - 1f) * MuzzleSpread, MuzzleSpeed, false);
        hitWait -= dt;
        if (hitWait > 0f) return;
        hitWait = Mathf.Max(0f, hitWait + HitInterval);
        Vector2 at = to - new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * 0.3f;
        for (int i = 0; i < HitBurst; i++)
        {
            float a = Random01() * Mathf.PI * 2f;
            Emit(at + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * (0.4f * Random01()), a, HitSpeed, true);
        }
    }

    private void MoveSparks(float dt)
    {
        if (dt <= 0f) return;
        for (int i = sparkCount - 1; i >= 0; i--)
        {
            ref Spark spark = ref sparks[i];
            spark.time += dt;
            if (spark.time >= (spark.hit ? HitLife : MuzzleLife))
            {
                sparks[i] = sparks[--sparkCount];
                continue;
            }
            if (spark.hit) spark.velocity.y -= HitGravity * dt;
            Vector2 next = spark.at + spark.velocity * dt;
            if (!spark.hit || !Blocked(next.x, next.y)) spark.at = next;
            else if (Blocked(spark.at.x, next.y)) spark.velocity.y *= -HitBounce;      // 바닥·천장에 튄다
            else spark.velocity.x *= -HitBounce;
        }
    }

    private bool Blocked(float x, float y) => sim.Grid.Blocks(Mathf.FloorToInt(x), Mathf.FloorToInt(y));

    private void DrawSparks()
    {
        for (int i = 0; i < sparkCount; i++)
        {
            ref Spark spark = ref sparks[i];
            float size;
            if (spark.hit)
            {
                // 튀는 순간 가장 크고 곧 작아진다.
                float t = spark.time / HitLife;
                size = HitSize * (t < 0.093f ? Mathf.Lerp(1f, 0.3165f, t / 0.093f) : 0.3165f * (1f - (t - 0.093f) / 0.907f));
            }
            else size = MuzzleSize * (1f - spark.time / MuzzleLife);
            float half = size * SparkFrame * 0.5f;
            if (half > 0.012f) Square(shine, spark.at, half, White, Shape.Spark, Whole);
        }
    }
}
