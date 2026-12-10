using UnityEngine;

// 추적자(Pursuer) 덮치기(순수 C#): 조준·예고선·몸 통과 길이·직선 돌진. 잡기 돌진(PursuerLungeAbility)과 광폭 재덮치기(PursuerRepounceAbility)가 함께 쓴다.
// - 생성: 패턴의 첫 OnWindupStart에서 만든다(AiAbility.controller는 AiBrain.Start → Initialize에서야 들어온다).
// - 준비 시계는 패턴이 갖는다. AdvanceWindup이 돌아서는 동안 시계를 0으로 되돌리고, 돌아서기가 끝난 프레임에 예고선 수명을 다시 지정한다(RefreshPreview).
// - 돌진: 고정한 방향으로 Velocity → RaycastMotor2D. 몸(이동 상자)이 지형 앞 bodyMargin에서 멈추도록 거리를 미리 줄이고(모터 CastBody),
//   벽 알림·전진 정체로도 멈춘다. 판정은 몸 앞뒤 띠 + 이번 프레임 전진분을 한 상자로 덮어 PursuerCatch.Sweep(모터 OverlapAttackBox)으로 한다.
// - ForcedUp을 쓰지 않는다. 몸은 리그의 머리 우선 규칙으로 돌진 방향을 본다(머리·톱날부터).
// - 방향 전환 보조(FaceToward·FaceTo·FacingToward)는 추적자 패턴 전부가 쓴다: 리그가 있으면 리그(돌아서기)를 거치고, 없을 때만 즉시 반전한다.
public sealed class PursuerPounce
{
    /// <summary>덮치기 준비의 함정 펼침(배 가시 반쯤).</summary>
    public const float WindupTrapExtend = .45f;
    /// <summary>준비 마지막 이 시간(초) 동안 코어가 깜빡인다(Fencer·Driller 공통 신호).</summary>
    public const float CoreBlinkLead = .15f;
    /// <summary>예고선 수명 여유(초): 남은 준비 + 이 값.</summary>
    public const float PreviewLifeMargin = .25f;

    private readonly EnemyController controller;
    private readonly PursuerCatch catcher;
    private readonly Transform owner;
    private readonly LayerMask playerLayer;

    private PursuerLungeDataSO settings;
    private Transform target;
    private bool berserk;
    private float windupSeconds;
    private LaserPreviewLine preview;
    private bool wallSubscribed;
    private bool wallHit;
    private bool wallFeedbackPlayed;
    private bool dashing;
    private bool reachBlocked;
    private Vector2 direction = Vector2.right;
    private Vector2 startPosition;
    private Vector2 lastPosition;
    private float plannedDistance;
    private float reach;
    private float stall;
    private float dashTime;

    public PursuerPounce(EnemyController controller, PursuerCatch catcher, Transform owner)
    {
        this.controller = controller;
        this.catcher = catcher;
        this.owner = owner != null ? owner : controller != null ? controller.transform : null;
        playerLayer = LayerMask.GetMask("Player");
    }

    public Vector2 Direction => direction;
    public float Reach => reach;
    public float Traveled => owner != null ? Vector2.Dot((Vector2)owner.position - startPosition, direction) : 0f;
    public bool Locked { get; private set; }
    public bool Stopped { get; private set; }
    public bool PreviewVisible => preview != null && preview.isActiveAndEnabled;
    /// <summary>돌진 중(BeginDash ~ Cleanup).</summary>
    public bool Dashing => dashing;
    public bool Berserk => berserk;
    public PursuerCatch Catcher => catcher;

    /// <summary>s의 겨눔점(대상 위치 + aimHeight).</summary>
    public static Vector2 AimPoint(PursuerLungeDataSO s, Transform target)
        => (Vector2)target.position + Vector2.up * (s != null ? s.aimHeight : 0f);

    /// <summary>
    /// from(몸 중심)에서 target으로 지금 덮칠 수 있는가: minRange < 겨눔점 거리 < range이고, 몸(이동 상자)이 겨눔점 근처(1칸 앞)까지
    /// 지형에 막히지 않는다(벽 너머의 플레이어에게는 덮치지 않는다). 좁은 통로라는 이유로는 막지 않는다(사용자 결정).
    /// 인스턴스가 아직 없을 때(첫 준비 전) 패턴이 쓰는 정적판이다.
    /// </summary>
    public static bool Evaluate(EnemyController controller, PursuerLungeDataSO s, Vector2 from, Transform target, out float distance)
    {
        distance = 0f;
        if (s == null || controller == null || controller.Motor == null) return false;
        if (target == null || !target.gameObject.activeInHierarchy) return false;
        Vector2 offset = AimPoint(s, target) - from;
        distance = offset.magnitude;
        if (distance >= s.range || distance <= Mathf.Max(.05f, s.minRange)) return false;
        var hit = controller.Motor.CastBody(from, offset / distance, distance);
        return hit.collider == null || hit.distance >= distance - 1f;
    }

    public bool CanBeginFrom(PursuerLungeDataSO s, Vector2 from, Transform target, out float distance)
        => Evaluate(controller, s, from, target, out distance);

    /// <summary>광폭 여부에 따른 Lunge SO의 준비 시간으로 조준을 시작한다.</summary>
    public void BeginAim(PursuerLungeDataSO s, Transform target, bool berserk)
        => BeginAim(s, target, berserk, s == null ? 0f : berserk ? s.berserkWindupTime : s.windupTime);

    /// <summary>
    /// 조준 시작: 잡기 시도(PursuerCatch.Begin)·외력 무시·벽 알림 구독을 켜고, 겨눈 방향으로 예고선(수명 = 준비 + .25초)을 띄운다.
    /// windupSeconds는 예고선 진행 표시의 전체 시간이다(재덮치기는 자기 준비 시간을 넘긴다).
    /// </summary>
    public void BeginAim(PursuerLungeDataSO s, Transform target, bool berserk, float windupSeconds)
    {
        settings = s;
        this.target = target;
        this.berserk = berserk;
        this.windupSeconds = Mathf.Max(0f, windupSeconds);
        Stopped = wallHit = wallFeedbackPlayed = Locked = dashing = reachBlocked = false;
        stall = dashTime = 0f;
        catcher?.Begin(berserk);
        if (controller != null) controller.IgnoreExternalForces = true;
        if (settings == null) return;
        Aim();
        ShowPreview(this.windupSeconds + PreviewLifeMargin);
        SetWallSubscription(true);
    }

    /// <summary>준비 진행(0~1): aimLockRatio 전까지는 대상을 따라 겨누고, 그 뒤에는 방향·거리를 고정한다. 예고선을 몸·방향에 맞춘다.</summary>
    public void UpdateAim(float windup01)
    {
        if (settings == null) return;
        windup01 = Mathf.Clamp01(float.IsNaN(windup01) ? 1f : windup01);
        Locked = windup01 >= settings.aimLockRatio;
        if (!Locked) Aim();
        UpdatePreview(windup01);
    }

    /// <summary>
    /// 패턴의 준비 시계를 진행한다: 리그가 돌아서는 중이면 0으로 되돌리고(돌아선 뒤 예고 전체를 다시 보여 준다),
    /// 돌아서기가 끝난 프레임에 예고선 수명을 남은 준비 + .25초로 다시 지정한다(꺼졌으면 다시 띄운다).
    /// </summary>
    public void AdvanceWindup(SpiderRig rig, ref float clock, ref bool turned, float duration, float dt)
    {
        if (rig != null && rig.IsTurning)
        {
            clock = 0f;
            turned = true;
            return;
        }
        if (turned)
        {
            turned = false;
            RefreshPreview(duration - clock);
        }
        clock += Mathf.Max(0f, dt);
    }

    /// <summary>예고선 수명 = 남은 준비 + .25초로 다시 지정한다. 이미 꺼졌으면 다시 띄운다(준비 시계를 되돌렸을 때).</summary>
    public void RefreshPreview(float remainingWindup)
    {
        if (settings == null) return;
        if (preview != null && !preview.isActiveAndEnabled) preview = null;
        float life = Mathf.Max(0f, remainingWindup) + PreviewLifeMargin;
        if (preview == null)
        {
            ShowPreview(life);
            return;
        }
        preview.Show(Origin, direction, PreviewLength, settings.previewWidth, settings.previewBlockMask, settings.previewColor, life);
    }

    // ===== 돌진 =====
    public void BeginDash()
    {
        ReturnPreview();
        if (settings == null || controller == null || owner == null) return;
        startPosition = lastPosition = owner.position;
        reach = SkyFencerFlight.ClearBody(controller, startPosition, direction, plannedDistance, settings.bodyMargin, out reachBlocked);
        stall = 0f;
        dashTime = 0f;
        dashing = true;
        if (reach <= .05f)
        {
            Stop(startPosition, true);
            return;
        }
        float initial = settings.accelTime > 0f ? settings.lungeSpeed * .5f : settings.lungeSpeed;
        controller.Velocity = direction * Mathf.Min(initial, reach / Mathf.Max(Time.deltaTime, Time.fixedDeltaTime));
    }

    public void UpdateDash(float dt)
    {
        if (!dashing || settings == null || controller == null) return;
        if (Stopped || (catcher != null && catcher.Caught))
        {
            controller.Velocity = Vector2.zero;
            return;
        }
        dashTime += Mathf.Max(0f, dt);
        Vector2 position = owner.position;
        float advanced = Mathf.Max(0f, Vector2.Dot(position - lastPosition, direction));
        float remaining = reach - Vector2.Dot(position - startPosition, direction);
        // 몸 중심의 앞뒤 catchLength 띠에 이번 프레임 전진분을 뒤로 더해 한 상자로 덮는다(빠르게 지나쳐도 빠뜨리지 않는다).
        if (catcher != null)
        {
            float length = settings.catchLength + advanced;
            Vector2 center = position - direction * (advanced * .5f);
            float angle = Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg;
            if (catcher.Sweep(settings, center, new Vector2(length, settings.catchThickness), angle, playerLayer))
            {
                controller.Velocity = Vector2.zero;
                return;
            }
        }
        // 가로로 달리다 모터 벽 알림을 받았거나, 바닥·천장에 막혀 거의 나아가지 못하면 그 자리에서 멈춘다.
        bool blocked = wallHit && Mathf.Abs(direction.x) > .3f;
        if (remaining <= .02f || blocked || SkyFencerFlight.IsStalled(ref stall, advanced, controller.Velocity.magnitude))
        {
            Stop(position, reachBlocked || blocked || remaining > .3f);
            return;
        }
        float speed = settings.accelTime > 0f
            ? Mathf.Lerp(settings.lungeSpeed * .5f, settings.lungeSpeed, Mathf.Clamp01(dashTime / settings.accelTime))
            : settings.lungeSpeed;
        float frame = Mathf.Max(Time.deltaTime, Time.fixedDeltaTime);
        controller.Velocity = direction * Mathf.Min(speed, remaining / frame);
        lastPosition = position;
    }

    /// <summary>예고선 반환·벽 알림 해제·외력 무시 해제(패턴 OnStop·OnDisable).</summary>
    public void Cleanup()
    {
        ReturnPreview();
        SetWallSubscription(false);
        dashing = false;
        if (controller != null) controller.IgnoreExternalForces = false;
    }

    private void Stop(Vector2 position, bool hitTerrain)
    {
        Stopped = true;
        controller.Velocity = Vector2.zero;
        if (!hitTerrain || wallFeedbackPlayed || settings == null) return;
        wallFeedbackPlayed = true;
        var feedback = FeedbackPlayer.Instance;
        if (feedback != null) feedback.Play(settings.wallHitFeedback, (Vector3)(position + direction), controller);
    }

    private void Aim()
    {
        if (owner == null) return;
        Vector2 self = owner.position;
        Vector2 aim = target != null && target.gameObject.activeInHierarchy ? AimPoint(settings, target) : self + direction * settings.range;
        Vector2 offset = aim - self;
        float distance = offset.magnitude;
        if (distance > .05f) direction = offset / distance;
        plannedDistance = Mathf.Min(distance + settings.overshoot, settings.maxDistance);
        reach = SkyFencerFlight.ClearBody(controller, self, direction, plannedDistance, settings.bodyMargin, out reachBlocked);
    }

    // ===== 예고선(기존 LaserPreviewLine, WorldEntityPool) =====
    private Vector2 Origin => owner != null ? (Vector2)owner.position : Vector2.zero;
    // 몸 중심에서 돌진 뒤 잡기 판정 앞 끝이 닿는 자리까지 그린다.
    private float PreviewLength => reach + (settings != null ? settings.catchLength * .5f : 0f);

    private void ShowPreview(float duration)
    {
        if (settings == null || settings.previewLinePrefab == null || WorldEntityPool.Instance == null || preview != null) return;
        Vector2 origin = Origin;
        preview = WorldEntityPool.Instance.Spawn(settings.previewLinePrefab, origin, Quaternion.identity);
        if (preview == null) return;
        preview.Show(origin, direction, PreviewLength, settings.previewWidth, settings.previewBlockMask, settings.previewColor, duration);
    }

    private void UpdatePreview(float windup01)
    {
        if (preview == null) return;
        if (!preview.isActiveAndEnabled)
        {
            preview = null;
            return;
        }
        preview.SetOrigin(Origin);
        preview.SetDirection(direction);
        preview.SetLength(PreviewLength);
        preview.UpdatePreviewVisual(Mathf.Max(0f, windupSeconds * (1f - windup01)), windupSeconds);
    }

    private void ReturnPreview()
    {
        if (preview == null) return;
        // 수명이 끝나 이미 풀로 돌아간 예고선은 다시 반환하지 않는다.
        if (preview.isActiveAndEnabled) preview.ForceReturnToPool();
        preview = null;
    }

    private void SetWallSubscription(bool subscribe)
    {
        if (controller == null || wallSubscribed == subscribe) return;
        if (subscribe) controller.OnWallHit += HandleWallHit;
        else controller.OnWallHit -= HandleWallHit;
        wallSubscribed = subscribe;
    }

    private void HandleWallHit()
    {
        if (dashing) wallHit = true;
    }

    // ===== 리그 요청 묶음(덮치기·재덮치기 공용) =====
    /// <summary>준비 요청: Stance Prep, 톱날 Attack, 불꽃, 함정 .45, 몸 위험 발광, Heat 0→1, 마지막 .15초 코어 깜빡임.</summary>
    public static void ApplyWindupRig(SpiderRig rig, float clock, float duration)
    {
        if (rig == null) return;
        rig.RequestedStance = SpiderRig.Stance.Prep;
        rig.Saw = SpiderRig.SawMode.Attack;
        rig.Sparks = true;
        rig.TrapExtend = WindupTrapExtend;
        rig.Danger = true;
        rig.Heat = duration > 0f ? clock / duration : 1f;
        rig.CoreBlink = duration - clock <= CoreBlinkLead;
        rig.WantDir = Vector2.zero;
    }

    /// <summary>돌진 요청: 방향 잠금, Stance Tuck, 함정 1, Heat 1, 몸 위험 발광, 톱날 Attack(코어 깜빡임 끔).</summary>
    public static void ApplyDashRig(SpiderRig rig, Vector2 direction)
    {
        if (rig == null) return;
        rig.LockFacing = true;
        rig.RequestedStance = SpiderRig.Stance.Tuck;
        rig.TrapExtend = 1f;
        rig.Heat = 1f;
        rig.Danger = true;
        rig.CoreBlink = false;
        rig.Saw = SpiderRig.SawMode.Attack;
        rig.Sparks = true;
        rig.WantDir = direction;
    }

    // ===== 방향 전환 보조(추적자 패턴 공용) =====
    /// <summary>
    /// world 쪽을 보게 한다. 리그가 있으면 rig.TurnToward(문턱 threshold — 정면 쪽이면 true, 반대쪽이면 돌아서기 시작 후 false),
    /// 없으면 1차 동작(가로 방향으로 즉시 반전)이다.
    /// </summary>
    public static bool FaceToward(EnemyController controller, SpiderRig rig, Vector2 world, float threshold)
    {
        if (rig != null) return rig.TurnToward(world, threshold);
        if (controller == null) return true;
        float dx = world.x - controller.transform.position.x;
        if (Mathf.Abs(dx) <= .05f) return true;
        int face = dx > 0f ? 1 : -1;
        if (face != controller.Facing) controller.FacingUpdate(face);
        return true;
    }

    /// <summary>facing 쪽으로 돌아선다(문턱·쿨다운·LockFacing 무시). 리그가 없으면 즉시 반전한다.</summary>
    public static void FaceTo(EnemyController controller, SpiderRig rig, int facing)
    {
        facing = facing >= 0 ? 1 : -1;
        if (rig != null)
        {
            rig.TurnTo(facing);
            return;
        }
        if (controller != null && controller.Facing != facing) controller.FacingUpdate(facing);
    }

    /// <summary>머리(Forward)가 world 쪽을 보게 하는 facing 값. 표면 Up을 따른다(천장에서는 가로 방향이 거울로 뒤집힌다).</summary>
    public static int FacingToward(EnemyController controller, SpiderRig rig, Vector2 world)
    {
        Vector2 self = controller != null ? (Vector2)controller.transform.position : world;
        Vector2 up = rig != null ? rig.Up : Vector2.up;
        Vector2 forwardRight = new(up.y, -up.x);   // facing = +1일 때의 Forward
        Vector2 delta = world - self;
        if (delta.sqrMagnitude < 1e-6f) return controller != null && controller.Facing < 0 ? -1 : 1;
        float dot = Vector2.Dot(forwardRight, delta);
        if (Mathf.Abs(dot) < 1e-4f) return controller != null && controller.Facing < 0 ? -1 : 1;
        return dot > 0f ? 1 : -1;
    }
}
