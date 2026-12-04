using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 훈련전 점검표 UI의 벡터 아이콘·도형(체크마크·자물쇠·원형 글머리·스크롤 화살표·상단 핀 고리·발광 링)을 UI Mesh로 그린다.
/// Progress(0~1)로 체크마크 그리기, 자물쇠 고리 열림, 발광 링 팽창 연출을 부드럽게 제어한다.
/// </summary>
[RequireComponent(typeof(CanvasRenderer))]
[AddComponentMenu("UI/Checklist Glyph Graphic")]
public sealed class ChecklistGlyphGraphic : MaskableGraphic
{
    public enum GlyphKind
    {
        Checkmark = 0,
        Padlock = 1,
        BulletRing = 2,
        ChevronDown = 3,
        ChevronUp = 4,
        CornerPin = 5,
        PulseRing = 6,
    }

    [SerializeField] private GlyphKind kind;
    [SerializeField, Range(0f, 1f)] private float progress = 1f;
    [SerializeField, Min(0.5f)] private float thickness = 3.2f;
    [SerializeField] private bool filled;

    public GlyphKind Kind
    {
        get => kind;
        set { if (kind != value) { kind = value; SetVerticesDirty(); } }
    }

    public float Progress
    {
        get => progress;
        set
        {
            float clamped = Mathf.Clamp01(value);
            if (!Mathf.Approximately(progress, clamped))
            {
                progress = clamped;
                SetVerticesDirty();
            }
        }
    }

    public bool Filled
    {
        get => filled;
        set { if (filled != value) { filled = value; SetVerticesDirty(); } }
    }

    public void Configure(GlyphKind glyphKind, Color tint, float strokeWidth = 3.2f, float initialProgress = 1f, bool isFilled = false)
    {
        kind = glyphKind;
        color = tint;
        thickness = Mathf.Max(0.5f, strokeWidth);
        progress = Mathf.Clamp01(initialProgress);
        filled = isFilled;
        SetVerticesDirty();
    }

    protected override void OnPopulateMesh(VertexHelper vh)
    {
        vh.Clear();
        Rect r = GetPixelAdjustedRect();
        if (r.width <= 1f || r.height <= 1f) return;

        switch (kind)
        {
            case GlyphKind.Checkmark: DrawCheckmark(vh, r); break;
            case GlyphKind.Padlock: DrawPadlock(vh, r); break;
            case GlyphKind.BulletRing: DrawBulletRing(vh, r); break;
            case GlyphKind.ChevronDown: DrawChevron(vh, r, false); break;
            case GlyphKind.ChevronUp: DrawChevron(vh, r, true); break;
            case GlyphKind.CornerPin: DrawCornerPin(vh, r); break;
            case GlyphKind.PulseRing: DrawPulseRing(vh, r); break;
        }
    }

    private void DrawCheckmark(VertexHelper vh, Rect r)
    {
        if (progress <= 0.001f) return;
        Vector2 p0 = new Vector2(r.xMin + r.width * 0.14f, r.yMin + r.height * 0.52f);
        Vector2 p1 = new Vector2(r.xMin + r.width * 0.42f, r.yMin + r.height * 0.22f);
        Vector2 p2 = new Vector2(r.xMin + r.width * 0.90f, r.yMin + r.height * 0.84f);

        float l1 = Vector2.Distance(p0, p1);
        float l2 = Vector2.Distance(p1, p2);
        float total = l1 + l2;
        float drawn = total * progress;

        if (drawn <= l1)
        {
            Vector2 end = Vector2.Lerp(p0, p1, drawn / Mathf.Max(0.001f, l1));
            DrawRoundedSegment(vh, p0, end, thickness, color);
        }
        else
        {
            DrawRoundedSegment(vh, p0, p1, thickness, color);
            Vector2 end = Vector2.Lerp(p1, p2, (drawn - l1) / Mathf.Max(0.001f, l2));
            DrawRoundedSegment(vh, p1, end, thickness, color);
        }
    }

    private void DrawPadlock(VertexHelper vh, Rect r)
    {
        // progress 0 = 잠김, progress 1 = 고리가 들리고 열림
        float openLift = progress * r.height * 0.16f;
        float w = r.width, h = r.height;
        Vector2 c = r.center;

        // 자물쇠 몸통(하단 모따기 사각형)
        float bw = w * 0.64f, bh = h * 0.48f;
        Rect body = new Rect(c.x - bw * 0.5f, r.yMin + h * 0.08f, bw, bh);
        AddBox(vh, body, color);

        // 열쇠 구멍(어두운 느낌의 컷아웃 대신 밝기 낮은 대비 점)
        Color hole = new Color(color.r * 0.22f, color.g * 0.28f, color.b * 0.34f, color.a);
        float kr = Mathf.Min(bw, bh) * 0.14f;
        DrawDisc(vh, new Vector2(c.x, body.center.y + bh * 0.06f), kr, 12, hole);
        AddBox(vh, new Rect(c.x - kr * 0.55f, body.center.y - bh * 0.26f, kr * 1.1f, bh * 0.26f), hole);

        // 상단 U자 고리
        float shackleR = bw * 0.30f;
        float archY = body.yMax + h * 0.12f + openLift;
        float stroke = Mathf.Clamp(thickness, 1.5f, w * 0.14f);
        Vector2 leftFoot = new Vector2(c.x - shackleR, body.yMax - 1f + openLift);
        Vector2 leftTop = new Vector2(c.x - shackleR, archY);
        Vector2 rightTop = new Vector2(c.x + shackleR, archY);
        Vector2 rightFoot = new Vector2(c.x + shackleR, body.yMax - 1f + openLift * 1.5f);

        DrawSegment(vh, leftFoot, leftTop, stroke, color);
        if (progress < 0.8f) DrawSegment(vh, rightTop, rightFoot, stroke, color);
        DrawArc(vh, new Vector2(c.x, archY), shackleR, stroke, 0f, 180f, 12, color);
    }

    private void DrawBulletRing(VertexHelper vh, Rect r)
    {
        float radius = Mathf.Min(r.width, r.height) * 0.45f;
        Vector2 c = r.center;
        DrawRing(vh, c, radius - thickness * 0.5f, radius + thickness * 0.5f, 20, color);
        if (filled)
            DrawDisc(vh, c, Mathf.Max(1.5f, radius - thickness * 1.25f) * Mathf.Max(0.2f, progress), 16, color);
    }

    private void DrawChevron(VertexHelper vh, Rect r, bool up)
    {
        float yA = up ? r.yMin + r.height * 0.28f : r.yMax - r.height * 0.28f;
        float yB = up ? r.yMax - r.height * 0.22f : r.yMin + r.height * 0.22f;
        Vector2 left = new Vector2(r.xMin + r.width * 0.16f, yA);
        Vector2 mid = new Vector2(r.center.x, yB);
        Vector2 right = new Vector2(r.xMax - r.width * 0.16f, yA);
        DrawRoundedSegment(vh, left, mid, thickness, color);
        DrawRoundedSegment(vh, mid, right, thickness, color);
    }

    private void DrawCornerPin(VertexHelper vh, Rect r)
    {
        float radius = Mathf.Min(r.width, r.height) * 0.46f;
        Vector2 c = r.center;
        DrawRing(vh, c, radius - thickness, radius, 24, color);
        DrawRing(vh, c, radius * 0.36f, radius * 0.56f, 16, color);
        DrawDisc(vh, c, radius * 0.20f, 12, color);
    }

    private void DrawPulseRing(VertexHelper vh, Rect r)
    {
        float outer = Mathf.Min(r.width, r.height) * 0.5f * Mathf.Lerp(0.35f, 1.0f, progress);
        float width = Mathf.Max(1.2f, thickness * (1.15f - progress * 0.7f));
        float inner = Mathf.Max(0f, outer - width);
        DrawRing(vh, r.center, inner, outer, 28, color);
    }

    private static void DrawArc(VertexHelper vh, Vector2 center, float radius, float width, float startDeg, float endDeg, int steps, Color c)
    {
        float half = width * 0.5f;
        float rIn = Mathf.Max(0.1f, radius - half);
        float rOut = radius + half;
        for (int i = 0; i < steps; i++)
        {
            float a0 = Mathf.Deg2Rad * Mathf.Lerp(startDeg, endDeg, (float)i / steps);
            float a1 = Mathf.Deg2Rad * Mathf.Lerp(startDeg, endDeg, (float)(i + 1) / steps);
            Vector2 d0 = new Vector2(Mathf.Cos(a0), Mathf.Sin(a0));
            Vector2 d1 = new Vector2(Mathf.Cos(a1), Mathf.Sin(a1));
            AddQuad(vh, center + d0 * rIn, center + d0 * rOut, center + d1 * rOut, center + d1 * rIn, c);
        }
    }

    private static void DrawRing(VertexHelper vh, Vector2 center, float rIn, float rOut, int steps, Color c)
    {
        rIn = Mathf.Max(0f, rIn);
        for (int i = 0; i < steps; i++)
        {
            float a0 = i * Mathf.PI * 2f / steps;
            float a1 = (i + 1) * Mathf.PI * 2f / steps;
            Vector2 d0 = new Vector2(Mathf.Cos(a0), Mathf.Sin(a0));
            Vector2 d1 = new Vector2(Mathf.Cos(a1), Mathf.Sin(a1));
            AddQuad(vh, center + d0 * rIn, center + d0 * rOut, center + d1 * rOut, center + d1 * rIn, c);
        }
    }

    private static void DrawDisc(VertexHelper vh, Vector2 center, float radius, int steps, Color c)
    {
        int centerIdx = vh.currentVertCount;
        vh.AddVert(center, c, Vector2.zero);
        for (int i = 0; i < steps; i++)
        {
            float a = i * Mathf.PI * 2f / steps;
            vh.AddVert(center + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * radius, c, Vector2.zero);
        }
        for (int i = 0; i < steps; i++)
            vh.AddTriangle(centerIdx, centerIdx + 1 + i, centerIdx + 1 + (i + 1) % steps);
    }

    private static void DrawRoundedSegment(VertexHelper vh, Vector2 a, Vector2 b, float width, Color c)
    {
        DrawSegment(vh, a, b, width, c);
        DrawDisc(vh, a, width * 0.5f, 8, c);
        DrawDisc(vh, b, width * 0.5f, 8, c);
    }

    private static void DrawSegment(VertexHelper vh, Vector2 a, Vector2 b, float width, Color c)
    {
        Vector2 dir = b - a;
        float len = dir.magnitude;
        if (len < 0.001f) return;
        Vector2 n = new Vector2(-dir.y, dir.x) * (width * 0.5f / len);
        AddQuad(vh, a - n, b - n, b + n, a + n, c);
    }

    private static void AddBox(VertexHelper vh, Rect r, Color c)
    {
        AddQuad(vh, new Vector2(r.xMin, r.yMin), new Vector2(r.xMax, r.yMin),
            new Vector2(r.xMax, r.yMax), new Vector2(r.xMin, r.yMax), c);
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
