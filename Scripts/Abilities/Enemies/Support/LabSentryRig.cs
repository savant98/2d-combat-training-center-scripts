using UnityEngine;

/// <summary>
/// 연구소 포탑 Enemy(LabSentryFloor·LabSentryCeiling)의 머리 자세·조준선·발광·피격 반응과 방 클리어 정지(IDungeonSentry)를 맡는다(2026-12-01, 설계 DESIGN_V3 §3.6).
/// - 감지: 노릴 대상(EnemyTargeting — 기본 Player)이 사거리·조준 한계(휴식 방향 기준 ±maxAimAngle) 안에 있고, 이 적의 모터 질의(RaycastEnvironment)로 본
///   머리 → 대상 사이에 지형이 없으면 '보인다'. 지형 광선은 데이터의 sightCheckInterval마다(개체별 위상) 한 번, 각도 계산은 매 프레임이다.
/// - 머리: Model/Pivot의 Z 회전만 쓴다(기계 본체 Scale 금지). 대기 중 보이면 trackTurnSpeed로 따라가고, 안 보이면 천천히 훑는다.
///   조준(Aim) 중에는 aimTurnSpeed로 따라가고, 고정(Lock)·발사(Fire) 중에는 고정한 각도를 지킨다. 포신(Barrel)은 쏠 때 축을 따라 물러났다 돌아온다(이동만).
/// - 발광: 렌즈·포신 끝(빨강 — 실제 피해 부위)과 흰 발광선의 _Intensity를 MaterialPropertyBlock으로 바꾼다(공유 재질 유지).
/// - 조준선(Aim, 월드 좌표 LineRenderer): 조준 중 가늘게 깜빡이고 고정 중 굵게 멈춘다. 총구에서 첫 지형까지(모터 질의).
/// - 정지(방 클리어 — PropTurretMount가 부른다): AI를 멈추고(AiBrain.PauseBrain) 머리를 숙이고 렌즈·조준선을 끈다. 등장 끝(ExitFreeze)이 AI를 다시 켜도 다음 프레임에 다시 멈춘다.
///   정지 해제는 AI를 다시 켜고 첫 조준 지연을 다시 센다. 정지 중에도 체력은 그대로라 직접 부술 수 있다.
/// - 피격: EnemyHealth.DamageApplied(정적 이벤트, 이 적만 거름)로 머리 움찔(회전) + 피격 소리. 붉은 피격 깜빡임은 EnemyHealth.hitSprites가 맡는다.
/// - 파괴: OnDeath에 파편 Feedback(breakBurstFeedback). 파괴 소리·진동은 EnemyHealth.destroyFeedback(LabTurretBreakFeedback)이다.
/// 실행 순서 -10: AiBrain(0)보다 먼저 정지를 다시 걸고 감지를 갱신한다. 자세·발광·조준선은 패턴이 바꾼 상태를 같은 프레임에 그리도록 LateUpdate에서 적용한다.
/// </summary>
[DefaultExecutionOrder(-10)]
[DisallowMultipleComponent]
public sealed class LabSentryRig : MonoBehaviour, IDungeonSentry
{
    public enum AimMode { Track, Aim, Lock, Fire }

    private static readonly int IntensityId = Shader.PropertyToID("_Intensity");

    [Header("연결")]
    [SerializeField] private EnemyController controller;
    [SerializeField] private LabSentryBurstAbility burst;
    [Tooltip("머리 회전축(Z 회전만). 부모(Model)의 위쪽이 휴식 방향이다.")]
    [SerializeField] private Transform pivot;
    [Tooltip("포신(쏠 때 축을 따라 물러남 — 이동만)")]
    [SerializeField] private Transform barrel;
    [Tooltip("총구(탄이 나오는 곳, Barrel 아래)")]
    [SerializeField] private Transform firePoint;
    [Tooltip("빨강 렌즈(피해 부위)")]
    [SerializeField] private SpriteRenderer[] lenses = System.Array.Empty<SpriteRenderer>();
    [Tooltip("빨강 포신 끝(피해 부위)")]
    [SerializeField] private SpriteRenderer[] muzzleGlows = System.Array.Empty<SpriteRenderer>();
    [Tooltip("흰 발광선")]
    [SerializeField] private SpriteRenderer[] trims = System.Array.Empty<SpriteRenderer>();
    [Tooltip("총구 섬광(에너지 면 — 크기 변화 허용, 평소 꺼짐)")]
    [SerializeField] private SpriteRenderer muzzleFlash;
    [Tooltip("조준선(월드 좌표, 평소 꺼짐)")]
    [SerializeField] private LineRenderer aimLine;

    [Header("소리·진동")]
    [Tooltip("맞았을 때(LabTurretHitFeedback)")]
    [SerializeField] private FeedbackDataSO hitFeedback;
    [Tooltip("부서질 때 파편(소리·진동은 EnemyHealth.destroyFeedback)")]
    [SerializeField] private FeedbackDataSO breakBurstFeedback;

    [Header("정지 자세(방 클리어)")]
    [Tooltip("휴식 방향에서 머리를 숙이는 각도(도, +는 반시계). 90을 넘기면 포신이 수평 아래로 처진다.")]
    [SerializeField] private float haltBowAngle = 95f;
    [SerializeField, Min(1f)] private float haltTurnSpeed = 120f;
    [Tooltip("정지 중 흰 발광선 밝기 비율(대비 선이 남도록 0.25 이상)")]
    [SerializeField, Range(0f, 1f)] private float haltTrimLevel = .32f;

    [Header("대기 훑기(대상이 안 보일 때)")]
    [SerializeField, Min(0f)] private float scanAmplitude = 16f;
    [SerializeField, Min(.1f)] private float scanPeriod = 3.6f;
    [SerializeField, Min(1f)] private float scanTurnSpeed = 40f;

    [Header("발광 세기(_Intensity)")]
    [SerializeField, Min(0f)] private float trimIntensity = 1.4f;
    [SerializeField, Min(0f)] private float lensIdle = 1.6f;
    [SerializeField, Min(0f)] private float lensTrack = 2.2f;
    [SerializeField, Min(0f)] private float lensAimLow = 2.2f;
    [SerializeField, Min(0f)] private float lensAimHigh = 3.4f;
    [SerializeField, Min(0f)] private float lensLock = 4f;
    [Tooltip("포신 끝 = 렌즈 × 이 값 (+ 쏠 때 번쩍)")]
    [SerializeField, Min(0f)] private float muzzleGlowScale = .8f;
    [SerializeField, Min(0f)] private float shotGlow = 5f;
    [Tooltip("조준 중 깜빡임 속도(라디안/초)")]
    [SerializeField, Min(0f)] private float aimPulseSpeed = 22f;

    [Header("조준선")]
    [SerializeField, Min(.005f)] private float aimLineWidth = .05f;
    [SerializeField, Min(.005f)] private float lockLineWidth = .11f;
    [SerializeField, Min(0f)] private float aimLineLow = 1.1f;
    [SerializeField, Min(0f)] private float aimLineHigh = 2.1f;
    [SerializeField, Min(0f)] private float lockLineIntensity = 3.2f;

    [Header("반동·움찔")]
    [SerializeField, Min(0f)] private float recoilDistance = .08f;
    [SerializeField, Min(.01f)] private float recoilReturn = .1f;
    [SerializeField, Min(0f)] private float flinchAngle = 6f;
    [SerializeField, Min(.01f)] private float flinchTime = .14f;
    [SerializeField, Min(.01f)] private float flashTime = .06f;

    private EnemyHealth health;
    private MaterialPropertyBlock block;
    private EnemyCheckTimer sightTimer;
    private Transform cachedTarget;
    private Collider2D cachedTargetCollider;
    private Vector3 barrelHome, flashScale;
    private float muzzleReach = 1.37f;
    private int sightMask;
    private bool cached, halted, dead;
    private AimMode mode = AimMode.Track;
    private float angle, lockedAngle, targetAngle, engageAt, clock;
    private bool hasTarget, targetInCone, targetVisible;
    private float recoil, flinch, flinchSign = 1f, flash;
    private int shots;
    private float lastLens = -1f, lastMuzzle = -1f, lastTrim = -1f;

    // ── 읽기 전용 상태(패턴·검증용) ──
    public bool SentryHalted => halted;
    public bool IsDead => dead;
    public AimMode Mode => mode;
    /// <summary>휴식 방향 기준 머리 각도(도, +는 반시계 — 움찔 제외).</summary>
    public float HeadAngle => angle;
    /// <summary>대상이 사거리·조준 한계 안에서 지형에 막히지 않고 보이는지(지형 광선은 주기 확인).</summary>
    public bool TargetVisible => hasTarget && targetInCone && targetVisible;
    /// <summary>등장·정지 해제 뒤 지연이 지나 조준을 시작해도 되는지.</summary>
    public bool CanEngage => !halted && !dead && Time.time >= engageAt;
    public bool AimLineVisible => aimLine != null && aimLine.enabled;
    public Vector2 PivotPosition => pivot != null ? (Vector2)pivot.position : (Vector2)transform.position;
    /// <summary>휴식 방향(지상형 위, 천장형 아래 — Pivot 부모의 위쪽).</summary>
    public Vector2 RestDirection => pivot != null && pivot.parent != null ? (Vector2)pivot.parent.up : Vector2.up;
    /// <summary>지금 포신이 겨누는 방향(움찔 제외).</summary>
    public Vector2 AimDirection => (Vector2)(Quaternion.Euler(0f, 0f, angle) * RestDirection);
    /// <summary>쉬고 있는 포신의 총구 자리(반동 제외).</summary>
    public Vector2 MuzzlePosition => PivotPosition + AimDirection * muzzleReach;
    private LabSentryBurstDataSO Settings => burst != null ? burst.Settings : null;

    private void Awake() => Cache();

    private void Cache()
    {
        if (cached) return;
        cached = true;
        if (controller == null) controller = GetComponent<EnemyController>();
        if (burst == null) burst = GetComponent<LabSentryBurstAbility>();
        block = new MaterialPropertyBlock();
        sightMask = LayerMask.GetMask("Platform");
        health = controller != null ? controller.Health : GetComponentInChildren<EnemyHealth>(true);
        if (health != null) health.OnDeath += HandleDeath;
        if (barrel != null) barrelHome = barrel.localPosition;
        if (muzzleFlash != null) flashScale = muzzleFlash.transform.localScale;
        if (pivot != null && firePoint != null)
        {
            // Prefab의 휴식 자세(포신 반동 없음)에서 회전축 → 총구 거리.
            float reach = ((Vector2)pivot.InverseTransformPoint(firePoint.position)).magnitude;
            if (reach > .01f) muzzleReach = reach;
        }
    }

    private void OnEnable()
    {
        Cache();
        halted = dead = false;
        mode = AimMode.Track;
        angle = lockedAngle = targetAngle = 0f;
        recoil = flinch = flash = 0f;
        hasTarget = targetInCone = targetVisible = false;
        lastLens = lastMuzzle = lastTrim = -1f;
        var settings = Settings;
        sightTimer.StartStaggered(settings != null ? settings.sightCheckInterval : .1f);
        engageAt = Time.time + EngageDelay();
        // 고정 포대: 넉백·외력을 받지 않는다(이동은 Velocity 0 그대로 — RaycastMotor2D 경로 유지).
        if (controller != null) controller.IgnoreExternalForces = true;
        EnemyHealth.DamageApplied += OnDamageApplied;
        ApplyPose();
        ShowAimLine(false);
        ShowFlash(false);
        ApplyGlows();
    }

    private void OnDisable()
    {
        EnemyHealth.DamageApplied -= OnDamageApplied;
        ShowAimLine(false);
        ShowFlash(false);
        recoil = 0f;
        if (barrel != null) barrel.localPosition = barrelHome;
    }

    private void OnDestroy()
    {
        if (health != null) health.OnDeath -= HandleDeath;
    }

    // ── IDungeonSentry ──
    public void SetSentryHalted(bool halt, bool instant)
    {
        Cache();
        if (dead) return;
        var brain = controller != null ? controller.Brain : null;
        if (halt)
        {
            halted = true;
            mode = AimMode.Track;
            if (brain != null && !brain.isPaused) brain.PauseBrain();   // 패턴 OnStop이 조준을 끈다
            ShowAimLine(false);
            if (instant)
            {
                angle = haltBowAngle;
                ApplyPose();
                ApplyGlows();
            }
            return;
        }
        if (!halted) return;
        halted = false;
        engageAt = Time.time + EngageDelay();
        // 아직 등장 중이면 등장 끝(ExitFreeze)이 AI를 켠다.
        bool spawning = EnemyPool.Instance != null && controller != null && EnemyPool.Instance.IsSpawning(controller);
        if (brain != null && brain.IsPaused && !spawning) brain.ResumeBrain();
        if (instant)
        {
            angle = 0f;
            ApplyPose();
            ApplyGlows();
        }
    }

    // ── 패턴이 부르는 것 ──
    public void SetMode(AimMode next)
    {
        if (next == AimMode.Lock || (next == AimMode.Fire && mode != AimMode.Lock)) lockedAngle = angle;
        mode = next;
    }

    public void PlayShot()
    {
        recoil = 1f;
        flash = flashTime;
        shots++;
    }

    private float EngageDelay()
    {
        var settings = Settings;
        return settings == null ? .6f : settings.engageDelay + settings.engageStagger * sightTimer.Phase;
    }

    private void Update()
    {
        if (dead) return;
        if (halted)
        {
            // 등장 끝(ExitFreeze)이나 다른 경로가 AI를 다시 켜도 정지 중이면 AiBrain보다 먼저 다시 멈춘다.
            var brain = controller != null ? controller.Brain : null;
            if (brain != null && !brain.IsPaused) brain.PauseBrain();
            return;
        }
        Sense();
    }

    // 대상 각도는 매 프레임, 지형 광선은 주기마다.
    private void Sense()
    {
        var settings = Settings;
        float range = settings != null ? settings.range : 16f;
        float maxAim = settings != null ? settings.maxAimAngle : 80f;
        var target = EnemyTargeting.TargetOf(controller);
        hasTarget = target != null && Alive(target);
        if (!hasTarget)
        {
            targetInCone = targetVisible = false;
            return;
        }
        Vector2 origin = PivotPosition;
        Vector2 toTarget = TargetPoint(target) - origin;
        float distance = toTarget.magnitude;
        float signedAngle = Vector2.SignedAngle(RestDirection, toTarget);
        targetAngle = Mathf.Clamp(signedAngle, -maxAim, maxAim);
        // 한계 경계에서 깜빡이지 않게 5도 여유(2차 포탑과 같음)
        targetInCone = distance > .1f && distance <= range && Mathf.Abs(signedAngle) <= maxAim + 5f;
        if (!targetInCone)
        {
            targetVisible = false;
            return;
        }
        if (settings != null && !settings.requireLineOfSight)
        {
            targetVisible = true;
            return;
        }
        if (!sightTimer.Due(settings != null ? settings.sightCheckInterval : .1f)) return;
        targetVisible = controller == null || controller.Motor == null
            || controller.Motor.RaycastEnvironment(origin, toTarget / distance, distance, sightMask).collider == null;
    }

    private static bool Alive(Transform target)
    {
        if (!target.gameObject.activeInHierarchy) return false;
        var player = EnemyTargeting.Player;
        if (player == null || target != player.transform) return true;
        return player.isActiveAndEnabled && player.Health != null && !player.Health.IsDead;
    }

    // 대상 몸통 가운데(Collider 오프셋). 서버 조준점처럼 Collider가 없으면 Transform 자리.
    private Vector2 TargetPoint(Transform target)
    {
        if (target != cachedTarget)
        {
            cachedTarget = target;
            cachedTargetCollider = target.GetComponent<Collider2D>();
        }
        return cachedTargetCollider != null ? (Vector2)target.TransformPoint(cachedTargetCollider.offset) : (Vector2)target.position;
    }

    private void LateUpdate()
    {
        if (dead || pivot == null) return;
        if (!halted && controller != null && controller.Brain != null && controller.Brain.IsPaused)
        {
            ShowAimLine(false);
            ShowFlash(false);
            return;
        }
        float dt = Time.deltaTime;
        clock += dt;
        var settings = Settings;
        float desired, speed;
        if (halted)
        {
            desired = haltBowAngle;
            speed = haltTurnSpeed;
        }
        else switch (mode)
        {
            case AimMode.Aim:
                desired = TargetVisible ? targetAngle : angle;
                speed = settings != null ? settings.aimTurnSpeed : 260f;
                break;
            case AimMode.Lock:
            case AimMode.Fire:
                desired = lockedAngle;
                speed = 720f;
                break;
            default:
                if (TargetVisible)
                {
                    desired = targetAngle;
                    speed = settings != null ? settings.trackTurnSpeed : 90f;
                }
                else
                {
                    // 개체마다 다른 위상으로 천천히 훑는다(전역 난수 대신 생성 순번 위상).
                    desired = scanAmplitude * Mathf.Sin((clock / scanPeriod + sightTimer.Phase) * Mathf.PI * 2f);
                    speed = scanTurnSpeed;
                }
                break;
        }
        angle = Mathf.MoveTowards(angle, desired, speed * dt);
        if (recoil > 0f) recoil = Mathf.Max(0f, recoil - dt / recoilReturn);
        if (flinch > 0f) flinch = Mathf.Max(0f, flinch - dt / flinchTime);
        if (flash > 0f) flash = Mathf.Max(0f, flash - dt);
        ApplyPose();
        UpdateFlash();
        ApplyGlows();
        UpdateAimLine();
    }

    private void ApplyPose()
    {
        if (pivot != null) pivot.localRotation = Quaternion.Euler(0f, 0f, angle + flinchSign * flinchAngle * flinch);
        if (barrel != null) barrel.localPosition = barrelHome + Vector3.down * (recoilDistance * recoil);
    }

    // 총구 섬광: 쏜 순간 켜져 flashTime 동안 줄어든다. 발마다 좌우를 뒤집어 같은 모양이 반복되지 않게 한다(에너지 면이라 크기 변화 허용).
    private void UpdateFlash()
    {
        if (muzzleFlash == null) return;
        bool on = flash > 0f && !halted;
        ShowFlash(on);
        if (!on) return;
        float t = flash / flashTime;
        // GlowMultiply는 SpriteRenderer.flipX를 따르지 않으므로 X 배율 부호로 뒤집는다.
        float s = .7f + .4f * t;
        float side = (shots & 1) == 1 ? -1f : 1f;
        muzzleFlash.transform.localScale = new Vector3(flashScale.x * side * s, flashScale.y * s, flashScale.z);
    }

    private void ShowFlash(bool on)
    {
        if (muzzleFlash != null && muzzleFlash.enabled != on) muzzleFlash.enabled = on;
    }

    private void ApplyGlows()
    {
        float lens;
        if (halted || dead) lens = 0f;
        else switch (mode)
        {
            case AimMode.Aim: lens = Mathf.Lerp(lensAimLow, lensAimHigh, .5f + .5f * Mathf.Sin(clock * aimPulseSpeed)); break;
            case AimMode.Lock:
            case AimMode.Fire: lens = lensLock; break;
            default: lens = TargetVisible ? lensTrack : lensIdle * (.88f + .12f * Mathf.Sin(clock * 2.2f)); break;
        }
        float muzzle = halted || dead ? 0f : lens * muzzleGlowScale + shotGlow * Mathf.Clamp01(flash / flashTime);
        float trim = trimIntensity * (halted ? haltTrimLevel : 1f);
        SetIntensity(lenses, lens, ref lastLens);
        SetIntensity(muzzleGlows, muzzle, ref lastMuzzle);
        SetIntensity(trims, trim, ref lastTrim);
    }

    private void SetIntensity(SpriteRenderer[] renderers, float value, ref float last)
    {
        if (renderers == null || Mathf.Abs(value - last) < .001f) return;
        last = value;
        foreach (var r in renderers) SetIntensity(r, value);
    }

    private void SetIntensity(Renderer renderer, float value)
    {
        if (renderer == null) return;
        renderer.GetPropertyBlock(block);
        block.SetFloat(IntensityId, value);
        renderer.SetPropertyBlock(block);
    }

    private void UpdateAimLine()
    {
        bool on = !halted && !dead && (mode == AimMode.Aim || mode == AimMode.Lock);
        ShowAimLine(on);
        if (!on || aimLine == null) return;
        var settings = Settings;
        float range = settings != null ? settings.range : 16f;
        Vector2 direction = AimDirection;
        Vector2 origin = MuzzlePosition;
        float length = range;
        if (controller != null && controller.Motor != null)
        {
            var hit = controller.Motor.RaycastEnvironment(origin, direction, range, sightMask);
            if (hit.collider != null) length = hit.distance;
        }
        Vector2 end = origin + direction * length;
        float z = aimLine.transform.position.z;
        aimLine.positionCount = 2;
        aimLine.SetPosition(0, new Vector3(origin.x, origin.y, z));
        aimLine.SetPosition(1, new Vector3(end.x, end.y, z));
        bool locked = mode == AimMode.Lock;
        float width = locked ? lockLineWidth : aimLineWidth;
        aimLine.startWidth = width;
        aimLine.endWidth = width;
        SetIntensity(aimLine, locked ? lockLineIntensity : Mathf.Lerp(aimLineLow, aimLineHigh, .5f + .5f * Mathf.Sin(clock * aimPulseSpeed)));
    }

    private void ShowAimLine(bool on)
    {
        if (aimLine != null && aimLine.enabled != on) aimLine.enabled = on;
    }

    // 이 포탑이 실제로 체력을 잃었을 때만: 머리 움찔(회전) + 피격 소리(Player가 가까울 때만).
    private void OnDamageApplied(EnemyHealth target, WeaponBaseSO.DamageInfo info, float applied)
    {
        if (target != health || applied <= 0f || dead) return;
        flinch = 1f;
        flinchSign = -flinchSign;
        LabFeedback.Play(hitFeedback, PivotPosition);
    }

    private void HandleDeath()
    {
        if (dead) return;
        dead = true;
        ShowAimLine(false);
        ShowFlash(false);
        ApplyGlows();
        LabFeedback.Play(breakBurstFeedback, PivotPosition);
    }
}
