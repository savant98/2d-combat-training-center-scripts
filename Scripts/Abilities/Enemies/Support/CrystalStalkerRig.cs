using UnityEngine;

// 결정 잠행기(CrystalStalker) 자세 표시(2026-12-17 광학병기훈련 새 적 — Driller 자리). 표시 전용이며 충돌·이동은 바꾸지 않는다(Scale 변형 없음).
// 몸(윗 결정 + 띠 + 아래 결정 창)은 아래 창 끝으로 서서 미끄러진다. pose(FacingObject/Rig, Model의 부모)의 회전·위치만 바꾼다.
// - 미끄러짐 기울기: 수평 속도만큼 창 끝을 축으로 진행 방향으로 숙이고, 멈추면 용수철처럼 조금 넘쳤다 돌아온다. 움직이는 동안 살짝 흔들린다.
// - TiltAngle(패턴이 정함): 띠 가운데를 축으로 몸을 눕힌다(+90 = 아래 창이 정면을 향함 — 결정 창 발사).
// - LieDrop·RaiseAngle(결정 창 발사, 2026-12-18 "바닥에 누워 포물선으로"): 누운 몸을 LieDrop만큼 내려 바닥에 눕히고,
//   바닥에 닿은 뒤쪽 점(raisePivot)을 축으로 앞(창)을 RaiseAngle만큼 들어 발사 각을 잡는다.
// - 발판 도약(EnemyPlatformJumpAbility, 2026-12-18 "Driller 튀어오르기처럼"): 준비 때 창 끝을 축으로 뒤로 젖혀 웅크리고,
//   비행 중 띠 가운데를 축으로 앞으로 한 바퀴 돌아 창 끝으로 내려서며, 착지 때 앞으로 숙였다 돌아온다.
// - SideShift: 누운 몸이 앞뒤 벽을 넘지 않게 옆으로 옮긴 거리(MeasureSideRoom).
// - Regrow(0~1): 창이 다시 자라나는 정도. 미리 구운 성장 그림을 바꿔 끼우고, 다 자라면 결정 면·창 끝을 켠다. 0이면 창이 없다(날아가는 중).
// - 위장 일렁임: 일렁임 그림을 일정 간격으로 바꿔 끼운다(밝기는 Clip이 정한다).
// - 발사 장치 회전·진동(결정 창 준비, 2026-12-18 검수 지시 2차 "발사장치가 회전하며 진동"): SpinRate(0~1)만큼 띠·결정 면의 회전 그림
//   (창 축을 도는 드럼 — 미리 구운 그림)을 빠르게 바꿔 끼우고, Vibration(0~1)만큼 몸 전체를 잘게 떤다(회전·위치만, Scale 변형 없음).
// 실행 순서 250은 대비 선(EnemyOutlineStroke 300)보다 먼저다.
[DefaultExecutionOrder(250)]
public sealed class CrystalStalkerRig : MonoBehaviour
{
    [SerializeField] private EnemyController controller;
    [Tooltip("자세를 적용할 Transform(FacingObject/Rig, 원점 = 루트 가운데)입니다.")]
    [SerializeField] private Transform pose;
    [Tooltip("숨는 동안 끌 피격 상자입니다.")]
    [SerializeField] private Collider2D hitBox;
    [Header("Lance")]
    [SerializeField] private SpriteRenderer lance;
    [SerializeField] private SpriteRenderer facets;
    [SerializeField] private SpriteRenderer tip;
    [Tooltip("창 성장 그림(앞 = 작음, 마지막 = 다 자란 창)입니다.")]
    [SerializeField] private Sprite[] lanceFrames = new Sprite[0];
    [Header("Launcher Spin")]
    [SerializeField] private SpriteRenderer band;
    [Tooltip("띠(발사 장치)가 창 축을 도는 그림(위상 순서, 한 주기)입니다. 비어 있으면 돌지 않습니다.")]
    [SerializeField] private Sprite[] bandSpinFrames = new Sprite[0];
    [Tooltip("창 결정 면이 창 축을 도는 그림(위상 순서, 한 주기)입니다.")]
    [SerializeField] private Sprite[] facetSpinFrames = new Sprite[0];
    [Tooltip("SpinRate 1일 때 1초에 넘기는 회전 그림 수입니다.")]
    [SerializeField, Min(1f)] private float spinFps = 44f;
    [Tooltip("Vibration 1일 때 떠는 각도(도)·거리(칸)·빠르기(Hz)입니다.")]
    [SerializeField, Min(0f)] private float vibrationDegrees = 1.6f;
    [SerializeField, Min(0f)] private float vibrationOffset = .03f;
    [SerializeField, Min(1f)] private float vibrationFrequency = 31f;
    [Header("Cloak")]
    [SerializeField] private SpriteRenderer shimmer;
    [SerializeField] private Sprite[] shimmerFrames = new Sprite[0];
    [SerializeField, Min(1f)] private float shimmerFps = 12f;
    [Header("Geometry (Model 기준, 칸, 앞 = +x)")]
    [SerializeField] private Vector2 bandCenter = new(0f, .2f);
    [SerializeField] private Vector2 tipPoint = new(0f, -1f);
    [SerializeField] private Vector2 lanceBase = new(0f, -.07f);
    [Tooltip("누웠을 때 띠 가운데에서 뒤(윗 결정 끝)·앞(창 끝)까지 거리(칸)입니다.")]
    [SerializeField] private float lyingBackReach = .83f;
    [SerializeField] private float lyingFrontReach = 1.25f;
    [Tooltip("누운 몸이 바닥에 닿게 내려가는 거리(칸)와, 앞을 들 때 축이 되는 바닥 위 뒤쪽 점(누워 내려간 뒤 자세 기준, 칸)입니다.")]
    [SerializeField] private float lyingDrop = .6f;
    [SerializeField] private Vector2 raisePivot = new(-.22f, -1f);
    [Header("Platform Jump")]
    [SerializeField] private EnemyPlatformJumpAbility jump;
    [Tooltip("도약 준비 때 뒤로 젖히는 각도(도)와 착지 때 앞으로 숙이는 각도(도)입니다.")]
    [SerializeField] private float jumpCrouchLean = 10f;
    [SerializeField] private float jumpLandLean = 8f;
    [Tooltip("착지 숙임이 돌아오는 시간(초)입니다.")]
    [SerializeField, Min(.05f)] private float jumpLandTime = .3f;
    [Header("Glide")]
    [Tooltip("수평 속도 1칸/초마다 진행 방향으로 숙이는 각도(도)입니다.")]
    [SerializeField] private float leanPerSpeed = 1.3f;
    [SerializeField, Min(0f)] private float maxLean = 7f;
    [SerializeField, Min(0f)] private float stiffness = 90f;
    [SerializeField, Min(0f)] private float damping = 11f;
    [Tooltip("움직이는 동안 흔들리는 각도(도)와 빠르기(Hz)입니다.")]
    [SerializeField, Min(0f)] private float swayDegrees = 1.2f;
    [SerializeField, Min(0f)] private float swayFrequency = 1.7f;

    private float motionLean, motionLeanVelocity, sway, jumpLean, jumpSpin;
    private float regrow = 1f;
    private float spinPhase, vibrationAngle;
    private Vector3 vibrationShift;
    private Sprite bandRest, facetRest;
    private bool spinShown;

    public float TiltAngle { get; set; }
    /// <summary>누운 몸이 바닥 쪽으로 내려간 비율(0~1, 1 = lyingDrop)과 앞을 든 각도(도).</summary>
    public float LieDrop { get; set; }
    public float RaiseAngle { get; set; }
    public float LyingDrop => lyingDrop;
    /// <summary>도약 공중제비 각도(도, 앞으로 도는 쪽이 -).</summary>
    public float JumpSpin => jumpSpin;
    public float SideShift { get; set; }
    /// <summary>발사 장치 회전 빠르기(0~1)와 진동 세기(0~1). 패턴이 정한다.</summary>
    public float SpinRate { get; set; }
    public float Vibration { get; set; }
    /// <summary>회전 그림을 넘긴 수(검사용).</summary>
    public float SpinPhase => spinPhase;
    public bool SpinShown => spinShown;
    /// <summary>창이 자란 정도(0~1). 바꾸면 바로 그림을 맞춘다(쏜 프레임에 몸의 창과 날아가는 창이 겹쳐 그려지지 않게).</summary>
    public float Regrow
    {
        get => regrow;
        set
        {
            regrow = value;
            UpdateLance();
        }
    }
    public float MotionLean => motionLean;
    public float LanceLength => Vector2.Distance(lanceBase, tipPoint);
    public Transform Pose => pose;
    public bool IsHittable => hitBox == null || hitBox.enabled;

    /// <summary>창 밑동(띠 바로 아래)·창 끝의 월드 위치와 창이 향하는 방향(지금 자세).</summary>
    public Vector2 LanceBaseWorld => pose != null ? (Vector2)pose.TransformPoint(lanceBase) : (Vector2)transform.position;
    public Vector2 LanceTipWorld => pose != null ? (Vector2)pose.TransformPoint(tipPoint) : (Vector2)transform.position;
    public Vector2 LanceDirectionWorld => (LanceTipWorld - LanceBaseWorld).normalized;
    public Vector2 LanceBaseLocal => lanceBase;
    public Vector2 TipLocal => tipPoint;

    private void Awake()
    {
        if (band != null) bandRest = band.sprite;
        if (facets != null) facetRest = facets.sprite;
    }

    private void OnEnable()
    {
        motionLean = motionLeanVelocity = sway = 0f;
        ResetPose();
        SetHittable(true);
    }

    /// <summary>직립·창 다 자람·옆 이동 없음으로 돌아간다. 피격 상태는 바꾸지 않는다.</summary>
    public void ResetPose()
    {
        TiltAngle = 0f;
        LieDrop = 0f;
        RaiseAngle = 0f;
        SideShift = 0f;
        SpinRate = 0f;
        Vibration = 0f;
        vibrationAngle = 0f;
        vibrationShift = Vector3.zero;
        Regrow = 1f;
        UpdateSpin(0f);
        ApplyPose();
    }

    public void SetHittable(bool value)
    {
        if (hitBox != null && hitBox.enabled != value) hitBox.enabled = value;
    }

    private void LateUpdate()
    {
        float dt = Mathf.Min(Time.deltaTime, .05f);
        float forwardSpeed = controller != null ? controller.Velocity.x * (controller.Facing >= 0 ? 1f : -1f) : 0f;
        // 앞으로 미끄러지면 창 끝을 축으로 앞으로 숙인다(− 회전). 뒤로 물러나면 뒤로 젖힌다.
        float target = -Mathf.Clamp(forwardSpeed * leanPerSpeed, -maxLean, maxLean);
        if (dt > 0f)
        {
            motionLeanVelocity += (stiffness * (target - motionLean) - damping * motionLeanVelocity) * dt;
            motionLean += motionLeanVelocity * dt;
        }
        float moving = controller != null ? Mathf.Clamp01(Mathf.Abs(controller.Velocity.x) / 2f) : 0f;
        sway = swayDegrees * moving * Mathf.Sin(Time.time * swayFrequency * Mathf.PI * 2f);
        UpdateJumpPose();
        UpdateVibration();
        ApplyPose();
        UpdateSpin(dt);
        UpdateShimmer();
    }

    // 잘게 떨기: 서로 다른 빠르기의 사인 두 개를 섞어 규칙적으로 보이지 않게 한다.
    private void UpdateVibration()
    {
        float v = Mathf.Clamp01(Vibration);
        if (v <= 0f)
        {
            vibrationAngle = 0f;
            vibrationShift = Vector3.zero;
            return;
        }
        float w = Time.time * vibrationFrequency * Mathf.PI * 2f;
        vibrationAngle = vibrationDegrees * v * (.7f * Mathf.Sin(w) + .3f * Mathf.Sin(w * 1.73f + 1.1f));
        vibrationShift = vibrationOffset * v * new Vector3(Mathf.Sin(w * 1.31f + .4f), .6f * Mathf.Sin(w * .87f + 2.3f), 0f);
    }

    // 회전 그림 넘기기. 멈추면 원래 그림으로 되돌린다.
    private void UpdateSpin(float dt)
    {
        float rate = Mathf.Clamp01(SpinRate);
        bool show = rate > .001f && bandSpinFrames != null && bandSpinFrames.Length > 0;
        if (show)
        {
            spinPhase += rate * spinFps * dt;
            int i = Mathf.FloorToInt(spinPhase);
            SetSprite(band, bandSpinFrames[i % bandSpinFrames.Length]);
            if (facetSpinFrames != null && facetSpinFrames.Length > 0) SetSprite(facets, facetSpinFrames[i % facetSpinFrames.Length]);
        }
        else if (spinShown)
        {
            SetSprite(band, bandRest);
            SetSprite(facets, facetRest);
        }
        spinShown = show;
    }

    private static void SetSprite(SpriteRenderer r, Sprite sprite)
    {
        if (r != null && sprite != null && r.sprite != sprite) r.sprite = sprite;
    }

    // 발판 도약 자세: 준비 = 창 끝 축 뒤로 젖힘, 비행 = 띠 가운데 축 앞으로 한 바퀴, 착지 = 앞으로 숙였다 돌아옴.
    private void UpdateJumpPose()
    {
        jumpLean = jumpSpin = 0f;
        if (jump == null || !jump.IsRunning) return;
        switch (jump.State)
        {
            case AbilityState.Windup:
                jumpLean = jumpCrouchLean * Smooth(jump.WindupProgress);
                break;
            case AbilityState.Execute:
            {
                float u = jump.FlightProgress;
                jumpLean = jumpCrouchLean * (1f - Smooth(u * 5f));
                jumpSpin = -360f * Smooth(u);
                break;
            }
            case AbilityState.Recover:
            {
                float u = Mathf.Clamp01(jump.RecoverElapsed / jumpLandTime);
                jumpLean = jump.Landed ? -jumpLandLean * Mathf.Sin(u * Mathf.PI) * (1f - u * .4f) : 0f;
                break;
            }
        }
    }

    private static float Smooth(float value)
    {
        value = Mathf.Clamp01(value);
        return value * value * (3f - 2f * value);
    }

    // 띠 가운데 축 눕힘 Rt → 아래로 내림 D → 바닥 뒤쪽 점 축 들기 Rr → 창 끝 축 기울기 Rl (+ 옆 이동).
    // p' = Rl·(Rr·(Rt·(p - b) + b - D - r) + r - t) + t
    public void ApplyPose()
    {
        if (pose == null) return;
        var lean = Quaternion.Euler(0f, 0f, motionLean + sway + jumpLean + vibrationAngle);
        var tilt = Quaternion.Euler(0f, 0f, TiltAngle + jumpSpin);
        var raise = Quaternion.Euler(0f, 0f, RaiseAngle);
        Vector3 b = bandCenter, t = tipPoint, r = raisePivot;
        Vector3 down = new(0f, lyingDrop * Mathf.Clamp01(LieDrop), 0f);
        Vector3 origin = raise * (b - tilt * b - down - r) + r;
        pose.localRotation = lean * raise * tilt;
        pose.localPosition = lean * (origin - t) + t + new Vector3(SideShift, 0f, 0f) + vibrationShift;
    }

    private void UpdateLance()
    {
        float grown = Mathf.Clamp01(regrow);
        bool any = grown > .001f;
        if (lance != null)
        {
            if (lance.enabled != any) lance.enabled = any;
            if (any && lanceFrames != null && lanceFrames.Length > 0)
            {
                var frame = lanceFrames[Mathf.Clamp(Mathf.CeilToInt(grown * lanceFrames.Length) - 1, 0, lanceFrames.Length - 1)];
                if (lance.sprite != frame) lance.sprite = frame;
            }
        }
        bool full = grown >= .999f;
        if (facets != null && facets.enabled != full) facets.enabled = full;
        if (tip != null && tip.enabled != full) tip.enabled = full;
    }

    private void UpdateShimmer()
    {
        if (shimmer == null || shimmerFrames == null || shimmerFrames.Length == 0) return;
        var frame = shimmerFrames[Mathf.FloorToInt(Time.time * shimmerFps) % shimmerFrames.Length];
        if (shimmer.sprite != frame) shimmer.sprite = frame;
    }

    /// <summary>
    /// 누운 몸(띠 가운데에서 뒤로 lyingBackReach, 앞으로 lyingFrontReach)이 앞뒤 벽을 넘지 않게 옆으로 옮길 거리를 잰다(모터 수평 광선, 누운 띠 높이).
    /// 양쪽이 다 막혔으면 서로 상쇄한다. 패턴이 눕기 전에 부른다.
    /// </summary>
    public void MeasureSideRoom()
    {
        SideShift = 0f;
        var motor = controller != null ? controller.Motor : null;
        if (motor == null) return;
        int facing = controller.Facing >= 0 ? 1 : -1;
        // 누워 바닥에 내려간 띠 높이에서 잰다(2026-12-18 바닥에 누워 쏘기).
        Vector2 center = (Vector2)controller.transform.position + new Vector2(bandCenter.x * facing, bandCenter.y - lyingDrop);
        float Gap(int direction, float reach)
        {
            var hit = motor.RaycastEnvironment(center, new Vector2(direction, 0f), reach + .05f);
            return hit.collider != null ? hit.distance : reach + .05f;
        }
        float needForward = Mathf.Max(0f, lyingBackReach + .05f - Gap(-facing, lyingBackReach));
        float needBack = Mathf.Max(0f, lyingFrontReach + .05f - Gap(facing, lyingFrontReach));
        SideShift = Mathf.Clamp(needForward - needBack, -.6f, .6f);
    }
}
