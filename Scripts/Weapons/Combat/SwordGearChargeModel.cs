using System.Collections.Generic;
using UnityEngine;
using static SwordGearChargeCanvas;

// 원본 PlayerSwordSheath / PlayerSwordHilt의 면, 발광 구분과 외곽선 UV를 그대로 사용한다.
internal sealed class SwordGearChargeModel
{
    private readonly Vector3[] vertices;
    private readonly int[] triangles;
    private readonly Vector2[] points;
    private readonly bool[] light, edge;
    private readonly List<int> visible = new(256);

    internal SwordGearChargeModel(Mesh mesh)
    {
        vertices = mesh.vertices;
        triangles = mesh.triangles;
        points = new Vector2[vertices.Length];
        var uv = new List<Vector4>();
        mesh.GetUVs(0, uv);
        var colors = mesh.colors32;
        light = new bool[triangles.Length / 3];
        edge = new bool[triangles.Length];
        for (int i = 0; i < triangles.Length; i += 3)
        {
            light[i / 3] = colors[triangles[i]].r != 0;
            for (int j = 0; j < 3; j++)
            {
                Vector4 a = uv[triangles[i + j]], b = uv[triangles[i + (j + 1) % 3]];
                for (int k = 0; k < 4; k++)
                    if (a[k] == 0f && b[k] == 0f) edge[i + j] = true;
            }
        }
    }

    internal void Project(in SwordGearChargePose pose, bool blade = false)
    {
        for (int i = 0; i < vertices.Length; i++)
        {
            var v = vertices[i];
            points[i] = blade ? pose.blade.Point(v.x, v.y, v.z) : pose.Point(v.x, v.y, v.z);
        }
        visible.Clear();
        for (int i = 0; i < triangles.Length; i += 3)
        {
            Vector2 a = points[triangles[i]];
            Vector2 b = points[triangles[i + 1]] - a, c = points[triangles[i + 2]] - a;
            if (b.x * c.y < b.y * c.x) visible.Add(i);
        }
    }

    internal void Draw(SwordGearChargeCanvas canvas, in SwordGearChargePose pose, int inner, int echo, float weight = 1f)
    {
        bool ghost = echo > 0;
        float opacity = weight * (ghost ? pose.force * .24f / echo : 1f);
        if (opacity < .004f) return;
        Vector2 offset = new(.094f * echo, .047f * echo);
        int ink = ghost ? 0xc6ebff : pose.power > .06f ? inner : 0xff7bbb;
        Faces(canvas, offset, false, Ink(0x211327, opacity));
        Lines(canvas, offset, .034f, 0x090c19, opacity, shell: true);
        if (!ghost)
        {
            Lines(canvas, offset, .132f, 0xff2f92, .065f * weight);
            Lines(canvas, offset, .082f, 0xff2f92, .14f * weight);
        }
        Lines(canvas, offset, .043f, ghost ? ink : 0xff388a, opacity * .66f);
        Lines(canvas, offset, .013f, ink, opacity * .66f);
        Faces(canvas, offset, true, Ink(ghost ? ink : 0xffd3ec, opacity));
        if (!ghost)
            Lines(canvas, offset, .007f, 0xffc1e0, weight * (.25f + pose.power * .33f + pose.force * .34f), add: true);
    }

    private void Faces(SwordGearChargeCanvas canvas, Vector2 offset, bool glow, Color32 color)
    {
        foreach (int i in visible)
        {
            if (light[i / 3] != glow) continue;
            canvas.Triangle(points[triangles[i]] + offset, points[triangles[i + 1]] + offset,
                points[triangles[i + 2]] + offset, color, glow);
        }
    }

    private void Lines(SwordGearChargeCanvas canvas, Vector2 offset, float width, int rgb, float alpha,
        bool shell = false, bool add = false)
    {
        // 브라우저는 여러 면의 외곽선을 한 경로로 칠한다. 공유 변의 겹침을 줄여 띠가 하얗게 뭉치지 않게 한다.
        if (!shell) alpha *= add ? .69f : .74f;
        foreach (int i in visible)
        {
            if (shell && light[i / 3]) continue;
            for (int j = 0; j < 3; j++)
            {
                if (!shell && !edge[i + j]) continue;
                canvas.Line(points[triangles[i + j]] + offset, points[triangles[i + (j + 1) % 3]] + offset,
                    width, rgb, alpha, add);
            }
        }
    }
}
