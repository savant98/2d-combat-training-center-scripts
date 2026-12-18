using UnityEngine;
using static UnityEngine.Mathf;

// 차징이 풀릴 때 Animator 또는 추적섬멸이 실제로 만든 자세를 읽는다.
// 원본의 이동·공격·궤적 계산을 위해 Transform은 그대로 두고 그리기만 잠시 넘겨받는다.
internal sealed class SwordGearChargeRig
{
    private readonly Renderer[] parts;
    private readonly bool[] hidden;
    private readonly Vector2[] radii = new Vector2[3];
    private bool masked;
    internal bool Visible => parts[0] != null && parts[0].gameObject.activeInHierarchy;

    internal SwordGearChargeRig(SpriteRenderer gear, SpriteRenderer hub, SpriteRenderer core,
        Renderer sheath, MeshRenderer blade, params Renderer[] extras)
    {
        parts = new Renderer[5 + extras.Length];
        hidden = new bool[parts.Length];
        parts[0] = gear; parts[1] = hub; parts[2] = core;
        parts[3] = sheath; parts[4] = blade;
        extras.CopyTo(parts, 5);
        for (int i = 0; i < 3; i++)
            radii[i] = ((SpriteRenderer)parts[i]).sprite.bounds.extents;
    }

    internal void Mask()
    {
        if (masked) return;
        masked = true;
        for (int i = 0; i < parts.Length; i++)
        {
            if (parts[i] == null) continue;
            hidden[i] = parts[i].forceRenderingOff;
            parts[i].forceRenderingOff = true;
        }
    }

    internal void Restore()
    {
        if (!masked) return;
        masked = false;
        for (int i = 0; i < parts.Length; i++)
            if (parts[i] != null) parts[i].forceRenderingOff = hidden[i];
    }

    internal Transform Part(int index) => parts[index].transform;

    internal SwordGearAxes Read(int index, in Matrix4x4 space) =>
        parts[index] == null ? default : Axes(index, space * Part(index).localToWorldMatrix);

    internal SwordGearAxes Axes(int index, in Matrix4x4 matrix)
    {
        var axes = new SwordGearAxes
        {
            origin = matrix.GetColumn(3),
            side = matrix.GetColumn(0),
            along = matrix.GetColumn(1),
            depth = matrix.GetColumn(2)
        };
        if (index < 3)
        {
            axes.side *= radii[index].x;
            axes.along *= radii[index].y;
        }
        return axes;
    }
}

// 화면에 투영한 국소축. 회전을 먼저 맞춰야 반대쪽으로 뽑는 칼날이 중간에 한 점으로 줄지 않는다.
internal struct SwordGearAxes
{
    internal Vector2 origin, side, along, depth;
    internal Vector2 Point(float x, float y, float z = 0f) => origin + side * x + along * y + depth * z;

    internal void Rotate(float radians)
    {
        float c = Cos(radians), s = Sin(radians);
        Vector2 Turn(Vector2 v) => new(c * v.x - s * v.y, s * v.x + c * v.y);
        side = Turn(side);
        along = Turn(along);
        depth = Turn(depth);
    }

    internal static SwordGearAxes Blend(SwordGearAxes start, SwordGearAxes end, float t)
    {
        if (t <= 0f) return start;
        if (t >= 1f) return end;
        if (start.along.sqrMagnitude > .000025f && end.along.sqrMagnitude > .000025f)
        {
            float angle = Vector2.SignedAngle(start.along, end.along) * Deg2Rad;
            start.Rotate(t * angle);
            end.Rotate((t - 1f) * angle);
        }
        return new SwordGearAxes
        {
            origin = Vector2.Lerp(start.origin, end.origin, t),
            side = Vector2.Lerp(start.side, end.side, t),
            along = Vector2.Lerp(start.along, end.along, t),
            depth = Vector2.Lerp(start.depth, end.depth, t)
        };
    }
}
