using UnityEngine;

// 파이오니어 땅속 습격(2페이즈 진입 패턴, 2026-11-29 다시 만듦 — 사용자 요청: "3번 연속, 이펙트·소리·진동, Animation").
// 드릴을 꺾어 모래를 크게 뿜으며 차체째 파고든다(준비) → [땅속에서 플레이어 앞까지 이동(모래 물결·울림) → 바닥이 부풀며 모래가 뿜어지고 드릴 끝이 나옴
// → 드릴부터 사선으로 솟구쳐 포물선(몸에서 모래가 쏟아짐) → 다시 박히며 모래 파도 충격파] × breaches → 그 자리에서 올라온다(실행) → 가라앉힌다(회수).
// 몸통 공격 피해(bodyAttackDamage)는 몸 전체가 바닥 위로 나온 비행 구간에서만, 착지 충격파는 impactDamageInfo로 박힐 때마다 한 번 준다.
[CreateAssetMenu(menuName = "Enemy/Ability Data/Pioneer Breach Dive")]
public class PioneerBreachDiveDataSO : EnemyAbilityDataSO
{
    [Header("Dig In (Windup)")]
    [Tooltip("드릴을 꺾는 각도(도, 음수 = 아래)와 시간(초)입니다.")]
    public float drillDownAngle = -50f;
    [Min(.05f)] public float swingTime = .22f;
    [Tooltip("파고들 때 앞을 숙이는 각도(도)입니다.")]
    public float sinkPitch = -9f;
    [Tooltip("드릴을 꺾은 뒤 파고들기 시작할 때까지(초)입니다.")]
    [Min(0f)] public float sinkDelay = .22f;
    [Tooltip("다 숨었을 때의 깊이(칸)입니다. 굴뚝까지 숨게 둡니다.")]
    [Min(.1f)] public float hiddenDepth = 5.4f;
    [Tooltip("이 비율만큼 들어가면 피격 판정을 끄고 무적이 됩니다.")]
    [Range(.1f, 1f)] public float hideRatio = .5f;
    [Min(0f)] public float digSpin = 18f;
    [Tooltip("파고드는 동안 모래를 뿜는 간격(초)입니다.")]
    [Min(.02f)] public float digInterval = .05f;

    [Header("Tunnel")]
    [Tooltip("습격 횟수입니다. 박힌 뒤 땅속에 남아 다음 습격으로 이어 갑니다.")]
    [Min(1)] public int breaches = 3;
    [Min(.1f)] public float travelSpeed = 15f;
    [Min(.1f)] public float travelAcceleration = 80f;
    [Min(.1f)] public float maxTravelTime = 1.6f;
    [Tooltip("두 번째 습격부터는 이 시간(초)만큼 땅속에서 숨을 고른 뒤 이동합니다.")]
    [Min(0f)] public float betweenBreachPause = .12f;
    [Tooltip("플레이어보다 이만큼 앞(지나온 쪽)에서 솟구칩니다(칸). 포물선이 플레이어 위를 지나갑니다.")]
    [Min(0f)] public float launchLead = 5f;
    [Min(.01f)] public float arriveDistance = .3f;
    [Min(.02f)] public float trailInterval = .07f;

    [Header("Breach")]
    [Tooltip("솟구치기 전 바닥 예고 시간(초)입니다.")]
    [Min(.05f)] public float warningTime = .5f;
    [Tooltip("예고 동안 모래를 뿜는 간격(초)입니다.")]
    [Min(.02f)] public float warningSprayInterval = .07f;
    [Tooltip("포물선 꼭대기의 높이(발밑 기준, 칸)입니다.")]
    [Min(.5f)] public float apexHeight = 6.5f;
    [Tooltip("솟구칠 때 가로 속도의 상한(칸/초)입니다.")]
    [Min(0f)] public float maxHorizontalSpeed = 12f;
    [Tooltip("자세가 비행 방향을 따라가는 정도입니다(1 = 그대로).")]
    [Range(0f, 1f)] public float pitchFollow = .85f;
    [Min(0f)] public float airSpin = 16f;
    [Tooltip("공중에서 바퀴가 헛도는 회전수(초당)입니다.")]
    public float airWheelSpin = 2.6f;
    [Tooltip("솟구친 뒤 몸에서 모래가 쏟아지는 시간(초)과 간격(초)입니다.")]
    [Min(0f)] public float airborneSandTime = .5f;
    [Min(.02f)] public float airborneSandInterval = .06f;

    [Header("Dive & Resurface")]
    [Tooltip("바닥에 닿은 뒤 다시 다 숨을 때까지(초)입니다.")]
    [Min(.05f)] public float diveTime = .24f;
    [Tooltip("다시 박힐 때 바닥을 따라 퍼지는 충격파의 가로 반경(칸)입니다. 몸 양 끝 밖까지 닿게 둡니다.")]
    [Min(.1f)] public float impactRadius = 7.5f;
    [Tooltip("충격파 띠의 높이(바닥 기준, 칸)입니다. 점프로 피할 수 있게 낮게 둡니다.")]
    [Min(.1f)] public float impactHeight = 1.2f;
    public WeaponBaseSO.DamageInfo impactDamageInfo = new() { damage = 25f };
    [Min(0f)] public float resurfaceDelay = .25f;
    [Min(.1f)] public float resurfaceTime = .6f;
    [Tooltip("다시 올라온 뒤 착지 흔들림 각도(도)입니다.")]
    public float settleDegrees = 2.4f;

    [Header("Rumble (지속 진동)")]
    [Tooltip("파고드는 동안·예고 동안·땅속 이동 중 화면 떨림 세기입니다(플레이어와 멀면 줄어든다).")]
    [Min(0f)] public float digRumble = .22f;
    [Min(0f)] public float warningRumble = .3f;
    [Min(0f)] public float travelRumble = .12f;

    [Header("Feedback")]
    [Tooltip("파고들기 시작할 때 한 번 재생합니다(큰 모래 분수).")]
    public FeedbackDataSO digFeedback;
    [Tooltip("파고드는 동안 digInterval마다 재생합니다(모래 줄기).")]
    public FeedbackDataSO digSprayFeedback;
    [Tooltip("땅속 이동 중 trailInterval마다 바닥에서 재생합니다(모래 물결).")]
    public FeedbackDataSO trailFeedback;
    [Tooltip("솟구치기 전 예고를 시작할 때 재생합니다.")]
    public FeedbackDataSO warningFeedback;
    [Tooltip("예고 동안 warningSprayInterval마다 재생합니다(바닥이 부풀며 뿜는 모래).")]
    public FeedbackDataSO warningSprayFeedback;
    [Tooltip("솟구칠 때 재생합니다(모래 분출).")]
    public FeedbackDataSO breachFeedback;
    [Tooltip("솟구친 뒤 몸 아래에서 재생합니다(쏟아지는 모래).")]
    public FeedbackDataSO airborneSandFeedback;
    [Tooltip("다시 박힐 때 재생합니다(모래 파도 충격파).")]
    public FeedbackDataSO impactFeedback;
    [Tooltip("다시 올라올 때 재생합니다.")]
    public FeedbackDataSO resurfaceFeedback;
    [Tooltip("땅속 이동 중 반복음입니다.")]
    public SoundOptions tunnelLoop;
    [Min(0f)] public float tunnelLoopFade = .15f;
}
