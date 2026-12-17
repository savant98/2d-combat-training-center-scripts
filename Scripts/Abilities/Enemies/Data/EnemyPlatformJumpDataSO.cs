using UnityEngine;

// 지상 적 발판 도약(2026-12-18 광학병기훈련 새 적 — 사용자 요청 "Player가 위·아래 발판에 있고 점프 가능 거리면 점프로 따라잡기").
// 경로 판정은 HeavyFencer 발판 도약과 같은 EnemyPlatformJumpPlanner를 쓴다. 준비·비행·착지 자세는 Clip과 각 적의 Rig가 맡는다.
// 실행 시간(executeTime)은 비행 시간 상한이다(그보다 오래 걸리는 경로는 고르지 않는다).
[CreateAssetMenu(menuName = "Enemy/Ability Data/Platform Jump")]
public class EnemyPlatformJumpDataSO : EnemyAbilityDataSO
{
    [Header("Landing")]
    [Tooltip("출발 발밑과 Player가 딛고 있는 발판의 높이 차이가 이 값(칸) 이상일 때만 뜁니다.")]
    [Min(.1f)] public float minHeightDifference = .75f;
    [Tooltip("올라갈 수 있는 최대 높이(칸)와 내려갈 수 있는 최대 높이(칸)입니다.")]
    [Min(0f)] public float maxRise = 4f;
    [Min(0f)] public float maxDrop = 6f;
    [Tooltip("도약의 최대 가로 거리(칸)와 공중 가로 속도(칸/초)입니다.")]
    [Min(.1f)] public float maxDistance = 8f;
    [Min(.1f)] public float horizontalSpeed = 11f;
    [Tooltip("높은 쪽 발판 위로 발이 더 뜨는 높이(칸)와, 가능한 경우 Player 앞에서 멈추는 거리(칸)입니다.")]
    [Min(.1f)] public float apexClearance = 1.2f;
    [Min(0f)] public float landingOffset = 3f;

    public EnemyPlatformJumpLimits Limits => new(minHeightDifference, maxRise, maxDrop, maxDistance, horizontalSpeed, apexClearance, landingOffset);
}
