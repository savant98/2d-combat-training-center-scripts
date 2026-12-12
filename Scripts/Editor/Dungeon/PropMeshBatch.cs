using System.Collections.Generic;
using UnityEngine;

// Prop 한 부품 안에서 재질과 정렬 단계가 같은 도형을 한 메시로 묶는다.
public sealed class PropMeshBatch
{
    public Material Material;
    public int Tier;
    public readonly List<Vector3> Vertices = new List<Vector3>();
    public readonly List<Color> Colors = new List<Color>();
    public readonly List<int> Triangles = new List<int>();

    // 꺾이는 점에서 마이터 길이를 제한한다.
    public void Line(Vector2 origin, float width, bool closed, IList<Vector2> points, Color color)
    {
        if (points == null || points.Count < 2) return;
        int first = Vertices.Count;
        for (int i = 0; i < points.Count; i++)
        {
            Vector2 previous = i > 0 ? points[i - 1] : closed ? points[points.Count - 1] : points[i];
            Vector2 next = i < points.Count - 1 ? points[i + 1] : closed ? points[0] : points[i];
            Vector2 incoming = (points[i] - previous).normalized, outgoing = (next - points[i]).normalized;
            if (incoming == Vector2.zero) incoming = outgoing;
            if (outgoing == Vector2.zero) outgoing = incoming;
            Vector2 a = new Vector2(-incoming.y, incoming.x), c = new Vector2(-outgoing.y, outgoing.x);
            Vector2 normal = (a + c).normalized;
            if (normal == Vector2.zero) normal = c;
            float amount = width * .5f / Mathf.Max(.3f, Vector2.Dot(normal, c));
            Vertices.Add(points[i] + normal * amount - origin); Colors.Add(color);
            Vertices.Add(points[i] - normal * amount - origin); Colors.Add(color);
        }
        int count = closed ? points.Count : points.Count - 1;
        for (int i = 0; i < count; i++)
        {
            int a = first + i * 2, c = first + ((i + 1) % points.Count) * 2;
            Triangles.Add(a); Triangles.Add(c); Triangles.Add(a + 1);
            Triangles.Add(a + 1); Triangles.Add(c); Triangles.Add(c + 1);
        }
    }

    // 중심에서 꼭짓점이 모두 보이는 다각형 전용이다.
    public void Fill(Vector2 origin, IList<Vector2> polygon, Color color)
    {
        if (polygon == null || polygon.Count < 3) return;
        int center = Vertices.Count;
        Vector2 middle = Vector2.zero;
        foreach (var p in polygon) middle += p;
        middle /= polygon.Count;
        Vertices.Add(middle - origin); Colors.Add(color);
        foreach (var p in polygon) { Vertices.Add(p - origin); Colors.Add(color); }
        for (int i = 0; i < polygon.Count; i++)
        {
            Triangles.Add(center); Triangles.Add(center + 1 + i); Triangles.Add(center + 1 + (i + 1) % polygon.Count);
        }
    }

    public bool Matches(Mesh mesh, List<Vector2> uv)
    {
        if (mesh == null || Colors.Count != Vertices.Count || mesh.vertexCount != Vertices.Count || mesh.subMeshCount != 1) return false;
        var vertices = mesh.vertices;
        var colors = mesh.colors;
        var triangles = mesh.triangles;
        var uvs = new List<Vector2>();
        mesh.GetUVs(0, uvs);
        if (colors.Length != vertices.Length || triangles.Length != Triangles.Count || uvs.Count != uv.Count) return false;
        for (int i = 0; i < vertices.Length; i++)
        {
            if ((vertices[i] - Vertices[i]).sqrMagnitude > 1e-12f) return false;
            Color a = colors[i], c = Colors[i];
            if (Mathf.Abs(a.r - c.r) > 1e-5f || Mathf.Abs(a.g - c.g) > 1e-5f || Mathf.Abs(a.b - c.b) > 1e-5f || Mathf.Abs(a.a - c.a) > 1e-5f) return false;
        }
        for (int i = 0; i < triangles.Length; i++) if (triangles[i] != Triangles[i]) return false;
        for (int i = 0; i < uvs.Count; i++) if ((uvs[i] - uv[i]).sqrMagnitude > 1e-12f) return false;
        return true;
    }
}
