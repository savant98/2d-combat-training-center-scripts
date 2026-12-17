using UnityEngine;

// 집광 드론 X자 교차 사격(2026-12-18 사용자 변경 — Bomber와 같던 집광 초점을 대체).
// 사거리 안의 Player에게 두 렌즈에서 한 발씩, 바깥으로 휘었다가 쏜 순간의 Player 자리에서 엇갈리는 에너지탄을 쏜다.
// 탄·사거리·사격선·반동 값은 Drone 사격(FlyingShootDataSO)과 같은 칸을 쓴다.
// 2026-12-18 검수 지시 2차: 탄이 본체 아래 렌즈에서 나가므로 바로 아래 기준 40도 안에서만 쏜다(aimAxis = Down, maxAimAngle 40 — Drone 옆 각도 조건을 아래로 돌린 것).
// 2026-12-18 검수 지시 3차: 탄은 직접 맞지 않고, 교차점에 폭발 반경 예고 → 두 탄이 교차점에 닿으면 작은 레이저 폭발(Blast).
// 2026-12-18 검수 지시 4차: 폭발 크기 2배(반경 0.45 → 0.9), 예고 원 위에 십자 조준선(blastReticlePrefab).
[CreateAssetMenu(menuName = "Enemy/Ability Data/Focus Drone Cross Fire")]
public class FocusDroneCrossFireDataSO : FlyingShootDataSO
{
    [Header("Cross")]
    [Tooltip("두 탄이 교차점에서 엇갈리는 각도(도)입니다. 90이면 X자로 직각으로 엇갈립니다.")]
    [Range(20f, 160f)] public float crossAngle = 90f;
    [Tooltip("조절점이 교차점에서 뒤로 물러난 거리(교차점까지 거리 대비 비율)입니다. 클수록 바깥으로 크게 휩니다.")]
    [Range(.2f, 1.2f)] public float bendRatio = .7f;
    [Tooltip("교차점까지의 최소 거리(칸)입니다. Player가 이보다 가까우면 교차점을 이 거리까지 민다(휘어질 틈을 남김).")]
    [Min(.5f)] public float minCrossDistance = 2.5f;

    [Header("Blast")]
    [Tooltip("교차점 레이저 폭발 반경(칸)입니다. 탄에는 피격 판정이 없고, 두 탄이 교차점에 닿는 순간 이 반경 안의 대상만 맞습니다(피해 = damageInfo). 기본 0.9 = 3차 0.45(레이저 탄 길이 0.59칸의 1.5배 지름)의 2배.")]
    [Min(0f)] public float blastRadius = .9f;
    [Tooltip("쏠 때 교차점에 띄우는 폭발 반경 예고(Constructor 폭발 범위 표시를 재사용)입니다. 두 탄이 닿을 때까지 깜빡이고, 폭발하면 실제 반경을 잠깐 보여 줍니다.")]
    public ConstructorExplosionRange blastWarningPrefab;
    [Tooltip("예고 원 위에 함께 띄우는 십자 조준선입니다. 기울고 벌어진 채 나타나 조여 들며 잠근 뒤, 폭발·취소 때 함께 사라집니다.")]
    public FocusDroneBlastReticle blastReticlePrefab;
    [Tooltip("교차점 레이저 폭발 효과·소리입니다.")]
    public FeedbackDataSO blastFeedback;

    [Header("Windup")]
    [Tooltip("준비 중 로터 회전 배율과 떠 있는 흔들림 배율(조준이 단단해 보이게)입니다.")]
    [Min(0f)] public float windupSpinBoost = 1.7f;
    [Range(0f, 1f)] public float windupBobScale = .3f;
}
