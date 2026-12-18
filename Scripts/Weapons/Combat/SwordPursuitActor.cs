using UnityEngine;

// 돌진 베기 클립과 독립적으로 원본 기어·허브·코어와 검집을 시안의 각도에 맞춰 움직인다.
internal sealed class SwordPursuitActor
{
    private readonly Transform body, gear, core;
    internal SwordGearChargeRig ChargeRig { get; }
    private readonly MeshRenderer blade, sheath;
    private readonly SpriteRenderer[] ghosts = new SpriteRenderer[6];
    private readonly LineRenderer edge, glint;
    private readonly MaterialPropertyBlock glow = new();

    internal SwordPursuitActor(Transform root, Transform model, MeshRenderer sword)
    {
        body = new GameObject("PursuitBody").transform;
        body.SetParent(root, false);
        var circle = model.Find("Circle").GetComponent<SpriteRenderer>();
        gear = Copy(body, circle, 1.56f, 13);
        var hub = Copy(body, model.Find("Hub").GetComponent<SpriteRenderer>(), .96f, 14);
        core = Copy(body, model.Find("WeaponModel/Core").GetComponent<SpriteRenderer>(), .56f, 15);
        var scabbard = model.Find("WeaponModel/SwordModel/Sheath")?.GetComponent<MeshRenderer>();
        sheath = SwordPursuitVisual.MakeSword("PursuitSheath", body.parent, scabbard);
        blade = sword;
        blade.sortingLayerName = "Particle";
        blade.sortingOrder = 17;
        if (sheath != null)
        {
            sheath.sortingLayerName = "Particle";
            sheath.sortingOrder = 10;
        }
        for (int i = 0; i < ghosts.Length; i++)
        {
            var sprite = WeaponTraitEffects.MakeSprite("PursuitEcho", root, null, 8);
            sprite.sprite = circle.sprite;
            sprite.transform.localScale = Vector3.one * (1.56f / circle.sprite.bounds.size.x);
            ghosts[i] = sprite;
        }
        edge = WeaponTraitEffects.MakeLine("BladeLight", root);
        glint = WeaponTraitEffects.MakeLine("BladeGlint", root);
        ChargeRig = new SwordGearChargeRig(gear.GetComponent<SpriteRenderer>(), hub.GetComponent<SpriteRenderer>(),
            core.GetComponent<SpriteRenderer>(), sheath, blade, edge, glint);
    }

    private static Transform Copy(Transform parent, SpriteRenderer source, float width, int order)
    {
        var part = WeaponTraitEffects.MakeSprite(source.name, parent, source.sharedMaterial, order);
        part.sprite = source.sprite;
        part.transform.localScale = Vector3.one * (width / source.sprite.bounds.size.x);
        return part.transform;
    }

    internal void Hide()
    {
        body.gameObject.SetActive(false);
        blade.enabled = edge.enabled = glint.enabled = false;
        if (sheath != null) sheath.enabled = false;
        foreach (var echo in ghosts) echo.enabled = false;
    }

    internal void Show(in SwordPursuitPose pose)
    {
        body.gameObject.SetActive(true);
        body.SetPositionAndRotation(pose.Body, Quaternion.AngleAxis(pose.Facing * pose.Tilt, Vector3.forward));
        body.localScale = new Vector3(pose.Facing * (1f + pose.Lean), 1f - .46f * pose.Lean, 1f);
        gear.localRotation = Quaternion.AngleAxis(pose.Gear, Vector3.forward);
        core.localRotation = Quaternion.AngleAxis(1.32f * pose.Gear, Vector3.forward);
        if (sheath != null)
        {
            float angle = (pose.Returning ? -13f : 193f) + 2.4f * Mathf.Sin(pose.Tilt * Mathf.Deg2Rad);
            var rotation = Quaternion.AngleAxis(pose.Facing == 1 ? 0 : 180, Vector3.up)
                * Quaternion.AngleAxis(angle - 90f, Vector3.forward) * Quaternion.AngleAxis(12f, Vector3.right)
                * Quaternion.AngleAxis(16f, Vector3.up);
            var grip = (Vector3)pose.Body + new Vector3((pose.Returning ? .05f : -.05f) * pose.Facing, .09f);
            sheath.enabled = true;
            sheath.transform.SetPositionAndRotation(grip - rotation * (Vector3.up * .27f), rotation);
            sheath.transform.localScale = Vector3.one * 1.35f;
        }
        blade.enabled = true;
        blade.transform.SetPositionAndRotation(pose.Blade, pose.Rotation);
        blade.transform.localScale = Vector3.one * pose.Scale;
        if (blade.sortingOrder < 30000) blade.sortingOrder = pose.Tip.z * pose.Facing > .05f ? 11 : 17;
        glow.SetColor("_EmissionColor", Color.Lerp(new Color(.76f, .31f, 1.6f), new Color(1.9f, 1.53f, 2.6f), pose.Flash));
        glow.SetFloat("_Intensity", 1.4f + pose.Flash * 1.7f);
        blade.SetPropertyBlock(glow);
        edge.enabled = true;
        WeaponTraitEffects.SetLine(edge, pose.Grip, pose.Tip, .07f + pose.Flash * .09f, new Color(.7f, .41f, 1f, .39f));
        glint.enabled = pose.Flash > .03f;
        if (!glint.enabled) return;
        var offset = new Vector3(.08f, .47f) * pose.Flash;
        WeaponTraitEffects.SetLine(glint, pose.Tip - offset, pose.Tip + offset, .054f, new Color(1f, .92f, 1f, pose.Flash));
    }

    internal void Wake(Vector2 origin, Vector2 target, int facing, float t, float span = 0f)
    {
        bool returning = span > 0f;
        for (int i = 0; i < ghosts.Length; ++i)
        {
            var echo = ghosts[i];
            float at = t - (i + 1) * (returning ? .012f : .013f);
            echo.enabled = returning ? at >= 0f && t <= span && i < 5 : at >= SwordPursuit.Approach;
            if (!echo.enabled) continue;
            var pose = returning
                ? SwordPursuitPose.Return(Vector2.Lerp(origin, target, SwordPursuitPose.Progress(at, span)), facing, at, span)
                : SwordPursuitPose.Entry(origin, target, facing, at);
            echo.transform.SetPositionAndRotation(pose.Body, Quaternion.AngleAxis((pose.Tilt + pose.Gear) * facing, Vector3.forward));
            echo.color = new Color(.4f, .85f, 1f, (returning ? .19f : .33f) * (1f - (i + 1f) / 7f));
        }
    }
}
