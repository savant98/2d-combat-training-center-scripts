using TMPro;
using UnityEngine;

// 적의 실제 피격 범위에 맞춘 네 모서리와 현재 기어 키를 그린다.
internal sealed class SwordPursuitMarker
{
    private readonly GameObject root;
    private readonly SpriteRenderer[] dots = new SpriteRenderer[14];
    private readonly LineRenderer[] corners = new LineRenderer[4];
    private readonly SpriteRenderer frame, inset, cap, capEdge;
    private readonly MeshRenderer sword;
    private readonly TextMeshPro key;
    private static readonly Color Violet = new(.79f, .44f, 1f);
    private static readonly Color Light = new(1f, .87f, 1f);

    private static readonly Color Gold = new(1f, .78f, .28f);

    internal SwordPursuitMarker(Transform parent, MeshRenderer source)
    {
        root = new GameObject("PursuitTarget");
        root.transform.SetParent(parent, false);
        for (int i = 0; i < dots.Length; ++i)
            dots[i] = WeaponTraitEffects.MakeSprite("Guide", root.transform, null, 28);
        for (int i = 0; i < corners.Length; ++i)
            corners[i] = WeaponTraitEffects.MakeLine("Bracket", root.transform);
        frame = WeaponTraitEffects.MakeSprite("SwordFrame", root.transform, null, 33);
        inset = WeaponTraitEffects.MakeSprite("SwordInset", root.transform, null, 34);
        frame.transform.rotation = inset.transform.rotation = Quaternion.Euler(0f, 0f, 45f);
        inset.transform.localScale = Vector3.one * 1.26f;
        inset.color = new Color(.045f, .022f, .12f, .98f);
        sword = SwordPursuitVisual.MakeSword("TargetSword", root.transform, source);
        if (sword != null)
        {
            sword.sortingLayerID = inset.sortingLayerID;
            sword.sortingOrder = 35;
            var glow = new MaterialPropertyBlock();
            glow.SetColor("_EmissionColor", new Color(1.6f, .83f, 2.55f));
            glow.SetFloat("_Body", .32f);
            glow.SetFloat("_Intensity", 2.7f);
            sword.SetPropertyBlock(glow);
            sword.transform.localScale = Vector3.one * 1.16f;
            sword.transform.rotation = Quaternion.Euler(0f, 0f, -53f);
        }
        capEdge = WeaponTraitEffects.MakeSprite("KeyOutline", root.transform, null, 36);
        cap = WeaponTraitEffects.MakeSprite("Keycap", root.transform, null, 37);
        cap.color = inset.color;
        capEdge.color = Gold;
        var label = new GameObject("GearKey");
        label.transform.SetParent(root.transform, false);
        key = label.AddComponent<TextMeshPro>();
        key.alignment = TextAlignmentOptions.Center;
        key.fontSize = 4.1f;
        key.color = Light;
        key.sortingLayerID = cap.sortingLayerID;
        key.sortingOrder = 38;
        Hide();
    }

    internal void Hide() => root.SetActive(false);

    internal void Show(Vector2 origin, Bounds bounds, bool changed)
    {
        if (changed || !root.activeSelf)
        {
            root.SetActive(true);
            key.text = InputBindingDisplay.Get("Gear");
            cap.transform.localScale = new Vector3(Mathf.Max(.68f, key.preferredWidth + .27f), .5f, 1f);
            capEdge.transform.localScale = cap.transform.localScale + new Vector3(.07f, .07f);
        }

        Vector2 center = bounds.center;
        float pulse = .5f + .5f * Mathf.Sin(8f * Time.time);
        Vector2 extent = (Vector2)bounds.extents + Vector2.one * (.17f + pulse * .07f);
        for (int i = 0; i < corners.Length; ++i)
        {
            var sign = new Vector2((i & 1) == 0 ? 1 : -1, i < 2 ? 1 : -1);
            var corner = center + extent * sign;
            var line = corners[i];
            line.positionCount = 3;
            line.SetPosition(0, corner - Vector2.right * (.29f * sign.x));
            line.SetPosition(1, corner);
            line.SetPosition(2, corner - Vector2.up * (.29f * sign.y));
            line.startWidth = line.endWidth = .065f;
            line.startColor = Violet;
            line.endColor = Color.Lerp(Light, Gold, pulse);
        }
        Vector2 aim = center - origin;
        bool showPath = aim.sqrMagnitude > .8f;
        Quaternion along = Quaternion.Euler(0f, 0f, Mathf.Atan2(aim.y, aim.x) * Mathf.Rad2Deg);
        for (int i = 0; i < dots.Length; ++i)
        {
            float t = (i + Mathf.Repeat(Time.time * 3f, 1f)) / dots.Length;
            var dot = dots[i];
            dot.enabled = showPath;
            if (!showPath) continue;
            dot.transform.position = Vector2.Lerp(origin, center, t);
            dot.transform.localScale = new Vector3(Mathf.Clamp(aim.magnitude * .024f, .12f, .29f), .051f, 1f);
            dot.transform.rotation = along;
            dot.color = Color.Lerp(Violet, Light, t) * Mathf.Sin(t * Mathf.PI);
        }

        var prompt = center + Vector2.up * (extent.y + .34f);
        var pivot = prompt + Vector2.up * (1.07f + .065f * pulse);
        frame.transform.position = inset.transform.position = pivot;
        frame.transform.localScale = Vector3.one * (1.32f + .068f * pulse);
        frame.color = Color.Lerp(Gold, Light, pulse);
        if (sword != null)
            sword.transform.position = (Vector3)pivot - sword.transform.TransformVector(Vector3.up * .67f);
        key.transform.position = cap.transform.position = capEdge.transform.position = prompt;
    }
}
