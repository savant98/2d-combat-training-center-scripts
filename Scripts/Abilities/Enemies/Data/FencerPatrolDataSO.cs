using UnityEngine;

// Fencer(펜서) 순찰: GroundPatrolDataSO(생성 자리 둘레를 걷는 순찰)에 '플레이어 거리 유지'를 더한다(2026-12-03 사용자 요청).
// 감지한 전투 중에는 전투 규칙(FencerEngagementRuleSO)이 조합을 마친 뒤 순찰을 거리 유지로 돌린다. Drone·Sniper처럼 플레이어와
// 일정 거리를 두되, 지상 적이라 x축(수평 거리)만 본다. 움직일 쪽에 벽이 있거나 발판 끝이면 그쪽으로 움직이지 않는다(떨어지지 않는다).
[CreateAssetMenu(menuName = "Enemy/Ability Data/Fencer Patrol")]
public class FencerPatrolDataSO : GroundPatrolDataSO
{
    [Header("Keep Distance (Player Detected)")]
    [Tooltip("거리 유지 중 플레이어와의 수평 거리를 이 구간(칸) 안에 둡니다. 방향 선택을 켜면 최소값은 접근을 멈출 거리, 최대값은 후퇴를 멈출 거리입니다.")]
    [Min(0f)] public float holdMinDistance = 5.5f;
    [Min(0f)] public float holdMaxDistance = 6.2f;
    [Tooltip("구간보다 멀 때 다가가는 속도(칸/초)입니다.")]
    [Min(0f)] public float holdApproachSpeed = 6.8f;
    [Tooltip("구간보다 가까울 때 물러나는 속도(칸/초)입니다.")]
    [Min(0f)] public float holdRetreatSpeed = 5.6f;
    [Tooltip("거리 유지 중 속도를 바꾸는 가속도(칸/초²)입니다. 최고 속도에서 멈추는 거리(속도² ÷ (2 × 가속도))가 유지 구간 폭보다 짧아야 구간 안에서 멈춥니다.")]
    [Min(.1f)] public float holdAcceleration = 36f;
    [Tooltip("거리 유지 시간(초) 범위(x 최소, y 최대)입니다. 이 시간이 지나면 전투 규칙이 거리에 맞는 조합을 고릅니다(쓸 조합이 없으면 계속 유지합니다). " +
             "방향 선택을 켜면 유지 시간 동안 고른 이동을 수행한 뒤 조합으로 넘어갑니다.")]
    public Vector2 holdDuration = new(1.6f, 2.88f);
    [Tooltip("움직일 쪽 몸 앞 끝에서 이 거리(칸) 안에 벽이 있으면 그쪽으로 움직이지 않습니다(모터 광선). 발판 끝은 위 Ledge 설정(ledgeLookAhead·ledgeCheckDepth)으로 봅니다.")]
    [Min(0f)] public float wallCheckDistance = .15f;
    [Tooltip("구간 안에서 멈춰 있을 수 있는 최대 시간(초)입니다. 0이면 끕니다(구간 안에서는 멈춰 기다립니다). 0보다 크면 이 시간이 지날 때 구간의 반대쪽 끝으로 " +
             "자리를 옮겨(가까운 쪽이면 물러나고 먼 쪽이면 다가감) 멈춰 선 채 관망하지 않습니다. 감속·재출발 시간이 더해지므로 원하는 정지 상한보다 짧게 둡니다.")]
    [Min(0f)] public float holdMaxIdleTime;
    [Tooltip("구간 안에서 자리를 옮기는 속도(칸/초)입니다. 0이면 다가갈 때 holdApproachSpeed, 물러날 때 holdRetreatSpeed를 씁니다.")]
    [Min(0f)] public float holdShiftSpeed;

    [Tooltip("패턴 사이의 순찰에서 접근 또는 후퇴를 한 번 고릅니다. 목표 거리나 지형에 닿으면 그 방향의 이동을 멈춥니다.")]
    public bool chooseHoldDirection;
    [Tooltip("접근과 후퇴가 모두 가능할 때 접근을 고를 확률입니다.")]
    [Range(0f, 1f)] public float holdApproachChance = .5f;
}
