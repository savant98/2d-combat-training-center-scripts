using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 폐광 갱도 통과 화면(2026-12-09 폐광 2차 R4c). 갱도 속을 앞으로 달려가는 원근 화면을 생성 Mesh로 그린다 —
/// 검은 지보 프레임(흰 발광 테두리·속 빈 가새 단면·이음매의 붉은 볼트 점)이 소실점에서 다가와 화면 밖으로 스쳐 지나가고,
/// 몇 프레임마다 붉은 등이 매달려 있다. 바닥의 레일 두 줄은 소실점으로 모이고(광차 모드에서는 윗면이 밝고 바퀴 불꽃이 튄다),
/// 소실점에서 속도선이 퍼진다.
/// </summary>
/// <remarks>
/// - 덮기(Head): 출발 출입구가 보이던 자리(입구 초점)에서 검은 지보 틀을 두른 갱도 입구가 열려 다가오며(원근 1/z로 커짐) 화면을 다 덮는다.
///   걷기(Tail): 갱도 끝(소실점)에서 출구가 열려 도착 출입구 자리(출구 초점)로 옮겨 가며 커진다. 출구 안쪽에는 아무것도 그리지 않아 새 방이 보인다.
/// - 덮인 구역 = 입구 사각형 − 출구 사각형(최대 4조각). 모든 도형은 볼록 다각형으로 만들어 조각마다 잘라 그린다.
/// - Head 1·Tail 0이면 화면 전체를 불투명하게 덮는다(연출은 이 동안 방을 바꾼다).
/// - 정점 색은 UI Canvas(정점 색 감마 공간)의 sRGB 값이다. 검은 몸체·흰 발광선·붉은 점만 쓰고 캐주얼 부품은 없다.
/// - 흐름은 오버레이가 실제 시간으로 넘긴다(Advance). 진행 방향은 소실점 위치만 바꾼다(갱도 단면은 좌우 대칭).
/// </remarks>
[RequireComponent(typeof(CanvasRenderer))]
public sealed class DungeonMineTunnelGraphic : DungeonTunnelGraphic
{
    [Header("갱도 단면(월드 단위 — 눈높이 기준)")]
    [SerializeField, Min(.2f), Tooltip("바닥 폭의 절반.")] private float floorHalfWidth = 1.55f;
    [SerializeField, Min(.2f), Tooltip("천장 보 아래 폭의 절반(지보 기둥이 안쪽으로 조금 기운다).")] private float capHalfWidth = 1.36f;
    [SerializeField, Min(.2f), Tooltip("눈높이에서 바닥까지.")] private float floorDrop = 1.1f;
    [SerializeField, Min(.2f), Tooltip("눈높이에서 천장 보 아래까지.")] private float capRise = 1.3f;
    [SerializeField, Range(.05f, .4f), Tooltip("지보 부재(기둥·보) 두께.")] private float memberWidth = .17f;
    [SerializeField, Min(.5f), Tooltip("지보 프레임 간격.")] private float frameSpacing = 1.8f;
    [SerializeField, Range(1, 6), Tooltip("프레임 몇 개마다 붉은 등을 매달지.")] private int lampEvery = 3;
    [SerializeField, Range(.25f, .8f), Tooltip("초점 거리(화면 높이 대비 — 클수록 화각이 좁다).")] private float focal = .44f;
    [SerializeField, Min(.1f), Tooltip("가장 가까이 그리는 깊이(이보다 가까운 프레임은 화면 밖으로 지나갔다).")] private float nearDepth = .3f;
    [SerializeField, Min(2f), Tooltip("보이는 가장 먼 깊이.")] private float farDepth = 17f;
    [SerializeField, Range(.02f, .6f), Tooltip("깊이에 따라 어둠에 묻히는 정도.")] private float fogDensity = .19f;

    [Header("흐름")]
    [SerializeField, Min(0f), Tooltip("초당 지나가는 거리(월드 단위).")] private float travelSpeed = 9f;
    [SerializeField, Range(0f, .3f), Tooltip("소실점을 진행 방향 쪽으로 옮기는 정도(화면 대비).")] private float leadShift = .1f;
    [SerializeField, Range(0, 40), Tooltip("소실점에서 퍼지는 속도선 수.")] private int speedLines = 10;
    [SerializeField, Min(0f), Tooltip("속도선이 퍼지는 빠르기(초당 반복 수).")] private float speedLineRate = 1.4f;

    [Header("레일·광차")]
    [SerializeField, Tooltip("광차 모드: 레일 윗면이 밝게 빛나고 바퀴 불꽃이 튄다.")] private bool cartMode;
    [SerializeField, Min(.1f), Tooltip("레일 간격의 절반.")] private float railHalfGauge = .46f;
    [SerializeField, Min(.2f), Tooltip("침목 간격.")] private float sleeperSpacing = .6f;
    [SerializeField, Range(0, 60), Tooltip("바퀴 불꽃 수(광차 모드에서만).")] private int sparks = 36;

    [Header("입구·출구")]
    [SerializeField, Range(.05f, .6f), Tooltip("덮기 시작 때 갱도 입구 크기(화면을 다 덮는 크기 대비).")] private float entryStartScale = .22f;
    [SerializeField, Range(.01f, .4f), Tooltip("걷기 시작 때 출구 크기(화면을 다 여는 크기 대비).")] private float exitStartScale = .05f;
    [SerializeField, Range(.02f, .15f), Tooltip("입구·출구 지보 틀 두께(화면 높이 대비, 화면을 다 덮는 크기일 때).")] private float portalBand = .07f;

    [Header("색(UI 정점 색 — sRGB)")]
    [SerializeField, Tooltip("가까운 갱도 벽.")] private Color32 wallNear = new Color32(0x13, 0x15, 0x19, 255);
    [SerializeField, Tooltip("먼 어둠(갱도 끝).")] private Color32 wallFar = new Color32(0x01, 0x01, 0x02, 255);
    [SerializeField, Tooltip("지보·레일의 검은 몸체.")] private Color32 body = new Color32(0x03, 0x03, 0x04, 255);
    [SerializeField, Tooltip("흰 발광 테두리.")] private Color32 glow = new Color32(0xec, 0xf2, 0xfb, 235);
    [SerializeField, Tooltip("흐린 흰 세부선(가새·판자 줄).")] private Color32 dim = new Color32(0x9a, 0xa3, 0xb2, 110);
    [SerializeField, Tooltip("붉은 발광 점·등.")] private Color32 signal = new Color32(0xff, 0x3a, 0x2e, 255);
    [SerializeField, Tooltip("갓 튄 불꽃(식으면 붉은 점 색으로).")] private Color32 spark = new Color32(0xff, 0xd4, 0x8a, 255);
    [SerializeField, Range(0, 255), Tooltip("화면 가장자리 어둡게.")] private int vignetteAlpha = 150;

    private const int DepthSteps = 14;          // 벽·레일·안내선을 나누는 깊이 띠 수(색이 원근에 맞게 어두워지도록)
    private const float SparkDepth = 1.15f;     // 바퀴 불꽃이 튀는 깊이(화면 아래쪽에 레일이 보이는 자리)
    private static readonly Vector2[] Octagon = BuildOctagon();

    // 흐름
    private float travel, clock;
    private Vector2 entryFocus, exitFocus;
    private bool hasEntryFocus, hasExitFocus;

    // 그리기 상태(OnPopulateMesh 동안만 유효)
    private VertexHelper target;
    private Rect area;
    private Vector2 vp;
    private float focalPx, unit, alphaScale = 1f;
    private readonly Rect[] pieces = new Rect[4];
    private int pieceCount;
    private Rect entryRect, exitRect;
    private float entryScale, exitScale;
    private bool hasExit;
    private readonly Vector2[] shape = new Vector2[8];
    private readonly Color32[] shapeColor = new Color32[8];
    private readonly Vector2[] polyA = new Vector2[16], polyB = new Vector2[16];
    private readonly Color32[] colorA = new Color32[16], colorB = new Color32[16];

    /// <summary>광차 모드(레일 발광·바퀴 불꽃)인지.</summary>
    public bool CartMode => cartMode;

    public override void ResetFlow()
    {
        travel = frameSpacing * .5f;   // 시작하자마자 가까운 프레임 하나가 지나가게
        clock = 0f;
        hasEntryFocus = hasExitFocus = false;
        SetVerticesDirty();
    }

    public override void SetEntryFocus(Vector2 viewport)
    {
        entryFocus = viewport;
        hasEntryFocus = true;
        SetVerticesDirty();
    }

    public override void SetExitFocus(Vector2 viewport)
    {
        exitFocus = viewport;
        hasExitFocus = true;
        SetVerticesDirty();
    }

    /// <summary>프레임·침목·속도선·불꽃을 흘린다. 덮인 구역이 있을 때만 다시 그린다.</summary>
    public override void Advance(float deltaTime)
    {
        if (deltaTime <= 0f || Head <= 0f || Tail >= 1f || !isActiveAndEnabled) return;
        travel += deltaTime * travelSpeed;
        clock += deltaTime;
        // 아주 오래 켜 두면 부동소수 정밀도가 떨어지므로 되감는다(그 순간 무늬가 한 번 튈 수 있지만 통과 한 번은 1초 남짓이다).
        if (travel > 1e4f) travel -= 1e4f;
        if (clock > 1e4f) clock -= 1e4f;
        SetVerticesDirty();
    }

    protected override void OnPopulateMesh(VertexHelper vh)
    {
        vh.Clear();
        area = GetPixelAdjustedRect();
        if (area.width <= 1f || area.height <= 1f || Head <= 0f || Tail >= 1f) return;
        target = vh;
        try
        {
            unit = area.height / 1080f;
            focalPx = focal * area.height;
            Vector2 heading = Heading;
            vp = area.center + new Vector2(heading.x * leadShift * area.width, heading.y * leadShift * area.height);
            if (!BuildPieces()) return;
            // 덮기 첫머리에는 입구가 어둠 속에서 서서히 드러난다(Head 0.2부터 완전 불투명).
            alphaScale = Smooth(Mathf.Clamp01(Head / .2f));
            Walls();
            Guides();
            Floor();
            Frames();
            Streaks();
            if (cartMode) Sparks();
            Vignette();
            EntryPortal();
            ExitPortal();
        }
        finally
        {
            target = null;
        }
    }

    // ───────────── 덮인 구역 ─────────────

    private bool BuildPieces()
    {
        float band = portalBand * area.height;
        Vector2 entryCenter = Vector2.Lerp(hasEntryFocus ? FromViewport(entryFocus) : vp, vp, Smooth(Head));
        entryScale = Approach(Head, entryStartScale);
        entryRect = Centered(entryCenter, Reach(vp, band) * entryScale);
        pieceCount = 0;
        hasExit = Tail > 0f;
        if (!hasExit)
        {
            AddPiece(entryRect.xMin, entryRect.yMin, entryRect.xMax, entryRect.yMax);
            return pieceCount > 0;
        }
        Vector2 exitTarget = hasExitFocus ? FromViewport(exitFocus) : vp;
        Vector2 exitCenter = Vector2.Lerp(vp, exitTarget, Smooth(Tail));
        exitScale = Approach(Tail, exitStartScale);
        exitRect = Centered(exitCenter, Reach(exitTarget, band) * exitScale);
        Rect o = entryRect, h = exitRect;
        float y0 = Mathf.Max(h.yMin, o.yMin), y1 = Mathf.Min(h.yMax, o.yMax);
        AddPiece(o.xMin, Mathf.Max(h.yMax, o.yMin), o.xMax, o.yMax);   // 출구 위
        AddPiece(o.xMin, o.yMin, o.xMax, Mathf.Min(h.yMin, o.yMax));   // 출구 아래
        AddPiece(o.xMin, y0, Mathf.Min(h.xMin, o.xMax), y1);           // 출구 왼쪽
        AddPiece(Mathf.Max(h.xMax, o.xMin), y0, o.xMax, y1);           // 출구 오른쪽
        return pieceCount > 0;
    }

    // 그래픽 사각형 밖은 보이지 않으므로 잘라 둔다. 뒤집히거나 거의 빈 조각은 버린다.
    private void AddPiece(float x0, float y0, float x1, float y1)
    {
        x0 = Mathf.Max(x0, area.xMin); x1 = Mathf.Min(x1, area.xMax);
        y0 = Mathf.Max(y0, area.yMin); y1 = Mathf.Min(y1, area.yMax);
        if (x1 - x0 <= .01f || y1 - y0 <= .01f || pieceCount >= pieces.Length) return;
        pieces[pieceCount++] = new Rect(x0, y0, x1 - x0, y1 - y0);
    }

    // center를 중심으로 화면을 다 덮는 반폭(+ 틀 두께와 여유 2px).
    private Vector2 Reach(Vector2 center, float band) => new Vector2(
        Mathf.Max(center.x - area.xMin, area.xMax - center.x) + band + 2f,
        Mathf.Max(center.y - area.yMin, area.yMax - center.y) + band + 2f);

    private static Rect Centered(Vector2 center, Vector2 half) => new Rect(center - half, half * 2f);

    // 원근으로 다가오는 크기: 처음 start 배에서 t = 1일 때 1배(1/z로 커진다 — 처음엔 천천히, 끝에서 빠르게).
    private static float Approach(float t, float start) => 1f / (1f / start - (1f / start - 1f) * Mathf.Clamp01(t));

    private Vector2 FromViewport(Vector2 viewport) => new Vector2(
        area.xMin + Mathf.Clamp(viewport.x, .06f, .94f) * area.width,
        area.yMin + Mathf.Clamp(viewport.y, .08f, .92f) * area.height);

    // ───────────── 갱도 ─────────────

    private Vector2 P(float x, float y, float z) => vp + new Vector2(x, y) * (focalPx / z);
    private float Fog(float z) => Mathf.Exp(-fogDensity * Mathf.Max(0f, z - nearDepth));
    private float NearFade(float z) => Smooth(Mathf.Clamp01((z - nearDepth) / .55f));
    private float DepthAt(int step) => nearDepth * Mathf.Pow(farDepth / nearDepth, step / (float)DepthSteps);
    // 월드 두께 worldWidth의 선을 깊이 z에서 그릴 반폭(px). 너무 가늘면 깜박이므로 최소 반폭, 가까이서 지나치게 굵어지지 않게 최대 반폭.
    private float LineHalf(float worldWidth, float z, float maxPx) => Mathf.Clamp(.5f * worldWidth * focalPx / z, .55f * unit, maxPx * unit);

    private void Walls()
    {
        // 바탕: 덮인 구역 전체를 불투명하게(아래 벽 띠에 틈이 있어도 방 교체가 보이지 않게).
        Quad(new Vector2(area.xMin, area.yMin), new Vector2(area.xMax, area.yMin), new Vector2(area.xMax, area.yMax), new Vector2(area.xMin, area.yMax), wallFar);
        float fw = floorHalfWidth, fd = -floorDrop, cw = capHalfWidth, cr = capRise;
        for (int i = 0; i < DepthSteps; i++)
        {
            float za = DepthAt(i), zb = DepthAt(i + 1);
            float ka = Fog(za), kb = Fog(zb);
            WallBand(-fw, fd, fw, fd, za, zb, ka * .62f, kb * .62f);    // 바닥(가장 어둡다)
            WallBand(fw, fd, cw, cr, za, zb, ka, kb);                    // 오른쪽 벽
            WallBand(cw, cr, -cw, cr, za, zb, ka * .8f, kb * .8f);       // 천장
            WallBand(-cw, cr, -fw, fd, za, zb, ka, kb);                  // 왼쪽 벽
        }
    }

    private void WallBand(float x0, float y0, float x1, float y1, float za, float zb, float ka, float kb)
    {
        Color32 ca = Color32.Lerp(wallFar, wallNear, ka), cb = Color32.Lerp(wallFar, wallNear, kb);
        Quad(P(x0, y0, za), P(x1, y1, za), P(x1, y1, zb), P(x0, y0, zb), ca, ca, cb, cb);
    }

    // 갱도 길이 방향 안내선: 벽이 만나는 모서리 4줄 + 옆벽 판자 줄·천장 케이블(더 흐림). 모두 소실점으로 모인다.
    private void Guides()
    {
        float fw = floorHalfWidth, fd = -floorDrop, cw = capHalfWidth, cr = capRise;
        Guide(-fw, fd, .55f); Guide(fw, fd, .55f); Guide(cw, cr, .55f); Guide(-cw, cr, .55f);
        for (int side = -1; side <= 1; side += 2)
            for (int j = 1; j <= 2; j++)
            {
                float t = j / 3f;
                Guide(side * Mathf.Lerp(fw, cw, t), Mathf.Lerp(fd, cr, t), .26f);
            }
        Guide(-.5f * cw, cr, .3f);
        Guide(.5f * cw, cr, .3f);
    }

    private void Guide(float x, float y, float strength)
    {
        for (int i = 0; i < DepthSteps; i++)
        {
            float za = DepthAt(i), zb = DepthAt(i + 1);
            Segment(P(x, y, za), P(x, y, zb), LineHalf(.02f, za, 2.5f), LineHalf(.02f, zb, 2.5f),
                Fade(dim, Fog(za) * strength), Fade(dim, Fog(zb) * strength));
        }
    }

    private void Floor()
    {
        float fd = -floorDrop;
        // 침목: 먼 것부터(가까운 것이 위에 그려진다). 검은 몸체 + 앞 모서리 흐린 선.
        int first = Mathf.CeilToInt((travel + nearDepth) / sleeperSpacing), last = Mathf.FloorToInt((travel + farDepth) / sleeperSpacing);
        for (int k = last; k >= first; k--)
        {
            float z = k * sleeperSpacing - travel, z2 = z + .16f;
            float near = NearFade(z), light = Fog(z) * near;
            if (near <= .01f) continue;
            const float w = .78f;
            Quad(P(-w, fd, z), P(w, fd, z), P(w, fd, z2), P(-w, fd, z2), Fade(body, near));
            var edge = Fade(dim, light * .55f);
            Segment(P(-w, fd, z), P(w, fd, z), LineHalf(.012f, z, 1.6f), LineHalf(.012f, z, 1.6f), edge, edge);
        }
        // 레일 두 줄: 소실점으로 모인다. 검은 몸체 위에 윗면 선 — 광차 모드에서는 밝게 빛난다.
        var top = cartMode ? glow : dim;
        float strength = cartMode ? .95f : .6f;
        for (int side = -1; side <= 1; side += 2)
        {
            float x = side * railHalfGauge;
            for (int i = 0; i < DepthSteps; i++)
            {
                float za = DepthAt(i), zb = DepthAt(i + 1);
                Segment(P(x, fd + .05f, za), P(x, fd + .05f, zb), LineHalf(.07f, za, 40f), LineHalf(.07f, zb, 40f), body, body);
                Segment(P(x, fd + .08f, za), P(x, fd + .08f, zb), LineHalf(.022f, za, 6f), LineHalf(.022f, zb, 6f),
                    Fade(top, Fog(za) * strength), Fade(top, Fog(zb) * strength));
            }
        }
    }

    private void Frames()
    {
        int first = Mathf.CeilToInt((travel + nearDepth) / frameSpacing), last = Mathf.FloorToInt((travel + farDepth) / frameSpacing);
        for (int k = last; k >= first; k--)
        {
            float z = k * frameSpacing - travel;
            float near = NearFade(z);
            if (near <= .01f) continue;
            Frame(k, z, Fog(z) * near, near);
        }
    }

    // 지보 프레임 하나: 안쪽으로 조금 기운 기둥 2개 + 천장 보. 검은 몸체에 바깥·안쪽 흰 테두리, 속 빈 단면은 흐린 지그재그 가새,
    // 이음매에 붉은 볼트 점, lampEvery번째 프레임마다 매단 붉은 등.
    private void Frame(int index, float z, float light, float near)
    {
        float fw = floorHalfWidth, fd = -floorDrop, cw = capHalfWidth, cr = capRise, m = memberWidth;
        float lw = LineHalf(.022f, z, 5f), lwDim = LineHalf(.013f, z, 3f);
        var fill = Fade(body, near);
        var edge = Fade(glow, light);
        var brace = Fade(dim, light * .8f);
        for (int side = -1; side <= 1; side += 2)
        {
            Vector2 outerBottom = P(side * fw, fd, z), innerBottom = P(side * (fw - m), fd, z);
            Vector2 outerTop = P(side * cw, cr, z), innerTop = P(side * (cw - m), cr, z);
            Quad(outerBottom, innerBottom, innerTop, outerTop, fill);
            Segment(outerBottom, outerTop, lw, lw, edge, edge);
            Segment(innerBottom, innerTop, lw, lw, edge, edge);
            const int zig = 5;
            for (int j = 0; j < zig; j++)
            {
                float t0 = j / (float)zig, t1 = (j + 1) / (float)zig;
                bool even = j % 2 == 0;
                Vector2 a = even ? Vector2.Lerp(outerBottom, outerTop, t0) : Vector2.Lerp(innerBottom, innerTop, t0);
                Vector2 b = even ? Vector2.Lerp(innerBottom, innerTop, t1) : Vector2.Lerp(outerBottom, outerTop, t1);
                Segment(a, b, lwDim, lwDim, brace, brace);
            }
        }
        // 천장 보(양 끝이 기둥 밖으로 조금 나온다)
        const float over = .14f;
        Vector2 low0 = P(-cw - over, cr, z), low1 = P(cw + over, cr, z), high1 = P(cw + over, cr + m, z), high0 = P(-cw - over, cr + m, z);
        Quad(low0, low1, high1, high0, fill);
        Segment(low0, low1, lw, lw, edge, edge);
        Segment(high0, high1, lw, lw, edge, edge);
        const int capZig = 8;
        for (int j = 0; j < capZig; j++)
        {
            float u0 = j / (float)capZig, u1 = (j + 1) / (float)capZig;
            bool even = j % 2 == 0;
            Vector2 a = even ? Vector2.Lerp(low0, low1, u0) : Vector2.Lerp(high0, high1, u0);
            Vector2 b = even ? Vector2.Lerp(high0, high1, u1) : Vector2.Lerp(low0, low1, u1);
            Segment(a, b, lwDim, lwDim, brace, brace);
        }
        // 이음매의 붉은 볼트 점
        float scale = focalPx / z;
        var red = Fade(signal, light);
        for (int side = -1; side <= 1; side += 2)
        {
            Vector2 joint = P(side * (cw - m * .5f), cr + m * .5f, z);
            Halo(joint, .11f * scale, Fade(signal, light * .3f));
            Dot(joint, Mathf.Max(1.1f * unit, .032f * scale), red);
        }
        // 매단 붉은 등(전선 + 속 빈 등갓 테두리 + 붉은 심 + 번짐)
        if (((index % lampEvery) + lampEvery) % lampEvery == 0)
        {
            Vector2 hook = P(0f, cr, z), lamp = P(0f, cr - .3f, z);
            Segment(hook, lamp, lwDim, lwDim, brace, brace);
            float r = .07f * scale;
            Halo(lamp, .62f * scale, Fade(signal, light * .32f));
            Ring(lamp, r * 1.35f, lwDim, Fade(glow, light * .9f));
            Dot(lamp, r * .7f, red);
        }
    }

    // 소실점에서 퍼지는 속도선(바깥으로 갈수록 빨라지고 길어진다).
    private void Streaks()
    {
        if (speedLines <= 0) return;
        float reach = .5f * Mathf.Sqrt(area.width * area.width + area.height * area.height) + 40f * unit;
        for (int i = 0; i < speedLines; i++)
        {
            float angle = Hash(i, 1) * Mathf.PI * 2f;
            var dir = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
            float phase = Mathf.Repeat(Hash(i, 2) + clock * speedLineRate * (.75f + .5f * Hash(i, 3)), 1f);
            float r0 = Mathf.Lerp(.06f, 1f, phase * phase) * reach;
            float length = r0 * (.14f + .12f * Hash(i, 4));
            float fade = Mathf.Clamp01(phase * 3f) * (1f - Smooth(Mathf.Clamp01((phase - .8f) / .2f)));
            var tip = glow; tip.a = (byte)((30f + 55f * Hash(i, 5)) * fade);
            var tail = tip; tail.a = 0;
            Segment(vp + dir * r0, vp + dir * (r0 + length), .35f * unit, (.8f + .6f * Hash(i, 6)) * unit, tail, tip);
        }
    }

    // 광차 바퀴 불꽃: 앞바퀴(화면 아래 레일) 자리에서 바깥·위로 튀었다가 떨어진다. 몰아쳤다 잦아드는 묶음으로 나온다.
    private void Sparks()
    {
        if (sparks <= 0) return;
        float burst = Mathf.Clamp01(.55f + .55f * Mathf.Sin(clock * 5.3f) * Mathf.Sin(clock * 2.1f + 1.3f));
        var gravity = new Vector2(0f, -2300f * unit);
        for (int i = 0; i < sparks; i++)
        {
            if (Hash(i, 7) > burst) continue;
            float side = (i & 1) == 0 ? -1f : 1f;
            Vector2 origin = P(side * railHalfGauge, -floorDrop + .08f, SparkDepth);
            float life = .26f + .2f * Hash(i, 8);
            float phase = Mathf.Repeat(clock / life + Hash(i, 9), 1f);
            float t = phase * life;
            var v0 = new Vector2(side * (180f + 560f * Hash(i, 10)), 140f + 460f * Hash(i, 11)) * unit;
            Vector2 pos = origin + v0 * t + .5f * gravity * t * t;
            Vector2 vel = v0 + gravity * t;
            var hot = Color32.Lerp(spark, signal, phase); hot.a = (byte)(255f * (1f - phase));
            var cool = hot; cool.a = 0;
            Segment(pos - vel * .03f, pos, .4f * unit, 1.5f * unit, cool, hot);
        }
    }

    private void Vignette()
    {
        if (vignetteAlpha <= 0) return;
        var dark = new Color32(0, 0, 0, (byte)vignetteAlpha);
        var none = new Color32(0, 0, 0, 0);
        float wx = .2f * area.width, wy = .2f * area.height;
        float x0 = area.xMin, x1 = area.xMax, y0 = area.yMin, y1 = area.yMax;
        Quad(new Vector2(x0, y0), new Vector2(x0 + wx, y0), new Vector2(x0 + wx, y1), new Vector2(x0, y1), dark, none, none, dark);
        Quad(new Vector2(x1 - wx, y0), new Vector2(x1, y0), new Vector2(x1, y1), new Vector2(x1 - wx, y1), none, dark, dark, none);
        Quad(new Vector2(x0, y0), new Vector2(x1, y0), new Vector2(x1, y0 + wy), new Vector2(x0, y0 + wy), dark, dark, none, none);
        Quad(new Vector2(x0, y1 - wy), new Vector2(x1, y1 - wy), new Vector2(x1, y1), new Vector2(x0, y1), none, none, dark, dark);
    }

    // ───────────── 입구·출구 ─────────────

    // 갱도 입구: 덮인 사각형 안쪽 가장자리에 두른 검은 지보 틀(화면을 다 덮으면 화면 밖).
    private void EntryPortal()
    {
        if (entryScale >= .999f) return;
        float t = portalBand * area.height * entryScale;
        if (entryRect.width <= 2f * t || entryRect.height <= 2f * t) return;
        PortalFrame(entryRect, t, true);
    }

    // 갱도 출구: 출구 둘레의 검은 지보 틀과, 틀에서 갱도 안으로 번지는 바깥 빛.
    private void ExitPortal()
    {
        if (!hasExit) return;
        float t = portalBand * area.height * exitScale;
        Rect hole = exitRect;
        Rect frame = Grow(hole, t), spill = Grow(hole, t * 4f);
        var light = glow; light.a = 110;
        var none = glow; none.a = 0;
        GradientRing(frame, spill, light, none);
        PortalFrame(hole, t, false);
    }

    // r의 안쪽(inside) 또는 바깥에 두께 t의 검은 틀: 흰 테두리 두 줄 + 가운데 흐린 선(속 빈 단면) + 위 두 모서리의 붉은 등.
    private void PortalFrame(Rect r, float t, bool inside)
    {
        Rect outer = inside ? r : Grow(r, t);
        Rect inner = inside ? Grow(r, -t) : r;
        RectFill(outer.xMin, inner.yMax, outer.xMax, outer.yMax, body);
        RectFill(outer.xMin, outer.yMin, outer.xMax, inner.yMin, body);
        RectFill(outer.xMin, inner.yMin, inner.xMin, inner.yMax, body);
        RectFill(inner.xMax, inner.yMin, outer.xMax, inner.yMax, body);
        float w = Mathf.Max(.8f * unit, .045f * t), wDim = Mathf.Max(.6f * unit, .025f * t);
        Outline(outer, w, glow);
        Outline(inner, w, glow);
        Outline(Grow(outer, -t * .5f), wDim, dim);
        float r0 = Mathf.Max(1.2f * unit, .16f * t);
        Lamp(new Vector2(outer.xMin + t * .5f, outer.yMax - t * .5f), r0);
        Lamp(new Vector2(outer.xMax - t * .5f, outer.yMax - t * .5f), r0);
    }

    private void Lamp(Vector2 center, float radius)
    {
        Halo(center, radius * 5f, Fade(signal, .35f));
        Dot(center, radius, signal);
    }

    private static Rect Grow(Rect r, float by) => new Rect(r.xMin - by, r.yMin - by, r.width + 2f * by, r.height + 2f * by);

    // ───────────── 도형 → 덮인 조각마다 잘라 그리기 ─────────────

    private void RectFill(float x0, float y0, float x1, float y1, Color32 color)
    {
        if (x1 - x0 <= 0f || y1 - y0 <= 0f) return;
        Quad(new Vector2(x0, y0), new Vector2(x1, y0), new Vector2(x1, y1), new Vector2(x0, y1), color);
    }

    private void Outline(Rect r, float half, Color32 color)
    {
        Vector2 a = new Vector2(r.xMin, r.yMin), b = new Vector2(r.xMax, r.yMin), c = new Vector2(r.xMax, r.yMax), d = new Vector2(r.xMin, r.yMax);
        Segment(a, b, half, half, color, color);
        Segment(b, c, half, half, color, color);
        Segment(c, d, half, half, color, color);
        Segment(d, a, half, half, color, color);
    }

    // 안쪽 사각형 테두리(inner 색)에서 바깥 사각형 테두리(outer 색)로 번지는 네 띠.
    private void GradientRing(Rect inner, Rect outer, Color32 innerColor, Color32 outerColor)
    {
        Vector2 i0 = new Vector2(inner.xMin, inner.yMin), i1 = new Vector2(inner.xMax, inner.yMin), i2 = new Vector2(inner.xMax, inner.yMax), i3 = new Vector2(inner.xMin, inner.yMax);
        Vector2 o0 = new Vector2(outer.xMin, outer.yMin), o1 = new Vector2(outer.xMax, outer.yMin), o2 = new Vector2(outer.xMax, outer.yMax), o3 = new Vector2(outer.xMin, outer.yMax);
        Quad(i0, i1, o1, o0, innerColor, innerColor, outerColor, outerColor);
        Quad(i1, i2, o2, o1, innerColor, innerColor, outerColor, outerColor);
        Quad(i2, i3, o3, o2, innerColor, innerColor, outerColor, outerColor);
        Quad(i3, i0, o0, o3, innerColor, innerColor, outerColor, outerColor);
    }

    private void Dot(Vector2 center, float radius, Color32 color)
    {
        for (int i = 0; i < 8; i++)
        {
            shape[i] = center + Octagon[i] * radius;
            shapeColor[i] = color;
        }
        Emit(8);
    }

    // 가운데가 color이고 바깥으로 투명해지는 번짐(삼각형 8개).
    private void Halo(Vector2 center, float radius, Color32 color)
    {
        if (color.a == 0) return;
        var clear = color; clear.a = 0;
        for (int i = 0; i < 8; i++)
            Tri(center, center + Octagon[i] * radius, center + Octagon[(i + 1) & 7] * radius, color, clear, clear);
    }

    private void Ring(Vector2 center, float radius, float half, Color32 color)
    {
        for (int i = 0; i < 8; i++)
            Segment(center + Octagon[i] * radius, center + Octagon[(i + 1) & 7] * radius, half, half, color, color);
    }

    // a → b 선(반폭 wa → wb, 색 ca → cb).
    private void Segment(Vector2 a, Vector2 b, float wa, float wb, Color32 ca, Color32 cb)
    {
        Vector2 d = b - a;
        float length = d.magnitude;
        if (length < 1e-3f) return;
        Vector2 n = new Vector2(-d.y, d.x) / length;
        Quad(a - n * wa, a + n * wa, b + n * wb, b - n * wb, ca, ca, cb, cb);
    }

    private void Quad(Vector2 a, Vector2 b, Vector2 c, Vector2 d, Color32 color) => Quad(a, b, c, d, color, color, color, color);

    private void Quad(Vector2 a, Vector2 b, Vector2 c, Vector2 d, Color32 ca, Color32 cb, Color32 cc, Color32 cd)
    {
        shape[0] = a; shape[1] = b; shape[2] = c; shape[3] = d;
        shapeColor[0] = ca; shapeColor[1] = cb; shapeColor[2] = cc; shapeColor[3] = cd;
        Emit(4);
    }

    private void Tri(Vector2 a, Vector2 b, Vector2 c, Color32 ca, Color32 cb, Color32 cc)
    {
        shape[0] = a; shape[1] = b; shape[2] = c;
        shapeColor[0] = ca; shapeColor[1] = cb; shapeColor[2] = cc;
        Emit(3);
    }

    // shape[0..n)의 볼록 다각형을 덮인 조각마다 잘라(Sutherland–Hodgman, 축 정렬 4면) 부채꼴 삼각형으로 넣는다.
    private void Emit(int n)
    {
        if (n < 3 || target == null) return;
        byte alpha = 0;
        float minX = shape[0].x, maxX = minX, minY = shape[0].y, maxY = minY;
        for (int i = 0; i < n; i++)
        {
            Vector2 p = shape[i];
            if (p.x < minX) minX = p.x; if (p.x > maxX) maxX = p.x;
            if (p.y < minY) minY = p.y; if (p.y > maxY) maxY = p.y;
            if (shapeColor[i].a > alpha) alpha = shapeColor[i].a;
        }
        if (alpha == 0) return;
        for (int k = 0; k < pieceCount; k++)
        {
            Rect r = pieces[k];
            if (maxX <= r.xMin || minX >= r.xMax || maxY <= r.yMin || minY >= r.yMax) continue;
            for (int i = 0; i < n; i++) { polyA[i] = shape[i]; colorA[i] = shapeColor[i]; }
            int m = ClipInto(polyA, colorA, n, polyB, colorB, 0, r.xMin, 1f);
            m = ClipInto(polyB, colorB, m, polyA, colorA, 0, r.xMax, -1f);
            m = ClipInto(polyA, colorA, m, polyB, colorB, 1, r.yMin, 1f);
            m = ClipInto(polyB, colorB, m, polyA, colorA, 1, r.yMax, -1f);
            if (m < 3) continue;
            int start = target.currentVertCount;
            for (int i = 0; i < m; i++)
            {
                var c = colorA[i];
                if (alphaScale < 1f) c.a = (byte)(c.a * alphaScale);
                target.AddVert(new Vector3(polyA[i].x, polyA[i].y, 0f), c, Vector2.zero);
            }
            for (int i = 1; i < m - 1; i++) target.AddTriangle(start, start + i, start + i + 1);
        }
    }

    // 한 축 경계로 자른다(sign +1: 값 ≥ bound 쪽을 남김, -1: 값 ≤ bound 쪽). 볼록 다각형은 한 번에 점이 최대 하나 늘어난다.
    private static int ClipInto(Vector2[] src, Color32[] srcColor, int n, Vector2[] dst, Color32[] dstColor, int axis, float bound, float sign)
    {
        int m = 0;
        for (int i = 0; i < n; i++)
        {
            int j = i + 1 == n ? 0 : i + 1;
            Vector2 a = src[i], b = src[j];
            float da = sign * (a[axis] - bound), db = sign * (b[axis] - bound);
            bool inA = da >= 0f, inB = db >= 0f;
            if (inA && m < dst.Length) { dst[m] = a; dstColor[m] = srcColor[i]; m++; }
            if (inA != inB && m < dst.Length)
            {
                float t = da / (da - db);
                dst[m] = Vector2.LerpUnclamped(a, b, t);
                dstColor[m] = Color32.Lerp(srcColor[i], srcColor[j], t);
                m++;
            }
        }
        return m;
    }

    private static Color32 Fade(Color32 color, float k)
    {
        color.a = (byte)Mathf.Clamp(color.a * k, 0f, 255f);
        return color;
    }

    private static float Smooth(float t)
    {
        t = Mathf.Clamp01(t);
        return t * t * (3f - 2f * t);
    }

    private static float Hash(int index, int salt)
    {
        float v = Mathf.Sin(index * 12.9898f + salt * 78.233f) * 43758.5453f;
        return v - Mathf.Floor(v);
    }

    private static Vector2[] BuildOctagon()
    {
        var points = new Vector2[8];
        for (int i = 0; i < 8; i++)
        {
            float a = (i + .5f) * Mathf.PI / 4f;
            points[i] = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
        }
        return points;
    }
}
