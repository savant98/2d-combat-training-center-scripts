using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 갈림길 표지등(2026-12-08 광차 P2). 탑승한 광차(또는 노선을 정해 준 광차) 앞의 첫 갈림 마디에 갈래마다 떠 있는 띠와 화살표를 그린다.
/// - 지금 입력(MineCart.LaneInput)으로 들어갈 갈래 = 밝은 흰 띠·화살표, 나머지 갈래 = 흐린 띠·화살표, 마디 = 붉은 발광점과 고리
///   (Pioneer 결투장 근경 재질 — 검정 기반·흰 발광·붉은 발광점·속 빈 형태).
/// - ↑/↓로 바꿀 수 있는 갈래 끝에는 속 빈 키 모양(위·아래 꺾쇠)을 둔다. 아무것도 누르지 않으면 가장 곧은 갈래로 가므로 그 갈래에는 키가 없다.
/// - 갈래·선택은 레일 망이 실제로 고르는 갈래(MineRailNetwork.NextJunction·Branches·Choose)를 그대로 쓴다 — 표지와 주행이 어긋나지 않는다.
///   폐광 3차 G8: 조합 광차의 앞 축이 마디를 지나며 정한 갈래(차선 계획)가 있으면 입력 대신 그 갈래를 보인다.
/// - 고른 갈래가 바뀌면 밝기가 잠깐 오른다. 마디를 지나면(앞에 갈림길이 없으면) 그 자리에서 사라진다.
/// 외형 전용(광차 이동·판정과 무관): 광차 루트 자식이지만 그릴 때마다 마디 자리·회전 없음으로 맞춘다
/// (광차 루트는 돌거나 뒤집히지 않는다 — 기울기·좌우 거울은 Tilt·Facing 자식이 맡는다).
/// </summary>
[DisallowMultipleComponent]
public sealed class MineRailSignal : MonoBehaviour
{
    [SerializeField] private MineCart cart;
    [SerializeField] private MineCartRide ride;
    [SerializeField, Tooltip("고른 갈래(흰 발광 재질).")] private MeshFilter bright;
    [SerializeField, Tooltip("다른 갈래(흐린 발광 재질).")] private MeshFilter dim;
    [SerializeField, Tooltip("마디 발광점(붉은 발광 재질).")] private MeshFilter lamp;

    [Header("보이는 거리")]
    [SerializeField, Min(1f), Tooltip("이 거리(칸) 안의 갈림길은 속도와 상관없이 보인다.")] private float minLookahead = 7f;
    [SerializeField, Min(.1f), Tooltip("속도 × 이 시간(초) 앞의 갈림길까지 보인다.")] private float leadTime = 1.1f;
    [SerializeField, Min(.01f), Tooltip("나타나고 사라지는 시간(초).")] private float fadeTime = .18f;

    [Header("모양(칸)")]
    [SerializeField, Tooltip("레일 윗면 위로 띄우는 높이.")] private float lift = .34f;
    [SerializeField, Min(0f), Tooltip("마디에서 띠가 시작하는 거리(발광점 자리를 비운다).")] private float bandStart = .32f;
    [SerializeField, Min(.5f)] private float bandLength = 2.4f;
    [SerializeField, Min(.01f)] private float bandWidth = .05f;
    [SerializeField, Min(.05f)] private float arrowSize = .26f;
    [SerializeField, Min(.1f)] private float keySize = .36f;
    [SerializeField, Min(.01f)] private float keyLine = .035f;
    [SerializeField, Min(0f), Tooltip("띠 끝에서 키 모양 가운데까지(갈래 방향).")] private float keyGap = .55f;
    [SerializeField, Min(.02f)] private float lampRadius = .075f;
    [SerializeField, Min(.05f)] private float ringRadius = .17f;

    [Header("바꿈 강조")]
    [SerializeField, Min(.05f), Tooltip("고른 갈래가 바뀌면 밝기가 잠깐 오르는 시간(초).")] private float pulseTime = .22f;
    [SerializeField, Min(1f)] private float pulseGain = 1.8f;

    private const float SampleStep = .2f;
    private const float ArrowAngle = 38f;
    private static readonly int ColorId = Shader.PropertyToID("_Color");
    private static readonly int IntensityId = Shader.PropertyToID("_Intensity");

    private readonly List<MineRailCursor> branches = new List<MineRailCursor>();
    private readonly List<Vector2> points = new List<Vector2>();
    private readonly Shape brightShape = new Shape(), dimShape = new Shape(), lampShape = new Shape();
    private readonly MeshRenderer[] renderers = new MeshRenderer[3];
    private readonly Color[] baseColors = new Color[3];
    private readonly float[] baseIntensity = new float[3];
    private Mesh brightMesh, dimMesh, lampMesh;
    private MaterialPropertyBlock block;
    private MineRailNetwork.Node node;
    private MineRailNetwork.Track arrivingTrack;
    private int arrivingDirection, version = -1, chosen = -1, upIndex = -1, downIndex = -1;
    private Vector2 anchor;
    private float alpha, pulse;
    private bool shown;

    /// <summary>보이는 정도(0~1, 검사용).</summary>
    public float Alpha => alpha;
    /// <summary>고른 갈래가 바뀐 뒤 남은 강조(1 → 0, 검사용).</summary>
    public float Pulse => pulse;
    /// <summary>지금 그리는 갈림 마디(없으면 null)와 그 자리.</summary>
    public MineRailNetwork.Node Node => node;
    public Vector2 NodePosition => anchor;
    /// <summary>그린 갈래 수.</summary>
    public int BranchCount => node != null ? branches.Count : 0;
    /// <summary>지금 입력으로 들어갈 갈래 번호(없으면 −1).</summary>
    public int ChosenIndex => node != null ? chosen : -1;
    /// <summary>↑·↓ 키 모양을 붙인 갈래 번호(그 키가 곧은 갈래와 같은 갈래를 고르면 −1).</summary>
    public int UpKeyIndex => node != null ? upIndex : -1;
    public int DownKeyIndex => node != null ? downIndex : -1;
    /// <summary>갈래 번호의 진행 방향(마디에서 바깥으로, 검사용).</summary>
    public Vector2 BranchHeading(int index) => index >= 0 && index < branches.Count ? branches[index].Heading : Vector2.zero;

    private void Awake()
    {
        if (cart == null) cart = GetComponentInParent<MineCart>();
        if (ride == null && cart != null) ride = cart.GetComponent<MineCartRide>();
        block = new MaterialPropertyBlock();
        Bind(0, bright);
        Bind(1, dim);
        Bind(2, lamp);
    }

    private void Bind(int slot, MeshFilter filter)
    {
        var r = filter != null ? filter.GetComponent<MeshRenderer>() : null;
        renderers[slot] = r;
        var m = r != null ? r.sharedMaterial : null;
        baseColors[slot] = m != null && m.HasProperty(ColorId) ? m.GetColor(ColorId) : Color.white;
        baseIntensity[slot] = m != null && m.HasProperty(IntensityId) ? m.GetFloat(IntensityId) : 1f;
    }

    private void OnEnable() => Hide();
    private void OnDisable() => Hide();

    private void OnDestroy()
    {
        FacilityMesh.Release(ref brightMesh);
        FacilityMesh.Release(ref dimMesh);
        FacilityMesh.Release(ref lampMesh);
    }

    private void Hide()
    {
        alpha = 0f;
        pulse = 0f;
        node = null;
        chosen = upIndex = downIndex = -1;
        Show(false);
    }

    private void Show(bool on)
    {
        shown = on;
        foreach (var r in renderers) if (r != null) r.enabled = on;
    }

    private void LateUpdate()
    {
        bool want = Find(out var next, out var arriving);
        if (want)
        {
            if (!ReferenceEquals(next, node) || MineRailNetwork.Version != version || arriving.Track != arrivingTrack || arriving.Direction != arrivingDirection)
                Build(next, arriving);
            int pick = PlannedIndex(next, arriving);
            if (pick < 0) pick = IndexOf(next, arriving, cart.LaneInput);
            if (pick != chosen)
            {
                if (chosen >= 0 && alpha > .5f) pulse = 1f;
                chosen = pick;
                Draw();
            }
        }
        float dt = Time.deltaTime;
        alpha = Mathf.MoveTowards(alpha, want ? 1f : 0f, dt / fadeTime);
        pulse = Mathf.MoveTowards(pulse, 0f, dt / pulseTime);
        if (alpha <= 0f || node == null)
        {
            if (!want) node = null;
            if (shown) Show(false);
            return;
        }
        if (!shown) Show(true);
        transform.SetPositionAndRotation(new Vector3(anchor.x, anchor.y, transform.position.z), Quaternion.identity);
        float eased = alpha * alpha * (3f - 2f * alpha);
        Tint(0, eased, 1f + (pulseGain - 1f) * pulse);
        Tint(1, eased, 1f);
        Tint(2, eased, 1f + (pulseGain - 1f) * pulse * .6f);
    }

    // 표지를 띄울 갈림길: 달리는 광차에 사람이 탔거나 노선을 정해 줬을 때만(무인 광차는 띄우지 않는다), 속도 × leadTime(최소 minLookahead) 안의 첫 마디.
    private bool Find(out MineRailNetwork.Node next, out MineRailCursor arriving)
    {
        next = null;
        arriving = default;
        if (cart == null || !cart.Usable || cart.Mode != MineCart.State.Running) return false;
        if (ride == null || (!ride.IsRiding && !ride.LaneOverride.HasValue)) return false;
        float look = Mathf.Max(minLookahead, cart.RailSpeed * leadTime);
        return MineRailNetwork.NextJunction(cart.Cursor, look, out next, out _, out arriving);
    }

    private void Build(MineRailNetwork.Node next, MineRailCursor arriving)
    {
        node = next;
        version = MineRailNetwork.Version;
        arrivingTrack = arriving.Track;
        arrivingDirection = arriving.Direction;
        anchor = next.Position;
        branches.Clear();
        MineRailNetwork.Branches(next, arriving, branches);
        int straight = IndexOf(next, arriving, 0);
        int up = IndexOf(next, arriving, 1);
        int down = IndexOf(next, arriving, -1);
        upIndex = up != straight ? up : -1;
        downIndex = down != straight ? down : -1;
        chosen = -2;   // 다음 줄에서 반드시 다시 그린다
        pulse = 0f;
    }

    // 폐광 3차 G8: 조합 광차의 앞 축이 이미 지나며 정한 갈래(차선 계획)가 있으면 그 갈래 — 핀도 계획대로 지나므로 입력을 바꿔도 표지와 주행이 어긋나지 않는다.
    private int PlannedIndex(MineRailNetwork.Node at, MineRailCursor arriving)
    {
        if (!cart.Consist.Plan.TryGet(at, out var planned) || !MineRailNetwork.Continues(at, arriving, planned)) return -1;
        for (int i = 0; i < branches.Count; i++) if (MineRailNetwork.SameBranch(branches[i], planned)) return i;
        return -1;
    }

    private int IndexOf(MineRailNetwork.Node at, MineRailCursor arriving, int lane)
    {
        if (!MineRailNetwork.Choose(at, arriving, lane, out var pick)) return -1;
        for (int i = 0; i < branches.Count; i++) if (MineRailNetwork.SameBranch(branches[i], pick)) return i;
        return -1;
    }

    // ── 외형 ─────────────────────────────

    private void Draw()
    {
        brightShape.Clear();
        dimShape.Clear();
        lampShape.Clear();
        var lifted = new Vector2(0f, lift);
        lampShape.Disc(lifted, lampRadius, 14);
        lampShape.Ring(lifted, ringRadius, keyLine * .8f, 24);
        for (int i = 0; i < branches.Count; i++)
        {
            var shape = i == chosen ? brightShape : dimShape;
            if (!Sample(branches[i], out var end, out var heading)) continue;
            shape.Strip(points, bandWidth);
            Arrow(shape, end, heading);
            if (i == upIndex) Key(shape, end + heading * keyGap, true);
            if (i == downIndex) Key(shape, end + heading * keyGap, false);
        }
        brightShape.Apply(ref brightMesh, bright, "MineRailSignal_Bright");
        dimShape.Apply(ref dimMesh, dim, "MineRailSignal_Dim");
        lampShape.Apply(ref lampMesh, lamp, "MineRailSignal_Lamp");
    }

    // 갈래 선로를 따라 bandStart ~ bandLength(선로가 짧으면 그 끝까지)를 마디 기준 로컬 점으로 뽑는다.
    private bool Sample(MineRailCursor branch, out Vector2 end, out Vector2 heading)
    {
        points.Clear();
        end = heading = Vector2.zero;
        float available = branch.Direction > 0 ? branch.Track.Length - branch.Distance : branch.Distance;
        float to = Mathf.Min(bandLength, available);
        float from = Mathf.Min(bandStart, to * .5f);
        if (to - from < .05f) return false;
        var lifted = new Vector2(0f, lift);
        for (float s = from; ; s = Mathf.Min(s + SampleStep, to))
        {
            points.Add(branch.Track.PointAt(branch.Distance + branch.Direction * s) - anchor + lifted);
            if (s >= to) break;
        }
        end = points[points.Count - 1];
        heading = (end - points[points.Count - 2]).normalized;
        return heading.sqrMagnitude > .5f;
    }

    private void Arrow(Shape shape, Vector2 end, Vector2 heading)
    {
        Vector2 tip = end + heading * (arrowSize * .3f);
        shape.Bar(tip, tip - Rotate(heading, ArrowAngle) * arrowSize, bandWidth);
        shape.Bar(tip, tip - Rotate(heading, -ArrowAngle) * arrowSize, bandWidth);
    }

    // 속 빈 키 모양: 정사각 테두리 + 안쪽 꺾쇠(↑ = 위, ↓ = 아래).
    private void Key(Shape shape, Vector2 center, bool upward)
    {
        float h = keySize * .5f;
        Vector2 a = center + new Vector2(-h, -h), b = center + new Vector2(h, -h), c = center + new Vector2(h, h), d = center + new Vector2(-h, h);
        float inset = keyLine * .5f;
        shape.Bar(a + new Vector2(-inset, 0f), b + new Vector2(inset, 0f), keyLine);
        shape.Bar(b, c, keyLine);
        shape.Bar(c + new Vector2(inset, 0f), d + new Vector2(-inset, 0f), keyLine);
        shape.Bar(d, a, keyLine);
        float sign = upward ? 1f : -1f, w = keySize * .26f, rise = keySize * .16f;
        Vector2 peak = center + new Vector2(0f, rise * sign);
        shape.Bar(center + new Vector2(-w, -rise * sign), peak, keyLine);
        shape.Bar(peak, center + new Vector2(w, -rise * sign), keyLine);
    }

    private static Vector2 Rotate(Vector2 v, float degrees)
    {
        float r = degrees * Mathf.Deg2Rad, c = Mathf.Cos(r), s = Mathf.Sin(r);
        return new Vector2(v.x * c - v.y * s, v.x * s + v.y * c);
    }

    private void Tint(int slot, float fade, float gain)
    {
        var r = renderers[slot];
        if (r == null) return;
        var color = baseColors[slot];
        color.a *= fade;
        block.Clear();
        block.SetColor(ColorId, color);
        block.SetFloat(IntensityId, baseIntensity[slot] * gain);
        r.SetPropertyBlock(block);
    }

    // 단색 발광 재질(정점색·UV를 쓰지 않는다)용 삼각형 모음.
    private sealed class Shape
    {
        private readonly List<Vector3> vertices = new List<Vector3>();
        private readonly List<int> triangles = new List<int>();

        public void Clear()
        {
            vertices.Clear();
            triangles.Clear();
        }

        public void Bar(Vector2 from, Vector2 to, float width)
        {
            Vector2 dir = to - from;
            if (dir.sqrMagnitude < 1e-8f) return;
            Vector2 n = new Vector2(-dir.y, dir.x).normalized * (width * .5f);
            Quad(from + n, from - n, to - n, to + n);
        }

        // 꺾이는 점은 마이터로 잇는 띠(가는 선이 꺾인 곳에서 끊기거나 겹쳐 밝아지지 않게).
        public void Strip(List<Vector2> line, float width)
        {
            if (line.Count < 2) return;
            float half = width * .5f;
            int first = vertices.Count;
            for (int i = 0; i < line.Count; i++)
            {
                Vector2 before = i > 0 ? (line[i] - line[i - 1]).normalized : (line[1] - line[0]).normalized;
                Vector2 after = i < line.Count - 1 ? (line[i + 1] - line[i]).normalized : before;
                Vector2 n0 = new Vector2(-before.y, before.x), n1 = new Vector2(-after.y, after.x);
                Vector2 miter = (n0 + n1).sqrMagnitude > 1e-6f ? (n0 + n1).normalized : n0;
                float scale = half / Mathf.Max(.5f, Vector2.Dot(miter, n0));
                vertices.Add(line[i] + miter * scale);
                vertices.Add(line[i] - miter * scale);
            }
            for (int i = 0; i < line.Count - 1; i++)
            {
                int v = first + i * 2;
                triangles.Add(v); triangles.Add(v + 1); triangles.Add(v + 3);
                triangles.Add(v); triangles.Add(v + 3); triangles.Add(v + 2);
            }
        }

        public void Disc(Vector2 center, float radius, int segments)
        {
            int first = vertices.Count;
            vertices.Add(center);
            for (int i = 0; i < segments; i++)
            {
                float a = i * Mathf.PI * 2f / segments;
                vertices.Add(center + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * radius);
            }
            for (int i = 0; i < segments; i++)
            {
                triangles.Add(first);
                triangles.Add(first + 1 + (i + 1) % segments);
                triangles.Add(first + 1 + i);
            }
        }

        public void Ring(Vector2 center, float radius, float width, int segments)
        {
            int first = vertices.Count;
            float inner = radius - width * .5f, outer = radius + width * .5f;
            for (int i = 0; i < segments; i++)
            {
                float a = i * Mathf.PI * 2f / segments;
                var dir = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                vertices.Add(center + dir * outer);
                vertices.Add(center + dir * inner);
            }
            for (int i = 0; i < segments; i++)
            {
                int v = first + i * 2, w = first + (i + 1) % segments * 2;
                triangles.Add(v); triangles.Add(v + 1); triangles.Add(w + 1);
                triangles.Add(v); triangles.Add(w + 1); triangles.Add(w);
            }
        }

        private void Quad(Vector2 a, Vector2 b, Vector2 c, Vector2 d)
        {
            int first = vertices.Count;
            vertices.Add(a); vertices.Add(b); vertices.Add(c); vertices.Add(d);
            triangles.Add(first); triangles.Add(first + 1); triangles.Add(first + 2);
            triangles.Add(first); triangles.Add(first + 2); triangles.Add(first + 3);
        }

        public void Apply(ref Mesh mesh, MeshFilter filter, string name)
        {
            if (filter == null) return;
            if (mesh == null) mesh = new Mesh { name = name, hideFlags = HideFlags.DontSave };
            mesh.Clear();
            mesh.SetVertices(vertices);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateBounds();
            filter.sharedMesh = mesh;
        }
    }
}
