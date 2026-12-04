using UnityEngine;

// HeavyFencer(헤비 펜서) 기 모아 내려찍기(2026-12-04): 큰 검을 머리 위로 들어 기를 모으며 살짝 떠오르고(준비 — 기본 0.35초),
// 위에서 앞 아래로 내려쳐(실행) 칼끝이 바닥에 닿으면 큰 진동과 함께 폭발한다. 칼끝이 바닥에 박힌 채 잠깐 머문 뒤 뽑는다(회수).
// 칼 방향은 2연타와 같은 휘두르는 면 각도(swing: 0 = 위, + = 앞, - = 뒤, 90 = 정면)·면 기울기(tilt)·팔 각도(arm)로 정한다.
// 기 모으는 소리는 windupFeedback, 내려치는 소리는 swingFeedback, 폭발 효과·진동·소리는 impactFeedback이다.
[CreateAssetMenu(menuName = "Enemy/Ability Data/Heavy Fencer Charged Slam")]
public class HeavyFencerChargedSlamDataSO : EnemyAbilityDataSO
{
    [Header("Charge (Windup)")]
    [Tooltip("기를 모을 때 큰 검을 드는 휘두르는 면 각도(도). 0 = 칼끝 위, - = 뒤로 젖힘.")]
    public float raiseSwing = -25f;
    [Tooltip("휘두르는 면 기울기(도). + = 머리 위에서는 화면 안쪽(코어 뒤), 내려친 칼은 화면 쪽(코어 앞)에 그립니다.")]
    [Range(-60f, 60f)] public float swingTilt = 12f;
    [Tooltip("기를 모을 때 어깨를 돌려 손을 드는 각도(도, + = 위·뒤)입니다.")]
    public float raiseArm = 75f;
    [Tooltip("기를 모으며 몸(Rig)이 떠오르는 높이(칸)입니다(표시만 — 모터 위치는 그대로).")]
    [Min(0f)] public float chargeRise = .45f;
    [Tooltip("기를 모으며 몸을 뒤로 당기는 거리(칸)와 뒤로 젖히는 기울기(도)입니다.")]
    [Min(0f)] public float chargePullBack = .18f;
    public float chargeLean = 8f;
    [Tooltip("기를 모으는 동안 작은 검 공전 속도(도/초)와 추진기 방출 배율입니다.")]
    public float chargeOrbitSpeed = 520f;
    [Min(0f)] public float chargeJetBoost = 2.5f;
    [Tooltip("기 모으기 끝 무렵(trembleLead초 동안) 칼끝이 잘게 떨리는 각도(도)입니다.")]
    [Min(0f)] public float trembleDegrees = 1.6f;
    [Min(0f)] public float trembleLead = .12f;
    [Tooltip("이동 속도 기울기 배율(0~1)입니다. 긴 칼끝이 기울기로 바닥까지 내려가지 않게 줄입니다.")]
    [Range(0f, 1f)] public float leanScale = .3f;

    [Header("Slam (Execute)")]
    [Tooltip("내려친 큰 검의 휘두르는 면 각도(도, 90 = 정면, 180 = 아래)입니다. 칼끝이 먼저 바닥에 닿으면 바닥 보호가 바닥에서 멈춥니다.")]
    public float slamEndSwing = 150f;
    [Tooltip("내려친 뒤 팔 각도(도, - = 손이 앞 아래로)입니다.")]
    public float slamEndArm = -35f;
    [Tooltip("내려치는 데 걸리는 시간(초)입니다. 점점 빨라집니다.")]
    [Min(.03f)] public float slamTime = .13f;
    [Tooltip("내려칠 때 몸(Rig)을 내미는 거리(칸, x = 앞, y = 위 — 떠오른 자리에서 내려앉음)와 숙이는 기울기(도)입니다.")]
    public Vector2 slamOffset = new(.4f, -.18f);
    public float slamLean = -10f;
    [Tooltip("플레이어가 이 거리(칸)보다 멀면 그 차이만큼(최소·최대) 내려치며 나아갑니다.")]
    [Min(0f)] public float stopDistance = 3.4f;
    [Min(0f)] public float minAdvance;
    [Min(0f)] public float maxAdvance = .9f;
    [Min(0f)] public float ledgeLookAhead = .1f;
    [Min(.05f)] public float ledgeCheckDepth = .5f;
    [Tooltip("칼끝이 바닥면 아래로 박히는 깊이(칸)입니다.")]
    [Min(0f)] public float embedDepth = .18f;
    [Tooltip("칼끝이 바닥에 박힌 채 머무는 시간(초)과 그동안 반동으로 몸이 튀어 오르는 높이(칸)입니다.")]
    [Min(0f)] public float holdTime = .28f;
    [Min(0f)] public float recoilRise = .12f;
    [Tooltip("내려치는 동안 작은 검 공전 속도(도/초)입니다.")]
    public float executeOrbitSpeed = 650f;

    [Header("Damage")]
    [Tooltip("내려치는 칼날 피해입니다. 폭발과 합쳐 Player를 한 번만 맞힙니다.")]
    public WeaponBaseSO.DamageInfo slamDamageInfo = new() { damage = 26f };
    [Tooltip("칼끝이 바닥에 닿을 때 폭발 피해·반지름(칸)·중심 높이(바닥 점 위, 칸)입니다.")]
    public WeaponBaseSO.DamageInfo explosionDamageInfo = new() { damage = 32f };
    [Min(.1f)] public float explosionRadius = 2.4f;
    [Min(0f)] public float explosionCenterHeight = .5f;
    [Tooltip("칼날 판정 구간(손 기준 거리, 칸)과 두께(칸), 휩쓴 자세를 나눠 검사하는 간격(도)입니다.")]
    [Min(0f)] public float hitInner = .4f;
    [Min(.1f)] public float hitReach = 3f;
    [Min(.05f)] public float hitThickness = .6f;
    [Range(2f, 30f)] public float hitStepDegrees = 10f;

    [Header("Feedback")]
    [Tooltip("내려치기 시작할 때 칼날 가운데에서 재생합니다(휘두르는 소리).")]
    public FeedbackDataSO swingFeedback;
    [Tooltip("칼끝이 바닥에 닿을 때(폭발 자리) 재생합니다(폭발 효과·큰 진동·소리).")]
    public FeedbackDataSO impactFeedback;
}
