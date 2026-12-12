using UnityEngine;

// 일회성 제작 스크립트가 같은 좌표 규칙으로 발광 외곽과 모서리를 만든다.
public static class AuthoringGeometry
{
    // 다각형에 대한 부호 있는 거리. 내부가 음수다.
    public static float Polygon(Vector2 p, Vector2[] v)
    {
        float d = Vector2.Dot(p - v[0], p - v[0]);
        float s = 1f;
        for (int i = 0, j = v.Length - 1; i < v.Length; j = i, i++)
        {
            Vector2 e = v[j] - v[i], w = p - v[i];
            Vector2 b = w - e * Mathf.Clamp01(Vector2.Dot(w, e) / Vector2.Dot(e, e));
            d = Mathf.Min(d, Vector2.Dot(b, b));
            bool c1 = p.y >= v[i].y, c2 = p.y < v[j].y, c3 = e.x * w.y > e.y * w.x;
            if ((c1 && c2 && c3) || (!c1 && !c2 && !c3)) s = -s;
        }
        return s * Mathf.Sqrt(d);
    }

    public static Vector2[] Chamfer(float left, float bottom, float right, float top, float cut)
    {
        cut = Mathf.Min(cut, Mathf.Min(right - left, top - bottom) * .45f);
        return new[]
        {
            new Vector2(left + cut, bottom), new Vector2(left, bottom + cut), new Vector2(left, top - cut), new Vector2(left + cut, top),
            new Vector2(right - cut, top), new Vector2(right, top - cut), new Vector2(right, bottom + cut), new Vector2(right - cut, bottom)
        };
    }
}
