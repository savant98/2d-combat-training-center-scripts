using UnityEngine;

// 렌즈 정찰기(LensScout) 자세 표시(2026-12-17). 외바퀴 위 몸통(Chassis)을 바퀴 축에서 기울이고 렌즈 조리개를 조인다.
// 딱딱한 기계라 Scale은 바꾸지 않는다 — 기울기(회전)·조리개 그림 교체만 한다.
// - lean·iris는 Animator Clip이 기록한다(Animator와 같은 Model에 둔다). lean +는 몸을 뒤로 젖힘(렌즈가 위를 봄).
// - 이동 기울기: 수평 속도만큼 진행 방향으로 숙이고, 멈추면 용수철처럼 조금 넘쳤다 돌아온다(가속·제동이 몸에 보이게).
// - crouch(Clip이 기록, 0~1): 발판 도약 준비·착지 때 몸통을 바퀴 쪽으로 눌러 앉힌다(서스펜션 — 위치만 내리고 늘이지 않는다).
// 물리 위치·충돌은 바꾸지 않는다.
public sealed class LensScoutRig : MonoBehaviour
{
    [SerializeField] private EnemyController controller;
    [Tooltip("바퀴 축에 피벗을 둔 몸통입니다. 이 Transform의 Z 회전만 바꿉니다.")]
    [SerializeField] private Transform chassis;
    [Tooltip("조리개 날 그림입니다. 조일수록 뒤 그림으로 바꾸고 조금 돌립니다.")]
    [SerializeField] private SpriteRenderer iris;
    [SerializeField] private Sprite[] irisFrames = new Sprite[0];
    [Tooltip("조리개를 끝까지 조였을 때 날이 도는 각도(도)입니다.")]
    [SerializeField] private float irisTurn = 40f;

    [Header("Motion Lean")]
    [Tooltip("수평 속도 1칸/초마다 진행 방향으로 숙이는 각도(도)입니다.")]
    [SerializeField] private float leanPerSpeed = 1.1f;
    [SerializeField, Min(0f)] private float maxMotionLean = 14f;
    [Tooltip("기울기 용수철 세기와 감쇠입니다. 감쇠가 작을수록 멈출 때 더 넘쳤다 돌아옵니다.")]
    [SerializeField, Min(0f)] private float stiffness = 110f;
    [SerializeField, Min(0f)] private float damping = 12f;

    [Tooltip("crouch 1일 때 몸통이 바퀴 쪽으로 내려앉는 거리(칸, 몸통 기준)입니다.")]
    [SerializeField, Min(0f)] private float crouchDepth = .1f;

    [Header("Animated")]
    [Tooltip("Clip이 기록하는 몸통 기울기(도, + 뒤로 젖힘)입니다.")]
    public float lean;
    [Tooltip("Clip이 기록하는 조리개 조임(0 열림 ~ 1 닫힘)입니다.")]
    [Range(0f, 1f)] public float irisClose;
    [Tooltip("Clip이 기록하는 웅크림(0 선 자세 ~ 1 끝까지 눌림)입니다.")]
    [Range(0f, 1f)] public float crouch;

    private float motionLean, motionLeanVelocity;
    private float restHeight;
    private bool hasRest;

    public float MotionLean => motionLean;
    /// <summary>몸통이 선 자세에서 내려앉은 거리(칸).</summary>
    public float CrouchOffset => crouch * crouchDepth;
    public float ChassisAngle => chassis != null ? Mathf.DeltaAngle(0f, chassis.localEulerAngles.z) : 0f;

    private void OnEnable()
    {
        motionLean = 0f;
        motionLeanVelocity = 0f;
        if (chassis != null && !hasRest)
        {
            restHeight = chassis.localPosition.y;
            hasRest = true;
        }
    }

    private void LateUpdate()
    {
        float dt = Mathf.Min(Time.deltaTime, .05f);
        float forwardSpeed = controller != null ? controller.Velocity.x * (controller.Facing >= 0 ? 1f : -1f) : 0f;
        // 앞으로 달리면 앞으로 숙인다(− 방향). 뒷걸음질이면 뒤로 젖힌다.
        float target = -Mathf.Clamp(forwardSpeed * leanPerSpeed, -maxMotionLean, maxMotionLean);
        if (dt > 0f)
        {
            motionLeanVelocity += (stiffness * (target - motionLean) - damping * motionLeanVelocity) * dt;
            motionLean += motionLeanVelocity * dt;
        }
        if (chassis != null)
        {
            chassis.localRotation = Quaternion.Euler(0f, 0f, lean + motionLean);
            // 높이만 바꾼다(가로는 경직 Clip이 흔든다).
            var position = chassis.localPosition;
            position.y = restHeight - Mathf.Clamp01(crouch) * crouchDepth;
            chassis.localPosition = position;
        }

        if (iris == null) return;
        float close = Mathf.Clamp01(irisClose);
        if (irisFrames != null && irisFrames.Length > 0)
        {
            var frame = irisFrames[Mathf.Clamp(Mathf.RoundToInt(close * (irisFrames.Length - 1)), 0, irisFrames.Length - 1)];
            if (iris.sprite != frame) iris.sprite = frame;
        }
        iris.transform.localRotation = Quaternion.Euler(0f, 0f, -close * irisTurn);
    }
}
