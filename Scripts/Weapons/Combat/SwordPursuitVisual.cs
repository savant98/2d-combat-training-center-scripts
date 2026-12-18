using System.Collections.Generic;
using UnityEngine;
using static SwordPursuit;

// 검 모형과 참격 셰이더는 기본 콤보와 공유하고, 정지 구간의 진행도만 별도로 전달한다.
internal sealed class SwordPursuitVisual
{
    private readonly SwordPursuitStorm storm;
    private readonly SpriteRenderer[] crescent = new SpriteRenderer[2];
    private readonly LineRenderer[] sparks = new LineRenderer[9];
    private Vector2 cutTip;
    private readonly PlayerController player;
    private readonly PlayerSwordComboRig rig;
    private readonly SwordPursuitMarker marker;
    private readonly Transform model;
    private readonly GameObject root;
    private readonly MaterialPropertyBlock block = new();
    private readonly List<Renderer> hidden = new();
    private readonly List<Renderer> actor = new();
    private readonly LineRenderer[] streaks = new LineRenderer[3];
    private readonly float radius;
    private Vector2 trailStart;
    private readonly SwordPursuitActor actorPose;
    private readonly SwordPursuitSweep sweep;
    private readonly SwordPursuitCamera camera;
    private readonly List<Renderer> masked = new();
    private Vector2 origin, target, contact, end;
    private int direction;
    private bool disappeared;

    internal SwordPursuitVisual(PlayerController owner, SwordPursuitWeaponSO skill)
    {
        player = owner;
        rig = owner.GetComponentInChildren<PlayerSwordComboRig>(true);
        model = player.animator.transform;
        radius = skill.stormRadius;
        var source = rig != null ? rig.MainBlade : null;
        marker = new SwordPursuitMarker(owner.transform, source);
        root = new GameObject("SwordPursuitFX");
        root.transform.SetParent(owner.transform, false);
        storm = new SwordPursuitStorm(root.transform, skill);
        for (int i = 0; i < crescent.Length; i++)
            crescent[i] = WeaponTraitEffects.MakeSprite(i == 0 ? "ReturnBack" : "ReturnFront", root.transform, skill.arcMaterial, i == 0 ? 9 : 44);
        for (int i = 0; i < sparks.Length; i++)
            sparks[i] = WeaponTraitEffects.MakeLine("ReturnSpark", root.transform);
        for (int i = 0; i < streaks.Length; i++)
            streaks[i] = WeaponTraitEffects.MakeLine("PursuitTrail", root.transform);
        var blade = MakeSword("PursuitBlade", root.transform, source);
        actorPose = new SwordPursuitActor(root.transform, model, blade);
        camera = new SwordPursuitCamera(root.transform);
        sweep = new SwordPursuitSweep(root.transform, streaks[0].sharedMaterial);
        root.SetActive(false);
    }

    internal static MeshRenderer MakeSword(string name, Transform parent, MeshRenderer source)
    {
        if (source == null) return null;
        var sword = new GameObject(name);
        sword.transform.SetParent(parent, false);
        sword.AddComponent<MeshFilter>().sharedMesh = source.GetComponent<MeshFilter>().sharedMesh;
        var renderer = sword.AddComponent<MeshRenderer>();
        renderer.sharedMaterials = source.sharedMaterials;
        renderer.sortingLayerID = source.sortingLayerID;
        renderer.sortingOrder = 12;
        return renderer;
    }

    internal void Mark(Vector2 from, Bounds bounds, bool changed) => marker.Show(from, bounds, changed);
    internal void HideMarker() => marker.Hide();

    internal void Begin(Vector2 start, Vector2 center, int facing)
    {
        direction = facing;
        origin = start;
        trailStart = start - new Vector2(.22f * facing, .11f);
        root.SetActive(true);
        storm.Hide();
        foreach (var arc in crescent) arc.enabled = false;
        foreach (var spark in sparks) spark.enabled = false;
        foreach (var line in streaks) line.enabled = false;
        sweep.Hide();
        camera.Begin();
        player.AbilityManager.AttackAbility.GearVisual?.UsePursuitActor(actorPose.ChargeRig, facing);
        model.GetComponentsInChildren(true, actor);
        var weapon = model.Find("WeaponModel");
        foreach (var renderer in actor)
        {
            if (renderer.forceRenderingOff) continue;
            if (renderer.name != "Circle" && renderer.name != "Hub" && !renderer.transform.IsChildOf(weapon)) continue;
            masked.Add(renderer);
            renderer.forceRenderingOff = true;
        }
        actor.Clear();
        Entry(center, 0f);
    }

    internal void Entry(Vector2 center, float time)
    {
        target = center;
        var pose = SwordPursuitPose.Entry(origin, target, direction, time);
        actorPose.Show(pose);
        actorPose.Wake(origin, target, direction, time);
        Trail(pose.Body, Ramp(time, Approach, .176f));
        camera.Frame(origin, target, direction, time);
    }

    internal void Disappear()
    {
        foreach (var line in streaks) line.enabled = false;
        player.GetComponentsInChildren(true, actor);
        foreach (var renderer in actor)
        {
            if (renderer.forceRenderingOff || renderer.transform.IsChildOf(root.transform)) continue;
            hidden.Add(renderer);
            renderer.forceRenderingOff = true;
        }
        actor.Clear();
        actorPose.Hide();
        disappeared = true;
    }

    private void Reveal()
    {
        foreach (var renderer in hidden)
            if (renderer != null) renderer.forceRenderingOff = false;
        hidden.Clear();
        disappeared = false;
    }

    internal void Storm(Vector2 center, Vector2 at, float t)
    {
        target = center;
        contact = at;
        storm.Draw(center, direction, t);
        camera.Frame(origin, target, direction, StormStart + t);
        if (t < StormEnd) return;
        if (disappeared) Reveal();

        var pose = SwordPursuitPose.Draw(center, at, direction, t);
        actorPose.Show(pose);
        trailStart = center + Vector2.right * (direction * 3.83f);
        float advance = Ramp(t, StormEnd + .094f, Impact - .009f);
        if (advance > 0f)
        {
            var front = pose.Body - Vector2.right * (direction * 1.38f * Ramp(t, Impact - .031f, Impact + .002f));
            Trail(front, advance);
        }
        sweep.Draw(center, contact, end, direction, t - Impact, 0f);
    }

    internal void Explode(Vector2 center)
    {
        if (rig != null) rig.StartExplosion(center, -direction, Vector2.zero, .34f, 1.4f * radius / 2.6f);
    }

    internal void BeginReturn(Vector2 destination) => end = destination;

    internal void Return(Vector2 at, float time, float span)
    {
        var pose = SwordPursuitPose.Return(at, direction, time, span);
        actorPose.Show(pose);
        actorPose.Wake(contact, end, direction, time, span);
        camera.Frame(origin, target, direction, StormStart + Impact + time, span);
        sweep.Draw(target, contact, end, direction, time, span);
        float wind = span - ReturnSwing(span);
        var front = at - Vector2.right * (direction * 1.38f);
        Trail(front, 1f - Ramp(time, wind, span + .048f));
        if (time < wind) return;
        if (time <= span) cutTip = pose.Tip;
        DrawCrescent(at, time - span);
    }

    internal static float Ramp(float value, float start, float end) =>
        Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(start, end, value));

    private void DrawCrescent(Vector2 at, float age)
    {
        float extension = (at.x - cutTip.x) * direction;
        float follow = Mathf.Clamp01(age / FollowTime);
        float fade = Ramp(extension, .06f, 2.24f) * (1f - Ramp(follow, .32f, 1f));
        if (fade <= 0f) return;
        float drift = Ramp(follow, .16f, 1f);
        float length = extension * .48f;
        var nose = cutTip - Vector2.right * (direction * .06f * drift);
        var center = nose + Vector2.right * (direction * length);
        float size = length * 2f / .72f;
        block.SetFloat("_Peak", .94f);
        block.SetFloat("_Tip", .95f);
        block.SetFloat("_Head", 0f);
        block.SetFloat("_Width", .36f * (1f - .68f * drift));
        block.SetFloat("_Flare", 1f - Ramp(age, .003f, .094f));
        block.SetColor("_TailColor", new Color(.14f, .67f, 1.45f));
        block.SetColor("_HeadColor", new Color(1.4f, .58f, 1.27f));
        for (int i = 0; i < crescent.Length; ++i)
        {
            var arc = crescent[i];
            arc.enabled = true;
            arc.transform.position = center;
            arc.transform.localScale = new Vector3(-direction * size, size * (i == 0 ? .365f : .325f), 1f);
            block.SetFloat("_Tail", (i == 0 ? 1.91f - .55f * drift : -2.13f + .55f * drift) * Mathf.Rad2Deg);
            block.SetFloat("_Alpha", fade * (i == 0 ? .85f : 1f));
            arc.SetPropertyBlock(block);
        }
        for (int i = 0; i < sparks.Length; ++i)
        {
            float v = Mathf.Repeat(.618f * i + .18f, 1f);
            float f = (age + .022f * v) / (.073f + .105f * Mathf.Repeat(.37f * i, 1f));
            var line = sparks[i];
            line.enabled = f >= 0f && f < 1f;
            if (!line.enabled) continue;
            float angle = (i % 2 == 0 ? 1.91f : -2.13f) * v;
            var start = center + new Vector2(-direction * length * Mathf.Cos(angle), .35f * length * Mathf.Sin(angle));
            var end = start + new Vector2(-direction * f * (.1f + .37f * v), f * (v - .45f) * .36f);
            Color ink = i % 3 == 0 ? new Color(.43f, .94f, 1f) : Color.white;
            WeaponTraitEffects.SetLine(line, end + Vector2.right * (direction * .11f * (1f - f)), end, .032f * (1f - f), ink);
            ink.a = (1f - f) * fade;
            line.startColor = line.endColor = ink;
        }
    }

    private void Trail(Vector2 at, float power)
    {
        Vector2 side = Vector2.Perpendicular(at - trailStart).normalized;
        for (int i = 0; i < streaks.Length; i++)
        {
            var line = streaks[i];
            line.enabled = power > 0f;
            if (!line.enabled) continue;
            Vector2 dy = side * (i == 0 ? .085f : i == 1 ? -.068f : 0f);
            Color color = i == 0 ? new Color(.96f, .31f, 1f) : i == 1 ? new Color(.11f, .86f, 1f) : Color.white;
            color.a = power;
            WeaponTraitEffects.SetLine(line, trailStart + dy, at + dy, (i == 2 ? .11f : .057f) * power, color);
            line.startWidth *= .1f;
            line.startColor = new Color(color.r, color.g, color.b, 0);
        }
    }

    internal void Reset()
    {
        Reveal();
        foreach (var renderer in masked)
            if (renderer != null) renderer.forceRenderingOff = false;
        masked.Clear();
        camera.End();
        if (root != null) root.SetActive(false);
    }

    internal void Dispose() => sweep.Dispose();
}
