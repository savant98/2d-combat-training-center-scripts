using UnityEngine;

/// <summary>
/// 연구소 포탑 Enemy(LabSentryFloor·LabSentryCeiling)의 유일한 패턴: 조준 예고 → 고정 → 연발(2026-12-01, 설계 DESIGN_V3 §3.6 — 2차 Prop 포탑 PropTurret의 동작을 Enemy 패턴으로 옮김).
/// - Windup: (1) 대기 — 등장·정지 해제 뒤 지연(engageDelay + 개체 위상)이 지나고 Player가 사거리·조준 한계 안에서 보일 때까지 기다린다(이 동안은 시간을 세지 않는다).
///           (2) 조준 — 빨강 조준선이 Player를 따라간다(windupTime). (3) 고정 — 조준선이 굵어지고 멈춘다(lockTime).
/// - Execute: 고정한 방향으로 burstCount발을 burstSpacing 간격으로 쏜다(LabTurretBolt — 지형·방어 필드에 막힘). 다 쏘면 끝난다.
/// - Recover: recoverTime 동안 숨을 고르고, 종료 기준 쿨타임 뒤 다시 대기로 돌아온다.
/// 머리 자세·조준선·발광·피격 반응·정지(IDungeonSentry)는 같은 루트의 LabSentryRig가 맡는다. 이 패턴은 이동하지 않는다(Velocity를 바꾸지 않음).
/// 시야 확인은 LabSentryRig가 이 적의 RaycastMotor2D(RaycastEnvironment)로 한다 — Ability에서 Physics2D를 직접 부르지 않는다.
/// </summary>
public sealed class LabSentryBurstAbility : AiAbility
{
    private enum Step { Wait, Aim, Lock }

    [Tooltip("머리 자세·조준선·발광·정지를 맡는 부품(같은 루트의 LabSentryRig)")]
    [SerializeField] private LabSentryRig rig;

    private LabSentryBurstDataSO settings;
    private Step step;
    private float stepTime, shotTimer;
    private int firedThisBurst;

    /// <summary>패턴 데이터(LabSentryBurstDataSO, 없으면 null).</summary>
    public LabSentryBurstDataSO Settings => data as LabSentryBurstDataSO;
    // 검증·관찰용 읽기 전용 상태
    public bool IsWaiting => State == AbilityState.Windup && step == Step.Wait;
    public bool IsAiming => State == AbilityState.Windup && step == Step.Aim;
    public bool IsLocked => State == AbilityState.Windup && step == Step.Lock;
    /// <summary>이번 스폰에서 쏜 탄 수(Pool 재사용 때 0).</summary>
    public int ShotsFired { get; private set; }
    /// <summary>이번 스폰에서 끝까지 쏜 연발 수.</summary>
    public int BurstsFired { get; private set; }

    // 포탑은 몸통 공격이 없다.
    public override bool IsBodyAttackActive => false;

    private void Awake()
    {
        if (rig == null) rig = GetComponent<LabSentryRig>();
    }

    private void OnEnable()
    {
        ShotsFired = 0;
        BurstsFired = 0;
        step = Step.Wait;
    }

    protected override void OnWindupStart()
    {
        settings = Settings;
        step = Step.Wait;
        stepTime = 0f;
        if (rig != null) rig.SetMode(LabSentryRig.AimMode.Track);
    }

    protected override void OnWindup(float t)
    {
        if (rig == null || settings == null || rig.SentryHalted) return;
        switch (step)
        {
            case Step.Wait:
                if (!rig.CanEngage || !rig.TargetVisible) return;
                step = Step.Aim;
                stepTime = 0f;
                rig.SetMode(LabSentryRig.AimMode.Aim);
                LabFeedback.Play(settings.aimFeedback, rig.PivotPosition);
                break;
            case Step.Aim:
                stepTime += Time.deltaTime;
                if (stepTime < settings.windupTime) return;
                step = Step.Lock;
                stepTime = 0f;
                rig.SetMode(LabSentryRig.AimMode.Lock);
                break;
            case Step.Lock:
                stepTime += Time.deltaTime;
                break;
        }
    }

    // 대기 시간은 세지 않는다: 조준과 고정을 다 마쳐야 실행으로 넘어간다.
    protected override bool CanFinishWindup(float elapsed) => step == Step.Lock && settings != null && stepTime >= settings.lockTime;

    protected override void OnExecuteStart()
    {
        firedThisBurst = 0;
        shotTimer = 0f;
        if (rig != null) rig.SetMode(LabSentryRig.AimMode.Fire);
        Fire();
    }

    protected override void OnExecute(float t)
    {
        if (settings == null) return;
        shotTimer += Time.deltaTime;
        while (firedThisBurst < settings.burstCount && shotTimer >= settings.burstSpacing)
        {
            shotTimer -= settings.burstSpacing;
            Fire();
        }
    }

    protected override bool CanFinishExecute(float elapsed) => settings == null || firedThisBurst >= settings.burstCount;

    protected override void OnRecoverStart()
    {
        BurstsFired++;
        if (rig != null) rig.SetMode(LabSentryRig.AimMode.Track);
    }

    protected override void OnStop()
    {
        step = Step.Wait;
        if (rig != null) rig.SetMode(LabSentryRig.AimMode.Track);
    }

    // 고정한 머리 방향으로 총구에서 한 발. 탄은 적 진영(소유자 없음)이라 Player만 맞히고 지형·방어 필드에 막힌다.
    private void Fire()
    {
        firedThisBurst++;
        ShotsFired++;
        if (rig == null) return;
        Vector2 direction = rig.AimDirection;
        Vector2 origin = rig.MuzzlePosition;
        rig.PlayShot();
        if (settings == null) return;
        LabFeedback.Play(settings.fireFeedback, origin);
        if (settings.boltPrefab == null || WorldEntityPool.Instance == null) return;
        var bolt = WorldEntityPool.Instance.Spawn(settings.boltPrefab, origin, Quaternion.identity);
        if (bolt != null) bolt.Launch(direction, settings.boltSpeed, settings.projectileDamageInfo.damage, settings.boltCollideLayers);
    }
}
