using UnityEngine;

// SkyFencer 간 보기(공중 대치): 플레이어 옆 위의 유지 자리에서 칼끝을 아래로 겨누고 맴돈다. 공중 스텝으로 파고들었다(가까이·낮게)
// 물러났다(멀리·높게) 한다. 정해진 시간이 지나면 끝나고 FencerEngagementRuleSO가 거리에 맞는 조합을 고른다.
// 실행 중에는 같은 규칙이 너무 가깝거나 멀면 조합으로 자리를 넘기게 한다.
[CreateAssetMenu(menuName = "Enemy/Ability Data/Sky Fencer Stalk")]
public class SkyFencerStalkDataSO : FlyingAbilityDataSO
{
    [Header("Guard")]
    [Tooltip("겨눔 자세의 큰 검 각도(도). -90 = 칼끝 정면, -180 = 칼끝 아래입니다. 비행형은 아래의 플레이어를 겨눕니다.")]
    public float guardAngle = -125f;
    [Tooltip("겨눈 칼끝이 작게 흔들리는 각도(도)와 주기(초)입니다.")]
    [Min(0f)] public float guardWobbleDegrees = 6f;
    [Min(.1f)] public float guardWobblePeriod = 1.1f;
    [Tooltip("대치 중 몸을 숙이는 기울기(도, 음수 = 앞으로 숙임)입니다. 이동 속도 기울기에 더해집니다.")]
    public float guardLean = -4f;
    [Tooltip("간 보기 동안 작은 검 공전 속도(도/초)입니다.")]
    public float combatOrbitSpeed = 160f;

    [Header("Hold Spot")]
    [Tooltip("플레이어와의 수평 거리(칸): 파고들 때 holdMinDistance, 물러날 때 holdMaxDistance로 갑니다.")]
    [Min(0f)] public float holdMinDistance = 3.4f;
    [Min(0f)] public float holdMaxDistance = 5.2f;
    [Tooltip("플레이어 위 유지 높이(칸)입니다(천장이 낮으면 줄입니다).")]
    [Min(0f)] public float hoverHeight = 2f;
    [Tooltip("파고들 때 유지 높이에서 내려가는 깊이(칸)입니다.")]
    [Min(0f)] public float stepDip = .5f;
    [Tooltip("파고들기·물러나기를 바꾸는 주기(초)입니다.")]
    [Min(.1f)] public float stepPeriod = .9f;
    [Tooltip("천장 아래 남기는 여유(칸)입니다.")]
    [Min(0f)] public float ceilingMargin = .4f;
    [Tooltip("지금 쪽의 공간(플레이어에서 수평, 칸)이 이보다 좁으면 반대쪽이 넓을 때 그쪽에서 대치합니다.")]
    [Min(0f)] public float minSideSpace = 2.2f;
    [Tooltip("유지 자리를 지형에 맞춰 다시 계산하는 간격(초)입니다.")]
    [Min(.02f)] public float refitInterval = .15f;

    [Header("Duration")]
    [Tooltip("간 보기 시간(초)은 이 범위에서 고릅니다.")]
    [Min(.1f)] public float minDuration = 1f;
    [Min(.1f)] public float maxDuration = 1.8f;
    [Tooltip("조합으로 넘길지 확인하는 간격(초). 0이면 매 프레임 확인합니다.")]
    [Min(0f)] public float yieldCheckInterval = .1f;

    [Header("Feedback")]
    [Tooltip("순찰에서 전투로 들어갈 때(작은 검이 빨라지며 태세를 잡을 때) 한 번 재생합니다.")]
    public FeedbackDataSO stanceFeedback;
}
