using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 연구소 3차(2026-12-01, optical-lab DESIGN_V3 §6) 원격 조종 화면(<see cref="DungeonRemoteControlView"/>)의 생성 Mesh 그래픽.
/// MaskableGraphic + OnPopulateMesh, 기본 UI 재질(정점 색 = 화면색), 레이 차단 끔(생성 도구가 정한다). 한 컴포넌트가 아래 부품(Part) 하나를 그린다.
/// - Frame: 화면 가장자리에서 inset만큼 안쪽의 가는 흰 발광 테두리(넓고 흐린 띠 + 1.5px 선) + 네 모서리 꺾쇠(굵기 3·길이 최대 64 + 안쪽 평행 짧은 선)
///   + 위·아래·양옆 가운데 눈금 5개(가운데 길게). 사각형 크기가 바뀔 때만 다시 그린다.
/// - Reticle: 조준점 — 가운데 점 + 틈을 둔 십자 4가닥 + 대각 호 4조각(흰빛), 레이저포면 위에서 시계 방향으로 차오르는 충전 호(흐린 바탕 고리 위, 가득 차면 흰빛).
///   충전 호 길이는 1/<see cref="ArcSteps"/> 단위로 잘라 값이 바뀔 때만 다시 그린다.
///   4차(2026-12-02, 사용자 '조금 쓰면 사용불가가 되는 기믹 삭제, 무한히 쏠 수 있어야 해'): 게틀링 과열 호·과열 빨강·레이저 재사용 대기 흐림을 지웠다
///   (방어 장치 조준선은 장치가 월드에 따로 그린다).
///   7차(2026-12-02 사용자 — 전격 수류탄 방어 시설 삭제): 전격 바깥 점선 원과 날아가는 동안의 흐린 조준점(dim)을 지웠다. 남은 장치는 게틀링·레이저포이고,
///   그 밖의 값(삭제된 종류 2 포함)은 기본 조준점만 그린다.
/// - 2026-12-04 사용자('원격 방어 시설을 이용할 때 CCTV 화면처럼(화면 효과 포함)') — 원격 영상 위에만 까는 CCTV 효과 부품 두 개를 더했다(Frame·Reticle 동작은 그대로).
///   · CctvScreen: 영상 색감 막(옅은 청록)·가로 주사선(3px마다 1px)·가장자리 어둡게(안쪽으로 투명해지는 띠 4개). 사각형이 바뀔 때만 다시 그린다.
///     모서리 꺾쇠는 원격·직접 조종 모두 보이는 Frame이 이미 그리므로 여기서 다시 그리지 않는다.
///   · Interference: 간섭 띠(위아래로 옅어지는 흰빛 띠 + 가는 줄 2개). 자리(위 → 아래로 흐름)는 원격 조종 화면이 anchoredPosition만 옮긴다.
/// 시각 언어: Sci-fi 얇은 발광선(굵은 부품·톱니·액체 효과 없음 — 사용자 결정). 크기 변형 없음. 할당 없음(정점은 그릴 때 바로 계산).
/// </summary>
[RequireComponent(typeof(CanvasRenderer))]
public sealed class DungeonRemoteControlGraphic : MaskableGraphic
{
    public enum Part
    {
        Frame = 0,
        Reticle = 1,
        /// <summary>2026-12-04: 원격 CCTV 화면 막(색감 막·주사선·가장자리 어둡게).</summary>
        CctvScreen = 2,
        /// <summary>2026-12-04: 원격 CCTV 간섭 띠(자리는 원격 조종 화면이 옮긴다).</summary>
        Interference = 3,
    }

    /// <summary>상태 호를 자르는 단위 수(값이 1/48 넘게 바뀔 때만 다시 그린다).</summary>
    public const int ArcSteps = 48;

    // 색(화면색 — 던전 UI Canvas 정점 색)
    public static readonly Color32 LineColor = new Color32(244, 248, 255, 235);     // 흰 발광선(#F4F8FF)
    public static readonly Color32 LineSoft = new Color32(244, 248, 255, 96);
    public static readonly Color32 GlowBand = new Color32(244, 248, 255, 24);
    public static readonly Color32 ChargeBlue = new Color32(63, 169, 255, 255);     // #3FA9FF(쉴드·중립 기능 파랑)
    public static readonly Color32 Track = new Color32(244, 248, 255, 40);
    // 2026-12-04 원격 CCTV 효과 색
    public static readonly Color32 CctvFilm = new Color32(16, 52, 60, 40);          // 영상 색감 막(옅은 청록 — 감시 카메라 톤)
    public static readonly Color32 CctvScan = new Color32(0, 0, 0, 48);             // 주사선
    public static readonly Color32 CctvEdge = new Color32(0, 0, 0, 150);            // 가장자리 어둡게
    public static readonly Color32 CctvClear = new Color32(0, 0, 0, 0);
    public static readonly Color32 BandGlow = new Color32(214, 240, 255, 22);       // 간섭 띠 가운데
    public static readonly Color32 BandClear = new Color32(214, 240, 255, 0);
    public static readonly Color32 BandLine = new Color32(214, 240, 255, 34);

    [SerializeField] private Part part = Part.Frame;
    [Tooltip("Frame: 화면 가장자리에서 테두리까지(px)")]
    [SerializeField, Min(0f)] private float inset = 22f;

    // Reticle 상태
    private int kind = (int)LabDefenseKind.Gatling;
    private int chargeSteps;
    private int dirtyCount, lastVertexCount;

    public Part DrawPart
    {
        get => part;
        set { if (part != value) { part = value; MarkDirty(); } }
    }

    public float Inset => inset;
    /// <summary>Reticle: 장치 종류(LabDefenseKind 정수)·충전 호 단위 수(검증용).</summary>
    public int Kind => kind;
    public int ChargeSteps => chargeSteps;
    /// <summary>값이 바뀌어 다시 그리게 한 횟수(검증용 — 값이 그대로면 늘지 않아야 한다).</summary>
    public int DirtyCount => dirtyCount;
    public int LastVertexCount => lastVertexCount;

    /// <summary>
    /// Reticle 상태: deviceKind = LabDefenseKind 정수, charge01 = 레이저 충전(레이저포만 그림). 1/48 단위로 같으면 다시 그리지 않는다.
    /// 7차: 흐림 인자(전격 수류탄이 날아가는 중)를 지웠다.
    /// </summary>
    public void SetReticle(int deviceKind, float charge01)
    {
        int c = deviceKind == (int)LabDefenseKind.LaserCannon ? Mathf.Clamp(Mathf.RoundToInt(Mathf.Clamp01(charge01) * ArcSteps), 0, ArcSteps) : 0;
        if (deviceKind == kind && c == chargeSteps) return;
        kind = deviceKind;
        chargeSteps = c;
        MarkDirty();
    }

    private void MarkDirty()
    {
        dirtyCount++;
        SetVerticesDirty();
    }

    protected override void OnRectTransformDimensionsChange()
    {
        base.OnRectTransformDimensionsChange();
        SetVerticesDirty();
    }

    protected override void OnPopulateMesh(VertexHelper vh)
    {
        vh.Clear();
        var r = rectTransform.rect;
        switch (part)
        {
            case Part.Frame: WriteFrame(vh, r); break;
            case Part.CctvScreen: WriteCctvScreen(vh, r); break;
            case Part.Interference: WriteInterference(vh, r); break;
            default: WriteReticle(vh, r); break;
        }
        lastVertexCount = vh.currentVertCount;
    }

    /// <summary>검증용: 지금 상태의 Mesh를 mesh에 쓰고 정점 수를 돌려준다.</summary>
    public int BuildMesh(Mesh mesh)
    {
        using (var vh = new VertexHelper())
        {
            OnPopulateMesh(vh);
            if (mesh != null) vh.FillMesh(mesh);
            return vh.currentVertCount;
        }
    }

    // ===== Frame =====
    private void WriteFrame(VertexHelper vh, Rect r)
    {
        var f = new Rect(r.xMin + inset, r.yMin + inset, r.width - inset * 2f, r.height - inset * 2f);
        if (f.width < 60f || f.height < 60f) return;
        // 넓고 흐린 띠(선 양쪽 3px) + 가는 선(1.5px, 안쪽으로)
        Outline(vh, new Rect(f.xMin - 3f, f.yMin - 3f, f.width + 6f, f.height + 6f), 6f, GlowBand);
        Outline(vh, f, 1.5f, LineSoft);
        // 모서리 꺾쇠(굵기 3, 안쪽으로) + 안쪽 평행 짧은 선(1.5px, 8px 안쪽)
        float length = Mathf.Min(64f, Mathf.Min(f.width, f.height) * .2f), t = 3f, o = 8f, inner = length * .45f;
        for (int corner = 0; corner < 4; corner++)
        {
            float dx = corner == 0 || corner == 2 ? 1f : -1f;   // 0 왼쪽 위 · 1 오른쪽 위 · 2 왼쪽 아래 · 3 오른쪽 아래
            float dy = corner < 2 ? -1f : 1f;
            float x = dx > 0f ? f.xMin : f.xMax, y = dy < 0f ? f.yMax : f.yMin;
            Bracket(vh, x, y, dx, dy, length, t, LineColor);
            Bracket(vh, x + dx * o, y + dy * o, dx, dy, inner, 1.5f, LineSoft);
        }
        // 가운데 눈금(5개, 가운데 길게): 위·아래 = 세로 눈금, 양옆 = 가로 눈금(모두 안쪽으로)
        for (int k = -2; k <= 2; k++)
        {
            float len = k == 0 ? 14f : 7f;
            var color = k == 0 ? LineColor : LineSoft;
            float x = f.center.x + k * 14f, y = f.center.y + k * 14f;
            AddRect(vh, Rect.MinMaxRect(x - 1f, f.yMax - len, x + 1f, f.yMax), color);
            AddRect(vh, Rect.MinMaxRect(x - 1f, f.yMin, x + 1f, f.yMin + len), color);
            AddRect(vh, Rect.MinMaxRect(f.xMin, y - 1f, f.xMin + len, y + 1f), color);
            AddRect(vh, Rect.MinMaxRect(f.xMax - len, y - 1f, f.xMax, y + 1f), color);
        }
    }

    // 모서리 (x, y)에서 가로로 dx·세로로 dy 쪽으로 뻗는 꺾쇠(굵기 t는 안쪽으로).
    private static void Bracket(VertexHelper vh, float x, float y, float dx, float dy, float length, float t, Color32 color)
    {
        AddRect(vh, Rect.MinMaxRect(Mathf.Min(x, x + dx * length), dy > 0f ? y : y - t, Mathf.Max(x, x + dx * length), dy > 0f ? y + t : y), color);
        AddRect(vh, Rect.MinMaxRect(dx > 0f ? x : x - t, Mathf.Min(y, y + dy * length), dx > 0f ? x + t : x, Mathf.Max(y, y + dy * length)), color);
    }

    // 사각형 테두리(굵기 t — 안쪽으로).
    private static void Outline(VertexHelper vh, Rect r, float t, Color32 color)
    {
        AddRect(vh, Rect.MinMaxRect(r.xMin, r.yMax - t, r.xMax, r.yMax), color);
        AddRect(vh, Rect.MinMaxRect(r.xMin, r.yMin, r.xMax, r.yMin + t), color);
        AddRect(vh, Rect.MinMaxRect(r.xMin, r.yMin + t, r.xMin + t, r.yMax - t), color);
        AddRect(vh, Rect.MinMaxRect(r.xMax - t, r.yMin + t, r.xMax, r.yMax - t), color);
    }

    // ===== Reticle =====
    private void WriteReticle(VertexHelper vh, Rect r)
    {
        var c = r.center;
        float radius = Mathf.Min(r.width, r.height) * .5f;
        if (radius < 8f) return;
        var main = LineColor;
        var soft = main;
        soft.a = (byte)(main.a * .65f);
        // 가운데 점·십자 4가닥(틈 0.17r ~ 0.46r, 굵기 2)
        AddRect(vh, new Rect(c.x - 1.5f, c.y - 1.5f, 3f, 3f), main);
        float g = radius * .17f, l = radius * .46f;
        AddRect(vh, Rect.MinMaxRect(c.x - 1f, c.y + g, c.x + 1f, c.y + l), main);
        AddRect(vh, Rect.MinMaxRect(c.x - 1f, c.y - l, c.x + 1f, c.y - g), main);
        AddRect(vh, Rect.MinMaxRect(c.x + g, c.y - 1f, c.x + l, c.y + 1f), main);
        AddRect(vh, Rect.MinMaxRect(c.x - l, c.y - 1f, c.x - g, c.y + 1f), main);
        // 대각 호 4조각(50°씩, 반경 0.62r)
        for (int k = 0; k < 4; k++) Arc(vh, c, radius * .62f, 1.5f, 45f + k * 90f - 25f, 50f, soft);
        float ring = radius * .8f;
        if (kind == (int)LabDefenseKind.LaserCannon)
        {
            // 충전: 흐린 바탕 고리 + 위에서 시계 방향으로 차오르는 호(가득 차면 흰빛)
            Arc(vh, c, ring, 1f, 0f, 360f, Track);
            if (chargeSteps > 0)
                Arc(vh, c, ring + 1f, 3f, 90f, -360f * chargeSteps / ArcSteps, chargeSteps >= ArcSteps ? LineColor : ChargeBlue);
        }
    }

    // 원호 띠(반경 radius = 바깥, 굵기 t 안쪽으로): startDegrees에서 sweepDegrees만큼(음수 = 시계 방향). 7.5°마다 한 마디.
    private static void Arc(VertexHelper vh, Vector2 c, float radius, float t, float startDegrees, float sweepDegrees, Color32 color)
    {
        if (Mathf.Abs(sweepDegrees) < .01f || radius <= t) return;
        int n = Mathf.Max(2, Mathf.CeilToInt(Mathf.Abs(sweepDegrees) / 7.5f));
        float inner = radius - t;
        int i0 = vh.currentVertCount;
        for (int k = 0; k <= n; k++)
        {
            float a = (startDegrees + sweepDegrees * k / n) * Mathf.Deg2Rad;
            var d = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
            vh.AddVert(c + d * radius, color, Vector2.zero);
            vh.AddVert(c + d * inner, color, Vector2.zero);
        }
        for (int k = 0; k < n; k++)
        {
            int a = i0 + k * 2;
            vh.AddTriangle(a, a + 2, a + 3);
            vh.AddTriangle(a, a + 3, a + 1);
        }
    }

    // ===== 2026-12-04: 원격 CCTV 효과 =====

    // 화면 막: 색감 막(옅은 청록) + 가로 주사선(3px마다 1px) + 가장자리 어둡게(폭 = 짧은 변의 20%, 최대 220px — 안쪽으로 투명해지는 띠 4개).
    private static void WriteCctvScreen(VertexHelper vh, Rect r)
    {
        if (r.width < 24f || r.height < 24f) return;
        AddRect(vh, r, CctvFilm);
        for (float y = r.yMin + 1f; y + 1f <= r.yMax; y += 3f) AddRect(vh, new Rect(r.xMin, y, r.width, 1f), CctvScan);
        float e = Mathf.Min(220f, Mathf.Min(r.width, r.height) * .2f);
        Gradient(vh, new Vector2(r.xMin, r.yMin), new Vector2(r.xMin + e, r.yMin), new Vector2(r.xMin + e, r.yMax), new Vector2(r.xMin, r.yMax), CctvEdge, CctvClear, CctvClear, CctvEdge);
        Gradient(vh, new Vector2(r.xMax - e, r.yMin), new Vector2(r.xMax, r.yMin), new Vector2(r.xMax, r.yMax), new Vector2(r.xMax - e, r.yMax), CctvClear, CctvEdge, CctvEdge, CctvClear);
        Gradient(vh, new Vector2(r.xMin, r.yMin), new Vector2(r.xMax, r.yMin), new Vector2(r.xMax, r.yMin + e), new Vector2(r.xMin, r.yMin + e), CctvEdge, CctvEdge, CctvClear, CctvClear);
        Gradient(vh, new Vector2(r.xMin, r.yMax - e), new Vector2(r.xMax, r.yMax - e), new Vector2(r.xMax, r.yMax), new Vector2(r.xMin, r.yMax), CctvClear, CctvClear, CctvEdge, CctvEdge);
    }

    // 간섭 띠: 가운데가 밝고 위아래로 옅어지는 흰빛 띠 + 가운데 줄(2px) + 그 위 가는 줄(1px, 흐림).
    private static void WriteInterference(VertexHelper vh, Rect r)
    {
        if (r.width < 4f || r.height < 4f) return;
        float mid = r.center.y;
        Gradient(vh, new Vector2(r.xMin, r.yMin), new Vector2(r.xMax, r.yMin), new Vector2(r.xMax, mid), new Vector2(r.xMin, mid), BandClear, BandClear, BandGlow, BandGlow);
        Gradient(vh, new Vector2(r.xMin, mid), new Vector2(r.xMax, mid), new Vector2(r.xMax, r.yMax), new Vector2(r.xMin, r.yMax), BandGlow, BandGlow, BandClear, BandClear);
        AddRect(vh, Rect.MinMaxRect(r.xMin, mid - 1f, r.xMax, mid + 1f), BandLine);
        Color32 faint = BandLine;
        faint.a = 18;
        float y = mid + r.height * .18f;
        AddRect(vh, Rect.MinMaxRect(r.xMin, y, r.xMax, Mathf.Min(r.yMax, y + 1f)), faint);
    }

    // 네 꼭짓점 색이 다른 사각 꼴(a → b → c → d 순서, 삼각형 a·b·c / a·c·d).
    private static void Gradient(VertexHelper vh, Vector2 a, Vector2 b, Vector2 c, Vector2 d, Color32 ca, Color32 cb, Color32 cc, Color32 cd)
    {
        int i = vh.currentVertCount;
        vh.AddVert(a, ca, Vector2.zero);
        vh.AddVert(b, cb, Vector2.zero);
        vh.AddVert(c, cc, Vector2.zero);
        vh.AddVert(d, cd, Vector2.zero);
        vh.AddTriangle(i, i + 1, i + 2);
        vh.AddTriangle(i, i + 2, i + 3);
    }

    private static void AddRect(VertexHelper vh, Rect r, Color32 color)
    {
        if (r.width <= 0f || r.height <= 0f) return;
        int i = vh.currentVertCount;
        vh.AddVert(new Vector2(r.xMin, r.yMin), color, Vector2.zero);
        vh.AddVert(new Vector2(r.xMin, r.yMax), color, Vector2.zero);
        vh.AddVert(new Vector2(r.xMax, r.yMax), color, Vector2.zero);
        vh.AddVert(new Vector2(r.xMax, r.yMin), color, Vector2.zero);
        vh.AddTriangle(i, i + 1, i + 2);
        vh.AddTriangle(i + 2, i + 3, i);
    }
}
