using UnityEngine;

// Fencer 백스텝: 플레이어가 너무 붙으면 검을 앞으로 겨눈 채 역추진으로 빠르게 뒤로 미끄러져 거리를 벌린다.
// 뒤쪽 바닥이 끊기거나 벽이 있으면 그 앞에서 멈춘다. 공격 판정은 없다.
[CreateAssetMenu(menuName = "Enemy/Ability Data/Fencer Backstep")]
public class FencerBackstepDataSO : EnemyAbilityDataSO
{
    [Header("Pose")]
    [Tooltip("물러나는 동안 큰 검 각도(도)입니다. 칼끝을 앞으로 겨눠 막는 자세입니다.")]
    public float guardAngle = -40f;
    [Tooltip("물러날 때 칼끝이 뒤로 젖혀지는 기울기(도)입니다.")]
    public float leanDegrees = 10f;

    [Header("Retreat (Execute)")]
    [Tooltip("물러나는 거리(칸, 예전 3칸의 1.5배)입니다. 실행 시간 동안 처음 빠르고 끝에서 느려지게(ease-out) 움직입니다.")]
    [Min(0f)] public float distance = 4.5f;
    [Tooltip("벽 앞에 남기는 여유(칸)입니다.")]
    [Min(0f)] public float wallMargin = .1f;
    [Tooltip("경로의 바닥을 확인하는 간격(칸)입니다.")]
    [Min(.1f)] public float floorProbeStep = .4f;
    [Min(0f)] public float ledgeLookAhead = .1f;
    [Min(.05f)] public float ledgeCheckDepth = .5f;

    [Header("Feedback")]
    [Tooltip("물러나기 시작할 때 코어에서 재생합니다(앞쪽으로 내뿜는 역추진).")]
    public FeedbackDataSO burstFeedback;
}
