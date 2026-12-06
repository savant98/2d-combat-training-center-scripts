using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 해치·승강기가 지나는 파란 통로(검정 면 + 파란 레일 + 은색 보조선 + 진행 방향 화살표)를 주어진 높이 구간만 그린다.
/// 이동 중에는 CombatSecretShaft가 화면에 걸린 구간을 매 프레임 다시 그리고, 방에 남는 통로(천장 해치 위, 승강기 위·아래)는 한 번만 그려 둔다.
/// 치수는 바닥 해치 Prefab의 OpenPitVisual과 같아서 서로 바꿔 끼워도 화면이 달라지지 않는다.
/// </summary>
[DisallowMultipleComponent]
public sealed class CombatSecretChute : MonoBehaviour
{
    public const float HalfWidth = 3f;
    public const float ChevronSpacing = 2.2f;
    /// <summary>입구 쪽 선은 면보다 이만큼 안쪽에서 시작한다.</summary>
    public const float MouthInset = 0.08f;

    private const float RailX = 2.86f, RailWidth = 0.032f;
    private const float InnerRailX = 2.66f, InnerRailWidth = 0.018f;
    private const float ChevronX = 1.4f, ChevronWidth = 0.024f;

    private static readonly int IntensityId = Shader.PropertyToID("_Intensity");
    private static readonly Vector2[] DownChevron = ChevronOutline(1f);
    private static readonly Vector2[] UpChevron = ChevronOutline(-1f);

    /// <summary>그릴 구간(월드 높이). 면·선·화살표의 끝을 따로 받아 입구 마감을 맞춘다.</summary>
    public struct Section
    {
        public float axisX;
        public float bottom, top;
        public float lineBottom, lineTop;
        public float chevronBottom, chevronTop;
        /// <summary>화살표 하나의 중심 높이. 나머지는 ChevronSpacing 간격으로 반복한다.</summary>
        public float patternY;
        public bool ascending;
    }

    [SerializeField] private MeshRenderer face;
    [SerializeField] private MeshRenderer rails;
    [SerializeField] private MeshRenderer innerRails;

    private readonly List<Vector3> vertices = new(128);
    private readonly List<int> triangles = new(256);
    private Mesh faceMesh, railMesh, innerMesh;
    private MaterialPropertyBlock block;
    private Section drawn;
    private bool visible = true;

    public bool IsVisible => visible && faceMesh != null && isActiveAndEnabled;
    /// <summary>불빛 밝기 배율(1 = 이동 중, 낮을수록 대기 상태).</summary>
    public float Glow { get; private set; } = 1f;
    public Section Drawn => drawn;

    /// <summary>화면에 걸린 [bottom, top] 구간을 빠짐없이 그리고 있는지.</summary>
    public bool Covers(float bottom, float top) => IsVisible && drawn.bottom <= bottom && drawn.top >= top;

    public void SetSorting(string layer, int order)
    {
        Sort(face, layer, order);
        Sort(rails, layer, order + 2);
        Sort(innerRails, layer, order + 2);
    }

    private static void Sort(Renderer target, string layer, int order)
    {
        if (target == null) return;
        target.sortingLayerName = layer;
        target.sortingOrder = order;
    }

    public void SetVisible(bool on)
    {
        if (visible == on) return;
        visible = on;
        if (face != null) face.enabled = on;
        if (rails != null) rails.enabled = on;
        if (innerRails != null) innerRails.enabled = on;
    }

    public void SetGlow(float scale)
    {
        if (Mathf.Approximately(Glow, scale)) return;
        Glow = scale;
        ApplyGlow(rails);
        ApplyGlow(innerRails);
    }

    private void ApplyGlow(Renderer target)
    {
        if (target == null || target.sharedMaterial == null) return;
        if (Glow >= 1f) { target.SetPropertyBlock(null); return; }
        block ??= new MaterialPropertyBlock();
        block.Clear();
        block.SetFloat(IntensityId, target.sharedMaterial.GetFloat(IntensityId) * Glow);
        target.SetPropertyBlock(block);
    }

    public void Draw(Section section)
    {
        drawn = section;
        transform.SetPositionAndRotation(new Vector3(section.axisX, 0f, transform.position.z), Quaternion.identity);

        Begin();
        Quad(-HalfWidth, section.bottom, HalfWidth, section.top);
        Commit(face, ref faceMesh, "SecretChuteFace");

        Begin();
        if (section.lineTop > section.lineBottom)
        {
            VerticalLine(-RailX, RailWidth, section.lineBottom, section.lineTop);
            VerticalLine(RailX, RailWidth, section.lineBottom, section.lineTop);
        }
        int first = Mathf.CeilToInt((section.chevronBottom - section.patternY) / ChevronSpacing);
        int last = Mathf.FloorToInt((section.chevronTop - section.patternY) / ChevronSpacing);
        var outline = section.ascending ? UpChevron : DownChevron;
        for (int i = first; i <= last; i++)
        {
            float y = section.patternY + i * ChevronSpacing;
            Chevron(outline, -ChevronX, y);
            Chevron(outline, ChevronX, y);
        }
        Commit(rails, ref railMesh, "SecretChuteRails");

        Begin();
        if (section.lineTop > section.lineBottom)
        {
            VerticalLine(-InnerRailX, InnerRailWidth, section.lineBottom, section.lineTop);
            VerticalLine(InnerRailX, InnerRailWidth, section.lineBottom, section.lineTop);
        }
        Commit(innerRails, ref innerMesh, "SecretChuteInnerRails");
    }

    private void Begin()
    {
        vertices.Clear();
        triangles.Clear();
    }

    private void Commit(MeshRenderer target, ref Mesh mesh, string meshName)
    {
        if (target == null) return;
        if (mesh == null)
        {
            mesh = new Mesh { name = meshName };
            mesh.MarkDynamic();
            target.GetComponent<MeshFilter>().sharedMesh = mesh;
        }
        mesh.Clear();
        mesh.SetVertices(vertices);
        mesh.SetTriangles(triangles, 0);
    }

    private void VerticalLine(float x, float width, float bottom, float top) => Quad(x - width * 0.5f, bottom, x + width * 0.5f, top);

    private void Quad(float left, float bottom, float right, float top)
    {
        int first = vertices.Count;
        vertices.Add(new Vector3(left, bottom));
        vertices.Add(new Vector3(left, top));
        vertices.Add(new Vector3(right, top));
        vertices.Add(new Vector3(right, bottom));
        triangles.Add(first); triangles.Add(first + 1); triangles.Add(first + 2);
        triangles.Add(first); triangles.Add(first + 2); triangles.Add(first + 3);
    }

    private void Chevron(Vector2[] outline, float x, float y)
    {
        int first = vertices.Count;
        for (int i = 0; i < outline.Length; i++) vertices.Add(new Vector3(x + outline[i].x, y + outline[i].y));
        for (int i = 0; i < 2; i++)
        {
            int a = first + i * 2, b = a + 2;
            triangles.Add(a); triangles.Add(b); triangles.Add(a + 1);
            triangles.Add(a + 1); triangles.Add(b); triangles.Add(b + 1);
        }
    }

    // 화살표(점 3개짜리 꺾은선)의 양쪽 변. 꺾인 곳은 해치 제작 도구의 선과 같은 방식으로 이어 굵기가 일정하다.
    private static Vector2[] ChevronOutline(float direction)
    {
        var points = new[]
        {
            new Vector2(-0.35f, 0.22f * direction),
            new Vector2(0f, -0.12f * direction),
            new Vector2(0.35f, 0.22f * direction),
        };
        var outline = new Vector2[points.Length * 2];
        for (int i = 0; i < points.Length; i++)
        {
            Vector2 incoming = (points[Mathf.Max(i, 1)] - points[Mathf.Max(i, 1) - 1]).normalized;
            Vector2 outgoing = (points[Mathf.Min(i + 1, points.Length - 1)] - points[Mathf.Min(i + 1, points.Length - 1) - 1]).normalized;
            var a = new Vector2(-incoming.y, incoming.x);
            var b = new Vector2(-outgoing.y, outgoing.x);
            Vector2 normal = (a + b).normalized;
            float amount = ChevronWidth * 0.5f / Mathf.Max(0.3f, Vector2.Dot(normal, b));
            outline[i * 2] = points[i] + normal * amount;
            outline[i * 2 + 1] = points[i] - normal * amount;
        }
        return outline;
    }

    private void OnDestroy()
    {
        if (faceMesh != null) Destroy(faceMesh);
        if (railMesh != null) Destroy(railMesh);
        if (innerMesh != null) Destroy(innerMesh);
    }
}

/// <summary>통로가 방과 만나는 자리(월드 좌표). 통로 그림, 양옆 잔상의 밝기, 화면이 암흑 구간에 있는지를 모두 이 값으로 정한다.</summary>
internal struct CombatSecretPort
{
    public float axisX;
    /// <summary>통로가 방으로 열리는 높이. 통로는 여기서 갱도 쪽으로만 그린다.</summary>
    public float mouthY;
    /// <summary>방 지형이 끝나고 갱도가 시작되는 높이.</summary>
    public float edgeY;
    /// <summary>방에서 갱도로 나가는 방향(+1 위, -1 아래).</summary>
    public int outward;
    /// <summary>지형 끝에서 이만큼 나가면 지형 그림이 모두 사라지고 암흑만 남는다.</summary>
    public float darkDepth;
    /// <summary>양옆 잔상이 보이기 시작하는 깊이와 완전히 보이는 깊이(지형 끝 기준).</summary>
    public float lightNear, lightFar;
    /// <summary>입구에서 이만큼 들어간 곳부터 화살표를 그린다.</summary>
    public float chevronGap;
    /// <summary>방에 남는 통로의 화살표 기준 높이.</summary>
    public float patternY;

    /// <summary>잠금해제장치 방의 바닥 해치. 값은 해치 Prefab의 구덩이 그림(OpenPitVisual·ChuteSideBlinders)과 같다.</summary>
    public static CombatSecretPort Hatch(Vector2 center) => new()
    {
        axisX = center.x, mouthY = center.y - 0.02f, edgeY = center.y - 3.02f, outward = -1, darkDepth = 0.1f,
        lightNear = 2f, lightFar = 8f, chevronGap = 1.1f, patternY = center.y - 1.2f,
    };

    /// <summary>천장 위로 이어지는 통로(보스방 도착 해치, 우측 홀 승강기). 지형 윗면 너머는 FieldElevatorSurround가 같은 지형 그림으로 어둠까지 이어 준다.</summary>
    public static CombatSecretPort Above(float axisX, float mouthY, float rockTopY) => new()
    {
        axisX = axisX, mouthY = mouthY, edgeY = rockTopY, outward = 1, darkDepth = FieldElevatorSurround.FadeCells + 0.2f,
        lightNear = 3f, lightFar = 12f, chevronGap = 1.3f, patternY = mouthY + 1.4f,
    };

    /// <summary>Lobby 바닥 아래로 이어지는 통로. Lobby 바닥은 카메라 범위 아래 끝에서 이미 어두워지므로 그 높이부터 바로 암흑이다.</summary>
    public static CombatSecretPort LobbyFloor(Vector2 dock, float roomBottomY) => new()
    {
        axisX = dock.x, mouthY = dock.y + 0.05f, edgeY = roomBottomY, outward = -1, darkDepth = 0.1f,
        // 화살표는 바닥 단면(약 3칸)을 지난 뒤부터 나온다. 평소 Lobby 화면에는 레일만 보인다.
        lightNear = 1f, lightFar = 6f, chevronGap = dock.y - roomBottomY + 0.6f, patternY = roomBottomY - 1.4f,
    };

    private float Depth(float y) => (y - edgeY) * outward;

    /// <summary>높이 y에서 양옆 잔상의 밝기(0~1). 지형 가까이에서는 0이다.</summary>
    public float SideLight(float y)
    {
        float t = Mathf.InverseLerp(lightNear, lightFar, Depth(y));
        return t * t * (3f - 2f * t);
    }

    /// <summary>화면(아래·위 끝)이 지형을 완전히 벗어나 암흑 구간에 있는지.</summary>
    public bool IsBeyond(float viewBottom, float viewTop) => Depth(outward > 0 ? viewBottom : viewTop) >= darkDepth;

    /// <summary>화면 구간 [bottom, top] 가운데 통로가 있어야 하는 부분. 방 안쪽만 보이면 false다.</summary>
    public bool TryClip(ref float bottom, ref float top)
    {
        if (outward > 0) bottom = Mathf.Max(bottom, mouthY);
        else top = Mathf.Min(top, mouthY);
        return top > bottom;
    }

    /// <summary>[bottom, top]에서 입구 마감까지 맞춘 그릴 구간.</summary>
    public CombatSecretChute.Section Section(float bottom, float top, float pattern, bool ascending)
    {
        TryClip(ref bottom, ref top);
        bool up = outward > 0;
        return new CombatSecretChute.Section
        {
            axisX = axisX,
            bottom = bottom,
            top = top,
            lineBottom = up ? Mathf.Max(bottom, mouthY + CombatSecretChute.MouthInset) : bottom,
            lineTop = up ? top : Mathf.Min(top, mouthY - CombatSecretChute.MouthInset),
            chevronBottom = up ? Mathf.Max(bottom, mouthY + chevronGap) : bottom,
            chevronTop = up ? top : Mathf.Min(top, mouthY - chevronGap),
            patternY = pattern,
            ascending = ascending,
        };
    }
}
