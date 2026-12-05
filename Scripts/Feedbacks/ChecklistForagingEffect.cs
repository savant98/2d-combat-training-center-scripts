using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

/// <summary>파괴 지점에서 여러 알갱이가 퍼졌다가 움직이는 Player 몸통에 모이는 보급 연출.</summary>
[RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
public sealed class ChecklistForagingEffect : MonoBehaviour
{
    public const string ResourcePath = "Training/ChecklistForagingEffect";
    public const string ShaderName = "Player/ChecklistForaging";
    private const int GrainCount = 12;
    private const int TrailSegments = 7;
    private const int VertexCapacity = GrainCount * (4 + (TrailSegments + 1) * 2) + 12;
    private const int IndexCapacity = (GrainCount * (1 + TrailSegments) + 3) * 6;
    private const float LaunchStep = .011f;
    private const float FirstArrival = .52f;
    private const float FlightStep = .062f;
    private const float TrailLength = .24f;
    private const float LastArrival = FirstArrival + 3 * FlightStep + (GrainCount - 1) * LaunchStep;
    private const float EffectDuration = LastArrival + .23f;
    private static readonly Color32 HealthColor = new(81, 248, 155, 255);
    private static readonly Color32 GaugeColor = new(255, 211, 82, 255);
    private static readonly Vector2[] QuadUv = { Vector2.zero, Vector2.up, Vector2.one, Vector2.right };
    private static readonly Vector2 GrainShape = Vector2.zero;
    private static readonly Vector2 TrailShape = Vector2.right;
    private static readonly Vector2 RingShape = new(2f, 0f);

    [SerializeField] private SoundOptions absorbSound;

    private readonly List<Vector3> vertices = new(VertexCapacity);
    private readonly List<Color32> colors = new(VertexCapacity);
    private readonly List<Vector2> uv = new(VertexCapacity);
    private readonly List<Vector2> shapeUv = new(VertexCapacity);
    private readonly List<int> indices = new(IndexCapacity);
    private PlayerController player;
    private TrainingChecklistEffects checklist;
    private Collider2D body;
    private Mesh mesh;
    private Color32 tint;
    private float age;
    private bool healsHealth;
    private float pendingGain;

    private Vector3 TargetPosition => body != null ? body.transform.TransformPoint(body.offset) : player.transform.position;

    internal static void Play(PlayerController player, Vector3 origin, bool healed, float gained)
    {
        var prefab = Resources.Load<GameObject>(ResourcePath);
        if (prefab == null || !prefab.TryGetComponent(out ChecklistForagingEffect source))
        {
            ShowGain(player.transform.position, healed, gained);
            return;
        }
        Instantiate(source, origin, Quaternion.identity).Begin(player, healed, gained);
    }

    private void Begin(PlayerController target, bool healed, float gained)
    {
        player = target;
        checklist = TrainingChecklistEffects.For(target);
        body = target.GetComponent<Collider2D>();
        tint = healed ? HealthColor : GaugeColor;
        healsHealth = healed;
        pendingGain = gained;
        mesh = new Mesh { name = "ChecklistForagingGrains" };
        mesh.MarkDynamic();
        GetComponent<MeshFilter>().sharedMesh = mesh;
        SoundManager.Instance?.PlaySound(absorbSound, transform.position);
        Draw();
    }

    private void LateUpdate()
    {
        age += Time.deltaTime;
        if (player == null || !player.isActiveAndEnabled || TrainingChecklistEffects.For(player) != checklist)
        {
            Destroy(gameObject);
            return;
        }
        if (pendingGain > 0f && age >= FirstArrival)
        {
            ShowGain(TargetPosition, healsHealth, pendingGain);
            pendingGain = 0f;
        }
        if (age >= EffectDuration)
        {
            Destroy(gameObject);
            return;
        }
        Draw();
    }

    private static void ShowGain(Vector3 position, bool healed, float amount)
    {
        string gained = amount.ToString(amount < .01f ? "0.######" : "0.##", CultureInfo.InvariantCulture);
        string message = healed ? gained : "+" + gained + "% GEAR";
        FloatingTextManager.Instance?.ShowStatus(message, position + Vector3.up * .28f,
            healed ? HealthColor : GaugeColor);
    }

    private void Draw()
    {
        vertices.Clear();
        colors.Clear();
        uv.Clear();
        shapeUv.Clear();
        indices.Clear();

        Vector2 destination = transform.InverseTransformPoint(TargetPosition);
        float burst = Mathf.Clamp01(age / .21f);
        if (burst < 1f)
            AddQuad(Vector2.zero, Vector2.right, Vector2.one * Mathf.Lerp(.24f, .91f, burst), .82f * (1f - burst), RingShape);

        float arcSize = Mathf.Lerp(1.35f, 3.2f, Mathf.InverseLerp(0f, 14f, destination.magnitude));
        for (int i = 0; i < GrainCount; i++)
        {
            float flight = FirstArrival + (i % 4) * FlightStep;
            float t = (age - i * LaunchStep) / flight;
            if (t < 0f || t >= 1f + TrailLength) continue;

            // 파괴점을 벗어나는 방향을 나누고, 반대쪽 제어점은 매 프레임 플레이어 쪽으로 당긴다.
            float angle = i * 2.3999632f;
            Vector2 fan = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
            Vector2 launch = (fan * (1f + .15f * (i % 3)) + Vector2.up * .48f) * arcSize;
            Vector2 approach = destination * .78f + new Vector2(fan.x * .82f, .62f + fan.y * .68f) * arcSize;
            float radius = .13f + (i % 3) * .022f;
            AddTrail(t, launch, approach, destination, radius);
            if (t >= 1f) continue;

            Vector2 point = GrainAt(t, launch, approach, destination, out Vector2 direction);
            float contract = Mathf.SmoothStep(1f, .68f, Mathf.InverseLerp(.76f, 1f, t));
            AddQuad(point, direction, new Vector2(1.28f, 1f) * (radius * contract * 1.55f), 1f, GrainShape);
        }

        float arrival = (age - FirstArrival) / (EffectDuration - FirstArrival);
        if (arrival >= 0f && arrival < 1f)
        {
            float pulse = Mathf.Min(1f, arrival * 16f) * (1f - arrival);
            AddQuad(destination, Vector2.right, Vector2.one * Mathf.Lerp(.30f, .76f, arrival), .78f * pulse, RingShape);
            AddQuad(destination, Vector2.up, new Vector2(.22f, .18f), .64f * pulse, GrainShape);
        }

        mesh.Clear();
        mesh.SetVertices(vertices);
        mesh.SetColors(colors);
        mesh.SetUVs(0, uv);
        mesh.SetUVs(1, shapeUv);
        mesh.SetTriangles(indices, 0);
    }

    private void AddTrail(float t, Vector2 launch, Vector2 approach, Vector2 destination, float radius)
    {
        float back = Mathf.Max(0f, t - TrailLength);
        float front = Mathf.Min(t, 1f);
        if (back >= front) return;

        int first = vertices.Count;
        for (int i = 0; i <= TrailSegments; i++)
        {
            float sample = Mathf.Lerp(back, front, i / (float)TrailSegments);
            float strength = Mathf.Clamp01(1f - (t - sample) / TrailLength);
            Vector2 point = GrainAt(sample, launch, approach, destination, out Vector2 direction);
            Vector2 side = Vector2.Perpendicular(direction) * (radius * Mathf.Lerp(.10f, .61f, strength));
            byte alpha = (byte)Mathf.RoundToInt(232f * strength * strength * Mathf.Clamp01(sample * 18f));
            AddVertex(point - side, Vector2.zero, TrailShape, alpha);
            AddVertex(point + side, Vector2.up, TrailShape, alpha);
        }
        for (int i = 0; i < TrailSegments; i++)
        {
            int a = first + i * 2;
            AddQuadIndices(a, a + 1, a + 3, a + 2);
        }
    }

    private static Vector2 GrainAt(float t, Vector2 launch, Vector2 approach, Vector2 destination, out Vector2 direction)
    {
        float u = t * (.68f + .32f * t);
        float inverse = 1f - u;
        Vector2 velocity = inverse * inverse * launch + 2f * inverse * u * (approach - launch)
            + u * u * (destination - approach);
        direction = velocity.sqrMagnitude > .000001f ? velocity.normalized : Vector2.right;
        return 3f * inverse * inverse * u * launch + 3f * inverse * u * u * approach + u * u * u * destination;
    }

    private void AddQuad(Vector2 center, Vector2 axis, Vector2 halfSize, float opacity, Vector2 shape)
    {
        int first = vertices.Count;
        Vector2 across = Vector2.Perpendicular(axis) * halfSize.y;
        axis *= halfSize.x;
        byte alpha = (byte)Mathf.RoundToInt(255f * Mathf.Clamp01(opacity));
        AddVertex(center - axis - across, QuadUv[0], shape, alpha);
        AddVertex(center - axis + across, QuadUv[1], shape, alpha);
        AddVertex(center + axis + across, QuadUv[2], shape, alpha);
        AddVertex(center + axis - across, QuadUv[3], shape, alpha);
        AddQuadIndices(first, first + 1, first + 2, first + 3);
    }

    private void AddVertex(Vector2 point, Vector2 coords, Vector2 shape, byte alpha)
    {
        vertices.Add(point);
        uv.Add(coords);
        shapeUv.Add(shape);
        colors.Add(new Color32(tint.r, tint.g, tint.b, alpha));
    }

    private void AddQuadIndices(int a, int b, int c, int d)
    {
        indices.Add(a);
        indices.Add(b);
        indices.Add(c);
        indices.Add(a);
        indices.Add(c);
        indices.Add(d);
    }

    private void OnDestroy()
    {
        if (mesh != null) Destroy(mesh);
    }
}
