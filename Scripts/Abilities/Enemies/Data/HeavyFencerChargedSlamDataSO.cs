using UnityEngine;

// HeavyFencer(헤비 펜서) 기 모아 내려찍기(2026-12-04, 2차 — 기 모으는 시간을 늘리고 충격파 범위·효과·진동·소리를 키움).
// 준비: 손을 머리 위로 들고 큰 검을 등 뒤로 젖히며(raisePose — 두 관절 IK 팔) 뛰어오르고(몸 오프셋 y), 그 자세로 기를 모으며 떨고 화면이 점점 떨린다.
//       5차(2026-12-05): 더 높이 뛰고(천장 아래까지), 뛰는 동안 플레이어 x를 조금 따라간다(바라보는 방향은 시작 때 고정, 최대 trackMaxDistance,
//       최고 속도 = Player 기본 이동 속도 × trackPlayerSpeedRatio). 플레이어가 앞 stopDistance에 오도록 따라간다.
// 실행: 머리 위를 넘겨 앞 아래로 내려친다(impactPose). 칼끝이 바닥에 닿으면 폭발하고 큰 진동이 잦아들며 이어진다.
//       바닥에 닿은 자리에서 바닥 충격파가 양옆으로 퍼진다(4차에 지웠다가 5차 사용자 요청으로 되살림 — 앞뒤 거리를 같게 둔다).
//       칼끝이 바닥에 박힌 채 머문 뒤 뽑는다(회수).
// 기 모으는 소리는 chargeFeedback, 내려치는 소리는 swingFeedback, 폭발 효과·진동·소리는 impactFeedback이다.
[CreateAssetMenu(menuName = "Enemy/Ability Data/Heavy Fencer Charged Slam")]
public class HeavyFencerChargedSlamDataSO : EnemyAbilityDataSO
{
    [Header("Charge (Windup)")]
    [Tooltip("준비 중 들어 올리는 시간(초)입니다. 나머지(windupTime - raiseTime)는 기를 모으며 버팁니다.")]
    [Min(.05f)] public float raiseTime = .55f;
    [Tooltip("기를 모으는 자세: 손을 머리 위로 들고 큰 검을 등 뒤로 젖히며 뛰어오릅니다(몸 오프셋 y = 뛰는 높이, 천장 아래 jumpCeilingMargin칸까지로 줄어듭니다).")]
    public HeavyFencerPose raisePose = new(115f, 68f, .88f, -80f, 10f, 0f, new Vector2(-.375f, 2.4f), 9f);
    [Tooltip("뛰어오를 때 몸 위 천장과 남기는 여유(칸)입니다.")]
    [Min(0f)] public float jumpCeilingMargin = .4f;
    [Tooltip("기를 모으는 동안 칼끝이 떨리는 각도(도)와 빠르기(회/초)입니다. 끝으로 갈수록 세집니다.")]
    [Min(0f)] public float trembleDegrees = 2.5f;
    [Min(1f)] public float trembleFrequency = 22f;
    [Tooltip("기를 모으는 동안 작은 검 공전 속도(도/초)와 추진기 방출 배율입니다.")]
    public float chargeOrbitSpeed = 520f;
    [Min(0f)] public float chargeJetBoost = 2.5f;
    [Tooltip("기 모으기 끝의 계속 이어지는 화면 떨림 세기입니다(버티는 동안 0에서 커집니다).")]
    [Min(0f)] public float chargeRumble = .12f;
    [Tooltip("이동 속도 기울기 배율(0~1)입니다. 긴 칼끝이 기울기로 바닥까지 내려가지 않게 줄입니다.")]
    [Range(0f, 1f)] public float leanScale = .3f;

    [Header("Slam (Execute)")]
    [Tooltip("내려친 자세(앞 아래 — 칼끝이 먼저 바닥에 닿으면 바닥 보호가 바닥에서 멈춥니다)입니다.")]
    public HeavyFencerPose impactPose = new(2f, -6f, .97f, 108f, 10f, 0f, new Vector2(.675f, -.225f), -8f);
    [Tooltip("내려치는 데 걸리는 시간(초)입니다. 손이 먼저 가고 칼이 점점 빨라지며 따라잡습니다.")]
    [Min(.03f)] public float slamTime = .16f;
    [Header("Track (5차)")]
    [Tooltip("뛰어올라 내려칠 때까지 플레이어 x를 따라가 플레이어가 앞 이 거리(칸)에 오게 합니다(칼이 내려오며 닿는 자리). 바라보는 방향은 바꾸지 않습니다.")]
    [Min(0f)] public float stopDistance = 5.25f;
    [Tooltip("따라가는 최대 거리(칸, 시작 자리 기준)입니다. 돌진 찌르기 최대 거리의 절반입니다. 0이면 따라가지 않습니다.")]
    [Min(0f)] public float trackMaxDistance = 7.5f;
    [Tooltip("따라가는 최고 속도 = Player 기본 이동 속도 × 이 비율입니다(0.8 = 20% 느림). Player가 없으면 trackFallbackPlayerSpeed를 기본 이동 속도로 봅니다.")]
    [Range(0f, 2f)] public float trackPlayerSpeedRatio = .8f;
    [Min(0f)] public float trackFallbackPlayerSpeed = 6f;
    [Tooltip("따라가는 가속도·감속도(칸/초²)입니다.")]
    [Min(.1f)] public float trackAcceleration = 24f;
    [Min(0f)] public float ledgeLookAhead = .1f;
    [Min(.05f)] public float ledgeCheckDepth = .5f;
    [Tooltip("따라갈 때 몸 앞 끝에서 벽까지 남기는 거리(칸)입니다.")]
    [Min(0f)] public float trackWallDistance = .2f;
    [Tooltip("칼끝이 바닥면 아래로 박히는 깊이(칸)입니다.")]
    [Min(0f)] public float embedDepth = .135f;
    [Tooltip("칼끝이 바닥에 박힌 채 머무는 시간(초)과 그동안 반동으로 몸이 튀어 오르는 높이(칸)입니다.")]
    [Min(0f)] public float holdTime = .6f;
    [Min(0f)] public float recoilRise = .15f;
    [Tooltip("칼끝이 바닥에 닿은 순간 자세를 멈추는 시간(초 — 무거운 충돌)입니다.")]
    [Min(0f)] public float hitStopTime = .07f;
    [Tooltip("충돌 뒤 계속 이어지는 화면 떨림 세기와 그것이 잦아드는 시간(초)입니다.")]
    [Min(0f)] public float impactRumble = .32f;
    [Min(.05f)] public float rumbleDecayTime = .75f;
    [Tooltip("내려치는 동안 작은 검 공전 속도(도/초)입니다.")]
    public float executeOrbitSpeed = 650f;

    [Header("Shockwave (5차)")]
    [Tooltip("칼끝이 바닥에 닿은 자리에서 바라보는 쪽·반대쪽으로 바닥 충격파가 퍼지는 최대 거리(칸)입니다(양옆이 같게). 벽·발판 끝에서 멈춥니다.")]
    [Min(0f)] public float waveForwardDistance = 10.5f;
    [Min(0f)] public float waveBackDistance = 10.5f;
    [Tooltip("충격파 출발 속도·가속도·최고 속도(칸/초, 칸/초²)입니다.")]
    [Min(.1f)] public float waveStartSpeed = 4.5f;
    [Min(0f)] public float waveAcceleration = 30f;
    [Min(.1f)] public float waveMaxSpeed = 16.5f;
    [Tooltip("충격파 판정 높이(칸, 바닥 위)와 벽·발판 끝을 재는 간격(칸)입니다.")]
    [Min(.1f)] public float waveHeight = .975f;
    [Min(.2f)] public float waveProbeStep = .3f;
    public HeavyFencerShockwaveVisual shockwaveVisualPrefab;

    [Header("Damage")]
    [Tooltip("내려치는 칼날 피해입니다. 폭발·충격파와 합쳐 Player를 한 번만 맞힙니다.")]
    public WeaponBaseSO.DamageInfo slamDamageInfo = new() { damage = 30f };
    [Tooltip("칼끝이 바닥에 닿을 때 폭발 피해·반지름(칸)·중심 높이(바닥 점 위, 칸)입니다.")]
    public WeaponBaseSO.DamageInfo explosionDamageInfo = new() { damage = 38f };
    [Min(.1f)] public float explosionRadius = 2.7f;
    [Min(0f)] public float explosionCenterHeight = .45f;
    [Tooltip("바닥 충격파 피해입니다.")]
    public WeaponBaseSO.DamageInfo waveDamage = new() { damage = 24f };
    [Tooltip("칼날 판정 구간(손 기준 거리, 칸)과 두께(칸), 휩쓴 자세를 나눠 검사하는 간격(도)입니다.")]
    [Min(0f)] public float hitInner = .3f;
    [Min(.1f)] public float hitReach = 5.55f;
    [Min(.05f)] public float hitThickness = .75f;
    [Range(2f, 30f)] public float hitStepDegrees = 8f;
    [Tooltip("궤적(초승달 띠)을 켜는 칼 방향(Model 방향 x)입니다. 칼이 등 뒤에서 넘어오는 동안은 그리지 않습니다.")]
    [Range(-1f, 1f)] public float trailForwardFrom = -.3f;

    [Header("Feedback")]
    [Tooltip("기를 모으기 시작할 때 큰 검에서 재생합니다(기 모으는 소리).")]
    public FeedbackDataSO chargeFeedback;
    [Tooltip("내려치는 궤적이 켜질 때 칼날 가운데에서 재생합니다(휘두르는 소리).")]
    public FeedbackDataSO swingFeedback;
    [Tooltip("칼끝이 바닥에 닿을 때(폭발 자리) 재생합니다(폭발 효과·큰 진동·소리).")]
    public FeedbackDataSO impactFeedback;
    [Tooltip("본체가 바닥에 닿을 때 충격 효과음과 함께 재생할 타격음입니다.")]
    public FeedbackDataSO impactAccentFeedback;
}
