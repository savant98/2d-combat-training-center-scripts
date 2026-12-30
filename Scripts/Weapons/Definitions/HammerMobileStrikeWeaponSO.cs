using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 해머 기어 2단계 [기동타격] 무기 SO.
/// - 기존 회전해머(SpinningHammerShot)는 삭제하지 않고 별도 보존한다.
/// - 기어 2단계 충전 상태에서 0ms 틈새 없이 연계되어 플레이어 코어 중심 에너지 돌진 태클(12.0칸 · 0.375s · 5.2×4.0칸 판정)로 적을 끌어모은 뒤,
///   전진 관성 상향 쳐올리기(+2.25칸 전진, +2.75칸 도약, 반경 3.90칸) → 공중에서 시전해도 바닥(IsGrounded)까지 급강하 내려찍기(하강 스윕 반경 3.40칸) →
///   기어 2단 응축 유체 파동 대폭발(반경 5.20칸 · 경직: 강)로 마무리한다.
/// - 모든 이동은 controller.Velocity → FixedUpdate → RaycastMotor2D.Move 단일 경로만 사용하며,
///   공격 범위 질의는 controller.Motor.OverlapAttackBox / OverlapAttackCircle만 사용한다.
/// - 일반 적과 추가 속성 엘리트는 끌고 간다. 강적·보스·훈련 더미는 쉴드가 닿은 자리에서 최대 3회 타격한다.
/// </summary>
[CreateAssetMenu(menuName = "Weapon/HammerMobileStrike")]
public class HammerMobileStrikeWeaponSO : WeaponBaseSO
{
    [Header("Presentation Prefab & Feedback")]
    [SerializeField] private HammerMobileStrikeEffect effectPrefab;
    [SerializeField] private FeedbackDataSO tackleHitFeedback;
    [SerializeField] private FeedbackDataSO uppercutHitFeedback;
    [SerializeField] private FeedbackDataSO impactExplosionFeedback;

    [Header("1. Core-Centered Energy Dash Tackle (12 Platforms / 0.375s)")]
    [SerializeField, Min(0.5f)] private float dashDistance = 12.0f;
    [SerializeField, Min(4f)] private float dashSpeed = 32.0f;
    [SerializeField, Min(0f)] private float tackleEndPauseDuration = 0.14f;
    [SerializeField] private Vector2 tackleHitboxSize = new Vector2(5.2f, 4.0f);
    [SerializeField] private float tackleHitboxForwardOffset = 1.70f;
    [SerializeField, Min(0f)] private float tackleDamage = 20f;

    // HammerMobileStrikeWind의 쉴드 앞끝. 일반 적을 모으는 판정은 이보다 넓다.
    private const float ShieldReach = 146f / 64f;
    private const float ContactTolerance = 0.01f;
    // 피격 포즈로 더미의 충돌체가 작아져도 이미 닿은 연타가 끊기지 않도록 한다.
    private const float RepeatContactTolerance = 0.25f;
    private const int MaxTackleHits = 3;
    private const float TackleHitInterval = 0.10f;
    private static readonly WaitForFixedUpdate NextPhysicsStep = new();

    [Header("2. Inertial Forward Rising Uppercut")]
    [SerializeField, Min(0.05f)] private float uppercutDuration = 0.23f;
    [SerializeField, Min(0f)] private float uppercutForwardDistance = 2.25f;
    [SerializeField, Min(0.2f)] private float uppercutJumpHeight = 2.75f;
    [SerializeField, Min(0.5f)] private float uppercutRadius = 3.90f;
    [SerializeField] private Vector2 uppercutCenterOffset = new Vector2(1.15f, 0.25f);
    [SerializeField, Min(0f)] private float uppercutDamage = 35f;

    [Header("3. Apex Hang & Ground-Seeking Dive Slam Explosion")]
    [SerializeField, Min(0.01f)] private float apexDuration = 0.15f;
    [SerializeField, Min(10f)] private float slamStartFallSpeed = 30f;
    [SerializeField, Min(15f)] private float slamMaxFallSpeed = 44f;
    [SerializeField, Min(0f)] private float slamForwardSpeed = 3.8f;
    [SerializeField, Min(0.2f)] private float slamMaxDuration = 1.40f;
    [SerializeField, Min(0.5f)] private float slamSweepRadius = 3.40f;
    [SerializeField, Min(0.5f)] private float blastRadius = 5.20f;
    [SerializeField] private float impactForwardReach = 2.10f;
    [SerializeField, Min(0f)] private float blastDamage = 95f;
    [SerializeField, Min(0.02f)] private float impactHoldDuration = 0.09f;

    [Header("Targeting")]
    [SerializeField] private LayerMask enemyLayerMask;

    private static readonly Dictionary<CharacterController2D, HammerMobileStrikeEffect> ActiveEffects = new();
    private static readonly Collider2D[] BoxOverlapBuffer = new Collider2D[32];
    private static readonly List<Collider2D> OverlapBuffer = new(24);

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        ActiveEffects.Clear();
        Array.Clear(BoxOverlapBuffer, 0, BoxOverlapBuffer.Length);
        OverlapBuffer.Clear();
    }

    public HammerMobileStrikeEffect EffectPrefab => effectPrefab;
    public float DashDistance => dashDistance;
    public float DashSpeed => dashSpeed;
    public float TackleEndPauseDuration => tackleEndPauseDuration;
    public float ApexDuration => apexDuration;
    public Vector2 TackleHitboxSize => tackleHitboxSize;
    public float TackleHitboxForwardOffset => tackleHitboxForwardOffset;
    public float UppercutRadius => uppercutRadius;
    public float SlamSweepRadius => slamSweepRadius;
    public float BlastRadius => blastRadius;

    public override string PresentationWeaponName => "Hammer";
    public override bool RecoverEndsAtIdle => true;
    public override bool ControlsSkillMovement => true;

    /// <summary>현재 플레이어가 실행 중인 기동타격 연출 개체(검증·진단용 읽기 전용).</summary>
    public static HammerMobileStrikeEffect GetActiveEffect(CharacterController2D actor)
    {
        if (actor == null) return null;
        if (ActiveEffects.TryGetValue(actor, out var fx) && fx != null && !fx.IsReturning && fx.gameObject.activeInHierarchy && fx.Owner == actor)
            return fx;
        return null;
    }

    public override void OnWindupStarted(CharacterController2D controller)
    {
        if (controller == null || effectPrefab == null || WorldEntityPool.Instance == null) return;

        // 이전 잔여 연출이 있으면 정리
        var prev = GetActiveEffect(controller);
        if (prev != null) prev.AbortFromOwner();

        int facing = controller.Facing >= 0 ? 1 : -1;
        HammerMobileStrikeEffect fx = WorldEntityPool.Instance.Spawn(effectPrefab, controller.transform.position, Quaternion.identity);
        fx.BeginSkill(controller, this, facing, blastRadius);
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

        PlayerWeaponAbility attack = player.AbilityManager != null ? player.AbilityManager.AttackAbility : null;
        int facing = player.Facing >= 0 ? 1 : -1;
        HammerMobileStrikeEffect fx = GetActiveEffect(player);
        if (fx == null && effectPrefab != null && WorldEntityPool.Instance != null)
        {
            fx = WorldEntityPool.Instance.Spawn(effectPrefab, player.transform.position, Quaternion.identity);
            fx.BeginSkill(player, this, facing, blastRadius);
            ActiveEffects[player] = fx;
        }

        ContactFilter2D enemyFilter = BuildEnemyFilter();
        var carried = new List<EnemyController>(8);
        var tackleHitSet = new HashSet<EnemyHealth>();
        var uppercutHitSet = new HashSet<EnemyHealth>();
        var blastHitSet = new HashSet<EnemyHealth>();

        player.GravityOn = false;
        player.IgnoreExternalForces = true;
        player.Velocity = Vector2.zero;

        // =====================================================================
        // PHASE 1: 플레이어 코어 중심 12.0칸 에너지 돌진 태클 (0.375s · 5.2 × 4.0칸 판정)
        // =====================================================================
        float tackleMaxTime = Mathf.Max(0.22f, dashDistance / Mathf.Max(1f, dashSpeed) + 0.06f);
        if (fx != null) fx.EnterTackle(dashDistance / Mathf.Max(1f, dashSpeed));

        Vector2 dashStart = player.transform.position;
        float lastX = dashStart.x;
        float stuckElapsed = 0f;
        float tackleElapsed = 0f;
        EnemyHealth contact = null;
        Vector2 contactPoint = default;

        while (tackleElapsed < tackleMaxTime && (attack == null || attack.AttackPhase == AbilityState.Execute))
        {
            float dt = Time.fixedDeltaTime;
            tackleElapsed += dt;

            float moved = (player.transform.position.x - dashStart.x) * facing;
            float remaining = dashDistance - moved;

            // 벽에 막혀 더 전진할 수 없으면 태클을 끝낸다.
            if (Mathf.Abs(player.transform.position.x - lastX) < 0.002f && tackleElapsed > Time.fixedDeltaTime * 2f)
            {
                stuckElapsed += dt;
                if (stuckElapsed >= Time.fixedDeltaTime * 3.5f) break;
            }
            else
            {
                stuckElapsed = 0f;
            }
            lastX = player.transform.position.x;

            // 질의 순서와 무관하게 가장 가까운 앞면까지 이번 물리 틱의 이동량을 제한한다.
            float nearest = float.PositiveInfinity;
            EnemyHealth blocker = null;
            int count = QueryTackle(player, facing);
            for (int i = 0; i < count; i++)
            {
                Collider2D hit = BoxOverlapBuffer[i];
                EnemyHealth eh = ResolveEnemyHealth(hit);
                if (eh == null || tackleHitSet.Contains(eh)) continue;
                EnemyController ec = eh.GetComponentInParent<EnemyController>();
                if (StopsTackle(eh, ec))
                {
                    if (TryGetFrontDistance(player, facing, hit, eh, out float distance) && distance < nearest)
                    {
                        nearest = distance;
                        blocker = eh;
                        contactPoint = hit.bounds.center;
                    }
                    continue;
                }

                tackleHitSet.Add(eh);
                ApplyTackleHit(player, facing, fx, eh, hit.bounds.center);
                if (ec != null && ec.CanBeMobileStrikeCarried && !carried.Contains(ec))
                {
                    Vector2 slot = ComputeTacklePocket(player.transform.position, facing, carried.Count);
                    if (ec.BeginMobileStrikeCarry(slot, dashSpeed + 22f, false))
                    {
                        carried.Add(ec);
                        if (fx != null) fx.RegisterCarriedEnemy(ec);
                    }
                }
            }

            float gap = nearest - ShieldReach;
            if (blocker != null && gap <= ContactTolerance)
            {
                contact = blocker;
                break;
            }

            if (remaining <= 0.04f) break;
            float spd = Mathf.Min(dashSpeed, Mathf.Min(remaining, gap) / dt);
            player.Velocity = new Vector2(facing * spd, 0f);
            UpdateCarriedTargets(carried, player.transform.position, facing, dashSpeed + 24f, false, isUppercut: false, isSlam: false);
            yield return NextPhysicsStep;
        }

        // 충돌하면 이후의 수평 이동만 막고, 같은 대상과 접촉 중일 때만 연타한다.
        int travel = facing;
        if (contact != null)
        {
            travel = 0;
            player.Velocity = Vector2.zero;
            uint life = contact.LifeVersion;
            for (int hit = 1; hit <= MaxTackleHits; hit++)
            {
                if (!ApplyTackleHit(player, facing, fx, contact, contactPoint) || hit == MaxTackleHits) break;
                double next = Time.timeAsDouble + TackleHitInterval;
                while (Time.timeAsDouble + 0.0001 < next)
                {
                    UpdateCarriedTargets(carried, player.transform.position, facing, 38f, false, isUppercut: false, isSlam: false);
                    yield return NextPhysicsStep;
                    if (attack != null && attack.AttackPhase != AbilityState.Execute) yield break;
                    player.Velocity = Vector2.zero;
                }
                if (contact == null || contact.LifeVersion != life ||
                    !TryGetRepeatContact(player, facing, contact, out contactPoint)) break;
            }
        }

        // =====================================================================
        // PHASE 1b: 돌진 급제동 · 올려치기 직전 임팩트 기모음 시간차 (0.14s)
        // =====================================================================
        if (tackleEndPauseDuration > 0.001f && (attack == null || attack.AttackPhase == AbilityState.Execute))
        {
            if (fx != null) fx.EnterTackleBrake(tackleEndPauseDuration);
            float brakeElapsed = 0f;
            while (brakeElapsed < tackleEndPauseDuration && (attack == null || attack.AttackPhase == AbilityState.Execute))
            {
                brakeElapsed += Time.deltaTime;
                float decel = Mathf.Clamp01(1f - brakeElapsed / 0.045f);
                player.Velocity = new Vector2(travel * 7.5f * decel, 0f);
                UpdateCarriedTargets(carried, player.transform.position, facing, 38f, false, isUppercut: false, isSlam: false);
                yield return null;
            }
            player.Velocity = Vector2.zero;
        }

        // =====================================================================
        // PHASE 2: 전진 관성 상향 쳐올리기 (+2.25칸 전진, +2.75칸 도약)
        // =====================================================================
        if (fx != null) fx.EnterUppercut(uppercutDuration);
        Vector2 upperStart = player.transform.position;
        float upperElapsed = 0f;
        float prevFwd = 0f, prevUp = 0f;

        while (upperElapsed < uppercutDuration && (attack == null || attack.AttackPhase == AbilityState.Execute))
        {
            float dt = Mathf.Max(Time.deltaTime, 1e-4f);
            upperElapsed = Mathf.Min(uppercutDuration, upperElapsed + dt);
            float u = Mathf.Clamp01(upperElapsed / uppercutDuration);

            // 관성 전진(1 - (1-u)^1.95) + 상승 곡선(sin(u*PI/2)^0.64)
            float targetFwd = uppercutForwardDistance * (1f - Mathf.Pow(1f - u, 1.95f));
            float targetUp = uppercutJumpHeight * Mathf.Pow(Mathf.Sin(u * Mathf.PI * 0.5f), 0.64f);
            float vx = travel * ((targetFwd - prevFwd) / dt);
            float vy = (targetUp - prevUp) / dt;
            prevFwd = targetFwd;
            prevUp = targetUp;
            player.Velocity = new Vector2(vx, vy);

            // 관성 확장 전방 상향 판정 (RaycastMotor2D.OverlapAttackCircle)
            Vector2 upperCenter = (Vector2)player.transform.position + new Vector2(facing * uppercutCenterOffset.x, uppercutCenterOffset.y);
            int count = player.Motor.OverlapAttackCircle(upperCenter, uppercutRadius, enemyFilter, OverlapBuffer);
            for (int i = 0; i < count; i++)
            {
                EnemyHealth eh = ResolveEnemyHealth(OverlapBuffer[i]);
                if (eh == null || !uppercutHitSet.Add(eh)) continue;

                DamageInfo info = BuildStageDamage(player, uppercutDamage, 0.55f, player.transform.position, facing, StaggerStrength.Light);
                Vector2 hitPt = OverlapBuffer[i].bounds.center;
                if (WeaponTraitEffects.ApplyEnemyHit(eh, info, hitPt))
                {
                    OnHitEnemy?.Invoke(player, hitPt);
                    if (uppercutHitFeedback != null && FeedbackPlayer.Instance != null)
                        FeedbackPlayer.Instance.PlayExact(uppercutHitFeedback, hitPt, Quaternion.identity, player);
                }

                EnemyController ec = eh.GetComponentInParent<EnemyController>();
                if (ec != null && ec.CanBeMobileStrikeCarried && !StopsTackle(eh, ec) && !carried.Contains(ec))
                {
                    Vector2 slot = ComputeUppercutPocket(player.transform.position, facing, carried.Count);
                    if (ec.BeginMobileStrikeCarry(slot, 42f, false))
                    {
                        carried.Add(ec);
                        if (fx != null) fx.RegisterCarriedEnemy(ec);
                    }
                }
            }

            UpdateCarriedTargets(carried, player.transform.position, facing, 44f, false, isUppercut: true, isSlam: false);
            yield return null;
        }

        // =====================================================================
        // PHASE 3a: 정점 공중 체공 · 임계 압축 시간차 (0.15s)
        // =====================================================================
        if (fx != null) fx.EnterApex(apexDuration);
        float apexElapsed = 0f;
        while (apexElapsed < apexDuration && (attack == null || attack.AttackPhase == AbilityState.Execute))
        {
            apexElapsed += Time.deltaTime;
            float uApex = Mathf.Clamp01(apexElapsed / Mathf.Max(0.01f, apexDuration));
            player.Velocity = new Vector2(travel * 1.4f * (1f - uApex), 0f);
            UpdateCarriedTargets(carried, player.transform.position, facing, 30f, false, isUppercut: true, isSlam: false);
            yield return null;
        }

        // =====================================================================
        // PHASE 3b: 바닥 착탄까지 급강하 내려찍기 (공중 시전이어도 반드시 바닥 IsGrounded까지 하강!)
        // =====================================================================
        float estFloorDist = EstimateFloorDistance(player);
        float estSlamDur = Mathf.Clamp(estFloorDist / Mathf.Max(1f, (slamStartFallSpeed + slamMaxFallSpeed) * 0.5f), 0.13f, 0.45f);
        if (fx != null) fx.EnterSlam(estSlamDur);

        float slamElapsed = 0f;
        bool landed = false;
        while (slamElapsed < slamMaxDuration && (attack == null || attack.AttackPhase == AbilityState.Execute))
        {
            float dt = Time.deltaTime;
            slamElapsed += dt;

            float accelU = Mathf.Clamp01(slamElapsed / 0.16f);
            float fallSpeed = Mathf.Lerp(slamStartFallSpeed, slamMaxFallSpeed, accelU);
            player.Velocity = new Vector2(travel * slamForwardSpeed, -fallSpeed);

            // 바닥에 근접하거나 강하 중반에 하강 해머 스윙음(Torch Swing 2.06x) 재생
            float floorDist = EstimateFloorDistance(player);
            if (floorDist <= 2.4f || slamElapsed >= 0.08f)
                if (fx != null) fx.TriggerSlamSwingSound();

            // 하강 중 전방·하단 넉넉한 스윕 판정으로 올려치기를 빗나간 적도 착탄 지점으로 함께 동반 하강!
            Vector2 slamSweepCenter = (Vector2)player.transform.position + new Vector2(facing * 1.40f, -0.35f);
            int sweepCount = player.Motor.OverlapAttackCircle(slamSweepCenter, slamSweepRadius, enemyFilter, OverlapBuffer);
            for (int i = 0; i < sweepCount; i++)
            {
                EnemyHealth eh = ResolveEnemyHealth(OverlapBuffer[i]);
                if (eh == null) continue;
                EnemyController ec = eh.GetComponentInParent<EnemyController>();
                if (ec != null && ec.CanBeMobileStrikeCarried && !StopsTackle(eh, ec) && !carried.Contains(ec))
                {
                    Vector2 slot = ComputeSlamPocket(player.transform.position, facing, carried.Count);
                    if (ec.BeginMobileStrikeCarry(slot, fallSpeed + 24f, true))
                    {
                        carried.Add(ec);
                        if (fx != null) fx.RegisterCarriedEnemy(ec);
                    }
                }
            }

            UpdateCarriedTargets(carried, player.transform.position, facing, fallSpeed + 24f, true, isUppercut: false, isSlam: true);

            // 최소 1프레임 낙하 후 실제 접지(RaycastMotor2D.IsGrounded) 확인 시 바닥 착탄 폭발!
            if (slamElapsed >= Time.fixedDeltaTime && player.IsGrounded)
            {
                landed = true;
                break;
            }
            yield return null;
        }

        // =====================================================================
        // PHASE 3c: 바닥 착탄!! 기어 2단 응축 파동 대폭발 (경직: 강 · 브레이크식 날아감 + 0.5s 회복)
        // =====================================================================
        player.Velocity = Vector2.zero;
        if (fx != null) fx.TriggerSlamSwingSound();

        // 끌고 온 적을 먼저 해제해 최종 폭발 피해에서 정상 강경직(Heavy) 발사를 받도록 함
        if (fx != null) fx.ReleaseAllCarriedEnemies(false);
        else
        {
            for (int i = 0; i < carried.Count; i++)
                if (carried[i] != null) carried[i].EndMobileStrikeCarry(false);
        }
        carried.Clear();

        Vector3 impactPos = ComputeGroundImpactPoint(player, facing);
        if (fx != null) fx.EnterImpact(impactPos, landed);

        if (impactExplosionFeedback != null && FeedbackPlayer.Instance != null)
            FeedbackPlayer.Instance.PlayExact(impactExplosionFeedback, impactPos, Quaternion.identity, player);

        // 응축 파동 대폭발 넉넉한 광역 판정(반경 5.20칸 · 몸통 중심 +0.70 보정 · 착탄 유지 구간 전체 연속 스윕!)
        Vector2 blastQueryCenter = (Vector2)impactPos + new Vector2(0f, 0.70f);
        Vector2 knockOrigin = player.transform.position;
        ApplyBlastSweep(player, blastQueryCenter, knockOrigin, facing, enemyFilter, blastHitSet);

        // 착탄 유지(0.09s) 동안에도 늦게 내려오거나 외곽에 걸쳐 있는 적까지 누락 없이 적중
        float holdElapsed = 0f;
        while (holdElapsed < impactHoldDuration && (attack == null || attack.AttackPhase == AbilityState.Execute))
        {
            holdElapsed += Time.deltaTime;
            player.Velocity = Vector2.zero;
            ApplyBlastSweep(player, blastQueryCenter, knockOrigin, facing, enemyFilter, blastHitSet);
            yield return null;
        }

        player.Velocity = Vector2.zero;
        player.IgnoreExternalForces = false;
        player.GravityOn = true;
        if (fx != null) fx.EnterRecover(recoverTime);
        forceRecover?.Invoke();
    }

    private static bool StopsTackle(EnemyHealth health, EnemyController enemy)
    {
        if (health.IsStrongEnemy || health.IsBossEnemy || EnemyEliteAffix.IsBossClass(enemy)) return true;
        // 일반 훈련의 무쉴드 더미는 자율훈련 더미와 달리 기본 EnemyHealth를 사용한다.
        if (enemy == null || enemy.CanReceiveWeaponKnockback) return false;
        var prefab = enemy.Poolkey != null ? enemy.Poolkey : enemy;
        return prefab.CodexId is "TrainingDummy" or "TrainingDummy(Clone)";
    }

    private int QueryTackle(PlayerController player, int facing)
    {
        Vector2 center = (Vector2)player.transform.position + Vector2.right * (facing * tackleHitboxForwardOffset);
        return player.Motor.OverlapAttackBox(center, tackleHitboxSize, 0f, BoxOverlapBuffer, ResolveEnemyLayerMask());
    }

    private static bool TryGetFrontDistance(PlayerController player, int facing, Collider2D hit, EnemyHealth health, out float distance)
    {
        Bounds bounds = hit.bounds;
        float center = (bounds.center.x - player.transform.position.x) * facing;
        distance = center - bounds.extents.x;
        // 플레이어와 일부 겹친 등 뒤의 적이 전방 대상보다 먼저 잡히지 않도록 한다.
        if (center < 0f || !health.isActiveAndEnabled || health.currentHP <= 0f ||
            health.IsDamageBlocked || (health.enemyShieldSystem != null && health.enemyShieldSystem.IsSpawnLocked)) return false;
        return distance <= 0f || player.Motor.RaycastEnvironment(player.transform.position, Vector2.right * facing, distance).collider == null;
    }

    private bool TryGetRepeatContact(PlayerController player, int facing, EnemyHealth target, out Vector2 point)
    {
        int count = QueryTackle(player, facing);
        for (int i = 0; i < count; i++)
        {
            Collider2D hit = BoxOverlapBuffer[i];
            if (ResolveEnemyHealth(hit) != target || !TryGetFrontDistance(player, facing, hit, target, out float distance)
                || distance > ShieldReach + RepeatContactTolerance) continue;
            point = hit.bounds.center;
            return true;
        }
        point = default;
        return false;
    }

    private bool ApplyTackleHit(PlayerController player, int facing, HammerMobileStrikeEffect fx, EnemyHealth target, Vector2 point)
    {
        DamageInfo info = BuildStageDamage(player, tackleDamage, 0.35f, player.transform.position, facing, StaggerStrength.Light);
        if (!WeaponTraitEffects.ApplyEnemyHit(target, info, point)) return false;
        OnHitEnemy?.Invoke(player, point);
        if (fx != null) fx.NotifyTackleGatherHit(point);
        if (tackleHitFeedback != null && FeedbackPlayer.Instance != null)
            FeedbackPlayer.Instance.PlayExact(tackleHitFeedback, point, Quaternion.identity, player);
        return true;
    }

    private void ApplyBlastSweep(PlayerController player, Vector2 queryCenter, Vector2 knockOrigin, int facing, ContactFilter2D enemyFilter, HashSet<EnemyHealth> blastHitSet)
    {
        int blastCount = player.Motor.OverlapAttackCircle(queryCenter, blastRadius, enemyFilter, OverlapBuffer);
        for (int i = 0; i < blastCount; i++)
        {
            EnemyHealth eh = ResolveEnemyHealth(OverlapBuffer[i]);
            if (eh == null || !blastHitSet.Add(eh)) continue;

            DamageInfo info = BuildStageDamage(player, blastDamage, 1.0f, knockOrigin, facing, StaggerStrength.Heavy);
            Vector2 hitPt = OverlapBuffer[i].bounds.center;
            if (WeaponTraitEffects.ApplyEnemyHit(eh, info, hitPt))
                OnHitEnemy?.Invoke(player, hitPt);
        }
    }

    private DamageInfo BuildStageDamage(PlayerController player, float dmg, float rewardScale, Vector2 origin, int facing, StaggerStrength strength)
    {
        DamageInfo info = WithSource(damageInfo, player);
        info.damage = dmg;
        info.damageType = DamageType.Skill;
        info.canStagger = true;
        info.staggerStrength = strength;
        info.bypassEliteSuperArmor = true;
        info.hitRewardScale = rewardScale;
        info.knockbackOrigin = origin;
        info.knockbackFacing = facing;
        info.popupGroup = NewPopupGroup();
        return info;
    }

    private LayerMask ResolveEnemyLayerMask()
    {
        int mask = enemyLayerMask.value != 0 ? enemyLayerMask.value : LayerMask.GetMask("Enemy");
        return mask;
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

    private Vector3 ComputeGroundImpactPoint(PlayerController player, int facing)
    {
        Vector3 p = player.transform.position;
        float feetY = p.y - 0.75f;
        Collider2D bodyCol = player.GetComponent<Collider2D>();
        if (bodyCol != null) feetY = bodyCol.bounds.min.y;

        float reach = impactForwardReach;
        RaycastHit2D wall = player.Motor.RaycastEnvironment(p, Vector2.right * facing, reach);
        if (wall.collider != null)
            reach = Mathf.Max(0.25f, wall.distance - 0.2f);

        Vector2 probeOrigin = new Vector2(p.x + facing * reach, p.y + 0.35f);
        RaycastHit2D hit = player.Motor.RaycastFloorBelow(probeOrigin, 0.35f, 3.0f);
        if (hit.collider != null)
            return new Vector3(probeOrigin.x, hit.point.y, p.z);
        return new Vector3(p.x + facing * reach, feetY, p.z);
    }

    private static Vector2 ComputeTacklePocket(Vector3 playerPos, int facing, int slotIndex)
    {
        float fwd = 1.60f + (slotIndex % 4) * 0.30f;
        float dy = (slotIndex % 3 == 1 ? 0.25f : (slotIndex % 3 == 2 ? -0.10f : 0.05f));
        return new Vector2(playerPos.x + facing * fwd, playerPos.y + dy);
    }

    private static Vector2 ComputeUppercutPocket(Vector3 playerPos, int facing, int slotIndex)
    {
        float fwd = 1.25f + (slotIndex % 4) * 0.24f;
        float dy = 0.30f + (slotIndex % 3) * 0.14f;
        return new Vector2(playerPos.x + facing * fwd, playerPos.y + dy);
    }

    private Vector2 ComputeSlamPocket(Vector3 playerPos, int facing, int slotIndex)
    {
        float fwd = Mathf.Min(impactForwardReach, 1.35f) + (slotIndex % 4) * 0.22f;
        return new Vector2(playerPos.x + facing * fwd, playerPos.y - 0.10f);
    }

    private void UpdateCarriedTargets(List<EnemyController> carried, Vector3 playerPos, int facing, float maxSpeed, bool allowOneWay, bool isUppercut, bool isSlam)
    {
        for (int i = carried.Count - 1; i >= 0; i--)
        {
            EnemyController ec = carried[i];
            if (ec == null || !ec.IsMobileStrikeCarried)
            {
                carried.RemoveAt(i);
                continue;
            }
            Vector2 target;
            if (isSlam)
                target = ComputeSlamPocket(playerPos, facing, i);
            else if (isUppercut)
                target = ComputeUppercutPocket(playerPos, facing, i);
            else
                target = ComputeTacklePocket(playerPos, facing, i);
            ec.UpdateMobileStrikeCarry(target, maxSpeed, allowOneWay);
        }
    }
}
