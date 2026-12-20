using UnityEngine;

// 쇄석 크러셔 무한궤도 돌진 공통 값(3차 검수 — 배토판 밀어붙이기·후진 돌진). 패턴: RockCrusherChargeAbility.
public abstract class RockCrusherChargeDataSO : EnemyAbilityDataSO
{
    [Header("Charge")]
    [Min(1f)] public float chargeSpeed = 12f;
    [Tooltip("최고 속도까지(초)")]
    [Min(.01f)] public float accelerationTime = .14f;
    [Tooltip("가장 멀리 가는 거리(칸)")]
    [Min(1f)] public float maxDistance = 13f;
    [Tooltip("시작 때 Player 자리를 이만큼(칸) 지나치면 멈춘다(놓쳤을 때)")]
    [Min(0f)] public float overshoot = 2f;
    public WeaponBaseSO.DamageInfo damage = new() { damage = 26f };
    [Tooltip("궤도 불꽃 간격(초)")]
    [Min(.02f)] public float skidInterval = .06f;

    [Header("Charge Feedback")]
    public FeedbackDataSO launchFeedback;
    public FeedbackDataSO skidFeedback;
    public FeedbackDataSO hitFeedback;
    public FeedbackDataSO wallFeedback;
}
