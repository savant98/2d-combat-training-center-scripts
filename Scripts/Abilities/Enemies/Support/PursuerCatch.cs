using System.Collections.Generic;
using UnityEngine;

// 추적자(Pursuer) 잡기 판정·피해·밀어내기·물러남(순수 C#). 잡기 돌진(PursuerLungeAbility)·광폭 재덮치기(PursuerRepounceAbility)·
// 천장 낙하(PursuerCeilingDropAbility)가 같은 잡기 규칙('잡히면 최대 체력 35%, 광폭 50%')을 함께 쓴다. 톱날 찌르기는 비율 피해·밀어내기 보조만 쓴다.
// - 생성: 패턴의 첫 OnWindupStart에서 만든다(AiAbility.controller는 AiBrain.Start → Initialize에서야 들어온다).
// - 판정: 모터의 OverlapAttackBox만 쓴다(Physics2D 직접 질의 없음). 한 번의 시도(Begin) 안에서 Player마다 한 번만 잡기를 시도한다.
// - 피해: 최대 체력 비율(RatioDamage). 반격·무적·구속 보호로 막히면(PlayerHealth.OnDamaged가 오지 않으면) 잡지 못한 것이다.
// - 물러남: 잡은 뒤 catchPoseSeconds 동안 잡기 자세로 멈췄다가, 물러날 자리를 한 번 정하고 머리부터(돌아서서) 그쪽으로 간다.
// - Feedback은 쓸 때마다 FeedbackPlayer.Instance를 읽는다(생성 시점에 Instance가 없어도 된다).
public sealed class PursuerCatch
{
    // 물러날 자리 쪽으로 돌아서는 문턱(목표 방향이 정면과 반대인 정도). 작을수록 빨리 돌아서 머리부터 달아난다.
    private const float RetreatFaceThreshold = .2f;
    // 첫 물러남 방향(옆 + 위 .45)이 이 비율보다 짧게 막히면 수평·가파른 위 방향도 시험해 가장 멀리 갈 수 있는 쪽을 고른다.
    private const float RetreatShortRatio = .6f;

    private readonly EnemyController controller;
    private readonly PursuerUnit unit;
    private readonly Collider2D[] hits = new Collider2D[8];
    private readonly HashSet<PlayerHealth> tried = new();
    private bool berserk;
    private bool landed;
    private bool retreatPlanned;
    private Vector2 retreatGoal;

    public PursuerCatch(EnemyController controller, PursuerUnit unit)
    {
        this.controller = controller;
        this.unit = unit;
    }

    /// <summary>이번 시도에서 Player에게 잡기 피해가 실제로 들어갔다.</summary>
    public bool Caught { get; private set; }
    /// <summary>이 판정기로 잡은 누적 횟수(검증용).</summary>
    public int CatchCount { get; private set; }
    /// <summary>이번 시도가 광폭 값(광폭 잡기 비율·고정 피해)을 쓰는가.</summary>
    public bool Berserk => berserk;
    /// <summary>마지막으로 정한 물러날 자리(월드). 아직 정하지 않았으면 zero.</summary>
    public Vector2 LastRetreatGoal => retreatGoal;
    /// <summary>잡은 뒤 회수 전체 시간(잡기 자세 + 물러남).</summary>
    public static float RecoverSeconds(PursuerLungeDataSO s) => s == null ? 0f : Mathf.Max(0f, s.catchPoseSeconds) + Mathf.Max(0f, s.retreatSeconds);

    /// <summary>새 시도를 시작한다(시도한 Player 목록·잡음·물러남 계획을 지운다).</summary>
    public void Begin(bool berserk)
    {
        this.berserk = berserk;
        tried.Clear();
        Caught = false;
        landed = false;
        retreatPlanned = false;
    }

    /// <summary>
    /// 회전 상자(center, size, angle도) 안의 Player에게 잡기를 시도한다(모터 OverlapAttackBox). 이번 시도에서 잡았으면 true.
    /// angle은 상자의 길이 방향(돌진·낙하 방향)이며, 밀어낼 쪽을 정할 수 없을 때 이 방향의 가로 성분을 쓴다.
    /// </summary>
    public bool Sweep(PursuerLungeDataSO s, Vector2 center, Vector2 size, float angle, LayerMask playerLayer)
    {
        if (Caught) return true;
        if (s == null || controller == null || controller.Motor == null) return false;
        RaycastMotor2D.InvalidateAttackQuerySync();
        int count = controller.Motor.OverlapAttackBox(center, size, angle, hits, playerLayer);
        for (int i = 0; i < count && !Caught; i++)
        {
            var health = hits[i] != null ? hits[i].GetComponentInParent<PlayerHealth>() : null;
            if (health != null && tried.Add(health)) TryCatch(s, health, angle);
        }
        return Caught;
    }

    private void TryCatch(PursuerLungeDataSO s, PlayerHealth health, float angle)
    {
        var info = berserk ? s.berserkCatchDamageInfo : s.catchDamageInfo;
        float ratio = berserk ? s.berserkCatchMaxHealthRatio : s.catchMaxHealthRatio;
        info.damage = RatioDamage(health, ratio, info.damage, s.catchIgnoresDifficulty);
        if (!(info.damage > 0f) || !controller.CanDealContactDamage) return;
        info.sourceOwner = controller;
        landed = false;
        health.OnDamaged += OnPlayerDamaged;
        try { health.TakeDamage(info, controller.transform.position); }
        finally { health.OnDamaged -= OnPlayerDamaged; }
        if (!landed) return;   // 반격·무적·구속 보호 등으로 막혔다.
        Caught = true;
        CatchCount++;
        controller.Velocity = Vector2.zero;
        Vector2 away = (Vector2)health.transform.position - (Vector2)controller.transform.position;
        if (Mathf.Abs(away.x) <= .05f) away = new Vector2(Mathf.Cos(angle * Mathf.Deg2Rad) >= 0f ? 1f : -1f, 0f);
        Push(health, away, s.pushForce, s.pushLift);
        var feedback = FeedbackPlayer.Instance;
        if (feedback != null) feedback.Play(s.catchFeedback, health.transform.position, controller);
        if (unit != null) unit.NotifyCaught();
    }

    private void OnPlayerDamaged(WeaponBaseSO.DamageInfo info) => landed = true;

    /// <summary>
    /// 최대 체력 비율 피해: ratio > 0이면 ratio × Player 최대 체력(ignoreDifficulty면 난이도 배율로 나눠, PlayerHealth가 다시 곱한 결과가 정확히 그 비율이 되게),
    /// ratio ≤ 0이면 fixedDamage(DamageInfo의 고정 피해)를 그대로 쓴다.
    /// </summary>
    public static float RatioDamage(PlayerHealth player, float ratio, float fixedDamage, bool ignoreDifficulty)
    {
        if (!(ratio > 0f) || player == null) return fixedDamage;
        float damage = ratio * Mathf.Max(0f, player.maxHP);
        if (ignoreDifficulty)
        {
            float multiplier = DifficultyRules.IncomingDamageMultiplier(DataManager.Difficulty);
            if (multiplier > 1e-4f) damage /= multiplier;
        }
        return damage;
    }

    /// <summary>
    /// Player를 dir의 가로 쪽으로 미는 외력(가로 force, 세로 lift 이상)으로 바꾼다. 피격 넉백은 Player가 바라보는 방향을 따르므로
    /// 추적자 반대쪽으로 미는 값으로 덮는다(외력 상한·감쇠는 기존 CharacterController2D). 잡기와 톱날 찌르기가 함께 쓴다.
    /// </summary>
    public static void Push(PlayerHealth player, Vector2 dir, float force, float lift)
    {
        if (player == null) return;
        var owner = player.GetComponentInParent<PlayerController>();
        if (owner == null) return;
        float side = Mathf.Abs(dir.x) > .05f ? Mathf.Sign(dir.x) : 1f;
        var want = new Vector2(side * Mathf.Max(0f, force), Mathf.Max(owner.externalForce.y, Mathf.Max(0f, lift)));
        owner.AddKnockback(want - owner.externalForce);
    }

    /// <summary>
    /// 물러날 자리: Player 반대쪽 옆 + 위(.45)로 retreatDistance(몸이 지형 앞 bodyMargin에서 멈추는 거리)만큼.
    /// 그 방향이 짧게 막히면 수평·가파른 위 방향도 시험해 가장 멀리 갈 수 있는 쪽을 고른다(모터 CastBody).
    /// </summary>
    public Vector2 RetreatGoal(PursuerLungeDataSO s, Vector2 self, Vector2 fallbackDir, Transform target)
    {
        if (s == null) return self;
        float dx = target != null && target.gameObject.activeInHierarchy ? self.x - target.position.x : -fallbackDir.x;
        float side = Mathf.Abs(dx) > .05f ? Mathf.Sign(dx) : (fallbackDir.x >= 0f ? -1f : 1f);
        float wanted = Mathf.Max(0f, s.retreatDistance);
        Vector2 best = new Vector2(side, .45f).normalized;
        float bestAllowed = SkyFencerFlight.ClearBody(controller, self, best, wanted, s.bodyMargin, out _);
        if (bestAllowed < wanted * RetreatShortRatio)
        {
            Vector2 flat = new(side, 0f), steep = new Vector2(side, 1f).normalized;
            float allowedFlat = SkyFencerFlight.ClearBody(controller, self, flat, wanted, s.bodyMargin, out _);
            float allowedSteep = SkyFencerFlight.ClearBody(controller, self, steep, wanted, s.bodyMargin, out _);
            if (allowedFlat > bestAllowed) { best = flat; bestAllowed = allowedFlat; }
            if (allowedSteep > bestAllowed) { best = steep; bestAllowed = allowedSteep; }
        }
        return self + best * bestAllowed;
    }

    /// <summary>
    /// 잡은 뒤 회수(매 프레임): elapsed가 catchPoseSeconds보다 작으면 잡기 자세(Stance Grab)로 멈추고,
    /// 그 뒤 물러날 자리를 한 번 정해 머리부터(돌아서서) retreatSpeed로 간다. 물러남 시간은 잡기 자세 뒤부터 retreatSeconds다.
    /// </summary>
    public void UpdateRecover(PursuerLungeDataSO s, float elapsed, SpiderRig rig, Transform target, Vector2 fallbackDir)
    {
        if (s == null || controller == null) return;
        float dt = Time.deltaTime;
        if (elapsed < s.catchPoseSeconds)
        {
            controller.Velocity = Vector2.MoveTowards(controller.Velocity, Vector2.zero, 60f * dt);
            if (rig != null) rig.RequestedStance = SpiderRig.Stance.Grab;
            return;
        }
        Vector2 self = controller.transform.position;
        if (!retreatPlanned)
        {
            retreatPlanned = true;
            retreatGoal = RetreatGoal(s, self, fallbackDir, target);
            if (rig != null)
            {
                rig.RequestedStance = SpiderRig.Stance.Walk;
                rig.LockFacing = false;
            }
            if (unit != null) unit.SetPose(PursuerUnit.Pose.Retreat);
        }
        Vector2 toGoal = retreatGoal - self;
        float distance = toGoal.magnitude;
        Vector2 desired = distance > .02f ? toGoal / distance * Mathf.Min(s.retreatSpeed, distance * 4f) : Vector2.zero;
        controller.Velocity = Vector2.MoveTowards(controller.Velocity, desired, 40f * dt);
        if (rig != null) rig.WantDir = desired;
        if (distance > .3f) PursuerPounce.FaceToward(controller, rig, retreatGoal, RetreatFaceThreshold);
    }
}
