using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// 레일건의 풀 개체마다 메시 하나를 재사용한다. 시안의 칸 단위, 시간과 타일 배치는
// tools/Art/RailgunPreview의 laser.js, smoke.js, BakeUnity.cjs와 맞춘다.
internal sealed class RailgunLaserVisual
{
    internal const float TrailDuration = .48f;
    private static readonly int ShotId = Shader.PropertyToID("_Shot");
    private static readonly int WallNormalId = Shader.PropertyToID("_WallNormal");
    private readonly MeshRenderer renderer;
    private readonly Mesh mesh;
    private readonly MaterialPropertyBlock properties = new();
    private readonly List<Vector3> positions = new(160);
    private readonly List<Vector4> uv = new(160);
    private readonly List<int> indices = new(240);
    private readonly List<float> hits = new(4);

    internal RailgunLaserVisual(GameObject host, Material material)
    {
        mesh = new Mesh { name = "RailgunLaser", hideFlags = HideFlags.DontSave };
        mesh.MarkDynamic();
        host.AddComponent<MeshFilter>().sharedMesh = mesh;
        renderer = host.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        renderer.lightProbeUsage = LightProbeUsage.Off;
        renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
        renderer.sortingLayerName = "Particle";
        renderer.sortingOrder = 8;
        AboveDarkness.Include(renderer);
        renderer.enabled = false;
    }

    internal void Dispose() => Object.Destroy(mesh);

    internal void Reset()
    {
        renderer.enabled = false;
        hits.Clear();
    }

    internal void AddHit(float distance) => hits.Add(distance);

    // 사선으로 쏴도 섬광이 벽 뒤로 새지 않게 기존 지형 판정의 법선을 사용한다.
    internal void SetWall(Vector2 normal) =>
        properties.SetVector(WallNormalId, renderer.transform.InverseTransformDirection(normal));

    private void Begin()
    {
        positions.Clear();
        uv.Clear();
        indices.Clear();
    }

    // 타일 번호의 소수부는 다음 프레임과의 혼합 비율이다. -1, -2는 본탄과 추가타의 광선 단면이다.
    private void Quad(float x, float y, float w, float h, float tile, float opacity = 1f, float angle = 0f)
    {
        int i = positions.Count;
        float sin = Mathf.Sin(angle), cos = Mathf.Cos(angle);
        var right = new Vector3(cos, sin) * (.5f * w);
        var up = new Vector3(-sin, cos) * (.5f * h);
        var center = new Vector3(x, y);
        positions.Add(center - right + up);
        positions.Add(center + right + up);
        positions.Add(center + right - up);
        positions.Add(center - right - up);
        uv.Add(new Vector4(0, 0, tile, opacity));
        uv.Add(new Vector4(1, 0, tile, opacity));
        uv.Add(new Vector4(1, 1, tile, opacity));
        uv.Add(new Vector4(0, 1, tile, opacity));
        indices.Add(i); indices.Add(i + 1); indices.Add(i + 2);
        indices.Add(i); indices.Add(i + 2); indices.Add(i + 3);
    }

    private void Submit(float length = 0f, float age = 0f, float heat = 0f, bool blocked = false)
    {
        renderer.enabled = positions.Count > 0;
        if (!renderer.enabled) return;
        mesh.Clear(false);
        mesh.SetVertices(positions);
        mesh.SetUVs(0, uv);
        mesh.SetTriangles(indices, 0);
        properties.SetVector(ShotId, new Vector4(length, age, heat, blocked ? 1f : 0f));
        renderer.SetPropertyBlock(properties);
    }

    internal void Gate(float progress)
    {
        Begin();
        Quad(0, 0, 1.36f, .8f, 134f + 9f * Mathf.Clamp01(progress));
        Submit();
    }

    internal void Draw(float age, float length, bool blocked, float heat, int echoIndex = 0)
    {
        Begin();
        bool echo = echoIndex != 0;
        if (length > .001f)
        {
            TrailSmoke(age, length, heat, echoIndex);
            if (age < .36f)
            {
                float width = echo ? .39f : .72f;
                Quad(length * .5f, 0, length, 3.24f * width, echo ? -2 : -1, width);
            }
        }

        float time = echo ? .12f : .14f;
        if (age < time)
        {
            float first = echo ? 64 : 0;
            float muzzle = echo ? 1.82f : 3.12f;
            float impact = echo ? 1.43f : 2.34f;
            float frame = 15f * Mathf.Pow(age / time, 2f / 3f);
            Quad(0, 0, 2f * muzzle, 1.23f * muzzle, first + frame);
            bool atEnd = false;
            foreach (float d in hits)
            {
                if (length - d <= .3f) atEnd = true;
                if (age < .86f * time)
                    Quad(d, 0, 1.18f * impact, 1.23f * impact,
                        first + 16f + 15f * Mathf.Pow(age / (.86f * time), 2f / 3f));
            }
            if (blocked || (!atEnd && length > .3f))
                Quad(length, 0, (blocked ? 2f : 1.18f) * impact, 1.23f * impact,
                    first + (blocked ? 48f : 32f) + frame);
        }
        Submit(length, age, heat, blocked);
    }

    // 발사선 전 구간에서 동시에 생긴다. 왼쪽 사격에서도 상승 방향은 위쪽이다.
    private void TrailSmoke(float age, float length, float heat, int index)
    {
        float t = age / TrailDuration;
        float power = Smooth(.035f, .235f, t) * (1 - Smooth(.24f, 1, t)) *
            (.56f + .35f * heat) * (index > 0 ? .54f : 1);
        if (power < .002f) return;
        int count = Mathf.CeilToInt(length / .36f);
        float step = length / count, spread = 1 - Mathf.Exp(-3 * t);
        float side = renderer.transform.right.x < 0 ? -1 : 1;
        float scale = index > 0 ? .62f : 1;
        for (int j = 0; j < count; j++)
        {
            float seed = j * 2.39996f + index * 4.83f;
            float x = (j + .5f + .13f * Mathf.Cos(seed)) * step;
            float bend = .62f * Mathf.Sin(1.15f * x + .51f * index + 1.8f * t);
            float curl = Mathf.Sin(2.51f * x + bend + index * 1.7f - 2.8f * t)
                + .36f * Mathf.Sin(5.13f * x + seed + 3 * t);
            float rise = t * (.47f + .22f * curl + .09f * Mathf.Sin(seed)) * scale;
            float width = (.77f + .36f * spread) * (.93f + .18f * Mathf.Sin(seed));
            float height = (.073f + .72f * t) * (.98f + .26f * Mathf.Cos(seed)) * scale;
            float edge = Smooth(0, .9f, x) * Smooth(0, .67f, length - x);
            float alpha = power * edge * (.72f + .23f * Mathf.Sin(seed + 2 * t));
            Quad(x, side * rise, width, side * height, 128 + (j * 5 + 3 * index) % 6,
                alpha, -.13f * side * curl * spread);
        }
    }

    internal void Vent(float age, float heat, float facing, Vector2 second)
    {
        Begin();
        Plume(Vector2.zero, age - .038f, .94f + heat * .36f, .34f + heat * .51f, .32f, 1.5f, facing);
        if (heat > .55f)
            Plume(second, age - .5f, .82f, heat >= 1f ? .63f : .34f, .17f, 2.7f, facing);
        Submit();
    }

    private void Plume(Vector2 offset, float age, float life, float power, float wind, float seed, float facing)
    {
        if (age <= 0 || age >= life) return;
        float t = age / life;
        for (int j = 0; j < 15; j++)
        {
            float emitted = j / 14f;
            float u = (t - emitted * .54f) / (.59f - .13f * emitted);
            if (u <= 0 || u >= 1) continue;
            float roll = Mathf.Sin(seed + j * 2.41f);
            float alpha = Smooth(0, .084f, u) * (1 - Smooth(.26f, 1, u)) * (.67f - .28f * emitted);
            float lift = (.63f + power * .6f) * (1.83f * u + .44f * u * u) * (.94f + .094f * roll);
            float turn = lift * 3.8f - t * 7 + seed;
            float drift = lift * wind + (.15f * Mathf.Sin(turn) + .059f * roll) * Mathf.Min(1, lift * 2.6f);
            float w = (.14f + 1.18f * u) * (.91f + .22f * roll) * (.79f + .27f * power);
            Quad(offset.x + drift * facing, offset.y + lift, w * facing, w * 1.36f,
                128 + (j + Mathf.FloorToInt(seed * 4)) % 6, alpha * power,
                -facing * (.28f * Mathf.Sin(turn) + u * roll * 1.62f));
        }
    }

    private static float Smooth(float a, float b, float value)
    {
        float t = Mathf.Clamp01((value - a) / (b - a));
        return t * t * (3 - 2 * t);
    }
}
