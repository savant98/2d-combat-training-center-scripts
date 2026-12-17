using System.Collections;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using UnityEngine;

// 표식 선택과 무적은 입력 프레임부터, 이동은 모터가 실제로 처리한 구간만 따라간다.
[DisallowMultipleComponent]
public sealed class SwordPursuit : MonoBehaviour
{
    internal const int CutCount = 8;
    internal const float StormEnd = .5f;
    internal const float Beat = StormEnd / CutCount;
    internal const float Impact = StormEnd + .174f;
    internal const float FollowTime = .22f;
    private const int ResolveReward = 3;
    internal const float Contact = 1.16f;
    internal const float Approach = .095f;
    private const float RushDuration = .14f;
    internal const float StormStart = Approach + RushDuration;
    private const float SlashHalfHeight = 1.14f;
    private static readonly WaitForFixedUpdate FixedStep = new WaitForFixedUpdate();
    // 공용 돌진 베기 피드백의 소리는 끄고 추적섬멸의 타격음을 별도 시점에 재생한다.
    private static readonly SoundOptions Silent = new();
    private readonly SwordPursuitAudio audioTrack = new();
    // 시전자별로 주 대상만 기록한다. 풀에서 재사용된 적과 새로 쉴드가 소진된 적은 별개의 기회다.
    private sealed class TargetUse
    {
        public uint life, window;
    }
    private readonly ConditionalWeakTable<EnemyHealth, TargetUse> used = new();
    private float windup;
    private bool entering, completed;
    private readonly SwordSkillInvulnerability protection = new();
    private readonly List<Collider2D> contacts = new(24);
    private readonly HashSet<EnemyHealth> hit = new();
    private PlayerController player;
    private Collider2D body, focus;
    private EnemyHealth target;
    private uint targetLife;
    private SwordPursuitWeaponSO skill;
    private SwordPursuitVisual visual;
    private Vector2 origin, center;
    private int direction, popupGroup, cinematic;
    private bool priorLock, priorIgnore, rewardEarned;
    public bool Running { get; private set; }
    public EnemyHealth MarkedEnemy { get; private set; }

    private Vector2 Position => body != null ? (Vector2)body.bounds.center : (Vector2)transform.position;
    private bool TargetAlive => target != null && target.LifeVersion == targetLife && target.isActiveAndEnabled
        && target.currentHP > 0 && focus != null && focus.isActiveAndEnabled;

    private void Awake()
    {
        player = GetComponent<PlayerController>();
        body = GetComponent<Collider2D>();
    }

    private static uint Window(EnemyHealth enemy) =>
        enemy.ShieldComponent != null ? enemy.ShieldComponent.BreakWindowVersion : 0;

    private bool AlreadyUsed(EnemyHealth enemy) => used.TryGetValue(enemy, out var last)
        && last.life == enemy.LifeVersion && last.window == Window(enemy);

    private void RememberTarget()
    {
        var last = used.GetOrCreateValue(target);
        last.life = targetLife;
        last.window = Window(target);
    }

    internal bool FindTarget(SwordPursuitWeaponSO weapon, bool commit)
    {
        if (Running) return false;
        var from = Position;
        float best = weapon.targetRange * weapon.targetRange;
        Collider2D nearest = null;
        EnemyHealth candidate = null;
        RaycastMotor2D.CollectInteractables(from, weapon.targetRange, weapon.damageMask, contacts);
        foreach (var other in contacts)
        {
            var delta = (Vector2)other.bounds.center - from;
            if (delta.sqrMagnitude > best) continue;
            var enemy = other.GetComponentInParent<EnemyHealth>();
            if (enemy == null || !enemy.isActiveAndEnabled || enemy.currentHP <= 0 || enemy.IsDamageBlocked || DungeonPropTargeting.IsProp(enemy)) continue;
            var shield = enemy.enemyShieldSystem;
            if (AlreadyUsed(enemy) || (shield != null && shield.IsSpawnLocked)) continue;
            if (!weapon.charged && (shield == null || (!shield.IsBreakable && !shield.IsBreaking))) continue;
            var wall = player.Motor.CastBody(transform.position, delta, delta.magnitude);
            if (wall.collider != null && wall.distance + .1f < delta.magnitude) continue;
            best = delta.sqrMagnitude;
            nearest = other;
            candidate = enemy;
        }

        // 충전·저장 기술의 사전 검사는 표식을 바꾸지 않는다.
        if (weapon.charged && !commit) return candidate != null;
        if (candidate == null) { HideMarker(); return false; }
        visual ??= new SwordPursuitVisual(player, weapon);
        if (!commit)
        {
            visual.Mark(from, nearest.bounds, MarkedEnemy != candidate);
            MarkedEnemy = candidate;
            return true;
        }

        Running = true;
        protection.Begin(player);
        skill = weapon;
        focus = nearest;
        target = candidate;
        targetLife = target.LifeVersion;
        RememberTarget();
        rewardEarned = false;
        origin = from;
        center = focus.bounds.center;
        direction = Mathf.Abs(center.x - origin.x) < .01f ? player.Facing : center.x > origin.x ? 1 : -1;
        priorIgnore = player.IgnoreExternalForces;
        priorLock = player.LockFacing;
        player.IgnoreExternalForces = player.LockFacing = true;
        popupGroup = WeaponBaseSO.NewPopupGroup();
        windup = 0f;
        entering = true;
        completed = false;
        HideMarker();
        visual.Begin(origin, center, direction);
        audioTrack.Start(0, skill.approachSound, origin);
        return true;
    }

    internal void HideMarker()
    {
        MarkedEnemy = null;
        visual?.HideMarker();
    }

    private void Update()
    {
        if (!Running) return;
        if (player.Health.IsDead || player.Health.IsDeathPending) { Cancel(); return; }
        protection.Hold();
        audioTrack.SetPaused(SwordFinisherCinematic.MenuBlocked);
        if (!entering || SwordFinisherCinematic.MenuBlocked) return;
        windup = Mathf.Min(Approach, windup + SwordFinisherCinematic.DeltaFor(player));
        if (TargetAlive) center = focus.bounds.center;
        visual.Entry(center, windup);
    }

    private void FixedUpdate()
    {
        if (Running) protection.Hold();
    }

    internal IEnumerator Execute()
    {
        if (!Running || !TargetAlive) yield break;
        center = focus.bounds.center;
        float elapsed = 0f;
        entering = false;
        visual.Entry(center, Approach);
        // 정지 중에는 물리 이동을 하지 않는다. 진입 끝에서 칼이 닿을 반대편 위치까지 모터로 이동한다.
        while (elapsed < RushDuration && Running)
        {
            // 속도는 모터의 물리 시간으로 계산하고 동작 길이는 쉴드 파괴 슬로 모션과 분리한다.
            if (Time.timeScale <= 0f) { yield return null; continue; }
            float dt = Time.fixedDeltaTime;
            elapsed = Mathf.Min(RushDuration, elapsed + dt / Time.timeScale);
            if (TargetAlive) center = focus.bounds.center;
            var contact = center + Vector2.right * (Contact * direction);
            float travel = Mathf.SmoothStep(0f, 1f, elapsed / RushDuration);
            var next = Vector2.Lerp(origin, contact, travel);
            next.y += .12f * Mathf.Sin(travel * Mathf.PI);
            player.Velocity = (next - Position) / dt;
            yield return FixedStep;
            if (!Running) yield break;
            visual.Entry(center, Approach + elapsed);
        }
        player.Velocity = Vector2.zero;
        if (!TargetAlive || Vector2.Distance(Position, center) > Contact + .85f) yield break;
        center = focus.bounds.center;
        SwordFinisherCinematic.Begin(player, .9f);
        cinematic = SwordFinisherCinematic.For(player).Generation;
        visual.Disappear();
        audioTrack.Start(1, skill.stormSound, center);
        int cuts = 0;
        bool finishPlayed = false;
        elapsed = 0f;
        while (elapsed < Impact && Running)
        {
            visual.Storm(center, Position, elapsed);
            yield return null;
            if (!Running) yield break;
            elapsed += SwordFinisherCinematic.DeltaFor(player);
            // 검을 거두는 소리부터 충격음까지 한 버퍼로 재생해 폭발은 184ms 뒤에 맞춘다.
            if (!finishPlayed && elapsed >= StormEnd - .01f)
            {
                finishPlayed = true;
                audioTrack.Start(2, skill.finishHit, center);
            }
            // 프레임이 길어져도 지나간 타격을 건너뛰지 않는다.
            while (cuts < CutCount && elapsed >= (cuts + .5f) * Beat && Running)
            {
                cuts++;
                hit.Clear();
                HitArea(center, skill.stormRadius, skill.stormDamage);
                if (Running) Play(skill.cutFeedback);
            }
        }
        if (!Running) yield break;
        visual.Storm(center, Position, Impact);
        ReleaseTime();
        // 표식 시전만 보상한다. 차징 시전으로 브레이크에 성공해도 비용을 돌려주지 않는다.
        if (rewardEarned) WeaponTraitEffects.Attack(player)?.Traits.ChangeResolve(ResolveReward);
        if (!Running) yield break;
        completed = true;
        visual.Explode(center);
        Play(skill.explosionFeedback);
        Play(skill.slashFeedback);
        hit.Clear();
        HitArea(center, skill.stormRadius, skill.damageInfo.damage);

        // 폭발과 복귀 횡베기는 한 타다. 실제 통과 구간의 빈틈만 추가 확인한다.
        var start = Position;
        var previous = start;
        // 진입 거리와 관계없이 접촉 지점부터 돌진베기 한 번만큼 되벤다. 잔상도 벽에서 끝난다.
        var back = Vector2.left * direction;
        float distance = skill.ReturnDistance;
        var wall = player.Motor.CastBody(transform.position, back, distance);
        if (wall.collider != null) distance = Mathf.Min(distance, wall.distance);
        var end = start + back * distance;
        visual.BeginReturn(end);
        float span = Mathf.Clamp(distance / 38f, .075f, .26f);
        float returnCut = span - ReturnSwing(span);
        elapsed = 0f;
        while (elapsed < span && Running)
        {
            if (Time.timeScale <= 0f) { yield return null; continue; }
            float dt = Time.fixedDeltaTime;
            float previousTime = elapsed;
            elapsed = Mathf.Min(span, elapsed + dt / Time.timeScale);
            float progress = SwordPursuitPose.Progress(elapsed, span);
            float nextX = Mathf.Lerp(start.x, end.x, progress);
            player.Velocity = new Vector2((nextX - Position.x) / dt, 0f);
            yield return FixedStep;
            if (!Running) yield break;
            var current = Position;
            visual.Return(current, elapsed, span);
            if (previousTime < returnCut && elapsed >= returnCut) audioTrack.Play(skill.returnCut, current);
            if (previousTime < span - .025f && elapsed >= span - .025f) audioTrack.Play(skill.arrivalDraw, current);
            HitReturningBlade(previous, current, previousTime, elapsed, span);
            previous = current;
        }
        // 복구 모션에는 무적이 이어지지 않는다.
        if (!Running) yield break;
        protection.End();
        player.Velocity = Vector2.zero;
        float follow = 0f;
        while (follow < FollowTime && Running)
        {
            visual.Return(Position, span + follow, span);
            yield return null;
            follow += SwordFinisherCinematic.DeltaFor(player);
        }
    }

    private void HitArea(Vector2 at, float radius, float damage)
    {
        RaycastMotor2D.CollectInteractables(at, radius, skill.damageMask, contacts);
        foreach (var other in contacts)
        {
            if (other == null) continue;
            Vector2 point = other.bounds.center;
            // 시안의 unitHits와 같이 피격 중심을 사용한다. 큰 적의 가장자리만 닿으면 제외한다.
            if ((point - at).sqrMagnitude > radius * radius) continue;
            Hit(other, point, at, damage);
            if (!Running) break;
        }
    }

    private void HitReturningBlade(Vector2 previous, Vector2 current, float from, float to, float span)
    {
        // 실제로 이동한 두 위치를 기준으로 복귀 곡선을 보간한다. 240Hz 시안과 같은 검의 양 끝을 사용한다.
        var middle = (previous + current) * .5f;
        float reach = Vector2.Distance(previous, current) * .5f + 3.8f;
        RaycastMotor2D.CollectInteractables(middle, reach, skill.damageMask, contacts);
        if (contacts.Count == 0) return;
        float lo = float.PositiveInfinity, hi = float.NegativeInfinity;
        int count = Mathf.Max(1, Mathf.CeilToInt((to - from) * 240f));
        float first = SwordPursuitPose.Progress(from, span), last = SwordPursuitPose.Progress(to, span);
        for (int i = 0; i <= count; i++)
        {
            float time = Mathf.Lerp(from, to, (float)i / count);
            float progress = Mathf.InverseLerp(first, last, SwordPursuitPose.Progress(time, span));
            var pose = SwordPursuitPose.Return(Vector2.Lerp(previous, current, progress), direction, time, span);
            lo = Mathf.Min(lo, Mathf.Min(pose.Grip.x, pose.Tip.x));
            hi = Mathf.Max(hi, Mathf.Max(pose.Grip.x, pose.Tip.x));
        }
        foreach (var other in contacts)
        {
            if (other == null) continue;
            Vector2 point = other.bounds.center;
            if ((point.x - center.x) * direction >= 0f || Mathf.Abs(point.y - center.y) > SlashHalfHeight
                || point.x < lo || point.x > hi) continue;
            Hit(other, point, current, skill.damageInfo.damage);
            if (!Running) break;
        }
    }

    private void Hit(Collider2D other, Vector2 point, Vector2 at, float damage)
    {
        var enemy = other.GetComponentInParent<EnemyHealth>();
        if (enemy == null || DungeonPropTargeting.IsProp(enemy) || (enemy == target && enemy.LifeVersion != targetLife)
            || !hit.Add(enemy)) return;
        var info = skill.BuildDamageInfo(skill.damageInfo, player);
        info.damage = damage;
        info.popupGroup = popupGroup;
        info.knockbackOrigin = at;
        info.knockbackFacing = -direction;
        // 빈 쉴드에서 브레이크 상태로 진입하는 요청에는 체력 피해가 없다.
        // 표식의 브레이크부터 확정하고 같은 시점의 첫 타도 다른 일곱 타처럼 한 번만 적용한다.
        bool primary = enemy == target;
        var shield = primary && cinematic != 0 ? enemy.enemyShieldSystem : null;
        if (shield != null && shield.IsBreakable && !shield.IsBreaking && shield.CurrentShield <= 0f)
        {
            var trigger = info;
            trigger.damage = 0f;
            WeaponTraitEffects.ApplyEnemyHit(enemy, trigger, point);
            if (!Running || !TargetAlive) return;
        }
        bool broken = shield != null && shield.IsBreaking;
        bool applied = WeaponTraitEffects.ApplyEnemyHit(enemy, info, point);
        if (!Running) return;
        if (primary && enemy != null && enemy.LifeVersion == targetLife)
        {
            // 차징 타격 자체로 쉴드가 소진돼도 같은 시전으로 다음 표식을 열지 않는다.
            if (skill.charged) RememberTarget();
            else if (applied && broken) rewardEarned = true;
        }
        if (applied) skill.OnHitEnemy?.Invoke(player, point);
    }

    internal static float ReturnSwing(float span) => Mathf.Min(.128f, span * .66f);

    private void Play(FeedbackDataSO feedback)
    {
        if (feedback != null) FeedbackPlayer.Instance?.PlayExact(feedback, center, Quaternion.identity, player, Silent);
    }

    private void ReleaseTime()
    {
        if (cinematic == 0) return;
        SwordFinisherCinematic.End(player, cinematic);
        cinematic = 0;
    }

    internal void Cancel()
    {
        if (!Running) return;
        Running = false;
        entering = false;
        audioTrack.End(completed);
        ReleaseTime();
        protection.End();
        if (player != null)
        {
            player.Velocity = Vector2.zero;
            player.IgnoreExternalForces = priorIgnore;
            player.LockFacing = priorLock;
        }
        visual?.Reset();
        focus = null;
        target = null;
        hit.Clear();
    }

    private void OnDestroy() => visual?.Dispose();

    private void OnDisable()
    {
        HideMarker();
        Cancel();
    }
}
