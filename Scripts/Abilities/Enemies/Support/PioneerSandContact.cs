using System.Collections.Generic;
using UnityEngine;

// 파이오니어 몸이 바닥선과 닿은(가로지른) 길이만큼 바닥에서 모래가 솟는다(2026-11-30 5차 사용자 요청 — 영상 49~64초·92~100초 땅속 습격).
// 사용자 설명: 원래 게임에서는 모래가 밑에서 폭발하는 효과를 1칸 간격으로 촘촘히 심어 두고, 패턴 때 몸이 물리적으로 닿은 칸에서만 터지게 해
//   "진짜 닿은 면적만큼" 모래가 나오게 했다(같은 방식일 필요는 없고 원하는 결과를 알려 준 참고 사항).
// 여기서는 칸마다 효과 개체를 두지 않고, 리그가 자세를 맞춘 뒤(LateUpdate 250 다음) 그림 자세의 차체 외곽 다각형 + 드릴 원뿔이
//   바닥선(조금 아래)과 겹치는 가로 구간을 구해, 그 구간의 1칸 칸마다 입자를 직접 뿜는다.
//   처음 닿은 칸은 크게 터지고, 계속 닿아 있는 칸은 작게 이어 뿜는다 — 몸이 땅을 뚫고 나오거나 파고드는 동안 닿은 길이를 따라 모래 벽이 선다.
// 물리 질의는 쓰지 않는다(바닥선은 패턴이 모터 질의로 정해 넘겨준다). 전역 난수 대신 자체 난수를 쓴다.
[DefaultExecutionOrder(260)]
public sealed class PioneerSandContact : MonoBehaviour
{
    [SerializeField] private PioneerRig rig;
    [Tooltip("모래알(주황 발광 줄)·흙덩이·모래 먼지·불씨. 월드 공간에서 위치·속도를 직접 정해 뿜는다(Emit).")]
    [SerializeField] private ParticleSystem grains;
    [SerializeField] private ParticleSystem clods;
    [SerializeField] private ParticleSystem plume;
    [SerializeField] private ParticleSystem embers;
    [Tooltip("모래를 심은 칸 간격(칸). 사용자가 원래 게임에서 1칸 간격으로 심은 것과 같다.")]
    [SerializeField, Min(.25f)] private float cellSize = 1f;
    [Tooltip("바닥선보다 이만큼(칸) 아래를 지나는 부분만 '닿음'으로 본다(바닥에 그냥 서 있는 몸은 모래를 뿜지 않는다).")]
    [SerializeField, Min(0f)] private float contactDepth = .15f;
    [Tooltip("드릴 원뿔 밑동 반지름(칸).")]
    [SerializeField, Min(.1f)] private float drillBaseRadius = 1.15f;
    [Tooltip("이 시간(초) 넘게 닿지 않았던 칸은 '처음 닿음'으로 크게 터진다.")]
    [SerializeField, Min(.05f)] private float refreshTime = .35f;
    [Tooltip("계속 닿아 있는 칸은 이 간격(초)마다 작게 이어 뿜는다.")]
    [SerializeField, Min(.02f)] private float sustainInterval = .07f;
    [Header("입자 수(x = 처음 닿을 때, y = 계속 닿을 때)")]
    [SerializeField] private Vector2 grainCount = new(14f, 5f);
    [SerializeField] private Vector2 clodCount = new(4f, 1.2f);
    [SerializeField] private Vector2 plumeCount = new(2f, .4f);
    [SerializeField] private Vector2 emberCount = new(2f, .5f);
    [Header("위로 솟는 속도(칸/초)와 퍼짐 각도(도, 수직 기준)")]
    [SerializeField] private Vector2 grainSpeed = new(7f, 13f);
    [SerializeField] private Vector2 clodSpeed = new(4f, 10f);
    [SerializeField] private Vector2 plumeSpeed = new(1f, 3.5f);
    [SerializeField] private Vector2 emberSpeed = new(5f, 11f);
    [SerializeField] private float grainSpread = 12f;
    [SerializeField] private float clodSpread = 26f;
    [SerializeField] private float plumeSpread = 35f;
    [Tooltip("보스가 움직이는 반대쪽으로 모래가 쏠리는 정도(보스 가로 속도 × 이 값).")]
    [SerializeField] private float trailingKick = .12f;

    private static readonly System.Comparison<Vector2> ByStart = (a, b) => a.x.CompareTo(b.x);
    private readonly Dictionary<int, float> lastEmit = new();
    private readonly List<Vector2> spans = new(4);
    private readonly Vector2[] hullBuffer = new Vector2[48];
    private readonly Vector2[] drillTriangle = new Vector2[3];
    private EnemyController controller;
    private FixedMotionBody motionBody;
    private float grainAcc, clodAcc, plumeAcc, emberAcc;
    private uint seed = 0x9E3779B9u;

    /// <summary>켜져 있는 동안만 닿은 칸에서 모래를 뿜는다. 패턴이 켜고 끈다.</summary>
    public bool Active { get; private set; }
    /// <summary>바닥선(월드 y). 패턴이 모터 질의로 정한 값을 매 프레임 넘겨준다.</summary>
    public float GroundY { get; set; }
    /// <summary>세기 배율(입자 수 × 값, 솟는 속도 × √값). 패턴 단계마다 다르게 준다.</summary>
    public float Strength { get; set; } = 1f;
    // 검증용: 뿜은 칸 수(누적)와 지금·최대 닿은 길이(칸)
    public int CellBursts { get; private set; }
    public float LastSpanLength { get; private set; }
    public float PeakSpanLength { get; private set; }
    public float LastSpanMin { get; private set; }
    public float LastSpanMax { get; private set; }

    private void Awake()
    {
        if (rig == null) rig = GetComponentInParent<PioneerRig>();
        controller = GetComponentInParent<EnemyController>();
        seed ^= (uint)GetInstanceID();
    }

    private void OnDisable()
    {
        Active = false;
        lastEmit.Clear();
    }

    public void Begin(float groundY, float strength = 1f)
    {
        GroundY = groundY;
        Strength = strength;
        if (!Active) lastEmit.Clear();
        Active = true;
    }

    public void End() => Active = false;

    public void ResetStats()
    {
        CellBursts = 0;
        LastSpanLength = PeakSpanLength = 0f;
    }

    private void LateUpdate()
    {
        if (!Active || rig == null) return;
        float line = GroundY - contactDepth;
        CollectSpans(line);
        float total = 0f;
        foreach (var span in spans) total += span.y - span.x;
        LastSpanLength = total;
        PeakSpanLength = Mathf.Max(PeakSpanLength, total);
        if (spans.Count == 0) return;
        LastSpanMin = spans[0].x;
        LastSpanMax = spans[spans.Count - 1].y;
        // 화면 보간(FixedMotionBody)이 렌더 때 루트를 옮긴 만큼 뿜는 자리도 옮긴다(그림과 모래가 어긋나지 않게).
        if (motionBody == null && controller != null) motionBody = controller.GetComponent<FixedMotionBody>();
        Vector3 shift = motionBody != null && motionBody.isActiveAndEnabled ? motionBody.PresentationPosition - motionBody.transform.position : Vector3.zero;
        float now = Time.time;
        float kick = controller != null ? -controller.Velocity.x * trailingKick : 0f;
        float strength = Mathf.Max(0f, Strength);
        foreach (var span in spans)
        {
            int first = Mathf.FloorToInt(span.x / cellSize), last = Mathf.FloorToInt(span.y / cellSize);
            for (int k = first; k <= last && k - first < 64; k++)
            {
                bool fresh = !lastEmit.TryGetValue(k, out float previous) || now - previous > refreshTime;
                if (!fresh && now - previous < sustainInterval) continue;
                lastEmit[k] = now;
                CellBursts++;
                float cx = (k + .5f) * cellSize + shift.x;
                EmitCell(cx, GroundY + .04f + shift.y, fresh, strength, kick);
            }
        }
        if (lastEmit.Count > 160) Prune(now);
    }

    private void EmitCell(float cx, float y, bool fresh, float strength, float kick)
    {
        float speed = Mathf.Sqrt(Mathf.Max(.1f, strength));
        Burst(grains, ref grainAcc, (fresh ? grainCount.x : grainCount.y) * strength, cx, y, grainSpeed * speed, grainSpread, kick);
        Burst(clods, ref clodAcc, (fresh ? clodCount.x : clodCount.y) * strength, cx, y, clodSpeed * speed, clodSpread, kick);
        Burst(plume, ref plumeAcc, (fresh ? plumeCount.x : plumeCount.y) * strength, cx, y, plumeSpeed, plumeSpread, kick * .5f);
        Burst(embers, ref emberAcc, (fresh ? emberCount.x : emberCount.y) * strength, cx, y, emberSpeed * speed, grainSpread * 1.5f, kick);
    }

    private void Burst(ParticleSystem system, ref float accumulator, float amount, float cx, float y, Vector2 speed, float spread, float kick)
    {
        if (system == null || amount <= 0f) return;
        accumulator += amount;
        int count = Mathf.FloorToInt(accumulator);
        accumulator -= count;
        float z = transform.position.z;
        for (int i = 0; i < count; i++)
        {
            float angle = (90f + (Next01() * 2f - 1f) * spread) * Mathf.Deg2Rad;
            float v = Mathf.Lerp(speed.x, speed.y, Next01());
            var p = new ParticleSystem.EmitParams
            {
                position = new Vector3(cx + (Next01() - .5f) * cellSize * .9f, y, z),
                velocity = new Vector3(Mathf.Cos(angle) * v + kick, Mathf.Sin(angle) * v, 0f)
            };
            system.Emit(p, 1);
        }
    }

    // 차체 외곽 다각형과 드릴 원뿔(밑동 양 끝 + 끝)이 수평선 line을 가로지르는 가로 구간을 모아 합친다.
    private void CollectSpans(float line)
    {
        spans.Clear();
        int count = rig.HullWorldNonAlloc(hullBuffer);
        AddPolygonSpan(hullBuffer, count, line);
        Vector2 tip = rig.DrillTipWorld, root = rig.DrillBaseWorld, axis = rig.DrillDirectionWorld;
        var side = new Vector2(-axis.y, axis.x) * drillBaseRadius;
        drillTriangle[0] = root + side;
        drillTriangle[1] = tip;
        drillTriangle[2] = root - side;
        AddPolygonSpan(drillTriangle, 3, line);
        if (spans.Count < 2) return;
        spans.Sort(ByStart);
        for (int i = spans.Count - 1; i > 0; i--)
        {
            if (spans[i].x - spans[i - 1].y > cellSize * .5f) continue;
            spans[i - 1] = new Vector2(spans[i - 1].x, Mathf.Max(spans[i - 1].y, spans[i].y));
            spans.RemoveAt(i);
        }
    }

    private void AddPolygonSpan(Vector2[] points, int count, float line)
    {
        float min = float.PositiveInfinity, max = float.NegativeInfinity;
        int hits = 0;
        for (int i = 0; i < count; i++)
        {
            Vector2 a = points[i], b = points[(i + 1) % count];
            float da = a.y - line, db = b.y - line;
            if (da < 0f == db < 0f) continue;
            float x = a.x + (b.x - a.x) * (da / (da - db));
            min = Mathf.Min(min, x);
            max = Mathf.Max(max, x);
            hits++;
        }
        if (hits >= 2 && max > min) spans.Add(new Vector2(min, max));
    }

    private readonly List<int> stale = new List<int>();
    private void Prune(float now)
    {
        stale.Clear();
        foreach (var pair in lastEmit) if (now - pair.Value > 1f) stale.Add(pair.Key);
        foreach (int key in stale) lastEmit.Remove(key);
    }

    // xorshift32 — 전역 Random을 건드리지 않는다.
    private float Next01()
    {
        seed ^= seed << 13;
        seed ^= seed >> 17;
        seed ^= seed << 5;
        return (seed & 0xFFFFFF) / 16777216f;
    }
}
