using UnityEngine;

// 방 배치, 전환 카메라, 전투 프레이밍에 쓰는 축 정렬 사각형 연산.
internal static class RoomRect
{
    // 물리 동기화 전에도 현재 위치를 쓴다. 회전하지 않는 방 경계 전용이다.
    internal static Rect WorldRect(BoxCollider2D box)
    {
        var t = box.transform;
        Vector2 center = t.TransformPoint(box.offset);
        Vector2 size = Vector2.Scale(box.size, new Vector2(Mathf.Abs(t.lossyScale.x), Mathf.Abs(t.lossyScale.y)));
        return new Rect(center - size * .5f, size);
    }

    internal static Rect Offset(Rect r, Vector2 by)
        => new Rect(r.position + by, r.size);

    internal static Rect Union(Rect a, Rect b)
        => Rect.MinMaxRect(Mathf.Min(a.xMin, b.xMin), Mathf.Min(a.yMin, b.yMin), Mathf.Max(a.xMax, b.xMax), Mathf.Max(a.yMax, b.yMax));

    // 띠 생성 순서는 왼쪽, 오른쪽, 아래, 위다. 교집합이 없으면 원본 한 장을 쓴다.
    internal static Rect[] Subtract(Rect outer, Rect hole)
    {
        var inner = Rect.MinMaxRect(Mathf.Max(outer.xMin, hole.xMin), Mathf.Max(outer.yMin, hole.yMin), Mathf.Min(outer.xMax, hole.xMax), Mathf.Min(outer.yMax, hole.yMax));
        if (inner.width <= 0f || inner.height <= 0f) return new[] { outer };
        return new[]
        {
            Rect.MinMaxRect(outer.xMin, outer.yMin, inner.xMin, outer.yMax),
            Rect.MinMaxRect(inner.xMax, outer.yMin, outer.xMax, outer.yMax),
            Rect.MinMaxRect(inner.xMin, outer.yMin, inner.xMax, inner.yMin),
            Rect.MinMaxRect(inner.xMin, inner.yMax, inner.xMax, outer.yMax),
        };
    }
}
