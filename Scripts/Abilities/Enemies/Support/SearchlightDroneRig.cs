using UnityEngine;

// 탐조 드론(SearchlightDrone) 탐조등과 표시 자세(2026-12-19 광산 새 적 — Drone 자리).
// - 탐조등(Head = 탐조등 + 리벳총)은 몸통 아래 짐벌 축 둘레로 돈다. Player가 찾는 거리 안이면 Player 쪽을 가운데로,
//   밖이면 쉬는 각도 둘레를 좌우로 훑는다. 빛(렌즈 정면 beamHalfAngle 안, beamRange 안, 지형에 가리지 않음)에
//   lockTime 동안 이어서 들어오면 포착하고, 포착한 동안 trackSpeed로 Player를 따라간다. loseTime 동안 벗어나면 놓친다.
//   포착한 동안에만 연사(SearchlightBurstAbility)가 시작할 수 있다. 값은 연사 데이터(SearchlightBurstDataSO)의 탐조등 칸이다.
// - 탐조등 각은 몸 방향과 떼어 '위를 넘지 않는 이어진 월드 각'(오른쪽 0·아래 -90·왼쪽 -180)으로 둔다(검수 3차 SD-patrol).
//   몸이 좌우로 뒤집혀도 빛은 화면에서 그 자리에 있다가 아래를 지나 새 앞쪽으로 넘어간다(오른쪽 → 아래 → 왼쪽, turnSpeed).
//   목표 각(쉬는 각·훑기·Player 추적)만 몸 앞 기준으로 정한다. 포착·놓침 판정과 탄 방향도 같은 월드 각을 쓴다.
// - 빛 가림은 이 적의 모터(RaycastMotor2D.RaycastEnvironment) 광선으로 확인하고, 빛 그림은 가린 지형 앞에서 끊는다(빛 효과만 크기를 바꾼다).
// - 로터는 옆에서 본 원판처럼 세로축(Y)으로 돌고, 몸통은 위아래로만 천천히 흔들린다. 쏠 때 Head가 뒤로 밀리고 총구가 번쩍인다.
// - 등장·브레이크·정지(AiBrain.IsPaused)와 쓰러진 뒤에는 빛을 끄고 포착을 푼다.
// Animator(재질 밝기·경직)보다 뒤에 쓴다. 기계 몸체는 Scale을 바꾸지 않는다(빛·포착 표시 같은 효과만 바꾼다).
[DefaultExecutionOrder(250)]
public class SearchlightDroneRig : MonoBehaviour
{
    public enum LampState { Off, Search, Locking, Locked }

    [SerializeField] private EnemyController controller;
    [SerializeField] private AiBrain brain;
    [Tooltip("탐조등 값을 읽는 연사 데이터입니다.")]
    [SerializeField] private SearchlightBurstDataSO settings;
    [SerializeField] private Transform body;
    [SerializeField] private Transform[] rotors;
    [Tooltip("탐조등 + 리벳총 회전 덩어리(짐벌 축이 원점)입니다.")]
    [SerializeField] private Transform head;
    [SerializeField] private Transform gear;
    [Tooltip("렌즈 가운데(빛이 시작하는 자리)입니다. Head 아래에 둡니다.")]
    [SerializeField] private Transform lens;
    [Tooltip("총구(탄이 나가는 자리)입니다. Head 아래에 둡니다.")]
    [SerializeField] private Transform muzzle;
    [SerializeField] private SpriteRenderer beam;
    [SerializeField] private SpriteRenderer beamLock;
    [SerializeField] private SpriteRenderer lensGlow;
    [SerializeField] private SpriteRenderer chamber;
    [SerializeField] private SpriteRenderer muzzleFlash;
    [Tooltip("총구 불꽃 입자(총구 아래, 앞 = +x). 쏠 때마다 재생합니다.")]
    [SerializeField] private ParticleSystem muzzleSparks;
    [Tooltip("포착 중 Player 위에 뜨는 조준 고리(루트 아래, 월드 자리를 직접 정한다)입니다.")]
    [SerializeField] private SpriteRenderer lockMark;
    [Tooltip("포착을 시작할 때·포착했을 때 재생합니다.")]
    [SerializeField] private FeedbackDataSO lockFeedback;

    [Header("Pose")]
    [SerializeField, Min(0f)] private float rotorSpeed = 1380f;
    [SerializeField] private float rotorPhaseStep = 63f;
    [SerializeField, Min(0f)] private float bobAmplitude = .04f;
    [SerializeField, Min(0f)] private float bobFrequency = 1.1f;
    [Tooltip("탐조등이 1도 돌 때 짐벌 톱니가 도는 비율입니다.")]
    [SerializeField] private float gearRatio = -2.6f;
    [Tooltip("빛 그림의 길이(칸)입니다(Sprite 그대로일 때).")]
    [SerializeField, Min(.1f)] private float beamSpriteLength = 7.02f;

    // 방향 전환 중 새 앞쪽 목표까지 이 각도(도) 안에 들면 훑는 속도로 줄인다(끝에서 부드럽게 멈춤).
    private const float TurnEaseAngle = 30f;

    private Transform target;
    private float aim;            // 이어진 월드 각(도): 오른쪽 0·아래 -90·왼쪽 -180, 위를 넘지 않는다(-180-aimLimits.y ~ aimLimits.y).
    private float appliedFacing = 1f;   // Head 자세에 마지막으로 반영한 몸 방향(1 = 오른쪽)
    private bool turning;               // 몸이 뒤집힌 뒤 빛이 아래를 지나 새 앞쪽으로 넘어가는 중
    private float gearSpin;             // 짐벌 톱니 누적 각(월드 각 변화로 돌아 몸이 뒤집혀도 이어진다)
    private float lastAim;
    private float sweepPhase;
    private float inBeamTime;
    private float outBeamTime;
    private float nextCheck;
    private bool lit;
    private float beamLength = 1f;
    private float kick;
    private float flash;
    private float charge;
    private float lockPulse;
    private float spin;
    private float bob;
    private Vector3 headRest;

    public LampState State { get; private set; } = LampState.Off;
    public bool IsLocked => State == LampState.Locked;
    /// <summary>패턴이 쏘기 전에 켠다(렌즈·총구가 달아오름).</summary>
    public bool Charging { get; set; }
    /// <summary>탐조등 각(도, 몸 앞 = 0, 아래가 -). 방향 전환 중에는 잠시 몸 뒤쪽 아래(-90 밖)까지 간다.</summary>
    public float AimAngle => Mirror(aim, CurrentFacing);
    /// <summary>검증용: 이어진 월드 각(도, 오른쪽 0·아래 -90·왼쪽 -180).</summary>
    public float WorldAimAngle => aim;
    /// <summary>검증용: 몸이 뒤집힌 뒤 빛이 아래를 지나 새 앞쪽으로 넘어가는 중이면 참.</summary>
    public bool Turning => turning;
    public float BeamLength => beamLength;
    public float LockProgress => settings != null && settings.lockTime > 0f ? Mathf.Clamp01(inBeamTime / settings.lockTime) : (lit ? 1f : 0f);
    public bool Lit => lit;
    public Vector2 LensPosition
    {
        get { EnsureFacing(); return lens != null ? (Vector2)lens.position : (Vector2)transform.position; }
    }
    public Vector2 MuzzlePosition
    {
        get { EnsureFacing(); return muzzle != null ? (Vector2)muzzle.position : LensPosition; }
    }
    public SearchlightBurstDataSO Settings => settings;

    private float CurrentFacing => controller != null && controller.Facing < 0 ? -1f : 1f;

    // 빛이 향하는 월드 방향(좌우 반전을 반영한 Head의 앞).
    // 같은 프레임에 몸이 뒤집힌 직후(FaceTarget 뒤 바로 쏠 때)도 새 자세로 계산한다.
    public Vector2 AimDirection
    {
        get
        {
            EnsureFacing();
            if (head != null)
            {
                Vector2 right = head.right;
                if (head.lossyScale.x < 0f) right = -right;
                if (right.sqrMagnitude > 1e-6f) return right.normalized;
            }
            float a = aim * Mathf.Deg2Rad;
            return new Vector2(Mathf.Cos(a), Mathf.Sin(a));
        }
    }

    // 몸 앞 기준 각 ↔ 월드 각. 왼쪽을 보면 -180 - 각이다(자기 자신이 역함수라 양쪽 변환에 같이 쓴다).
    private static float Mirror(float angle, float facing) => facing >= 0f ? angle : -180f - angle;

    // 몸이 좌우로 뒤집힌 것을 Head 자세에 바로 반영한다. 월드 각(aim)은 그대로라 빛은 화면에서 그 자리에 있고,
    // 이후 UpdateLamp가 아래를 지나 새 앞쪽으로 옮긴다. 렌즈·총구 자리도 같은 프레임에 새 자세를 쓴다.
    private void EnsureFacing()
    {
        float facing = CurrentFacing;
        if (facing == appliedFacing) return;
        appliedFacing = facing;
        turning = true;
        ApplyHead();
    }

    private void Awake()
    {
        if (controller == null) controller = GetComponent<EnemyController>();
        if (brain == null) brain = GetComponent<AiBrain>();
        if (head != null) headRest = head.localPosition;
    }

    private void OnEnable() => ResetPose();
    private void OnDisable() => ResetPose();

    public void ResetPose()
    {
        State = LampState.Off;
        Charging = false;
        appliedFacing = CurrentFacing;
        aim = Mirror(settings != null ? settings.restAngle : -30f, appliedFacing);
        turning = false;
        gearSpin = 0f;
        lastAim = aim;
        sweepPhase = 0f;
        inBeamTime = outBeamTime = 0f;
        nextCheck = 0f;
        lit = false;
        kick = flash = charge = lockPulse = 0f;
        spin = 0f;
        bob = 0f;
        beamLength = beamSpriteLength;
        Apply(0f);
    }

    /// <summary>한 발 쏠 때 부른다: Head가 뒤로 밀리고 총구가 번쩍인다.</summary>
    public void Fire()
    {
        kick = settings != null ? settings.headKick : .05f;
        flash = 1f;
        if (muzzleFlash != null) muzzleFlash.transform.localRotation = Quaternion.Euler(0f, 0f, Random.Range(-7f, 7f));
        if (muzzleSparks != null) muzzleSparks.Play(true);
    }

    private bool Active
    {
        get
        {
            if (settings == null || controller == null) return false;
            if (brain != null && brain.IsPaused) return false;
            if (controller.Health != null && controller.Health.currentHP <= 0f) return false;
            return true;
        }
    }

    private void LateUpdate()
    {
        float dt = Time.deltaTime;
        EnsureFacing();
        if (!Active)
        {
            if (State != LampState.Off)
            {
                State = LampState.Off;
                inBeamTime = outBeamTime = 0f;
                lit = false;
            }
            // 꺼진 동안에도 쉬는 각으로 돌아간다(이어진 월드 각을 직선으로 움직여 방향이 바뀌었으면 아래를 지난다).
            float rest = Mirror(settings != null ? settings.restAngle : -30f, appliedFacing);
            aim = Mathf.MoveTowards(aim, rest, 60f * dt);
            if (Mathf.Abs(rest - aim) < 2f) turning = false;
            Apply(dt);
            return;
        }

        if (target == null || !target.gameObject.activeInHierarchy) target = EnemyTargeting.TargetOf(controller);
        UpdateLamp(dt);
        Apply(dt);
    }

    private void UpdateLamp(float dt)
    {
        var s = settings;
        Vector2 origin = LensPosition;
        float facing = appliedFacing;
        bool hasTarget = target != null;
        Vector2 toTarget = hasTarget ? (Vector2)target.position - origin : Vector2.zero;
        float distance = toTarget.magnitude;
        bool near = hasTarget && distance <= s.searchRange;
        float targetAngle = near ? LocalAngle(toTarget, facing) : s.restAngle;

        // 빛 안에 있는지(거리·월드 각도) + 지형 가림(간격마다 모터 광선). 방향 전환 중에도 실제로 비추는 쪽으로 판정한다.
        bool inCone = false;
        if (near && distance <= s.beamRange && distance > .01f)
        {
            float targetWorld = Mathf.Atan2(toTarget.y, toTarget.x) * Mathf.Rad2Deg;
            inCone = Mathf.Abs(Mathf.DeltaAngle(aim, targetWorld)) <= s.beamHalfAngle;
        }
        if (Time.time >= nextCheck)
        {
            nextCheck = Time.time + s.beamCheckInterval;
            lit = inCone && !Blocked(origin, toTarget, distance);
            beamLength = BeamReach(origin);
        }
        else if (!inCone) lit = false;

        if (lit) { inBeamTime += dt; outBeamTime = 0f; }
        else { outBeamTime += dt; if (State != LampState.Locked) inBeamTime = 0f; }

        LampState before = State;
        switch (State)
        {
            case LampState.Off:
            case LampState.Search:
                State = lit ? LampState.Locking : LampState.Search;
                break;
            case LampState.Locking:
                if (!lit) State = LampState.Search;
                else if (inBeamTime >= s.lockTime) State = LampState.Locked;
                break;
            case LampState.Locked:
                if (outBeamTime >= s.loseTime) { State = LampState.Search; inBeamTime = 0f; }
                break;
        }
        if (State == LampState.Locked && before != LampState.Locked)
        {
            lockPulse = 1f;
            if (lockFeedback != null && FeedbackPlayer.Instance != null) FeedbackPlayer.Instance.Play(lockFeedback, origin);
        }

        // 각도: 포착(중) = Player 쪽으로 따라감, 아니면 가운데 각도 둘레를 훑음.
        // 목표는 몸 앞 기준으로 정해 범위 안에 가둔 뒤 월드 각으로 바꾸고, 이어진 값을 직선으로 움직인다(최단 각이 아니라 위로 넘지 않는다).
        bool tracking = State == LampState.Locked || State == LampState.Locking;
        float goalLocal, speed;
        if (tracking)
        {
            goalLocal = targetAngle;
            speed = s.trackSpeed;   // 포착 중에는 방향을 바꿔도 이 속도(Player가 빨리 돌아 나가면 빛에서 벗어난다)
        }
        else
        {
            sweepPhase += s.sweepSpeed * dt / Mathf.Max(1f, s.sweepHalfAngle * 4f);
            float wave = Mathf.PingPong(sweepPhase * 4f, 2f) - 1f;   // -1 → 1 → -1 (일정 속도)
            goalLocal = targetAngle + wave * s.sweepHalfAngle;
            speed = Mathf.Max(s.sweepSpeed, s.trackSpeed);
        }
        float goal = Mirror(Mathf.Clamp(goalLocal, s.aimLimits.x, s.aimLimits.y), facing);
        if (turning)
        {
            if (tracking) turning = false;
            else speed = Mathf.Max(speed, s.turnSpeed * Mathf.Clamp01(Mathf.Abs(goal - aim) / TurnEaseAngle));
        }
        aim = Mathf.MoveTowards(aim, goal, speed * dt);
        if (turning && Mathf.Abs(goal - aim) < 2f) turning = false;
        aim = Mathf.Clamp(aim, -180f - s.aimLimits.y, s.aimLimits.y);
    }

    // 월드 방향 → Head 지역 각도(앞 = 0). 왼쪽을 보면 x를 뒤집는다.
    private static float LocalAngle(Vector2 world, float facing)
        => Mathf.Atan2(world.y, world.x * facing) * Mathf.Rad2Deg;

    private bool Blocked(Vector2 origin, Vector2 delta, float distance)
    {
        if (controller.Motor == null || distance < .01f) return false;
        return controller.Motor.RaycastEnvironment(origin, delta / distance, distance).collider != null;
    }

    private float BeamReach(Vector2 origin)
    {
        float range = settings.beamRange;
        if (controller.Motor == null) return range;
        var hit = controller.Motor.RaycastEnvironment(origin, AimDirection, range);
        return hit.collider != null ? Mathf.Max(.3f, hit.distance + .15f) : range;
    }

    private void Apply(float dt)
    {
        spin = Mathf.Repeat(spin + rotorSpeed * (Charging ? 1.25f : 1f) * dt, 360f);
        if (rotors != null)
            for (int i = 0; i < rotors.Length; i++)
                if (rotors[i] != null) rotors[i].localRotation = Quaternion.Euler(0f, spin + i * rotorPhaseStep, 0f);

        bob = Mathf.Repeat(bob + bobFrequency * dt, 1f);
        if (body != null)
        {
            Vector3 p = body.localPosition;
            p.y = Mathf.Sin(bob * 2f * Mathf.PI) * bobAmplitude * (Charging ? .35f : 1f);
            body.localPosition = p;
        }

        kick = Mathf.MoveTowards(kick, 0f, .6f * dt);
        flash = Mathf.MoveTowards(flash, 0f, 14f * dt);
        charge = Mathf.MoveTowards(charge, Charging ? 1f : 0f, (Charging ? 6f : 3f) * dt);
        lockPulse = Mathf.MoveTowards(lockPulse, 0f, 3f * dt);
        ApplyHead();

        bool on = State != LampState.Off;
        bool locking = State == LampState.Locking || State == LampState.Locked;
        float lockK = State == LampState.Locked ? 1f : State == LampState.Locking ? LockProgress * .6f : 0f;
        float length = Mathf.Clamp(beamLength, .3f, settings != null ? settings.beamRange : beamSpriteLength);
        float scale = length / beamSpriteLength;
        SetGlow(beam, on, on ? Mathf.Lerp(1f, .45f, lockK) : 0f, scale);
        SetGlow(beamLock, on && locking, lockK * (1f + .35f * lockPulse), scale);
        SetGlow(lensGlow, on, on ? .35f + .45f * lockK + .6f * charge + 1.2f * flash : 0f, 1f);
        SetGlow(chamber, true, .25f + .75f * charge + flash, 1f);
        SetGlow(muzzleFlash, flash > .01f, flash, 1f);

        if (lockMark != null)
        {
            bool show = on && locking && target != null;
            float p = State == LampState.Locked ? 1f : LockProgress;
            SetGlow(lockMark, show, State == LampState.Locked ? 1f + .5f * lockPulse : .35f + .45f * p, 1f);
            if (show)
            {
                // 포착 중: 1.6배에서 조여 들며 돈다. 포착하면 바로 서서 한 번 부풀었다 맞춘다(표시 효과만 크기를 바꾼다).
                Transform t = lockMark.transform;
                t.position = target.position;
                t.rotation = Quaternion.Euler(0f, 0f, (1f - p) * 90f);
                float size = Mathf.Lerp(1.6f, 1f, p) + .25f * lockPulse;
                t.localScale = new Vector3(size, size, 1f);
            }
        }
    }

    // Head(탐조등 + 리벳총)와 짐벌 톱니 자세. Head는 월드 각을 지금 몸 방향의 지역 각으로 바꿔 돌리고 Scale은 바꾸지 않는다.
    // 톱니는 월드 각 변화만큼 누적해 돌린다(지역 각 × 비율이면 몸이 뒤집히는 순간 톱니가 튄다).
    private void ApplyHead()
    {
        float local = Mirror(aim, appliedFacing);
        Quaternion rotation = Quaternion.Euler(0f, 0f, local);
        if (head != null)
        {
            head.localRotation = rotation;
            head.localPosition = headRest - (Vector3)(rotation * Vector3.right) * kick;
        }
        gearSpin = Mathf.Repeat(gearSpin + (aim - lastAim) * gearRatio, 360f);
        lastAim = aim;
        if (gear != null) gear.localRotation = Quaternion.Euler(0f, 0f, appliedFacing * gearSpin);
    }

    // 빛 효과는 GlowMultiply 재질 세기(_Intensity, 재질 기본값 × k)로 밝기를 정한다(가산 발광은 SpriteRenderer 색을 쓰지 않는다).
    // 크기는 빛만 바꾼다(가린 지형 앞에서 끊음).
    private static readonly int IntensityId = Shader.PropertyToID("_Intensity");
    private MaterialPropertyBlock block;

    private void SetGlow(SpriteRenderer r, bool on, float k, float scale)
    {
        if (r == null) return;
        bool show = on && k > .001f;
        if (r.enabled != show) r.enabled = show;
        if (!show) return;
        Material m = r.sharedMaterial;
        if (m != null && m.HasProperty(IntensityId))
        {
            block ??= new MaterialPropertyBlock();
            r.GetPropertyBlock(block);
            block.SetFloat(IntensityId, m.GetFloat(IntensityId) * k);
            r.SetPropertyBlock(block);
        }
        if (scale != 1f || r.transform.localScale.x != 1f) r.transform.localScale = new Vector3(scale, scale, 1f);
    }
}
