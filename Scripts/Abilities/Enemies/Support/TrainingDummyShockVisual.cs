using System.Collections.Generic;
using UnityEngine;

/// <summary>판정 중심에 붙는 방전 표시. 모든 고리, 파편과 번개를 한 메시로 그린다.</summary>
[RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
public sealed class TrainingDummyShockVisual : MonoBehaviour
{
    private const float Tau = 2f * Mathf.PI;
    private const float CoreHeight = 409f / 192f;
    private const int Segments = 112;
    private readonly List<Vector3> vertices = new(4096);
    private readonly List<Color> colors = new(4096);
    private readonly List<int> indices = new(6144);
    private Mesh mesh;
    private MeshRenderer display;
    private uint seed;
    private static readonly Color Amber = new(1.4f, .65f, .09f);
    private static readonly Color Blue = new(.06f, .38f, 1.3f);
    private static readonly Color Cyan = new(.15f, 1.1f, 1.4f);

    private void Begin()
    {
        if (mesh == null)
        {
            mesh = new Mesh { name = "TrainingDummyShock" };
            mesh.MarkDynamic();
            GetComponent<MeshFilter>().sharedMesh = mesh;
            display = GetComponent<MeshRenderer>();
        }
        vertices.Clear();
        colors.Clear();
        indices.Clear();
    }

    private void Draw()
    {
        mesh.Clear(false);
        mesh.SetVertices(vertices);
        mesh.SetColors(colors);
        mesh.SetTriangles(indices, 0);
        display.enabled = true;
    }

    internal void Hide()
    {
        if (display != null) display.enabled = false;
    }

    private void OnDisable() => Hide();

    private void OnDestroy()
    {
        if (mesh != null) Destroy(mesh);
    }

    private static Color Tint(Color rgb, float alpha) { rgb.a = alpha; return rgb; }
    private static Vector2 Dir(float a) => new(Mathf.Sin(a), Mathf.Cos(a));

    private void Vertex(Vector2 point, Color tint)
    {
        vertices.Add(point);
        colors.Add(tint);
    }

    private void Quad(int start)
    {
        indices.Add(start); indices.Add(start + 1); indices.Add(start + 2);
        indices.Add(start + 1); indices.Add(start + 2); indices.Add(start + 3);
    }

    private void Line(Vector2 a, Vector2 b, float width, Color color)
    {
        var normal = Vector2.Perpendicular(b - a).normalized * (width * .5f);
        int start = vertices.Count;
        Vertex(a - normal, color); Vertex(a + normal, color);
        Vertex(b - normal, color); Vertex(b + normal, color);
        Quad(start);
    }

    private void Ring(float inner, float outer, Color a, Color b, float span = 1f, float angle = 0f)
    {
        int count = Mathf.Max(1, Mathf.CeilToInt(Segments * span));
        for (int i = 0; i <= count; i++)
        {
            Vector2 dir = Dir(angle + Tau * (i / (float)count) * span);
            Vertex(dir * inner, a); Vertex(dir * outer, b);
            if (i > 0) Quad(vertices.Count - 4);
        }
    }

    private void Edge(float radius, float width, Color tint, float span = 1f, float angle = 0f)
        => Ring(Mathf.Max(0, radius - width), radius, tint, tint, span, angle);

    internal void Warn(float radius, float progress)
    {
        Begin();
        float t = Time.time;
        Color rim = progress > .79f ? new Color(1.6f, .29f, .035f) : Amber;
        Color hot = new(1, .21f, .025f);
        Ring(0f, radius, Tint(hot, .026f), Tint(hot, .145f));
        Ring(radius - .34f, radius, Tint(rim, .025f), Tint(rim, .32f));
        Edge(radius, .046f, rim);
        Edge(radius - .27f, .016f, Tint(hot, .78f));
        Edge(radius - .125f, .052f, new Color(1.25f, 1.1f, .56f), progress);
        Ring(0, radius * progress, Tint(hot, .025f), Tint(rim, .12f));
        Edge(radius * progress, .034f, Tint(rim, .82f));
        int stripes = Mathf.CeilToInt(Tau * radius / .32f);
        for (int i = 0; i < stripes; i++)
        {
            float a = (i + t * 2f) * Tau / stripes;
            Line(Dir(a) * (radius - .27f), Dir(a + .16f / radius) * radius, .068f, Tint(rim, .4f));
        }
        for (int i = 0; i < 8; i++)
        {
            Vector2 dir = Dir(i * Tau / 8);
            Vector2 p = dir * (radius - .33f - .035f * Mathf.Cos(t * 27));
            Vector2 side = Vector2.Perpendicular(dir) * .13f;
            Line(p - side, p - dir * .18f, .068f, rim);
            Line(p + side, p - dir * .18f, .068f, rim);
            Line(dir * (radius - .08f), dir * (radius + .09f), .04f, Color.white);
        }
        // 원과 바닥이 만나는 지점은 반경을 변경할 때도 같은 원에서 구한다.
        float x = Mathf.Sqrt(Mathf.Max(0f, radius * radius - CoreHeight * CoreHeight));
        Vector2 left = new(-x, -CoreHeight), right = new(x, -CoreHeight);
        Line(left, right, .095f, Tint(hot, .36f));
        Line(left, left + Vector2.right * .6f, .05f, rim);
        Line(right, right + Vector2.left * .6f, .05f, rim);
        for (int i = 0; i < 24; i++)
        {
            float k = Mathf.Repeat(i * .37f + 1.45f * t, 1);
            Vector2 dir = Dir(i * 2.39996f + .32f * t);
            Vector2 p = dir * (.22f + (1 - k) * radius * .62f);
            Line(p, p + dir * .16f, .03f, Tint(rim, Mathf.Sin(k * Mathf.PI)));
        }
        Ring(0f, .46f + progress * .5f, Tint(rim, .7f), Tint(rim, 0f));
        for (int i = 0; i < 3; i++) Edge(.58f, .05f, rim, .25f, t * 4.6f + i * Tau / 3);
        Vector2 top = Vector2.up * (2.04f + .036f * Mathf.Sin(t * 11));
        Vector2 tip = top + Vector2.up * .3f;
        Vector2 low = top - Vector2.up * .24f, sideMark = Vector2.right * .33f;
        Line(low - sideMark, tip, .048f, rim);
        Line(low + sideMark, tip, .048f, rim);
        Line(low - sideMark, low + sideMark, .048f, rim);
        Line(top + Vector2.up * .096f, top - Vector2.up * .06f, .055f, Color.white);
        Line(top - Vector2.up * .11f, top - Vector2.up * .17f, .055f, Color.white);
        Draw();
    }

    private float Sample()
    {
        seed = unchecked(1664525u * seed + 1013904223u);
        return seed * (1f / 4294967296f);
    }

    private void Arc(Vector2 a, Vector2 b, int depth, float fade, bool branch = false)
    {
        if (depth == 0)
        {
            Line(a, b, branch ? .061f : .145f, Tint(Blue, fade * .36f));
            Line(a, b, branch ? .022f : .056f, Tint(Cyan, fade * .82f));
            if (!branch) Line(a, b, .029f, Tint(Color.white, fade));
            return;
        }
        Vector2 middle = Vector2.Lerp(a, b, .37f + Sample() * .26f)
            + Vector2.Perpendicular(b - a) * ((Sample() - .5f) * .53f);
        Arc(a, middle, depth - 1, fade, branch);
        Arc(middle, b, depth - 1, fade, branch);
    }

    internal void Discharge(float radius, float progress)
    {
        Begin();
        float fade = 1f - progress * progress;
        Ring(0, radius, Tint(Blue, fade * .08f), Tint(Blue, fade * .22f));
        Ring(.83f * radius, radius, Tint(Blue, 0), Tint(Cyan, fade * .42f));
        Edge(radius, .06f, Tint(Cyan, fade));
        Edge(radius - .13f, .024f, Tint(Color.white, fade));
        seed = (uint)(4973 + Mathf.FloorToInt(progress * .38f * 28));
        for (int i = 0; i < 13; i++)
        {
            float a = (i + .68f * Sample()) * Tau / 13;
            Vector2 end = Dir(a) * radius;
            Vector2 middle = end * (.34f + .38f * Sample()) + Vector2.Perpendicular(end) * .11f;
            Arc(Vector2.zero, middle, 3, fade);
            Arc(middle, end, 3, fade);
            float angle = a + (.13f + Sample() * .48f) * (i % 2 == 0 ? 1 : -1);
            Arc(middle, Dir(angle) * radius * (.72f + .28f * Sample()), 4, fade, true);
            Arc(end, Dir(a + .28f) * radius * .92f, 4, fade, true);
        }
        Ring(0, 1.56f, Tint(Blue, fade), Tint(Blue, 0));
        Ring(0, .91f, Tint(Color.white, fade), Tint(Color.white, 0));
        seed = 213;
        for (int i = 0; i < 52; i++)
        {
            Vector2 dir = Dir(Sample() * Tau);
            float speed = Sample();
            Vector2 p = dir * ((.2f + Sample() * .72f) * radius + speed * progress * 1.32f);
            Line(p, p + dir * (.045f + speed * .22f * (1 - progress)),
                .015f + speed * .027f, Tint(i % 3 == 0 ? Color.white : Cyan, fade));
        }
        Draw();
    }
}
