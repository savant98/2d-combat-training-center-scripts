using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using static UnityEngine.Mathf;

// 검 이펙트 앞뒤에 플레이어 원본의 톱니·허브·코어 재질을 끼워 같은 HDR 화면에 그린다.
// 시안 좌표는 발밑, 플레이어의 Transform은 몸체 중심이 원점이다.
internal sealed class SwordGearChargeCanvas
{
    private const int Width = 12, Height = 7, Pixels = 128;
    internal const float CenterY = .78f;
    private static readonly int IntensityId = Shader.PropertyToID("_Intensity");
    // uv.w는 도형 종류 또는 선의 반경이다. 선은 uv.z에 반길이를 넣고 양수일 때 가산한다.
    private const float Solid = 0f, Additive = -1f, Disc = -2f, Radial = -3f;
    private const float LitFace = -4f;
    private readonly Mesh mesh = new() { name = "SwordGearChargeLayers" };
    private readonly SpriteRenderer[] body;
    private readonly Material[] materials;
    private readonly SubMeshDescriptor[] sections;
    private readonly Material effects;
    private readonly MeshRenderer screen;
    private int bodyStart = -1, spriteIndices;
    private readonly List<Vertex> vertices = new(32768);
    private readonly List<ushort> indices = new(49152);
    private struct Vertex
    {
        internal Vector3 position;
        internal Color32 color;
        internal Vector4 uv;
    }
    private static readonly VertexAttributeDescriptor[] Layout =
    {
        new(VertexAttribute.Position),
        new(VertexAttribute.Color, VertexAttributeFormat.UNorm8, 4),
        new(VertexAttribute.TexCoord0, VertexAttributeFormat.Float32, 4)
    };

    internal SwordGearChargeCanvas(Transform parent, Shader shader, params SpriteRenderer[] sprites)
    {
        bool screenEffect = sprites.Length == 0;
        var node = new GameObject(screenEffect ? "FinisherEdges" : "SwordGearCharge");
        node.transform.SetParent(parent, false);
        node.AddComponent<MeshFilter>().sharedMesh = mesh;
        screen = node.AddComponent<MeshRenderer>();
        screen.enabled = false;
        screen.sortingLayerName = "Particle";
        screen.sortingOrder = 16;
        screen.shadowCastingMode = ShadowCastingMode.Off;
        screen.receiveShadows = false;
        AboveDarkness.Include(screen);
        effects = new Material(shader);
        body = sprites;
        materials = new Material[sprites.Length + 2];
        materials[0] = materials[materials.Length - 1] = effects;
        for (int i = 0; i < sprites.Length; i++) materials[i + 1] = sprites[i].sharedMaterial;
        mesh.MarkDynamic();
        mesh.SetVertexBufferParams(vertices.Capacity, Layout);
        mesh.SetIndexBufferParams(indices.Capacity, IndexFormat.UInt16);
        sections = new SubMeshDescriptor[materials.Length];
        mesh.bounds = screenEffect ? new Bounds(Vector3.zero, new Vector3(160f, 160f, 1f))
            : new Bounds(Vector3.up * CenterY, new Vector3(Width, Height, 1f));
        screen.sharedMaterials = materials;
    }

    internal void Body(in SwordGearAxes gear, in SwordGearAxes hub, in SwordGearAxes core, float coverage = 1f)
    {
        // 재장착으로 런타임 재질이 교체되면 새 참조를 그대로 따른다.
        bool changed = false;
        for (int i = 0; i < body.Length; i++)
        {
            var current = body[i].sharedMaterial;
            if (materials[i + 1] == current) continue;
            materials[i + 1] = current;
            changed = true;
        }
        if (changed) screen.sharedMaterials = materials;

        bodyStart = indices.Count;
        Sprite(gear, coverage);
        spriteIndices = indices.Count - bodyStart;
        Sprite(hub, coverage);
        Sprite(core, coverage);
    }

    private void Sprite(in SwordGearAxes axes, float coverage)
    {
        if (coverage >= 1f)
        {
            Rect(axes.origin, axes.side, axes.along, Ink(0xffffff), Solid, low: 0f);
            return;
        }

        // 원본 발광 재질은 정점 알파를 읽지 않는다. 첫 발도 동안만 그리는 면적을 줄여 원본 밝기를 보존한다.
        const int rows = 96;
        var color = Ink(0xffffff);
        for (int i = 0; i < rows; i++)
        {
            float v0 = (i + (1f - coverage) * .5f) / rows;
            float v1 = v0 + coverage / rows;
            Vector2 a = axes.origin + axes.along * (2f * v0 - 1f);
            Vector2 b = axes.origin + axes.along * (2f * v1 - 1f);
            Push(a - axes.side, color, 0f, v0, 0f, Solid);
            Push(a + axes.side, color, 1f, v0, 0f, Solid);
            Push(b + axes.side, color, 1f, v1, 0f, Solid);
            Push(b - axes.side, color, 0f, v1, 0f, Solid);
            CloseQuad();
        }
    }

    internal void Present(int facing, Vector2 shift, float intensity)
    {
        const MeshUpdateFlags flags = MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices;
        mesh.SetVertexBufferData(vertices, 0, 0, vertices.Count, 0, flags);
        mesh.SetIndexBufferData(indices, 0, 0, indices.Count, flags);

        // 발도 뒤 잔광만 남는 프레임에는 몸체 구간을 비워 원본과 겹치지 않게 한다.
        int cursor = bodyStart < 0 ? indices.Count : bodyStart;
        int perPart = bodyStart < 0 ? 0 : spriteIndices;
        Section(0, 0, cursor);
        for (int i = 1; i <= body.Length; i++)
        {
            Section(i, cursor, perPart);
            cursor += perPart;
        }
        Section(sections.Length - 1, cursor, indices.Count - cursor);
        // 구간별 길이가 매 프레임 달라진다. 이전 구간과 잠시 겹치지 않도록 한 번에 교체한다.
        mesh.SetSubMeshes(sections, flags);

        void Section(int index, int first, int count) =>
            sections[index] = new SubMeshDescriptor(first, count)
                { vertexCount = vertices.Count, bounds = mesh.bounds };

        vertices.Clear();
        indices.Clear();
        bodyStart = -1;
        effects.SetFloat(IntensityId, intensity);
        screen.transform.localPosition = shift - Vector2.up * CenterY;
        screen.transform.localScale = new Vector3(facing, 1f, 1f);
        screen.enabled = true;
    }

    internal void Hide()
    {
        if (screen != null) screen.enabled = false;
    }

    internal void Dispose()
    {
        Object.Destroy(mesh);
        Object.Destroy(effects);
    }

    internal static Vector2 Unit(float angle) => new(Cos(angle), Sin(angle));
    internal static Color32 Ink(int rgb, float alpha = 1f) =>
        new((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, (byte)(Clamp01(alpha) * 255f + .5f));

    private void Push(Vector2 p, Color32 color, float u, float v, float z, float kind)
    {
        indices.Add((ushort)vertices.Count);
        vertices.Add(new Vertex { position = p, color = color, uv = new Vector4(u, v, z, kind) });
    }

    private void CloseQuad()
    {
        indices.Add((ushort)(vertices.Count - 4));
        indices.Add((ushort)(vertices.Count - 2));
    }

    internal void Triangle(Vector2 a, Vector2 b, Vector2 c, Color32 color, bool glow)
    {
        float kind = glow ? LitFace : Solid;
        Push(a, color, 0, 0, 0, kind);
        Push(b, color, 0, 0, 0, kind);
        Push(c, color, 0, 0, 0, kind);
    }

    internal void Band(Vector2 a, Vector2 b, Vector2 c, Vector2 d, Color32 from, Color32 to)
    {
        Push(a, from, 0, 0, 0, Additive);
        Push(b, from, 0, 0, 0, Additive);
        Push(c, to, 0, 0, 0, Additive);
        Push(d, to, 0, 0, 0, Additive);
        CloseQuad();
    }

    internal void RaySegment(Vector2 from, Vector2 to, Vector2 normal, float w0, float w1, Color32 tint)
    {
        // 꼭짓점까지 1픽셀의 여백을 두고 중심선까지의 거리와 반폭을 셰이더에 전한다.
        float a = w0 + 1f / Pixels, b = w1 + 1f / Pixels;
        Push(from + normal * a, tint, a, w0, 1f, Additive);
        Push(from - normal * a, tint, -a, w0, 1f, Additive);
        Push(to - normal * b, tint, -b, w1, 1f, Additive);
        Push(to + normal * b, tint, b, w1, 1f, Additive);
        CloseQuad();
    }

    private void Rect(Vector2 p, Vector2 x, Vector2 y, Color32 color, float kind,
        float h = 1f, float w = 1f, float length = 0f, float low = -1f)
    {
        Push(p - x - y, color, low * w, low * h, length, kind);
        Push(p + x - y, color, w, low * h, length, kind);
        Push(p + x + y, color, w, h, length, kind);
        Push(p - x + y, color, low * w, h, length, kind);
        CloseQuad();
    }

    internal void Shadow(Vector2 p) =>
        Rect(p, Vector2.right * .94f, Vector2.up * .125f, Ink(0x070814, .682f), Disc);

    internal void Glow(Vector2 p, float x, float y, int rgb, float alpha, float angle = 0f)
    {
        alpha *= 1.2f;
        if (alpha < .003f || x < .001f || y < .001f) return;
        var dir = Unit(angle);
        Rect(p, dir * x, Vector2.Perpendicular(dir) * y, Ink(rgb, alpha), Radial);
    }

    internal void Line(Vector2 a, Vector2 b, float width, int rgb, float alpha, bool additive = true)
    {
        if (alpha < .004f) return;
        var dir = b - a;
        float length = dir.magnitude;
        if (length < .00001f) return;
        dir /= length;
        float half = length * .5f, radius = width * .5f, pad = radius + 1f / Pixels;
        // 이어지는 선분의 둥근 끝끼리 겹치는 만큼 가산광을 보정한다.
        if (additive) alpha = .9f * Clamp01(alpha);
        Rect((a + b) * .5f, dir * (half + pad), Vector2.Perpendicular(dir) * pad,
            Ink(rgb, alpha), radius, pad, half + pad, additive ? half : -half);
    }
}
