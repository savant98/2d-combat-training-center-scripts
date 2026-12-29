using System;
using UnityEngine;
using UnityEngine.Rendering;

// 실내 한 곳에 시험 설비를 하나만 둔다. 같은 층의 벽체와 가동부를 먼저 합치고
// 시야 밖으로 이어지는 부분에는 높이와 방향에 맞는 정비 구역을 그린다.
[DefaultExecutionOrder(210)]
[DisallowMultipleComponent]
public sealed class OpticalScenery : MonoBehaviour
{
    const string Root = "Training/OpticalScenery/";
    static readonly CombatScenery.Mark Face = new() { w = 1344, h = 768, sx = 28, sy = 16 };

#pragma warning disable CS0649
    [Serializable] internal sealed class Layout
    {
        public string name, kit;
        public bool tall;
        public float anchorX, anchorY;
        public bool Wall => !string.IsNullOrEmpty(kit);
    }

    [Serializable] sealed class Book
    {
        public int fps;
        public CombatScenery.Slice[] rig;
        public Layout[] layouts;
    }
#pragma warning restore CS0649

    static Book book;
    Layout layout;
    Rect interior, remoteView;
    Camera view;
    Mesh surface;
    Material paint;
    CommandBuffer commands;
    SceneryLayer front, glow;
    OpticalMotion motion;
    float lastDrawTime = -1f;
    float clock;
    bool remote;

    public string TemplateName => layout?.name;
    public bool Ready => front?.Target != null && front.Target.IsCreated() && glow.Target.IsCreated();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetBook() => book = null;

    static Layout Lookup(string key, GameObject kit)
    {
        if (book == null)
        {
            var data = Resources.Load<TextAsset>(Root + "Scenery");
            if (data == null) return null;
            book = JsonUtility.FromJson<Book>(data.text);
        }
        string kitName = kit == null ? "" : kit.name;
        foreach (var item in book.layouts)
            if (item.name == key && item.kit == kitName) return item;
        return null;
    }

    internal static Layout Find(DungeonRoomTemplateSO template, GameObject kit)
    {
        if (template == null || template.wallKit != DungeonWallKit.None || template.roomBackdrop != kit) return null;
        string key = template.name;
        return key.StartsWith("Lab", StringComparison.Ordinal) ? Lookup(key, kit) : null;
    }

    internal static Layout Monitor(GameObject kit) => Lookup("CCTV", kit);

    internal static void Prewarm(Layout item)
    {
        Resources.LoadAsync<Texture2D>(Root + item.name);
        Resources.LoadAsync<TextAsset>(Root + item.name + "Motion");
    }

    internal static OpticalScenery Create(Transform parent)
    {
        var root = new GameObject("OpticalScenery");
        root.SetActive(false);
        root.transform.SetParent(parent, false);
        return root.AddComponent<OpticalScenery>();
    }

    bool Initialize()
    {
        var shader = Resources.Load<Shader>(Root + "OpticalScenery");
        var parts = Resources.Load<Texture2D>(Root + "Parts");
        var far = Resources.Load<Texture2D>(Root + "Far");
        if (shader == null || !shader.isSupported || parts == null || far == null) return false;
        paint = new Material(shader) { name = "OpticalScenery", hideFlags = HideFlags.DontSave };
        paint.SetTexture("_Parts", parts);
        paint.SetTexture("_Far", far);
        commands = new CommandBuffer { name = "OpticalScenery" };
        front = new SceneryLayer();
        glow = new SceneryLayer();
        surface = new Mesh { name = "OpticalView", hideFlags = HideFlags.DontSave };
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
        return true;
    }

    internal bool Show(Layout next, Rect bounds, Rect? monitor = null)
    {
        if (bounds.width <= 0 || bounds.height <= 0) return false;
        if (layout != next)
        {
            var plate = Resources.Load<Texture2D>(Root + next.name);
            var clip = Resources.Load<TextAsset>(Root + next.name + "Motion");
            if (plate == null || clip == null || (paint == null && !Initialize())) return false;
            motion = new OpticalMotion(clip, book.rig, book.fps);
            layout = next;
            paint.SetTexture("_Plate", plate);
            paint.SetFloat("_Wall", layout.Wall ? 1 : 0);
            paint.SetFloat("_Tall", layout.tall ? 1 : 0);
            clock = 0;
            lastDrawTime = -1f;
        }
        interior = bounds;
        remote = monitor.HasValue;
        remoteView = monitor.GetValueOrDefault();
        paint.SetFloat("_Remote", remote ? 1 : 0);
        gameObject.SetActive(true);
        if (isActiveAndEnabled) Draw();
        return true;
    }

    internal void FitMonitor(Rect area)
    {
        remoteView = area;
        if (isActiveAndEnabled) Draw();
    }

    void LateUpdate()
    {
        if (layout == null) return;
        clock = (clock + Time.deltaTime) % 12f;
        Draw();
    }

    void Draw()
    {
        Vector2 center, half;
        if (remote)
        {
            center = remoteView.center;
            half = remoteView.size * .5f;
        }
        else
        {
            if (view == null || !view.isActiveAndEnabled) view = Camera.main;
            if (view == null || !view.orthographic) return;
            var content = transform.parent;
            center = content.InverseTransformPoint(view.transform.position);
            Vector3 right = content.InverseTransformVector(view.transform.right * (view.orthographicSize * view.aspect));
            Vector3 up = content.InverseTransformVector(view.transform.up * view.orthographicSize);
            half = new Vector2(Mathf.Abs(right.x) + Mathf.Abs(up.x), Mathf.Abs(right.y) + Mathf.Abs(up.y));
        }
        Vector2 size = (half + Vector2.one) * 2;
        transform.localPosition = center;
        transform.localScale = new Vector3(size.x, size.y, 1);
        paint.SetVector("_View", new Vector4(size.x, size.y, half.x, half.y));
        var delta = new Vector2(center.x - interior.xMin - layout.anchorX, interior.yMax - center.y - layout.anchorY);
        if (layout.Wall)
        {
            paint.SetVector("_Origins", new Vector4(0, 0, delta.x, delta.y));
        }
        else
        {
            var far = WaveRoomBackdrop.Residual(.92f, delta, half);
            var mid = WaveRoomBackdrop.Residual(.68f, delta, half);
            var near = WaveRoomBackdrop.Residual(.40f, delta, half);
            paint.SetVector("_FarOrigin", new Vector4(far.x, far.y, 0, 0));
            paint.SetVector("_Origins", new Vector4(mid.x, mid.y, near.x, near.y));
        }

        // 카메라 시차는 일시정지 중에도 갱신한다. 설비와 발광은 같은 연속 시각을 사용한다.
        if (clock == lastDrawTime && Ready) return;
        motion.Sample(clock);
        commands.Clear();
        front.Begin(28, 16, 48, true, paint);
        front.Plate(Face);
        motion.Draw(front, false);
        front.Submit(commands, paint, "_Near", "_NearFilter", layout.Wall ? 0 : 6.4f * .2f);
        glow.Begin(28, 16, 20, true, paint);
        motion.Draw(glow, true);
        glow.Submit(commands, paint, "_Glow", "_GlowFilter", 4f);
        Graphics.ExecuteCommandBuffer(commands);
        lastDrawTime = clock;
    }

    internal void Hide()
    {
        gameObject.SetActive(false);
        layout = null;
        motion = null;
        if (paint != null) paint.SetTexture("_Plate", null);
    }

    void OnDisable()
    {
        commands?.Clear();
        if (paint != null)
        {
            paint.SetTexture("_Near", null);
            paint.SetTexture("_Glow", null);
        }
        front?.ReleaseTarget();
        glow?.ReleaseTarget();
    }

    void OnDestroy()
    {
        commands?.Release();
        front?.Dispose();
        glow?.Dispose();
        CombatScenery.Discard(surface);
        CombatScenery.Discard(paint);
    }
}
