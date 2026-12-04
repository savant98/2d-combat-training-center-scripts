using UnityEngine;

/// <summary>
/// 키캡 안의 방향키(↑↓←→) 표시를 채운 화살표 도형으로 그린다.
/// 2026-12-04 사용자 요청('상호작용 키가 화살표 위면 옛 아이콘이 나온다 — 다른 키처럼 가시성 좋은 아이콘으로'):
/// 키캡 글자에 쓰는 정적 아틀라스 글꼴에는 화살표 글리프가 없어서 글자 대신 Mesh로 그린다.
/// 화살표는 가운데 정사각형 안에 그려 키캡 크기와 종횡비가 달라도 비율이 유지된다.
/// </summary>
[RequireComponent(typeof(CanvasRenderer))]
public sealed class KeycapArrowGraphic : UnityEngine.UI.MaskableGraphic
{
    // 위쪽을 가리키는 화살표의 기준 꼭짓점(한 변 1인 정사각형, 가운데 원점).
    // 머리 밑변 위에 몸통 위 모서리 두 점을 두어 T자 이음매 없이 삼각형 5개로 채운다.
    private static readonly Vector2[] UpArrow =
    {
        new Vector2(0f, .5f),       // 0 끝
        new Vector2(-.44f, .02f),   // 1 머리 밑변 왼쪽
        new Vector2(.44f, .02f),    // 2 머리 밑변 오른쪽
        new Vector2(-.17f, .02f),   // 3 몸통 위 왼쪽
        new Vector2(.17f, .02f),    // 4 몸통 위 오른쪽
        new Vector2(-.17f, -.5f),   // 5 몸통 아래 왼쪽
        new Vector2(.17f, -.5f)     // 6 몸통 아래 오른쪽
    };

    [SerializeField] private Vector2 direction = Vector2.up;
    [SerializeField, Range(.2f, 1f)] private float extent = .88f;

    public Vector2 Direction
    {
        get => direction;
        set => SetDirection(value);
    }

    public override Texture mainTexture => Texture2D.whiteTexture;

    /// <summary>화살표가 가리킬 방향(정규화해서 쓴다). 0이면 위로 둔다.</summary>
    public void SetDirection(Vector2 value)
    {
        value = value.sqrMagnitude > .0001f ? value.normalized : Vector2.up;
        if (value == direction) return;
        direction = value;
        SetVerticesDirty();
    }

    protected override void OnPopulateMesh(UnityEngine.UI.VertexHelper vh)
    {
        vh.Clear();
        Rect rect = GetPixelAdjustedRect();
        float side = Mathf.Min(rect.width, rect.height) * extent;
        if (side <= 0f) return;

        Vector2 up = direction.sqrMagnitude > .0001f ? direction.normalized : Vector2.up;
        Vector2 right = new Vector2(up.y, -up.x);
        Color32 tint = color;
        for (int i = 0; i < UpArrow.Length; i++)
        {
            Vector2 local = UpArrow[i] * side;
            vh.AddVert(rect.center + right * local.x + up * local.y, tint, Vector2.zero);
        }
        vh.AddTriangle(0, 1, 3);
        vh.AddTriangle(0, 3, 4);
        vh.AddTriangle(0, 4, 2);
        vh.AddTriangle(3, 5, 6);
        vh.AddTriangle(3, 6, 4);
    }
}
