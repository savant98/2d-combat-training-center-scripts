using UnityEngine;
using static SwordPursuit;

// 한 타의 주 칼날과 두 보조 칼날은 같은 시계로 움직인다. 피해 판정은 SwordPursuit에서만 처리한다.
internal sealed class SwordPursuitStorm
{
    private const float Life = .25f;
    private const int Layers = 3;
    private const int Slots = 4; // 250ms 잔광에 62.5ms 간격으로 최대 네 타가 겹친다.
    private static readonly Vector2[] Planes =
    {
        new(.53f, .49f), new(-.78f, .53f), new(.07f, -.51f), new(1.06f, -.44f), new(-.28f, .64f)
    };

    private readonly Transform field;
    private readonly SpriteRenderer[] arcs = new SpriteRenderer[Layers * Slots * 2];
    private readonly LineRenderer[] flashes = new LineRenderer[6];
    private readonly LineRenderer[] fragments = new LineRenderer[16 + 6 * Layers];
    private readonly SpriteRenderer haze;
    private readonly LineRenderer rim;
    private readonly MaterialPropertyBlock block = new();
    private readonly float radius;

    internal SwordPursuitStorm(Transform parent, SwordPursuitWeaponSO skill)
    {
        radius = skill.stormRadius;
        field = new GameObject("BladeStorm").transform;
        field.SetParent(parent, false);
        for (int i = 0; i < arcs.Length; ++i)
        {
            bool rear = (i & 1) == 0;
            var arc = WeaponTraitEffects.MakeSprite(rear ? "StormBack" : "StormFront", field, skill.arcMaterial, rear ? -10 : 43);
            if (rear) arc.sortingLayerName = "Default";
            arcs[i] = arc;
        }
        var taper = new AnimationCurve(new Keyframe(0f, 0f), new Keyframe(.5f, 1f), new Keyframe(1f, 0f));
        for (int i = 0; i < flashes.Length; i++)
        {
            var line = WeaponTraitEffects.MakeLine("CutFlash", field);
            line.useWorldSpace = false;
            line.positionCount = 3;
            line.SetPosition(1, Vector3.zero);
            line.widthCurve = taper;
            line.sortingOrder = 44 + i % 2;
            flashes[i] = line;
        }
        haze = WeaponTraitEffects.MakeSprite("StormHaze", field, null, -12);
        haze.sortingLayerName = "Default";
        haze.sprite = HazeSprite();
        haze.transform.localScale = new Vector3(2.16f, 2.08f, 1f) * radius;
        rim = WeaponTraitEffects.MakeLine("StormRim", field);
        rim.sortingLayerName = "Default";
        rim.sortingOrder = -11;
        rim.useWorldSpace = false;
        rim.loop = true;
        rim.positionCount = 80;
        rim.startWidth = rim.endWidth = .041f;
        for (int i = 0; i < rim.positionCount; ++i)
        {
            float a = 2f * Mathf.PI * i / rim.positionCount;
            rim.SetPosition(i, new Vector3(Mathf.Cos(a), Mathf.Sin(a) * (.51f / .71f)) * radius);
        }
        for (int i = 0; i < fragments.Length; ++i)
        {
            var line = WeaponTraitEffects.MakeLine("StormFragment", field);
            line.useWorldSpace = false;
            line.positionCount = 2;
            line.startWidth = .014f;
            line.endWidth = .055f;
            if ((i & 1) == 0)
            {
                line.sortingLayerName = "Default";
                line.sortingOrder = -9;
            }
            fragments[i] = line;
        }
        Hide();
    }

    internal void Hide() => field.gameObject.SetActive(false);

    private static float PlaneAngle(int index) => Planes[index % Planes.Length].x + (index / Planes.Length) * .46f;

    internal void Draw(Vector2 center, int facing, float time)
    {
        if (time >= Impact) { Hide(); return; }
        if (!field.gameObject.activeSelf)
        {
            field.gameObject.SetActive(true);
            field.localScale = new Vector3(facing, .71f, 1f);
        }
        field.position = center;
        float fade = 1f - SwordPursuitVisual.Ramp(time, StormEnd, Impact - .024f);
        for (int layer = 0; layer < Layers; ++layer)
        {
            float sweep = Beat * (layer == 0 ? .88f : .93f);
            float offset = layer == 0 ? Beat * .5f - sweep * .45f : (layer - 1) * Beat * .5f;
            int newest = Mathf.Min(CutCount - 1, Mathf.FloorToInt((time - offset) / Beat));
            for (int i = 0; i < Slots; i++)
            {
                int index = newest - i;
                int slot = 2 * (layer * Slots + i);
                DrawStroke(slot, index, layer, time - offset - index * Beat, sweep, fade);
            }
        }
        DrawFlashes(time);
        DrawFragments(time);
    }

    // 시안의 반경 37%에서 밝기 40%인 그라데이션을 모든 시전에서 공유한다.
    private static Sprite softDisc;
    private static Sprite HazeSprite()
    {
        if (softDisc != null) return softDisc;
        const int size = 96;
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
        {
            name = "PursuitHaze", wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave
        };
        var pixels = new Color32[size * size];
        for (int y = 0; y < size; ++y)
        for (int x = 0; x < size; ++x)
        {
            float r = new Vector2(2 * x + 1 - size, 2 * y + 1 - size).magnitude / size;
            float alpha = r < .37f ? 1f - .6f * r / .37f : .4f * Mathf.Clamp01((1f - r) / .63f);
            pixels[y * size + x] = new Color32(255, 255, 255, (byte)(255f * alpha));
        }
        tex.SetPixels32(pixels);
        tex.Apply(false, true);
        softDisc = Sprite.Create(tex, new Rect(0, 0, size, size), Vector2.one * .5f, size, 0, SpriteMeshType.FullRect);
        softDisc.hideFlags = HideFlags.HideAndDontSave;
        return softDisc;
    }

    // 게임 난수를 건드리지 않고 시안에서 정한 궤도와 수렴 시점을 재현한다.
    private static float Variation(double seed)
    {
        double value = System.Math.Sin(seed * 434.6 + 6.12) * 37261.35;
        return (float)(value - System.Math.Floor(value));
    }

    private void DrawFragments(float time)
    {
        float alpha = SwordPursuitVisual.Ramp(time, 0f, .042f) * (1f - SwordPursuitVisual.Ramp(time, StormEnd - .012f, Impact));
        haze.color = new Color(.41f, .29f, 1f, .48f * alpha);
        rim.startColor = rim.endColor = new Color(.76f, .41f, .93f, .64f * alpha);
        float collapse = SwordPursuitVisual.Ramp(time, StormEnd - .04f, Impact);
        float phase = Mathf.Clamp01(time / StormEnd);
        for (int i = 0; i < fragments.Length; ++i)
        {
            float speed = Variation(i + 61);
            float sign = (i & 1) == 0 ? -1f : 1f;
            float angle = 2.4f * i + sign * (time * (4.8f + speed * 4f) + phase * phase * 1.3f);
            float r = radius * (.54f + .47f * Variation(i + 71)) * (1f - .82f * collapse);
            float yScale = -(.33f + speed * .32f) / .71f;
            float tail = angle - sign * (.042f + .11f * speed);
            var line = fragments[i];
            line.SetPosition(0, new Vector3(Mathf.Cos(tail), yScale * Mathf.Sin(tail)) * r);
            line.SetPosition(1, new Vector3(Mathf.Cos(angle), yScale * Mathf.Sin(angle)) * r);
            Color color = i % 3 == 0 ? new Color(1f, .59f, .92f) : new Color(.39f, .87f, 1f);
            color.a = alpha * (.27f + .43f * speed) * (.6f + .4f * Mathf.Sin(12f * time + i));
            line.startColor = color;
            line.endColor = new Color(.95f, .98f, 1f, color.a);
        }
    }

    private void DrawStroke(int slot, int index, int layer, float age, float sweep, float fade)
    {
        bool lead = layer == 0;
        float life = lead ? Life : Life * .94f;
        var back = arcs[slot];
        var front = arcs[slot + 1];
        bool active = index >= 0 && age >= 0f && age < life && fade > 0f;
        back.enabled = front.enabled = active;
        if (!active) return;

        bool last = index == CutCount - 1 && lead;
        int sign = ((index & 1) == 0 ? 1 : -1) * (layer == 1 ? -1 : 1);
        float angle = PlaneAngle(index);
        if (!lead) angle += 1.1f + layer * 1.74f + index * .32f;
        float depth = lead ? Planes[index % Planes.Length].y : layer == 1 ? -.62f : .46f;
        float size = last ? 1f : lead ? .934f + .056f * (index % 2) : .84f + .14f * Variation(index + angle);
        float head = Mathf.Clamp01(age / sweep);
        float tail = SwordPursuitVisual.Ramp(age, sweep * .75f, life) * .99f;
        angle += sign * (SwordPursuitVisual.Ramp(age, 0f, life) - .45f) * .42f;
        var rotation = Quaternion.AngleAxis(angle * Mathf.Rad2Deg, Vector3.forward)
                     * Quaternion.AngleAxis(-Mathf.Acos(depth) * Mathf.Rad2Deg, Vector3.right);
        front.transform.localRotation = back.transform.localRotation = rotation;
        front.transform.localScale = back.transform.localScale = Vector3.one * (2f * radius * size / .72f);

        float gain = Mathf.Sqrt((lead ? 4.4f : .8f) * Beat / (life * Layers));
        float alpha = fade * (1f - SwordPursuitVisual.Ramp(age, sweep, life)) * gain * (last ? 1f : .86f);
        block.SetFloat("_Head", 90f - sign * (-2.41f + 5.02f * head) * Mathf.Rad2Deg);
        block.SetFloat("_Tail", 90f - sign * (-2.41f + 5.02f * tail) * Mathf.Rad2Deg);
        block.SetFloat("_Width", (last ? .304f : .216f) * 1.2f * (lead ? 1f : layer == 1 ? .5f : .35f));
        block.SetFloat("_Flare", lead ? 1f - head : 0f);
        block.SetColor("_TailColor", new Color(.12f, .84f, 1.45f));
        block.SetColor("_HeadColor", new Color(1.4f, .27f, 1.12f));
        block.SetFloat("_HalfMask", 1f);
        block.SetFloat("_Alpha", alpha * .56f);
        back.SetPropertyBlock(block);
        block.SetFloat("_HalfMask", 2f);
        block.SetFloat("_Alpha", alpha);
        front.SetPropertyBlock(block);
    }

    private void DrawFlashes(float time)
    {
        int latest = Mathf.Min(CutCount - 1, Mathf.FloorToInt(time / Beat - .5f));
        for (int i = 0; i < flashes.Length; i += 2)
        {
            int index = latest - i / 2;
            float age = time - (index + .5f) * Beat;
            var edge = flashes[i];
            var core = flashes[i + 1];
            bool active = index >= 0 && age >= 0f && age < .17f;
            core.enabled = edge.enabled = active;
            if (!active) continue;
            float d = 1f - Mathf.Pow(1f - age / .17f, 3f);
            float alpha = 1f - SwordPursuitVisual.Ramp(age, .017f, .17f);
            float angle = PlaneAngle(index) * .72f;
            bool last = index == CutCount - 1;
            var tip = new Vector3(Mathf.Cos(angle), Mathf.Sin(angle) / .71f, 0f) * (radius * (last ? 1.05f : .925f) * (.67f + .33f * d));
            edge.SetPosition(0, -tip);
            edge.SetPosition(2, tip);
            core.SetPosition(0, -tip);
            core.SetPosition(2, tip);
            edge.startColor = new Color(.15f, .82f, 1f, alpha);
            edge.endColor = new Color(1f, .27f, .84f, alpha);
            core.startColor = core.endColor = new Color(1f, .97f, 1f, alpha);
            edge.widthMultiplier = (last ? .46f : .28f) * (1f - d * .85f);
            core.widthMultiplier = edge.widthMultiplier * .31f;
        }
    }
}