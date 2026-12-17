using UnityEngine;
using static SwordPursuit;

// 검이 지나온 78ms(복귀 45ms 이내)를 검끝에서 손잡이 방향으로 좁아지는 띠로 잇는다.
internal sealed class SwordPursuitSweep
{
    private const int Steps = 24;
    private const int Stride = 5;
    private static readonly float[] Bands = { 0f, .115f, .31f, .61f, .92f };
    private readonly Mesh mesh;
    private readonly MeshRenderer renderer;
    private readonly Vector3[] vertices = new Vector3[(Steps + 1) * Stride];
    private readonly Color[] colors = new Color[(Steps + 1) * Stride];

    internal SwordPursuitSweep(Transform parent, Material material)
    {
        var obj = new GameObject("PursuitEdgeSweep");
        obj.transform.SetParent(parent, false);
        renderer = obj.AddComponent<MeshRenderer>();
        renderer.sortingLayerName = "Particle";
        renderer.sortingOrder = 16;
        renderer.sharedMaterial = material;
        mesh = new Mesh { name = "PursuitSweep" };
        mesh.MarkDynamic();
        mesh.vertices = vertices;
        var indices = new int[Steps * (Stride - 1) * 6];
        int n = 0;
        for (int j = 0; j < Steps; j++)
        for (int k = 0; k < Stride - 1; k++)
        {
            int a = j * Stride + k;
            indices[n++] = a;
            indices[n++] = a + Stride;
            indices[n++] = a + 1;
            indices[n++] = a + 1;
            indices[n++] = a + Stride;
            indices[n++] = a + Stride + 1;
        }
        mesh.triangles = indices;
        obj.AddComponent<MeshFilter>().sharedMesh = mesh;
        Hide();
    }

    internal void Hide() => renderer.enabled = false;
    internal void Dispose() => Object.Destroy(mesh);

    internal void Draw(Vector2 center, Vector2 contact, Vector2 end, int facing, float t, float span)
    {
        float start = span - ReturnSwing(span);
        bool returning = span > 0f && t >= start;
        float from = returning ? start : -.092f;
        float to = returning ? span : Mathf.Min(.092f / .6f - .092f, span > 0f ? start - .014f : float.PositiveInfinity);
        float trace = returning ? Mathf.Min(.045f, (span - start) * .46f) : .078f;
        float first = Mathf.Max(from, t - trace), last = Mathf.Min(t, to + .014f);
        renderer.enabled = last > first;
        if (!renderer.enabled) return;
        float fade = SwordPursuitVisual.Ramp(t, from, from + .038f)
                   * (1f - SwordPursuitVisual.Ramp(t, to, to + .089f)) * (returning ? .63f : 1f);
        var tr = renderer.transform;
        for (int j = 0; j <= Steps; j++)
        {
            float f = j / (float)Steps, at = Mathf.Lerp(first, last, f);
            var pose = at <= 0f
                ? SwordPursuitPose.Draw(center, contact, facing, at + Impact)
                : SwordPursuitPose.Return(Vector2.Lerp(contact, end, SwordPursuitPose.Progress(at, span)), facing, at, span);
            var tint = Color.Lerp(new Color(.15f, .56f, 1f), new Color(1f, .36f, .8f), f);
            for (int k = 0; k < Stride; k++)
            {
                int index = j * Stride + k;
                vertices[index] = tr.InverseTransformPoint(Vector3.Lerp(pose.Tip, pose.Grip, Bands[k] * f));
                var ink = k == 0 ? Color.white : tint;
                ink.a = fade * f * (1f - Bands[k]);
                colors[index] = ink;
            }
        }
        mesh.vertices = vertices;
        mesh.colors = colors;
        mesh.RecalculateBounds();
    }
}
