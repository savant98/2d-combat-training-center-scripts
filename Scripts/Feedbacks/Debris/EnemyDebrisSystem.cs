using System.Collections.Generic;
using Unity.Collections;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.U2D;

/// <summary>
/// 적 파괴 파편을 한곳에서 돌리는 관리자(2026-12-16).
/// - 조각마다 Collider·MonoBehaviour·FixedMotionBody를 붙이지 않는다. 한꺼번에 수백 개가 생겨도 물리 엔진 몸이 늘지 않게
///   이 관리자가 배열로 들고 FixedUpdate에서 속도 → RaycastMotor2D.CastDebrisBox(회전 없는 상자) → 위치 순서로 옮긴다.
/// - 그림은 렌더 프레임마다 직전 두 고정 틱 사이를 보간한다. 멈춘 조각은 잠들어(질의 없음) 가끔 받침만 확인한다.
/// - 뜨거운 동안만 MaterialPropertyBlock으로 색을 바꾸고, 식으면 '식은 색' 공유 재질로 바꿔 블록 없이 그린다(SRP 배치 유지).
///   사라지기 직전(lifeTime − darkTime초부터)에만 다시 블록으로 어두워지고, lifeTime초에 투명해지며 사라진다.
/// - 조각 오브젝트는 부품 수별 풀에서 꺼내고, 적을 미리 만들 때(입장 로딩) 필요한 수만큼 나눠서 미리 만든다.
/// - 잘게 나눈 판·고리는 처치마다 풀별로 일부 칸만 튀고, 나머지 칸은 물리 없이 그 자리에서 밝게 타며 사라진다.
/// - 조각 테두리는 미리 구운 마스크(검은 대비 선은 부품 뒤, 잘린 면 발광선은 부품 위)를 조각마다 두 장 더 그린다.
/// </summary>
[DefaultExecutionOrder(90)]
public sealed class EnemyDebrisSystem : MonoBehaviour
{
    private const int MaxParts = 8;
    private const int GrowPerFrame = 32;
    // 파편 물리 간격: 게임 고정 틱(0.01초)보다 성기게 돈다(꾸밈용이라 그림 보간으로 충분하다). 한 렌더 프레임에 한 번만 돌고
    // 밀린 시간은 한 번에(상한까지) 처리해, 프레임이 느려질수록 고정 틱이 늘어 파편 계산이 더 무거워지는 악순환을 막는다.
    // 상자 질의는 연속 판정이라 간격이 커도 지형을 뚫지 않는다.
    private const float StepTime = .02f;
    private const float MaxStepTime = .05f;
    // 뜨거운 색 블록은 열이 이만큼 바뀔 때만 다시 쓴다(식는 동안 약 30번).
    private const float HeatStep = .03f;
    // 열 = exp(-나이 / 시간 상수)가 0.01이 되는 나이 = 시간 상수 × ln 100(다 식음 → 식은 색 공유 재질)
    private const float ColdLog = 4.6051702f;
    private const float Skin = RaycastMotor2D.DebrisSkin;
    private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");
    private static readonly int IntensityId = Shader.PropertyToID("_Intensity");
    private static readonly int ColorId = Shader.PropertyToID("_Color");
    // 프로파일러·ProfilerRecorder로 파편 비용만 따로 읽는다(성능 측정용 이름).
    private static readonly ProfilerMarker FixedMarker = new("EnemyDebris.Fixed");
    private static readonly ProfilerMarker UpdateMarker = new("EnemyDebris.Update");
    private static readonly ProfilerMarker LateMarker = new("EnemyDebris.Late");

    private static EnemyDebrisSystem instance;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() => instance = null;

    private sealed class PieceObject
    {
        public GameObject go;
        public Transform tr;
        public SpriteRenderer[] renderers;
        public Transform[] partTr;
        public SpriteRenderer ring, line;
    }

    private sealed class Debris
    {
        public PieceObject obj;
        public EnemyDebrisProfileSO.Piece piece;
        public EnemyDebrisProfileSO.Part vanishPart;
        public EnemyDebrisSettingsSO set;
        public bool burn, border, lineOn;
        public readonly int[] partIndex = new int[MaxParts];
        public int partCount;
        public LayerMask solid;
        public Vector2 pos, prev, vel;
        public float ang, prevAng, w, z;
        public float yOff, prevYOff;
        public float sx, sy, half, restAng;
        public bool round, grounded, sleeping, presented, cold, forceFade, vanish;
        public float age, restT, fade, coolScale, lastHeat, lastShade;
        public int supportTick;
    }

    private struct SpawnRequest
    {
        public EnemyDebrisProfileSO profile;
        public EnemyDebrisProfileSO.Piece piece;
        public bool burn;
        public EnemyDebrisProfileSO.Part vanishPart;
        public EnemyDebrisSettingsSO set;
        public EnemyDebrisProfileSO.Affine2 world;
        public float z;
        public int mask;
        public int layer;
        public Vector2 velocity;
        public float spin;
        public Vector2 bodyCenter;
        public LayerMask solid;
    }

    private readonly List<PieceObject>[] free = new List<PieceObject>[MaxParts + 1];
    private readonly int[] created = new int[MaxParts + 1];
    private readonly int[] demand = new int[MaxParts + 1];
    private readonly List<Debris> active = new();
    private readonly List<Debris> burning = new();
    private readonly Stack<Debris> spareDebris = new();
    private readonly Queue<SpawnRequest> queue = new();
    private readonly HashSet<EnemyDebrisProfileSO> profiles = new();
    private readonly Dictionary<EnemyDebrisProfileSO.Part, Sprite> sprites = new();
    private readonly Dictionary<(Material, Color), Material> sharedDeadMaterials = new();
    private readonly Dictionary<EnemyDebrisProfileSO.Piece, Sprite> borderSprites = new();
    private readonly Dictionary<EnemyDebrisProfileSO.Piece, Vector2> borderUnits = new();
    private readonly Dictionary<(Material, Color), Material> lineDeadMaterials = new();
    private readonly Dictionary<EnemyDebrisProfileSO, int[][]> poolMembers = new();
    private bool[] picked = new bool[64];
    private int[] shuffle = new int[64];
    private readonly List<Object> owned = new();
    private MaterialPropertyBlock block, lineBlock;
    private int maxActive = 600;
    private int spawnPerFrame = 160;
    private float stepAccum, stepAt, stepDt = StepTime;
    private int stepFrame = -1;

    // 검증·측정용 읽기 전용 값
    public static int ActiveCount => instance != null ? instance.active.Count : 0;
    public static int BurningCount => instance != null ? instance.burning.Count : 0;
    public static int QueuedCount => instance != null ? instance.queue.Count : 0;
    public static int AwakeCount
    {
        get
        {
            if (instance == null) return 0;
            int n = 0;
            foreach (var d in instance.active) if (!d.sleeping && !d.vanish) n++;
            return n;
        }
    }
    public static int PooledCount
    {
        get
        {
            if (instance == null) return 0;
            int n = 0;
            for (int i = 0; i <= MaxParts; i++) n += instance.created[i];
            return n;
        }
    }

    private static EnemyDebrisSystem Instance
    {
        get
        {
            if (instance == null) instance = new GameObject("EnemyDebrisSystem").AddComponent<EnemyDebrisSystem>();
            return instance;
        }
    }

    private void Awake()
    {
        for (int i = 0; i <= MaxParts; i++) free[i] = new List<PieceObject>();
        block = new MaterialPropertyBlock();
        lineBlock = new MaterialPropertyBlock();
    }

    private void OnDestroy()
    {
        foreach (var o in owned) if (o != null) Destroy(o);
        owned.Clear();
        if (instance == this) instance = null;
    }

    // ───────────────────────── 준비(입장 로딩)

    public static void Prepare(EnemyDebrisProfileSO profile)
    {
        if (profile == null || !Application.isPlaying) return;
        Instance.PrepareProfile(profile);
    }

    private void PrepareProfile(EnemyDebrisProfileSO profile)
    {
        if (profile.settings != null)
        {
            maxActive = Mathf.Max(maxActive, profile.settings.maxActivePieces);
            spawnPerFrame = Mathf.Max(1, profile.settings.spawnPerFrame);
        }
        if (profiles.Add(profile))
        {
            foreach (var piece in profile.pieces)
            {
                foreach (var part in piece.parts)
                {
                    SpriteFor(part);
                    if (part.additive && profile.settings != null) DeadMaterialFor(part, part.dead);
                }
                BorderSpriteFor(profile, piece);
            }
            // 풀 번호별 조각 목록(처치마다 이 안에서 튈 칸을 고른다)
            int poolCount = profile.poolEmit != null ? profile.poolEmit.Length : 0;
            var members = new int[poolCount][];
            var lists = new List<int>[poolCount];
            for (int p = 0; p < poolCount; p++) lists[p] = new List<int>();
            for (int i = 0; i < profile.pieces.Length; i++)
            {
                int p = profile.pieces[i].pool;
                if (p >= 0 && p < poolCount) lists[p].Add(i);
            }
            for (int p = 0; p < poolCount; p++) members[p] = lists[p].ToArray();
            poolMembers[profile] = members;
        }
        // 적 한 마리가 동시에 죽을 수 있는 만큼(그 적의 조각 수) 풀 목표를 올린다. 전체는 동시 상한까지만.
        int total = 0;
        for (int i = 0; i <= MaxParts; i++) total += demand[i];
        foreach (var piece in profile.pieces)
        {
            if (total >= maxActive) break;
            demand[Mathf.Clamp(piece.parts.Length, 1, MaxParts)]++;
            total++;
        }
    }

    private Sprite SpriteFor(EnemyDebrisProfileSO.Part part)
    {
        if (sprites.TryGetValue(part, out var s) && s != null) return s;
        s = part.sprite;
        if (s != null && part.cut != null && part.cut.Length >= 3)
        {
            // 원래 Sprite와 같은 사각형·피벗으로 만들고 모양만 자른 다각형으로 바꾼다(그림 자리는 원래 부품과 같다).
            // Sprite.OverrideGeometry는 런타임에 만든 Sprite에서 거부되므로(Unity 6.3 'Not allowed to override geometry')
            // 정점·UV·인덱스를 SpriteDataAccessExtensions로 직접 쓴다. 원래 Sprite는 Atlas에 묶이지 않아 rect가 텍스처 자리다.
            Rect rect = s.rect;
            var texture = s.texture;
            var cut = Sprite.Create(texture, rect, new Vector2(s.pivot.x / rect.width, s.pivot.y / rect.height),
                s.pixelsPerUnit, 0, SpriteMeshType.FullRect, Vector4.zero, false);
            cut.name = s.name + "_Debris";
            int count = part.cut.Length;
            float ppu = s.pixelsPerUnit;
            Vector2 pivot = s.pivot;
            var positions = new NativeArray<Vector3>(count, Allocator.Temp);
            var uvs = new NativeArray<Vector2>(count, Allocator.Temp);
            var indices = new NativeArray<ushort>((count - 2) * 3, Allocator.Temp);
            var lin = part.bakeLinear ? part.linear : new Vector4(1f, 0f, 0f, 1f);
            for (int i = 0; i < count; i++)
            {
                var v = new Vector2(Mathf.Clamp(part.cut[i].x, 0f, rect.width), Mathf.Clamp(part.cut[i].y, 0f, rect.height));
                float px = (v.x - pivot.x) / ppu, py = (v.y - pivot.y) / ppu;
                positions[i] = new Vector3(lin.x * px + lin.z * py, lin.y * px + lin.w * py, 0f);
                uvs[i] = new Vector2((rect.x + v.x) / texture.width, (rect.y + v.y) / texture.height);
            }
            for (int i = 0; i < count - 2; i++)
            {
                indices[i * 3] = 0;
                indices[i * 3 + 1] = (ushort)(i + 1);
                indices[i * 3 + 2] = (ushort)(i + 2);
            }
            cut.SetVertexCount(count);
            cut.SetVertexAttribute(VertexAttribute.Position, positions);
            cut.SetVertexAttribute(VertexAttribute.TexCoord0, uvs);
            cut.SetIndices(indices);
            positions.Dispose();
            uvs.Dispose();
            indices.Dispose();
            owned.Add(cut);
            s = cut;
        }
        sprites[part] = s;
        return s;
    }

    // 조각 테두리 마스크 Sprite: 피벗 = 조각 기준 자리, 1칸 = 시안 화면 단위(조각 오브젝트에서 borderUnit 배율로 기준 개체 좌표가 된다).
    private Sprite BorderSpriteFor(EnemyDebrisProfileSO profile, EnemyDebrisProfileSO.Piece piece)
    {
        if (borderSprites.TryGetValue(piece, out var s)) return s;
        s = null;
        Rect rect = piece.borderRect;
        if (profile != null && profile.border != null && rect.width >= 1f && rect.height >= 1f)
        {
            s = Sprite.Create(profile.border, rect, new Vector2(piece.borderPivot.x / rect.width, piece.borderPivot.y / rect.height),
                profile.borderPixelsPerUnit, 0, SpriteMeshType.FullRect, Vector4.zero, false);
            s.name = profile.name + "_Border";
            owned.Add(s);
            borderUnits[piece] = profile.borderUnit;
        }
        borderSprites[piece] = s;
        return s;
    }

    private Material LineDeadMaterialFor(Material line, Color dead)
    {
        if (line == null) return null;
        var key = (line, dead);
        if (!lineDeadMaterials.TryGetValue(key, out var m) || m == null)
        {
            m = new Material(line) { name = line.name + "_DebrisDead" };
            m.SetVector(ColorId, dead);
            owned.Add(m);
            lineDeadMaterials[key] = m;
        }
        return m;
    }

    // dead = 선형 색(식은 색 × 다 어두워진 배율)
    private Material DeadMaterialFor(EnemyDebrisProfileSO.Part part, Color dead)
    {
        if (part.material == null) return null;
        // 같은 원본 재질·같은 색이면(같은 부품에서 잘린 조각, 같은 종류의 다른 적) 한 재질을 같이 써서 함께 배치되게 한다.
        var key = (part.material, dead);
        if (!sharedDeadMaterials.TryGetValue(key, out var m) || m == null)
        {
            m = new Material(part.material) { name = part.material.name + "_DebrisDead" };
            // HDR 색 속성은 재질 SetColor가 감마 → 선형 변환을 하지 않는다(블록 SetColor만 변환).
            // 감마 값을 넣으면 식은 빨강 (0.21, 0.011, 0.011)이 (0.50, 0.11, 0.11)로 밝아져 허옇게 보였다 → 선형 값을 SetVector로 그대로.
            m.SetVector(EmissionColorId, dead);
            m.SetFloat(IntensityId, 1f);
            owned.Add(m);
            sharedDeadMaterials[key] = m;
        }
        return m;
    }

    private static Color Rgb(Color c, float k) => new Color(c.r * k, c.g * k, c.b * k, c.a);

    // 어두워지기 시작하는 나이 = 사라지기 시작하는 나이 − darkTime(2026-12-16 사용자: 사라지기 5초 전)
    private static float DarkStart(EnemyDebrisSettingsSO s) => s.lifeTime - Mathf.Max(0f, s.darkTime);

    // 화면 밝기 배율: 어두워지기 시작할 때부터 darkTime초에 걸쳐 1 → darkMin(부드럽게 시작·끝, 색은 유지), 그 전에는 1
    private static float Shade(EnemyDebrisSettingsSO s, float age)
    {
        if (s.darkTime <= 0f) return 1f;
        float k = Mathf.Clamp01((age - DarkStart(s)) / s.darkTime);
        return 1f - (1f - s.darkMin) * k * k * (3f - 2f * k);
    }

    // ───────────────────────── 죽는 순간

    internal static void Emit(EnemyDebrisEmitter emitter)
    {
        if (!Application.isPlaying || emitter == null || emitter.Profile == null) return;
        Instance.EmitFrom(emitter);
    }

    private void EmitFrom(EnemyDebrisEmitter emitter)
    {
        var profile = emitter.Profile;
        var set = profile.settings;
        if (set == null) return;
        var anchors = emitter.Anchors;
        var renderers = emitter.PartRenderers;
        if (anchors == null) return;
        int load = active.Count + queue.Count;
        bool skipCrumbs = load > maxActive;
        bool skipSmall = load > maxActive * 1.3f;
        Vector2 bodyCenter = emitter.BodyCenter;
        var root = EnemyDebrisProfileSO.Affine2.FromMatrix(emitter.transform.localToWorldMatrix);
        var rootInverse = root.Inverse();

        // 폭발 중심 = 보이는 코어 조각의 평균 자리(없으면 몸통 중심)
        Vector2 center = Vector2.zero;
        int cores = 0;
        var pieces = profile.pieces;
        for (int i = 0; i < pieces.Length; i++)
        {
            if (!pieces[i].core || anchors[i] == null) continue;
            center += EnemyDebrisProfileSO.Affine2.FromMatrix(anchors[i].localToWorldMatrix).Apply(pieces[i].anchorIdle.Inverse().Apply(pieces[i].center));
            cores++;
        }
        center = cores > 0 ? center / cores : bodyCenter;

        PickPieces(profile);
        bool ignoreVisibility = emitter.IgnoreVisibility;
        for (int i = 0; i < pieces.Length; i++)
        {
            var piece = pieces[i];
            Transform anchor = anchors[i];
            if (anchor == null) continue;
            // 이번에 튀지 않는 칸은 그 자리에서 타며 사라진다(꾸밈이라 몰릴 때는 생략).
            bool burn = !picked[i];
            if (burn && (set.burnTime <= 0f || skipCrumbs)) continue;
            if (piece.crumb && skipCrumbs) continue;
            if (!burn && skipSmall && piece.area < .06f) continue;
            int mask = 0, layer = 0;
            var rs = renderers[i];
            for (int j = 0; j < rs.Length && j < MaxParts; j++)
            {
                var r = rs[j];
                if (r == null) continue;
                if (!ignoreVisibility && (!r.enabled || !r.gameObject.activeInHierarchy || r.forceRenderingOff)) continue;
                if (mask == 0) layer = r.gameObject.layer;
                mask |= 1 << j;
            }
            if (mask == 0) continue;

            var world = EnemyDebrisProfileSO.Affine2.PieceWorld(root, rootInverse, EnemyDebrisProfileSO.Affine2.FromMatrix(anchor.localToWorldMatrix), piece.anchorIdle, piece.center);
            world.Decompose(out _, out Vector2 scale);
            float s2 = Mathf.Abs(scale.x * scale.y);
            float area = piece.area * s2;
            Vector2 dir = world.Position - center;
            float dist = dir.magnitude;
            if (dist < .05f) { float a = Random.value * Mathf.PI; dir = new Vector2(Mathf.Cos(a), Mathf.Sin(a)); }
            else dir /= dist;
            if (burn)
            {
                queue.Enqueue(new SpawnRequest
                {
                    profile = profile, piece = piece, burn = true, set = set, world = world, z = anchor.position.z, mask = mask, layer = layer,
                    velocity = dir * set.burnDrift, spin = (Random.value - .5f) * 4f, bodyCenter = bodyCenter, solid = emitter.SolidLayer,
                });
                continue;
            }
            dir += new Vector2(Random.value - .5f, Random.value - .5f) * .5f;
            dir = dir.sqrMagnitude > 1e-6f ? dir.normalized : Vector2.up;
            float massF = Mathf.Clamp(Mathf.Pow(.35f / Mathf.Max(area, .005f), .25f), .55f, 1.7f)
                * (piece.heavy ? .6f : 1f) * (piece.crumb ? 1.25f : 1f);
            float speed = set.force * massF * Random.Range(.75f, 1.25f);
            Vector2 velocity = dir * speed;
            velocity.y += profile.upwardBias * Random.Range(.7f, 1.3f);
            float spin = piece.spin > 0f
                ? (Random.value < .5f ? -1f : 1f) * piece.spin * Random.Range(.7f, 1.3f)
                : (Random.value * 2f - 1f) * Mathf.Clamp(5f / Mathf.Sqrt(Mathf.Max(area, .01f)), 3f, 22f);
            queue.Enqueue(new SpawnRequest
            {
                profile = profile, piece = piece, set = set, world = world, z = anchor.position.z, mask = mask, layer = layer,
                velocity = velocity, spin = spin, bodyCenter = bodyCenter, solid = emitter.SolidLayer,
            });
        }

        // 광선 칼날 등은 파편 없이 그 자리에서 깜빡이며 꺼진다.
        var vanish = profile.vanish;
        var vr = emitter.VanishRenderers;
        for (int i = 0; vr != null && i < vanish.Length && i < vr.Length; i++)
        {
            var r = vr[i];
            if (r == null) continue;
            if (!ignoreVisibility && (!r.enabled || !r.gameObject.activeInHierarchy || r.forceRenderingOff)) continue;
            queue.Enqueue(new SpawnRequest
            {
                vanishPart = vanish[i], set = set, world = EnemyDebrisProfileSO.Affine2.FromMatrix(r.transform.localToWorldMatrix),
                z = r.transform.position.z, mask = 1, layer = r.gameObject.layer,
            });
        }
    }

    // 이번 처치에 튈 조각: 풀이 없는 조각은 전부, 풀에 든 칸은 풀마다 정해진 수만 무작위로(picked[i]).
    private void PickPieces(EnemyDebrisProfileSO profile)
    {
        int n = profile.pieces.Length;
        if (picked.Length < n) picked = new bool[Mathf.NextPowerOfTwo(n)];
        for (int i = 0; i < n; i++) picked[i] = profile.pieces[i].pool < 0;
        if (!poolMembers.TryGetValue(profile, out var members) || members == null) return;
        var emit = profile.poolEmit;
        for (int p = 0; p < members.Length; p++)
        {
            var list = members[p];
            int count = list.Length;
            if (count == 0) continue;
            if (shuffle.Length < count) shuffle = new int[Mathf.NextPowerOfTwo(count)];
            for (int k = 0; k < count; k++) shuffle[k] = list[k];
            int take = Mathf.Clamp(p < emit.Length ? emit[p] : count, 0, count);
            for (int k = 0; k < take; k++)
            {
                int j = Random.Range(k, count);
                (shuffle[k], shuffle[j]) = (shuffle[j], shuffle[k]);
                picked[shuffle[k]] = true;
            }
        }
    }

    // ───────────────────────── 프레임

    private void Update()
    {
        using var _ = UpdateMarker.Auto();
        GrowPools();
        int n = Mathf.Min(queue.Count, spawnPerFrame);
        for (int i = 0; i < n; i++) Spawn(queue.Dequeue());
        LimitActive();
    }

    private void GrowPools()
    {
        int budget = GrowPerFrame;
        for (int k = 1; k <= MaxParts && budget > 0; k++)
            while (created[k] < demand[k] && budget > 0) { free[k].Add(CreateObject(k)); budget--; }
    }

    private PieceObject CreateObject(int count)
    {
        var go = new GameObject("DebrisPiece");
        go.transform.SetParent(transform, false);
        var obj = new PieceObject { go = go, tr = go.transform, renderers = new SpriteRenderer[count], partTr = new Transform[count] };
        for (int i = 0; i < count; i++)
        {
            var child = new GameObject("Part");
            child.transform.SetParent(obj.tr, false);
            var sr = child.AddComponent<SpriteRenderer>();
            sr.enabled = false;
            obj.renderers[i] = sr;
            obj.partTr[i] = child.transform;
        }
        obj.ring = CreateBorder(obj.tr, "BorderRing");
        obj.line = CreateBorder(obj.tr, "BorderLine");
        created[count]++;
        return obj;
    }

    private static SpriteRenderer CreateBorder(Transform parent, string name)
    {
        var child = new GameObject(name);
        child.transform.SetParent(parent, false);
        var sr = child.AddComponent<SpriteRenderer>();
        sr.enabled = false;
        return sr;
    }

    private PieceObject TakeObject(int count)
    {
        var list = free[count];
        if (list.Count == 0) return CreateObject(count);
        var obj = list[list.Count - 1];
        list.RemoveAt(list.Count - 1);
        return obj;
    }

    private void Spawn(in SpawnRequest q)
    {
        int count = 0;
        for (int j = 0; j < MaxParts; j++) if ((q.mask & (1 << j)) != 0) count++;
        if (count == 0) return;
        var d = spareDebris.Count > 0 ? spareDebris.Pop() : new Debris();
        d.obj = TakeObject(count);
        d.piece = q.piece;
        d.vanishPart = q.vanishPart;
        d.vanish = q.vanishPart != null;
        d.burn = q.burn;
        d.set = q.set;
        d.solid = q.solid;
        d.partCount = 0;
        d.obj.go.layer = q.layer;

        for (int j = 0, k = 0; j < MaxParts; j++)
        {
            if ((q.mask & (1 << j)) == 0) continue;
            var part = d.vanish ? q.vanishPart : q.piece.parts[j];
            var r = d.obj.renderers[k];
            var t = d.obj.partTr[k];
            t.gameObject.layer = q.layer;
            if (d.vanish) { t.localPosition = Vector3.zero; t.localRotation = Quaternion.identity; t.localScale = Vector3.one; }
            else
            {
                t.localPosition = part.position;
                t.localRotation = part.bakeLinear ? Quaternion.identity : Quaternion.Euler(0f, 0f, part.rotation);
                t.localScale = part.bakeLinear ? Vector3.one : new Vector3(part.scale.x, part.scale.y, 1f);
            }
            r.sprite = d.vanish ? part.sprite : SpriteFor(part);
            r.sharedMaterial = part.material;
            r.sortingLayerID = part.sortingLayerId;
            r.sortingOrder = part.sortingOrder;
            r.SetPropertyBlock(null);
            r.color = part.additive ? Color.white : part.hot;
            r.enabled = true;
            d.partIndex[k++] = j;
            d.partCount = k;
        }

        q.world.Decompose(out float degrees, out Vector2 scale);
        d.sx = scale.x; d.sy = scale.y;
        d.pos = d.prev = q.world.Position;
        d.ang = d.prevAng = degrees * Mathf.Deg2Rad;
        d.z = q.z;
        d.vel = q.velocity;
        d.w = q.spin;
        d.yOff = d.prevYOff = 0f;
        d.age = d.restT = d.fade = 0f;
        d.grounded = d.sleeping = d.presented = d.cold = d.forceFade = false;
        d.lastHeat = d.lastShade = -1f;
        d.supportTick = 0;
        d.obj.tr.localScale = new Vector3(scale.x, scale.y, 1f);
        SetupBorder(d, q);

        if (!d.vanish && !d.burn)
        {
            var piece = q.piece;
            float s = Mathf.Sqrt(Mathf.Abs(scale.x * scale.y));
            d.half = Mathf.Max(.04f, piece.half * s);
            RestInfo(piece.hull, scale.x, scale.y, out d.restAng, out float h, out float wdt);
            d.round = h / Mathf.Max(wdt, 1e-3f) > .78f;
            d.coolScale = piece.core ? q.set.coreCoolScale : piece.crumb ? q.set.crumbCoolScale : 1f;
            // 지형과 겹쳐 시작하면(바닥에 닿은 아래쪽 부품, 천장 포탑, 벽에 붙어 죽은 적) 가장 가까운 빈자리로 밀어낸다.
            if (Overlaps(d.pos, d.half, d.solid)) d.pos = d.prev = FreePosition(d.pos, d.half, d.solid, q.bodyCenter);
        }
        d.obj.tr.SetPositionAndRotation(new Vector3(d.pos.x, d.pos.y, d.z), Quaternion.Euler(0f, 0f, d.ang * Mathf.Rad2Deg));
        if (d.burn) { burning.Add(d); BurnColors(d, 0f); return; }
        active.Add(d);
        if (d.vanish) Flicker(d, 0f); else ApplyColors(d, true);
    }

    // 테두리 두 장: 검은 대비 선은 조각 부품 뒤(가장 낮은 정렬 - 1), 잘린 면 발광선은 부품 위(가장 높은 정렬 + 1).
    private void SetupBorder(Debris d, in SpawnRequest q)
    {
        var obj = d.obj;
        d.border = d.lineOn = false;
        obj.ring.enabled = obj.line.enabled = false;
        if (d.vanish || q.piece == null) return;
        var sprite = BorderSpriteFor(q.profile, q.piece);
        if (sprite == null) return;
        var unit = borderUnits.TryGetValue(q.piece, out var u) ? u : Vector2.one;
        var set = q.set;
        var piece = q.piece;
        if (set.borderRingMaterial != null)
        {
            var r = obj.ring;
            r.transform.localScale = new Vector3(unit.x, unit.y, 1f);
            r.gameObject.layer = q.layer;
            r.sprite = sprite;
            r.sharedMaterial = set.borderRingMaterial;
            r.sortingLayerID = piece.ringLayerId;
            r.sortingOrder = piece.ringOrder;
            r.color = Color.white;
            r.enabled = true;
            d.border = true;
        }
        if (piece.borderLine && set.borderLineMaterial != null)
        {
            var r = obj.line;
            r.transform.localScale = new Vector3(unit.x, unit.y, 1f);
            r.gameObject.layer = q.layer;
            r.sprite = sprite;
            r.sharedMaterial = set.borderLineMaterial;
            r.sortingLayerID = piece.lineLayerId;
            r.sortingOrder = piece.lineOrder;
            r.SetPropertyBlock(null);
            r.color = Color.white;
            r.enabled = true;
            d.border = d.lineOn = true;
        }
    }

    private static bool Overlaps(Vector2 pos, float half, LayerMask solid)
        => Physics2D.OverlapBox(pos, Vector2.one * Mathf.Max(.02f, (half - Skin) * 2f), 0f, solid) != null;

    private static readonly Vector2[] PushDirections = { Vector2.up, Vector2.down, Vector2.left, Vector2.right };

    // 겹친 상자를 네 방향 중 가장 짧게 움직여 빈자리에 둔다: 그 방향으로 상자 두 개 거리만큼 떨어진 빈 곳에서 되돌아오며 처음 닿는 곳.
    // 넷 다 막히면 몸통 중심(모터가 지형 밖에 둔 자리)으로 옮긴다.
    private static Vector2 FreePosition(Vector2 pos, float half, LayerMask solid, Vector2 fallback)
    {
        float reach = half * 2f + .05f;
        Vector2 best = fallback;
        float bestMove = float.PositiveInfinity;
        foreach (var dir in PushDirections)
        {
            Vector2 start = pos + dir * reach;
            if (Overlaps(start, half, solid)) continue;
            var hit = RaycastMotor2D.CastDebrisBox(start, half, -dir, reach + Skin, solid);
            if (hit.collider == null) continue;
            Vector2 at = start - dir * Mathf.Max(0f, hit.distance - Skin);
            float move = (at - pos).magnitude;
            if (move < bestMove) { bestMove = move; best = at; }
        }
        return best;
    }

    private void LimitActive()
    {
        int live = 0;
        foreach (var d in active) if (!d.vanish && d.fade <= 0f && !d.forceFade) live++;
        int excess = live - maxActive;
        // 넘치면 오래된 조각부터(먼저 생긴 순서) 빨리 사라지게 한다. 아직 날고 있는 조각은 건드리지 않는다.
        for (int i = 0; i < active.Count && excess > 0; i++)
        {
            var d = active[i];
            if (d.vanish || d.forceFade || d.fade > 0f || !(d.sleeping || d.grounded)) continue;
            d.forceFade = true;
            excess--;
        }
    }

    // ───────────────────────── 물리(고정 틱)

    private void FixedUpdate()
    {
        stepAccum += Time.fixedDeltaTime;
        if (stepAccum + 1e-5f < StepTime || stepFrame == Time.frameCount || active.Count == 0)
        {
            if (active.Count == 0) stepAccum = Mathf.Min(stepAccum, StepTime);
            return;
        }
        using var _ = FixedMarker.Auto();
        float dt = Mathf.Min(stepAccum, MaxStepTime);
        stepAccum = 0f;
        stepFrame = Time.frameCount;
        stepAt = Time.fixedTime;
        stepDt = dt;
        bool removed = false;
        for (int i = 0; i < active.Count; i++)
        {
            var d = active[i];
            if (d.vanish)
            {
                d.age += dt;
                if (d.age >= .2f) { Release(d); active[i] = null; removed = true; }
                continue;
            }
            if (d.sleeping) Sleep(d, dt); else Step(d, dt);
            d.age += dt;
            var s = d.set;
            if (d.age >= s.lifeTime || d.forceFade) d.fade += dt / s.fadeTime * (d.forceFade ? 3f : 1f);
            if (d.fade >= 1f || d.pos.y < -500f) { Release(d); active[i] = null; removed = true; }
        }
        if (removed) active.RemoveAll(x => x == null);
    }

    private void Step(Debris d, float dt)
    {
        var s = d.set;
        float r = d.half;
        d.prev = d.pos; d.prevAng = d.ang; d.prevYOff = d.yOff;
        d.vel.y += s.gravity * dt;
        bool wasGrounded = d.grounded;
        d.grounded = false;

        if (!wasGrounded)
        {
            // 날고 있을 때: 이동 방향으로 상자 질의 한 번. 닿으면 그 자리까지 가고, 맞은 면(법선)에 따라 바닥·천장·벽으로 튕긴다.
            Vector2 move = d.vel * dt;
            float dist = move.magnitude;
            if (dist > 1e-6f)
            {
                Vector2 dir = move / dist;
                var hit = RaycastMotor2D.CastDebrisBox(d.pos, r, dir, dist + Skin, d.solid);
                if (hit.collider == null) d.pos += move;
                else
                {
                    d.pos += dir * Mathf.Max(0f, hit.distance - Skin);
                    Vector2 n = hit.normal;
                    if (Mathf.Abs(n.y) >= Mathf.Abs(n.x))
                    {
                        if (n.y > 0f) Land(d, s);
                        else if (d.vel.y > 0f) d.vel.y = -d.vel.y * .3f;
                    }
                    else HitWall(d);
                }
            }
        }
        else
        {
            // 바닥에 닿아 있을 때: 옆으로 미끄러지기(가로 질의) + 받침 확인(세로 질의). 낭떠러지면 다시 날기 시작한다.
            // 아주 느리면 정지 마찰로 세운다. 옆으로 안 움직이면 받침은 잠든 조각처럼 가끔만 확인한다(질의 수 절약).
            if (Mathf.Abs(d.vel.x) < .1f) d.vel.x = 0f;
            float mx = d.vel.x * dt;
            bool movedX = mx != 0f;
            if (movedX)
            {
                var hit = RaycastMotor2D.CastDebrisBox(d.pos, r, mx > 0f ? Vector2.right : Vector2.left, Mathf.Abs(mx) + Skin, d.solid);
                if (hit.collider != null)
                {
                    d.pos.x += Mathf.Sign(mx) * Mathf.Max(0f, hit.distance - Skin);
                    HitWall(d);
                }
                else d.pos.x += mx;
            }
            if (movedX || ++d.supportTick >= 8)
            {
                d.supportTick = 0;
                float my = d.vel.y * dt;
                bool down = my <= 0f;
                var vh = RaycastMotor2D.CastDebrisBox(d.pos, r, down ? Vector2.down : Vector2.up, Mathf.Abs(my) + Skin, d.solid);
                if (vh.collider != null)
                {
                    d.pos.y += (down ? -1f : 1f) * Mathf.Max(0f, vh.distance - Skin);
                    if (down) Land(d, s);
                    else d.vel.y = -d.vel.y * .3f;
                }
                else d.pos.y += my;
            }
            else { d.vel.y = 0f; d.grounded = true; }
        }

        if (d.grounded)
        {
            d.vel.x *= Mathf.Exp(-(d.round ? s.rollFriction : s.slideFriction) * dt);
            if (d.round && Mathf.Abs(d.vel.x) > .25f)
                d.w = Mathf.Lerp(d.w, -d.vel.x / Mathf.Max(r, .08f), 1f - Mathf.Exp(-10f * dt));
            else
            {
                // 가장 납작한 면이 바닥과 나란해지는 각도로 눕힌다.
                float target = RestTarget(d);
                d.w += ((target - d.ang) * 70f - d.w * 13f) * dt;
            }
            if (Mathf.Abs(d.vel.x) < .08f && Mathf.Abs(d.w) < .25f) d.restT += dt; else d.restT = 0f;
        }
        else
        {
            d.w *= Mathf.Exp(-.15f * dt);
            d.restT = 0f;
        }
        d.ang += d.w * dt;
        // 판정은 회전하지 않는 작은 상자라, 바닥에 닿아 있을 땐 그림의 실제 가장 낮은 점이 바닥에 닿게 그림만 올리거나 내린다.
        float yTarget = d.grounded ? -r - MinRotY(d) : 0f;
        d.yOff += (yTarget - d.yOff) * (1f - Mathf.Exp(-(d.grounded ? 22f : 8f) * dt));

        if (d.grounded && d.restT > .25f)
        {
            d.ang = RestTarget(d);
            d.yOff = -r - MinRotY(d);
            d.vel = Vector2.zero;
            d.w = 0f;
            d.sleeping = true;
            d.presented = false;
            d.supportTick = 0;
        }
    }

    private static void Land(Debris d, EnemyDebrisSettingsSO s)
    {
        if (d.vel.y < -s.bounceMinSpeed)
        {
            d.vel.y = -d.vel.y * s.bounce;
            d.vel.x *= .72f;
            d.w = d.w * .55f + (Random.value - .5f) * Mathf.Min(14f, Mathf.Abs(d.vel.y) * 1.6f);
        }
        else { d.vel.y = 0f; d.grounded = true; }
    }

    private static void HitWall(Debris d)
    {
        d.vel.x = -d.vel.x * .45f;
        d.w *= .7f;
    }

    // 잠든 조각: 이동 질의 없이 시간만 센다. 가끔 받침이 사라졌는지(지형 전환·움직이는 발판) 확인하고 깨운다.
    private void Sleep(Debris d, float dt)
    {
        d.restT += dt;
        if (++d.supportTick < 8) return;
        d.supportTick = 0;
        var hit = RaycastMotor2D.CastDebrisBox(d.pos, d.half, Vector2.down, Skin * 4f, d.solid);
        if (hit.collider != null) return;
        d.sleeping = false;
        d.grounded = false;
        d.restT = 0f;
    }

    private static float RestTarget(Debris d)
    {
        float b = -d.restAng;
        float k = Mathf.Round((d.ang - b) / Mathf.PI);
        return b + k * Mathf.PI;
    }

    private static float MinRotY(Debris d)
    {
        float c = Mathf.Cos(d.ang), sn = Mathf.Sin(d.ang), m = float.PositiveInfinity;
        var hull = d.piece.hull;
        for (int i = 0; i < hull.Length; i++)
        {
            float x = hull[i].x * d.sx, y = hull[i].y * d.sy;
            float v = x * sn + y * c;
            if (v < m) m = v;
        }
        return float.IsInfinity(m) ? -d.half : m;
    }

    // 가장 얇게 눕는 변: 그 변이 바닥과 나란해지는 각(라디안)과 그때 높이·너비
    private static void RestInfo(Vector2[] hull, float sx, float sy, out float angle, out float height, out float width)
    {
        angle = 0f; height = float.PositiveInfinity; width = 0f;
        int n = hull != null ? hull.Length : 0;
        for (int i = 0; i < n; i++)
        {
            Vector2 p = new Vector2(hull[i].x * sx, hull[i].y * sy);
            Vector2 q = new Vector2(hull[(i + 1) % n].x * sx, hull[(i + 1) % n].y * sy);
            Vector2 e = q - p;
            float len = e.magnitude;
            if (len < 1e-6f) continue;
            e /= len;
            Vector2 nrm = new Vector2(-e.y, e.x);
            float lo = float.PositiveInfinity, hi = float.NegativeInfinity, alo = float.PositiveInfinity, ahi = float.NegativeInfinity;
            for (int j = 0; j < n; j++)
            {
                Vector2 v = new Vector2(hull[j].x * sx, hull[j].y * sy);
                float h = Vector2.Dot(v, nrm), a = Vector2.Dot(v, e);
                if (h < lo) lo = h; if (h > hi) hi = h;
                if (a < alo) alo = a; if (a > ahi) ahi = a;
            }
            if (hi - lo < height) { height = hi - lo; width = ahi - alo; angle = Mathf.Atan2(e.y, e.x); }
        }
        if (float.IsInfinity(height)) { height = .1f; width = .1f; }
    }

    private void Release(Debris d)
    {
        var obj = d.obj;
        for (int k = 0; k < obj.renderers.Length; k++) obj.renderers[k].enabled = false;
        obj.ring.enabled = obj.line.enabled = false;
        obj.tr.localScale = Vector3.one;
        free[obj.renderers.Length].Add(obj);
        d.obj = null;
        d.piece = null;
        d.vanishPart = null;
        spareDebris.Push(d);
    }

    // ───────────────────────── 그리기(렌더 프레임)

    private void LateUpdate()
    {
        using var _ = LateMarker.Auto();
        UpdateBurning(Time.deltaTime);
        float sinceStep = Time.time - stepAt;
        float alpha = Mathf.Clamp01(sinceStep / Mathf.Max(stepDt, 1e-5f));
        for (int i = 0; i < active.Count; i++)
        {
            var d = active[i];
            if (d.vanish) { Flicker(d, sinceStep); continue; }
            if (!d.sleeping || !d.presented)
            {
                float t = d.sleeping ? 1f : alpha;
                Vector2 p = Vector2.LerpUnclamped(d.prev, d.pos, t);
                float a = Mathf.LerpUnclamped(d.prevAng, d.ang, t);
                float yo = Mathf.LerpUnclamped(d.prevYOff, d.yOff, t);
                d.obj.tr.SetPositionAndRotation(new Vector3(p.x, p.y + yo, d.z), Quaternion.Euler(0f, 0f, a * Mathf.Rad2Deg));
                if (d.sleeping) d.presented = true;
            }
            ApplyColors(d, false);
        }
    }

    // 튀지 않는 칸: 물리 없이 폭발 중심 바깥으로 조금 밀리며 돌고, 커지면서(×1.25) 밝게 타다(×1.8 → 1) 사라진다.
    private void UpdateBurning(float dt)
    {
        if (burning.Count == 0) return;
        bool removed = false;
        for (int i = 0; i < burning.Count; i++)
        {
            var d = burning[i];
            d.age += dt;
            float k = d.age / Mathf.Max(d.set.burnTime, 1e-3f);
            if (k >= 1f) { Release(d); burning[i] = null; removed = true; continue; }
            d.pos += d.vel * dt;
            d.ang += d.w * dt;
            float grow = 1f + k * .25f;
            d.obj.tr.SetPositionAndRotation(new Vector3(d.pos.x, d.pos.y, d.z), Quaternion.Euler(0f, 0f, d.ang * Mathf.Rad2Deg));
            d.obj.tr.localScale = new Vector3(d.sx * grow, d.sy * grow, 1f);
            BurnColors(d, k);
        }
        if (removed) burning.RemoveAll(x => x == null);
    }

    private void BurnColors(Debris d, float k)
    {
        float a = Mathf.Pow(1f - Mathf.Clamp01(k), 1.5f);
        float bright = 1.8f - .8f * k;
        var parts = d.piece.parts;
        for (int n = 0; n < d.partCount; n++)
        {
            var part = parts[d.partIndex[n]];
            var r = d.obj.renderers[n];
            if (part.additive)
            {
                block.SetColor(EmissionColorId, (part.hot * (bright * a)).gamma);
                block.SetFloat(IntensityId, 1f);
                r.SetPropertyBlock(block);
            }
            else
            {
                Color c = part.hot * bright;
                c.a = part.hot.a * a;
                r.color = c;
            }
        }
        if (!d.border) return;
        d.obj.ring.color = new Color(1f, 1f, 1f, a);
        if (d.lineOn)
        {
            Color c = d.piece.lineHot * bright;
            lineBlock.SetVector(ColorId, new Vector4(c.r, c.g, c.b, a));
            d.obj.line.SetPropertyBlock(lineBlock);
        }
    }

    private void Flicker(Debris d, float sinceStep)
    {
        float age = d.age + Mathf.Max(0f, sinceStep);
        float k = Mathf.Clamp01(1f - age / .18f);
        bool on = k > 0f && ((int)(age / .03f) & 1) == 0;
        var r = d.obj.renderers[0];
        r.enabled = on;
        if (!on) return;
        var part = d.vanishPart;
        if (part.additive)
        {
            block.SetColor(EmissionColorId, (part.hot * k).gamma);
            block.SetFloat(IntensityId, 1f);
            r.SetPropertyBlock(block);
        }
        else { var c = part.hot; c.a *= k; r.color = c; }
    }

    // 식음: 처음 과열 섬광 → 뜨거운 색에서 식은 색으로(시간 상수 = 식는 시간 × 0.45) → 다 식으면 블록을 떼고 (원본 재질, 식은 색)별
    // 공유 재질로 그린다(SRP 배치, 갱신 없음) → 사라지기 darkTime초 전부터 블록으로 다시 어두워짐 → lifeTime초에 투명해지며 사라짐.
    private void ApplyColors(Debris d, bool force)
    {
        var s = d.set;
        bool fading = d.fade > 0f;
        bool darkening = s.darkTime > 0f && d.age >= DarkStart(s);
        if (d.cold && !fading && !darkening && !force) return;
        float coolT = s.coolTime * d.coolScale * .45f;
        bool cooled = d.cold || d.age >= coolT * ColdLog;
        float heat = cooled ? 0f : Mathf.Exp(-d.age / coolT);
        float shade = Shade(s, d.age);
        // 식은 색 그대로인 구간(다 식음 ~ 어두워지기 전): 공유 재질. 공유 재질 위에 블록을 얹으면 블록 값이 이긴다.
        bool settled = cooled && !darkening && !fading;
        bool flash = d.age < s.flashTime;
        if (!force && !fading && !settled && !flash && Mathf.Abs(heat - d.lastHeat) < HeatStep && Mathf.Abs(shade - d.lastShade) < HeatStep) return;
        d.lastHeat = heat;
        d.lastShade = shade;
        float boost = flash ? s.flashBoost : 1f;
        float alive = 1f - Mathf.Clamp01(d.fade);
        // 발광색·발광선 색은 선형이라 선형 배율, Sprite 색(불투명 부품)은 화면 밝기 배율을 그대로 곱한다.
        float shadeLin = Mathf.GammaToLinearSpace(shade);
        var parts = d.piece.parts;
        for (int k = 0; k < d.partCount; k++)
        {
            var part = parts[d.partIndex[k]];
            var r = d.obj.renderers[k];
            if (part.additive)
            {
                if (settled)
                {
                    r.SetPropertyBlock(null);
                    var dead = DeadMaterialFor(part, part.dead);
                    if (dead != null) r.sharedMaterial = dead;
                    continue;
                }
                Color c = Rgb(Color.Lerp(part.dead, part.hot, heat), boost * alive * shadeLin);
                block.SetColor(EmissionColorId, c.gamma);   // 블록 SetColor는 감마 → 선형으로 바꿔 넣는다
                block.SetFloat(IntensityId, 1f);
                r.SetPropertyBlock(block);
            }
            else
            {
                Color c = Rgb(Color.Lerp(part.dead, part.hot, heat), shade);
                c.a = part.hot.a * alive;
                r.color = c;
            }
        }
        if (d.border)
        {
            d.obj.ring.color = new Color(1f, 1f, 1f, alive);
            if (d.lineOn)
            {
                var lr = d.obj.line;
                if (settled)
                {
                    lr.SetPropertyBlock(null);
                    var dead = LineDeadMaterialFor(s.borderLineMaterial, d.piece.lineDead);
                    if (dead != null) lr.sharedMaterial = dead;
                }
                else
                {
                    // 알파 혼합이라 사라질 때는 어두워지지 않고 투명해진다.
                    Color c = Rgb(Color.Lerp(d.piece.lineDead, d.piece.lineHot, heat), boost * shadeLin);
                    lineBlock.SetVector(ColorId, new Vector4(c.r, c.g, c.b, alive));
                    lr.SetPropertyBlock(lineBlock);
                }
            }
        }
        if (settled) d.cold = true;
    }
}
