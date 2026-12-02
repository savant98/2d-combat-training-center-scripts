using UnityEngine;

// SkyFencer 비행 순찰: 생성 자리 둘레의 순찰 영역 안에서 점을 골라 날아다닌다(속도·가속·흔들림·분리·회피는 FlyingAbilityDataSO).
// 스스로 끝나지 않고, 실행 중 감지 규칙(FencerEngagementRuleSO — 무리 감지)이 플레이어를 감지하면 간 보기로 자리를 넘긴다.
[CreateAssetMenu(menuName = "Enemy/Ability Data/Sky Fencer Patrol")]
public class SkyFencerPatrolDataSO : FlyingAbilityDataSO
{
    [Header("Patrol Area")]
    [Tooltip("생성 자리 기준 순찰 영역의 가로·세로 반지름(칸)입니다.")]
    public Vector2 patrolRadius = new(3.2f, 1.3f);
    [Tooltip("다음 순찰 점을 고르는 간격(초) 범위입니다. 점에 닿으면 다음 점을 고를 때까지 그 자리에서 맴돕니다.")]
    public Vector2 pointInterval = new(1.6f, 3f);
    [Tooltip("이 속도(칸/초)보다 빠르게 좌우로 움직일 때만 진행 방향을 바라봅니다.")]
    [Min(0f)] public float faceSpeed = .25f;
    [Tooltip("순찰 점의 바닥 위 최소 높이(칸, 적 Transform ~ 아래 지형)입니다. 기본 자세로 늘어뜨린 큰 검이 몸(이동 상자)보다 약 1.1칸 아래까지 내려오므로, " +
             "바닥 가까이 고른 점을 이 높이까지 띄워 칼끝이 바닥에 끌리지 않게 합니다(위 지형 앞에서는 몸 여유만큼만 띄웁니다). 0이면 보지 않습니다.")]
    [Min(0f)] public float minFloorHeight = 2.2f;

    [Header("Yield")]
    [Tooltip("감지 규칙에 자리를 넘길지 확인하는 간격(초). 0이면 매 프레임 확인합니다.")]
    [Min(0f)] public float yieldCheckInterval = .1f;
}
