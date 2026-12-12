using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Sprite 하나를 그 Sprite의 Mesh(정점·UV·삼각형) 그대로 UI에 그린다(2026-12-12 폐광 3차 누락 보완 B1 — 옆모습 갱도 통과 화면의 Player·광차).
/// 정점은 Sprite 기준점(pivot)에서 칸 단위라 unitPixels(1칸의 화면 길이)를 곱해 놓는다. 자리·회전·크기·거울은 RectTransform이 맡는다.
/// </summary>
/// <remarks>
/// Image(Simple)는 Sprite 사각형 전체를 그려 Tight 묶음 Sprite에서 이웃 그림이 섞일 수 있어 따로 둔다. 재질은 UI 기본(텍스처 × 정점 색)이다.
/// </remarks>
[RequireComponent(typeof(CanvasRenderer))]
public sealed class DungeonPassageSpriteImage : MaskableGraphic
{
    private Sprite sprite;
    private float unitPixels = 1f;

    public Sprite Sprite => sprite;
    public override Texture mainTexture => sprite != null ? sprite.texture : s_WhiteTexture;

    protected override void Awake()
    {
        base.Awake();
        raycastTarget = false;
    }

    /// <summary>그릴 Sprite와 1칸의 화면 길이. 바뀔 때만 다시 그린다.</summary>
    public void Show(Sprite next, float pixelsPerUnit)
    {
        if (next == sprite && Mathf.Approximately(pixelsPerUnit, unitPixels)) return;
        bool textureChanged = next == null || sprite == null || next.texture != sprite.texture;
        sprite = next;
        unitPixels = pixelsPerUnit;
        SetVerticesDirty();
        if (textureChanged) SetMaterialDirty();
    }

    protected override void OnPopulateMesh(VertexHelper vh)
    {
        vh.Clear();
        if (sprite == null) return;
        var vertices = sprite.vertices;
        var uvs = sprite.uv;
        var triangles = sprite.triangles;
        Color32 c = color;
        for (int i = 0; i < vertices.Length; i++)
            vh.AddVert(vertices[i] * unitPixels, c, uvs[i]);
        for (int i = 0; i + 2 < triangles.Length; i += 3)
            vh.AddTriangle(triangles[i], triangles[i + 1], triangles[i + 2]);
    }
}
