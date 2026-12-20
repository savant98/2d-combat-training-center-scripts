using UnityEngine;

// 굴착 휠 칼날 돌진 값(2026-12-19 광산 새 적). 패턴: BurrowWheelChargeAbility.
[CreateAssetMenu(menuName = "Enemy/Ability Data/Burrow Wheel Charge")]
public class BurrowWheelChargeDataSO : EnemyAbilityDataSO
{
    [Header("Range")]
    [Tooltip("시작할 수 있는 Player 가로 거리(칸, 최소~최대)")]
    public Vector2 startDistance = new(2.5f, 10f);
    [Tooltip("시작할 수 있는 Player 높이 차(칸, 바퀴 가운데 기준)")]
    [Min(0f)] public float maxHeight = 1.6f;

    [Header("Windup")]
    [Tooltip("준비 동안 제자리에서 헛도는 최고 회전(도/초, 앞으로 구르는 방향)")]
    [Min(0f)] public float revSpin = 1500f;
    [Tooltip("준비 앞부분 뒤로 감기(도/초)")]
    [Min(0f)] public float backSpin = 420f;
    [Range(0f, 1f)] public float backSpinPortion = .3f;
    [Tooltip("헛돌며 뒤로 튀기는 자갈 간격(초)")]
    [Min(.02f)] public float gravelInterval = .07f;

    [Header("Charge")]
    [Min(1f)] public float chargeSpeed = 17f;
    [Tooltip("최고 속도까지(초)")]
    [Min(.01f)] public float accelerationTime = .12f;
    [Tooltip("가장 멀리 가는 거리(칸)")]
    [Min(1f)] public float maxDistance = 12f;
    [Tooltip("Player를 이만큼(칸) 지나치면 멈춘다(놓쳤을 때)")]
    [Min(0f)] public float overshoot = 2.5f;
    [Tooltip("칼날 판정 반지름(칸, 바퀴 가운데)")]
    [Min(.1f)] public float hitRadius = 1.2f;
    public WeaponBaseSO.DamageInfo damage = new() { damage = 20f };
    [Tooltip("벽에 부딪히면 튕겨 나오는 속도(칸/초)")]
    [Min(0f)] public float wallBounce = 4f;
    [Tooltip("구르는 동안 바닥 불꽃 간격(초)")]
    [Min(.02f)] public float skidInterval = .05f;

    [Header("Feedback")]
    public FeedbackDataSO gravelFeedback;
    public FeedbackDataSO launchFeedback;
    public FeedbackDataSO skidFeedback;
    public FeedbackDataSO hitFeedback;
    public FeedbackDataSO wallFeedback;
}
