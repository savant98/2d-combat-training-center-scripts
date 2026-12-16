using System.Collections.Generic;
using UnityEngine;

/// <summary>돌과 먼지를 한 메시로 그린다. 지면에서 부상한 마지막 위치를 기준으로 사출한다.</summary>
[RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
public sealed class HammerGroundFlatteningDebris : MonoBehaviour
{
    private const int Capacity = 360;
    private const int Solid = 31;
    private const float Pixels = 64f;
    private readonly List<Vector3> positions = new(Capacity * 4);
    private readonly List<Vector2> uv = new(Capacity * 4);
    private readonly List<Color32> colors = new(Capacity * 4);
    private readonly int[] triangles = new int[Capacity * 6];
    private Mesh mesh;
    private static readonly Color Cyan = new Color32(100, 237, 255, 255);
    private static readonly Color Pink = new Color32(255, 66, 198, 255);
    private static readonly Color[] Stone = {
        new Color32(182,170,152,255), new Color32(106,100,91,255),
        new Color32(148,140,126,255), new Color32(76,72,65,255)
    };

    private void Awake()
    {
        for (int i = 0, v = 0; i < triangles.Length; i += 6, v += 4)
        {
            triangles[i] = triangles[i + 3] = v;
            triangles[i + 1] = v + 2;
            triangles[i + 2] = v + 1;
            triangles[i + 4] = v + 3;
            triangles[i + 5] = v + 2;
        }
        mesh = new Mesh { name = "HammerGroundFlatteningDebris" };
        mesh.MarkDynamic();
        GetComponent<MeshFilter>().sharedMesh = mesh;
    }

    private void OnDestroy()
    {
        if (mesh != null) Destroy(mesh);
    }

    // 시안과 난수 열을 일치시켜 충전, 정지, 풀 재사용 중에도 파편이 튀지 않게 한다.
    private static readonly float[] Seeds = BuildSeeds();
    private static float[] BuildSeeds()
    {
        var values = new float[1024];
        for (int i = 0; i < values.Length; i++)
        {
            double n = System.Math.Sin(i * 73.113 + 4.21) * 43758.5453;
            values[i] = (float)(n - System.Math.Floor(n));
        }
        return values;
    }
    private static float R(int i) => Seeds[i];

    internal void Charge(Vector3 tip, float clock)
    {
        transform.position = tip;
        for (int i = 0; i < 78; i++)
        {
            float u = Mathf.Repeat(clock * (.9f + .48f * R(i)) + R(i + 91), 1f);
            float a = 2f * Mathf.PI * R(i + 130) + u * .28f;
            float radius = 238f - 209f * u * u;
            Quad(Solid, Mathf.Cos(a) * radius, Mathf.Sin(a) * radius,
                3f + u * 17f * R(i + 323), .6f + R(505 + i) * 1.4f, a,
                i % 3 == 1 ? Cyan : Pink, Mathf.Sin(u * Mathf.PI) * .9f);
        }
        Upload();
    }

    internal void Lift(float age)
    {
        const float launchAt = HammerGroundFlatteningColumn.Delay;
        float elapsed = age - launchAt;
        float jet = Mathf.Max(0f, elapsed);
        float progress = Mathf.Clamp01(age / launchAt);
        float local = .10f * progress * (.70f + .30f * progress);
        transform.localPosition = Vector3.zero;
        if (age > .10f && elapsed < .06f)
        {
            // 돌과 색이 섞이지 않도록 수렴선만 착탄점 가까이로 모은다.
            float t = Mathf.Clamp01((age - .10f) / (launchAt - .10f));
            float pull = Mathf.SmoothStep(0f, 1f, (elapsed + .32f) / .32f);
            float fade = 1f - Mathf.SmoothStep(0f, 1f, elapsed / .06f);
            for (int i = 0; i < 35; ++i)
            {
                float f = Mathf.Repeat(t * (1.26f + .51f * R(i + 5)) + R(i + 61), 1f);
                float side = i % 2 == 0 ? -1f : 1f;
                float r = Mathf.Pow(1f - f, 1.6f);
                float x = side * (17f + r * (180f + R(i + 95) * 320f)) * (1f - .78f * pull);
                float y = r * (9f + R(i + 6) * 92f) + 13f;
                Quad(Solid, x, y, 4f + 30f * f, 1.1f + R(i) * 1.25f, side * R(4 + i) * .2f,
                    i % 3 == 0 ? Pink : Cyan, .57f * Mathf.Sin(Mathf.PI * f) * t * fade);
            }
        }
        // 분출 시와 마지막 타격 때 수직으로 튀는 가는 빛줄기.
        float wave = jet < .48f ? jet : jet - .48f;
        if (wave > 0f && wave < .25f)
        {
            float u = wave / .25f;
            float rise = 1f - Mathf.Pow(1f - u, 3f);
            for (int i = 0; i < 29; ++i)
            {
                float x = (i % 2 == 0 ? -1f : 1f) * (97f + R(i + 10) * 383f) * (1f + rise * .2f);
                float length = (45f + R(i) * 161f) * (1f - u);
                Quad(Solid, x, (150f + R(i + 6) * 730f) * rise - .5f * length, 1.2f + R(i) * 2.25f,
                    length, -.00035f * x, i % 3 == 0 ? Pink : Cyan, .7f * Mathf.Sin(Mathf.PI * u));
            }
        }
        if (jet >= .42f)
        {
            if (positions.Count == 0) Clear();
            else Upload();
            return;
        }
        if (jet < .27f)
        {
            for (int i = 0; i < 43; i++)
            {
                float u = Mathf.Clamp01((local - .018f * R(i + 60)) / .10f);
                float x = (i % 2 == 1 ? 1f : -1f) * (72f + R(i + 46) * 451f + u * 36f + jet * 124f);
                float y = (14f + R(i + 38) * 84f) * u + jet * (702f + R(i + 75) * 1420f);
                float w = (61f + R(i + 81) * 157f) * (.69f + u * .45f);
                float alpha = (.15f + .19f * R(i + 44)) * Mathf.SmoothStep(0f, 1f, u * 3f);
                Quad(20 + i % 7, x, y, w, (.34f + u * .36f) * w + jet * 320f, 0f,
                    Color.white, alpha * (1f - Mathf.SmoothStep(0f, 1f, jet / .27f)));
            }
        }
        for (int i = 139; i >= 0; i--)
        {
            float side = i % 2 == 1 ? 1f : -1f;
            float zone = i < 20 ? (i / 2 + R(i + 65)) * .1f : R(i + 70);
            float delay = .002f + .012f * R(i + 541) + zone * .014f;
            if (local <= delay) continue;
            float u = 1f - Mathf.Clamp01((local - delay) / (.10f - delay));
            float lift = 1f - u * u;
            float h = 1.17f * ((i < 20 ? 78f : 18f) + (i % 3 == 0 ? 216f : 155f) * R(i + 15));
            float vx = side * (95f + 411f * R(i + 51)), vy = 1960f + 1210f * R(i + 71);
            float x = side * (69f + zone * 478f - (8f + 33f * R(i + 58)) * lift) + vx * jet;
            float y = h * lift + vy * jet - 535f * jet * jet;
            if (y > 850f) continue;
            float angle = -R(i + 43) * Mathf.PI * 2f - side * (lift * (.42f + R(i + 12)) + jet * (6f + R(i + 3) * 11f));
            float alpha = Mathf.SmoothStep(0f, 1f, lift / .26f);
            if (i >= 20)
            {
                float size = 1.4f + R(i + 44) * R(i + 44) * 5f;
                Quad(Solid, x, y, size, size * .72f, angle, Stone[i % 4], alpha * (.41f + .59f * R(i + 711)));
                continue;
            }
            float radius = (i % 3 == 0 ? 22f : 10f) + R(724 + i) * 10f;
            for (int j = 0; j < 5; j++)
            {
                int k = i * 37 + j;
                float f = R(k + 17), lag = .024f * f * Mathf.SmoothStep(0f, 1f, jet / .027f);
                float size = (.072f + R(k + 91) * .164f) * radius;
                Quad(Solid, x + radius * 1.38f * (R(k + 62) - .5f) - vx * lag,
                    y - radius * (.38f + 1.53f * f * lift) - vy * lag, size, size * .59f,
                    angle + j, Stone[j % 2], alpha * (.49f - .32f * f));
            }
            Quad(i, x, y, 2f * radius, 2f * radius, angle, Color.white, alpha);
        }
        Upload();
    }

    private void Quad(int tile, float x, float y, float width, float height, float angle, Color color, float alpha)
    {
        var center = new Vector3(x, y, 0f) / Pixels;
        var dir = new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0f);
        var right = dir * (width / (2f * Pixels));
        var up = new Vector3(-dir.y, dir.x, 0f) * (height / (2f * Pixels));
        positions.Add(center - right - up);
        positions.Add(center + right - up);
        positions.Add(center + right + up);
        positions.Add(center - right + up);
        float u = tile % 8 * .125f, v = 1f - (tile / 8 + 1) * .25f;
        uv.Add(new Vector2(u, v));
        uv.Add(new Vector2(u + .125f, v));
        uv.Add(new Vector2(u + .125f, v + .25f));
        uv.Add(new Vector2(u, v + .25f));
        color.a = alpha;
        for (int i = 0; i < 4; i++) colors.Add(color);
    }

    private void Upload()
    {
        mesh.Clear();
        mesh.SetVertices(positions);
        mesh.SetUVs(0, uv);
        mesh.SetColors(colors);
        mesh.SetTriangles(triangles, 0, positions.Count / 4 * 6, 0);
        positions.Clear();
        colors.Clear();
        uv.Clear();
    }

    internal void Clear()
    {
        if (mesh != null && mesh.vertexCount != 0) mesh.Clear();
    }
}
