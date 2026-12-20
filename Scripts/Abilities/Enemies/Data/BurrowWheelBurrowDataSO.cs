using UnityEngine;

// 굴착 휠 땅파기 강습 값(2026-12-19 광산 새 적). 패턴: BurrowWheelBurrowAbility.
// 바닥(Player 발밑에서 솟음)과 옆벽(벽을 타고 올라 Player 높이에서 가로로 튀어나옴) 두 가지로 나온다.
[CreateAssetMenu(menuName = "Enemy/Ability Data/Burrow Wheel Burrow")]
public class BurrowWheelBurrowDataSO : EnemyAbilityDataSO
{
    [Header("Plan")]
    [Tooltip("Player 둘레에서 옆벽을 찾는 가로 거리(칸)")]
    [Min(0f)] public float wallSearch = 4.5f;
    [Tooltip("같은 바닥에 서 있는 Player가 벽 가까이(이 거리 안) 있으면 벽에서 나올 확률")]
    [Range(0f, 1f)] public float wallChance = .5f;
    [Min(0f)] public float wallChanceDistance = 2.8f;
    [Tooltip("벽을 타고 오를 수 있는 높이(칸, 바퀴 가운데 기준)")]
    [Min(0f)] public float maxClimb = 7f;
    [Tooltip("같은 바닥으로 보는 바닥 높이 차(칸)")]
    [Min(0f)] public float sameFloorTolerance = .5f;
    [Tooltip("시작할 수 있는 Player 가로 거리(칸)")]
    [Min(0f)] public float maxDistance = 14f;

    [Header("Dig In (Windup)")]
    [Tooltip("준비 시작 뒤 헛돌기만 하다 파고들기 시작할 때까지(초)")]
    [Min(0f)] public float sinkDelay = .15f;
    [Tooltip("그림 전체가 표면 아래로 숨는 깊이(칸) — 바퀴 가운데에서 칼날 끝까지 + 바닥까지보다 커야 한다.")]
    [Min(.5f)] public float hiddenDepth = 2.45f;
    [Tooltip("이 비율만큼 파고들면 피격 판정을 끄고 무적이 된다.")]
    [Range(0f, 1f)] public float hideRatio = .45f;
    [Tooltip("파고드는 동안 헛도는 회전(도/초)")]
    [Min(0f)] public float digSpin = 1300f;

    [Header("Underground Travel")]
    [Min(0f)] public float travelSpeed = 7f;
    [Min(.1f)] public float travelAcceleration = 40f;
    [Tooltip("벽을 타고 오르는 속도(칸/초)")]
    [Min(0f)] public float climbSpeed = 6f;
    [Tooltip("땅속 이동(바닥 + 벽)의 최대 시간(초)")]
    [Min(0f)] public float maxTravelTime = 3f;
    [Min(0f)] public float arriveDistance = .25f;

    [Header("Warning")]
    [Tooltip("칼날 끝을 표면 밖으로 내밀고 예고하는 시간(초)")]
    [Min(0f)] public float warningTime = .45f;
    [Tooltip("예고 동안 표면 밖으로 나오는 칼날 끝 길이(칸)")]
    [Min(0f)] public float peekHeight = .32f;
    [Min(.01f)] public float peekRiseTime = .12f;
    [Min(0f)] public float peekSpin = 1800f;

    [Header("Launch")]
    [Tooltip("튀어나와 Player 자리로 날아가는 속도(칸/초)")]
    [Min(1f)] public float launchSpeed = 16f;
    [Tooltip("발사 방향이 표면 법선에서 벗어날 수 있는 최대 각(도)")]
    [Range(0f, 89f)] public float maxLaunchAngle = 50f;
    [Tooltip("겨눈 자리를 이만큼(칸) 지나친 뒤 중력을 되돌린다")]
    [Min(0f)] public float overshoot = 1.6f;
    [Tooltip("바닥에서 솟을 때 최소 높이(칸, 바퀴 가운데)")]
    [Min(0f)] public float minRise = 2.6f;
    [Tooltip("벽에서 나올 때 Player 몸 가운데보다 이만큼(칸) 위를 겨눈다(Player가 선 발판 모서리에 바퀴가 걸리지 않게)")]
    [Min(0f)] public float wallAimLift = .45f;
    [Tooltip("직선 비행 최대 시간(초)")]
    [Min(.05f)] public float maxFlightTime = .6f;
    [Min(.01f)] public float emergeTime = .1f;
    [Tooltip("칼날 판정 반지름(칸, 바퀴 가운데)")]
    [Min(.1f)] public float hitRadius = 1.2f;
    public WeaponBaseSO.DamageInfo damage = new() { damage = 20f };
    [Tooltip("착지 뒤 흔들림 각도(도)")]
    [Min(0f)] public float landingSettleDegrees = 6f;

    [Header("Feedback")]
    [Tooltip("파고드는 동안 표면에서 반복 재생(흙·불꽃)")]
    public FeedbackDataSO digFeedback;
    [Min(.02f)] public float digInterval = .08f;
    [Tooltip("땅속 이동 중 표면에서 반복 재생(Pioneer 모래 물결 + Driller 흙 튐 — 땅속 자리 표시 대신)")]
    public FeedbackDataSO trailFeedback;
    [Min(.02f)] public float trailInterval = .11f;
    [Tooltip("칼날이 표면 밖으로 나올 때")]
    public FeedbackDataSO peekFeedback;
    [Tooltip("예고 동안 표면에서 반복 재생(Pioneer 모래 줄기 — 솟을 자리 표시 대신)")]
    public FeedbackDataSO warnFeedback;
    [Min(.02f)] public float warnInterval = .15f;
    [Tooltip("표면을 뚫고 튀어나올 때")]
    public FeedbackDataSO eruptFeedback;
    public FeedbackDataSO hitFeedback;
    public FeedbackDataSO landFeedback;

    [Header("Sound")]
    [Tooltip("땅속 이동 동안 반복 재생하는 소리")]
    public SoundOptions undergroundLoop;
    [Min(0f)] public float undergroundLoopFade = .12f;
}
