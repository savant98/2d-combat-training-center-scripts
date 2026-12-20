using UnityEngine;

// 탐조 드론(SearchlightDrone) 포착 연사(2026-12-19 광산 새 적 — Drone 자리).
// 사용자 1차 검수: "탐조등에 탐지된 상태에서만 공격할 수 있는 대신, 공격 속도(공격 행동 간격)가 빠르도록".
// - 시작 조건: Drone 사격 조건(사거리·사격 각도·사격선) + 탐조등이 Player를 포착한 상태(SearchlightDroneRig.IsLocked).
//   거리 유지(FlyingPatrolAbility)가 짧은 유지 시간 뒤 이 조건을 채울 때 예약한다(포착하지 못하면 계속 거리를 유지하며 훑는다).
// - 준비: 멈춰 Player를 바라보고 렌즈·총구가 달아오른다(탐조등은 포착한 채 계속 따라간다).
// - 실행: 탐조등이 비추는 방향으로 리벳탄(SearchlightRivet)을 shotInterval마다 shotCount발 쏜다. 쏠 때마다 Head가 밀리고 총구가 번쩍인다.
//   반동은 첫 발에 한 번만 받는다(연사 중 흔들려 조준이 흐트러지지 않게).
// - 회수 뒤 거리 유지를 예약한다(FlyingShootAbility와 같음).
// 이동은 controller.Velocity만 바꾸고 사격선은 모터(RaycastMotor2D) 질의를 쓴다.
public class SearchlightBurstAbility : FlyingShootAbility
{
    [SerializeField] private SearchlightDroneRig rig;

    private SearchlightBurstDataSO burstData;
    private int fired;
    private float shotClock;

    /// <summary>검증용: 이번 연사에서 쏜 탄 수·마지막 탄과 방향·연사 횟수.</summary>
    public int Fired => fired;
    public SearchlightRivet LastRivet { get; private set; }
    public Vector2 LastShotDirection { get; private set; }
    public int BurstCount { get; private set; }
    /// <summary>검증용: 실제로 생성한 리벳 수(쓰러진 뒤에는 늘지 않는다).</summary>
    public int ShotsSpawned { get; private set; }
    public SearchlightDroneRig Rig => rig;

    // 직접 생성한 적은 쓰러진 뒤에도 패턴이 끝까지 돌 수 있어, 쓰러지면 쏘지 않는다.
    private bool Alive => controller == null || controller.Health == null || controller.Health.currentHP > 0f;

    protected override void Awake()
    {
        base.Awake();
        burstData = (SearchlightBurstDataSO)data;
        if (rig == null) rig = GetComponent<SearchlightDroneRig>();
    }

    public override bool CanBegin() => rig != null && rig.IsLocked && base.CanBegin();

    protected override void OnWindupStart()
    {
        base.OnWindupStart();
        fired = 0;
        shotClock = 0f;
        if (rig != null) rig.Charging = true;
        if (WorldEntityPool.Instance != null && burstData.projectilePrefab != null)
            WorldEntityPool.Instance.Prewarm(burstData.projectilePrefab);
    }

    protected override void OnExecuteStart()
    {
        BurstCount++;
        FaceTarget();
        Shoot();
    }

    protected override void OnExecute(float t)
    {
        Hover();
        if (fired >= burstData.shotCount) return;
        shotClock += Time.deltaTime;
        while (shotClock >= burstData.shotInterval && fired < burstData.shotCount)
        {
            shotClock -= burstData.shotInterval;
            Shoot();
        }
    }

    protected override bool CanFinishExecute(float elapsed) => fired >= burstData.shotCount && elapsed >= data.executeTime;

    protected override void OnRecoverStart()
    {
        if (rig != null) rig.Charging = false;
    }

    protected override void OnStop()
    {
        if (rig != null) rig.Charging = false;
        base.OnStop();
    }

    private void Shoot()
    {
        fired++;
        if (!Alive || burstData.projectilePrefab == null || WorldEntityPool.Instance == null) return;
        Vector2 origin = rig != null ? rig.MuzzlePosition : MuzzlePosition;
        Vector2 direction = rig != null ? rig.AimDirection : new Vector2(controller.Facing, 0f);
        ProjectileBase projectile = WorldEntityPool.Instance.Spawn(burstData.projectilePrefab, origin, Quaternion.identity);
        ShotsSpawned++;
        if (projectile is DroneEnemyBullet bullet)
        {
            bullet.FireConeAngle = 180f;
            bullet.MaxTravelDistance = burstData.maxBulletDistance;
        }
        projectile.Initialize(controller, burstData.damageInfo, burstData.projectileSpeed, burstData.shotCount, burstData.collideLayer);
        if (projectile is SearchlightRivet rivet)
        {
            rivet.Aim(direction);
            LastRivet = rivet;
        }
        LastShotDirection = direction;
        if (rig != null) rig.Fire();
        if (burstData.shotFeedback != null && FeedbackPlayer.Instance != null) FeedbackPlayer.Instance.Play(burstData.shotFeedback, origin);
        if (fired == 1 && burstData.recoilSpeed > 0f)
            controller.AddKnockback(-direction * burstData.recoilSpeed);
    }
}
