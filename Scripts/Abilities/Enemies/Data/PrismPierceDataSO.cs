using UnityEngine;
using UnityEngine.Serialization;

// 프리즘 송곳 돌진(2026-12-18 사용자 리메이크 — "Jumper처럼 포물선 말고, 공중에 직선으로 떠오른 뒤 0.5초간 회전하며 Player를 조준하고 송곳처럼 날아감").
// 준비 = 떠오름(riseTime) + 회전 조준(aimTime) — 2차: 떠오르기 시작부터 돈다. 실행 = 고정한 방향으로 곧게 돌진(지형·Player에 닿으면 폭발, 또는 최대 거리).
// 회수 = 박힘(Player면 튕김) → 튀어나와 바로 섬.
// windupTime은 riseTime + aimTime, executeTime은 돌진 시간 상한, recoverTime은 회수 최소 시간이다(생성 도구가 맞춘다).
[CreateAssetMenu(menuName = "Enemy/Ability Data/Prism Pierce")]
public class PrismPierceDataSO : EnemyAbilityDataSO
{
    [Header("Rise (Windup)")]
    [Tooltip("곧게 떠오르는 높이(칸)와 시간(초)입니다. 천장이 가까우면 그 아래(ceilingMargin)까지만 오릅니다.")]
    [Min(0f)] public float riseHeight = 2.4f;
    [Min(.05f)] public float riseTime = .35f;
    [Min(0f)] public float ceilingMargin = .3f;

    [Header("Aim (Windup)")]
    [Tooltip("떠오른 뒤 회전하며 Player를 조준하는 시간(초)입니다. 끝에 꼭짓점이 Player를 향합니다.")]
    [Min(.05f)] public float aimTime = .5f;
    [Tooltip("떠오르기 시작부터 조준 끝까지 도는 바퀴 수입니다(돌다가 Player 쪽에서 멈춤). 정수로 반올림해 씁니다.")]
    [Min(0f)] public float aimSpinTurns = 1f;
    [Tooltip("조준 끝에서 방향을 고정하는 시간(초)입니다. 이 동안은 Player가 움직여도 방향이 바뀌지 않습니다.")]
    [Min(0f)] public float aimLockTime = .1f;

    [Header("Pierce (Execute)")]
    [Tooltip("돌진 속도(칸/초)와 최대 거리(칸)입니다. 지형에 막히면 그 자리에 박힙니다.")]
    [Min(.1f)] public float pierceSpeed = 26f;
    [Min(.1f)] public float maxDistance = 15f;

    [Header("Impact (Recover)")]
    [Tooltip("켜면 돌진 중 몸통이 Player(또는 서버 코어)에 닿을 때도 폭발하고 멈춥니다(2026-12-18 — 지형에 박힐 때와 같은 폭발).")]
    public bool explodeOnTarget = true;
    [Tooltip("지형에 박힌 채 머무는 시간(초)입니다. Player에 부딪히면 머물지 않고 바로 튕겨 나옵니다.")]
    [Min(0f)] public float stuckTime = .28f;
    [Tooltip("박힌 곳에서 튀어나오는 위 속도(칸/초)와 바로 서는 회전 시간(초)입니다.")]
    [Min(0f)] public float popSpeed = 5f;
    [Min(.05f)] public float uprightTime = .32f;
    [Tooltip("Player에 부딪혔을 때 돌진 반대쪽으로 튕기는 수평 속도(칸/초)와 그 속도가 줄어드는 정도(칸/초²)입니다.")]
    [Min(0f)] public float reboundSpeed = 4f;
    [Min(0f)] public float reboundDrag = 10f;
    [Tooltip("폭발 위치: 몸 가운데에서 돌진 방향으로 이만큼(칸) 나간 곳입니다.")]
    public float explosionForward = .35f;

    [Header("Effects")]
    [Tooltip("떠오르기 시작할 때 몸 아래 변 가운데(바닥)에서 재생합니다.")]
    public FeedbackDataSO liftoffFeedback;
    [Tooltip("지형에 막히거나 Player에 부딪힐 때 몸 가운데에서 재생합니다(피해 없음 — 회수 자세가 돌아오는 동안 몸을 가린다). 최대 거리로 끝나면 재생하지 않습니다.")]
    [FormerlySerializedAs("impactFeedback")] public FeedbackDataSO explosionFeedback;
}
