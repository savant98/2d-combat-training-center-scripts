using UnityEngine;

// HeavyFencer(헤비 펜서) 근접 2연타 — 정면 횡베기(4차, 2026-12-05 사용자 요청: Player 무기 궤적처럼 궤적이 잘 보이게 정면을 가로로 베고,
// 속도와 소리를 더 빠르게).
// 큰 검은 기울인 '궤도면' 위에서 돈다. 궤도면은 수평면을 화면 쪽 반이 내려가게 orbitTilt만큼, 앞쪽이 내려가게 orbitRoll만큼 기울인 면이라
// 화면에서는 몸 앞으로 넓게 퍼진 타원이 된다(Player 칼의 수평 가르기와 같은 방식). 각도는 0 = 앞, 90 = 화면 쪽, -90 = 화면 안쪽이다.
// 손잡이는 궤도 중심(orbitCenter)에서 gripRadius 떨어진 원 위에 있고 칼은 바깥(반지름 방향)을 가리켜, 칼끝이 궤도 원 위를 지난다.
// 준비: windupAngle(등 뒤 안쪽)로 들어 올려 젖힌 채 버틴다. 실행: 1타 windupAngle → cut1EndAngle(앞 위에서 앞 아래로 쓸어내려 화면 쪽으로),
// 칼을 되돌려 잡고(turnTime) 2타 cut1EndAngle → cut2EndAngle(앞 아래에서 앞 위로 쓸어올려 안쪽으로). 궤적은 HeavyFencerOrbitSlash가 그린다.
// 준비 시간(windupTime) = 들어 올리기(raiseTime) + 젖힌 채 버티기, 실행 시간은 1타·되돌려 잡기·2타·머무름의 합보다 짧아지지 않는다.
[CreateAssetMenu(menuName = "Enemy/Ability Data/Heavy Fencer Cleave")]
public class HeavyFencerCleaveDataSO : EnemyAbilityDataSO
{
    [Header("Orbit Plane")]
    [Tooltip("칼이 도는 궤도면의 중심(Model 좌표 — 코어 원점, 오른쪽을 볼 때 x = 앞, y = 위, z = 화면 쪽, 칸)입니다.")]
    public Vector3 orbitCenter = new(1.2f, -.05f, .45f);
    [Tooltip("궤도면 기울기(도): orbitTilt는 수평면의 화면 쪽 반을 내려(화면에서 타원의 두께), orbitRoll은 앞쪽을 내려(앞 끝 칼끝 높이) 기울입니다.")]
    [Range(0f, 80f)] public float orbitTilt = 15f;
    [Range(-45f, 45f)] public float orbitRoll = 9f;
    [Tooltip("손잡이가 궤도 중심에서 떨어진 거리(칸)입니다. 칼은 중심에서 바깥을 가리키고, 칼끝은 이 거리 + 칼 길이의 원 위를 지납니다.")]
    [Min(0f)] public float gripRadius = 1.2f;

    [Header("Windup")]
    [Tooltip("준비 중 들어 올리는 시간(초)입니다. 나머지(windupTime - raiseTime)는 젖힌 채 떨며 버팁니다.")]
    [Min(.05f)] public float raiseTime = .26f;
    [Tooltip("1타 출발 각도(도, 궤도면)입니다. 등 뒤 안쪽으로 젖힌 자리입니다.")]
    public float windupAngle = -165f;
    [Tooltip("준비 동안 몸 오프셋(칸, x = 앞, y = 위)과 기울기(도, + = 뒤로 젖힘)입니다.")]
    public Vector2 windupBodyOffset = new(-.45f, .12f);
    public float windupLean = 9f;
    [Tooltip("젖힌 채 버티는 동안 칼이 떨리는 각도(도)와 빠르기(회/초)입니다. 끝으로 갈수록 세집니다.")]
    [Min(0f)] public float trembleDegrees = 2.2f;
    [Min(1f)] public float trembleFrequency = 17f;

    [Header("Cuts (Execute)")]
    [Tooltip("1타가 끝나는 각도(도, 앞을 지나 화면 쪽)와 휘두르는 시간(초)입니다.")]
    public float cut1EndAngle = 118f;
    [Min(.03f)] public float cut1Time = .15f;
    [Tooltip("1타 뒤 칼을 되돌려 잡는 시간(초)과 그동안 1타 방향으로 조금 더 지나쳤다 돌아오는 각도(도)입니다.")]
    [Min(.01f)] public float turnTime = .07f;
    [Min(0f)] public float turnOvershoot = 6f;
    [Tooltip("2타가 끝나는 각도(도, 앞을 지나 안쪽)와 휘두르는 시간(초)입니다.")]
    public float cut2EndAngle = -150f;
    [Min(.03f)] public float cut2Time = .15f;
    [Tooltip("2타 뒤 칼을 멈춘 채 머무는 시간(초)입니다.")]
    [Min(0f)] public float settleTime = .08f;
    [Tooltip("휘두름 빠르기 곡선 지수입니다: 1 - (1 - k)^p. 클수록 처음이 빠르고 끝에서 감속합니다.")]
    [Min(1f)] public float swingPower = 2.2f;
    [Tooltip("1타·2타가 끝날 때의 몸 오프셋(칸)과 기울기(도, - = 앞으로 숙임)입니다. 휘두르는 동안 앞 구간의 값에서 이 값으로 옮겨 갑니다.")]
    public Vector2 cut1BodyOffset = new(.55f, -.2f);
    public float cut1Lean = -2f;
    public Vector2 cut2BodyOffset = new(.75f, -.2f);
    public float cut2Lean = 4f;

    [Header("Advance")]
    [Tooltip("플레이어가 이 거리(칸)보다 멀면 그 차이만큼(최소·최대) 1타에서 내딛습니다.")]
    [Min(0f)] public float stopDistance = 5.1f;
    [Min(0f)] public float minAdvance = .15f;
    [Min(0f)] public float maxAdvance = 1.2f;
    [Tooltip("2타에서 더 내딛는 거리(칸)입니다.")]
    [Min(0f)] public float cut2Advance = .45f;
    [Min(0f)] public float ledgeLookAhead = .1f;
    [Min(.05f)] public float ledgeCheckDepth = .5f;

    [Header("Damage")]
    public WeaponBaseSO.DamageInfo slash1DamageInfo = new() { damage = 30f };
    public WeaponBaseSO.DamageInfo slash2DamageInfo = new() { damage = 36f };
    [Tooltip("칼날 판정 구간(손 기준 거리, 칸 — 보이는 길이 비율을 곱함)과 두께(칸)입니다.")]
    [Min(0f)] public float hitInner = .3f;
    [Min(.1f)] public float hitReach = 5.55f;
    [Min(.05f)] public float hitThickness = .75f;
    [Tooltip("휩쓴 각도를 나눠 검사하는 간격(도)입니다.")]
    [Range(2f, 30f)] public float hitStepDegrees = 8f;
    [Tooltip("보이는 칼이 이 값 이상 앞(Model 방향 x)을 가리킬 때만 판정합니다.")]
    [Range(-1f, 1f)] public float hitForwardMin = .15f;
    [Tooltip("Player를 맞힌 순간 자세를 멈추는 시간(초 — 무거운 칼이 걸리는 느낌)입니다.")]
    [Min(0f)] public float hitStopTime = .05f;

    [Header("Trail")]
    [Tooltip("1타·2타 궤적을 켜고 휘두르는 소리를 내는 각도(도)입니다. 1타는 이 각도를 넘어설 때, 2타는 이 각도 아래로 내려올 때 켭니다.")]
    public float trail1FromAngle = -115f;
    public float trail2FromAngle = 108f;
    [Tooltip("궤적 띠 폭(칼끝 반지름 비율)과 칼끝 섬광 세기입니다.")]
    [Range(.05f, 1f)] public float trailWidth = .72f;
    [Range(0f, 1f)] public float trailFlare = 1f;
    [Tooltip("휘두름이 끝난 뒤 꼬리가 머리로 닫히며 사라지는 시간(초)과 그동안 폭이 늘어나는 비율입니다.")]
    [Min(.02f)] public float trailFadeTime = .22f;
    [Min(0f)] public float trailFadeWiden = .15f;

    [Header("Motion")]
    [Tooltip("이동 속도 기울기 배율(0~1)입니다. 긴 칼끝이 기울기로 바닥까지 내려가지 않게 줄입니다.")]
    [Range(0f, 1f)] public float leanScale = .2f;
    [Tooltip("준비·실행 동안 작은 검 공전 속도(도/초)입니다.")]
    public float windupOrbitSpeed = 300f;
    public float executeOrbitSpeed = 560f;

    [Header("Feedback")]
    [Tooltip("들어 올리기 시작할 때 손에서 재생합니다.")]
    public FeedbackDataSO raiseFeedback;
    [Tooltip("첫 휘두름 전에 짧게 재생하는 예고음과 실행보다 앞서 재생할 시간(초)입니다.")]
    public FeedbackDataSO swingCueFeedback;
    [Min(0f)] public float swingCueLeadTime = .32f;
    [Tooltip("1타·2타 궤적이 켜질 때 칼날 가운데에서 재생합니다(휘두르는 소리).")]
    public FeedbackDataSO slash1Feedback;
    public FeedbackDataSO slash2Feedback;

    /// <summary>궤도면의 '앞'(각도 0)·'화면 쪽'(각도 90) 단위 벡터(Model 3D, 오른쪽을 볼 때).</summary>
    public void OrbitAxes(out Vector3 forward, out Vector3 side)
    {
        float t = orbitTilt * Mathf.Deg2Rad, r = orbitRoll * Mathf.Deg2Rad;
        forward = new Vector3(Mathf.Cos(r), -Mathf.Sin(r), 0f);
        side = new Vector3(-Mathf.Sin(t) * Mathf.Sin(r), -Mathf.Sin(t) * Mathf.Cos(r), Mathf.Cos(t));
    }

    /// <summary>궤도 각도(도)의 칼 방향(Model 3D 단위 벡터).</summary>
    public Vector3 OrbitDirection(float angle)
    {
        OrbitAxes(out Vector3 forward, out Vector3 side);
        float a = angle * Mathf.Deg2Rad;
        return forward * Mathf.Cos(a) + side * Mathf.Sin(a);
    }

    /// <summary>1타·되돌려 잡기·2타·머무름을 합친 실행 시간(초, 히트스톱 제외).</summary>
    public float CutsDuration => cut1Time + turnTime + cut2Time + settleTime;
}
