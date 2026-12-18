using System;
using System.Collections.Generic;
using UnityEngine;
using Unity.Cinemachine;

// 암전부터 검흔을 하나씩 쌓는다. 발도 후 같은 순서로 화면을 열고, 한 면마다 피해를 한 번씩 준다.
// 플레이어 기어 연출보다 먼저 비배율 시계를 갱신해 검과 검흔의 프레임을 맞춘다.
[DefaultExecutionOrder(105)]
public class SwordFinisherSlash : WorldEntityBase, ISignalSource6D
{
    public const int HitCount = 9;
    public const float HitInterval = .070f;
    // 첫 발도와 원래 클립 샘플링에 쓰는 길이. 검흔 사이 간격은 생성 곡선으로 정한다.
    internal const float First = .082f, Beat = .0625f, Lead = .20f;
    private const int AccelerationPercent = 50;
    private static readonly float[] MarkFractions = BuildMarkFractions();
    internal const float Width = .40f;
    internal const float SwingStart = .745f, Wind = First + Beat * (HitCount - 1);

    [Header("Trail")]
    [SerializeField] private SpriteRenderer trail;
    [SerializeField, Min(0f)] private float padBack = 2f;
    [SerializeField, Min(0f)] private float padFront = 2.5f;
    [SerializeField, Min(0.1f)] private float halfHeight = 2.4f;
    [Tooltip("발도: 선의 머리가 화면 끝에서 끝까지 뻗는 시간(초, 실제 시간).")]
    [SerializeField, Min(0.01f)] private float drawTime = 0.05f;
    [Tooltip("베는 순간 뒤 사라질 때까지(초, 실제 시간). 셰이더의 궤적이 사라지는 시각·마지막 칼자국이 사라지는 시각보다 길어야 한다.")]
    [SerializeField, Min(0.1f)] private float lifeAfterCut = 1.0f;

    [Header("Line")]
    [Tooltip("가르는 선의 기울기(도). 보는 방향으로 올라간다.")]
    [SerializeField, Range(0f, 60f)] private float lineAngle = 15f;
    [Tooltip("선이 화면 가장자리 밖으로 더 나가는 거리(칸). 선 양 끝이 가늘어지는 구간이 화면 밖에 있게 한다.")]
    [SerializeField, Min(0f)] private float lineOverscan = 1.5f;
    [Tooltip("메인 카메라가 없을 때 쓰는 대체 화면의 반폭·반높이(칸, 주인 중심).")]
    [SerializeField] private Vector2 fallbackHalfSize = new Vector2(14f, 8f);

    [Header("Split")]
    [Tooltip("화면 가르기 전체 화면 재질(Hidden/2DCTC/ScreenSplit). 여기서 참조해 빌드에 셰이더가 포함된다.")]
    [SerializeField] private Material splitMaterial;
    [Tooltip("파쇄 직후 화면 조각이 끝까지 벌어지는 시간(초, 실제 시간).")]
    [SerializeField, Min(0.01f)] private float splitOpenTime = 0.09f;
    [Tooltip("벌어진 화면을 유지하는 시간(초, 실제 시간).")]
    [SerializeField, Min(0f)] private float splitHoldTime = 0.14f;
    [Tooltip("두 화면 조각이 돌아오는 시간(초, 실제 시간).")]
    [SerializeField, Min(0.01f)] private float splitCloseTime = 0.23f;
    [Tooltip("다 벌어졌을 때 틈의 반폭·두 조각이 선 방향으로 어긋난 거리·자른 면이 들쭉날쭉한 정도(화면 높이 비율).")]
    [SerializeField, Min(0f)] private float splitGap = 0.032f;
    [SerializeField, Min(0f)] private float splitSlide = 0.13f;
    [SerializeField, Min(0f)] private float splitJag = 0.0025f;

    [Header("Cut")]
    [Tooltip("마지막 발도 후 유리 균열이 시작될 수 있는 최소 시간(초).")]
    [SerializeField, Min(0f)] private float crackDelay = 0.8f;
    [Tooltip("마지막 발도부터 아홉 번째 검흔이 갈라질 때까지(초).")]
    [SerializeField, Min(0f)] private float cutDelay = 1.8f;

    private float SplitDuration => splitOpenTime + splitHoldTime + splitCloseTime;

    [Header("Hit")]
    [Tooltip("판정: 베는 순간 메인 카메라 화면 사각형의 네 변 밖으로 더 닿는 거리(칸). 화면에 걸친 적도 맞는다.")]
    [SerializeField, Min(0f)] private float screenMargin = 0.5f;

    private struct Target
    {
        public EnemyHealth health;
        public Collider2D body;
        public uint lifeVersion;
        public bool struck;
    }

    private readonly List<Target> targets = new();
    private readonly HashSet<HealthBase> seen = new();
    private readonly Collider2D[] overlapResults = new Collider2D[256];
    private SwordFinisherMarks marks;
    private float windup;
    private bool released;
    private SoundOptions opening, shatter, impact;
    private static readonly SoundOptions Silent = new();
    public int MarkCount { get; private set; }
    public int StrikeCount => strikes;
    public float CastTime => clock + windup;
    public float FirstSplit => cutDelay - (HitCount - 1) * HitInterval;
    public float ActorOpacity => MarkCount == 0 || MarkCount == HitCount ? 1f :
        1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(First + Beat * .18f, First + Beat * .94f, CastTime));

    // 시안과 같은 Ease In 진행률(등속 25% + 지수 75%)에서 각 검흔에 도달하는 시각을 한 번만 구한다.
    private static float[] BuildMarkFractions()
    {
        var times = new float[HitCount];
        const double power = AccelerationPercent / 8.0;
        double span = Math.Pow(2.0, power) - 1.0;
        for (int i = 1; i < HitCount - 1; i++)
        {
            double target = (double)i / (HitCount - 1);
            double lo = 0.0, hi = 1.0;
            for (int step = 0; step < 24; step++)
            {
                double t = (lo + hi) * .5;
                double progress = .25 * t + .75 * (Math.Pow(2.0, power * t) - 1.0) / span;
                if (progress < target) lo = t;
                else hi = t;
            }
            times[i] = (float)((lo + hi) * .5);
        }
        times[HitCount - 1] = 1f;
        return times;
    }

    // 첫 검흔부터 실제 Execute까지의 1.2초를 발도음과 칼날 궤적이 공유한다.
    internal float MarkAt(int index) => Mathf.Lerp(First, windup, MarkFractions[index]);
    internal float MarkGap(int index) => MarkAt(index + 1) - MarkAt(index);

    // 발도 후 기존 파쇄가 끝나기 직전까지 암전과 세계 정지를 유지한다.
    private const float ThawDelay = .385f;
    private CinemachineImpulseManager.ImpulseEvent shake;
    private FeedbackDataSO hitFeedback, crackFeedback, impactFeedback;
    private Action<CharacterController2D, Vector2> onHitEnemy;
    private LayerMask damageMask;
    private Vector2 lineDirection = Vector2.right;
    private Rect hitRect;
    private int cinematicGeneration;
    private int facing = 1, beginFrame, rewardedHits = int.MaxValue, rewarded, struck;
    private float lineStart, length, head, clock;
    private int strikes;
    private bool running, drawn, cracked, splitStarted, splitEnded, cut, cancelled;

    public bool IsRunning => running && !isReturning;
    public bool IsDrawn => drawn;
    public bool IsCracked => cracked;
    public bool IsCut => cut;
    public bool IsStrikeComplete => strikes == HitCount;
    public bool WasCancelled => cancelled;
    public bool IsSplitting => splitStarted && !splitEnded;

    public int Facing => facing;
    public float LineAngle => lineAngle;
    public Vector2 LineDirection => lineDirection;    // 선 방향(월드, 길이 1)
    public float LineStart => lineStart;              // 이 개체 자리에서 선 시작점까지(칸, 선 방향 기준, 보통 음수 = 뒤쪽 화면 끝)
    public float Length => length;                    // 선 길이(칸)
    public float Head => head;                        // 선이 그어진 데까지(칸, 시작점 기준)
    public float Clock => clock;                      // 꺼낸 뒤 흐른 실제 시간(초, 일시정지에서 멈춤). 풀로 돌아간 뒤에도 마지막 값을 남긴다
    public float Age => running ? clock : -1f;
    public float DrawTime => drawTime;
    public float SplitOpenEnd => cutDelay + splitOpenTime;
    public float SplitCloseStart => cutDelay + splitOpenTime + splitHoldTime;
    public float SplitGap => splitGap;
    public float SplitSlide => splitSlide;
    public Material SplitMaterial => splitMaterial;
    public float CrackDelay => Mathf.Max(crackDelay, FirstSplit - Lead);
    public float CutDelay => cutDelay;
    public float LifeAfterCut => lifeAfterCut;
    public float ScreenMargin => screenMargin;
    public Rect HitRect => hitRect;                   // 베는 순간 물은 판정 사각형(월드)
    public int TargetCount => targets.Count;          // 판정에 걸린 적 수
    public int StruckCount => struck;                 // 실제로 벤 적 수(막힌 적·쓰러진 적 제외)
    public int RewardedCount => rewarded;             // 게이지 보상을 낸 적 수
    public int RewardedHitLimit => rewardedHits;

    protected override void Awake()
    {
        base.Awake();
        if (trail == null) trail = GetComponentInChildren<SpriteRenderer>(true);
        marks = new SwordFinisherMarks(transform, trail, halfHeight, padBack, padFront);
    }

    public override void OnSpawnedFromPool()
    {
        base.OnSpawnedFromPool();
        ResetState();
    }

    private void ResetState()
    {
        EndSplit();
        targets.Clear();
        seen.Clear();
        hitFeedback = crackFeedback = impactFeedback = null;
        onHitEnemy = null;
        running = drawn = cracked = splitStarted = splitEnded = cut = cancelled = false;
        lineStart = length = head = clock = 0f;
        rewardedHits = int.MaxValue;
        rewarded = struck = strikes = 0;
        hitRect = default;
        marks.Hide();
        MarkCount = 0;
        released = false;
    }

    // 균열과 파쇄 효과는 각 시점에 한 번씩 재생한다. 적별 적중 효과는 피해를 줄 때 재생한다.
    public void SetHit(FeedbackDataSO hitFeedback, FeedbackDataSO crackFeedback, FeedbackDataSO impactFeedback,
        int rewardedHits, Action<CharacterController2D, Vector2> onHitEnemy)
    {
        this.hitFeedback = hitFeedback;
        this.crackFeedback = crackFeedback;
        this.impactFeedback = impactFeedback;
        this.rewardedHits = Mathf.Max(0, rewardedHits);
        this.onHitEnemy = onHitEnemy;
    }

    // 마지막 참격의 기준은 암전 직후의 카메라다. 첫 번째 검흔은 실제 검의 손잡이를 지난다.
    // 보는 방향으로 올라가는 선이 메인 카메라 화면을 끝에서 끝까지 지나도록 시작점·길이를 정한다.
    internal void Begin(int facing, LayerMask damageMask, SwordFinisherWeaponSO skill, Vector2 first, Vector2 held)
    {
        this.facing = facing >= 0 ? 1 : -1;
        this.damageMask = damageMask;
        cinematicGeneration = SwordFinisherCinematic.For(owner)?.Generation ?? -1;
        float radians = lineAngle * Mathf.Deg2Rad;
        lineDirection = new Vector2(this.facing * Mathf.Cos(radians), Mathf.Sin(radians));
        // 각 검흔의 각도와 방향은 자식 궤적에만 적용한다.
        transform.rotation = Quaternion.identity;
        transform.localScale = Vector3.one;

        Rect centerView = ScreenRect(0f);
        transform.position = new Vector3(centerView.center.x, centerView.center.y, transform.position.z);
        var scene = SwordFinisherCinematic.For(owner);
        scene.Promote(GetComponentsInChildren<Renderer>(true));
        scene.Darken(.51f);
        if (FeedbackPlayer.Instance != null) shake = FeedbackPlayer.Instance.BeginHeldShake(1f, OwnerPosition());
        if (shake != null)
        {
            shake.PropagationSpeed = float.PositiveInfinity;
            shake.Envelope.DecayTime = 0f;
            shake.SignalSource = this;
        }
        Vector2 origin = transform.position;
        Rect view = ScreenRect(lineOverscan);
        if (ClipLine(origin, lineDirection, view, out float near, out float far))
        {
            lineStart = near;
            length = Mathf.Max(0.1f, far - near);
        }
        else
        {
            float half = fallbackHalfSize.x / Mathf.Max(0.1f, Mathf.Cos(radians)) + lineOverscan;
            lineStart = -half;
            length = half * 2f;
        }

        head = 0f;
        windup = skill.windupTime;
        clock = -windup;
        beginFrame = Time.frameCount;
        running = true;
        // 아홉 번째 발도는 같은 음원의 전용 실행 피드백이 담당한다.
        opening = Voice(skill.executeFeedback, .54f * 1.02f);
        shatter = Voice(impactFeedback, .23f);
        impact = Voice(hitFeedback, .24f);
        marks.Prepare(centerView, this, first, held);
    }

    // 기존 실행 피드백과 아홉 번째 검흔을 같은 프레임에 맞춘다.
    internal void Release()
    {
        if (!IsRunning || released) return;
        released = true;
        clock = 0f;
        beginFrame = Time.frameCount;
    }

    private static SoundOptions Voice(FeedbackDataSO feedback, float gain) => new()
    {
        clip = feedback != null ? feedback.sound?.clip : null, volume = gain, pitch = 1f,
        minInterval = 0f, maxSimultaneous = HitCount + 1, crowdedVolumeMultiplier = 1f
    };

    // 시안과 같이 프레임 하나가 한 박보다 길면 한 박의 66%만 진행한다.
    // 능력 타이머와 검흔 모두 같은 진행량을 써야 첫 베기와 마지막 발도가 어긋나지 않는다.
    internal float FrameDelta(float dt)
    {
        if (clock < cutDelay && clock + dt >= FirstSplit && dt > HitInterval) return HitInterval * .66f;
        float t = CastTime;
        bool Swinging(float start) => t < start + Beat && t + dt >= start;
        float limit = Swinging(First) || Swinging(windup) ? drawTime : float.PositiveInfinity;
        if (MarkCount < HitCount - 1 && t + dt >= MarkAt(MarkCount))
            limit = Mathf.Min(limit, MarkGap(MarkCount));
        return dt > limit ? limit * .66f : dt;
    }

    float ISignalSource6D.SignalDuration => 0f;

    void ISignalSource6D.GetSignal(float time, out Vector3 offset, out Quaternion rotation)
    {
        float power = .09f * Mathf.Exp(-Mathf.Pow((clock - .027f) / .042f, 2f));
        if (strikes > 0)
        {
            float elapsed = clock - SplitAt(strikes - 1);
            power += (IsStrikeComplete ? .235f : .104f) * Mathf.Exp(-elapsed / (IsStrikeComplete ? .09f : .035f));
        }
        float t = CastTime;
        offset = -power * new Vector3(Mathf.Sin(t * 154f), .56f * Mathf.Cos(t * 111f));
        rotation = Quaternion.identity;
    }

    private void StopShake()
    {
        if (shake == null) return;
        shake.Cancel(CinemachineImpulseManager.Instance.CurrentTime, false);
        shake = null;
    }

    // Player의 공격이 아직 이어지는지(PlayerLaserBeam.IsAttackAlive와 같은 기준). Player가 아닌 주인은 끊김을 보지 않는다.
    private bool IsAttackAlive()
    {
        if (owner == null || !owner.gameObject.activeInHierarchy) return false;
        if (owner is not PlayerController player) return true;
        return player.IsPerformingAttack;
    }

    private void LateUpdate()
    {
        if (!IsRunning) return;
        var cinematic = SwordFinisherCinematic.For(owner);
        bool ownsCinematic = cinematic != null && cinematic.IsRunning && cinematic.Generation == cinematicGeneration;
        if (!IsStrikeComplete && (!IsAttackAlive() || !ownsCinematic))
        {
            cancelled = true;
            ForceReturnToPool();
            return;
        }
        if (IsStrikeComplete && cinematic != null && cinematic.IsRunning && !ownsCinematic)
        {
            ForceReturnToPool();
            return;
        }
        if (Time.frameCount != beginFrame && !SwordFinisherCinematic.MenuBlocked && (ownsCinematic || Time.timeScale > 0f))
            clock += FrameDelta(Time.unscaledDeltaTime);

        if (!released) clock = Mathf.Min(clock, -.00001f);
        if (ownsCinematic)
        {
            float reveal = 1f - SwordFinisherMotion.Ramp(clock, cutDelay + ThawDelay - .065f, cutDelay + ThawDelay);
            cinematic.Darken((.51f + .49f * Mathf.SmoothStep(0f, 1f, CastTime / First)) * reveal);
        }

        while (MarkCount < HitCount - 1 && CastTime >= MarkAt(MarkCount))
        {
            ++MarkCount;
            SoundManager.Instance?.PlaySound(opening, OwnerPosition());
        }
        if (released)
        {
            MarkCount = HitCount;
            float u = Mathf.Clamp01(clock / drawTime);
            head = length * (1f - (1f - u) * (1f - u) * (1f - u));
            drawn = u >= 1f;
        }
        if (!cracked && clock >= CrackDelay)
        {
            cracked = true;
            PlayFeedback(crackFeedback, OwnerPosition());
        }
        if (!cut && clock >= FirstSplit) BreakGlass();
        if (cut && !IsStrikeComplete) ApplyStrikes();
        if (!IsRunning) return;
        if (ownsCinematic && IsStrikeComplete && clock >= cutDelay + ThawDelay)
        {
            StopShake();
            SwordFinisherCinematic.End(owner, cinematicGeneration);
        }
        if (IsSplitting)
        {
            if (clock >= cutDelay + SplitDuration) EndSplit();
            else ScreenSplitRenderer.UpdateState(this, SplitState(strikes - 1));
        }
        if (IsStrikeComplete && clock >= cutDelay + lifeAfterCut)
        {
            ForceReturnToPool();
            return;
        }
        marks.Paint(this);
    }

    private void BreakGlass()
    {
        cut = true;
        head = length;
        if (splitMaterial != null)
        {
            splitStarted = true;
            ScreenSplitRenderer.Begin(this, splitMaterial, SplitState(0));
        }
        Collect();
    }

    private void ApplyStrikes()
    {
        while (!IsStrikeComplete && clock >= SplitAt(strikes))
        {
            // 화면 분할과 소리를 적 수와 무관하게 한 번씩만 낸다. 늦은 프레임도 검흔 순서를 보존한다.
            if (IsSplitting) ScreenSplitRenderer.UpdateState(this, SplitState(strikes));
            var position = OwnerPosition();
            if (strikes == HitCount - 1)
            {
                PlayFeedback(impactFeedback, position);
                if (hitFeedback != null) SoundManager.Instance?.PlaySound(hitFeedback.sound, position);
            }
            else
            {
                SoundManager.Instance?.PlaySound(shatter, position);
                SoundManager.Instance?.PlaySound(impact, position);
            }
            var hit = damageInfo;
            // 누적 피해를 정수 경계에서 나눠 표시된 피해 합도 기존 총피해와 맞춘다.
            float perHit = damageInfo.damage / HitCount;
            float before = perHit * strikes;
            float after = strikes + 1 == HitCount ? damageInfo.damage : perHit * (strikes + 1);
            if (perHit >= 1f)
            {
                before = Mathf.Round(before);
                if (strikes + 1 < HitCount) after = Mathf.Round(after);
            }
            hit.damage = after - before;

            for (int i = 0; i < targets.Count; i++)
            {
                Strike(i, hit);
                if (!IsRunning) return;
            }

            strikes++;
        }
    }

    internal float SplitAt(int index) => cutDelay - (HitCount - 1 - index) * HitInterval;

    internal float SplitAge(int index) => Mathf.Max(0f, clock - SplitAt(index))
        * (index == HitCount - 1 ? 1f : SplitDuration / HitInterval);

    internal float SplitAmount(float age)
    {
        if (age < splitOpenTime)
        {
            float rest = 1f - age / splitOpenTime;
            return 1f - .45f * rest * rest * rest;
        }
        float close = Mathf.Clamp01((age - splitOpenTime - splitHoldTime) / splitCloseTime);
        return 1f - close * close;
    }

    private ScreenSplitState SplitState(int index)
    {
        float age = SplitAge(index);
        float amount = SplitAmount(age) * (index == HitCount - 1 ? 1f : Width);
        return new ScreenSplitState
        {
            point = marks.Point(index),
            direction = marks.Direction(index),
            gap = splitGap * amount,
            slide = splitSlide * amount,
            jag = splitJag * amount,
            strength = amount,
            fractureProgress = Mathf.Clamp01(age / SplitDuration),
        };
    }

    private void EndSplit()
    {
        if (splitStarted) splitEnded = true;
        ScreenSplitRenderer.End(this);
    }

    // 메인 카메라가 보는 월드 사각형을 사방으로 margin만큼 넓힌 것. 카메라가 없으면 주인 둘레의 대체 상자.
    private Rect ScreenRect(float margin)
    {
        var cam = Camera.main;
        if (cam != null)
        {
            if (cam.orthographic)
            {
                float halfH = cam.orthographicSize, halfW = halfH * cam.aspect;
                Vector2 c = cam.transform.position;
                return new Rect(c.x - halfW - margin, c.y - halfH - margin, 2f * (halfW + margin), 2f * (halfH + margin));
            }
            float depth = Mathf.Abs(transform.position.z - cam.transform.position.z);
            Vector3 a = cam.ViewportToWorldPoint(new Vector3(0f, 0f, depth));
            Vector3 b = cam.ViewportToWorldPoint(new Vector3(1f, 1f, depth));
            return Rect.MinMaxRect(Mathf.Min(a.x, b.x) - margin, Mathf.Min(a.y, b.y) - margin, Mathf.Max(a.x, b.x) + margin, Mathf.Max(a.y, b.y) + margin);
        }
        Vector2 center = OwnerPosition();
        Vector2 half = fallbackHalfSize + Vector2.one * margin;
        return new Rect(center - half, half * 2f);
    }

    // 점 origin에서 방향 direction으로 뻗은 직선이 사각형 안에 있는 구간 [near, far](direction 기준 거리)
    internal static bool ClipLine(Vector2 origin, Vector2 direction, Rect area, out float near, out float far)
    {
        near = float.NegativeInfinity;
        far = float.PositiveInfinity;
        for (int axis = 0; axis < 2; axis++)
        {
            float o = origin[axis], d = direction[axis];
            float min = axis == 0 ? area.xMin : area.yMin, max = axis == 0 ? area.xMax : area.yMax;
            if (Mathf.Abs(d) < 1e-6f)
            {
                if (o < min || o > max) return false;
                continue;
            }
            float t1 = (min - o) / d, t2 = (max - o) / d;
            if (t1 > t2) (t1, t2) = (t2, t1);
            near = Mathf.Max(near, t1);
            far = Mathf.Min(far, t2);
        }
        return far > near;
    }

    // 베는 순간 한 번: 화면 사각형 안의 적을 모은다(벽 뒤 포함, 한 적의 여러 Collider는 한 번만).
    private void Collect()
    {
        hitRect = ScreenRect(screenMargin);
        if (owner == null || owner.Motor == null) return;   // 물을 모터가 없다
        RaycastMotor2D.InvalidateAttackQuerySync();         // LateUpdate에서도 이번 프레임의 위치를 보게 한다
        int count = owner.Motor.OverlapAttackBox(hitRect.center, hitRect.size, 0f, overlapResults, damageMask);
        for (int i = 0; i < count; i++)
        {
            Collider2D hit = overlapResults[i];
            overlapResults[i] = null;
            if (hit == null) continue;
            if (hit.GetComponentInParent<HealthBase>() is not EnemyHealth enemy) continue;
            if (DungeonPropTargeting.IsProp(enemy)) continue;   // 파괴형 던전 Prop은 일격필살 대상이 아니다(피해·적중 효과·게이지 환급 몫 모두 제외)
            if (!seen.Add(enemy)) continue;
            targets.Add(new Target { health = enemy, body = hit, lifeVersion = enemy.LifeVersion });
        }
    }

    private Vector3 OwnerPosition()
    {
        return owner != null && owner.gameObject.activeInHierarchy ? owner.transform.position : transform.position;
    }

    private void PlayFeedback(FeedbackDataSO feedback, Vector3 position)
    {
        if (feedback != null && FeedbackPlayer.Instance != null) FeedbackPlayer.Instance.Play(feedback, position, owner);
    }

    private void Strike(int index, WeaponBaseSO.DamageInfo hit)
    {
        var target = targets[index];
        EnemyHealth enemy = target.health;
        if (enemy == null || enemy.LifeVersion != target.lifeVersion || !enemy.isActiveAndEnabled || enemy.currentHP <= 0f) return;   // 그사이 쓰러졌다
        // 피해가 막힌 적(무적·등장 잠금)은 피해·게이지 보상·적중 효과를 모두 건너뛴다. 무적 적으로 게이지를 되찾지 않게 한다.
        if (enemy.IsDamageBlocked || (enemy.enemyShieldSystem != null && enemy.enemyShieldSystem.IsSpawnLocked)) return;
        Vector2 point = HitPoint(target);
        if (target.struck) hit.knockbackFacing = 0;
        enemy.ReceiveWeaponHit(hit, point);
        if (!IsRunning) return;
        if (hitFeedback != null && FeedbackPlayer.Instance != null)
            FeedbackPlayer.Instance.PlayExact(hitFeedback, point, Quaternion.identity, owner, Silent);
        if (target.struck) return;
        target.struck = true;
        targets[index] = target;
        struck++;
        // 게이지 보상은 한 번 쓸 때 rewardedHits명까지만(적 수만큼 쌓여 비용이 다 돌아오지 않게)
        if (rewarded < rewardedHits)
        {
            rewarded++;
            onHitEnemy?.Invoke(owner, point);
        }
    }

    // 맞은 자리: 적의 몸 가운데를 판정 사각형(화면) 안으로 당긴 점(화면에 걸친 큰 적도 화면 안에서 이펙트가 난다)
    private Vector2 HitPoint(Target target)
    {
        Vector2 center = target.body != null && target.body.gameObject.activeInHierarchy
            ? (Vector2)target.body.bounds.center : (Vector2)target.health.transform.position;
        return new Vector2(Mathf.Clamp(center.x, hitRect.xMin, hitRect.xMax), Mathf.Clamp(center.y, hitRect.yMin, hitRect.yMax));
    }

    private void OnDestroy() => marks?.Dispose();

    public override void ForceReturnToPool()
    {
        running = false;
        marks?.Hide();
        StopShake();
        EndSplit();
        SwordFinisherCinematic.End(owner, cinematicGeneration);
        base.ForceReturnToPool();
    }

    private void OnDisable()
    {
        running = false;
        marks?.Hide();
        StopShake();
        EndSplit();
        SwordFinisherCinematic.End(owner, cinematicGeneration);
        targets.Clear();
        seen.Clear();
    }
}
