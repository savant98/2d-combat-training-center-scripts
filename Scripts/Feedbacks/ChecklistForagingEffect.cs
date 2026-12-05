using System.Collections.Generic;
using UnityEngine;

/// <summary>파괴 지점에서 여러 알갱이가 퍼졌다가 움직이는 Player 몸통에 모이는 보급 연출.</summary>
[RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
public sealed class ChecklistForagingEffect : MonoBehaviour
{
    public const string ResourcePath = "Training/ChecklistForagingEffect";
    public const string ShaderName = "Player/ChecklistForaging";
    private const int GrainCount = 9;
    private const int TailSamples = 4;
    private const int QuadCount = GrainCount * (TailSamples + 1) + 3;
    private const float FirstArrival = .31f;
    private const float EffectDuration = .72f;
    private static readonly Color32 HealthColor = new(87, 255, 151, 255);
    private static readonly Color32 GaugeColor = new(91, 197, 255, 255);
    private static readonly Color32 HotCore = new(244, 255, 249, 255);
    private static readonly Vector2[] QuadUv = { Vector2.zero, Vector2.up, Vector2.one, Vector2.right };

    [SerializeField] private SoundOptions absorbSound;

    private readonly List<Vector3> vertices = new(QuadCount * 4);
    private readonly List<Color32> colors = new(QuadCount * 4);
    private readonly List<Vector2> uv = new(QuadCount * 4);
    private readonly List<Vector2> shapeUv = new(QuadCount * 4);
    private readonly List<int> indices = new(QuadCount * 6);
    private PlayerController player;
    private Collider2D body;
    private Mesh mesh;
    private Color32 tint;
    private float age;

    internal static void Play(PlayerController player, Vector3 origin, bool healed)
    {
        var prefab = Resources.Load<GameObject>(ResourcePath);
        if (prefab == null) return;
        var effect = Instantiate(prefab, origin, Quaternion.identity).GetComponent<ChecklistForagingEffect>();
        effect.Begin(player, healed);
    }

    private void Begin(PlayerController target, bool healed)
    {
        player = target;
        body = target.GetComponent<Collider2D>();
        tint = healed ? HealthColor : GaugeColor;
        mesh = new Mesh { name = "ChecklistForagingGrains" };
        mesh.MarkDynamic();
        GetComponent<MeshFilter>().sharedMesh = mesh;
        SoundManager.Instance?.PlaySound(absorbSound, transform.position);
        Draw();
    }

    private void LateUpdate()
    {
        age += Time.deltaTime;
        if (age >= EffectDuration || player == null || !player.isActiveAndEnabled || TrainingChecklistEffects.For(player) == null)
        {
            Destroy(gameObject);
            return;
        }
        Draw();
    }

    private void Draw()
    {
        vertices.Clear();
        colors.Clear();
        uv.Clear();
        shapeUv.Clear();
        indices.Clear();

        Vector3 target = body != null ? body.transform.TransformPoint(body.offset) : player.transform.position;
        Vector2 destination = transform.InverseTransformPoint(target);
        float burst = Mathf.Clamp01(age / .26f);
        if (burst < 1f)
            AddQuad(Vector2.zero, Vector2.right, Vector2.one * Mathf.Lerp(.19f, .84f, burst), tint, .62f * (1f - burst), ring: true);

        for (int i = 0; i < GrainCount; i++)
        {
            float delay = i * .011f;
            float flight = FirstArrival + (i % 4) * .048f;
            float t = (age - delay) / flight;
            if (t < 0f) continue;
            float angle = i * 2.3999632f;
            Vector2 spread = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * (.65f + .14f * (i % 3));
            float radius = .09f + (i % 3) * .025f;
            for (int j = TailSamples; j >= 0; j--)
            {
                float tail = t - j * .048f;
                if (tail < 0f || tail >= 1f) continue;
                Vector2 point = GrainAt(tail, destination, spread);
                Vector2 direction = GrainAt(Mathf.Min(1f, tail + .01f), destination, spread) - point;
                direction = direction.sqrMagnitude > .000001f ? direction.normalized : Vector2.right;
                float fade = Mathf.Min(1f, (1f - tail) * 12f) * (1f - j / (TailSamples + 1f));
                float width = radius * (1f - j * .105f);
                var color = j == 0 ? Color32.Lerp(tint, HotCore, .35f) : tint;
                AddQuad(point, direction, new Vector2(width * (1.23f + tail * .56f), width), color, fade);
            }
        }

        float arrival = (age - FirstArrival) / .29f;
        if (arrival >= 0f && arrival < 1f)
        {
            AddQuad(destination, Vector2.right, Vector2.one * Mathf.Lerp(.27f, .63f, arrival), tint, .65f * (1f - arrival), ring: true);
            float flash = Mathf.Sin(Mathf.PI * arrival) * (1f - arrival);
            AddQuad(destination, Vector2.right, new Vector2(.31f, .48f), tint, flash);
        }

        mesh.Clear();
        mesh.SetVertices(vertices);
        mesh.SetColors(colors);
        mesh.SetUVs(0, uv);
        mesh.SetUVs(1, shapeUv);
        mesh.SetTriangles(indices, 0);
    }

    private static Vector2 GrainAt(float t, Vector2 destination, Vector2 spread)
    {
        float inward = t * t * (2f - t);
        return destination * inward + spread * (4f * t * (1f - t));
    }

    private void AddQuad(Vector2 center, Vector2 axis, Vector2 halfSize, Color32 color, float alpha, bool ring = false)
    {
        int first = vertices.Count;
        Vector2 across = Vector2.Perpendicular(axis) * halfSize.y;
        axis *= halfSize.x;
        vertices.Add(center - axis - across);
        vertices.Add(center - axis + across);
        vertices.Add(center + axis + across);
        vertices.Add(center + axis - across);
        color.a = (byte)Mathf.RoundToInt(255f * Mathf.Clamp01(alpha));
        for (int i = 0; i < 4; i++)
        {
            uv.Add(QuadUv[i]);
            shapeUv.Add(ring ? Vector2.one : Vector2.zero);
            colors.Add(color);
        }
        indices.Add(first);
        indices.Add(first + 1);
        indices.Add(first + 2);
        indices.Add(first);
        indices.Add(first + 2);
        indices.Add(first + 3);
    }

    private void OnDestroy()
    {
        if (mesh != null) Destroy(mesh);
    }
}
