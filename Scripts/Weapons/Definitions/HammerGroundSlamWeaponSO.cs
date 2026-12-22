using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 해머 기어 3·4단계가 함께 쓰는 지면 강타 기반. 회전 → 도약 → 정점 → 바닥 탐색 강하의 순서와 연출 개체의 수명을 맡는다.
/// 강하 방식과 착탄 뒤의 피해·연출은 기술마다 다르다(3단계 HammerGroundFlatteningWeaponSO, 4단계 HammerGroundExplosionWeaponSO).
/// 재사용 대기는 무기 SO마다 따로 세므로 두 기술은 쿨타임을 공유하지 않는다.
/// </summary>
public abstract class HammerGroundSlamWeaponSO : WeaponBaseSO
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

    [Header("Presentation Prefab")]
    [SerializeField] private HammerGroundFlatteningEffect effectPrefab;

    [Header("Targeting")]
    [SerializeField] private LayerMask enemyLayerMask;

    private static readonly Dictionary<CharacterController2D, HammerGroundFlatteningEffect> ActiveEffects = new();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() => ActiveEffects.Clear();

    public HammerGroundFlatteningEffect EffectPrefab => effectPrefab;
    public abstract StageProfile Profile { get; }
    /// <summary>이 기술이 놓이는 기어 단계. 연출 개체가 색·음원·자세를 고르는 기준이다.</summary>
    protected abstract int GearStage { get; }
    internal virtual HammerGroundFlatteningColumn ColumnPrefab => null;

    public override string PresentationWeaponName => "Hammer";
    public override bool RecoverEndsAtIdle => true;
    public override bool ControlsSkillMovement => true;

    #region 단계별 동작
    /// <summary>시간이 멈춘 프레임(메뉴 정지)에는 진행하지 않고 기다린다.</summary>
    protected virtual bool HoldsWhilePaused => false;
    /// <summary>강하를 시작하고 휘두르는 소리를 내기까지의 시간(초). 바닥이 가까우면 바로 낸다.</summary>
    protected virtual float SlamSwingDelay => .04f;

    protected virtual bool StartedFromGearCharge(PlayerController player)
    {
        if (player == null || player.AbilityManager == null || player.AbilityManager.AttackAbility == null) return false;
        var visual = player.AbilityManager.AttackAbility.GearVisual;
        return visual != null && visual.IsShowing;
    }

    protected virtual void OnLeaping(HammerGroundFlatteningEffect fx, float remaining) { }
    protected virtual void OnApexStarted(HammerGroundFlatteningEffect fx, in StageProfile profile) { }

    /// <summary>정점 체공 중의 전진 속도. previousU·u는 직전·현재 프레임의 진행률이다.</summary>
    protected virtual float ApexDriftSpeed(in StageProfile profile, float previousU, float u, float dt) =>
        profile.apexForwardDrift / Mathf.Max(0.02f, profile.apexDuration) * (1f - u);

    /// <summary>바닥까지의 거리로 정한 강하 자세의 길이(초).</summary>
    protected virtual float SlamDuration(in StageProfile profile, float floorDistance) =>
        Mathf.Clamp(floorDistance / Mathf.Max(1f, (profile.slamStartFallSpeed + profile.slamMaxFallSpeed) * 0.5f), 0.115f, 0.45f);

    protected virtual float SlamFallSpeed(in StageProfile profile, float elapsed, float duration, float floorDistance) =>
        Mathf.Lerp(profile.slamStartFallSpeed, profile.slamMaxFallSpeed, Mathf.Clamp01(elapsed / 0.125f));

    /// <summary>실제 착탄점에서 시작하는 연출과 피해 판정. landed가 false면 강하 한도 안에 발판을 찾지 못한 것이다.</summary>
    protected abstract IEnumerator ImpactSequence(PlayerController player, PlayerWeaponAbility attack,
        HammerGroundFlatteningEffect fx, Vector3 point, int facing, bool landed);
    #endregion

    /// <summary>현재 플레이어가 실행 중인 지면 강타 연출 개체(검증·진단용 읽기 전용).</summary>
    public static HammerGroundFlatteningEffect GetActiveEffect(CharacterController2D actor)
    {
        if (actor == null) return null;
        if (ActiveEffects.TryGetValue(actor, out var fx) && fx != null && !fx.IsReturning && fx.gameObject.activeInHierarchy && fx.Owner == actor)
            return fx;
        return null;
    }

    /// <summary>발동이 끊기면 연출 개체의 다음 확인을 기다리지 않고 무적·시간 배율·자세를 바로 되돌린다.</summary>
    public void Cancel(CharacterController2D actor)
    {
        var fx = GetActiveEffect(actor);
        if (fx != null) fx.EndAttack();
    }

    public override void OnWindupStarted(CharacterController2D controller)
    {
        if (controller == null || effectPrefab == null || WorldEntityPool.Instance == null) return;

        var prev = GetActiveEffect(controller);
        if (prev != null) prev.AbortFromOwner();
        SpawnEffect(controller, StartedFromGearCharge(controller as PlayerController));
    }

    private HammerGroundFlatteningEffect SpawnEffect(CharacterController2D controller, bool fromGearCharge)
    {
        int facing = controller.Facing >= 0 ? 1 : -1;
        HammerGroundFlatteningEffect fx = WorldEntityPool.Instance.Spawn(effectPrefab, controller.transform.position, Quaternion.identity);
        fx.BeginSkill(controller, this, facing, GearStage, fromGearCharge, Profile.blastRadius);
        ActiveEffects[controller] = fx;
        return fx;
    }

    protected static bool IsExecuting(PlayerWeaponAbility attack) => attack == null || attack.AttackPhase == AbilityState.Execute;

    public sealed override IEnumerator WeaponUseSequence(CharacterController2D controller, Action forceRecover = null)
    {
        PlayerController player = controller as PlayerController;
        if (player == null || player.Motor == null)
        {
            forceRecover?.Invoke();
            yield break;
        }

        StageProfile profile = Profile;
        PlayerWeaponAbility attack = player.AbilityManager != null ? player.AbilityManager.AttackAbility : null;
        int facing = player.Facing >= 0 ? 1 : -1;

        HammerGroundFlatteningEffect fx = GetActiveEffect(player);
        if (fx == null && effectPrefab != null && WorldEntityPool.Instance != null) fx = SpawnEffect(player, false);

        player.GravityOn = false;
        player.IgnoreExternalForces = true;
        player.Velocity = Vector2.zero;

        // =====================================================================
        // PHASE 1: 콘티 1 — 몸 360° 회전 + 초중량 해머 3D 원심 회전 (0.42s, +0.45칸 전진)
        // =====================================================================
        if (fx != null) fx.EnterSpin(profile.spinDuration);
        float spinElapsed = 0f;
        float prevSpinFwd = 0f;
        while (spinElapsed < profile.spinDuration && IsExecuting(attack))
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
        while (leapElapsed < profile.leapDuration && IsExecuting(attack))
        {
            float dt = Mathf.Max(Time.deltaTime, 1e-4f);
            if (HoldsWhilePaused && Time.timeScale <= 0f) { yield return null; continue; }
            leapElapsed = Mathf.Min(profile.leapDuration, leapElapsed + dt);
            if (fx != null) OnLeaping(fx, profile.leapDuration - leapElapsed);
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
        // PHASE 2b: 정점 체공
        // =====================================================================
        if (fx != null)
        {
            fx.EnterApex(profile.apexDuration);
            OnApexStarted(fx, profile);
        }
        float apexElapsed = 0f;
        while (apexElapsed < profile.apexDuration && IsExecuting(attack))
        {
            float dt = Mathf.Max(Time.deltaTime, 1e-4f);
            if (HoldsWhilePaused && Time.timeScale <= 0f) { yield return null; continue; }
            float previousU = apexElapsed / profile.apexDuration;
            apexElapsed = Mathf.Min(profile.apexDuration, apexElapsed + dt);
            float u = Mathf.Clamp01(apexElapsed / profile.apexDuration);
            player.Velocity = new Vector2(facing * ApexDriftSpeed(profile, previousU, u, dt), 0f);
            yield return null;
        }

        // =====================================================================
        // PHASE 3a: 콘티 3 — 바닥 탐색 초가속 수직 내려찍기 (공중 시전이어도 IsGrounded까지 강하!)
        // =====================================================================
        float floorDistance = EstimateFloorDistance(player);
        float slamDuration = SlamDuration(profile, floorDistance);
        if (fx != null) fx.EnterSlam(slamDuration);

        float slamElapsed = 0f;
        bool landed = false;
        while (slamElapsed < profile.slamMaxDuration && IsExecuting(attack))
        {
            float dt = Time.deltaTime;
            if (HoldsWhilePaused && dt <= 0f) { yield return null; continue; }
            slamElapsed += dt;
            player.Velocity = new Vector2(facing * profile.slamForwardSpeed,
                -SlamFallSpeed(profile, slamElapsed, slamDuration, floorDistance));

            if (fx != null && (slamElapsed >= SlamSwingDelay || EstimateFloorDistance(player) <= 2.6f))
                fx.TriggerSlamSwingSound();

            if (slamElapsed >= Time.fixedDeltaTime && player.IsGrounded)
            {
                landed = true;
                break;
            }
            yield return null;
        }

        // =====================================================================
        // PHASE 3b: 실제 착탄점에서 기술별 연출과 피해 판정을 시작한다.
        // 같은 코루틴 안에서 이어 돌려 착탄 프레임이 밀리거나 중단할 때 안쪽 단계만 남지 않게 한다.
        // =====================================================================
        player.Velocity = Vector2.zero;
        Vector3 impactPos = ComputeGroundImpactPoint(player, facing, profile.impactForwardReach);
        IEnumerator impact = ImpactSequence(player, attack, fx, impactPos, facing, landed);
        while (impact.MoveNext()) yield return impact.Current;

        player.Velocity = Vector2.zero;
        player.IgnoreExternalForces = false;
        player.GravityOn = true;
        if (fx != null) fx.EnterRecover(recoverTime);
        forceRecover?.Invoke();
    }

    protected DamageInfo BuildBlastDamage(PlayerController player, float dmg, Vector2 origin, int facing)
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

    protected LayerMask ResolveEnemyLayerMask() =>
        enemyLayerMask.value != 0 ? enemyLayerMask.value : LayerMask.GetMask("Enemy");

    protected static EnemyHealth ResolveEnemyHealth(Collider2D col)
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
