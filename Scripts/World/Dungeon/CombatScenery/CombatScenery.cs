using System;
using UnityEngine;
using UnityEngine.Rendering;

// BakeCombat.cjs가 보존한 순서대로 고정 조각과 가동부를 먼저 합친다.
// 카메라 후처리를 바꾸지 않고, 배경의 깊이별로만 초점을 맞춘다.
[DefaultExecutionOrder(210)]
[DisallowMultipleComponent]
public sealed class CombatScenery : MonoBehaviour
{
    internal const string Root = "Training/CombatScenery/";
    const float MotionB = 1f;
    internal const float GlowB = .66f;
    const float WallC = 1.2f, DuctC = 1.75f, FarC = 6.4f;

    // 원본 좌표계는 실내 왼쪽 위가 원점이며 한 칸이 한 단위다.
#pragma warning disable CS0649
    [Serializable] internal sealed class Slice
    {
        public string group, key;
        public int u, v, w, h;
        public float px, py, l, t, dw, dh;
    }

    [Serializable] internal sealed class Mark
    {
        public string kind;
        public int u, v, w, h;
        public float x, y, sx, sy, alpha, seed, travel;
    }

    [Serializable] internal sealed class Layout
    {
        public string name, kit, style, tint;
        public float width, height, anchorX, anchorY, gap, phase;
        public Mark[] middle, front;
    }

    [Serializable] sealed class Book
    {
        public Slice[] rig;
        public Layout[] layouts;
    }
#pragma warning restore CS0649

    static Book book;
    Layout layout;
    Rect interior;
    Camera view;
    Transform content;
    Mesh surface;
    Material paint;
    CommandBuffer commands;
    SceneryLayer middle, front;
    CombatMachinery machinery;
    CombatWall wall;
    float clock;
    bool fixedWall;

    public string TemplateName => layout?.name;
    public float MotionTime => clock;
    public bool Ready => front?.Target != null && front.Target.IsCreated();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetBook() => book = null;

    internal static Layout Find(DungeonRoomTemplateSO template)
    {
        if (template == null || template.roomBackdrop != null) return null;
        string key = template.name;
        if (!key.StartsWith("Combat", StringComparison.Ordinal)) return null;
        if (book == null)
        {
            var data = Resources.Load<TextAsset>(Root + "Scenery");
            if (data == null) return null;
            book = JsonUtility.FromJson<Book>(data.text);
        }
        foreach (var item in book.layouts)
            if (item.name == key && item.kit == template.wallKit.ToString()) return item;
        return null;
    }

    internal bool Show(Layout next, Rect bounds)
    {
        var image = Resources.Load<Texture2D>(Root + next.name);
        if (image == null) return false;
        if (paint == null)
        {
            var shader = Resources.Load<Shader>(Root + "CombatScenery");
            var parts = Resources.Load<Texture2D>(Root + "Mechanisms");
            var far = Resources.Load<Texture2D>(Root + "DistantWall");
            if (shader == null || !shader.isSupported || parts == null || far == null) return false;
            content = transform.parent;
            paint = new Material(shader) { name = "CombatScenery", hideFlags = HideFlags.DontSave };
            paint.SetTexture("_Parts", parts);
            paint.SetTexture("_Far", far);
            commands = new CommandBuffer { name = "CombatScenery" };
            machinery = new CombatMachinery(book.rig);
            wall = new CombatWall(machinery);
            surface = new Mesh { name = "CombatView", hideFlags = HideFlags.DontSave };
            surface.vertices = new[] { new Vector3(-.5f,.5f), new Vector3(.5f,.5f), new Vector3(.5f,-.5f), new Vector3(-.5f,-.5f) };
            surface.uv = new[] { Vector2.zero, Vector2.right, Vector2.one, Vector2.up };
            surface.triangles = new[] { 0,1,2,0,2,3 };
            gameObject.AddComponent<MeshFilter>().sharedMesh = surface;
            var panel = gameObject.AddComponent<MeshRenderer>();
            panel.sharedMaterial = paint;
            panel.sortingLayerName = "Default";
            panel.sortingOrder = -12;
            panel.shadowCastingMode = ShadowCastingMode.Off;
            panel.receiveShadows = false;
            panel.lightProbeUsage = LightProbeUsage.Off;
            panel.reflectionProbeUsage = ReflectionProbeUsage.Off;
        }
        if (layout != next) clock = 0;
        layout = next;
        interior = bounds;
        fixedWall = layout.kit != "None";
        if (fixedWall && middle?.Target != null)
        {
            paint.SetTexture("_Mid", null);
            middle.ReleaseTarget();
        }
        paint.SetTexture("_Plate", image);
        paint.SetFloat("_Wall", fixedWall ? 1 : 0);
        wall.Configure(layout);
        gameObject.SetActive(true);
        if (isActiveAndEnabled) Draw();
        return true;
    }

    void LateUpdate()
    {
        if (layout == null) return;
        clock += Time.deltaTime * MotionB;
        Draw();
    }

    void Draw()
    {
        if (view == null || !view.isActiveAndEnabled) view = Camera.main;
        if (view == null || !view.orthographic) return;
        Vector3 center = content.InverseTransformPoint(view.transform.position);
        Vector3 right = content.InverseTransformVector(view.transform.right * (view.orthographicSize * view.aspect));
        Vector3 up = content.InverseTransformVector(view.transform.up * view.orthographicSize);
        Vector2 half = new Vector2(Mathf.Abs(right.x) + Mathf.Abs(up.x), Mathf.Abs(right.y) + Mathf.Abs(up.y));
        Vector2 size = (half + Vector2.one) * 2;
        transform.localPosition = new Vector3(center.x, center.y, 0);
        transform.localScale = new Vector3(size.x, size.y, 1);
        Vector2 eye = new Vector2(center.x - interior.xMin, interior.yMax - center.y);
        paint.SetVector("_View", new Vector4(size.x, size.y, half.x, half.y));
        commands.Clear();
        if (fixedWall)
        {
            // 방이 119칸이어도 보이는 영역과 가장자리 여유만 합성한다.
            front ??= new SceneryLayer();
            front.Begin(size.x, size.y, 48, false, paint);
            wall.Draw(front, eye, interior.size, clock);
            front.Submit(commands, paint, "_Near", "_NearFilter", layout.kit == "Duct" ? DuctC : WallC);
        }
        else
        {
            var delta = eye - new Vector2(layout.anchorX, layout.anchorY);
            Vector2 extent = half + Vector2.one;
            var far = WaveRoomBackdrop.Residual(.92f, delta, extent);
            var mid = WaveRoomBackdrop.Residual(.68f, delta, extent);
            var near = WaveRoomBackdrop.Residual(.4f, delta, extent);
            paint.SetVector("_FarOrigin", new Vector4(far.x, far.y, 0, 0));
            paint.SetVector("_Origins", new Vector4(mid.x, mid.y, near.x, near.y));
            middle ??= new SceneryLayer();
            front ??= new SceneryLayer();
            middle.Begin(32, 16, 20, true, paint);
            machinery.Draw(middle, layout.middle, clock);
            middle.Submit(commands, paint, "_Mid", "_MidFilter", FarC * .62f);
            front.Begin(28, 16, 48, true, paint);
            machinery.Draw(front, layout.front, clock);
            machinery.Inspection(layout, clock);
            front.Submit(commands, paint, "_Near", "_NearFilter", FarC * .2f);
        }
        Graphics.ExecuteCommandBuffer(commands);
    }

    internal void Hide()
    {
        gameObject.SetActive(false);
        layout = null;
        if (paint != null) paint.SetTexture("_Plate", null);
    }

    void OnDisable()
    {
        commands?.Clear();
        if (paint != null)
        {
            paint.SetTexture("_Mid", null);
            paint.SetTexture("_Near", null);
        }
        middle?.ReleaseTarget();
        front?.ReleaseTarget();
    }

    void OnDestroy()
    {
        commands?.Release();
        middle?.Dispose();
        front?.Dispose();
        Discard(surface);
        Discard(paint);
    }

    internal static void Discard(UnityEngine.Object item)
    {
        if (item == null) return;
        if (Application.isPlaying) Destroy(item);
        else DestroyImmediate(item);
    }
}
