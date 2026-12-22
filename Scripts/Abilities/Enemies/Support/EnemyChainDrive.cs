using System;
using System.Collections.Generic;
using UnityEngine;

// 구동 톱니 하나와 다른 톱니들을 감는 롤러 체인 고리를 매 프레임 풀어 고리 Sprite를 놓는다(2026-12-20, Supervisor 기계 외형의 연결 사슬).
// 사용자 검수: 원본 LinkLine처럼 칼날 그룹 가운데와 코어를 잇고, 가운데 톱니에 맞물려 돌아가야 한다. 비슷한 기구의 적에도 쓴다.
// - 계산은 상자(box) 좌표에서 한다. 상자는 톱니들의 공통 조상(보통 Model) 바로 아래 자식이고, 배율로 단위를 맞춘다(Supervisor = 0.5 → 월드 칸).
//   톱니 가운데 자리는 계층의 로컬 값만으로 옮겨서 Model 배율 0(파괴 Clip 끝)·좌우 반전에도 안전하다.
// - 고리 = 두 톱니의 외접선 두 줄 + 두 호. 롤러는 구동 톱니 이 사이에 고정되고(톱니가 돌면 롤러가 함께 돈다),
//   곧은 줄은 남는 길이를 고르게 나눈다. 롤러 수는 짝수(바깥 판·안쪽 판이 번갈아 맞물림)다. 거리가 바뀌면 곧은 줄이 늘었다 줄어들다가
//   목표와 1.5칸 넘게 어긋나면 가장 가까운 짝수로 바꾸고, 움직임이 멈추면 가장 가까운 짝수로 맞춘다.
// - 감기는 톱니의 각도는 호 위 롤러에서 구한다(언제나 맞물림). 톱니 그림이 이전 프레임에서 가장 덜 돌아가는 같은 자리를 고른다.
// - 고리 Sprite는 Prefab에 미리 만든 풀(바깥 판·안쪽 판)을 쓴다. 실행 중에 만들지 않아 등장 연출·대비 선·풀링이 그대로 다룬다.
// - 두 톱니가 너무 가깝거나(겹침) 보임 기준 Renderer가 꺼지면(순간이동) 그 고리를 숨긴다. 숨은 동안에도 톱니는 계속 돈다.
// - 실행 순서 260: 자세를 정하는 Animator·Rig(250) 뒤, 대비 선(EnemyOutlineStroke 300) 앞.
[DefaultExecutionOrder(260)]
[DisallowMultipleComponent]
public sealed class EnemyChainDrive : MonoBehaviour
{
    [Serializable]
    public sealed class Belt
    {
        [Tooltip("감기는 톱니 가운데(회전 중심)")]
        public Transform driven;
        [Tooltip("감기는 톱니와 함께 도는 그림(자식 실루엣은 따라 돈다)")]
        public Transform[] drivenGears = Array.Empty<Transform>();
        [Tooltip("바깥 판 고리 풀(상자의 자식)")]
        public SpriteRenderer[] outer = Array.Empty<SpriteRenderer>();
        [Tooltip("안쪽 판 고리 풀(상자의 자식)")]
        public SpriteRenderer[] inner = Array.Empty<SpriteRenderer>();

        [NonSerialized] public int rollers;
        [NonSerialized] public float lastTarget, stableTime, drivenAngle;
        [NonSerialized] public bool drivenInit, shown = true;
        [NonSerialized] public Transform[][] drivenPaths;
        // 마지막으로 푼 롤러 자리(상자 좌표, 앞의 rollers개). 고리 k는 롤러 k와 k+1 사이에 놓인다(마지막은 0과 이어짐).
        [NonSerialized] public Vector2[] points = Array.Empty<Vector2>();
        // 고리마다 함께 켜고 끄는 자식 Renderer(실루엣). 대비 선(이름 '__')은 EnemyOutlineStroke가 원본을 따라 다룬다.
        [NonSerialized] public SpriteRenderer[][] outerParts, innerParts;
    }

    // 한 고리의 풀린 모양(상자 좌표). 롤러 좌표 l: [0, uA) 구동 톱니 호 → 곧은 줄 1(구동 → 감김) → 감기는 톱니 호 → 곧은 줄 2.
    private struct Loop
    {
        public Vector2 cA, cB, ta1, tb1, tb2, ta2;
        public float rA, rB, thA2, thB1, uA, uB, uS, stepA, stepB;

        public Vector2 At(float l)
        {
            if (l < uA)
            {
                float th = thA2 - l * stepA;
                return cA + new Vector2(Mathf.Cos(th), Mathf.Sin(th)) * rA;
            }
            l -= uA;
            if (l < uS) return Vector2.Lerp(ta1, tb1, l / uS);
            l -= uS;
            if (l < uB)
            {
                float th = thB1 - l * stepB;
                return cB + new Vector2(Mathf.Cos(th), Mathf.Sin(th)) * rB;
            }
            return Vector2.Lerp(tb2, ta2, Mathf.Clamp01((l - uB) / uS));
        }
    }

    [Tooltip("계산 상자. 톱니들의 공통 조상 바로 아래 자식이어야 한다(고리 Sprite도 이 자식).")]
    [SerializeField] private Transform box;
    [Tooltip("구동 톱니 가운데(회전 중심)")]
    [SerializeField] private Transform driver;
    [Tooltip("구동 톱니와 함께 도는 그림")]
    [SerializeField] private Transform[] driverGears = Array.Empty<Transform>();
    [SerializeField] private Belt[] belts = Array.Empty<Belt>();

    [Header("Geometry (상자 단위)")]
    [Tooltip("롤러 사이 거리(고리 한 칸)")]
    [SerializeField, Min(.01f)] private float pitch = .19314f;
    [Tooltip("구동 톱니 위 체인 중심 반지름 = pitch / (2 sin(π / 톱니 수))")]
    [SerializeField, Min(.01f)] private float driverRadius = .495f;
    [SerializeField, Min(4)] private int driverTeeth = 16;
    [SerializeField, Min(.01f)] private float drivenRadius = .25235f;
    [SerializeField, Min(3)] private int drivenTeeth = 8;
    [Tooltip("두 톱니 체인 원 사이에 이만큼 틈이 없으면 고리를 숨긴다")]
    [SerializeField, Min(0f)] private float minGap = .08f;

    [Header("Motion")]
    [Tooltip("체인 속도(롤러/초). 양수면 구동 톱니가 시계 방향으로 돈다(상자 기준).")]
    [SerializeField] private float speed = 10f;
    [Tooltip("꺼지면 고리를 숨기는 Renderer(순간이동 등). 비우면 언제나 보인다.")]
    [SerializeField] private Renderer visibilitySource;

    private const float Hysteresis = 1.5f;
    private const float SettleTime = .25f;
    private Transform common;
    private Transform[][] driverPaths;
    private float driveAngle;
    private bool ready;

    public float Speed { get => speed; set => speed = value; }
    public IReadOnlyList<Belt> Belts => belts;
    public float Pitch => pitch;
    public float DriveAngle => driveAngle;
    public Transform Box => box;
    public Transform Driver => driver;
    public float DriverRadius => driverRadius;
    public float DrivenRadius => drivenRadius;
    public int DriverTeeth => driverTeeth;
    public int DrivenTeeth => drivenTeeth;
    public float MinGap => minGap;
    // 검증용: 마지막으로 놓은 롤러 수(숨김이면 0)
    public int RollerCount(int belt) => belt >= 0 && belt < belts.Length && belts[belt].shown ? belts[belt].rollers : 0;

    private void Awake() => Prepare();

    private void OnEnable()
    {
        foreach (var belt in belts)
        {
            belt.rollers = 0;
            belt.drivenInit = false;
            belt.stableTime = 0f;
        }
    }

    private bool Prepare()
    {
        if (ready) return true;
        if (box == null || driver == null || box.parent == null) return false;
        common = box.parent;
        if (!driver.IsChildOf(common)) return false;
        driverPaths = new Transform[driverGears.Length][];
        for (int i = 0; i < driverGears.Length; i++) driverPaths[i] = PathFrom(driverGears[i]);
        foreach (var belt in belts)
        {
            belt.drivenPaths = new Transform[belt.drivenGears.Length][];
            for (int i = 0; i < belt.drivenGears.Length; i++) belt.drivenPaths[i] = PathFrom(belt.drivenGears[i]);
            belt.points = new Vector2[belt.outer.Length + belt.inner.Length];
            belt.outerParts = Companions(belt.outer);
            belt.innerParts = Companions(belt.inner);
        }
        ready = true;
        return true;
    }

    private static SpriteRenderer[][] Companions(SpriteRenderer[] pool)
    {
        var result = new SpriteRenderer[pool.Length][];
        for (int i = 0; i < pool.Length; i++)
        {
            var list = new List<SpriteRenderer>();
            if (pool[i] != null)
                foreach (var r in pool[i].GetComponentsInChildren<SpriteRenderer>(true))
                    if (r != pool[i] && !r.name.StartsWith("__", StringComparison.Ordinal)) list.Add(r);
            result[i] = list.ToArray();
        }
        return result;
    }

    private static void Show(SpriteRenderer link, SpriteRenderer[] parts, bool shown)
    {
        if (link.enabled != shown) link.enabled = shown;
        foreach (var r in parts)
            if (r != null && r.enabled != shown) r.enabled = shown;
    }

    // 그림의 부모에서 공통 조상 바로 아래까지(아래 → 위)
    private Transform[] PathFrom(Transform gear)
    {
        var list = new List<Transform>();
        if (gear == null) return list.ToArray();
        for (var t = gear.parent; t != null && t != common; t = t.parent) list.Add(t);
        return list.ToArray();
    }

    private void LateUpdate() => Step(Time.deltaTime);

    // 생성 도구·검증용: 지금 자세로 한 번 풀어 놓는다(시간은 흐르지 않는다). Prefab에 쉬는 자세 고리를 남겨 미리보기·파괴 연출 사본이 쓴다.
    public void PoseNow()
    {
        ready = false;
        foreach (var belt in belts) { belt.rollers = 0; belt.drivenInit = false; belt.shown = true; }
        Step(0f);
    }

    private void Step(float dt)
    {
        if (!Prepare()) return;
        float stepA = 2f * Mathf.PI / driverTeeth;
        float stepB = 2f * Mathf.PI / drivenTeeth;
        driveAngle = Mathf.Repeat(driveAngle - speed * stepA * dt, 2f * Mathf.PI);
        for (int i = 0; i < driverGears.Length; i++) SetBoxAngle(driverGears[i], driverPaths[i], driveAngle);

        bool visible = visibilitySource == null || (visibilitySource.enabled && visibilitySource.gameObject.activeInHierarchy);
        Vector2 cA = ToBox(driver);
        foreach (var belt in belts)
        {
            if (belt.driven == null) continue;
            if (!visible || !Solve(belt, cA, ToBox(belt.driven), stepA, stepB, dt))
            {
                Hide(belt);
                belt.drivenAngle -= speed * stepB * dt;
                belt.rollers = 0;
            }
            for (int i = 0; i < belt.drivenGears.Length; i++) SetBoxAngle(belt.drivenGears[i], belt.drivenPaths[i], belt.drivenAngle);
        }
    }

    private bool Solve(Belt belt, Vector2 cA, Vector2 cB, float stepA, float stepB, float dt)
    {
        var loop = new Loop { cA = cA, cB = cB, rA = driverRadius, rB = drivenRadius, stepA = stepA, stepB = stepB };
        Vector2 dv = cB - cA;
        float d = dv.magnitude;
        if (d < loop.rA + loop.rB + minGap) return false;
        Vector2 u = dv / d, up = new(-u.y, u.x);
        float sb = (loop.rA - loop.rB) / d, cb = Mathf.Sqrt(1f - sb * sb), beta = Mathf.Asin(sb);
        Vector2 n1 = u * sb + up * cb, n2 = u * sb - up * cb;
        loop.ta1 = cA + loop.rA * n1; loop.tb1 = cB + loop.rB * n1;
        loop.tb2 = cB + loop.rB * n2; loop.ta2 = cA + loop.rA * n2;
        loop.uA = (Mathf.PI + 2f * beta) / stepA;
        loop.uB = (Mathf.PI - 2f * beta) / stepB;
        float target = 2f * d * cb / pitch + loop.uA + loop.uB;

        int best = 2 * Mathf.RoundToInt(target * .5f);
        int n = belt.rollers;
        if (Mathf.Abs(target - belt.lastTarget) < .01f) belt.stableTime += dt;
        else belt.stableTime = 0f;
        belt.lastTarget = target;
        if (n <= 0 || Mathf.Abs(n - target) > Hysteresis || (belt.stableTime >= SettleTime && n != best)) n = best;
        while (n - loop.uA - loop.uB < 1f) n += 2;
        int capacity = 2 * Mathf.Min(belt.outer.Length, belt.inner.Length);
        if (n > capacity) n = capacity;
        if (n < 4 || n - loop.uA - loop.uB < .5f) return false;
        belt.rollers = n;
        loop.uS = (n - loop.uA - loop.uB) * .5f;
        loop.thA2 = Mathf.Atan2(n2.y, n2.x);
        loop.thB1 = Mathf.Atan2(n1.y, n1.x);

        // 구동 톱니 이 사이 = 롤러 자리. 짝수 단위로 줄여도 롤러 번호의 홀짝(바깥·안쪽 판)은 그대로다.
        float lambda = Mathf.Repeat((loop.thA2 - driveAngle) / stepA, 2f);
        int i0 = -Mathf.FloorToInt(lambda);
        float l0 = lambda + i0;
        var points = belt.points;
        for (int k = 0; k < n; k++) points[k] = loop.At(l0 + k);

        // 감기는 톱니: 호 위 롤러가 이 사이에 오게. 이전 각도에서 가장 덜 돌아가는 같은 자리(한 칸 = stepB)를 고른다.
        float hub = loop.thB1 - (lambda - loop.uA - loop.uS) * stepB;
        if (belt.drivenInit) hub += stepB * Mathf.Round((belt.drivenAngle - hub) / stepB);
        belt.drivenAngle = hub;
        belt.drivenInit = true;

        int no = 0, ni = 0;
        for (int k = 0; k < n; k++)
        {
            bool isOuter = ((i0 + k) & 1) == 0;
            int index = isOuter ? no++ : ni++;
            var link = isOuter ? belt.outer[index] : belt.inner[index];
            if (link == null) continue;
            Vector2 p0 = points[k], p1 = points[k + 1 < n ? k + 1 : 0];
            Vector2 c = (p0 + p1) * .5f, dir = p1 - p0;
            var t = link.transform;
            t.localPosition = new Vector3(c.x, c.y, 0f);
            t.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg);
            Show(link, (isOuter ? belt.outerParts : belt.innerParts)[index], true);
        }
        Hide(belt.outer, belt.outerParts, no);
        Hide(belt.inner, belt.innerParts, ni);
        belt.shown = true;
        return true;
    }

    private void Hide(Belt belt)
    {
        if (!belt.shown) return;
        Hide(belt.outer, belt.outerParts, 0);
        Hide(belt.inner, belt.innerParts, 0);
        belt.shown = false;
    }

    private static void Hide(SpriteRenderer[] pool, SpriteRenderer[][] parts, int from)
    {
        for (int i = from; i < pool.Length; i++)
            if (pool[i] != null) Show(pool[i], parts[i], false);
    }

    // 공통 조상 아래 Transform의 원점을 상자 좌표로(로컬 값만 — 공통 조상 배율이 0이어도 된다)
    private Vector2 ToBox(Transform t)
    {
        Vector3 p = Vector3.zero;
        for (var x = t; x != null && x != common; x = x.parent)
            p = x.localPosition + x.localRotation * Vector3.Scale(x.localScale, p);
        p = Quaternion.Inverse(box.localRotation) * (p - box.localPosition);
        var s = box.localScale;
        return new Vector2(p.x / s.x, p.y / s.y);
    }

    // 상자 기준 각도(라디안)를 그림의 로컬 회전으로(좌우 반전·중간 회전을 거슬러 간다)
    private void SetBoxAngle(Transform gear, Transform[] path, float angle)
    {
        if (gear == null) return;
        Vector3 w = new(Mathf.Cos(angle), Mathf.Sin(angle), 0f);
        w = box.localRotation * Vector3.Scale(box.localScale, w);
        for (int i = path.Length - 1; i >= 0; i--)
        {
            var node = path[i];
            w = Quaternion.Inverse(node.localRotation) * w;
            var s = node.localScale;
            w = new Vector3(w.x / NonZero(s.x), w.y / NonZero(s.y), 0f);
        }
        gear.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(w.y, w.x) * Mathf.Rad2Deg);
    }

    private static float NonZero(float v) => Mathf.Abs(v) < 1e-6f ? (v < 0f ? -1e-6f : 1e-6f) : v;
}
