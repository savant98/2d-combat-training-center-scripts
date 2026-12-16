using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 지면 평탄화. 회전·도약·바닥 탐색을 공유하고 착탄부터 3단계 단발과 4단계 빛기둥을 분리한다.
/// </summary>
[CreateAssetMenu(menuName = "Weapon/HammerGroundFlattening")]
public class HammerGroundFlatteningWeaponSO : WeaponBaseSO, IFullChargeGearSkill
{
    [Serializable]
    public struct StageProfile
    {
        [Header("1. 360° Centrifugal Body & Hammer Spin")]
        [Min(0.10f)] public float spinDuration;
        [Min(0f)] public float spinForwardDistance;

        [Header("2. Centrifugal Leap & Apex Compression")]
        [Min(0.08f)] public float leapDuration;
        [Min(0f)] public float leapForwardDistance;
        [Min(0.4f)] public float leapJumpHeight;
        [Min(0.02f)] public float apexDuration;
        [Min(0f)] public float apexForwardDrift;

        [Header("3. Ground-Seeking Vertical Slam, Hit-Stop & Condensed Explosion")]
        [Min(10f)] public float slamStartFallSpeed;
        [Min(15f)] public float slamMaxFallSpeed;
        [Min(0f)] public float slamForwardSpeed;
        [Min(0.2f)] public float slamMaxDuration;
        [Min(0f)] public float hitStopDuration;
        [Min(0.02f)] public float impactHoldDuration;
        [Min(0.5f)] public float impactForwardReach;
        [Min(1.0f)] public float blastRadius;
        [Min(1f)] public float blastDamage;
    }

    [Header("Presentation Prefab & Feedbacks")]
    [SerializeField] private HammerGroundFlatteningEffect effectPrefab;
    [SerializeField] private FeedbackDataSO impactContactFeedback;
    [SerializeField] private FeedbackDataSO detonationFeedback;

    [Header("Stage 3 Profile (시안 A 확정 · 기어 3단계 75 게이지)")]
    [SerializeField] private StageProfile stage3Profile = new StageProfile
    {
        spinDuration = 0.42f,
        spinForwardDistance = 0.45f,
        leapDuration = 0.25f,
        leapForwardDistance = 1.75f,
        leapJumpHeight = 2.85f,
        apexDuration = 0.12f,
        apexForwardDrift = 0.12f,
        slamStartFallSpeed = 30f,
        slamMaxFallSpeed = 48f,
        slamForwardSpeed = 3.6f,
        slamMaxDuration = 1.40f,
        hitStopDuration = 0.105f,
        impactHoldDuration = 0.09f,
        impactForwardReach = 2.95f,
        blastRadius = 5.50f,
        blastDamage = 750f
    };

    [Header("Stage 4 Profile (완전 차지 · 지면 폭발과 빛기둥)")]
    [SerializeField] private StageProfile stage4Profile = new StageProfile
    {
        spinDuration = 0.42f,
        spinForwardDistance = 0.45f,
        leapDuration = 0.25f,
        leapForwardDistance = 1.75f,
        leapJumpHeight = 2.85f,
        apexDuration = HammerGroundFlatteningColumn.ApexDuration,
        apexForwardDrift = 0.12f,
        slamStartFallSpeed = 30f,
        slamMaxFallSpeed = 72f,
        slamForwardSpeed = 6.21f,
        slamMaxDuration = 1.40f,
        hitStopDuration = 0f,
        impactHoldDuration = HammerGroundFlatteningColumn.Duration,
        impactForwardReach = 3.10f,
        blastRadius = 6.10f,
        blastDamage = 950f
    };

    [SerializeField] private HammerGroundFlatteningColumn columnPrefab;
    public HammerGroundFlatteningColumn ColumnPrefab => columnPrefab;

    [Header("Targeting")]
    [SerializeField] private LayerMask enemyLayerMask;

    private static readonly Dictionary<CharacterController2D, HammerGroundFlatteningEffect> ActiveEffects = new();
    private static readonly Dictionary<CharacterController2D, int> PendingGearStages = new();
    private static readonly List<Collider2D> OverlapBuffer = new(32);

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        ActiveEffects.Clear();
        PendingGearStages.Clear();
        OverlapBuffer.Clear();
    }

    public HammerGroundFlatteningEffect EffectPrefab => effectPrefab;
    public FeedbackDataSO ImpactContactFeedback => impactContactFeedback;
    public FeedbackDataSO DetonationFeedback => detonationFeedback;
    public StageProfile Stage3 => stage3Profile;
    public StageProfile Stage4 => stage4Profile;

    public float SpinDuration => stage3Profile.spinDuration;
    public float LeapDuration => stage3Profile.leapDuration;
    public float LeapJumpHeight => stage3Profile.leapJumpHeight;
    public float ApexDuration => stage3Profile.apexDuration;
    public float HitStopDuration => stage3Profile.hitStopDuration;
    public float BlastRadius => stage3Profile.blastRadius;
    public float BlastDamage => stage3Profile.blastDamage;

    public override string PresentationWeaponName => "Hammer";
    public override bool RecoverEndsAtIdle => true;
    public override bool ControlsSkillMovement => true;

    void IFullChargeGearSkill.PrepareFullCharge(CharacterController2D actor) => PrepareGearStage(actor, 4);

    void IFullChargeGearSkill.InterruptFullCharge(CharacterController2D actor)
    {
        if (actor == null) return;
        PendingGearStages.Remove(actor);
        var fx = GetActiveEffect(actor);
        if (fx != null) fx.EndAttack();
    }

    /// <summary>시전 직전에 한 번만 예약한다. 저장된 지면 평탄화는 기본 3단계다.</summary>
    public static void PrepareGearStage(CharacterController2D actor, int gearStage)
    {
        if (actor == null) return;
        PendingGearStages[actor] = Mathf.Clamp(gearStage, 3, 4);
    }

    /// <summary>현재 플레이어가 실행 중인 지면 평탄화 연출 개체(검증·진단용 읽기 전용).</summary>
    public static HammerGroundFlatteningEffect GetActiveEffect(CharacterController2D actor)
    {
        if (actor == null) return null;
        if (ActiveEffects.TryGetValue(actor, out var fx) && fx != null && !fx.IsReturning && fx.gameObject.activeInHierarchy && fx.Owner == actor)
            return fx;
        return null;
    }

    public StageProfile GetProfile(int gearStage) => gearStage >= 4 ? stage4Profile : stage3Profile;

    public override void OnWindupStarted(CharacterController2D controller)
    {
        if (controller == null || effectPrefab == null || WorldEntityPool.Instance == null) return;

        var prev = GetActiveEffect(controller);
        if (prev != null) prev.AbortFromOwner();

        int gearStage = ResolvePendingGearStage(controller, consume: false);
        StageProfile profile = GetProfile(gearStage);
        bool fromGearCharge = gearStage == 4 || DetectFromGearCharge(controller as PlayerController);
        int facing = controller.Facing >= 0 ? 1 : -1;

        HammerGroundFlatteningEffect fx = WorldEntityPool.Instance.Spawn(effectPrefab, controller.transform.position, Quaternion.identity);
        fx.BeginSkill(controller, this, facing, gearStage, fromGearCharge, profile.blastRadius);
        ActiveEffects[controller] = fx;
    }

    public override IEnumerator WeaponUseSequence(CharacterController2D controller, Action forceRecover = null)
    {
        PlayerController player = controller as PlayerController;
        if (player == null || player.Motor == null)
        {
            forceRecover?.Invoke();
            yield break;
        }

        int gearStage = ResolvePendingGearStage(player, consume: true);
        bool full = gearStage == 4;
        StageProfile profile = GetProfile(gearStage);
        PlayerWeaponAbility attack = player.AbilityManager != null ? player.AbilityManager.AttackAbility : null;
        int facing = player.Facing >= 0 ? 1 : -1;

        HammerGroundFlatteningEffect fx = GetActiveEffect(player);
        if (fx == null && effectPrefab != null && WorldEntityPool.Instance != null)
        {
            fx = WorldEntityPool.Instance.Spawn(effectPrefab, player.transform.position, Quaternion.identity);
            fx.BeginSkill(player, this, facing, gearStage, false, profile.blastRadius);
            ActiveEffects[player] = fx;
        }

        var blastHitSet = new HashSet<EnemyHealth>();

        player.GravityOn = false;
        player.IgnoreExternalForces = true;
        player.Velocity = Vector2.zero;

        // =====================================================================
        // PHASE 1: 콘티 1 — 몸 360° 회전 + 초중량 해머 3D 원심 회전 (0.42s, +0.45칸 전진)
        // =====================================================================
        if (fx != null) fx.EnterSpin(profile.spinDuration);
        float spinElapsed = 0f;
        float prevSpinFwd = 0f;
        while (spinElapsed < profile.spinDuration && (attack == null || attack.AttackPhase == AbilityState.Execute))
        {
            float dt = Mathf.Max(Time.deltaTime, 1e-4f);
            spinElapsed = Mathf.Min(profile.spinDuration, spinElapsed + dt);
            float u = Mathf.Clamp01(spinElapsed / profile.spinDuration);

            float targetFwd = profile.spinForwardDistance * Mathf.Pow(u, 1.35f);
            float vx = facing * ((targetFwd - prevSpinFwd) / dt);
            prevSpinFwd = targetFwd;
            player.Velocity = new Vector2(vx, 0f);
            yield return null;
        }

        // =====================================================================
        // PHASE 2a: 콘티 2 — 원심력 전환 수직 도약 (0.25s, +1.75칸 전진, +2.85칸 점프!)
        // =====================================================================
        if (fx != null) fx.EnterLeap(profile.leapDuration);
        float leapElapsed = 0f;
        float prevLeapFwd = 0f;
        float prevLeapUp = 0f;
        while (leapElapsed < profile.leapDuration && (attack == null || attack.AttackPhase == AbilityState.Execute))
        {
            float dt = Mathf.Max(Time.deltaTime, 1e-4f);
            if (full && Time.timeScale <= 0f) { yield return null; continue; }
            leapElapsed = Mathf.Min(profile.leapDuration, leapElapsed + dt);
            if (full && fx != null) fx.Column?.DarkenAir(profile.leapDuration - leapElapsed);
            float u = Mathf.Clamp01(leapElapsed / profile.leapDuration);

            float targetFwd = profile.leapForwardDistance * (1f - Mathf.Pow(1f - u, 1.85f));
            float targetUp = profile.leapJumpHeight * Mathf.Pow(Mathf.Sin(u * Mathf.PI * 0.5f), 0.70f);
            float vx = facing * ((targetFwd - prevLeapFwd) / dt);
            float vy = (targetUp - prevLeapUp) / dt;
            prevLeapFwd = targetFwd;
            prevLeapUp = targetUp;
            player.Velocity = new Vector2(vx, vy);
            yield return null;
        }

        // =====================================================================
        // PHASE 2b: 정점 체공. 4단계는 시안의 1프레임만 치켜들고 즉시 내려친다.
        // =====================================================================
        if (fx != null) fx.EnterApex(profile.apexDuration);
        float apexElapsed = 0f;
        if (full && fx != null) fx.Column?.DarkenAir(-profile.apexDuration);
        while (apexElapsed < profile.apexDuration && (attack == null || attack.AttackPhase == AbilityState.Execute))
        {
            float dt = Mathf.Max(Time.deltaTime, 1e-4f);
            if (full && Time.timeScale <= 0f) { yield return null; continue; }
            float previousU = apexElapsed / profile.apexDuration;
            apexElapsed = Mathf.Min(profile.apexDuration, apexElapsed + dt);
            float u = Mathf.Clamp01(apexElapsed / profile.apexDuration);
            float driftSpeed = (profile.apexForwardDrift / Mathf.Max(0.02f, profile.apexDuration)) * (1f - u);
            if (full) driftSpeed = profile.apexForwardDrift * (u - previousU) * (1f - .5f * (u + previousU)) / dt;
            player.Velocity = new Vector2(facing * driftSpeed, 0f);
            yield return null;
        }

        // =====================================================================
        // PHASE 3a: 콘티 3 — 바닥 탐색 초가속 수직 내려찍기 (공중 시전이어도 IsGrounded까지 강하!)
        // =====================================================================
        float estFloorDist = EstimateFloorDistance(player);
        float estSlamDur = Mathf.Clamp(estFloorDist / Mathf.Max(1f, (profile.slamStartFallSpeed + profile.slamMaxFallSpeed) * 0.5f), 0.115f, 0.45f);
        // 보통 높이는 4프레임, 높은 곳에서 사용하면 모터의 실제 착지까지 최대 속도로 더 내려간다.
        if (full) estSlamDur = Mathf.Max(HammerGroundFlatteningColumn.DescentDuration,
            1.22f * estFloorDist / profile.slamMaxFallSpeed);
        if (fx != null) fx.EnterSlam(estSlamDur);

        float slamElapsed = 0f;
        bool landed = false;
        while (slamElapsed < profile.slamMaxDuration && (attack == null || attack.AttackPhase == AbilityState.Execute))
        {
            float dt = Time.deltaTime;
            if (full && dt <= 0f) { yield return null; continue; }
            slamElapsed += dt;

            float accelU = Mathf.Clamp01(slamElapsed / 0.125f);
            float fallSpeed = Mathf.Lerp(profile.slamStartFallSpeed, profile.slamMaxFallSpeed, accelU);
            if (full)
            {
                float down = Mathf.Clamp01(slamElapsed / estSlamDur);
                float speed = estFloorDist / estSlamDur * 1.22f * Mathf.Pow(down, .22f);
                fallSpeed = Mathf.Clamp(speed, profile.slamStartFallSpeed, profile.slamMaxFallSpeed);
                if (down >= 1f) fallSpeed = profile.slamMaxFallSpeed;
            }
            player.Velocity = new Vector2(facing * profile.slamForwardSpeed, -fallSpeed);

            float floorDist = EstimateFloorDistance(player);
            if (full || floorDist <= 2.6f || slamElapsed >= 0.04f)
                if (fx != null) fx.TriggerSlamSwingSound();

            if (slamElapsed >= Time.fixedDeltaTime && player.IsGrounded)
            {
                landed = true;
                break;
            }
            yield return null;
        }

        // =====================================================================
        // PHASE 3b: 실제 착탄점에서 단계별 연출과 피해 판정을 시작한다.
        // =====================================================================
        player.Velocity = Vector2.zero;
        Vector3 impactPos = ComputeGroundImpactPoint(player, facing, profile.impactForwardReach);
        if (full)
        {
            // 낙하 한도 안에 발판을 찾지 못하면 공중에 지면 폭발을 만들지 않는다.
            if (landed)
                yield return ColumnSequence(player, attack, fx, impactPos, facing, profile, blastHitSet);
            FinishImpact(player, fx, forceRecover);
            yield break;
        }

        ContactFilter2D enemyFilter = BuildEnemyFilter();
        Vector2 blastQueryCenter = (Vector2)impactPos + new Vector2(0f, 0.70f);
        Vector2 knockOrigin = player.transform.position;
        if (fx != null) fx.EnterHitStop(impactPos, profile.hitStopDuration, landed);

        if (impactContactFeedback != null && FeedbackPlayer.Instance != null)
            FeedbackPlayer.Instance.PlayExact(impactContactFeedback, impactPos, Quaternion.identity, player);

        // 착탄 프레임 즉시 광역 적중 적용 (히트스톱 동안 피격 경직 정지 → 해제와 동시에 강경직 폭발 발사!)
        ApplyBlastSweep(player, blastQueryCenter, knockOrigin, facing, profile, enemyFilter, blastHitSet);

        // 실시간(unscaledDeltaTime) 히트스톱 대기 (일시정지 존중)
        float stopRealtime = 0f;
        while (stopRealtime < profile.hitStopDuration && (attack == null || attack.AttackPhase == AbilityState.Execute))
        {
            player.Velocity = Vector2.zero;
            if (GameTimeController.Instance == null || !GameTimeController.Instance.IsPaused)
                stopRealtime += Time.unscaledDeltaTime;
            yield return null;
        }

        // =====================================================================
        // PHASE 3c: 고밀도 응축 대폭발 해방 + 강카메라 진동 + 착탄 유지 스윕
        // =====================================================================
        if (attack == null || attack.AttackPhase == AbilityState.Execute)
        {
            if (fx != null) fx.EnterDetonation(profile.impactHoldDuration);
            if (detonationFeedback != null && FeedbackPlayer.Instance != null)
                FeedbackPlayer.Instance.PlayExact(detonationFeedback, impactPos, Quaternion.identity, player);

            ApplyBlastSweep(player, blastQueryCenter, knockOrigin, facing, profile, enemyFilter, blastHitSet);

            float holdElapsed = 0f;
            while (holdElapsed < profile.impactHoldDuration && (attack == null || attack.AttackPhase == AbilityState.Execute))
            {
                holdElapsed += Time.deltaTime;
                player.Velocity = Vector2.zero;
                ApplyBlastSweep(player, blastQueryCenter, knockOrigin, facing, profile, enemyFilter, blastHitSet);
                yield return null;
            }
        }

        FinishImpact(player, fx, forceRecover);
    }

    private void FinishImpact(PlayerController player, HammerGroundFlatteningEffect fx, Action forceRecover)
    {
        player.Velocity = Vector2.zero;
        player.IgnoreExternalForces = false;
        player.GravityOn = true;
        if (fx != null) fx.EnterRecover(recoverTime);
        forceRecover?.Invoke();
    }

    private IEnumerator ColumnSequence(PlayerController player, PlayerWeaponAbility attack, HammerGroundFlatteningEffect fx,
        Vector3 point, int facing, StageProfile profile, HashSet<EnemyHealth> hit)
    {
        const int hits = HammerGroundFlatteningColumn.Hits;
        const float delay = HammerGroundFlatteningColumn.Delay;
        const float height = HammerGroundFlatteningColumn.Height;
        Vector2 center = (Vector2)point + Vector2.up * (height * .5f);
        Vector2 size = new Vector2(profile.blastRadius * 2f, height);
        LayerMask targetLayers = ResolveEnemyLayerMask();
        var results = new Collider2D[32];
        var rewarded = new HashSet<EnemyHealth>();
        int tick = 0;
        float age = 0f;
        if (fx != null) fx.EnterColumnImpact(point, profile.impactHoldDuration);
        while (attack == null || attack.AttackPhase == AbilityState.Execute)
        {
            player.Velocity = Vector2.zero;
            if (Time.timeScale <= 0f) { yield return null; continue; }
            if (fx != null) fx.UpdateColumn(age);
            // 프레임이 길어도 예정된 타격 수는 유지한다. 같은 적의 여러 콜라이더는 한 번만 센다.
            while (tick < hits && age + .0001f >= delay + tick * HammerGroundFlatteningColumn.Interval)
            {
                if (fx != null) fx.PulseColumn(tick);
                bool final = ++tick == hits;
                int count;
                while ((count = player.Motor.OverlapAttackBox(center, size, 0f, results, targetLayers)) == results.Length)
                    Array.Resize(ref results, results.Length * 2);
                hit.Clear();
                for (int i = 0; i < count; i++)
                {
                    var enemy = ResolveEnemyHealth(results[i]);
                    if (enemy == null || !hit.Add(enemy)) continue;
                    var info = BuildBlastDamage(player, profile.blastDamage / hits, player.transform.position, final ? facing : 0);
                    if (!final) info.staggerStrength = StaggerStrength.Light;
                    info.hitRewardScale = 1f / hits;
                    Vector2 pos = results[i].bounds.center;
                    if (WeaponTraitEffects.ApplyEnemyHit(enemy, info, pos) && rewarded.Add(enemy))
                        OnHitEnemy?.Invoke(player, pos);
                }
            }
            if (age >= delay + profile.impactHoldDuration) break;
            yield return null;
            if (Time.timeScale > 0f) age += Time.unscaledDeltaTime;
        }
    }

    private void ApplyBlastSweep(
        PlayerController player, Vector2 queryCenter, Vector2 knockOrigin, int facing,
        StageProfile profile, ContactFilter2D enemyFilter, HashSet<EnemyHealth> blastHitSet)
    {
        int count = player.Motor.OverlapAttackCircle(queryCenter, profile.blastRadius, enemyFilter, OverlapBuffer);
        for (int i = 0; i < count; i++)
        {
            EnemyHealth eh = ResolveEnemyHealth(OverlapBuffer[i]);
            if (eh == null || !blastHitSet.Add(eh)) continue;

            DamageInfo info = BuildBlastDamage(player, profile.blastDamage, knockOrigin, facing);
            Vector2 hitPt = OverlapBuffer[i].bounds.center;
            if (WeaponTraitEffects.ApplyEnemyHit(eh, info, hitPt))
                OnHitEnemy?.Invoke(player, hitPt);
        }
    }

    private DamageInfo BuildBlastDamage(PlayerController player, float dmg, Vector2 origin, int facing)
    {
        DamageInfo info = WithSource(damageInfo, player);
        info.damage = dmg > 0f ? dmg : damageInfo.damage;
        info.damageType = DamageType.Skill;
        info.canStagger = true;
        info.staggerStrength = StaggerStrength.Heavy;
        info.bypassEliteSuperArmor = true;
        info.hitRewardScale = 1f;
        info.knockbackOrigin = origin;
        info.knockbackFacing = facing;
        info.popupGroup = NewPopupGroup();
        return info;
    }

    private static int ResolvePendingGearStage(CharacterController2D actor, bool consume)
    {
        if (actor != null && PendingGearStages.TryGetValue(actor, out int stage))
        {
            if (consume) PendingGearStages.Remove(actor);
            return Mathf.Clamp(stage, 3, 4);
        }
        return 3;
    }

    private static bool DetectFromGearCharge(PlayerController player)
    {
        if (player == null || player.AbilityManager == null || player.AbilityManager.AttackAbility == null)
            return false;
        var gv = player.AbilityManager.AttackAbility.GearVisual;
        return gv != null && gv.IsShowing;
    }

    private LayerMask ResolveEnemyLayerMask()
    {
        return enemyLayerMask.value != 0 ? enemyLayerMask.value : LayerMask.GetMask("Enemy");
    }

    private ContactFilter2D BuildEnemyFilter()
    {
        var filter = new ContactFilter2D();
        filter.SetLayerMask(ResolveEnemyLayerMask());
        filter.useTriggers = true;
        return filter;
    }

    private static EnemyHealth ResolveEnemyHealth(Collider2D col)
    {
        if (col == null) return null;
        EnemyHealth eh = col.GetComponent<EnemyHealth>();
        return eh != null ? eh : col.GetComponentInParent<EnemyHealth>();
    }

    private static float EstimateFloorDistance(PlayerController player)
    {
        if (player == null || player.Motor == null) return 3f;
        Vector2 origin = player.transform.position;
        RaycastHit2D hit = player.Motor.RaycastFloorBelow(origin, 0.25f, 24f);
        if (hit.collider == null) return 6f;
        float footOffset = 0.75f;
        Collider2D bodyCol = player.GetComponent<Collider2D>();
        if (bodyCol != null) footOffset = origin.y - bodyCol.bounds.min.y;
        return Mathf.Max(0f, (origin.y - footOffset) - hit.point.y);
    }

    private static Vector3 ComputeGroundImpactPoint(PlayerController player, int facing, float forwardReach)
    {
        Vector3 p = player.transform.position;
        float feetY = p.y - 0.75f;
        Collider2D bodyCol = player.GetComponent<Collider2D>();
        if (bodyCol != null) feetY = bodyCol.bounds.min.y;

        float reach = forwardReach;
        RaycastHit2D wall = player.Motor.RaycastEnvironment(p, Vector2.right * facing, reach);
        if (wall.collider != null)
            reach = Mathf.Max(0.35f, wall.distance - 0.25f);

        Vector2 probeOrigin = new Vector2(p.x + facing * reach, p.y + 0.40f);
        RaycastHit2D hit = player.Motor.RaycastFloorBelow(probeOrigin, 0.40f, 3.2f);
        if (hit.collider != null)
            return new Vector3(probeOrigin.x, hit.point.y, p.z);
        return new Vector3(p.x + facing * reach, feetY, p.z);
    }
}
