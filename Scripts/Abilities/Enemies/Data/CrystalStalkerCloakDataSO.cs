using UnityEngine;

// 결정 잠행기 광학 위장 이동: 멈춰 흐려지고(준비) → 일렁이는 윤곽만 보이며 결정 창을 쓸 수 있는 자리(플레이어에서 preferredDistance)로
// 미끄러지고(실행, 맞지 않음) → 나타난다(회수). 나타난 뒤 플레이어가 창 사거리·높이 안이면 결정 창 발사를 바로 잇는다.
// (2026-12-18 사용자 변경 "잠행으로 가까이 붙는 게 아니라, 결정 창을 사용 가능한 위치로 가는 것")
[CreateAssetMenu(menuName = "Enemy/Ability Data/Crystal Stalker Cloak")]
public class CrystalStalkerCloakDataSO : EnemyAbilityDataSO
{
    [Header("Hide (Windup)")]
    [Tooltip("준비 시작 뒤 숨는(맞지 않게 되는) 시각(초)입니다. Clip이 이때까지 몸을 흐리게 만듭니다.")]
    [Min(0f)] public float hideTime = .27f;

    [Header("Reposition (Execute)")]
    [Tooltip("위장한 채 움직이는 최고 속도(칸/초)와 가속도(칸/초²)입니다.")]
    [Min(0f)] public float approachSpeed = 7.5f;
    [Min(.1f)] public float approachAcceleration = 30f;
    [Tooltip("가려는 자리: 플레이어에서 이 수평 거리(칸)만큼 떨어진 곳입니다(결정 창 사거리 안). 지금 있는 쪽을 먼저 고르고, 막혀 못 가면 반대쪽을 고릅니다.")]
    [Min(0f)] public float preferredDistance = 8f;
    [Tooltip("가려는 자리와 이 수평 거리(칸) 안이 되면 멈추고 나타납니다.")]
    [Min(.05f)] public float arriveTolerance = .6f;
    [Tooltip("위장한 채 움직이는 최대 시간(초)입니다.")]
    [Min(.05f)] public float maxTravelTime = 1.6f;
    [Tooltip("벽·발판 끝에 막혀 이 시간(초) 넘게 서 있으면 그 자리에서 나타납니다.")]
    [Min(0f)] public float blockedRevealTime = .12f;
    [Tooltip("벽(몸 앞 끝에서 거리)·발판 끝 확인 값입니다. 순찰과 같은 규칙으로 막힌 쪽으로 움직이지 않습니다.")]
    [Min(0f)] public float wallCheckDistance = .15f;
    [Min(0f)] public float ledgeLookAhead = .1f;
    [Min(0f)] public float ledgeCheckDepth = .5f;
    [Tooltip("자리를 고를 때 발판 끝을 확인하는 간격(칸)입니다.")]
    [Min(.05f)] public float floorProbeStep = .25f;

    [Header("Reveal (Recover)")]
    [Tooltip("회수 시작 뒤 다시 맞게 되는 시각(초)입니다. Clip이 이때쯤 몸을 다시 밝힙니다.")]
    [Min(0f)] public float revealHittableDelay = .12f;

    [Header("Follow-up")]
    [Tooltip("나타난 뒤 결정 창 발사를 잇는 플레이어 수평 거리(칸) 범위와 높이 차(플레이어 - 적, 칸) 범위입니다. 결정 창 규칙의 사거리와 맞춥니다.")]
    [Min(0f)] public float followupMinDistanceX = 4.5f;
    [Min(0f)] public float followupMaxDistanceX = 11f;
    public Vector2 followupDeltaY = new(-2f, 2.5f);
}
