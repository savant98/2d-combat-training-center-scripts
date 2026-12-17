using System.Collections.Generic;
using UnityEngine;

// 결정 잠행기(CrystalStalker) 결정 창 발사(2026-12-17 광학병기훈련 새 적 — Driller 드릴 발사 자리,
// 2026-12-18 사용자 변경 "공중에서 쏘는 게 어색하니 바닥에 누워서 포물선으로 날리기, 예고선은 없는 게 자연스러움, 거리를 벌려서 사용").
// 준비: 플레이어 쪽을 보고 띠 가운데를 축으로 몸을 90도 눕히며 바닥에 내려앉는다(CrystalStalkerRig.TiltAngle·LieDrop).
//   이어서 바닥에 닿은 뒤쪽을 축으로 앞(창)을 들어 발사 각을 잡는다(RaiseAngle). 각은 Player 자리에 떨어지는 포물선이 되게 고르고,
//   준비가 끝나기 aimLockTime 전까지 Player를 따라간다. 예고선은 없다.
// 실행: 창이 몸에서 떨어져 포물선으로 날아간다(발사 속도 = 발사 각·중력으로 Player 자리에 닿게 계산, 범위로 자름).
//   날아가는 창(shot)은 FacingObject 아래의 별도 표시로, 속도 방향으로 돈다. 창 끝이 지형에 닿으면(모터 광선) 꽂힌 채 빛을 잃고 사라진다.
//   판정은 Driller 드릴 발사와 같다: 이번 프레임에 창이 지나간 구간 전체를 모터 OverlapAttackBox로 검사하고, 한 번 쏠 때 Player마다 한 번만 맞힌다.
// 회수: 다시 일어선 뒤 띠 아래에서 새 창이 자란다(CrystalStalkerRig.Regrow — 성장 그림 교체, Scale 변형 없음).
// 2026-12-18 검수 지시 2차:
// - 앞을 들기 시작하면 발사 장치(띠·결정 면)가 창 축을 돌며 빨라지고 몸이 잘게 떨며, 띠에서 회전 고리·불꽃·김이 뿜어진다(Scale 변형 없음).
//   쏘면 회전이 잦아든다.
// - 날아가는 탄두(창) 뒤에 Trail·불꽃·끝 빛이 붙는다. 탄두가 지형이나 Player에 닿으면 그 자리에서 폭발 효과를 내고 사라진다(폭발 피해 없음 —
//   피해는 창이 지나간 구간 판정 한 번뿐). Trail은 폭발 뒤 자연스럽게 사라질 때까지 남긴다.
public sealed class CrystalStalkerLanceAbility : AiAbility
{
    private static readonly int IntensityId = Shader.PropertyToID("_Intensity");

    [SerializeField] private CrystalStalkerRig rig;
    [Tooltip("날아가는 창 표시(FacingObject 아래, 원점·피벗 = Model 원점과 같게 그린 창 그림)입니다.")]
    [SerializeField] private Transform shot;
    [Tooltip("날아가는 창의 발광 부품(창·결정 면·창 끝)입니다. 사라질 때 함께 어두워집니다.")]
    [SerializeField] private SpriteRenderer[] shotParts = new SpriteRenderer[0];
    [Tooltip("날아가는 창 뒤 꼬리입니다. 날아간 거리만큼 밝아집니다.")]
    [SerializeField] private SpriteRenderer shotTrail;
    [Tooltip("꼬리가 다 밝아지는 비행 거리(칸)입니다.")]
    [SerializeField, Min(.01f)] private float trailFullDistance = 1.5f;
    [Header("Effects")]
    [Tooltip("발사 장치 회전 효과(띠 가운데, Rig 아래)입니다. 회전 빠르기 비율 × spinUpRates만큼 방출합니다.")]
    [SerializeField] private ParticleSystem[] spinUpFx = new ParticleSystem[0];
    [Tooltip("spinUpFx마다 회전이 가장 빠를 때의 방출량(개/초)입니다.")]
    [SerializeField] private float[] spinUpRates = new float[0];
    [Tooltip("날아가는 탄두 뒤 Trail(날아가는 창 아래)입니다.")]
    [SerializeField] private TrailRenderer warheadTrail;
    [Tooltip("날아가는 동안만 방출하는 탄두 효과(불꽃·끝 빛)입니다.")]
    [SerializeField] private ParticleSystem[] warheadFx = new ParticleSystem[0];

    private CrystalStalkerLanceDataSO settings;
    private readonly HashSet<HealthBase> struck = new();
    private readonly Collider2D[] hits = new Collider2D[8];
    private LayerMask playerLayer;
    private MaterialPropertyBlock block;
    private Vector2 launchBase, launchVelocity, shotBase, shotDirection, prevBase;
    private float aimAngle, flightTime, fadeStart, standFrom, spinAtFire;
    private bool flying, fading, tiltLanded, standStarted, regrowStarted, spinStarted;

    /// <summary>날아간 거리(칸, 포물선 길이)와 발사 속도·각.</summary>
    public float Travel { get; private set; }
    public float LaunchSpeed => launchVelocity.magnitude;
    public float LaunchAngle => aimAngle;
    public bool HitsWall { get; private set; }
    public Vector2 WallPoint { get; private set; }
    public bool Flying => flying;
    public bool ShotVisible => shot != null && shot.gameObject.activeSelf;
    public int StruckCount => struck.Count;
    public Vector2 ShotTipWorld => shotBase + shotDirection * (rig != null ? rig.LanceLength : 0f);
    /// <summary>탄두 폭발(지형·Player에 닿음) 횟수·자리, Player에 닿아 터졌는지.</summary>
    public int ExplosionCount { get; private set; }
    public Vector2 ExplosionPoint { get; private set; }
    public bool ExplodedOnTarget { get; private set; }
    public bool TrailEmitting => warheadTrail != null && warheadTrail.emitting;
    /// <summary>지금 발사 장치 회전 빠르기(0~1).</summary>
    public float SpinRate => rig != null ? rig.SpinRate : 0f;
    public override bool IsBodyAttackActive => false;

    private void Awake()
    {
        settings = (CrystalStalkerLanceDataSO)data;
        if (rig == null) rig = GetComponentInChildren<CrystalStalkerRig>(true);
        playerLayer = LayerMask.GetMask("Player");
        HideShot();
        SetSpinFx(0f);
    }

    private void OnDisable() => Cleanup();

    private float RaiseStart => settings.tiltTime + settings.tiltBounceTime;

    protected override void OnWindupStart()
    {
        if (rig == null)
        {
            StopAbility();
            return;
        }
        // 습격 적은 서버 코어 조준점을 향한다(재정의가 없으면 Player).
        var target = EnemyTargeting.TargetOf(controller);
        if (target != null)
            controller.FacingUpdate(target.position.x >= transform.position.x ? 1 : -1);
        controller.IgnoreExternalForces = true;
        rig.ResetPose();
        rig.MeasureSideRoom();
        HideShot();
        struck.Clear();
        Travel = flightTime = 0f;
        aimAngle = settings.launchAngle;
        HitsWall = false;
        ExplodedOnTarget = false;
        flying = fading = tiltLanded = standStarted = regrowStarted = spinStarted = false;
        SetSpinFx(0f);
    }

    protected override void OnWindup(float t)
    {
        controller.Velocity.x = Mathf.MoveTowards(controller.Velocity.x, 0f, 40f * Time.deltaTime);
        rig.TiltAngle = TiltAngle(t);
        rig.LieDrop = t < settings.tiltTime ? Square(t / settings.tiltTime) : 1f;
        if (!tiltLanded && t >= settings.tiltTime)
        {
            tiltLanded = true;
            rig.ApplyPose();
            Play(settings.tiltFeedback, rig.LanceBaseWorld);
        }
        if (t < RaiseStart)
        {
            rig.RaiseAngle = 0f;
            return;
        }
        if (!spinStarted)
        {
            spinStarted = true;
            Play(settings.spinUpFeedback, rig.LanceBaseWorld);
        }
        // 앞을 들기 시작하면서 발사 장치가 돌기 시작해 spinUpTime 뒤 가장 빨라진다. 떨림은 회전을 따라 커지고 발사 직전에 가장 세다.
        float spin = Smooth01((t - RaiseStart) / settings.spinUpTime);
        float charge = Mathf.Clamp01((t - RaiseStart) / Mathf.Max(.01f, data.windupTime - RaiseStart));
        rig.SpinRate = spin;
        rig.Vibration = spin * Mathf.Lerp(.55f, 1f, charge);
        SetSpinFx(spin);
        if (t < data.windupTime - settings.aimLockTime) aimAngle = ChooseAngle();
        float u = Mathf.Clamp01((t - RaiseStart) / settings.raiseTime);
        rig.RaiseAngle = aimAngle * u * u * (3f - 2f * u);
    }

    private static float Smooth01(float value)
    {
        value = Mathf.Clamp01(value);
        return value * value * (3f - 2f * value);
    }

    // 무게중심을 넘긴 뒤 빨라지며 눕고(가속), 다 누우면 살짝 튀었다 가라앉는다.
    private float TiltAngle(float t)
    {
        if (t < settings.tiltTime) return 90f * Square(t / settings.tiltTime);
        float b = (t - settings.tiltTime) / settings.tiltBounceTime;
        return b >= 1f ? 90f : 90f - settings.tiltBounceDegrees * Mathf.Sin(b * Mathf.PI);
    }

    private static float Square(float value) => value * value;

    // 기본 발사 각으로 Player(몸 가운데)에 떨어질 수 있으면 그 각, Player가 높으면 닿는 각까지 높인다.
    private float ChooseAngle()
    {
        var target = EnemyTargeting.TargetOf(controller);
        if (target == null) return aimAngle;
        rig.ApplyPose();
        Vector2 from = rig.LanceBaseWorld;
        float forward = Mathf.Max(.5f, (target.position.x - from.x) * Facing);
        float height = target.position.y - from.y;
        float needed = Mathf.Atan2(height + .4f, forward) * Mathf.Rad2Deg;
        return Mathf.Clamp(Mathf.Max(settings.launchAngle, needed), 5f, settings.maxLaunchAngle);
    }

    private int Facing => controller.Facing >= 0 ? 1 : -1;

    // 발사 각 angle(도)로 쏘아 Player 자리에 떨어지는 속도(칸/초). 닿을 수 없으면 최대 속도.
    private float SolveSpeed(Vector2 from, float angle)
    {
        var target = EnemyTargeting.TargetOf(controller);
        if (target == null) return settings.maxSpeed;
        float forward = Mathf.Max(.5f, (target.position.x - from.x) * Facing);
        float height = target.position.y - from.y;
        float radians = angle * Mathf.Deg2Rad;
        float cos = Mathf.Cos(radians);
        float denominator = 2f * cos * cos * (forward * Mathf.Tan(radians) - height);
        if (denominator <= .01f) return settings.maxSpeed;
        float speed = Mathf.Sqrt(settings.shotGravity * forward * forward / denominator);
        return Mathf.Clamp(speed, settings.minSpeed, settings.maxSpeed);
    }

    protected override void OnExecuteStart()
    {
        rig.TiltAngle = 90f;
        rig.LieDrop = 1f;
        rig.RaiseAngle = aimAngle;
        // 쏘는 순간 떨림을 멈춰 발사 자리·방향이 준비 자세와 같게 한다. 회전은 실행 동안 잦아든다.
        rig.Vibration = 0f;
        spinAtFire = rig.SpinRate;
        rig.ApplyPose();
        launchBase = rig.LanceBaseWorld;
        Vector2 direction = rig.LanceDirectionWorld;
        launchVelocity = direction * SolveSpeed(launchBase, aimAngle);
        shotBase = prevBase = launchBase;
        shotDirection = direction;
        flightTime = Travel = 0f;
        HitsWall = false;
        // 날아가는 창을 몸의 창 자리에 겹쳐 놓고, 몸의 창은 없앤다.
        rig.Regrow = 0f;
        flying = true;
        fading = false;
        fadeStart = 0f;
        ShowShot();
        PlaceShot();
        SetShotBrightness(1f, 0f);
        SetWarheadFx(true);
        Play(settings.fireFeedback, launchBase);
        // 창 끝이 이미 지형 안이면 그 자리에서 터진다.
        if (controller.Motor != null)
        {
            Vector2 center = transform.position;
            Vector2 toTip = ShotTipWorld - center;
            var blocked = toTip.sqrMagnitude > .0001f ? controller.Motor.RaycastEnvironment(center, toTip.normalized, toTip.magnitude) : default;
            if (blocked.collider != null)
            {
                Stick(blocked.point);
                Explode(WallPoint, false);
                fading = true;
            }
        }
    }

    protected override void OnExecute(float t)
    {
        controller.Velocity.x = 0f;
        // 쏜 뒤 발사 장치 회전이 잦아든다.
        float spin = spinAtFire * (1f - Smooth01(t / settings.spinDownTime));
        rig.SpinRate = spin;
        SetSpinFx(spin);
        if (flying)
        {
            Fly(Time.deltaTime);
            PlaceShot();
            if (flying)
                SetShotBrightness(1f, Mathf.Clamp01(Travel / trailFullDistance));
            else
            {
                fading = true;
                fadeStart = t;
            }
            return;
        }
        // 터진 뒤에는 탄두가 보이지 않고, Trail이 사라질 때까지(fadeTime) 기다렸다가 거둔다.
        if (fading && t - fadeStart >= settings.fadeTime)
        {
            fading = false;
            HideShot();
        }
    }

    // 포물선으로 한 프레임 날린다. 창 끝이 이번에 지나간 선이 지형에 닿으면 꽂는다.
    private void Fly(float dt)
    {
        Vector2 previousTip = ShotTipWorld;
        prevBase = shotBase;
        flightTime += dt;
        Vector2 velocity = launchVelocity + Vector2.down * (settings.shotGravity * flightTime);
        Vector2 nextBase = launchBase + launchVelocity * flightTime + Vector2.down * (.5f * settings.shotGravity * flightTime * flightTime);
        if (velocity.sqrMagnitude > .0001f) shotDirection = velocity.normalized;
        Travel += Vector2.Distance(shotBase, nextBase);
        shotBase = nextBase;
        Vector2 tip = ShotTipWorld;
        if (controller.Motor != null)
        {
            Vector2 step = tip - previousTip;
            float length = step.magnitude;
            var hit = length > .0001f ? controller.Motor.RaycastEnvironment(previousTip, step / length, length) : default;
            if (hit.collider != null)
            {
                Stick(hit.point);
                SweepLance();
                Explode(WallPoint, false);
                return;
            }
        }
        if (SweepLance() && settings.explodeOnTarget)
        {
            Explode(ShotTipWorld, true);
            return;
        }
        if (flightTime >= settings.maxFlightTime) Explode(ShotTipWorld, false);
    }

    // 탄두가 point에서 터진다: 폭발 효과(피해 없음)를 내고 창을 감추며 Trail 방출을 멈춘다(남은 Trail은 저절로 사라진다).
    private void Explode(Vector2 point, bool onTarget)
    {
        flying = false;
        ExplodedOnTarget = onTarget;
        ExplosionPoint = point;
        ExplosionCount++;
        SetShotPartsVisible(false);
        SetWarheadFx(false);
        Play(settings.impactFeedback, point);
    }

    // 창 끝이 point에 embedDepth만큼 꽂힌 자리로 창을 옮긴다.
    private void Stick(Vector2 point)
    {
        HitsWall = true;
        WallPoint = point;
        float length = rig != null ? rig.LanceLength : 0f;
        shotBase = point + shotDirection * settings.embedDepth - shotDirection * length;
    }

    protected override bool CanFinishExecute(float elapsed)
        => (!flying && !fading && elapsed > 0f) || elapsed >= settings.maxFlightTime + settings.fadeTime + .2f;

    // 지난 판정 이후 창이 지나간 구간(지난 밑동 ~ 지금 끝)을 한 상자로 덮어, 빠르게 날아도 사이를 건너뛰지 않는다.
    // 이번에 처음 맞힌 대상이 있으면 true(탄두가 그 자리에서 터진다).
    private bool SweepLance()
    {
        if (controller.Motor == null || !controller.CanDealContactDamage) return false;
        float damage = settings.lanceDamageInfo.damage;
        if (damage <= 0f) return false;
        bool any = false;
        Vector2 from = prevBase, to = ShotTipWorld;
        Vector2 span = to - from;
        float length = Mathf.Max(.05f, span.magnitude);
        float angle = Mathf.Atan2(span.y, span.x) * Mathf.Rad2Deg;
        RaycastMotor2D.InvalidateAttackQuerySync();
        int count = controller.Motor.OverlapAttackBox((from + to) * .5f, new Vector2(length, settings.lanceHitThickness), angle, hits, playerLayer);
        for (int i = 0; i < count; i++)
        {
            var health = hits[i] != null ? hits[i].GetComponentInParent<HealthBase>() : null;
            if (health == null || !EnemyAttackTargets.Accepts(health) || !struck.Add(health)) continue;
            // 서버 코어 돔(ServerHealth)도 같은 접촉 피해로 맞힌다(연구소 서버 방어).
            if (health is PlayerHealth playerHealth) { controller.RequestTouchDamage(playerHealth, damage, false); any = true; }
            else if (health is ServerHealth server) { controller.RequestTouchDamage(server, damage, false); any = true; }
        }
        return any;
    }

    protected override void OnRecoverStart()
    {
        // 창이 아직 사라지지 않았으면(시간 상한) 여기서 거둔다.
        flying = fading = false;
        HideShot();
        rig.SpinRate = 0f;
        SetSpinFx(0f);
        standFrom = rig.RaiseAngle;
    }

    protected override void OnRecover(float t)
    {
        controller.Velocity.x = 0f;
        if (t < settings.standUpTime)
        {
            if (!standStarted)
            {
                standStarted = true;
                Play(settings.standFeedback, rig.LanceBaseWorld);
            }
            float s = t / settings.standUpTime;
            s = s * s * (3f - 2f * s);
            rig.TiltAngle = 90f * (1f - s);
            rig.LieDrop = 1f - s;
            rig.RaiseAngle = standFrom * (1f - s);
            rig.Regrow = 0f;
            return;
        }
        rig.TiltAngle = 0f;
        rig.LieDrop = 0f;
        rig.RaiseAngle = 0f;
        rig.SideShift = Mathf.MoveTowards(rig.SideShift, 0f, 4f * Time.deltaTime);
        if (!regrowStarted)
        {
            regrowStarted = true;
            Play(settings.regrowFeedback, rig.LanceBaseWorld);
        }
        float g = Mathf.Clamp01((t - settings.standUpTime) / settings.regrowTime);
        rig.Regrow = g * g * (3f - 2f * g);
    }

    protected override bool CanFinishRecover(float elapsed)
        => elapsed >= Mathf.Max(data.recoverTime, settings.standUpTime + settings.regrowTime);

    protected override void OnStop()
    {
        bool paused = brain != null && brain.IsPaused;
        Cleanup();
        if (paused) controller.Velocity = Vector2.zero;
    }

    private void Cleanup()
    {
        flying = fading = false;
        HideShot();
        SetSpinFx(0f);
        if (rig != null) rig.ResetPose();
        if (controller != null) controller.IgnoreExternalForces = false;
    }

    // 날아가는 창을 지금 밑동·방향에 놓는다(FacingObject 기준 — 창 그림은 Model 기준 아래(-y)를 향함).
    private void PlaceShot()
    {
        if (shot == null || shot.parent == null) return;
        Transform parent = shot.parent;
        Vector2 localBase = parent.InverseTransformPoint(shotBase);
        Vector2 localDirection = parent.InverseTransformVector(shotDirection);
        float angle = Mathf.Atan2(localDirection.y, localDirection.x) * Mathf.Rad2Deg + 90f;
        var rotation = Quaternion.Euler(0f, 0f, angle);
        shot.localRotation = rotation;
        shot.localPosition = (Vector3)localBase - rotation * (Vector3)rig.LanceBaseLocal;
    }

    private void ShowShot()
    {
        SetShotPartsVisible(true);
        if (shot != null && !shot.gameObject.activeSelf) shot.gameObject.SetActive(true);
    }

    // 터진 탄두는 그림만 끄고(Trail이 남도록 창 Transform은 켜 둔다), 다시 쏠 때 켠다.
    private void SetShotPartsVisible(bool visible)
    {
        foreach (var r in shotParts)
            if (r != null && r.enabled != visible) r.enabled = visible;
        if (shotTrail != null && shotTrail.enabled != visible) shotTrail.enabled = visible;
    }

    public bool ShotPartsVisible => shotParts.Length > 0 && shotParts[0] != null && shotParts[0].enabled;

    private void HideShot()
    {
        SetWarheadFx(false);
        if (warheadTrail != null) warheadTrail.Clear();
        if (shot != null && shot.gameObject.activeSelf) shot.gameObject.SetActive(false);
    }

    // 탄두 Trail·효과를 켜고 끈다. 켤 때는 지난 발사의 흔적을 지우고, 끌 때는 남은 것이 저절로 사라지게 둔다.
    private void SetWarheadFx(bool on)
    {
        if (warheadTrail != null)
        {
            if (on) warheadTrail.Clear();
            warheadTrail.emitting = on;
        }
        foreach (var ps in warheadFx)
        {
            if (ps == null) continue;
            if (on)
            {
                ps.Clear(true);
                ps.Play(true);
            }
            else if (ps.isEmitting) ps.Stop(true, ParticleSystemStopBehavior.StopEmitting);
        }
    }

    // 발사 장치 회전 효과 방출량 = 회전 빠르기 비율 × 가장 빠를 때 방출량.
    private void SetSpinFx(float ratio)
    {
        for (int i = 0; i < spinUpFx.Length; i++)
        {
            var ps = spinUpFx[i];
            if (ps == null) continue;
            var emission = ps.emission;
            emission.rateOverTimeMultiplier = i < spinUpRates.Length ? spinUpRates[i] * ratio : 0f;
            if (ratio > 0f && !ps.isPlaying) ps.Play(false);
        }
    }

    // 날아가는 창은 Animator가 없어 밝기를 직접 넣는다(재질 기본 세기 × 비율).
    private void SetShotBrightness(float parts, float trail)
    {
        block ??= new MaterialPropertyBlock();
        foreach (var r in shotParts) SetIntensity(r, parts);
        SetIntensity(shotTrail, trail);
    }

    private void SetIntensity(SpriteRenderer r, float ratio)
    {
        if (r == null || r.sharedMaterial == null || !r.sharedMaterial.HasProperty(IntensityId)) return;
        r.GetPropertyBlock(block);
        block.SetFloat(IntensityId, r.sharedMaterial.GetFloat(IntensityId) * ratio);
        r.SetPropertyBlock(block);
    }

    private void Play(FeedbackDataSO feedback, Vector2 position)
    {
        if (feedback == null || feedbackPlayer == null) return;
        // 방향이 있는 효과는 오른쪽 기준으로 만들고, 왼쪽을 볼 때 뒤집어 재생한다.
        var rotation = controller.Facing >= 0 ? Quaternion.identity : Quaternion.Euler(0f, 180f, 0f);
        feedbackPlayer.PlayExact(feedback, position, rotation, controller);
    }
}
