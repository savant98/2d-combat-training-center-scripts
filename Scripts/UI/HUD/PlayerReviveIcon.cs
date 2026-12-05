using UnityEngine;
using UnityEngine.UI;

/// <summary>체력 바 옆에서 훈련 부활권의 충전 및 소모 상태를 표시한다.</summary>
public sealed class PlayerReviveIcon : MaskableGraphic
{
    public const string ResourcePath = "UI/PlayerReviveIcon";
    private const float SpendAnimationTime = .28f;
    private static readonly Vector2[] Badge =
    {
        new(-.72f, 1f), new(.72f, 1f), new(1f, .67f), new(1f, -.67f),
        new(.72f, -1f), new(-.72f, -1f), new(-1f, -.67f), new(-1f, .67f)
    };
    private static readonly Vector2[] SpentLeft =
    {
        new(-.72f, 1f), new(.18f, 1f), new(-.12f, .16f),
        new(.03f, .16f), new(-.56f, -1f), new(-.72f, -1f), new(-1f, -.67f), new(-1f, .67f)
    };
    private static readonly Vector2[] SpentRight =
    {
        new(.56f, 1f), new(.72f, 1f), new(1f, .67f), new(1f, -.67f),
        new(.72f, -1f), new(-.18f, -1f), new(.12f, -.16f), new(-.03f, -.16f)
    };
    private static readonly Color32 ReadyEdge = new(113, 245, 203, 255);
    private static readonly Color32 SpentEdge = new(159, 172, 182, 255);
    private static readonly Color32 Panel = new(8, 20, 29, 244);
    private static readonly Color32 Core = new(224, 255, 241, 255);

    private TrainingRunTracker tracker;
    private TrainingReviveState state;
    private float spendTime;

    public void Bind(RectTransform hpBar, TrainingRunTracker source)
    {
        raycastTarget = false;
        rectTransform.anchorMin = hpBar.anchorMin;
        rectTransform.anchorMax = hpBar.anchorMax;
        var nearHp = new Vector3(hpBar.rect.xMax + 24f, hpBar.rect.center.y);
        rectTransform.localPosition = rectTransform.parent.InverseTransformPoint(hpBar.TransformPoint(nearHp));

        if (tracker != null) tracker.ReviveStateChanged -= SetState;
        tracker = source;
        if (isActiveAndEnabled) Subscribe();
    }

    protected override void OnEnable()
    {
        base.OnEnable();
        Subscribe();
    }

    protected override void OnDisable()
    {
        if (tracker != null) tracker.ReviveStateChanged -= SetState;
        base.OnDisable();
    }

    private void Subscribe()
    {
        if (tracker != null) tracker.ReviveStateChanged += SetState;
        state = tracker != null ? tracker.ReviveState : TrainingReviveState.Unavailable;
        spendTime = 0f;
        SetVerticesDirty();
    }

    private void SetState(TrainingReviveState value)
    {
        spendTime = state == TrainingReviveState.Ready && value == TrainingReviveState.Spent ? SpendAnimationTime : 0f;
        state = value;
        SetVerticesDirty();
    }

    private void Update()
    {
        if (spendTime <= 0f) return;
        spendTime = Mathf.Max(0f, spendTime - Time.unscaledDeltaTime);
        SetVerticesDirty();
    }

    protected override void OnPopulateMesh(VertexHelper mesh)
    {
        mesh.Clear();
        if (state == TrainingReviveState.Unavailable) return;

        if (state == TrainingReviveState.Ready)
        {
            DrawBadge(mesh, Badge, Vector2.zero, ReadyEdge);
            DrawLine(mesh, new Vector2(-.50f, 0f), new Vector2(.50f, 0f), .26f, Core);
            DrawLine(mesh, new Vector2(0f, -.50f), new Vector2(0f, .50f), .26f, Core);
            return;
        }

        float pulse = spendTime / SpendAnimationTime;
        var edge = Color32.Lerp(SpentEdge, Core, pulse);
        var shift = new Vector2(.055f, -.025f) * pulse;
        DrawBadge(mesh, SpentLeft, -shift, edge);
        DrawBadge(mesh, SpentRight, shift, edge);
        DrawLine(mesh, new Vector2(-.49f, .38f), new Vector2(-.21f, .38f), .14f, edge);
        DrawLine(mesh, new Vector2(.21f, -.38f), new Vector2(.49f, -.38f), .14f, edge);
    }

    private void DrawBadge(VertexHelper mesh, Vector2[] points, Vector2 offset, Color32 edge)
    {
        Vector2 center = offset;
        if (points == SpentLeft) center.x -= .58f;
        if (points == SpentRight) center.x += .58f;

        int first = mesh.currentVertCount;
        AddVertex(mesh, center, Panel);
        foreach (var point in points) AddVertex(mesh, point + offset, Panel);
        for (int i = 0; i < points.Length; i++)
        {
            int next = (i + 1) % points.Length;
            mesh.AddTriangle(first, first + i + 1, first + next + 1);
            DrawLine(mesh, points[i] + offset, points[next] + offset, .085f, edge);
        }
    }

    private void DrawLine(VertexHelper mesh, Vector2 a, Vector2 b, float width, Color32 tint)
    {
        var side = Vector2.Perpendicular((b - a).normalized) * (width * .5f);
        int first = mesh.currentVertCount;
        AddVertex(mesh, a + side, tint);
        AddVertex(mesh, b + side, tint);
        AddVertex(mesh, b - side, tint);
        AddVertex(mesh, a - side, tint);
        mesh.AddTriangle(first, first + 1, first + 2);
        mesh.AddTriangle(first, first + 2, first + 3);
    }

    private void AddVertex(VertexHelper mesh, Vector2 point, Color32 tint)
    {
        Rect rect = GetPixelAdjustedRect();
        mesh.AddVert(rect.center + Vector2.Scale(point, rect.size * .46f), tint, Vector2.zero);
    }
}
