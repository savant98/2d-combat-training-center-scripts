using UnityEngine;

// 굴착 휠 도약 강습 값(2026-12-19 광산 새 적). 패턴: BurrowWheelLeapAbility.
// 이어지지 않은 다른 높이 발판의 Player에게 칼날을 펴고 뛰어 내리찍는다(3차 검수: 먼 발판도 발판 도약 대신 이 패턴으로 건너간다).
// 경로는 발판 도약과 같은 EnemyPlatformJumpPlanner(모터 몸 쓸기)로 재고, 탄도 궤적(가로 등속 + 중력 포물선)만 쓴다.
[CreateAssetMenu(menuName = "Enemy/Ability Data/Burrow Wheel Leap")]
public class BurrowWheelLeapDataSO : EnemyAbilityDataSO
{
    [Header("Path")]
    [Tooltip("다른 발판으로 보는 최소 높이 차(칸)")]
    [Min(0f)] public float minHeightDifference = .75f;
    [Min(0f)] public float maxRise = 4.5f;
    [Min(0f)] public float maxDrop = 6f;
    [Tooltip("강습할 가로 거리(칸)")]
    [Min(0f)] public float maxDistance = 10f;
    [Tooltip("최대 가로 속도(칸/초). 먼 발판은 꼭대기를 올려 더 오래 날아 이 속도 안에 든다.")]
    [Min(.1f)] public float horizontalSpeed = 12f;
    [Tooltip("궤적 꼭대기가 착지점보다 높은 여유(칸)")]
    [Min(0f)] public float apexClearance = 1.3f;
    [Tooltip("먼 발판·발판 모서리를 넘기려 꼭대기를 더 올릴 수 있는 높이(칸)")]
    [Min(0f)] public float maxExtraApex = 2.5f;
    [Tooltip("꼭대기를 올려 다시 확인하는 간격(칸)")]
    [Min(.1f)] public float apexStep = .5f;

    [Header("Windup")]
    [Tooltip("웅크리며 감는 회전(도/초, 뒤로)")]
    [Min(0f)] public float coilSpin = 700f;

    [Header("Strike")]
    [Tooltip("날아가는 동안 회전(도/초)")]
    [Min(0f)] public float airSpin = 1500f;
    [Min(.1f)] public float hitRadius = 1.2f;
    public WeaponBaseSO.DamageInfo damage = new() { damage = 20f };
    [Tooltip("착지 뒤 흔들림 각도(도)")]
    [Min(0f)] public float landingSettleDegrees = 6f;

    [Header("Feedback")]
    public FeedbackDataSO launchFeedback;
    public FeedbackDataSO hitFeedback;
    public FeedbackDataSO landFeedback;

    public EnemyPlatformJumpLimits Limits => new(minHeightDifference, maxRise, maxDrop, maxDistance, horizontalSpeed, apexClearance, 0f,
        ballistic: true, maxExtraApex: maxExtraApex, apexStep: apexStep);
}
