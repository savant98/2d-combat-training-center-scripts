using UnityEngine;

// 피해가 있는 몸통의 실제 Collider 외곽을 표시한다. 준비·회수·중단에는 잔상을 남기지 않는다.
[DefaultExecutionOrder(110)]
[DisallowMultipleComponent]
public sealed class EnemyBodyDangerVisual : MonoBehaviour
{
    public const float MinimumWidth = .07f;
    [SerializeField] private TouchDamage source;
    [SerializeField] private Material material;
    private LineRenderer outline;
    private Collider2D body;
    private Vector3[] points;
    private Vector2[] polygon;   // 다각형은 꼭짓점, 원은 둘레 방향
    public bool IsVisible => outline != null && outline.enabled;
    public LineRenderer Outline => outline;

    private void Awake()
    {
        body = source != null ? source.GetComponent<Collider2D>() : null;
        if (body is PolygonCollider2D shape) polygon = shape.GetPath(0);
        if (body is CircleCollider2D)
        {
            polygon = new Vector2[64];
            for (int i = 0; i < polygon.Length; i++)
            {
                float angle = i * Mathf.PI * 2f / polygon.Length;
                polygon[i] = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
            }
        }
        int count = polygon != null ? polygon.Length : 4;
        points = new Vector3[count];
        var view = new GameObject(name + "_BodyDanger");
        view.layer = gameObject.layer;
        outline = view.AddComponent<LineRenderer>();
        outline.sharedMaterial = material;
        outline.useWorldSpace = true;
        outline.loop = true;
        outline.positionCount = count;
        outline.numCornerVertices = 3;
        outline.textureMode = LineTextureMode.Stretch;
        outline.sortingLayerName = "Particle";
        outline.sortingOrder = 3;
        outline.enabled = false;
    }

    private void LateUpdate()
    {
        if (outline == null) return;
        bool dangerous = source != null && source.IsBodyContact && source.CurrentDamage > 0f;
        if (outline.enabled != dangerous) outline.enabled = dangerous;
        if (!dangerous || body == null) return;
        // 점마다 같은 값을 다시 묻지 않도록 자세와 크기를 한 번만 읽는다.
        var place = body.transform;
        FixedMotionBody.GetPresentationPose(place, out var position, out var rotation);
        Quaternion turn = rotation * Quaternion.Inverse(place.rotation);
        Vector3 origin = place.position;
        Bounds bounds = body.bounds;
        if (body is CircleCollider2D circle)
        {
            // CircleCollider2D는 비균일 배율에서도 큰 축 기준 원형이다.
            Vector3 scale = place.lossyScale;
            float radius = circle.radius * Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.y));
            Vector3 center = position + turn * (bounds.center - origin);
            for (int i = 0; i < points.Length; i++) points[i] = center + turn * ((Vector3)polygon[i] * radius);
        }
        else
        {
            var box = body as BoxCollider2D;
            if (box == null && polygon == null) { outline.enabled = false; return; }
            Vector2 offset = body.offset, half = box != null ? box.size * .5f : Vector2.zero;
            var toWorld = place.localToWorldMatrix;
            for (int i = 0; i < points.Length; i++)
            {
                Vector2 local = offset + (box != null ? new Vector2(i == 0 || i == 3 ? -half.x : half.x, i < 2 ? -half.y : half.y) : polygon[i]);
                points[i] = position + turn * (toWorld.MultiplyPoint3x4(local) - origin);
            }
        }
        // 상시 외곽 대비 선(EnemyOutlineStroke, 선 양쪽 0.05칸)보다 늘 굵게 보이도록 최소 0.07칸(2026-11-26 사용자 결정 '가').
        outline.widthMultiplier = Mathf.Clamp(Mathf.Min(bounds.size.x, bounds.size.y) * .055f, MinimumWidth, .12f);
        outline.SetPositions(points);
    }

    private void OnDisable()
    {
        if (outline != null) outline.enabled = false;
    }

    private void OnDestroy()
    {
        if (outline != null) Destroy(outline.gameObject);
    }
}
