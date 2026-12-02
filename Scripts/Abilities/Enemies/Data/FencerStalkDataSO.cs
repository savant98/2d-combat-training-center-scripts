using UnityEngine;

// Fencer 간 보기: 플레이어를 바라보며 일정 거리(유지 구간)를 두고 펜싱 스텝으로 들어갔다 빠졌다 한다.
// 정해진 시간이 지나면 끝나고, 다음 선택에서 FencerEngagementRuleSO가 거리에 따라 2연타·돌진 찌르기·간 보기를 고른다.
// 실행 중에는 같은 규칙이 너무 가까우면 백스텝, 너무 멀면 돌진 찌르기로 자리를 넘기게 한다.
[CreateAssetMenu(menuName = "Enemy/Ability Data/Fencer Stalk")]
public class FencerStalkDataSO : EnemyAbilityDataSO
{
    [Header("Guard")]
    [Tooltip("겨눔 자세의 큰 검 각도(도). 0 = 칼끝 위, -90 = 칼끝 정면입니다.")]
    public float guardAngle = -28f;
    [Tooltip("겨눈 칼끝이 작게 흔들리는 각도(도)와 주기(초)입니다.")]
    [Min(0f)] public float guardWobbleDegrees = 5f;
    [Min(.1f)] public float guardWobblePeriod = 1.1f;
    [Tooltip("간 보기 동안 작은 검 공전 속도(도/초)입니다.")]
    public float combatOrbitSpeed = 150f;

    [Header("Distance")]
    [Tooltip("플레이어와의 수평 거리를 이 구간(칸) 안에 둡니다.")]
    [Min(0f)] public float holdMinDistance = 3.4f;
    [Min(0f)] public float holdMaxDistance = 5f;
    [Tooltip("구간보다 멀 때 다가가는 속도(칸/초)입니다.")]
    [Min(0f)] public float approachSpeed = 3.4f;
    [Tooltip("구간보다 가까울 때 물러나는 속도(칸/초)입니다.")]
    [Min(0f)] public float retreatSpeed = 2.8f;
    [Min(.1f)] public float acceleration = 18f;

    [Header("Fencing Step")]
    [Tooltip("구간 안에서 전진·후진 스텝을 번갈아 밟는 주기(초)와 한 스텝의 길이(초), 속도(칸/초)입니다.")]
    [Min(.1f)] public float stepPeriod = .8f;
    [Min(.05f)] public float stepActiveTime = .28f;
    [Min(0f)] public float stepSpeed = 2.2f;

    [Header("Duration")]
    [Tooltip("간 보기 시간(초)은 이 범위에서 고릅니다.")]
    [Min(.1f)] public float minDuration = 1f;
    [Min(.1f)] public float maxDuration = 1.8f;
    [Tooltip("백스텝·돌진 찌르기로 넘길지 확인하는 간격(초). 0이면 매 프레임 확인합니다.")]
    [Min(0f)] public float yieldCheckInterval = .1f;

    [Header("Ledge")]
    [Min(0f)] public float ledgeLookAhead = .1f;
    [Min(.05f)] public float ledgeCheckDepth = .5f;
    [Tooltip("움직일 쪽 몸 앞 끝에서 이 거리(칸) 안에 벽이 있으면 그쪽으로 움직이지 않습니다(모터 광선).")]
    [Min(0f)] public float wallCheckDistance = .15f;

    [Header("Feedback")]
    [Tooltip("순찰에서 전투로 들어갈 때(작은 검이 빨라지며 태세를 잡을 때) 한 번 재생합니다.")]
    public FeedbackDataSO stanceFeedback;
}
