using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// 옆모습 갱도 통과 화면 속 인물(2026-12-12 폐광 3차 누락 보완 B1 — 사용자 결정 'B 옆모습 갱도 통과', 걷기·광차 두 방식).
/// 걸어서 지날 때는 Player를, 광차로 지날 때는 탑승한 광차와 Player를 — 보이는 Renderer를 실제 외형(Animation·장비·거울) 그대로 UI에 따라 그린다.
/// </summary>
/// <remarks>
/// - 자리: 실제 기준점(걸어서 = 몸통 바닥 가운데, 광차 = 광차 원점 — 바퀴 바닥 가운데)에서 각 Renderer까지의 월드 거리(칸)를 갱도 화면 배율로 옮겨
///   인물 자리(DungeonMineSideTunnelGraphic.SubjectPoint)에 놓는다. Sprite는 회전·크기·거울(부모 음수 배율·flipX)을 월드 행렬에서 옮기고,
///   3D 무기 Mesh(칼 — Player/WeaponMeshGlow)는 정점마다 월드 자리로 옮겨 정사영한다. 그리는 순서는 SortingGroup → Sorting Layer → Order → 깊이(z, 먼 것 먼저)다.
/// - 재질: 일반 Sprite 재질(Sprites/Default·URP 2D Sprite)은 갱도 등 명암을 받고(멀면 어둡게·등 아래는 따뜻하게), 발광 재질(GlowMultiply — Player 톱니·코어·무기 등)은
///   스스로 빛나므로 명암 없이 텍스처 × 색 × 세기(1에서 자름)로 그린다. 칼 Mesh는 몸통·발광 면 색만 옮긴다(외곽선은 셰이더 전용이라 못 그린다).
///   그 밖의 특수 셰이더(가산 효과·특성 게이지 등)는 UI 기본 재질로 옮기면 사각형이 보이므로 그리지 않는다.
/// - 걸어서: 화면 속 Player가 걷도록 MoveAbility.RequestPassageRunPose로 이동 Animation만 켠다(상태·속도·판정은 그대로). 진행 방향과 반대를 보고 있으면
///   (위·아래 출입구) 화면 속 모습만 거울로 돌린다.
/// - 광차: 실제 광차는 출입구에 서 있으므로 바퀴만 갱도 흐름에 맞춰 돌린다. 불꽃·전조등·속도선은 장면 층이 그린다.
/// - 덮인 구역이 없으면(연출 밖) 아무것도 그리지 않는다. 공통 부모(RectMask2D)가 덮인 구역 밖을 자른다.
/// </remarks>
[DisallowMultipleComponent]
[DefaultExecutionOrder(1000)]   // Animation·자세를 고치는 다른 LateUpdate 뒤에 따라 그린다.
[RequireComponent(typeof(RectTransform))]
public sealed class DungeonPassageSubjectView : MonoBehaviour
{
    private const string WeaponMeshShader = "Player/WeaponMeshGlow";

    [SerializeField, Tooltip("장면 층(배율·인물 자리·진행 방향·흐름·광차 모드를 읽는다).")] private DungeonMineSideTunnelGraphic tunnel;
    [SerializeField, Range(8, 128), Tooltip("따라 그리는 Renderer 최대 수(넘으면 그리는 순서 뒤쪽을 뺀다).")] private int maxParts = 64;
    [SerializeField, Range(0f, 1f), Tooltip("일반 재질: 갱도 등에서 먼 곳의 밝기(곱).")] private float darkShade = .58f;
    [SerializeField, Range(0f, 1.5f), Tooltip("일반 재질: 갱도 등 바로 아래 밝기(곱).")] private float litShade = 1f;
    [SerializeField, Tooltip("일반 재질: 갱도 등 아래 따뜻한 색(곱).")] private Color lampTint = new Color(1f, .9f, .76f, 1f);
    [SerializeField, Range(0f, 1f), Tooltip("칼 Mesh 몸통 밝기(발광 색 대비 — 셰이더의 몸통·옆면 빛을 대신한다).")] private float weaponBody = .32f;
    [SerializeField, Tooltip("광차 모드에서 바퀴를 갱도 흐름에 맞춰 돌린다.")] private bool spinWheels = true;

    private enum Look { Plain, Glow, WeaponMesh }

    private struct Entry
    {
        public Renderer renderer;
        public SpriteRenderer sprite;
        public Mesh mesh;
        public Look look;
        public int groupLayer, groupOrder, group, layer, order, index;
        public float depth, radius;
    }

    private readonly List<DungeonPassageSpriteImage> spriteSlots = new List<DungeonPassageSpriteImage>();
    private readonly List<DungeonPassageMeshImage> meshSlots = new List<DungeonPassageMeshImage>();
    private readonly List<Entry> entries = new List<Entry>();
    private readonly List<Renderer> buffer = new List<Renderer>();
    private readonly HashSet<Renderer> seen = new HashSet<Renderer>();
    private readonly List<(Transform wheel, float radius)> wheels = new List<(Transform, float)>();
    private readonly List<Vector3> meshVertices = new List<Vector3>();
    private readonly List<Color32> meshColors = new List<Color32>();
    private readonly List<Vector2> points = new List<Vector2>();
    private readonly List<Color32> pointColors = new List<Color32>();
    private static readonly System.Comparison<Entry> Order = Compare;

    public DungeonMineSideTunnelGraphic Tunnel => tunnel;
    /// <summary>지금 따라 그리는 Renderer 수.</summary>
    public int Drawn { get; private set; }

    private void LateUpdate()
    {
        int sprites = 0, meshes = 0;
        if (tunnel != null && tunnel.isActiveAndEnabled && tunnel.Head > 0f && tunnel.Tail < 1f)
        {
            var player = GameManager.Instance != null ? GameManager.Instance.Player : null;
            if (player != null && player.isActiveAndEnabled)
            {
                MineCart cart = tunnel.CartMode ? RiddenCart(player) : null;
                if (!tunnel.CartMode) MoveAbility.RequestPassageRunPose();
                Vector2 origin = cart != null ? (Vector2)cart.transform.position : FacilityAccess.Feet(player);
                // 걸어서 위·아래 출입구를 지나면 진행 방향(가로 부호)과 반대를 볼 수 있다 — 화면 속 모습만 거울로 돌린다.
                bool mirror = cart == null && player.facingModel != null
                              && Mathf.Sign(player.facingModel.transform.lossyScale.x) != tunnel.Direction;
                Collect(player, cart);
                Place(origin, mirror, ref sprites, ref meshes);
            }
        }
        for (int i = sprites; i < spriteSlots.Count; i++)
            if (spriteSlots[i] != null && spriteSlots[i].enabled) spriteSlots[i].enabled = false;
        for (int i = meshes; i < meshSlots.Count; i++)
            if (meshSlots[i] != null && meshSlots[i].enabled) meshSlots[i].enabled = false;
        Drawn = sprites + meshes;
    }

    private void OnDisable()
    {
        foreach (var image in spriteSlots) if (image != null) image.enabled = false;
        foreach (var image in meshSlots) if (image != null) image.enabled = false;
        Drawn = 0;
    }

    // 탑승자가 있는 광차 중 Player와 가장 가까운 것.
    private static MineCart RiddenCart(PlayerController player)
    {
        MineCart best = null;
        float bestDistance = float.MaxValue;
        Vector2 feet = FacilityAccess.Feet(player);
        foreach (var cart in MineCart.Active)
        {
            if (cart == null || !cart.isActiveAndEnabled || !cart.HasRider) continue;
            float distance = ((Vector2)cart.transform.position - feet).sqrMagnitude;
            if (distance < bestDistance) { bestDistance = distance; best = cart; }
        }
        return best;
    }

    private void Collect(PlayerController player, MineCart cart)
    {
        entries.Clear();
        seen.Clear();
        wheels.Clear();
        if (cart != null)
        {
            var view = cart.GetComponentInChildren<MineCartTransitCar>();
            if (view != null && spinWheels)
                for (int i = 0; i < view.WheelCount; i++)
                    if (view.WheelAt(i) != null) wheels.Add((view.WheelAt(i), view.WheelRadiusAt(i)));
            Add(cart.transform);
        }
        Add(player.transform);
        entries.Sort(Order);
    }

    private void Add(Transform root)
    {
        root.GetComponentsInChildren(false, buffer);
        foreach (var r in buffer)
        {
            if (r == null || !r.enabled || r.forceRenderingOff || !seen.Add(r)) continue;
            var entry = new Entry { renderer = r };
            var shader = r.sharedMaterial != null ? r.sharedMaterial.shader : null;
            string shaderName = shader != null ? shader.name : "";
            if (r is SpriteRenderer sprite)
            {
                // 보이는 단순 Sprite만(늘이기·타일 그림은 체력 막대 같은 표시기라 뺀다).
                if (sprite.sprite == null || sprite.color.a < .01f || sprite.drawMode != SpriteDrawMode.Simple) continue;
                if (shaderName.Contains("GlowMultiply")) entry.look = Look.Glow;
                else if (shader == null || shaderName == "Sprites/Default" || shaderName.StartsWith("Universal Render Pipeline/2D/Sprite")) entry.look = Look.Plain;
                else continue;   // 가산 효과·특성 게이지 등 특수 셰이더
                entry.sprite = sprite;
            }
            else if (r is MeshRenderer && shaderName == WeaponMeshShader && r.TryGetComponent(out MeshFilter filter)
                     && filter.sharedMesh != null && filter.sharedMesh.isReadable)
            {
                entry.look = Look.WeaponMesh;
                entry.mesh = filter.sharedMesh;
            }
            else continue;
            var group = r.GetComponentInParent<SortingGroup>();
            int layer = SortingLayer.GetLayerValueFromID(r.sortingLayerID);
            entry.layer = layer;
            entry.order = r.sortingOrder;
            entry.groupLayer = group != null ? SortingLayer.GetLayerValueFromID(group.sortingLayerID) : layer;
            entry.groupOrder = group != null ? group.sortingOrder : r.sortingOrder;
            entry.group = group != null ? group.GetInstanceID() : 0;
            entry.depth = r.transform.position.z;
            entry.index = entries.Count;
            foreach (var (wheel, radius) in wheels)
                if (r.transform == wheel) { entry.radius = radius; break; }
            entries.Add(entry);
        }
        buffer.Clear();
    }

    private static int Compare(Entry a, Entry b)
    {
        int c = a.groupLayer.CompareTo(b.groupLayer);
        if (c == 0) c = a.groupOrder.CompareTo(b.groupOrder);
        if (c == 0) c = a.group.CompareTo(b.group);
        if (c == 0) c = a.layer.CompareTo(b.layer);
        if (c == 0) c = a.order.CompareTo(b.order);
        if (c == 0) c = b.depth.CompareTo(a.depth);   // 먼(z가 큰) 것을 먼저 그린다.
        if (c == 0) c = a.index.CompareTo(b.index);
        return c;
    }

    private void Place(Vector2 origin, bool mirror, ref int sprites, ref int meshes)
    {
        spriteSlots.RemoveAll(image => image == null);
        meshSlots.RemoveAll(image => image == null);
        var tunnelRect = tunnel.rectTransform;
        Vector2 anchor = transform.InverseTransformPoint(tunnelRect.TransformPoint(tunnel.SubjectPoint));
        // 1칸의 화면 길이(이 RectTransform 기준 — 장면 층과 배율이 달라도 맞춘다).
        float ownScale = Mathf.Abs(transform.lossyScale.y) > 1e-6f ? transform.lossyScale.y : 1f;
        float px = tunnel.CellPixels * tunnelRect.lossyScale.y / ownScale;
        float light = tunnel.SubjectLight;
        float shade = Mathf.Lerp(darkShade, litShade, light);
        Color tint = Color.Lerp(Color.white, lampTint, light) * shade;
        // 바퀴가 구른 거리(칸): 진행 방향 +1이면 시계 방향.
        float rolled = -tunnel.Travel * tunnel.Direction;
        int count = Mathf.Min(entries.Count, maxParts);
        for (int i = 0; i < count; i++)
        {
            var entry = entries[i];
            if (entry.look == Look.WeaponMesh)
            {
                var image = MeshSlot(meshes++);
                Arrange(image.rectTransform, i);
                PlaceMesh(image, entry, origin, mirror, anchor, px);
                continue;
            }
            var r = entry.sprite;
            Matrix4x4 m = r.transform.localToWorldMatrix;
            Vector2 ax = new Vector2(m.m00, m.m10), ay = new Vector2(m.m01, m.m11);
            Vector2 offset = new Vector2(m.m03, m.m13) - origin;
            if (mirror) { ax.x = -ax.x; ay.x = -ay.x; offset.x = -offset.x; }
            // 2×2 행렬 = 회전(phi) × 크기(sx, sy) — sx가 음수면 거울. 기울임(shear)은 없다고 본다.
            float sy = ay.magnitude;
            float phi = sy > 1e-6f ? Mathf.Atan2(-ay.x, ay.y) : 0f;
            float sx = Vector2.Dot(ax, new Vector2(Mathf.Cos(phi), Mathf.Sin(phi)));
            float degrees = phi * Mathf.Rad2Deg;
            if (entry.radius > 0f) degrees += rolled / entry.radius * Mathf.Rad2Deg;

            var slot = SpriteSlot(sprites++);
            var rt = slot.rectTransform;
            Arrange(rt, i);
            rt.localPosition = new Vector3(anchor.x + offset.x * px, anchor.y + offset.y * px, 0f);
            rt.localRotation = Quaternion.Euler(0f, 0f, degrees);
            rt.localScale = new Vector3(sx * (r.flipX ? -1f : 1f), sy * (r.flipY ? -1f : 1f), 1f);
            slot.color = entry.look == Look.Glow ? GlowColor(r) : Multiply(r.color, tint);
            slot.Show(r.sprite, px);
            if (!slot.enabled) slot.enabled = true;
        }
    }

    // 칼 Mesh: 정점마다 월드 자리 → 기준점에서 거리(칸) → 화면. 몸통은 발광 색 × weaponBody, 발광 면(정점 색 r ≥ .5)은 발광 색(1에서 자름).
    private void PlaceMesh(DungeonPassageMeshImage image, Entry entry, Vector2 origin, bool mirror, Vector2 anchor, float px)
    {
        var rt = image.rectTransform;
        rt.localPosition = Vector3.zero;
        rt.localRotation = Quaternion.identity;
        rt.localScale = Vector3.one;
        var material = entry.renderer.sharedMaterial;
        Color emission = material.HasProperty("_EmissionColor") ? material.GetColor("_EmissionColor") : Color.white;
        float intensity = material.HasProperty("_Intensity") ? material.GetFloat("_Intensity") : 1f;
        float alpha = material.HasProperty("_Alpha") ? material.GetFloat("_Alpha") : 1f;
        Color glow = Clamp(emission * intensity * alpha), body = Clamp(emission * (intensity * alpha * weaponBody));
        Color32 glow32 = glow, body32 = body;
        entry.mesh.GetVertices(meshVertices);
        entry.mesh.GetColors(meshColors);
        bool tinted = meshColors.Count == meshVertices.Count;
        Matrix4x4 m = entry.renderer.transform.localToWorldMatrix;
        points.Clear();
        pointColors.Clear();
        for (int v = 0; v < meshVertices.Count; v++)
        {
            Vector3 world = m.MultiplyPoint3x4(meshVertices[v]);
            float x = world.x - origin.x, y = world.y - origin.y;
            if (mirror) x = -x;
            points.Add(new Vector2(anchor.x + x * px, anchor.y + y * px));
            pointColors.Add(tinted && meshColors[v].r >= 128 ? glow32 : body32);
        }
        image.color = Color.white;
        image.Show(points, pointColors, entry.mesh.triangles);
        if (!image.enabled) image.enabled = true;
    }

    // GlowMultiply: 텍스처 RGB × 색 × 세기(HDR — UI는 1에서 자른다).
    private static Color GlowColor(SpriteRenderer r)
    {
        var material = r.sharedMaterial;
        Color c = r.color;
        if (material != null && material.HasProperty("_Color")) c *= material.GetColor("_Color");
        float intensity = material != null && material.HasProperty("_Intensity") ? material.GetFloat("_Intensity") : 1f;
        Color lit = Clamp(new Color(c.r * intensity, c.g * intensity, c.b * intensity, 1f));
        lit.a = r.color.a;
        return lit;
    }

    private static Color Multiply(Color c, Color tint) => new Color(c.r * tint.r, c.g * tint.g, c.b * tint.b, c.a);
    private static Color Clamp(Color c) => new Color(Mathf.Clamp01(c.r), Mathf.Clamp01(c.g), Mathf.Clamp01(c.b), Mathf.Clamp01(c.a));

    // 형제 순서 = 그리는 순서(다를 때만 바꾼다).
    private static void Arrange(Transform slot, int index)
    {
        if (slot.GetSiblingIndex() != index) slot.SetSiblingIndex(index);
    }

    private DungeonPassageSpriteImage SpriteSlot(int index)
    {
        while (spriteSlots.Count <= index) spriteSlots.Add(NewSlot<DungeonPassageSpriteImage>("SubjectSprite" + spriteSlots.Count));
        return spriteSlots[index];
    }

    private DungeonPassageMeshImage MeshSlot(int index)
    {
        while (meshSlots.Count <= index) meshSlots.Add(NewSlot<DungeonPassageMeshImage>("SubjectMesh" + meshSlots.Count));
        return meshSlots[index];
    }

    private T NewSlot<T>(string name) where T : UnityEngine.UI.MaskableGraphic
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(T));
        go.layer = gameObject.layer;
        var rt = (RectTransform)go.transform;
        rt.SetParent(transform, false);
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(.5f, .5f);
        rt.sizeDelta = Vector2.zero;
        var image = go.GetComponent<T>();
        image.raycastTarget = false;
        return image;
    }
}
