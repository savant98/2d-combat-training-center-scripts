using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 해머 기어 3단계 [지면 평탄화]. 착탄 순간 히트스톱을 걸고 응축 폭발 한 번으로 피해를 준다. 저장해 두었다가 쓸 수 있다.
/// </summary>
[CreateAssetMenu(menuName = "Weapon/HammerGroundFlattening")]
public class HammerGroundFlatteningWeaponSO : HammerGroundSlamWeaponSO
{
    [Header("Impact Feedbacks")]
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

    private static readonly List<Collider2D> OverlapBuffer = new(32);

    public FeedbackDataSO ImpactContactFeedback => impactContactFeedback;
    public FeedbackDataSO DetonationFeedback => detonationFeedback;
    public override StageProfile Profile => stage3Profile;
    protected override int GearStage => 3;

    public float SpinDuration => stage3Profile.spinDuration;
    public float LeapDuration => stage3Profile.leapDuration;
    public float LeapJumpHeight => stage3Profile.leapJumpHeight;
    public float ApexDuration => stage3Profile.apexDuration;
    public float HitStopDuration => stage3Profile.hitStopDuration;
    public float BlastRadius => stage3Profile.blastRadius;
    public float BlastDamage => stage3Profile.blastDamage;

    protected override IEnumerator ImpactSequence(PlayerController player, PlayerWeaponAbility attack,
        HammerGroundFlatteningEffect fx, Vector3 point, int facing, bool landed)
    {
        StageProfile profile = stage3Profile;
        var blastHitSet = new HashSet<EnemyHealth>();
        ContactFilter2D enemyFilter = BuildEnemyFilter();
        Vector2 blastQueryCenter = (Vector2)point + new Vector2(0f, 0.70f);
        Vector2 knockOrigin = player.transform.position;
        if (fx != null) fx.EnterHitStop(point, profile.hitStopDuration, landed);

        if (impactContactFeedback != null && FeedbackPlayer.Instance != null)
            FeedbackPlayer.Instance.PlayExact(impactContactFeedback, point, Quaternion.identity, player);

        // 착탄 프레임 즉시 광역 적중 적용 (히트스톱 동안 피격 경직 정지 → 해제와 동시에 강경직 폭발 발사!)
        ApplyBlastSweep(player, blastQueryCenter, knockOrigin, facing, profile, enemyFilter, blastHitSet);

        // 실시간(unscaledDeltaTime) 히트스톱 대기 (일시정지 존중)
        float stopRealtime = 0f;
        while (stopRealtime < profile.hitStopDuration && IsExecuting(attack))
        {
            player.Velocity = Vector2.zero;
            if (GameTimeController.Instance == null || !GameTimeController.Instance.IsPaused)
                stopRealtime += Time.unscaledDeltaTime;
            yield return null;
        }
        if (!IsExecuting(attack)) yield break;

        // 고밀도 응축 대폭발 해방 + 강카메라 진동 + 착탄 유지 스윕
        if (fx != null) fx.EnterDetonation(profile.impactHoldDuration);
        if (detonationFeedback != null && FeedbackPlayer.Instance != null)
            FeedbackPlayer.Instance.PlayExact(detonationFeedback, point, Quaternion.identity, player);

        ApplyBlastSweep(player, blastQueryCenter, knockOrigin, facing, profile, enemyFilter, blastHitSet);

        float holdElapsed = 0f;
        while (holdElapsed < profile.impactHoldDuration && IsExecuting(attack))
        {
            holdElapsed += Time.deltaTime;
            player.Velocity = Vector2.zero;
            ApplyBlastSweep(player, blastQueryCenter, knockOrigin, facing, profile, enemyFilter, blastHitSet);
            yield return null;
        }
    }

    private void ApplyBlastSweep(
        PlayerController player, Vector2 queryCenter, Vector2 knockOrigin, int facing,
        in StageProfile profile, ContactFilter2D enemyFilter, HashSet<EnemyHealth> blastHitSet)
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

    private ContactFilter2D BuildEnemyFilter()
    {
        var filter = new ContactFilter2D();
        filter.SetLayerMask(ResolveEnemyLayerMask());
        filter.useTriggers = true;
        return filter;
    }
}
