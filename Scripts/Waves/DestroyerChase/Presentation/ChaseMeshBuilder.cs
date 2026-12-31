using System;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

/// <summary>
/// 추격전의 지형·배경·효과를 그리는 Mesh 하나. 사각형을 모아 한 번에 올리며, 재질 하나(DestroyerChaseEffect)로 모두 그린다.
/// 색은 sRGB 값 그대로 적고, 빛처럼 더할지(additive) 덮을지는 사각형마다 정한다. 배열은 자라기만 하고 다시 쓰므로 매 프레임 새로 만들지 않는다.
/// </summary>
public sealed class ChaseMeshBuilder : IDisposable
{
    /// <summary>사각형 안쪽을 채우는 방식. 셰이더의 번호와 같다.</summary>
    public enum Fill
    {
        Solid = 0,
        /// <summary>가운데가 밝고 가장자리로 갈수록 옅어지는 원.</summary>
        Glow = 1,
        /// <summary>가장자리를 다듬은 띠.</summary>
        Strip = 2,
        /// <summary>가장자리를 다듬은 꽉 찬 원.</summary>
        Dot = 3,
        /// <summary>먼지 덩어리.</summary>
        Dust = 4,
        /// <summary>양 가장자리만 옅은 넓은 띠.</summary>
        Band = 5,
        /// <summary>한 칸마다 옅은 줄이 있는 더미 블록(uv = 칸 좌표).</summary>
        Block = 6,
    }

    private const int AdditiveOffset = 8;

    [StructLayout(LayoutKind.Sequential)]
    private struct Vertex
    {
        public Vector3 position;
        public Color32 color;
        /// <summary>x·y 사각형 안의 자리, z 종류, w 밝기 배율.</summary>
        public Vector4 shape;
    }

    private static readonly VertexAttributeDescriptor[] Layout =
    {
        new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3),
        new VertexAttributeDescriptor(VertexAttribute.Color, VertexAttributeFormat.UNorm8, 4),
        new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.Float32, 4),
    };
    private const MeshUpdateFlags Quiet = MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices | MeshUpdateFlags.DontResetBoneBounds;

    private Vertex[] vertices;
    private int count, meshCapacity;
    private readonly Bounds bounds;

    public ChaseMeshBuilder(string name, Bounds bounds, int quads = 64)
    {
        this.bounds = bounds;
        vertices = new Vertex[Math.Max(4, quads * 4)];
        Mesh = new Mesh { name = name, hideFlags = HideFlags.DontSave, bounds = bounds };
        Mesh.MarkDynamic();
    }

    public Mesh Mesh { get; }
    public int QuadCount => count / 4;

    public void Dispose()
    {
        if (Mesh == null) return;
        if (Application.isPlaying) Object.Destroy(Mesh);
        else Object.DestroyImmediate(Mesh);
    }

    public void Clear() => count = 0;

    // ------------------------------------------------------------------ 사각형

    private void Add(Vector2 position, Color32 color, float u, float v, float kind, float gain)
    {
        vertices[count++] = new Vertex { position = position, color = color, shape = new Vector4(u, v, kind, gain) };
    }

    private void Reserve()
    {
        if (count + 4 > vertices.Length) Array.Resize(ref vertices, vertices.Length * 2);
    }

    /// <summary>네 꼭짓점(a→b가 u, a→d가 v)으로 된 사각형.</summary>
    public void Quad(Vector2 a, Vector2 b, Vector2 c, Vector2 d, Color32 ab, Color32 cd, Fill fill, bool additive, Rect uv, float gain = 1f)
    {
        Reserve();
        float kind = (int)fill + (additive ? AdditiveOffset : 0);
        Add(a, ab, uv.xMin, uv.yMin, kind, gain);
        Add(b, ab, uv.xMax, uv.yMin, kind, gain);
        Add(c, cd, uv.xMax, uv.yMax, kind, gain);
        Add(d, cd, uv.xMin, uv.yMax, kind, gain);
    }

    /// <summary>가운데가 (0, 0)이고 가장자리가 ±1인 uv.</summary>
    public static readonly Rect Centered = Rect.MinMaxRect(-1, -1, 1, 1);

    /// <summary>다른 셰이더(레이저)가 정한 방식으로 채우는 사각형. from에서 along쪽으로 뻗고, 앞뒤 색이 다를 수 있다.</summary>
    public void Shape(Vector2 from, Vector2 along, Vector2 side, Color32 start, Color32 end, int kind, Rect uv)
    {
        Reserve();
        Add(from - side, start, uv.xMin, uv.yMin, kind, 1);
        Add(from + along - side, end, uv.xMax, uv.yMin, kind, 1);
        Add(from + along + side, end, uv.xMax, uv.yMax, kind, 1);
        Add(from + side, start, uv.xMin, uv.yMax, kind, 1);
    }

    public void Box(float x, float y, float width, float height, Color32 color, Fill fill = Fill.Solid, bool additive = false, float gain = 1f) =>
        Quad(new Vector2(x, y), new Vector2(x + width, y), new Vector2(x + width, y + height), new Vector2(x, y + height), color, color, fill, additive, Centered, gain);

    /// <summary>칸 좌표를 uv로 쓰는 더미 블록.</summary>
    public void Block(float x, float y, float width, float height, Color32 color, float cell = 1f) =>
        Quad(new Vector2(x, y), new Vector2(x + width, y), new Vector2(x + width, y + height), new Vector2(x, y + height), color, color, Fill.Block, false,
            Rect.MinMaxRect(x / cell, y / cell, (x + width) / cell, (y + height) / cell));

    /// <summary>위아래 색이 다른 면.</summary>
    public void Gradient(float x, float y, float width, float height, Color32 bottom, Color32 top) =>
        Quad(new Vector2(x, y), new Vector2(x + width, y), new Vector2(x + width, y + height), new Vector2(x, y + height), bottom, top, Fill.Solid, false, Centered);

    public void Disc(Vector2 center, float radius, Color32 color, Fill fill, bool additive, float gain = 1f)
    {
        if (color.a == 0 || radius <= 0f) return;
        Quad(center + new Vector2(-radius, -radius), center + new Vector2(radius, -radius), center + new Vector2(radius, radius), center + new Vector2(-radius, radius),
            color, color, fill, additive, Centered, gain);
    }

    /// <summary>가운데에서 본 볼록한 다각형. 점은 도는 차례대로 놓는다.</summary>
    public void Polygon(Vector2 center, Vector2[] points, int count, Color32 color)
    {
        for (int i = 0; i < count; i += 2)
            Quad(center, points[i], points[(i + 1) % count], points[i + 1 < count ? (i + 2) % count : 0], color, color, Fill.Solid, false, Centered);
    }

    /// <summary>다각형의 둘레.</summary>
    public void Outline(Vector2[] points, int count, float width, Color32 color)
    {
        for (int i = 0; i < count; i++) Line(points[i], points[(i + 1) % count], width, color, false);
    }

    /// <summary>돌아간 사각형(파편).</summary>
    public void Tile(Vector2 center, float width, float height, float angle, Color32 color, bool additive = false)
    {
        float c = Mathf.Cos(angle), s = Mathf.Sin(angle);
        var u = new Vector2(c, s) * (width * 0.5f);
        var v = new Vector2(-s, c) * (height * 0.5f);
        Quad(center - u - v, center + u - v, center + u + v, center - u + v, color, color, Fill.Solid, additive, Centered);
    }

    /// <summary>두 점을 잇는 띠.</summary>
    public void Line(Vector2 from, Vector2 to, float width, Color32 color, bool additive, Fill fill = Fill.Strip, float gain = 1f)
    {
        Vector2 along = to - from;
        float length = along.magnitude;
        if (length < 1e-4f || color.a == 0) return;
        var side = new Vector2(-along.y, along.x) * (width * 0.5f / length);
        Quad(from - side, to - side, to + side, from + side, color, color, fill, additive, Centered, gain);
    }

    /// <summary>끝으로 갈수록 사라지는 띠.</summary>
    public void Streak(Vector2 head, Vector2 tail, float width, Color32 color, bool additive)
    {
        Vector2 along = tail - head;
        float length = along.magnitude;
        if (length < 1e-4f) return;
        var side = new Vector2(-along.y, along.x) * (width * 0.5f / length);
        var clear = new Color32(color.r, color.g, color.b, 0);
        Reserve();
        float kind = (int)Fill.Strip + (additive ? AdditiveOffset : 0);
        Add(head - side, color, -1, -1, kind, 1);
        Add(tail - side, clear, 1, -1, kind, 1);
        Add(tail + side, clear, 1, 1, kind, 1);
        Add(head + side, color, -1, 1, kind, 1);
    }

    /// <summary>끊어진 띠.</summary>
    public void Dashes(Vector2 from, Vector2 to, float width, float dash, float gap, float offset, Color32 color, bool additive)
    {
        float length = Vector2.Distance(from, to), period = dash + gap;
        if (length < 1e-4f || period <= 0f) return;
        Vector2 u = (to - from) / length;
        for (float at = Mathf.Repeat(offset, period) - period; at < length; at += period)
        {
            float a = Mathf.Max(0f, at), b = Mathf.Min(length, at + dash);
            if (b > a) Line(from + u * a, from + u * b, width, color, additive);
        }
    }

    /// <summary>둥근 띠. 양 끝으로 갈수록 옅어지게 하려면 fade를 준다.</summary>
    public void Arc(Vector2 center, float radiusX, float radiusY, float from, float to, float width, Color32 color, bool additive, float fade = 0f, int steps = 28)
    {
        if (color.a == 0) return;
        Vector2 Point(float angle, float grow) => center + new Vector2(Mathf.Cos(angle) * (radiusX + grow), Mathf.Sin(angle) * (radiusY + grow));
        Color32 Faded(float t)
        {
            float k = fade > 0f ? Mathf.Clamp01(Mathf.Min(t, 1f - t) / fade) : 1f;
            return new Color32(color.r, color.g, color.b, (byte)(color.a * k));
        }
        float kind = (int)Fill.Strip + (additive ? AdditiveOffset : 0), half = width * 0.5f;
        for (int i = 0; i < steps; i++)
        {
            float t0 = i / (float)steps, t1 = (i + 1) / (float)steps, a0 = Mathf.Lerp(from, to, t0), a1 = Mathf.Lerp(from, to, t1);
            Color32 c0 = Faded(t0), c1 = Faded(t1);
            Reserve();
            Add(Point(a0, -half), c0, 0, -1, kind, 1);
            Add(Point(a1, -half), c1, 0, -1, kind, 1);
            Add(Point(a1, half), c1, 0, 1, kind, 1);
            Add(Point(a0, half), c0, 0, 1, kind, 1);
        }
    }

    /// <summary>진행 방향을 가리키는 꺾쇠.</summary>
    public void Chevron(Vector2 center, float angle, float size, Color32 color, bool additive = false)
    {
        float c = Mathf.Cos(angle), s = Mathf.Sin(angle);
        Vector2 At(float x, float y) => center + new Vector2(x * c - y * s, x * s + y * c) * size;
        Vector2 tip = At(0.24f, 0f);
        Line(At(-0.28f, 0.46f), tip, size * 0.17f, color, additive);
        Line(tip, At(-0.28f, -0.46f), size * 0.17f, color, additive);
    }

    // ------------------------------------------------------------------ 올리기

    /// <summary>모은 사각형을 Mesh에 올린다. 꼭짓점 배열이 자란 때에만 버퍼를 새로 잡는다.</summary>
    public void Upload()
    {
        if (count > meshCapacity)
        {
            meshCapacity = vertices.Length;
            Mesh.SetVertexBufferParams(meshCapacity, Layout);
            int quads = meshCapacity / 4;
            var indices = new uint[quads * 6];
            for (int q = 0; q < quads; q++)
            {
                uint v = (uint)(q * 4);
                int i = q * 6;
                indices[i] = v;
                indices[i + 1] = v + 2;
                indices[i + 2] = v + 1;
                indices[i + 3] = v;
                indices[i + 4] = v + 3;
                indices[i + 5] = v + 2;
            }
            Mesh.SetIndexBufferParams(indices.Length, IndexFormat.UInt32);
            Mesh.SetIndexBufferData(indices, 0, 0, indices.Length, Quiet);
        }
        if (count > 0) Mesh.SetVertexBufferData(vertices, 0, 0, count, 0, Quiet);
        Mesh.subMeshCount = 1;
        Mesh.SetSubMesh(0, new SubMeshDescriptor(0, count / 4 * 6) { bounds = bounds, vertexCount = count }, Quiet);
        Mesh.bounds = bounds;
    }

    /// <summary>방 전체를 넉넉히 덮는 범위. 매 프레임 다시 채우는 Mesh가 화면 밖으로 여겨져 사라지지 않게 한다.</summary>
    public static Bounds RoomBounds(DestroyerChaseCourse course) =>
        new Bounds(new Vector3(course.width * 0.5f, course.height * 0.5f), new Vector3(course.width * 2, course.height * 2, 1));

    public static Color32 Fade(Color32 color, float alpha) => new Color32(color.r, color.g, color.b, (byte)(Mathf.Clamp01(alpha) * 255f + 0.5f));

    /// <summary>이 Mesh를 그리는 개체를 만든다.</summary>
    public MeshRenderer CreateRenderer(string name, Transform parent, Material material, int sortingLayerId, int sortingOrder, int layer = 0)
    {
        var node = new GameObject(name) { layer = layer };
        node.transform.SetParent(parent, false);
        node.AddComponent<MeshFilter>().sharedMesh = Mesh;
        var renderer = node.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = material;
        renderer.sortingLayerID = sortingLayerId;
        renderer.sortingOrder = sortingOrder;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        renderer.lightProbeUsage = LightProbeUsage.Off;
        renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
        return renderer;
    }
}
