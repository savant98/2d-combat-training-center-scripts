using UnityEngine;

// Fencer(펜서) 큰 검의 베기 궤적(초승달 띠, 2026-12-02 사용자 그림). EnemySwingTrail의 호는 회전 중심이 고정된 원호라서,
// 베는 동안 몸이 플레이어 쪽으로 파고드는 Fencer의 칼 길과 맞지 않는다. 이 컴포넌트는 칼끝이 실제로 지난 길을 월드에 남긴다.
// - 기록: 방출하는 동안 프레임마다 손(큰 검 회전축)과 칼끝의 월드 위치(화면용 보간 포즈)를 시간과 함께 남긴다.
// - 그리기: 지금 보이는 시간 구간(꼬리 = duration초 전 또는 방출 시작, 머리 = 지금 또는 방출 끝)을 칼 방향 3도 간격으로 다시 나눠
//   (두 기록 사이는 손 위치를 선형으로, 칼 방향을 각도로, 칼 길이를 선형으로 보간) 띠를 만든다. 프레임이 떨어져도 모양이 같다.
// - 모양: 바깥 가장자리는 칼끝이 지난 길이고, 폭은 머리(칼)에서 0으로 시작해 widestAt에서 가장 넓고 꼬리 끝에서 다시 0이다
//   (양 끝이 뾰족한 초승달). 바깥으로 빛 번짐 띠를 붙인다. 색·밝기는 Enemy/SlashRibbon 셰이더가 정한다.
// - 방출이 끝나면 머리는 멈추고 꼬리가 afterglow초 안에 머리를 따라잡아 사라진다(FencerRig.BeginSwing·EndSwing가 부른다).
// - 입자(선택): 방출하는 동안 칼끝 쪽 날이 새로 휩쓴 띠에 휩쓴 길이만큼 뿌린다(프레임률과 무관).
// 표시 전용이다(판정은 FencerSlashComboAbility가 모터로 한다). 표시 개체는 본체 계층 밖(월드)에 두고 본체가 꺼지면 숨긴다.
// 실행 순서 100: FencerRig(-50)가 자세를 쓰고 FixedMotionPresentation(99)이 이 프레임의 보간 포즈를 계산한 뒤에 읽는다.
[DefaultExecutionOrder(100)]
public sealed class FencerSlashRibbon : MonoBehaviour
{
    [Header("연결")]
    [Tooltip("큰 검 회전 노드(손이 원점, 칼끝 +Y)입니다.")]
    [SerializeField] private Transform blade;
    [SerializeField] private Material material;
    [SerializeField] private int sortingLayerId;
    [SerializeField] private int sortingOrder = 2;

    [Header("모양")]
    [Tooltip("손에서 칼끝까지(칸)입니다. 띠의 바깥 가장자리가 지나는 길입니다.")]
    [SerializeField, Min(.1f)] private float reach = 1.89f;
    [Tooltip("띠가 가장 넓을 때 안쪽 가장자리의 손 기준 거리(칸)입니다.")]
    [SerializeField, Min(0f)] private float inner = .6f;
    [Tooltip("머리(칼)에서 꼬리까지 보이는 시간(초)입니다.")]
    [SerializeField, Min(.02f)] private float duration = .2f;
    [Tooltip("머리(0)에서 꼬리(1) 사이에서 띠가 가장 넓은 자리입니다.")]
    [SerializeField, Range(.05f, .95f)] private float widestAt = .3f;
    [Tooltip("바깥 빛 번짐 띠의 폭(칸, 가장 넓은 자리 기준)입니다.")]
    [SerializeField, Min(0f)] private float glowMargin = .22f;
    [Tooltip("띠를 다시 나누는 칼 방향 간격(도)입니다.")]
    [SerializeField, Min(.5f)] private float degreesPerStep = 3f;

    [Header("입자(선택)")]
    [SerializeField] private ParticleSystem sparks;
    [Tooltip("칼끝이 휩쓴 길이 1칸당 입자 수입니다.")]
    [SerializeField, Min(0f)] private float sparksPerUnit = 3.5f;
    [SerializeField, Min(0f)] private float sparkSpeed = 3.2f;

    private const int Capacity = 256, MaxSteps = 96;
    private static readonly int AlphaId = Shader.PropertyToID("_Alpha");

    private readonly float[] times = new float[Capacity];
    private readonly Vector3[] hands = new Vector3[Capacity];
    private readonly Vector3[] tips = new Vector3[Capacity];
    private int first, count;
    private bool emitting, visible;
    private float emitStart, emitEnd, afterglow = .2f, sparkCarry;
    private Vector3 lastTip;
    private MeshRenderer view;
    private Mesh mesh;
    private MaterialPropertyBlock block;
    private FixedMotionBody body;
    private readonly System.Random random = new System.Random();
    private Vector3[] vertices;
    private Vector2[] uv0, uv1;
    private int[] triangles;

    /// <summary>지금 궤적이 화면에 보이는지.</summary>
    public bool IsVisible => visible && view != null && view.enabled;
    /// <summary>검증용: 지금 띠의 월드 범위(보이지 않으면 크기 0).</summary>
    public Bounds WorldBounds => IsVisible && mesh != null ? mesh.bounds : new Bounds(transform.position, Vector3.zero);
    /// <summary>검증용: 지금 띠를 나눈 칸 수.</summary>
    public int Steps { get; private set; }
    public int SparkCount { get; private set; }

    private void Awake() => block = new MaterialPropertyBlock();

    private void OnEnable() => ResetRibbon();
    private void OnDisable() => ResetRibbon();

    private void OnDestroy()
    {
        if (view != null) Destroy(view.gameObject);
        if (mesh != null) Destroy(mesh);
    }

    private void ResetRibbon()
    {
        emitting = visible = false;
        count = first = 0;
        sparkCarry = 0f;
        if (view != null) view.enabled = false;
    }

    /// <summary>베기 궤적 방출을 시작한다. 꼬리는 이 순간부터 따라온다.</summary>
    public void Begin()
    {
        if (blade == null) return;
        emitting = true;
        count = first = 0;
        emitStart = Time.time;
        lastTip = Present(blade.TransformPoint(new Vector3(0f, reach, 0f)));
        Record(Time.time);
    }

    /// <summary>
    /// 방출을 시작하되 age초 전에 칼이 seedHand → seedTip(월드, 화면 보간 전)에 있었던 것으로 첫 기록을 남긴다.
    /// 칼이 한 프레임에 많이 도는 순간(긴 프레임)에 시작해도 시작 자리부터 지금까지의 궤적을 빠뜨리지 않는다.
    /// </summary>
    public void Begin(Vector3 seedHand, Vector3 seedTip, float age)
    {
        if (blade == null) return;
        emitting = true;
        float now = Time.time;
        emitStart = now - Mathf.Max(0f, age);
        first = 0;
        times[0] = emitStart;
        hands[0] = Present(seedHand);
        tips[0] = Present(seedTip);
        count = 1;
        lastTip = tips[0];
        Record(now);
    }

    /// <summary>방출을 끝낸다. 남은 띠는 그 자리에서 afterglowTime초 안에 꼬리가 머리를 따라잡아 사라진다.</summary>
    public void End(float afterglowTime)
    {
        if (!emitting) return;
        Record(Time.time);
        emitting = false;
        emitEnd = Time.time;
        afterglow = Mathf.Max(.02f, afterglowTime);
    }

    private void LateUpdate()
    {
        if (blade == null || count == 0) { Hide(); return; }
        float now = Time.time;
        float alpha = 1f;
        float head, tail;
        if (emitting)
        {
            Record(now);
            EmitSparks();
            head = now;
            tail = Mathf.Max(emitStart, now - duration);
        }
        else
        {
            float k = (now - emitEnd) / afterglow;
            if (k >= 1f) { count = first = 0; Hide(); return; }
            head = emitEnd;
            tail = Mathf.Lerp(Mathf.Max(emitStart, emitEnd - duration), emitEnd, k);
            alpha = 1f - .4f * k;
        }
        if (!Build(tail, head)) { Hide(); return; }
        EnsureView();
        view.GetPropertyBlock(block);
        block.SetFloat(AlphaId, alpha);
        view.SetPropertyBlock(block);
        view.enabled = true;
        visible = true;
    }

    private void Hide()
    {
        visible = false;
        if (view != null) view.enabled = false;
    }

    private void EnsureView()
    {
        if (view != null) return;
        var go = new GameObject(name + "_SlashRibbon");
        go.layer = gameObject.layer;
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        view = go.AddComponent<MeshRenderer>();
        view.sharedMaterial = material;
        view.sortingLayerID = sortingLayerId;
        view.sortingOrder = sortingOrder;
        view.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        view.receiveShadows = false;
        view.enabled = false;
    }

    // 지금 보이는 구간을 칼 방향 간격으로 나눠 띠 Mesh를 만든다. 너무 짧으면 false.
    // 배열은 가장 많이 나눌 때 크기로 한 번만 만들고 앞부분만 Mesh에 넘긴다(프레임마다 할당하지 않는다).
    private bool Build(float tail, float head)
    {
        if (head - tail < 1e-4f) return false;
        Sample(head, out Vector3 headHand, out _, out _);
        Sample(tail, out Vector3 tailHand, out _, out _);
        float swept = SweptDegrees(tail, head);
        if (swept < 1f && (headHand - tailHand).sqrMagnitude < 1e-4f) return false;
        int steps = Mathf.Clamp(Mathf.CeilToInt(swept / Mathf.Max(.5f, degreesPerStep)), 2, MaxSteps);
        Steps = steps;
        EnsureBuffers();
        int rows = steps + 1, vertexCount = rows * 3;
        float innerRatio = reach > 1e-4f ? Mathf.Clamp01(inner / reach) : 0f;
        for (int j = 0; j < rows; j++)
        {
            float s = j / (float)steps;                     // 0 = 머리, 1 = 꼬리
            Sample(Mathf.Lerp(head, tail, s), out Vector3 hand, out float angle, out float length);
            float radians = angle * Mathf.Deg2Rad;
            Vector3 direction = new Vector3(Mathf.Cos(radians), Mathf.Sin(radians), 0f);
            Vector3 tip = hand + direction * length;
            float shape = Shape(s);
            float width = length * (1f - innerRatio) * shape;
            float glow = glowMargin * shape;
            int i = j * 3;
            vertices[i] = tip - direction * width;
            vertices[i + 1] = tip;
            vertices[i + 2] = tip + direction * glow;
            float u = 1f - s;
            uv0[i] = new Vector2(u, 0f); uv0[i + 1] = new Vector2(u, 1f); uv0[i + 2] = new Vector2(u, 2f);
            var band = new Vector2(width, glow);
            uv1[i] = band; uv1[i + 1] = band; uv1[i + 2] = band;
        }
        // 정점 수가 바뀌면 옛 삼각형이 범위를 벗어나지 않게 먼저 비운다.
        if (mesh.vertexCount != vertexCount) mesh.Clear();
        mesh.SetVertices(vertices, 0, vertexCount);
        mesh.SetUVs(0, uv0, 0, vertexCount);
        mesh.SetUVs(1, uv1, 0, vertexCount);
        mesh.SetTriangles(triangles, 0, steps * 12, 0, true);
        if (view != null)
        {
            var filter = view.GetComponent<MeshFilter>();
            if (filter.sharedMesh != mesh) filter.sharedMesh = mesh;
        }
        return true;
    }

    private void EnsureBuffers()
    {
        if (mesh == null) { mesh = new Mesh { name = "FencerSlashRibbon" }; mesh.MarkDynamic(); }
        if (vertices != null) return;
        int vertexCount = (MaxSteps + 1) * 3;
        vertices = new Vector3[vertexCount];
        uv0 = new Vector2[vertexCount];
        uv1 = new Vector2[vertexCount];
        triangles = new int[MaxSteps * 12];
        for (int j = 0; j < MaxSteps; j++)
        {
            int a = j * 3, b = (j + 1) * 3, t = j * 12;
            // 안쪽 띠(안쪽 가장자리 → 바깥 가장자리)
            triangles[t] = a; triangles[t + 1] = a + 1; triangles[t + 2] = b + 1;
            triangles[t + 3] = a; triangles[t + 4] = b + 1; triangles[t + 5] = b;
            // 빛 번짐 띠(바깥 가장자리 → 번짐 끝)
            triangles[t + 6] = a + 1; triangles[t + 7] = a + 2; triangles[t + 8] = b + 2;
            triangles[t + 9] = a + 1; triangles[t + 10] = b + 2; triangles[t + 11] = b + 1;
        }
    }

    // 머리(0)·꼬리(1)에서 0, widestAt에서 1인 폭 비율(양 끝이 뾰족한 초승달).
    private float Shape(float s)
    {
        if (s <= widestAt) return Mathf.Sin(Mathf.PI * .5f * s / Mathf.Max(1e-4f, widestAt));
        return Mathf.Cos(Mathf.PI * .5f * (s - widestAt) / Mathf.Max(1e-4f, 1f - widestAt));
    }

    // 기록 사이를 보간한 손 위치·칼 방향(도, 월드)·칼 길이(칸, 월드). 기록 범위 밖이면 양 끝 값.
    private void Sample(float time, out Vector3 hand, out float angle, out float length)
    {
        int last = (first + count - 1) % Capacity;
        if (count == 1 || time <= times[first]) { Read(first, out hand, out angle, out length); return; }
        if (time >= times[last]) { Read(last, out hand, out angle, out length); return; }
        for (int i = 1; i < count; i++)
        {
            int b = (first + i) % Capacity;
            if (time > times[b]) continue;
            int a = (first + i - 1) % Capacity;
            float k = Mathf.InverseLerp(times[a], times[b], time);
            Read(a, out Vector3 handA, out float angleA, out float lengthA);
            Read(b, out Vector3 handB, out float angleB, out float lengthB);
            hand = Vector3.Lerp(handA, handB, k);
            angle = angleA + Mathf.DeltaAngle(angleA, angleB) * k;
            length = Mathf.Lerp(lengthA, lengthB, k);
            return;
        }
        Read(last, out hand, out angle, out length);
    }

    private void Read(int index, out Vector3 hand, out float angle, out float length)
    {
        hand = hands[index];
        Vector3 span = tips[index] - hand;
        span.z = 0f;
        length = span.magnitude;
        angle = Mathf.Atan2(span.y, span.x) * Mathf.Rad2Deg;
    }

    // tail ~ head 사이에 칼 방향이 돈 각도의 합(도).
    private float SweptDegrees(float tail, float head)
    {
        float total = 0f;
        Sample(tail, out _, out float previous, out _);
        for (int i = 0; i < count; i++)
        {
            int index = (first + i) % Capacity;
            if (times[index] <= tail) continue;
            if (times[index] >= head) break;
            Read(index, out _, out float angle, out _);
            total += Mathf.Abs(Mathf.DeltaAngle(previous, angle));
            previous = angle;
        }
        Sample(head, out _, out float end, out _);
        return total + Mathf.Abs(Mathf.DeltaAngle(previous, end));
    }

    private void Record(float time)
    {
        Vector3 hand = Present(blade.position);
        Vector3 tip = Present(blade.TransformPoint(new Vector3(0f, reach, 0f)));
        if (count > 0)
        {
            int last = (first + count - 1) % Capacity;
            if (time <= times[last]) { hands[last] = hand; tips[last] = tip; return; }
        }
        // 보이는 구간(duration)보다 오래된 기록은 그 경계를 보간할 하나만 남긴다.
        while (count > 1 && times[(first + 1) % Capacity] <= time - duration - afterglow) { first = (first + 1) % Capacity; count--; }
        if (count == Capacity) { first = (first + 1) % Capacity; count--; }
        int index = (first + count) % Capacity;
        times[index] = time; hands[index] = hand; tips[index] = tip; count++;
    }

    // 이번 프레임에 칼끝 쪽 날(안쪽 inner ~ 칼끝)이 새로 휩쓴 띠에 입자를 고르게 뿌린다(휩쓴 길이당 개수가 일정하다).
    private void EmitSparks()
    {
        if (sparks == null || sparksPerUnit <= 0f || count == 0) return;
        int last = (first + count - 1) % Capacity;
        Vector3 tip = tips[last], hand = hands[last];
        sparkCarry += Vector2.Distance(lastTip, tip) * sparksPerUnit;
        Vector3 previousTip = lastTip;
        lastTip = tip;
        int amount = Mathf.FloorToInt(sparkCarry);
        if (amount <= 0) return;
        sparkCarry -= amount;
        float innerRatio = reach > 1e-4f ? Mathf.Clamp01(inner / reach) : 0f;
        for (int i = 0; i < amount; i++)
        {
            float moment = (float)random.NextDouble(), along = Mathf.Lerp(innerRatio, 1f, (float)random.NextDouble());
            Vector3 edge = Vector3.Lerp(previousTip, tip, moment);
            Vector3 position = Vector3.Lerp(hand, edge, along);
            float angle = (float)random.NextDouble() * Mathf.PI * 2f, speed = sparkSpeed * Mathf.Sqrt((float)random.NextDouble());
            sparks.Emit(new ParticleSystem.EmitParams
            {
                position = position,
                velocity = new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0f) * speed,
                applyShapeToPosition = false,
            }, 1);
            SparkCount++;
        }
    }

    // 실제 Transform 기준 월드 위치를 이 프레임의 화면용 보간 포즈로 옮긴다(본체에 FixedMotionBody가 없으면 그대로). EnemySwingTrail과 같은 방식.
    private Vector3 Present(Vector3 world)
    {
        if (!HasBody()) return world;
        Quaternion turn = body.PresentationRotation * Quaternion.Inverse(body.transform.rotation);
        return turn * (world - body.transform.position) + body.PresentationPosition;
    }

    private bool HasBody()
    {
        if (body == null) body = GetComponentInParent<FixedMotionBody>();
        return body != null && body.isActiveAndEnabled;
    }
}
