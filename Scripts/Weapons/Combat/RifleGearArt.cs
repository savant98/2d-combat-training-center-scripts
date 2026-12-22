using UnityEngine;
using static UnityEngine.Mathf;

// 라이플 시안 좌표(+Y 아래)를 플레이어 중심 좌표로 변환한다.
// 이동과 총구의 실제 Transform은 그대로 두고 렌더러만 잠시 교체한다.
internal sealed class RifleGearArt
{
    private readonly Transform root;
    private readonly SpriteRenderer gear, hub, core, star, gun;
    private readonly SwordGearChargeRig rig;
    private readonly SwordGearChargeCanvas back, front;
    private readonly SpriteRenderer[] layers = new SpriteRenderer[40];
    private readonly Sprite[] parts = new Sprite[16];
    private int used, last;
    private Vector2 origin, right, down;
    private float turn;
    private bool behind, hasEffects;
    internal bool Visible => rig.Visible && gun.gameObject.activeInHierarchy;
    internal Transform Gun => gun.transform;
    internal const int Brass = 0xffbf54, Copper = 0xff6926, Hot = 0xfff3bf;
    private SwordGearChargeCanvas Canvas
    {
        get { hasEffects = true; return behind ? back : front; }
    }

    internal RifleGearArt(Transform parent, Transform model, Texture2D sheet, Shader shader)
    {
        root = new GameObject("RifleGear").transform;
        root.SetParent(parent, false);
        gear = model.Find("Circle").GetComponent<SpriteRenderer>();
        hub = model.Find("Hub").GetComponent<SpriteRenderer>();
        core = model.Find("WeaponModel/Core").GetComponent<SpriteRenderer>();
        gun = model.Find("WeaponModel/StarModel").GetComponent<SpriteRenderer>();
        star = gun.transform.Find("StarCore").GetComponent<SpriteRenderer>();
        rig = new SwordGearChargeRig(gear, hub, core, gun, null, star);
        back = Effects("RifleFeed", "Player", -2);
        front = Effects("RifleHeat", "Particle", 4);

        // BakeUnity.cjs의 배치와 일치한다. 총열 덧그림, 탄두 두 종류, 빈 탄창과 1~7발, 연기 다섯 조각.
        parts[0] = Part(0, 0, 768, 288, 384, 144, 768f / 3.12f);
        for (int i = 0; i < 2; i++) parts[1 + i] = Part(i * 384, 304, 384, 128, 192, 64, 320);
        for (int i = 0; i < 8; i++) parts[3 + i] = Part(i * 128, 448, 128, 256, 78, 46, 212);
        for (int i = 0; i < 5; i++) parts[11 + i] = Part(i * 128, 720, 128, 128, 64, 64, 128);

        Sprite Part(int x, int y, int w, int h, int px, int py, float ppu) =>
            Sprite.Create(sheet, new Rect(x, sheet.height - y - h, w, h), new Vector2((float)px / w, 1f - (float)py / h),
                ppu, 0, SpriteMeshType.FullRect);

        SwordGearChargeCanvas Effects(string name, string layer, int order)
        {
            var canvas = new SwordGearChargeCanvas(root, shader);
            var node = root.GetChild(root.childCount - 1);
            node.name = name;
            var renderer = node.GetComponent<MeshRenderer>();
            renderer.sortingLayerName = layer;
            renderer.sortingOrder = order;
            return canvas;
        }
    }

    internal void Begin(bool pose, int facing)
    {
        if (pose) rig.Mask(); else rig.Restore();
        root.localScale = new Vector3(facing, 1, 1);
        used = 0;
        Space(0, 0, 0);
    }

    internal void Space(float x, float y, float angle, bool rear = false)
    {
        behind = rear;
        turn = angle;
        origin = new Vector2(x, -y);
        right = new Vector2(Cos(angle), -Sin(angle));
        down = new Vector2(right.y, -right.x);
    }

    private Vector2 P(float x, float y) => origin + right * x + down * y;

    internal void End()
    {
        for (int i = used; i < last; i++) layers[i].enabled = false;
        last = used;
        if (!hasEffects) { back.Hide(); front.Hide(); return; }
        hasEffects = false;
        back.Present(1, Vector2.up * SwordGearChargeCanvas.CenterY, 1f);
        front.Present(1, Vector2.up * SwordGearChargeCanvas.CenterY, 1f);
    }

    internal void Hide()
    {
        rig.Restore();
        for (int i = 0; i < last; i++) layers[i].enabled = false;
        last = used = 0;
        front.Hide();
        back.Hide();
    }

    internal void Dispose()
    {
        rig.Restore();
        front.Dispose();
        back.Dispose();
        foreach (var part in parts) Object.Destroy(part);
        if (root != null) Object.Destroy(root.gameObject);
    }

    private void SpriteAt(Sprite sprite, int order, float x, float y, float a, float sx, float sy, float alpha = 1f,
        SpriteRenderer source = null)
    {
        if (alpha <= .002f) return;
        var r = layers[used];
        if (r == null)
        {
            var tr = new GameObject("RiflePart" + used).transform;
            tr.SetParent(root, false);
            r = layers[used] = tr.gameObject.AddComponent<SpriteRenderer>();
            r.sortingLayerName = "Player";
        }
        used++;
        r.sprite = sprite;
        var original = source != null ? source : gun;
        r.sharedMaterial = original.sharedMaterial;
        r.renderingLayerMask = original.renderingLayerMask;   // 어두운 맵에서 몸 조각은 몸처럼, 총 조각은 총처럼 보인다(AboveDarkness)
        r.sortingOrder = order;
        r.color = new Color(1f, 1f, 1f, Clamp01(alpha));
        r.transform.SetLocalPositionAndRotation(P(x, y), Quaternion.Euler(0, 0, -(turn + a) * Rad2Deg));
        r.transform.localScale = new Vector3(sx, sy, 1f);
        r.enabled = true;
    }

    internal void Body(float x, float y, float spin, float press, float heat)
    {
        Space(0, 0, 0, true);
        Glow(x, .75f, 1.42f, .108f, 0x22e4ff, .38f);
        Glow(x, .72f, 1.88f, .31f, Copper, .64f * heat);
        float sx = 1 + .12f * press, sy = 1 - .115f * press;
        SpriteAt(gear.sprite, 0, x, y, spin, 1.5f * sx, 1.5f * sy, 1, gear);
        SpriteAt(hub.sprite, 1, x, y, 0, 1.5f * sx, 1.5f * sy, 1, hub);
    }

    internal void Weapon(float heat, float flare, float spin, float scale)
    {
        SpriteAt(gun.sprite, 3, 0, 0, 0, 1.3f, 1.3f, 1, gun);
        SpriteAt(parts[0], 4, 0, 0, 0, 1, 1, .89f * heat);
        SpriteAt(star.sprite, 5, 0, 0, spin, 1.3f * scale, 1.3f * scale, 1, star);
        SpriteAt(core.sprite, 6, 0, 0, 0, 1, 1, 1, core);
        Glow(1.03f, 0, .74f, .29f, 0xff5e19, .49f * heat);
        Glow(1.32f, 0, .29f, .24f, 0xffaf35, (.35f + .57f * flare) * heat);
        Glow(0, 0, .52f, .51f, 0x6beaff, .23f);
    }

    internal void Magazine(int count, float x, float y, float a, float sx, float sy, float alpha = 1)
        => SpriteAt(parts[3 + Clamp(count, 0, 7)], 2, x, y, a, sx, sy, alpha);

    internal void Round(float x, float y, float a, float length, float alpha, float temp)
    {
        SpriteAt(parts[temp > .54f ? 2 : 1], behind ? -1 : 8, x, y, a, length, length, alpha);
        Glow(x + .39f * length * Cos(a), y + .39f * length * Sin(a), .5f * length, .23f * length, Copper, temp * alpha * .8f, a);
    }

    internal void Smoke(int index, float x, float y, float a, float size, float alpha)
        => SpriteAt(parts[11 + index % 5], 9, x, y, a, 2 * size, 2 * size, alpha);

    internal void Glow(float x, float y, float width, float height, int color, float alpha, float a = 0)
        => Canvas.Glow(P(x, y), width, height, color, alpha / 1.2f, -turn - a);

    internal void Line(float x, float y, float u, float v, float width, int color, float alpha, bool add = true)
        => Canvas.Line(P(x, y), P(u, v), width, color, alpha, add);

    internal void Arc(float x, float y, float r, float width, int color, float alpha, float start = 0, float span = 2 * PI,
        float sx = 1, float sy = 1)
    {
        if (span < .001f || alpha < .004f) return;
        int n = Clamp(CeilToInt(span * Sqrt(r) * 11), 5, 160);
        Vector2 At(float a) => P(x + sx * r * Cos(a), y + sy * r * Sin(a));
        Vector2 prev = At(start);
        for (int i = 1; i <= n; i++)
        {
            Vector2 next = At(start + span * i / n);
            Canvas.Line(prev, next, width, color, alpha, false);
            prev = next;
        }
    }

    internal void Slide(float travel, float alpha)
    {
        float x = -.39f * travel;
        void Segment(float ax, float ay, float bx, float by, float width, int color) =>
            Line(x + ax, ay, x + bx, by, width, color, alpha, false);
        Segment(.4f, -.15f, .785f, -.15f, .15f, 0xe48a39);
        Segment(.4f, -.15f, .785f, -.15f, .115f, 0x080f1b);
        Segment(.419f, -.157f, .692f, -.157f, .076f, 0x9c4d1d);
        Segment(.421f, -.184f, .656f, -.184f, .019f, 0xffcc7a);
    }
}
