using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 훈련전 점검표의 '기능별 분리' 가로 구분선 띠를 벡터 UI Mesh로 그린다.
/// 양쪽 끝이 계단 모양으로 올라가고 가운데가 좁아지는 군사 양식 구분 띠(사용자 스케치 Image #2 형태)다.
/// </summary>
[RequireComponent(typeof(CanvasRenderer))]
[AddComponentMenu("UI/Checklist Divider Graphic")]
public sealed class ChecklistDividerGraphic : MaskableGraphic
{
    [SerializeField] private Color fillColor = new Color(0.08f, 0.24f, 0.30f, 0.90f);
    [SerializeField] private Color borderColor = new Color(0.24f, 0.72f, 0.84f, 0.95f);
    [SerializeField, Min(1f)] private float borderWidth = 1.8f;
    [SerializeField, Range(0.04f, 0.25f)] private float earWidthRatio = 0.075f;
    [SerializeField, Range(0.1f, 0.45f)] private float stepInsetRatio = 0.20f;

    public void Configure(Color fill, Color border, float line = 1.8f)
    {
        fillColor = fill;
        borderColor = border;
        borderWidth = Mathf.Max(0.5f, line);
        SetVerticesDirty();
    }

    protected override void OnPopulateMesh(VertexHelper vh)
    {
        vh.Clear();
        Rect r = GetPixelAdjustedRect();
        if (r.width <= 4f || r.height <= 4f) return;

        float earW = Mathf.Clamp(r.width * earWidthRatio, 18f, 56f);
        float stepY = Mathf.Clamp(r.height * stepInsetRatio, 3f, r.height * 0.32f);
        float bevel = Mathf.Min(stepY, 6f);

        float x0 = r.xMin;
        float x1 = r.xMin + earW;
        float x2 = x1 + bevel;
        float x3 = r.xMax - earW - bevel;
        float x4 = r.xMax - earW;
        float x5 = r.xMax;

        float yBot = r.yMin;
        float yTop = r.yMax;
        float yMidBot = r.yMin + stepY;
        float yMidTop = r.yMax - stepY;

        Color fill = fillColor * color;
        Color line = borderColor * color;

        // 왼쪽 귀 + 경사 연결 + 가운데 채널 + 경사 연결 + 오른쪽 귀 채우기
        AddQuad(vh, new Vector2(x0, yBot), new Vector2(x1, yBot), new Vector2(x1, yTop), new Vector2(x0, yTop), fill);
        AddQuad(vh, new Vector2(x1, yBot), new Vector2(x2, yMidBot), new Vector2(x2, yMidTop), new Vector2(x1, yTop), fill);
        AddQuad(vh, new Vector2(x2, yMidBot), new Vector2(x3, yMidBot), new Vector2(x3, yMidTop), new Vector2(x2, yMidTop), fill);
        AddQuad(vh, new Vector2(x3, yMidBot), new Vector2(x4, yBot), new Vector2(x4, yTop), new Vector2(x3, yMidTop), fill);
        AddQuad(vh, new Vector2(x4, yBot), new Vector2(x5, yBot), new Vector2(x5, yTop), new Vector2(x4, yTop), fill);

        // 상·하 윤곽선(계단형 실루엣)
        Vector2[] topPath =
        {
            new Vector2(x0, yTop), new Vector2(x1, yTop), new Vector2(x2, yMidTop),
            new Vector2(x3, yMidTop), new Vector2(x4, yTop), new Vector2(x5, yTop)
        };
        Vector2[] botPath =
        {
            new Vector2(x0, yBot), new Vector2(x1, yBot), new Vector2(x2, yMidBot),
            new Vector2(x3, yMidBot), new Vector2(x4, yBot), new Vector2(x5, yBot)
        };

        DrawPolyline(vh, topPath, borderWidth, line);
        DrawPolyline(vh, botPath, borderWidth, line);
        DrawSegment(vh, new Vector2(x0, yBot), new Vector2(x0, yTop), borderWidth, line);
        DrawSegment(vh, new Vector2(x5, yBot), new Vector2(x5, yTop), borderWidth, line);
    }

    private static void DrawPolyline(VertexHelper vh, Vector2[] pts, float width, Color c)
    {
        for (int i = 0; i < pts.Length - 1; i++)
            DrawSegment(vh, pts[i], pts[i + 1], width, c);
    }

    private static void DrawSegment(VertexHelper vh, Vector2 a, Vector2 b, float width, Color c)
    {
        Vector2 dir = b - a;
        float len = dir.magnitude;
        if (len < 0.001f) return;
        Vector2 n = new Vector2(-dir.y, dir.x) * (width * 0.5f / len);
        AddQuad(vh, a - n, b - n, b + n, a + n, c);
    }

    private static void AddQuad(VertexHelper vh, Vector2 a, Vector2 b, Vector2 c, Vector2 d, Color col)
    {
        int start = vh.currentVertCount;
        vh.AddVert(a, col, Vector2.zero);
        vh.AddVert(b, col, Vector2.zero);
        vh.AddVert(c, col, Vector2.zero);
        vh.AddVert(d, col, Vector2.zero);
        vh.AddTriangle(start, start + 1, start + 2);
        vh.AddTriangle(start + 2, start + 3, start);
    }
}
