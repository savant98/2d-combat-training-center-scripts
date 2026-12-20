using UnityEngine;

// 쇄석 크러셔 배토판 밀어붙이기 값(2026-12-19 광산 새 적, 3차 검수 드릴 접기). 패턴: RockCrusherPlowChargeAbility. 돌진 공통 값은 RockCrusherChargeDataSO.
[CreateAssetMenu(menuName = "Enemy/Ability Data/Rock Crusher Plow Charge")]
public class RockCrusherPlowChargeDataSO : RockCrusherChargeDataSO
{
    [Header("Range")]
    public Vector2 startDistance = new(3.2f, 11f);
    [Tooltip("시작할 수 있는 Player 높이 차(칸)")]
    [Min(0f)] public float maxHeight = 1.6f;

    [Header("Windup")]
    [Tooltip("준비 앞부분에 물러나며 궤도를 박는 속도(칸/초)")]
    [Min(0f)] public float backUpSpeed = 1.4f;
    [Range(0f, 1f)] public float backUpPortion = .45f;
    [Tooltip("준비 중 드릴을 운반 자세(지붕 위로 뒤로 눕힘)로 접는 부분(준비 시간 비율)")]
    [Range(.05f, 1f)] public float foldPortion = .5f;

    [Header("Plow")]
    [Tooltip("배토판 판정(차체 기준 앞 x 범위·높이 범위, 칸)")]
    public Vector2 plowX = new(1.9f, 3.0f);
    public Vector2 plowY = new(0f, 2.3f);

    [Header("Recover")]
    [Tooltip("회수 중 드릴을 펴기 시작하는 때(회수 시간 비율) — 회수 끝에 정확히 쉬는 자세에 닿는다")]
    [Range(0f, .95f)] public float unfoldStart = .35f;
}
