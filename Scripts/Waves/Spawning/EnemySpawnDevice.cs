using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using static UnityEngine.Mathf;

// 장치 한 대를 한 메시로 그린다. 본체의 Sprite·재질·애니메이션에는 손대지 않는다.
internal sealed partial class EnemySpawnDevice
{
    // 시안과 동일한 월드 배율이다. 원점은 본체 하단 중앙, 양의 Y는 위쪽이다.
    internal const float Units = 57f;
    private static readonly Color Ink = Metal(0x0a101a), Dark = Metal(0x192330), Steel = Metal(0x495663),
        Rim = Metal(0x8799a9), Blue = new(.04f, .42f, 1.6f, 0), Cyan = new(.24f, 1.6f, 2.5f, 0),
        Ice = new(1.5f, 2.3f, 2.8f, 0), Red = new(2.7f, .012f, .085f, 0), Hot = new(3.6f, 1.1f, 1.2f, 0);
    private static Color Metal(int rgb) =>
        new Color((rgb >> 16) / 255f, (rgb >> 8 & 255) / 255f, (rgb & 255) / 255f).linear;

    // 프레임마다 메인 스레드에서 그린 직후 업로드한다. 풀에 대기 중인 적마다 버퍼를 보관하지 않는다.
    private static readonly List<Vector3> Vertices = new(2048);
    private static readonly List<Vector2> UVs = new(2048);
    private static readonly List<Color> Colors = new(2048);
    private static readonly List<int> Indices = new(3072);
    private readonly Mesh mesh;
    private readonly MeshRenderer renderer;
    private Vector2 origin, right, up;
    private float opacity;

    internal EnemySpawnDevice(Transform root, int layer, int order)
    {
        var go = new GameObject("EnemySpawnDevice") { layer = root.gameObject.layer };
        go.transform.SetParent(root, false);
        mesh = new Mesh { name = "EnemySpawnDevice" };
        mesh.MarkDynamic();
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        renderer = go.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = Resources.Load<Material>("Enemies/EnemySpawnDevice");
        renderer.sortingLayerID = layer;
        renderer.sortingOrder = order;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        renderer.lightProbeUsage = LightProbeUsage.Off;
        renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
    }

    internal void Begin(Vector3 foot)
    {
        var tr = renderer.transform;
        tr.position = foot;
        Vector3 scale = tr.parent.lossyScale;
        tr.localScale = new Vector3(1f / (scale.x * Units), 1f / (scale.y * Units), 1f);
        Vertices.Clear();
        Colors.Clear();
        UVs.Clear();
        Indices.Clear();
        Frame();
    }

    internal void Upload()
    {
        mesh.Clear();
        mesh.SetVertices(Vertices);
        mesh.SetUVs(0, UVs);
        mesh.SetColors(Colors);
        mesh.SetTriangles(Indices, 0);
        renderer.enabled = true;
    }

    internal void Hide() => renderer.enabled = false;
    internal void Dispose() => Object.Destroy(mesh);

    private static float Ramp(float t, float a, float b) => InverseLerp(a, b, t);
    private static float Ease(float t, float a, float b) => SmoothStep(0, 1, Ramp(t, a, b));
    private static float Noise(int seed) => Repeat(Sin(seed * 75.21f + 11.7f) * 7423.13f, 1);
    private static Vector2 Polar(float r, float angle) => new(r * Cos(angle), r * Sin(angle));

    private void Frame(float x = 0, float y = 0, float side = 1, float angle = 0, float alpha = 1)
    {
        origin = new Vector2(x, y);
        right = new Vector2(side * Cos(angle), Sin(angle));
        up = new Vector2(-side * Sin(angle), Cos(angle));
        opacity = alpha;
    }

    private void Vertex(Vector2 p, Color c, float u = 0, float v = 0)
    {
        Vertices.Add(origin + right * p.x + up * p.y);
        Colors.Add(c * opacity);
        UVs.Add(new Vector2(u, v));
    }

    private void Quad(Vector2 a, Vector2 b, Vector2 c, Vector2 d, Color color, bool glow = false)
    {
        int n = Vertices.Count;
        float r = glow ? 1 : 0;
        Vertex(a, color, -r, -r);
        Vertex(b, color, r, -r);
        Vertex(c, color, r, r);
        Vertex(d, color, -r, r);
        Indices.Add(n); Indices.Add(n + 1); Indices.Add(n + 2);
        Indices.Add(n); Indices.Add(n + 2); Indices.Add(n + 3);
    }

    private void Box(float x, float y, float w, float h, Color color)
    {
        float a = w * .5f, b = h * .5f;
        Quad(new(x - a, y - b), new(x + a, y - b), new(x + a, y + b), new(x - a, y + b), color);
    }

    private void Glow(float x, float y, float rx, float ry, Color color)
    {
        Quad(new(x - rx, y - ry), new(x + rx, y - ry), new(x + rx, y + ry), new(x - rx, y + ry), color, true);
    }

    private void Line(float x, float y, float endX, float endY, float width, Color color)
    {
        Vector2 a = new(x, y), b = new(endX, endY);
        var d = new Vector2(y - endY, endX - x).normalized * (.5f * width);
        Quad(a - d, b - d, b + d, a + d, color);
    }

    private void Plate(float x, float y, float w, float h, float cut, Color c)
    {
        float a = w * .5f, b = h * .5f;
        Box(x, y, w, h - cut * 2, c);
        Quad(new(x - a, y + b - cut), new(x + a, y + b - cut),
            new(x + a - cut, y + b), new(x - a + cut, y + b), c);
        Quad(new(x - a, y - b + cut), new(x + a, y - b + cut),
            new(x + a - cut, y - b), new(x - a + cut, y - b), c);
    }

    private void Ring(float x, float y, float rx, float ry, float width, Color c, int steps = 32)
    {
        Vector2 a = new(x + rx, y), b = new(x + Max(0, rx - width), y);
        for (int i = 1; i <= steps; i++)
        {
            float angle = 2 * PI * i / steps, u = Cos(angle), v = Sin(angle);
            Vector2 outer = new(x + u * rx, y + v * ry);
            Vector2 inner = new(x + u * Max(0, rx - width), y + v * Max(0, ry - width));
            Quad(a, outer, inner, b, c);
            a = outer;
            b = inner;
        }
    }

    private void Gear(float x, float y, float radius, float spin, Color light)
    {
        Ring(x, y, radius, radius, radius, Ink, 12);
        for (int i = 0; i < 8; i++)
        {
            Vector2 d = Polar(radius, spin + i * PI / 4);
            Line(x + d.x * .68f, y + d.y * .68f, x + d.x, y + d.y, radius * .35f, Rim);
        }
        Ring(x, y, radius * .68f, radius * .68f, 1.7f, light, 12);
        Ring(x, y, radius * .36f, radius * .36f, 2.1f, Rim, 8);
    }

    private void Sparks(float age, float x, float y, float range, int count, Color color, float gravity)
    {
        if (age < 0 || age >= .65f) return;
        for (int i = 0; i < count; i++)
        {
            float p = age / (.24f + .41f * Noise(i + 30));
            if (p >= 1) continue;
            var d = Polar(1, Noise(i) * 2 * PI);
            var a = new Vector2(x, y) + d * (range * (.25f + .75f * Noise(i + 22)) * p * (2 - p));
            a.y -= gravity * p * p;
            var b = a - d * (12 * (1 - p));
            Line(a.x, a.y, b.x, b.y + gravity * p * .1f, 1 + 1.6f * Noise(i + 3), color * (1 - p));
        }
    }

    private void Pulse(float age, float y, Color color)
    {
        if (age < 0 || age >= .46f) return;
        float fade = 1 - age / .46f, r = 120 * (1 - fade * fade * fade);
        color *= fade * fade;
        Ring(0, y, r, r, 4 * fade, color);
        Glow(0, y, 165, 94, color * .55f);
        Glow(0, y, 232, 9, color * 1.3f);
        Glow(0, y, 85, 24, Ice * (fade * fade));
    }
}
