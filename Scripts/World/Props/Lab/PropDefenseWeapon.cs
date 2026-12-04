using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 서버 홀 방어 장치(연구소 3차, 2026-12-01 사용자 요청 — DESIGN_V3 §3.3). 받침에 고정된 무기를 조종해 적을 공격한다.
/// 방 안 원격 콘솔(PropRemoteConsole)로 원격 조종하거나 장치에 직접 상호작용(↑, 언제나)해 조종한다 — 조종 입력은 원격 조종 세션(LabRemoteSession)이 넣는다.
/// 쓸 수 있는지는 호스트(IDungeonRemoteHost)가 정한다(서버 홀뿐 아니라 일반 방에 놓인 장치도 같은 코드 — 5차). 맞히는 적은 Enemy 레이어 전부(탄·판정 상자).
/// 4차(2026-12-02 사용자 결정): 과열·재사용 대기·장전 수 없이 자연스러운 발사 간격만 남겼다. 조준선은 조종 중에만 보인다.
/// 5차(2026-12-02 사용자 결정 — "모든 서버방어시설이 360도 돌아가도록", "게틀링 총알은 기관총처럼(궤적·속도)", "레이저포는 레일건 일반 공격과 같은 방식"):
/// - 조준: 한계 없이 360도. 왼쪽 반을 겨누면 머리(Visual/Pivot)를 포신 축으로 거울 반전(로컬 Y 배율 −1 — 늘이기 아님)해 위아래가 뒤집혀 보이지 않게 한다.
/// - 게틀링: 포신이 다 돌면(spinUpTime) 연사 fireRate·확산 spread로 누르는 동안 계속 쏜다. 탄 = Player 기관총 탄 Variant(StarShot — 같은 트레이서·Trail·탄속,
///   피해는 boltDamage, 주인 = 조종하는 Player라 적만 맞힌다).
/// - 레이저포: Player 레일건 일반 공격과 같은 방식 — 짧은 충전(chargeTime) → 그 순간 히트스캔 관통(벽은 RaycastMotor2D 지형 광선, 적은 조종하는 Player 모터의
///   OverlapAttackBox — 상자 안 모든 적에게 한 번씩 shotDamage) → 같은 풀 개체 RailgunTracer로 빛줄기·잔광 → shotInterval 뒤 다시 충전.
/// - 조준선(조종 중에만): 총구 → AimWorld()(지형에서 끊김) 직선.
/// 7차(2026-12-02 사용자 — "수류탄 방어시설은 이제 삭제하고, 그 자리를 게틀링건이나 레이저포로"): 종류는 게틀링(0)·레이저포(1)뿐이다. 전격 수류탄의
/// 비행·폭발·포물선 조준선·착탄 원을 지웠다. kind가 0·1이 아닌 옛 데이터(삭제된 값 2 등)는 쏘지 않고 직접 조종도 받지 않는다(경고는 개체마다 한 번).
/// 포신은 반동 이동만(Pivot 로컬 −X).
/// 9차(2026-12-03 사용자 — "게틀링건 데미지 2배, 최대 7초 동안 발사할 탄약, 다 쓰면 3초 재장전. 레이저포 데미지 절반, 4초 연속 발사하면 과열,
/// 사용하지 않으면 과열 게이지가 빠르게 줄고, 가득 차면 5초 동안 발사 불가"):
/// - 게틀링: 한 발 피해 boltDamage 30. 탄창 magazineSize = 발사 속도 × 7초(14발/초 → 98발 — LabDefenseSetup이 계산해 넣는다), 한 발에 1씩 쓴다.
///   0이 되면 reloadTime(3초) 재장전 뒤 가득 찬다. 재장전 중 발사 요청은 무시하고(포신이 멈춘다), 방아쇠를 누르고 있으면 끝나는 즉시 포신이 다시 돌아 쏜다.
/// - 레이저포: 한 발 피해 shotDamage 45. 과열 게이지는 '발사 중' = 방아쇠를 누르고 있는 동안(충전) + 쏜 뒤 발사 간격이 도는 동안에 heatUpTime(4초)이면 가득 찬다
///   (연타해도 발사 간격을 발사 중으로 세므로 연사와 같은 속도로 찬다). 발사 중이 아니면 coolDelay 뒤 coolTime초에 가득 → 0으로 빠르게 식는다.
///   가득 차면 overheatLockTime(5초) 동안 발사 요청을 무시하고(충전 풀림), 끝나면 게이지 0 — 방아쇠를 누르고 있으면 바로 다시 충전한다.
/// - 재장전·냉각·잠금은 조종하지 않을 때도 장치 자신의 시간(게임 시간 — Update의 Time.deltaTime)으로 진행한다. 상태는 읽기 전용 API(Ammo·AmmoMax·Reloading·Reload01·
///   Heat01·Overheated·Overheat01·CanFireNow)와 StateChanged로 내주고, 원격 조종 화면은 DungeonManager가 이것을 읽어 IDungeonRemoteDefenseSource로 넘긴다.
/// 자식: Visual/Base, Visual/Pivot, Visual/Pivot/Barrel, Visual/Pivot/Muzzle, Visual/Lights, Effects/MuzzleFlash·Charge(레이저포), AimLine(LineRenderer), Interact.
/// </summary>
[DisallowMultipleComponent]
public sealed class PropDefenseWeapon : MonoBehaviour, IDungeonPropPart, IFacilityInteractTarget, IFacilityHighlightSource, IFacilityBusy
{
    // 거울 반전 전환 여유(조준 방향 x — 거의 수직일 때 번갈아 뒤집히지 않게).
    private const float FlipHysteresis = .05f;

    [SerializeField, Tooltip("장치 종류(Prefab마다 고정 — 0 게틀링·1 레이저포, 7차에 2 전격 수류탄 삭제)")] private LabDefenseKind kind = LabDefenseKind.Gatling;
    [SerializeField, Min(10f), Tooltip("방향키 조준 회전 속도(도/초)")] private float keyAimSpeed = 150f;

    [Header("게틀링")]
    [SerializeField, Tooltip("게틀링 탄(LabDefenseTracer — Player 기관총 탄 MachineGunBullet의 Variant, StarShot)")] private StarShot boltPrefab;
    [SerializeField, Min(1f)] private float fireRate = 14f;
    [SerializeField, Min(1f), Tooltip("탄속(5차 — Player 기관총과 같은 값)")] private float boltSpeed = 120f;
    [SerializeField, Min(0f), Tooltip("한 발 피해(2026-12-04 사용자 — 9차 30의 50%인 15, 스킬 피해)")] private float boltDamage = 15f;
    [SerializeField, Range(0f, 15f)] private float spread = 2f;
    [SerializeField, Min(0f), Tooltip("쏘기 시작 전 포신이 도는 시간(초)")] private float spinUpTime = .22f;
    [SerializeField, Min(1), Tooltip("탄창(발 — 9차: 발사 속도 × 7초, 한 발에 1씩 쓴다)")] private int magazineSize = 98;
    [SerializeField, Min(.1f), Tooltip("탄을 다 쓰면 재장전(초 — 9차 3초, 끝나면 가득)")] private float reloadTime = 3f;

    [Header("레이저포(5차 — Player 레일건 일반 공격과 같은 방식)")]
    [SerializeField, Min(.02f), Tooltip("충전(레일건 준비 시간과 같은 값)")] private float chargeTime = .1f;
    [SerializeField, Min(.05f), Tooltip("한 발 뒤 다음 충전까지(레일건 실행 + 회복)")] private float shotInterval = .3f;
    [SerializeField, Min(0f), Tooltip("한 발 피해(관통 — 맞은 적마다 한 번, 스킬 피해). 2026-12-04 사용자: 초당 피해를 게틀링의 80%로 — 0.4초 주기 연사 167.5 = 게틀링 15 × 14발 210의 80%")] private float shotDamage = 67f;
    [SerializeField, Min(.05f), Tooltip("판정 상자 반폭(칸 — 레일건과 같은 값)")] private float hitHalfWidth = .3f;
    [SerializeField, Min(5f), Tooltip("막히지 않을 때 빛줄기 길이(칸)")] private float beamRange = 70f;
    [SerializeField, Tooltip("보이는 빛줄기·잔광(Player 레일건과 같은 풀 개체 RailgunTracer)")] private RailgunTracer tracerPrefab;

    [Header("레이저포 과열(9차)")]
    [SerializeField, Min(.5f), Tooltip("발사 중(방아쇠를 누른 충전 + 쏜 뒤 발사 간격) 이 시간(초)이면 과열 게이지가 가득(9차 — 4초)")] private float heatUpTime = 4f;
    [SerializeField, Min(0f), Tooltip("발사를 멈춘 뒤 식기 시작할 때까지(초 — 판단값)")] private float coolDelay = .25f;
    [SerializeField, Min(.1f), Tooltip("식을 때 가득 → 0 시간(초 — 판단값, 빠르게)")] private float coolTime = 1.5f;
    [SerializeField, Min(.1f), Tooltip("게이지가 가득 차면 발사 불가(초 — 9차 5초, 끝나면 게이지 0)")] private float overheatLockTime = 5f;

    [Header("소리·진동(DESIGN_V3 §4)")]
    [SerializeField] private FeedbackDataSO spinUpFeedback;
    [SerializeField, Tooltip("한 발(짧게 — 간격 제한 있음)")] private FeedbackDataSO fireFeedback;
    [SerializeField] private FeedbackDataSO chargeFeedback;
    [SerializeField] private FeedbackDataSO laserFireFeedback;
    [SerializeField, Tooltip("레이저포 과열 순간(9차 — 게이지가 가득 차 잠길 때 한 번)")] private FeedbackDataSO overheatFeedback;
    [SerializeField, Tooltip("게틀링이 도는 동안")] private SoundOptions spinLoop;
    [SerializeField, Tooltip("레이저 충전 중")] private SoundOptions chargeLoop;

    private Transform pivot, barrel, muzzle;
    private Vector3 barrelHome;
    private Renderer[] lights;
    private ParticleSystem muzzleFlash, chargeFx;
    private LineRenderer aimLine;
    private readonly Collider2D[] railHits = new Collider2D[64];
    private readonly HashSet<HealthBase> railSeen = new HashSet<HealthBase>();
    private readonly LabLoopSound loop = new LabLoopSound();
    private float restZ, aimAngle, clock, recoil;
    private Vector2 restDir = Vector2.up;
    private bool cached, controlled, trigger, triggerWas, flipped, warned;
    private PlayerController operatorPlayer;
    // 게틀링
    private float spin, shotTimer, lastFireFx = -10f;
    // 레이저(레일건 방식)
    private float charge, nextShotAt = -1f;
    // 9차 게틀링 탄창: 남은 탄·재장전 중인지·재장전 경과(초)
    private int ammo;
    private bool reloading;
    private float reloadElapsed;
    // 9차 레이저포 과열: 게이지(0~1)·마지막으로 발사 중이던 장치 시각(clock)·잠금 중인지·잠금 경과(초)
    private float heat, lastHotAt = -10f, overheatElapsed;
    private bool overheated;
    // 마우스로 겨눈 점(조준점), 방향 입력으로 돌리면 지운다.
    private Vector2 aimTarget;
    private bool hasAimTarget;
    private int platformMask, enemyMask;

    public LabDefenseKind Kind => kind;
    /// <summary>쓸 수 있는 종류인지(7차 — 0 게틀링·1 레이저포만, 삭제된 전격 2 등 옛 데이터는 false).</summary>
    public bool Supported => kind == LabDefenseKind.Gatling || kind == LabDefenseKind.LaserCannon;
    public bool Controlled => controlled;
    public float Charge01 => charge;
    /// <summary>지금 조준 방향(월드).</summary>
    public Vector2 AimDirection => (Vector2)(Quaternion.Euler(0f, 0f, aimAngle) * restDir);
    public Vector2 MuzzlePoint { get { Cache(); return muzzle != null ? (Vector2)muzzle.position : (Vector2)transform.position; } }
    /// <summary>머리가 거울 반전돼 있는지(왼쪽 반을 겨눔 — 검사용).</summary>
    public bool Flipped => flipped;
    /// <summary>쏜 탄 수·레이저포(레일) 발사 수(검사용).</summary>
    public int ShotsFired { get; private set; }
    public int BeamsFired { get; private set; }
    /// <summary>마지막 레이저포 한 발이 맞힌 적 수(검사용).</summary>
    public int LastRailHits { get; private set; }
    /// <summary>조준선이 실제로 그려지는지(조종 중이고 AimLine Renderer가 켜짐 — 회귀 검사용).</summary>
    public bool AimLineShown => controlled && aimLine != null && aimLine.enabled;
    /// <summary>조준선 끝(월드) = AimWorld()(지형에서 끊김).</summary>
    public Vector2 AimLineEnd => AimWorld();

    // ── 9차 탄약·과열 상태(읽기 전용 — DungeonManager가 IDungeonRemoteDefenseSource.RemoteAmmo 등으로 UI에 넘긴다) ──
    /// <summary>게틀링 남은 탄(한 발에 1씩 — 0이 되면 재장전). 게틀링이 아니면 0.</summary>
    public int Ammo => kind == LabDefenseKind.Gatling ? ammo : 0;
    /// <summary>게틀링 탄창 크기(발사 속도 × 7초 = 98발). 게틀링이 아니면 0.</summary>
    public int AmmoMax => kind == LabDefenseKind.Gatling ? Mathf.Max(1, magazineSize) : 0;
    /// <summary>게틀링 재장전 중인지(탄을 다 쓰면 reloadTime초 — 끝나면 탄창이 가득). 게틀링이 아니면 false.</summary>
    public bool Reloading => kind == LabDefenseKind.Gatling && reloading;
    /// <summary>재장전 진행 0 → 1(재장전 중이 아니면 0).</summary>
    public float Reload01 => Reloading ? Mathf.Clamp01(reloadElapsed / Mathf.Max(.01f, reloadTime)) : 0f;
    /// <summary>
    /// 레이저포 과열 게이지 0~1. 발사 중(방아쇠를 누른 충전 + 쏜 뒤 발사 간격) heatUpTime초면 1이 되고, 발사 중이 아니면 coolDelay 뒤 coolTime초에 1 → 0으로 줄어든다.
    /// 과열 잠금 중에는 1(가득)이고 잠금이 끝나면 0이다. 레이저포가 아니면 0.
    /// </summary>
    public float Heat01 => kind == LabDefenseKind.LaserCannon ? (overheated ? 1f : Mathf.Clamp01(heat)) : 0f;
    /// <summary>레이저포 과열 잠금 중인지(게이지가 가득 차면 overheatLockTime초 발사 불가). 레이저포가 아니면 false.</summary>
    public bool Overheated => kind == LabDefenseKind.LaserCannon && overheated;
    /// <summary>남은 과열 잠금 비율 1 → 0(잠금 중이 아니면 0).</summary>
    public float Overheat01 => Overheated ? Mathf.Clamp01(1f - overheatElapsed / Mathf.Max(.01f, overheatLockTime)) : 0f;
    /// <summary>
    /// 지금 쏠 수 있는 상태인지: 게틀링은 재장전 중이 아니고 탄이 있음, 레이저포는 과열 잠금이 아님(쓸 수 없는 종류는 false).
    /// 조종 여부와 보통 발사 주기(포신 회전·충전·발사 간격)는 따지지 않는다 — 장치 자체의 상태만 본다.
    /// </summary>
    public bool CanFireNow => kind switch
    {
        LabDefenseKind.Gatling => !reloading && ammo > 0,
        LabDefenseKind.LaserCannon => !overheated,
        _ => false,
    };
    /// <summary>상태가 바뀔 때 한 번(재장전 시작·끝, 과열 잠금 시작·끝, 다시 꺼낼 때 그 상태가 풀리면). Update 안에서 부른다.</summary>
    public event System.Action StateChanged;

    private static IDungeonRemoteHost Host => DungeonFacilityHost.Current as IDungeonRemoteHost;
    public bool FacilityReady => Supported && !controlled && Host != null && Host.CanUseDefenseLocally(this);
    public bool FacilityBusy => controlled;

    private void Awake() => Cache();

    private void Cache()
    {
        if (cached) return;
        cached = true;
        pivot = LabPropSettings.Find(transform, "Visual/Pivot");
        barrel = LabPropSettings.Find(transform, "Visual/Pivot/Barrel");
        muzzle = LabPropSettings.Find(transform, "Visual/Pivot/Muzzle");
        lights = LabPropSettings.Renderers(transform, "Visual/Lights");
        muzzleFlash = Particle("Effects/MuzzleFlash");
        chargeFx = Particle("Effects/Charge");
        aimLine = Line("AimLine");
        if (barrel != null) barrelHome = barrel.localPosition;
        if (pivot != null)
        {
            restZ = pivot.localEulerAngles.z;
            if (muzzle != null)
            {
                var d = (Vector2)(muzzle.position - pivot.position);
                if (d.sqrMagnitude > .0001f) restDir = d.normalized;
            }
        }
        platformMask = LayerMask.GetMask("Platform");
        enemyMask = LayerMask.GetMask("Enemy");
        ammo = Mathf.Max(1, magazineSize);   // 9차: 처음에는 탄창이 가득
    }

    private ParticleSystem Particle(string path)
    {
        var t = LabPropSettings.Find(transform, path);
        return t != null ? t.GetComponent<ParticleSystem>() : null;
    }

    private LineRenderer Line(string path)
    {
        var t = LabPropSettings.Find(transform, path);
        return t != null ? t.GetComponent<LineRenderer>() : null;
    }

    public void OnPropSpawned(DungeonProp prop)
    {
        Cache();
        controlled = trigger = triggerWas = flipped = false;
        operatorPlayer = null;
        aimAngle = 0f;
        hasAimTarget = false;
        spin = charge = recoil = shotTimer = 0f;
        nextShotAt = -1f;
        ShotsFired = BeamsFired = LastRailHits = 0;
        // 9차: 다시 꺼낼 때 탄창 가득·과열 0(재장전·잠금이 남아 있었으면 풀린 것을 알린다).
        bool wasLocked = reloading || overheated;
        ammo = Mathf.Max(1, magazineSize);
        reloading = overheated = false;
        reloadElapsed = overheatElapsed = heat = 0f;
        lastHotAt = clock - 10f;
        ShowAim(false);
        Pose();
        if (wasLocked) StateChanged?.Invoke();
    }

    public void OnPropReturning(DungeonProp prop)
    {
        loop.Stop();
        controlled = false;
        ShowAim(false);
    }

    private void OnDisable() => loop.Stop();

    public bool ShowFacilityHint(PlayerController player, FacilityInteractPoint point)
        => Supported && !controlled && Host != null && Host.CanUseDefenseLocally(this) && FacilityAccess.CanUse(player, FacilityUse.Anytime);

    public void FacilityInteract(PlayerController player, FacilityInteractPoint point)
    {
        if (!Supported || controlled || Host == null || !FacilityAccess.CanUse(player, FacilityUse.Anytime) || !Host.TryUseDefenseLocally(this)) point?.Reject();
    }

    // ── 조종(원격 조종 세션이 부른다) ──
    /// <summary>조종을 시작한다(owner = 조종하는 Player — 탄·피해의 주인, 레이저포 판정에 그 Player의 모터를 쓴다).</summary>
    public void BeginControl(PlayerController owner)
    {
        Cache();
        controlled = true;
        operatorPlayer = owner;
        trigger = triggerWas = false;
    }

    public void EndControl()
    {
        controlled = false;
        trigger = false;
        operatorPlayer = null;
        charge = 0f;
        if (chargeFx != null) chargeFx.Stop(true, ParticleSystemStopBehavior.StopEmitting);
        loop.Stop();
        ShowAim(false);
    }

    /// <summary>방향키 조준: dir −1(시계 반대)·+1(시계) 쪽으로 돌린다(한계 없음 — 360도).</summary>
    public void TurnAim(float dir, float dt)
    {
        hasAimTarget = false;
        aimAngle = Mathf.Repeat(aimAngle + dir * keyAimSpeed * dt + 180f, 360f) - 180f;
    }

    /// <summary>방향 입력 조준: 포신을 direction 쪽으로 keyAimSpeed만큼 돌린다(가까운 쪽으로, 넘치지 않게 — 360도).</summary>
    public void TurnToward(Vector2 direction, float dt)
    {
        if (direction.sqrMagnitude < .01f || dt <= 0f) return;
        hasAimTarget = false;
        float want = Vector2.SignedAngle(restDir, direction);
        aimAngle = Mathf.MoveTowardsAngle(aimAngle, want, keyAimSpeed * dt);
        aimAngle = Mathf.Repeat(aimAngle + 180f, 360f) - 180f;
    }

    /// <summary>마우스 조준: 월드 점을 향하게(360도 — 그 점이 조준점).</summary>
    public void AimAt(Vector2 world)
    {
        Cache();
        Vector2 from = pivot != null ? (Vector2)pivot.position : (Vector2)transform.position;
        var d = world - from;
        if (d.sqrMagnitude < .01f) return;
        aimAngle = Vector2.SignedAngle(restDir, d);
        hasAimTarget = true;
        aimTarget = world;
    }

    /// <summary>조준점(월드 — 크로스헤어): 마우스로 겨눴으면 그 점, 아니면 조준선이 지형에 닿는 곳.</summary>
    public Vector2 AimPoint => hasAimTarget ? aimTarget : AimWorld();

    /// <summary>발사 입력(누르고 있는 동안 true).</summary>
    public void SetTrigger(bool held) => trigger = held && controlled;

    /// <summary>조준선이 지형에 닿는 곳(월드, 지형이 없으면 fallbackRange칸 앞) — 크로스헤어·조준선 끝.</summary>
    public Vector2 AimWorld(float fallbackRange = 18f)
    {
        Cache();
        Vector2 origin = MuzzlePoint;
        var dir = AimDirection;
        var hit = RaycastMotor2D.CircleCastEnvironment(origin, 0f, dir, beamRange, platformMask);
        return hit.collider != null ? hit.point : origin + dir * fallbackRange;
    }

    private void Update()
    {
        if (!cached) return;
        float dt = Time.deltaTime;
        clock += dt;
        switch (kind)
        {
            case LabDefenseKind.Gatling: TickReload(dt); TickGatling(dt); break;
            case LabDefenseKind.LaserCannon: TickLaser(dt); break;
            default: WarnUnsupported(); break;   // 7차: 옛 데이터(삭제된 전격 2 등)는 쏘지 않는다
        }
        triggerWas = trigger;
        if (recoil > 0f) recoil = Mathf.Max(0f, recoil - dt * 12f);
        UpdateAim();
        Pose();
    }

    // 7차: 게틀링(0)·레이저포(1)가 아닌 종류는 쓸 수 없는 장치로 둔다 — 경고는 개체마다 한 번.
    private void WarnUnsupported()
    {
        if (warned) return;
        warned = true;
        Debug.LogWarning($"[PropDefenseWeapon] {name}: 종류 {(int)kind}는 쓸 수 없는 방어 장치입니다(7차에 전격 수류탄 삭제 — 0 게틀링·1 레이저포만). 쏘지 않습니다.", this);
    }

    // 9차 재장전: 탄을 다 쓰면 reloadTime초 뒤 탄창이 가득 찬다(조종하지 않아도 장치 시간으로 진행).
    private void TickReload(float dt)
    {
        if (!reloading) return;
        reloadElapsed += dt;
        if (reloadElapsed < reloadTime) return;
        reloading = false;
        reloadElapsed = 0f;
        ammo = Mathf.Max(1, magazineSize);
        StateChanged?.Invoke();
    }

    private void StartReload()
    {
        if (reloading) return;
        reloading = true;
        reloadElapsed = 0f;
        shotTimer = 0f;
        StateChanged?.Invoke();
    }

    private void TickGatling(float dt)
    {
        // 9차: 재장전 중 발사 요청은 무시한다(포신이 멈춘다) — 방아쇠를 누르고 있으면 재장전이 끝나는 즉시 포신이 다시 돌아(spinUpTime) 쏜다.
        bool firing = trigger && !reloading;
        float before = spin;
        spin = Mathf.MoveTowards(spin, firing ? 1f : 0f, dt / Mathf.Max(.05f, spinUpTime));
        if (firing && before <= 0f && spin > 0f) LabFeedback.Play(spinUpFeedback, MuzzlePoint);
        if (firing && spin >= 1f)
        {
            shotTimer -= dt;
            while (shotTimer <= 0f && ammo > 0)
            {
                shotTimer += 1f / fireRate;
                FireBolt();
            }
            if (ammo <= 0) StartReload();
        }
        else shotTimer = 0f;
        loop.Tick(spinLoop, spin > .05f, MuzzlePoint, 60f, spin);
    }

    // 게틀링 한 발: Player 기관총 탄(StarShot)을 총구에서 조준 방향 ± 확산으로 쏜다(같은 탄 Prefab 계열 — 트레이서·탄속이 같다). 9차: 탄 1발을 쓴다.
    private void FireBolt()
    {
        ShotsFired++;
        ammo = Mathf.Max(0, ammo - 1);
        recoil = 1f;
        var dir = (Vector2)(Quaternion.Euler(0f, 0f, Random.Range(-spread, spread)) * AimDirection);
        Vector2 origin = MuzzlePoint;
        float angle = Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg;
        if (muzzleFlash != null)
        {
            muzzleFlash.transform.SetPositionAndRotation(origin, Quaternion.Euler(0f, 0f, angle));
            muzzleFlash.Emit(3);
        }
        if (clock - lastFireFx >= .07f) { lastFireFx = clock; LabFeedback.Play(fireFeedback, origin, 60f); }
        if (boltPrefab == null || WorldEntityPool.Instance == null) return;
        var shot = WorldEntityPool.Instance.Spawn(boltPrefab, origin, Quaternion.Euler(0f, 0f, angle)) as StarShot;
        if (shot == null) return;
        shot.SetFireDirection(dir);
        shot.SetMuzzlePosition(origin);
        // 2026-12-04 사용자: 방어 시설 피해는 스킬 피해(쉴드 0인 적을 브레이크시킨다).
        shot.Initialize(operatorPlayer, new WeaponBaseSO.DamageInfo { damage = boltDamage, damageType = DamageType.Skill }, boltSpeed, 0, platformMask);
    }

    // 레이저포(레일건 방식): 누르고 있으면 chargeTime 충전 → 발사 → shotInterval 뒤 다시 충전. 덜 찬 채 떼면 충전이 풀린다.
    // 9차 과열: '발사 중' = 방아쇠를 누르고 있거나(충전) 쏜 뒤 발사 간격이 도는 동안 — 그동안 게이지가 dt ÷ heatUpTime씩 찬다
    // (연타해도 발사 간격을 발사 중으로 세므로 연사와 같은 속도로 찬다). 발사 중이 아니면 coolDelay 뒤 초당 1 ÷ coolTime씩 식는다.
    // 가득 차면 overheatLockTime초 동안 발사 요청을 무시하고, 끝나면 게이지 0 — 방아쇠를 누르고 있으면 그 프레임부터 다시 충전한다.
    private void TickLaser(float dt)
    {
        if (overheated)
        {
            overheatElapsed += dt;
            if (overheatElapsed < overheatLockTime)
            {
                CancelCharge();
                loop.Tick(chargeLoop, false, MuzzlePoint);
                return;
            }
            overheated = false;
            overheatElapsed = heat = 0f;
            lastHotAt = clock - coolDelay;
            StateChanged?.Invoke();
        }
        bool cycling = clock < nextShotAt;
        if (trigger || cycling)
        {
            heat += dt / Mathf.Max(.5f, heatUpTime);
            lastHotAt = clock;
        }
        else if (clock - lastHotAt >= coolDelay) heat = Mathf.Max(0f, heat - dt / Mathf.Max(.1f, coolTime));
        if (heat >= 1f)
        {
            StartOverheat();
            loop.Tick(chargeLoop, false, MuzzlePoint);
            return;
        }
        if (cycling)
        {
            charge = 0f;
            loop.Tick(chargeLoop, false, MuzzlePoint);
            return;
        }
        if (trigger)
        {
            if (charge <= 0f)
            {
                LabFeedback.Play(chargeFeedback, MuzzlePoint, 60f);
                if (chargeFx != null) chargeFx.Play(true);
            }
            charge = Mathf.Min(1f, charge + dt / Mathf.Max(.02f, chargeTime));
            if (charge >= 1f) FireRail();
        }
        else if (charge > 0f)
        {
            charge = 0f;
            if (chargeFx != null) chargeFx.Stop(true, ParticleSystemStopBehavior.StopEmitting);
        }
        loop.Tick(chargeLoop, trigger && charge > 0f && charge < 1f, MuzzlePoint, 60f);
    }

    // 9차: 과열 잠금 시작 — 충전을 풀고 과열 소리를 한 번 낸다(잠금 동안 게이지 1, overheatLockTime초 뒤 0).
    private void StartOverheat()
    {
        overheated = true;
        overheatElapsed = 0f;
        heat = 1f;
        CancelCharge();
        LabFeedback.Play(overheatFeedback, MuzzlePoint, 60f);
        StateChanged?.Invoke();
    }

    private void CancelCharge()
    {
        if (charge > 0f && chargeFx != null) chargeFx.Stop(true, ParticleSystemStopBehavior.StopEmitting);
        charge = 0f;
    }

    // 레일건 한 발(RailgunWeaponSO.Fire와 같은 방식): 회전축 중심 축(레일건의 '몸 중심 높이 총구 축')에서 지형 광선으로 끝을 찾고,
    // 그 축에서 끝까지 덮는 회전 상자 안의 모든 적에게 한 번씩 피해(관통). 보이는 빛줄기는 같은 풀 개체 RailgunTracer가 그린다.
    private void FireRail()
    {
        charge = 0f;
        BeamsFired++;
        nextShotAt = clock + shotInterval;
        recoil = 1f;
        if (chargeFx != null) chargeFx.Stop(true, ParticleSystemStopBehavior.StopEmitting);
        Vector2 direction = AimDirection, muzzlePoint = MuzzlePoint;
        Vector2 from = pivot != null ? (Vector2)pivot.position : muzzlePoint;
        float back = Mathf.Max(0f, Vector2.Dot(muzzlePoint - from, direction));
        from = muzzlePoint - direction * back;
        RaycastHit2D wall = RaycastMotor2D.CircleCastEnvironment(from, 0f, direction, beamRange + back, platformMask);
        bool blocked = wall.collider != null;
        float reach = blocked ? wall.distance : beamRange + back;   // 축에서 끝까지
        float length = Mathf.Max(0f, reach - back);                  // 총구에서 끝까지(보이는 빛줄기)
        float angle = Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg;
        LastRailHits = DamageRail(from, direction, reach, angle, muzzlePoint, length);
        LabFeedback.Play(laserFireFeedback, muzzlePoint, 60f);
        if (tracerPrefab != null && WorldEntityPool.Instance != null)
        {
            var tracer = WorldEntityPool.Instance.Spawn(tracerPrefab, muzzlePoint, Quaternion.Euler(0f, 0f, angle)) as RailgunTracer;
            if (tracer != null) tracer.Play(muzzlePoint, direction, length, blocked);
        }
    }

    // 축(from)에서 끝(reach)까지 덮는 회전 상자 안의 적에게 한 번씩 피해(조종하는 Player 모터의 OverlapAttackBox — 기존 물리 판정). 맞힌 적 수를 돌려준다.
    private int DamageRail(Vector2 from, Vector2 direction, float reach, float angle, Vector2 muzzlePoint, float length)
    {
        var motor = operatorPlayer != null ? operatorPlayer.Motor : null;
        if (motor == null || reach <= 0f) return 0;
        RaycastMotor2D.InvalidateAttackQuerySync();
        int count = motor.OverlapAttackBox(from + direction * (reach * .5f), new Vector2(reach, hitHalfWidth * 2f), angle, railHits, enemyMask);
        int hits = 0;
        railSeen.Clear();
        var info = new WeaponBaseSO.DamageInfo { damage = shotDamage, damageType = DamageType.Skill };   // 2026-12-04 사용자: 스킬 피해
        for (int i = 0; i < count; i++)
        {
            Collider2D hit = railHits[i];
            railHits[i] = null;
            if (hit == null) continue;
            HealthBase health = hit.GetComponentInParent<HealthBase>();
            if (health == null || !railSeen.Add(health)) continue;
            if (health is not EnemyHealth enemy || health.IsInvincible) continue;
            if (enemy.enemyShieldSystem != null && enemy.enemyShieldSystem.IsSpawnLocked) continue;
            float along = Mathf.Clamp(Vector2.Dot((Vector2)hit.bounds.center - muzzlePoint, direction), 0f, length);
            if (WeaponTraitEffects.ApplyEnemyHit(enemy, info, muzzlePoint + direction * along)) hits++;
        }
        railSeen.Clear();
        return hits;
    }

    // 조준선(4차 — 조종 중에만): 총구 → AimWorld() 직선(지형에서 끊김). 새 물리 질의 없음(AimWorld만).
    private void UpdateAim()
    {
        ShowAim(controlled);
        if (!controlled || aimLine == null) return;
        Vector2 from = MuzzlePoint, to = AimWorld();
        float z = aimLine.transform.position.z;
        aimLine.useWorldSpace = true;
        aimLine.positionCount = 2;
        aimLine.SetPosition(0, new Vector3(from.x, from.y, z));
        aimLine.SetPosition(1, new Vector3(to.x, to.y, z));
    }

    private void ShowAim(bool on)
    {
        if (aimLine != null && aimLine.enabled != on) aimLine.enabled = on;
    }

    // 자세: 회전(휴식 각도 + 조준 각) + 왼쪽 반을 겨누면 포신 축으로 거울 반전(위아래가 뒤집혀 보이지 않게 — 늘이기 아님) + 포신 반동 + 표시등
    // (9차: 재장전·과열 잠금 중에는 표시등이 위험색으로 깜박인다 — 3차 과열 표시와 같은 색).
    private void Pose()
    {
        float x = AimDirection.x;
        if (x < -FlipHysteresis) flipped = true;
        else if (x > FlipHysteresis) flipped = false;
        if (pivot != null)
        {
            pivot.localRotation = Quaternion.Euler(0f, 0f, restZ + aimAngle);
            var scale = new Vector3(1f, flipped ? -1f : 1f, 1f);
            if (pivot.localScale != scale) pivot.localScale = scale;
        }
        if (barrel != null) barrel.localPosition = barrelHome + Vector3.left * (.06f * recoil);
        if (Reloading || Overheated)
        {
            LabPropSettings.Tint(lights, LabColors.Hazard, 1.1f + Mathf.Sin(clock * 10f) * .35f);
            return;
        }
        float glow = controlled ? 1.6f + spin * .6f + charge : .7f + Mathf.Sin(clock * 2f) * .15f;
        LabPropSettings.Tint(lights, LabColors.Function, glow);
    }
}
