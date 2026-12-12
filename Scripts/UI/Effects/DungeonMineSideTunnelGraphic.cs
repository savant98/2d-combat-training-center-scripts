using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 폐광 옆모습 갱도 통과 화면(2026-12-12 폐광 3차 누락 보완 B1 — 사용자 결정 'B 옆모습 갱도 통과', 3차 0절 '방 이동 연출 전체 변화').
/// 옆에서 본 갱도 단면을 생성 Mesh로 그린다: 뒤 암반(흐린 덩어리·먼 갱도 등, 시차 backParallax) → 가운데 목재 지보 기둥·강철 캡 보·뒤 널판·바닥 침목·레일·
/// 매단 주황 갱도 등(시차 1) → 앞 기둥(흐린 검은 실루엣, 시차 frontParallax — 같은 컴포넌트를 Front 층으로 하나 더 둔다).
/// 채운 물체·명암(갱도 등에서 멀수록 어둡다)·흐림 깊이·은은한 주황 빛만 쓰고 흰 발광선·붉은 점은 없다(3차 흰 발광 전면 취소).
/// </summary>
/// <remarks>
/// - 덮기·걷기: 그리는 Mesh는 늘 화면 전체이고, 공통 부모의 RectMask2D(clip) 안쪽 여백으로 덮인 구역만 보인다. 덮기(Head)는 진행 방향 쪽 끝에서
///   부드러운 경계(edgeSoftness)로 밀려와 덮고, 걷기(Tail)는 반대쪽부터 걷혀 갱도가 진행 방향으로 빠져나간다. Head 1·Tail 0이면 경계까지 화면 밖이라 전부 불투명하다.
/// - 같은 clip 안에서 장면 층 → 인물·광차(DungeonPassageSubjectView) → 앞 기둥 층 순서로 그린다. 장면 층이 진행 방향·흐름·광차 모드를 앞 층에 넘긴다.
/// - 좌표는 칸 단위(화면 높이 = viewCells칸). 진행 방향 −1이면 흐름이 반대로 가고 인물 자리가 거울로 바뀐다(갱도 단면은 좌우 대칭).
///   세로 출입구(위·아래)도 가로 흐름으로 보여 준다(진행 방향의 x 부호, 0이면 오른쪽).
/// - 정점 색은 UI Canvas(정점 색 감마 공간)의 sRGB 값이다. 흐름은 오버레이가 실제 시간으로 넘긴다(Advance).
/// </remarks>
public sealed class DungeonMineSideTunnelGraphic : DungeonTunnelGraphic
{
    public enum Layer { Scene, Front }

    [Header("층")]
    [SerializeField, Tooltip("Scene = 뒤 암반·가운데 지보·레일·등(오버레이가 구동), Front = 앞 기둥(장면 층이 상태를 넘긴다).")] private Layer layer = Layer.Scene;
    [SerializeField, Tooltip("앞 기둥 층(같은 컴포넌트, Front). 장면 층만 쓴다.")] private DungeonMineSideTunnelGraphic front;
    [SerializeField, Tooltip("덮인 구역만 보이게 자르는 RectMask2D(장면·인물·앞 기둥의 공통 부모). 장면 층만 쓴다.")] private RectMask2D clip;

    [Header("화면 배율·갱도 단면(칸)")]
    [SerializeField, Min(4f), Tooltip("화면 높이에 들어가는 칸 수(게임 화면과 비슷한 배율).")] private float viewCells = 11f;
    [SerializeField, Tooltip("레일 윗면 높이(화면 아래에서 칸).")] private float floorY = 2.8f;
    [SerializeField, Tooltip("캡 보 아랫면 높이(화면 아래에서 칸).")] private float ceilingY = 8.9f;
    [SerializeField, Min(2f), Tooltip("지보 틀 간격(칸).")] private float bay = 7f;
    [SerializeField, Range(1, 4), Tooltip("지보 몇 칸마다 갱도 등을 매다는지.")] private int lampEvery = 2;
    [SerializeField, Min(.5f), Tooltip("갱도 등 빛이 1/e로 줄어드는 거리(칸).")] private float lampReach = 3.2f;
    [SerializeField, Min(1f), Tooltip("갱도 등 주위 주황 빛 반지름(칸).")] private float glowRadius = 5.5f;

    [Header("흐름")]
    [SerializeField, Min(0f), Tooltip("가운데 층이 지나가는 빠르기(칸/초).")] private float travelSpeed = 16f;
    [SerializeField, Range(0f, 1f), Tooltip("뒤 암반 시차(가운데 층 대비).")] private float backParallax = .35f;
    [SerializeField, Range(1f, 3f), Tooltip("앞 기둥 시차(가운데 층 대비).")] private float frontParallax = 1.6f;
    [SerializeField, Min(4f), Tooltip("앞 기둥 간격(칸).")] private float frontSpacing = 19f;
    [SerializeField, Range(.01f, .3f), Tooltip("덮기·걷기 경계를 흐리는 폭(화면 폭 대비).")] private float edgeSoftness = .08f;

    [Header("인물·광차")]
    [SerializeField, Tooltip("광차 모드: 빠른 흐름·전조등 원뿔·바퀴 불꽃·속도선(인물·광차 그림은 DungeonPassageSubjectView).")] private bool cartMode;
    [SerializeField, Range(.1f, .9f), Tooltip("인물·광차 기준 x(화면 폭 비율 — 진행 방향 +1 기준, −1이면 거울).")] private float subjectX = .45f;
    [SerializeField, Range(0, 40), Tooltip("속도선 수(광차 모드).")] private int speedLines;
    [SerializeField, Range(0, 60), Tooltip("바퀴 불꽃 수(광차 모드).")] private int sparks;
    [SerializeField, Tooltip("광차 바퀴 자리(광차 기준점에서 칸, 진행 방향 +1 기준) — 불꽃이 튀는 곳.")] private float[] wheelXs = { -2.45f, -1.2833f, 1.1472f, 2.3528f };
    [SerializeField, Tooltip("앞 전조등 자리(광차 기준점에서 칸, 진행 방향 +1 기준).")] private Vector2 headlightAt = new Vector2(3.2125f, 1.6f);

    [Header("색(sRGB — UI 정점 색)")]
    [SerializeField] private Color32 rockFar = new Color32(0x0c, 0x0b, 0x0a, 255);
    [SerializeField] private Color32 rockBack = new Color32(0x17, 0x15, 0x13, 255);
    [SerializeField] private Color32 rockLump = new Color32(0x24, 0x20, 0x1c, 255);
    [SerializeField] private Color32 rockFloor = new Color32(0x10, 0x0e, 0x0d, 255);
    [SerializeField] private Color32 timber = new Color32(0x60, 0x54, 0x46, 255);
    [SerializeField] private Color32 timberDark = new Color32(0x3a, 0x32, 0x2a, 255);
    [SerializeField] private Color32 steel = new Color32(0x5c, 0x60, 0x66, 255);
    [SerializeField] private Color32 steelTop = new Color32(0x96, 0x9a, 0xa0, 255);
    [SerializeField] private Color32 rail = new Color32(0x7a, 0x7c, 0x82, 255);
    [SerializeField] private Color32 lamp = new Color32(0xff, 0xc4, 0x76, 255);
    [SerializeField] private Color32 lampGlow = new Color32(0xe2, 0x80, 0x34, 255);
    [SerializeField, Range(0f, 1f)] private float glowAlpha = .3f;
    [SerializeField] private Color32 pillar = new Color32(0x0e, 0x0c, 0x0b, 235);
    [SerializeField] private Color32 headlight = new Color32(0xff, 0xec, 0xc8, 255);
    [SerializeField, Range(0f, 1f)] private float headlightAlpha = .2f;
    [SerializeField] private Color32 spark = new Color32(0xff, 0xc8, 0x5a, 255);
    [SerializeField] private Color32 speedLine = new Color32(0x46, 0x42, 0x3c, 150);
    [SerializeField, Range(0, 255), Tooltip("화면 위·아래 가장자리 어둡게.")] private int vignetteAlpha = 120;

    private static readonly Vector3 WarmTint = new Vector3(1.12f, .96f, .78f);

    private float travel, clock;
    private VertexHelper target;
    private Rect area;
    private float cell, widthCells;
    private readonly List<float> lampXs = new List<float>();

    public bool CartMode => cartMode;
    public Layer TunnelLayer => layer;
    public DungeonMineSideTunnelGraphic FrontLayer => front;
    public RectMask2D Clip => clip;
    /// <summary>지금까지 지나간 거리(칸, 가운데 층).</summary>
    public float Travel => travel;
    /// <summary>흐름 시계(실제 초).</summary>
    public float Clock => clock;
    /// <summary>1칸의 화면 길이(이 그래픽의 로컬 단위).</summary>
    public float CellPixels => rectTransform.rect.height / viewCells;
    /// <summary>인물·광차 기준점(레일 윗면, 이 그래픽의 로컬 좌표). 진행 방향 −1이면 거울 자리.</summary>
    public Vector2 SubjectPoint
    {
        get
        {
            var r = rectTransform.rect;
            float u = Direction < 0 ? 1f - subjectX : subjectX;
            return new Vector2(r.xMin + u * r.width, r.yMin + floorY * (r.height / viewCells));
        }
    }

    /// <summary>인물 자리에 닿는 갱도 등 빛(0~1 — 마지막으로 그린 흐름 기준). 인물·광차를 따라 그린 색의 명암에 쓴다.</summary>
    public float SubjectLight => lampXs.Count > 0 && cell > 0f ? Light(Anchor().x) : 0f;

    public override void ResetFlow()
    {
        travel = 0f;
        clock = 0f;
        SetVerticesDirty();
        Forward();
    }

    public override void Advance(float deltaTime)
    {
        if (deltaTime <= 0f) return;
        travel += travelSpeed * deltaTime;
        clock += deltaTime;
        if (Head > 0f && Tail < 1f) SetVerticesDirty();
        Forward();
    }

    // 장면 층이 앞 기둥 층에 진행 방향·흐름·덮기를 넘긴다(앞 층은 오버레이가 모른다).
    private void Forward()
    {
        if (layer != Layer.Scene || front == null || front == this) return;
        // 배율이 다르면 앞 기둥이 다른 크기로 흐른다 — 장면 층 값을 따른다.
        if (!Mathf.Approximately(front.viewCells, viewCells) || front.cartMode != cartMode)
        {
            front.viewCells = viewCells;
            front.cartMode = cartMode;
            front.SetVerticesDirty();
        }
        front.SetHeading(Heading);
        front.SetCoverage(Head, Tail);
        if (!Mathf.Approximately(front.travel, travel) || !Mathf.Approximately(front.clock, clock))
        {
            front.travel = travel;
            front.clock = clock;
            front.SetVerticesDirty();
        }
    }

    private void LateUpdate()
    {
        if (layer != Layer.Scene) return;
        Forward();
        ApplyClip();
    }

    /// <summary>
    /// 덮인 구역(진행 방향 +1: 오른쪽 끝에서 Head만큼, 왼쪽부터 Tail만큼 걷힘)을 clip의 안쪽 여백으로 정한다. 경계는 edgeSoftness 폭으로 흐리고,
    /// 다 덮으면 흐린 경계까지 화면 밖으로 밀어 화면 전체가 불투명하게 한다. 회귀 검사도 같은 값을 쓴다(CoveredSpan).
    /// </summary>
    public void ApplyClip()
    {
        if (clip == null) return;
        var r = rectTransform.rect;
        Vector2 span = CoveredSpan(r.width, out float soft);
        clip.softness = new Vector2Int(Mathf.RoundToInt(soft), 0);
        clip.padding = new Vector4(span.x, 0f, r.width - span.y, 0f);
    }

    /// <summary>화면 폭 width(로컬)에서 지금 덮인 x 구간(왼쪽 끝 0 기준, 흐린 경계 바깥 끝까지)과 흐림 폭. 덮인 것이 없으면 x ≥ y.</summary>
    public Vector2 CoveredSpan(float width, out float soft)
    {
        soft = Mathf.Max(1f, edgeSoftness * width);
        float span = width + soft * 2f;
        float lead = Head * span, trail = Tail * span;
        if (Direction >= 0)
            return new Vector2(Mathf.Max(width + soft - lead, -soft + trail), width + soft);
        return new Vector2(-soft, Mathf.Min(-soft + lead, width + soft - trail));
    }

    protected override void OnPopulateMesh(VertexHelper vh)
    {
        vh.Clear();
        area = rectTransform.rect;
        if (area.width < 1f || area.height < 1f) return;
        target = vh;
        cell = area.height / viewCells;
        widthCells = area.width / cell;
        float s = travel * Direction;
        CollectLamps(s);
        if (layer == Layer.Front)
        {
            Pillars(s * frontParallax);
            target = null;
            return;
        }
        BackRock(s * backParallax);
        Lagging(s);
        LampGlows();
        Supports(s);
        Lamps();
        FloorBand();
        Ties(s);
        Rails();
        if (cartMode)
        {
            Headlight();
            SpeedLines();
            Sparks();
        }
        Vignette();
        target = null;
    }

    // ───────────── 빛 ─────────────
    private void CollectLamps(float s)
    {
        lampXs.Clear();
        int i0 = Mathf.FloorToInt((s - glowRadius) / bay) - 1, i1 = Mathf.CeilToInt((s + widthCells + glowRadius) / bay) + 1;
        for (int i = i0; i <= i1; i++)
            if (Mod(i, lampEvery) == 0) lampXs.Add((i + .5f) * bay - s);
    }

    private float Light(float x)
    {
        float k = 0f;
        foreach (float lx in lampXs) k += Mathf.Exp(-Mathf.Abs(x - lx) / lampReach);
        return Mathf.Min(1f, k);
    }

    private static Color32 Lit(Color32 c, float k, float ambient, float gain, float warmth)
    {
        float m = ambient + k * gain, w = Mathf.Clamp01(k * warmth);
        return new Color32(
            (byte)Mathf.Clamp(c.r * m * Mathf.Lerp(1f, WarmTint.x, w), 0f, 255f),
            (byte)Mathf.Clamp(c.g * m * Mathf.Lerp(1f, WarmTint.y, w), 0f, 255f),
            (byte)Mathf.Clamp(c.b * m * Mathf.Lerp(1f, WarmTint.z, w), 0f, 255f), c.a);
    }

    // ───────────── 뒤 암반(시차 backParallax) ─────────────
    private void BackRock(float s)
    {
        float top = viewCells;
        Quad(0f, ceilingY + 1.2f, widthCells, top, rockFar);
        QuadV(0f, ceilingY - .6f, widthCells, ceilingY + 1.2f, rockBack, rockFar);
        QuadV(0f, floorY + .4f, widthCells, ceilingY - .6f, rockBack, rockBack);
        QuadV(0f, 0f, widthCells, floorY + .4f, rockFar, rockBack);
        // 흐린 암반 덩어리(천장 쪽·바닥 쪽) — 같은 무늬가 9칸마다 되풀이되고 시차로 천천히 흐른다.
        const float period = 9f;
        int j0 = Mathf.FloorToInt(s / period) - 1, j1 = Mathf.CeilToInt((s + widthCells) / period) + 1;
        for (int j = j0; j <= j1; j++)
        {
            float x = j * period - s;
            float h = Hash(j);
            var lump = Lit(rockLump, .0f, .85f + .3f * h, 0f, 0f);
            SoftBlob(new[] { new Vector2(x, ceilingY + .9f), new Vector2(x + 3.2f, ceilingY + 1.1f), new Vector2(x + 4.6f, ceilingY - .2f - .6f * h), new Vector2(x + 1.1f, ceilingY - .5f - .4f * h) }, lump, .7f);
            SoftBlob(new[] { new Vector2(x + 4.5f, floorY + .2f), new Vector2(x + 7.3f, floorY + .3f), new Vector2(x + 8f, floorY + 1.3f + .5f * h), new Vector2(x + 5f, floorY + .9f + .6f * h) }, lump, .6f);
            // 먼 갱도 등(작고 흐린 주황)
            if (Mod(j, 2) == 0) Glow(x + 2.2f, ceilingY - 1.4f, 1.1f, WithAlpha(lampGlow, 46), 14);
        }
    }

    // ───────────── 가운데 층: 뒤 널판·지보·등·바닥·레일 ─────────────
    private void Lagging(float s)
    {
        int i0 = Mathf.FloorToInt(s / bay) - 1, i1 = Mathf.CeilToInt((s + widthCells) / bay) + 1;
        for (int i = i0; i <= i1; i++)
        {
            float x0 = i * bay - s + .35f, x1 = (i + 1) * bay - s - .35f;
            for (int p = 0; p < 4; p++)
            {
                float y0 = ceilingY - .55f - p * 1.35f, y1 = y0 - .85f;
                if (y1 < floorY + .5f) break;
                for (int g = 0; g < 4; g++)
                {
                    float a = Mathf.Lerp(x0, x1, g / 4f), b = Mathf.Lerp(x0, x1, (g + 1) / 4f);
                    QuadH(a, y1, b, y0, Lit(timberDark, Light(a), .06f, .38f, .35f), Lit(timberDark, Light(b), .06f, .38f, .35f));
                }
            }
        }
    }

    private void LampGlows()
    {
        foreach (float lx in lampXs)
            Glow(lx, ceilingY - 1.15f, glowRadius, WithAlpha(lampGlow, (byte)(glowAlpha * 255f)), 28);
    }

    private void Supports(float s)
    {
        int i0 = Mathf.FloorToInt(s / bay) - 1, i1 = Mathf.CeilToInt((s + widthCells) / bay) + 1;
        for (int i = i0; i <= i1; i++)
        {
            float x = i * bay - s;
            float k = Light(x);
            // 목재 기둥(채운 몸체 + 빛 쪽 모서리 — 빛은 늘 갱도 등 쪽).
            Quad(x - .3f, floorY - .15f, x + .3f, ceilingY, Lit(timber, k, .05f, .75f, .6f));
            float side = LampSide(x);
            float edge0 = side < 0 ? x - .3f : x + .14f;
            Quad(edge0, floorY - .15f, edge0 + .16f, ceilingY, Lit(timber, k, .06f, 1.1f, .8f));
            // 강철 캡 보(위 밝은 면).
            float b0 = x - bay * .5f, b1 = x + bay * .5f;
            for (int g = 0; g < 4; g++)
            {
                float a = Mathf.Lerp(b0, b1, g / 4f), b = Mathf.Lerp(b0, b1, (g + 1) / 4f);
                QuadH(a, ceilingY, b, ceilingY + .42f, Lit(steel, Light(a), .05f, .8f, .5f), Lit(steel, Light(b), .05f, .8f, .5f));
                QuadH(a, ceilingY + .42f, b, ceilingY + .55f, Lit(steelTop, Light(a), .05f, .9f, .55f), Lit(steelTop, Light(b), .05f, .9f, .55f));
            }
            // 기둥 발치 받침(바닥 쪽 강철 판).
            Quad(x - .42f, floorY - .3f, x + .42f, floorY - .1f, Lit(steel, k, .05f, .6f, .4f));
        }
    }

    // x 자리에서 가장 가까운 갱도 등이 어느 쪽인지(−1 왼쪽, +1 오른쪽).
    private float LampSide(float x)
    {
        float best = float.MaxValue, side = -1f;
        foreach (float lx in lampXs)
        {
            float d = Mathf.Abs(lx - x);
            if (d < best) { best = d; side = Mathf.Sign(lx - x); }
        }
        return side;
    }

    private void Lamps()
    {
        foreach (float lx in lampXs)
        {
            float y = ceilingY - 1.15f;
            Quad(lx - .04f, y + .2f, lx + .04f, ceilingY, Lit(steel, .6f, .1f, .5f, 0f));
            Quad(lx - .2f, y + .15f, lx + .2f, y + .28f, Lit(steel, .8f, .1f, .7f, .3f));
            Glow(lx, y, .75f, WithAlpha(lamp, 150), 16);
            Glow(lx, y, .24f, lamp, 12);
        }
    }

    private void FloorBand()
    {
        const float step = 1f;
        for (float x = -1f; x < widthCells + 1f; x += step)
        {
            QuadH(x, 0f, x + step, floorY - .28f, Lit(rockFloor, Light(x) * .4f, .9f, .6f, .3f), Lit(rockFloor, Light(x + step) * .4f, .9f, .6f, .3f));
            QuadH(x, floorY - .45f, x + step, floorY - .28f, Lit(timberDark, Light(x), .05f, .3f, .3f), Lit(timberDark, Light(x + step), .05f, .3f, .3f));
        }
    }

    private void Ties(float s)
    {
        const float spacing = .9f;
        int i0 = Mathf.FloorToInt(s / spacing) - 1, i1 = Mathf.CeilToInt((s + widthCells) / spacing) + 1;
        for (int i = i0; i <= i1; i++)
        {
            float x = i * spacing - s;
            Quad(x, floorY - .42f, x + .5f, floorY - .14f, Lit(timberDark, Light(x), .06f, .55f, .4f));
        }
    }

    private void Rails()
    {
        const float step = 1f;
        float warm = cartMode ? 1.2f : .8f;
        for (float x = -1f; x < widthCells + 1f; x += step)
        {
            QuadH(x, floorY - .14f, x + step, floorY, Lit(rail, Light(x), .08f, .65f, warm), Lit(rail, Light(x + step), .08f, .65f, warm));
            QuadH(x, floorY - .03f, x + step, floorY, Lit(steelTop, Light(x), .08f, .7f, warm), Lit(steelTop, Light(x + step), .08f, .7f, warm));
        }
    }

    // ───────────── 광차 모드 ─────────────
    private Vector2 Anchor()
    {
        float u = Direction < 0 ? 1f - subjectX : subjectX;
        return new Vector2(u * widthCells, floorY);
    }

    private void Headlight()
    {
        Vector2 at = Anchor() + new Vector2(headlightAt.x * Direction, headlightAt.y);
        float edge = Direction > 0 ? widthCells + 1f : -1f;
        var c = WithAlpha(headlight, (byte)(headlightAlpha * 255f));
        var clear = WithAlpha(headlight, 0);
        int i = target.currentVertCount;
        target.AddVert(P(at.x, at.y), c, Vector4.zero);
        target.AddVert(P(edge, at.y + 2.6f), clear, Vector4.zero);
        target.AddVert(P(edge, at.y - 1.7f), clear, Vector4.zero);
        target.AddTriangle(i, i + 1, i + 2);
        Glow(at.x, at.y, .9f, WithAlpha(headlight, 120), 12);
    }

    private void SpeedLines()
    {
        for (int n = 0; n < speedLines; n++)
        {
            float h = Hash(n * 7 + 3), y = Mathf.Lerp(floorY + .6f, ceilingY - .4f, Hash(n * 13 + 1));
            float speed = 1.6f + h * 1.4f, length = 1.5f + h * 3f;
            float x = Mod(h * widthCells * 3f - travel * speed * Direction, widthCells + length * 2f) - length;
            var c = speedLine;
            QuadH(x, y, x + length, y + .05f, Direction > 0 ? WithAlpha(c, 0) : c, Direction > 0 ? c : WithAlpha(c, 0));
        }
    }

    private void Sparks()
    {
        Vector2 at = Anchor();
        for (int n = 0; n < sparks; n++)
        {
            float wheel = wheelXs.Length > 0 ? wheelXs[n % wheelXs.Length] : 0f;
            float life = Mod(clock * 3.2f + Hash(n * 5 + 2), 1f);
            float h = Hash(n * 11 + 7);
            float x0 = at.x + wheel * Direction, y0 = floorY + .04f;
            float length = (.35f + h * .9f) * (1f - life);
            Vector2 dir = new Vector2(-Direction, .25f + h * .6f).normalized;
            Vector2 a = new Vector2(x0, y0) + dir * life * 1.4f, b = a + dir * length;
            byte alpha = (byte)(255f * (1f - life));
            Segment(a, b, .05f, WithAlpha(spark, alpha));
        }
    }

    // ───────────── 앞 기둥(Front 층) ─────────────
    private void Pillars(float s)
    {
        int i0 = Mathf.FloorToInt(s / frontSpacing) - 1, i1 = Mathf.CeilToInt((s + widthCells) / frontSpacing) + 1;
        for (int i = i0; i <= i1; i++)
        {
            float x = i * frontSpacing - s + frontSpacing * .5f;
            SoftQuadH(x, -1f, x + 1.4f, viewCells + 1f, pillar, .75f);
        }
    }

    private void Vignette()
    {
        var dark = new Color32(0, 0, 0, (byte)vignetteAlpha);
        var clear = new Color32(0, 0, 0, 0);
        QuadV(-1f, viewCells - 1.6f, widthCells + 1f, viewCells, clear, dark);
        QuadV(-1f, 0f, widthCells + 1f, 1.2f, dark, clear);
    }

    // ───────────── 도형 ─────────────
    private Vector2 P(float x, float y) => new Vector2(area.xMin + x * cell, area.yMin + y * cell);

    private void Quad(float x0, float y0, float x1, float y1, Color32 c) => Quad4(P(x0, y0), P(x0, y1), P(x1, y1), P(x1, y0), c, c, c, c);
    private void QuadV(float x0, float y0, float x1, float y1, Color32 bottom, Color32 top) => Quad4(P(x0, y0), P(x0, y1), P(x1, y1), P(x1, y0), bottom, top, top, bottom);
    private void QuadH(float x0, float y0, float x1, float y1, Color32 left, Color32 right) => Quad4(P(x0, y0), P(x0, y1), P(x1, y1), P(x1, y0), left, left, right, right);

    private void Quad4(Vector2 a, Vector2 b, Vector2 c, Vector2 d, Color32 ca, Color32 cb, Color32 cc, Color32 cd)
    {
        int i = target.currentVertCount;
        target.AddVert(a, ca, Vector4.zero); target.AddVert(b, cb, Vector4.zero);
        target.AddVert(c, cc, Vector4.zero); target.AddVert(d, cd, Vector4.zero);
        target.AddTriangle(i, i + 1, i + 2); target.AddTriangle(i, i + 2, i + 3);
    }

    private void SoftQuadH(float x0, float y0, float x1, float y1, Color32 c, float feather)
    {
        var clear = WithAlpha(c, 0);
        QuadH(x0 - feather, y0, x0, y1, clear, c);
        Quad(x0, y0, x1, y1, c);
        QuadH(x1, y0, x1 + feather, y1, c, clear);
    }

    private void Segment(Vector2 a, Vector2 b, float width, Color32 c)
    {
        Vector2 d = b - a;
        if (d.sqrMagnitude < 1e-6f) return;
        Vector2 n = new Vector2(-d.y, d.x).normalized * (width * .5f);
        Quad4(P(a.x - n.x, a.y - n.y), P(a.x + n.x, a.y + n.y), P(b.x + n.x, b.y + n.y), P(b.x - n.x, b.y - n.y), c, c, c, c);
    }

    // 둥근 빛: 가운데 색 → 안쪽 고리(반지름 40%, 알파 45%) → 가장자리 투명.
    private void Glow(float cx, float cy, float radius, Color32 center, int segments)
    {
        int c0 = target.currentVertCount;
        target.AddVert(P(cx, cy), center, Vector4.zero);
        var mid = WithAlpha(center, (byte)(center.a * .45f));
        var clear = WithAlpha(center, 0);
        for (int k = 0; k < segments; k++)
        {
            float a = k * Mathf.PI * 2f / segments;
            float cos = Mathf.Cos(a), sin = Mathf.Sin(a);
            target.AddVert(P(cx + cos * radius * .4f, cy + sin * radius * .4f), mid, Vector4.zero);
            target.AddVert(P(cx + cos * radius, cy + sin * radius), clear, Vector4.zero);
        }
        for (int k = 0; k < segments; k++)
        {
            int inner = c0 + 1 + k * 2, outer = inner + 1;
            int nextInner = c0 + 1 + (k + 1) % segments * 2, nextOuter = nextInner + 1;
            target.AddTriangle(c0, inner, nextInner);
            target.AddTriangle(inner, outer, nextOuter);
            target.AddTriangle(inner, nextOuter, nextInner);
        }
    }

    // 흐린 덩어리: 볼록 다각형(칸) + 바깥으로 feather만큼 알파 0인 고리.
    private void SoftBlob(Vector2[] points, Color32 c, float feather)
    {
        Vector2 center = Vector2.zero;
        foreach (var p in points) center += p;
        center /= points.Length;
        int c0 = target.currentVertCount;
        target.AddVert(P(center.x, center.y), c, Vector4.zero);
        var clear = WithAlpha(c, 0);
        foreach (var p in points)
        {
            Vector2 o = p + (p - center).normalized * feather;
            target.AddVert(P(p.x, p.y), c, Vector4.zero);
            target.AddVert(P(o.x, o.y), clear, Vector4.zero);
        }
        int n = points.Length;
        for (int k = 0; k < n; k++)
        {
            int inner = c0 + 1 + k * 2, outer = inner + 1;
            int nextInner = c0 + 1 + (k + 1) % n * 2, nextOuter = nextInner + 1;
            target.AddTriangle(c0, inner, nextInner);
            target.AddTriangle(inner, outer, nextOuter);
            target.AddTriangle(inner, nextOuter, nextInner);
        }
    }

    private static Color32 WithAlpha(Color32 c, byte a) => new Color32(c.r, c.g, c.b, a);
    private static float Hash(int n) { float v = Mathf.Sin(n * 12.9898f + 78.233f) * 43758.547f; return v - Mathf.Floor(v); }
    private static float Mod(float a, float m) => a - m * Mathf.Floor(a / m);
    private static int Mod(int a, int m) => ((a % m) + m) % m;
}
