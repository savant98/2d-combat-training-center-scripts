using System;
using System.Collections.Generic;
using UnityEngine;

// 돌진 베기(SwordDashWeaponSO) B2 즉발 리메이크(2026-12-17).
// - 기존 납도 지연(cutDelay=0.12s)을 제거해, 돌진이 적을 통과하는 바로 그 프레임에 즉시 1타를 적용한다.
// - 타격 횟수(4타)와 타격 간격(1/15초)은 기존 규격을 그대로 유지한다.
// - 판정은 CharacterController2D.Motor.OverlapAttackBox 단일 경로를 사용해 고속 돌진(135칸/초)에서도 누락 없이 실시간 포착한다.
// - 돌진 경로 위 4겹 네온 잔상(afterImages)과 B2 셰이더(광폭 절단선 + 상하 평행 네온 레일 + 정제 3선 즉발 참격 + 번개)를 동기화한다.
// - Begin ~ Finish 동안 Player 무적(SwordSkillInvulnerability)을 유지하고, 공격이 끊기면 스스로 마무리하며 해제한다.
[DefaultExecutionOrder(110)]   // FixedMotionPresentation(99)이 이 프레임의 보간 자세를 계산한 뒤에 읽는다
public class SwordDashSlash : WorldEntityBase
{
    private static readonly int RectId = Shader.PropertyToID("_Rect");
    private static readonly int SpanId = Shader.PropertyToID("_Span");
    private static readonly int HeadId = Shader.PropertyToID("_Head");
    private static readonly int AgeId = Shader.PropertyToID("_Age");
    private static readonly int ClockId = Shader.PropertyToID("_Clock");
    private static readonly int CutClockId = Shader.PropertyToID("_CutClock");
    private static readonly int MarkGapId = Shader.PropertyToID("_MarkGap");
    private static readonly int DashDurationId = Shader.PropertyToID("_DashDuration");

    private static readonly float[] GhostFractions = { 0.16f, 0.40f, 0.64f, 0.86f };
    private static readonly Color GhostCyan = new(0.22f, 0.78f, 1.00f, 1f);
    private static readonly Color GhostPink = new(1.00f, 0.36f, 0.78f, 1f);

    [Header("Trail")]
    [SerializeField] private SpriteRenderer trail;
    [Tooltip("돌진 경로에 남는 4겹 네온 잔상(Prefab 자식, 풀 재사용).")]
    [SerializeField] private SpriteRenderer[] afterImages;
    [SerializeField, Min(0.05f)] private float afterImageLife = 0.16f;
    [Tooltip("그리는 사각형이 시작점 뒤·끝점 앞으로 더 나가는 거리와 위아래 반높이(칸).")]
    [SerializeField, Min(0f)] private float padBack = 2f;
    [SerializeField, Min(0f)] private float padFront = 2.5f;
    [SerializeField, Min(0.1f)] private float halfHeight = 2.4f;
    [Tooltip("돌진이 끝난 뒤 사라질 때까지(초). 4타(3/15=0.20s) 및 궤적 소멸(0.64s)보다 길어야 한다.")]
    [SerializeField, Min(0.1f)] private float lifeAfterDash = 0.85f;

    [Header("Cut")]
    [Tooltip("도착 후 베기 지연(초). B2 즉발 리메이크에서는 0초로 돌진 통과 즉시 타격한다.")]
    [SerializeField, Min(0f)] private float cutDelay = 0f;
    [Tooltip("납도 지연음 리드(초). cutDelay > 0일 때만 사용한다.")]
    [SerializeField, Min(0f)] private float sheatheLead = 0f;

    [Header("Hit")]
    [Tooltip("모인 적이 맞는 횟수와 간격(초). 기존 4타 · 1/15초 간격을 그대로 유지한다.")]
    [SerializeField, Min(1)] private int hitCount = 4;
    [SerializeField, Min(0.01f)] private float hitInterval = 1f / 15f;
    [Tooltip("호환용 칼자국 비율 필드.")]
    [SerializeField, Min(1)] private int marksPerHit = 1;
    [Tooltip("판정 상자: 시작점 뒤·끝점 앞으로 닿는 거리와 위아래 반높이(칸).")]
    [SerializeField, Min(0f)] private float hitBack = 0.5f;
    [SerializeField, Min(0f)] private float hitFront = 1f;
    [SerializeField, Min(0.1f)] private float hitHalfHeight = 1.4f;
    [SerializeField] private LayerMask enemyLayerMask;
    [Tooltip("돌진이 이 시간(초)을 넘도록 끝나지 않으면 지나온 길로 스스로 마무리한다.")]
    [SerializeField, Min(0.05f)] private float maxDashTime = 0.6f;

    private struct Target
    {
        public EnemyHealth health;
        public Collider2D body;
        public float hitStartTime;
        public int hitsGiven;
    }

    private readonly List<Target> targets = new(16);
    private readonly HashSet<HealthBase> seen = new();
    private readonly Collider2D[] overlapBuffer = new Collider2D[32];
    private readonly float[] ghostSpawnTimes = new float[4];
    private readonly SwordSkillInvulnerability invulnerability = new();
    private MaterialPropertyBlock block;
    private BoxCollider2D box;
    private FeedbackDataSO hitFeedback, finalHitFeedback, sheatheFeedback, cutFeedback;
    private Action<CharacterController2D, Vector2> onHitEnemy;
    private bool resolveAwarded;
    private Vector4 rect;
    private int facing = 1;
    private float plannedLength, dashDuration = 1f / 15f, length, head, dashAge;
    private float beginTime;
    private float finishTime;
    private float firstHitTime = -1f;
    private int hitsGiven, lastTrackFrame;
    private bool running, finished, sheathed, cutPlayed;

    public bool IsRunning => running && !isReturning;
    public bool IsFinished => finished;
    public int Facing => facing;
    public float Length => length;
    public float Head => head;
    public float Age => finished ? Time.time - finishTime : -1f;
    public float CutDelay => cutDelay;
    public float SheatheLead => sheatheLead;
    public bool Sheathed => sheathed;
    public float FirstHitTime => firstHitTime;
    public int HitsGiven => hitsGiven;
    public int TargetCount => targets.Count;
    public int HitCount => hitCount;
    public float HitInterval => hitInterval;
    public float MarkGap => hitInterval / Mathf.Max(1, marksPerHit);
    public float LifeAfterDash => lifeAfterDash;
    public bool IsCollecting => running && !finished;
    public bool IsInvulnerable => invulnerability.Active;
    public Bounds HitBounds => box != null ? box.bounds : default;

    protected override void Awake()
    {
        base.Awake();
        box = col as BoxCollider2D;
        block = new MaterialPropertyBlock();
        if (trail == null) trail = GetComponentInChildren<SpriteRenderer>(true);
        if (box != null) box.enabled = false;
        HideAfterImages();
    }

    public override void OnSpawnedFromPool()
    {
        base.OnSpawnedFromPool();
        targets.Clear();
        seen.Clear();
        hitFeedback = finalHitFeedback = sheatheFeedback = cutFeedback = null;
        onHitEnemy = null;
        resolveAwarded = false;
        running = finished = sheathed = cutPlayed = false;
        length = head = dashAge = 0f;
        firstHitTime = -1f;
        hitsGiven = 0;
        invulnerability.End();
        if (box != null) box.enabled = false;
        if (trail != null) trail.enabled = false;
        HideAfterImages();
    }

    public void SetHit(FeedbackDataSO hitFeedback, FeedbackDataSO finalHitFeedback, FeedbackDataSO sheatheFeedback,
        FeedbackDataSO cutFeedback, Action<CharacterController2D, Vector2> onHitEnemy)
    {
        this.hitFeedback = hitFeedback;
        this.finalHitFeedback = finalHitFeedback != null ? finalHitFeedback : hitFeedback;
        this.sheatheFeedback = sheatheFeedback;
        this.cutFeedback = cutFeedback;
        this.onHitEnemy = onHitEnemy;
    }

    // 돌진 시작 순간. 시작점 즉시 판정으로 근접한 적도 0ms에 타격한다.
    public void Begin(int facing, float plannedLength, float dashSpeed = 135f)
    {
        this.facing = facing >= 0 ? 1 : -1;
        this.plannedLength = Mathf.Max(0.1f, plannedLength);
        this.dashDuration = this.plannedLength / Mathf.Max(dashSpeed, 1f);
        running = true;
        finished = sheathed = cutPlayed = false;
        length = head = dashAge = 0f;
        firstHitTime = -1f;
        hitsGiven = 0;
        beginTime = Time.time;
        lastTrackFrame = Time.frameCount;
        if (owner is PlayerController player) invulnerability.Begin(player);
        transform.localScale = new Vector3(this.facing, 1f, 1f);

        float width = this.plannedLength + padBack + padFront;
        rect = new Vector4(-padBack, -halfHeight, width, halfHeight * 2f);
        if (trail != null && trail.sprite != null)
        {
            Vector2 size = trail.sprite.bounds.size;
            trail.transform.localPosition = new Vector3(-padBack + width * 0.5f, 0f, 0f);
            trail.transform.localScale = new Vector3(width / size.x, halfHeight * 2f / size.y, 1f);
            trail.enabled = true;
        }
        HideAfterImages();

        if (cutDelay <= 0f)
        {
            cutPlayed = true;
            if (cutFeedback != null && FeedbackPlayer.Instance != null)
                FeedbackPlayer.Instance.Play(cutFeedback, transform.position);
        }

        UpdateBoxShape();
        CollectSwept();
        Apply();
    }

    // 돌진 중 매 프레임 및 물리 틱마다 호출되어 지나친 적에게 즉시 1타를 적용한다.
    public void Track(Vector3 ownerPosition)
    {
        if (!running || finished) return;
        lastTrackFrame = Time.frameCount;
        invulnerability.Hold();
        Advance(ownerPosition);
        UpdateBoxShape();
        CollectSwept();
    }

    // 돌진 완료(또는 벽/끊김). 최종 구간을 한 번 더 포착한 뒤 수집을 종료하고 무적을 해제한다.
    public void Finish(Vector3 ownerPosition)
    {
        if (!running || finished) return;
        invulnerability.End();
        Advance(ownerPosition);
        UpdateBoxShape();
        CollectSwept();
        finished = true;
        finishTime = Time.time;
        if (box != null) box.enabled = false;
        Apply();
    }

    private void Advance(Vector3 ownerPosition)
    {
        float moved = (ownerPosition.x - transform.position.x) * facing;
        length = Mathf.Clamp(Mathf.Max(length, moved), 0f, plannedLength);
    }

    private void UpdateBoxShape()
    {
        if (box == null) return;
        box.size = new Vector2(length + hitBack + hitFront, hitHalfHeight * 2f);
        box.offset = new Vector2((length + hitFront - hitBack) * 0.5f, 0f);
    }

    private LayerMask ResolveEnemyMask()
    {
        if (enemyLayerMask.value != 0) return enemyLayerMask;
        int enemy = LayerMask.GetMask("Enemy");
        return enemy != 0 ? enemy : ~0;
    }

    // RaycastMotor2D 단일 공격 질의 경로로 현재까지 지나온 구간의 적을 실시간 포착하고 즉시 1타를 넣는다.
    private void CollectSwept()
    {
        if (owner == null || owner.Motor == null) return;
        float spanW = length + hitBack + hitFront;
        float centerLocalX = (length + hitFront - hitBack) * 0.5f;
        Vector2 worldCenter = (Vector2)transform.position + new Vector2(centerLocalX * facing, 0f);
        Vector2 worldSize = new Vector2(spanW, hitHalfHeight * 2f);

        int count = owner.Motor.OverlapAttackBox(worldCenter, worldSize, 0f, overlapBuffer, ResolveEnemyMask());
        float now = Time.time;
        for (int i = 0; i < count; i++)
        {
            Collider2D other = overlapBuffer[i];
            if (other == null) continue;
            if (other.GetComponentInParent<HealthBase>() is not EnemyHealth enemy || !seen.Add(enemy)) continue;

            var target = new Target
            {
                health = enemy,
                body = other,
                hitStartTime = cutDelay <= 0f ? now : -1f,
                hitsGiven = 0,
            };

            if (cutDelay <= 0f)
            {
                if (firstHitTime < 0f) firstHitTime = now;
                var firstFb = hitCount <= 1 ? finalHitFeedback : hitFeedback;
                Strike(target, firstFb);
                target.hitsGiven = 1;
                if (hitsGiven < 1) hitsGiven = 1;
            }
            targets.Add(target);
        }
    }

    private void FixedUpdate()
    {
        if (running && !finished) invulnerability.Hold();
    }

    private void LateUpdate()
    {
        if (!running || isReturning) return;
        float dt = Time.deltaTime;
        if (!finished)
        {
            dashAge += dt;
            bool ownerGone = owner == null || !owner.gameObject.activeInHierarchy;
            if (ownerGone || Time.frameCount != lastTrackFrame || dashAge > maxDashTime)
                Finish(ownerGone ? transform.position + Vector3.right * (facing * length) : owner.transform.position);
        }
        else if (cutDelay > 0f)
        {
            float cutTime = finishTime + cutDelay;
            if (!sheathed && sheatheLead > 0f && Time.time >= cutTime - sheatheLead)
            {
                sheathed = true;
                if (sheatheFeedback != null && FeedbackPlayer.Instance != null)
                    FeedbackPlayer.Instance.Play(sheatheFeedback, owner != null ? owner.transform.position : transform.position + Vector3.right * (facing * length));
            }
            if (!cutPlayed && Time.time >= cutTime)
            {
                cutPlayed = true;
                if (cutFeedback != null && FeedbackPlayer.Instance != null)
                    FeedbackPlayer.Instance.Play(cutFeedback, owner != null ? owner.transform.position : transform.position);
            }
        }

        // 각 적의 첫 적중 시각(hitStartTime)부터 기존 간격(1/15초)으로 4타까지 전달한다.
        float now = Time.time;
        for (int i = 0; i < targets.Count; i++)
        {
            Target target = targets[i];
            float baseTime = target.hitStartTime >= 0f ? target.hitStartTime : (finished ? finishTime + cutDelay : float.PositiveInfinity);
            if (now < baseTime) continue;

            while (target.hitsGiven < hitCount && now >= baseTime + target.hitsGiven * hitInterval)
            {
                if (target.hitStartTime < 0f) target.hitStartTime = baseTime;
                if (firstHitTime < 0f) firstHitTime = baseTime;
                var feedback = target.hitsGiven == hitCount - 1 ? finalHitFeedback : hitFeedback;
                Strike(target, feedback);
                target.hitsGiven++;
                if (target.hitsGiven > hitsGiven) hitsGiven = target.hitsGiven;
            }
            targets[i] = target;
        }

        if (finished && Age >= lifeAfterDash && AllHitsCompleted())
        {
            running = false;
            ForceReturnToPool();
            return;
        }

        UpdateHead();
        UpdateAfterImages();
        Apply();
    }

    private bool AllHitsCompleted()
    {
        for (int i = 0; i < targets.Count; i++)
            if (targets[i].hitsGiven < hitCount) return false;
        return true;
    }

    private void Strike(Target target, FeedbackDataSO feedback)
    {
        EnemyHealth enemy = target.health;
        if (enemy == null || !enemy.isActiveAndEnabled || enemy.currentHP <= 0f) return;
        Vector2 point = HitPoint(target);
        var playerAttack = WeaponTraitEffects.Attack(owner);
        uint generation = playerAttack?.Traits.Generation ?? 0;
        bool applied = WeaponTraitEffects.ApplyEnemyHit(enemy, damageInfo, point);
        if (applied && !resolveAwarded && playerAttack != null && playerAttack.Traits.Generation == generation
            && owner is PlayerController player && !player.Health.IsDead)
        {
            resolveAwarded = true;
            player.AbilityManager.AttackAbility.Traits.ChangeResolve(1);
        }
        onHitEnemy?.Invoke(owner, point);
        if (feedback != null && FeedbackPlayer.Instance != null) FeedbackPlayer.Instance.Play(feedback, point);
    }

    private Vector2 HitPoint(Target target)
    {
        Vector2 center = target.body != null && target.body.gameObject.activeInHierarchy
            ? (Vector2)target.body.bounds.center : (Vector2)target.health.transform.position;
        Vector2 origin = transform.position;
        float near = origin.x - facing * hitBack, far = origin.x + facing * (length + hitFront);
        return new Vector2(Mathf.Clamp(center.x, Mathf.Min(near, far), Mathf.Max(near, far)),
            Mathf.Clamp(center.y, origin.y - hitHalfHeight, origin.y + hitHalfHeight));
    }

    private void UpdateHead()
    {
        float limit = finished ? length : plannedLength;
        if (owner != null && owner.gameObject.activeInHierarchy && !(finished && Age > 0.04f))
        {
            FixedMotionBody.GetPresentationPose(owner.transform, out Vector3 shown, out _);
            head = Mathf.Max(head, (shown.x - transform.position.x) * facing);
        }
        else head = limit;
        head = Mathf.Clamp(head, 0f, limit);
    }

    private void HideAfterImages()
    {
        for (int i = 0; i < ghostSpawnTimes.Length; i++) ghostSpawnTimes[i] = -1f;
        if (afterImages == null) return;
        for (int i = 0; i < afterImages.Length; i++)
            if (afterImages[i] != null) afterImages[i].enabled = false;
    }

    private void UpdateAfterImages()
    {
        if (afterImages == null || afterImages.Length == 0) return;
        float now = Time.time;
        int count = Mathf.Min(afterImages.Length, GhostFractions.Length);
        float maxReach = finished ? length : head;
        for (int i = 0; i < count; i++)
        {
            SpriteRenderer sr = afterImages[i];
            if (sr == null) continue;
            float gx = plannedLength * GhostFractions[i];
            if (ghostSpawnTimes[i] < 0f && maxReach >= gx && (!finished || gx <= length + 0.05f))
            {
                ghostSpawnTimes[i] = now;
                sr.transform.localPosition = new Vector3(gx, 0f, 0f);
                sr.transform.localRotation = Quaternion.Euler(0f, 0f, -270f * GhostFractions[i]);
                sr.transform.localScale = new Vector3(1.56f, 1.06f, 1f);
            }
            if (ghostSpawnTimes[i] >= 0f)
            {
                float age = now - ghostSpawnTimes[i];
                if (age >= afterImageLife)
                {
                    sr.enabled = false;
                }
                else
                {
                    float u = age / afterImageLife;
                    Color baseCol = (i & 1) == 0 ? GhostCyan : GhostPink;
                    baseCol.a = (1f - u) * (1f - u * 0.35f) * 0.56f;
                    sr.color = baseCol;
                    sr.enabled = true;
                }
            }
        }
    }

    private void Apply()
    {
        if (trail == null) return;
        trail.GetPropertyBlock(block);
        block.SetVector(RectId, rect);
        block.SetFloat(SpanId, finished ? Mathf.Max(length, 0.01f) : plannedLength);
        block.SetFloat(HeadId, head);
        float elapsed = Time.time - beginTime;
        block.SetFloat(AgeId, cutDelay <= 0f ? elapsed : (finished ? Age - cutDelay : -1f));
        block.SetFloat(ClockId, elapsed);
        block.SetFloat(CutClockId, cutDelay <= 0f ? 0f : (finished ? finishTime - beginTime + cutDelay : 0f));
        block.SetFloat(MarkGapId, MarkGap);
        block.SetFloat(DashDurationId, dashDuration);
        trail.SetPropertyBlock(block);
    }

    private void OnDisable()
    {
        running = false;
        invulnerability.End();
        if (box != null) box.enabled = false;
        HideAfterImages();
        targets.Clear();
        seen.Clear();
    }
}
