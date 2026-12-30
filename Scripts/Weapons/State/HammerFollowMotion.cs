using UnityEngine;

// 원본 방패는 남은 보호 시간과 파동을 끝까지 재생한다. 휘두르기는 같은 프리팹의 해머 부분만
// 한 번 복제해서 쓴다. 패링을 다시 발동하거나 방패의 풀 수명에 연계를 종속시키지 않는다.
internal sealed class HammerFollowMotion
{
    const float First = .20f, Second = .63f, Sweep = .20f, Lift = .30f;
    const float Low = -107f, High = 172f, Loaded = 182f, Exit = -73f, Charged = -232f;
    public const float FirstHit = First + .075f, SecondHit = Second + .13f;
    public const float EndTime = Second + Sweep + Lift;

    static float Ease(float t) => Mathf.SmoothStep(0f, 1f, t);
    static float Step(float t, float a, float b) => Ease((t - a) / (b - a));
    public static float Travel(float t) =>
        .75f * Step(t, First - .05f, First + .17f) + .95f * Step(t, Second - .04f, Second + .19f);

    static readonly Quaternion Plane = Quaternion.Euler(0, 0, 6) * Quaternion.Euler(-61, 0, 0);
    static readonly Quaternion LowPlane = Quaternion.Euler(0, 0, 6) * Quaternion.Euler(-82, 0, 0);
    // 낮은 구간은 화면 안쪽으로 감아서 해머가 바닥 밑에서 멈추지 않게 한다.
    static Quaternion SwingPlane(bool reverse, float u) =>
        Quaternion.Slerp(LowPlane, Plane, reverse ? Step(u, .21f, .46f) : 1f - Step(u, .61f, .83f));
    static readonly Color Pink = new Color(3.85f, .55f, 2.45f);
    static readonly Color Cyan = new Color(.75f, 3.20f, 3.80f);
    readonly PlayerController player;
    readonly Transform body, root, pivot;
    readonly MeshRenderer mesh;
    readonly SpriteRenderer[] idle;
    readonly SpriteRenderer back, front, flare;
    readonly MeshRenderer[] ghosts = new MeshRenderer[4];
    readonly MaterialPropertyBlock block = new MaterialPropertyBlock();
    Renderer original, originalFlare;
    Pose entry;
    public bool Active => root != null && root.gameObject.activeSelf;

    struct Pose
    {
        public Vector3 grip, body;
        public Quaternion rotation;
        public float scale;
        public Vector3 Head => grip + rotation * (Vector3.up * (.98f * scale));
    }

    public HammerFollowMotion(Transform rig, PlayerController owner)
    {
        player = owner;
        body = owner.model.transform;
        idle = body.Find("WeaponModel/HammerModel").GetComponentsInChildren<SpriteRenderer>(true);
        root = rig;
        pivot = rig.Find("HammerPivot");
        mesh = pivot.GetComponentInChildren<MeshRenderer>(true);
        pivot.gameObject.SetActive(true);
        for (int i = 0; i < ghosts.Length; i++)
            ghosts[i] = rig.Find("HammerGhost" + (i + 1)).GetComponent<MeshRenderer>();
        back = rig.Find("ArcBack").GetComponent<SpriteRenderer>();
        front = rig.Find("ArcFront").GetComponent<SpriteRenderer>();
        flare = rig.Find("TipFlare").GetComponent<SpriteRenderer>();
    }

    public void Begin(CounterShield shield)
    {
        // 늦은 X도 회수 중인 실제 각도, 손잡이 위치, 크기에서 출발한다.
        Transform rig = shield.HammerRig;
        Transform from = rig.Find("HammerPivot");
        entry = new Pose { grip = from.localPosition, rotation = from.localRotation, scale = from.localScale.x };
        original = from.GetComponentInChildren<MeshRenderer>(true);
        originalFlare = rig.Find("TipFlare").GetComponent<SpriteRenderer>();
        original.forceRenderingOff = originalFlare.forceRenderingOff = true;
        foreach (var sprite in idle) sprite.forceRenderingOff = true;
        root.gameObject.SetActive(true);
    }

    void RestoreCounter()
    {
        if (original != null) original.forceRenderingOff = false;
        if (originalFlare != null) originalFlare.forceRenderingOff = false;
        original = originalFlare = null;
    }

    public void End()
    {
        if (!Active) return;
        root.gameObject.SetActive(false);
        RestoreCounter();
        foreach (var sprite in idle) if (sprite != null) sprite.forceRenderingOff = false;
        if (body == null) return;
        body.localPosition = Vector3.zero;
        body.localRotation = Quaternion.identity;
    }

    static Pose Orbit(float angle, float reach, float size, float twist, Vector3 weight, Quaternion plane)
    {
        Quaternion turn = plane * Quaternion.AngleAxis(angle - 90f, Vector3.forward);
        return new Pose { grip = turn * (Vector3.up * reach), rotation = turn * Quaternion.AngleAxis(twist, Vector3.up),
            scale = size, body = weight };
    }

    // 역방향은 끝에서 힘을 흡수한다. 정방향은 마지막 각속도를 남겨 올려 감는 동작에 넘긴다.
    static float Angle(bool reverse, float u)
    {
        if (reverse) return Mathf.Lerp(Low, High, Ease(u));
        float tangent = (Exit - Charged) * Sweep / Lift;
        return Mathf.Lerp(Loaded, Exit, Ease(u)) + tangent * u * u * (1f - u);
    }

    static Pose Swing(bool reverse, float u)
    {
        float arc = Mathf.Sin(Ease(u) * Mathf.PI);
        float lean = reverse ? -1f : 1f;
        Vector3 weight = Vector3.Lerp(new Vector3(-.14f, -.085f, 10f), new Vector3(.13f, -.03f, -8f), Ease(u));
        weight.y += .11f * arc;
        return Orbit(Angle(reverse, u), .46f + .40f * arc, 2.24f + .76f * arc,
            lean * 26f * arc, weight, SwingPlane(reverse, u));
    }

    Pose Sample(float t)
    {
        if (t < First)
        {
            float w = Ease(t / First);
            Pose ready = Swing(true, 0f);
            ready.grip = Vector3.Lerp(entry.grip, ready.grip, w);
            ready.rotation = Quaternion.Slerp(entry.rotation, ready.rotation, w);
            ready.scale = Mathf.Lerp(entry.scale, ready.scale, w);
            ready.body *= w;
            return ready;
        }
        if (t < First + Sweep) return Swing(true, (t - First) / Sweep);
        if (t < Second)
        {
            // 어깨를 넘겨 뒤로 당기는 동안 중심을 낮추고, 손잡이를 몸에 붙였다가 다시 뻗는다.
            float w = Step(t, First + Sweep, Second);
            float pull = Mathf.Sin(Mathf.PI * w);
            Vector3 weight = Vector3.Lerp(Swing(true, 1f).body, Swing(false, 0f).body, w);
            weight.y -= .075f * pull;
            return Orbit(Mathf.Lerp(High, Loaded, w), .46f - .21f * pull, 2.24f - .26f * pull,
                -15f * pull, weight, Plane);
        }
        if (t < Second + Sweep) return Swing(false, (t - Second) / Sweep);

        // -73°에서 같은 방향으로 159°를 더 돌린다. 뒤쪽을 통과할 때 축을 세워
        // 지면 평탄화의 128° 준비 자세와 손잡이, 크기, 본체 기울기를 일치시킨다.
        float u = Mathf.Clamp01((t - Second - Sweep) / Lift);
        float e = Ease(u);
        float angle = Mathf.Lerp(Exit, Charged, u + u * u * (1f - u));
        Quaternion plane = Quaternion.Slerp(LowPlane, Quaternion.identity, Step(u, .52f, 1f));
        Vector3 coil = Vector3.Lerp(Swing(false, 1).body, new Vector3(-.27f, -.11f, 19f), e);
        coil.y += .13f * Mathf.Sin(Mathf.PI * e);
        return Orbit(angle, Mathf.Lerp(.46f, .135f, e), Mathf.Lerp(2.24f, 1.80f, e), 0, coil, plane);
    }

    public void Draw(float t)
    {
        if (original != null && !original.gameObject.activeInHierarchy) RestoreCounter();
        Pose pose = Sample(t);
        body.localPosition = new Vector3(pose.body.x, pose.body.y, 0);
        body.localRotation = Quaternion.Euler(0, 0, pose.body.z);
        root.position = body.position;
        root.localScale = new Vector3(player.Facing, 1f, 1f);
        bool reverse = t < Second;
        float age = t - (reverse ? First : Second);
        float u = Mathf.Clamp01(age / Sweep);
        float glow = Mathf.Sin(u * Mathf.PI);
        int order = pose.Head.z > .05f ? -1 : 3;
        Paint(mesh, pivot, pose, order, Pink, 1f, 1.9f + glow, .056f);

        for (int i = 0; i < ghosts.Length; i++)
        {
            float past = Mathf.Max(0f, u - (i + 1) * .056f);
            var ghost = ghosts[i];
            bool visible = glow > .03f && Mathf.Abs(Angle(reverse, past) - Angle(reverse, u)) > 4f;
            if (ghost.gameObject.activeSelf != visible) ghost.gameObject.SetActive(visible);
            if (!visible) continue;
            Pose trail = Swing(reverse, past);
            Paint(ghost, ghost.transform, trail, trail.Head.z > .05f ? -1 : 2, i % 2 == 0 ? Cyan : Pink,
                .56f * glow / (i + 1), 2f, 0f);
        }
        flare.enabled = glow > .03f;
        flare.sortingOrder = order + 2;
        flare.transform.localPosition = new Vector3(pose.Head.x, pose.Head.y, 0);
        flare.transform.localScale = Vector3.one * (.34f + glow * .26f);
        flare.color = new Color(1, 1, 1, .9f * glow);
        DrawArc(back, reverse, age, u, -1f);
        DrawArc(front, reverse, age, u, 1f);
    }

    void Paint(MeshRenderer renderer, Transform target, Pose pose, int order, Color emission,
        float alpha, float intensity, float fill)
    {
        target.SetLocalPositionAndRotation(pose.grip, pose.rotation);
        target.localScale = Vector3.one * pose.scale;
        renderer.sortingOrder = order;
        renderer.GetPropertyBlock(block);
        block.SetColor("_EmissionColor", emission);
        block.SetFloat("_Alpha", alpha);
        block.SetFloat("_Intensity", intensity);
        block.SetFloat("_Body", fill);
        renderer.SetPropertyBlock(block);
    }

    void DrawArc(SpriteRenderer arc, bool reverse, float age, float u, float half)
    {
        arc.enabled = age >= 0f && age < .38f;
        if (!arc.enabled) return;
        // 파동 셰이더가 시계 방향으로 퍼지므로 역타는 평면과 앞뒤 마스크를 함께 뒤집는다.
        float sign = reverse ? -1f : 1f;
        float start = sign * Angle(reverse, 0f);
        float head = sign * Angle(reverse, u);
        float fade = Step(age, Sweep, Sweep + .17f);
        Quaternion plane = SwingPlane(reverse, u);
        arc.transform.localRotation = reverse ? plane * Quaternion.Euler(180, 0, 0) : plane;
        arc.GetPropertyBlock(block);
        block.SetFloat("_HalfMask", half * sign);
        block.SetFloat("_SweepStart", start);
        block.SetFloat("_SweepSpan", start - sign * Angle(reverse, 1f));
        block.SetFloat("_Head", head);
        block.SetFloat("_Tail", Mathf.Lerp(start, head, .26f * Step(u, .52f, 1f) + fade * .7f));
        block.SetFloat("_Alpha", (1f - fade) * Step(u, 0f, .15f));
        block.SetFloat("_WaveAge", age - .035f);
        block.SetFloat("_TipFlare", Mathf.Sin(u * Mathf.PI));
        arc.SetPropertyBlock(block);
    }
}
