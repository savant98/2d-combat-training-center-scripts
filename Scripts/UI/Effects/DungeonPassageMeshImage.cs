using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Mesh 하나를 이미 옮긴 정점 자리(이 RectTransform 기준)와 정점 색으로 UI에 그린다(2026-12-12 폐광 3차 누락 보완 B1 — 옆모습 갱도 화면 속 Player의 3D 무기 Mesh(칼)).
/// 자리는 DungeonPassageSubjectView가 월드 행렬로 정점마다 옮겨 넘기므로(3D 회전 포함 정사영) 이 개체의 RectTransform은 원점·회전 없음·배율 1이다.
/// </summary>
/// <remarks>재질은 UI 기본(흰 텍스처 × 정점 색)이다. 발광 셰이더의 외곽선은 그리지 못해 몸통·발광 면 색만 옮긴다.</remarks>
[RequireComponent(typeof(CanvasRenderer))]
public sealed class DungeonPassageMeshImage : MaskableGraphic
{
    private readonly List<Vector2> points = new List<Vector2>();
    private readonly List<Color32> colors = new List<Color32>();
    private readonly List<int> triangles = new List<int>();

    public int VertexCount => points.Count;

    protected override void Awake()
    {
        base.Awake();
        raycastTarget = false;
    }

    /// <summary>정점 자리·색·삼각형을 넘긴다(넘긴 목록은 복사한다). 프레임마다 다시 그린다.</summary>
    public void Show(List<Vector2> nextPoints, List<Color32> nextColors, int[] nextTriangles)
    {
        points.Clear(); points.AddRange(nextPoints);
        colors.Clear(); colors.AddRange(nextColors);
        triangles.Clear(); triangles.AddRange(nextTriangles);
        SetVerticesDirty();
    }

    protected override void OnPopulateMesh(VertexHelper vh)
    {
        vh.Clear();
        if (points.Count == 0 || colors.Count != points.Count) return;
        for (int i = 0; i < points.Count; i++) vh.AddVert(points[i], colors[i], Vector4.zero);
        for (int i = 0; i + 2 < triangles.Count; i += 3)
        {
            int a = triangles[i], b = triangles[i + 1], c = triangles[i + 2];
            if (a < points.Count && b < points.Count && c < points.Count) vh.AddTriangle(a, b, c);
        }
    }
}
