using UnityEngine;

// 쇄석 크러셔 후진 돌진 값(3차 검수 — 배기 분출을 대신해 뒤에 붙은 Player를 돌아서지 않고 들이받는다). 패턴: RockCrusherReverseChargeAbility.
// 돌진 공통 값(속도·거리·피해·소리)은 RockCrusherChargeDataSO.
[CreateAssetMenu(menuName = "Enemy/Ability Data/Rock Crusher Reverse Charge")]
public class RockCrusherReverseChargeDataSO : RockCrusherChargeDataSO
{
    [Header("Range")]
    [Tooltip("시작할 수 있는 뒤쪽 Player 가로 거리(칸, 차체 가운데 기준) — 최소는 뒤 판정 상자 앞끝보다 멀어야 맞는다")]
    [Min(0f)] public float minBehindDistance = 2.3f;
    [Min(0f)] public float maxBehindDistance = 7.5f;
    [Tooltip("시작할 수 있는 Player 높이 차(칸)")]
    [Min(0f)] public float maxHeight = 1.6f;

    [Header("Windup (예고)")]
    [Tooltip("준비 앞부분에 앞으로 살짝 밀리는 속도(칸/초) — 무게를 실었다가 뒤로 튀어 나간다")]
    [Min(0f)] public float creepSpeed = .8f;
    [Range(0f, 1f)] public float creepPortion = .4f;
    [Tooltip("준비 끝 나팔 발광 세기(0~1, 깜빡임이 더해진다)")]
    [Range(0f, 1f)] public float exhaustGlow = .25f;
    [Tooltip("준비 동안 굴뚝·나팔 연기 간격(초)")]
    [Min(.02f)] public float puffInterval = .12f;

    [Header("Hit")]
    [Tooltip("판정(차체 기준 뒤 x 범위·높이 범위, 칸 — x는 음수 쪽)")]
    public Vector2 hitX = new(-3.1f, -2.2f);
    public Vector2 hitY = new(0f, 2.4f);

    [Header("Windup Feedback")]
    [Tooltip("준비 동안 굴뚝·나팔에서 puffInterval마다")]
    public FeedbackDataSO puffFeedback;
}
