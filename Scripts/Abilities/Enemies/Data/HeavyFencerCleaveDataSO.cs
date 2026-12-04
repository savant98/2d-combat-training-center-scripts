using UnityEngine;

// HeavyFencer(헤비 펜서) 근접 가로 2연타(2026-12-04 2차 — 거짓된 기사처럼 묵직하게, 느리고 넓게).
// 키 자세(HeavyFencerPose) 6장: 준비(들어 올려 멈춤) → 1타 타격 → 1타 팔로스루 → 다시 겨눔 → 2타 타격 → 2타 팔로스루.
// 손은 어깨 중심 원호(수평 각·높이 각·팔 길이 비율, 두 관절 IK가 팔꿈치를 구함), 큰 검은 3D 방향(휘두르는 면 각도·기울기·화면 회전)이다.
// 타격 구간은 손이 먼저 가고 칼이 늦게 따라와 끝에서 따라잡도록 섞는다(HeavyFencerCleaveAbility).
// 준비 시간(windupTime) = 들어 올리기(raiseTime) + 젖힌 채 버티기, 실행 시간은 아래 다섯 구간의 합보다 짧아지지 않는다.
[CreateAssetMenu(menuName = "Enemy/Ability Data/Heavy Fencer Cleave")]
public class HeavyFencerCleaveDataSO : EnemyAbilityDataSO
{
    [Header("Timing")]
    [Tooltip("준비 중 들어 올리는 시간(초)입니다. 나머지(windupTime - raiseTime)는 젖힌 채 떨며 버팁니다.")]
    [Min(.05f)] public float raiseTime = .56f;
    [Tooltip("1타 타격·팔로스루, 다시 겨눔, 2타 타격·팔로스루 시간(초)입니다.")]
    [Min(.03f)] public float cut1Time = .14f;
    [Min(.03f)] public float follow1Time = .22f;
    [Min(.05f)] public float rewindTime = .3f;
    [Min(.03f)] public float cut2Time = .15f;
    [Min(.03f)] public float follow2Time = .26f;

    [Header("Poses")]
    [Tooltip("준비: 손을 머리 위 뒤로 들고 큰 검을 등 뒤로 거의 수평으로 젖힌 자세입니다.")]
    public HeavyFencerPose windupPose = new(150f, 55f, .85f, -75f, 75f, -12f, new Vector2(-.7f, .25f), 10f);
    [Tooltip("1타(포핸드)가 앞을 지나는 순간: 손을 앞으로 뻗고 칼이 앞에서 수평입니다(면 각도 -270 = 앞).")]
    public HeavyFencerPose cut1Pose = new(8f, -18f, .95f, -270f, 75f, 0f, new Vector2(.8f, -.45f), 0f);
    [Tooltip("1타 팔로스루 끝: 칼이 화면 안쪽으로 넘어간 자세입니다.")]
    public HeavyFencerPose follow1Pose = new(-48f, -8f, .84f, -345f, 75f, 0f, new Vector2(.9f, -.35f), -4f);
    [Tooltip("다시 겨눔: 칼이 화면 안쪽을 돌아 뒤를 가리키는 2타 준비 자세입니다.")]
    public HeavyFencerPose rewindPose = new(-68f, 28f, .72f, -420f, 75f, -8f, new Vector2(.6f, -.12f), 6f);
    [Tooltip("2타(백핸드)가 앞을 지나는 순간입니다.")]
    public HeavyFencerPose cut2Pose = new(-4f, -18f, .95f, -270f, 75f, 0f, new Vector2(1.1f, -.5f), 0f);
    [Tooltip("2타 팔로스루 끝: 칼이 화면 쪽으로 빠진 자세입니다.")]
    public HeavyFencerPose follow2Pose = new(50f, 4f, .86f, -210f, 75f, 0f, new Vector2(1.2f, -.38f), -3f);

    [Header("Hold")]
    [Tooltip("젖힌 채 버티는 동안 칼끝이 떨리는 각도(도)와 빠르기(회/초)입니다.")]
    [Min(0f)] public float trembleDegrees = 2.2f;
    [Min(1f)] public float trembleFrequency = 17f;

    [Header("Advance")]
    [Tooltip("1타 동안 플레이어 앞 이 거리(칸)까지 내딛습니다(최소·최대 칸).")]
    [Min(0f)] public float stopDistance = 6.5f;
    [Min(0f)] public float minAdvance = .2f;
    [Min(0f)] public float maxAdvance = 1.6f;
    [Tooltip("2타 동안 더 내딛는 거리(칸)입니다.")]
    [Min(0f)] public float cut2Advance = .6f;
    [Min(0f)] public float ledgeLookAhead = .1f;
    [Min(.05f)] public float ledgeCheckDepth = .5f;

    [Header("Damage")]
    public WeaponBaseSO.DamageInfo slash1DamageInfo = new() { damage = 30f };
    public WeaponBaseSO.DamageInfo slash2DamageInfo = new() { damage = 36f };
    [Tooltip("칼날 판정 구간(손 기준 거리, 칸 — 보이는 길이 비율을 곱합니다)과 두께(칸)입니다.")]
    [Min(0f)] public float hitInner = .4f;
    [Min(.1f)] public float hitReach = 7.4f;
    [Min(.05f)] public float hitThickness = .9f;
    [Tooltip("휩쓴 자세를 나눠 검사하는 간격(도)입니다.")]
    [Range(2f, 30f)] public float hitStepDegrees = 8f;
    [Tooltip("보이는 칼이 앞을 가리킬 때(Model 방향 x가 이 값 이상)만 판정합니다. 뒤로 젖히거나 화면 쪽을 가리키는 동안은 베지 않습니다.")]
    [Range(-1f, 1f)] public float hitForwardMin = .15f;
    [Tooltip("궤적(초승달 띠)을 켜는 칼 방향(Model 방향 x)입니다. 칼이 뒤에서 넘어오는 동안은 그리지 않습니다.")]
    [Range(-1f, 1f)] public float trailForwardFrom = -.35f;
    [Tooltip("Player를 맞히면 자세를 멈추는 시간(초 — 무거운 칼이 걸리는 느낌)입니다. 0이면 끕니다.")]
    [Min(0f)] public float hitStopTime = .06f;

    [Header("Motion")]
    [Tooltip("이동 속도 기울기 배율(0~1). 긴 칼끝이 기울기로 바닥까지 내려가지 않게 줄입니다.")]
    [Range(0f, 1f)] public float leanScale = .2f;
    [Tooltip("작은 검 공전 속도(도/초): 준비 동안, 베는 동안.")]
    public float windupOrbitSpeed = 300f;
    public float executeOrbitSpeed = 560f;

    [Header("Feedback")]
    [Tooltip("들어 올리기 시작할 때 손에서 재생합니다.")]
    public FeedbackDataSO raiseFeedback;
    [Tooltip("1타·2타 궤적이 켜지는 순간 칼날 가운데에서 재생합니다(휘두르는 소리·작은 진동).")]
    public FeedbackDataSO slash1Feedback;
    public FeedbackDataSO slash2Feedback;
}
