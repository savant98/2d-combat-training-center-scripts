using UnityEngine;

// SkyFencer 공중 백스텝: 플레이어가 너무 붙으면 칼끝을 앞으로 겨눈 채 로터를 세게 돌리며 뒤 위(riseAngle)로 빠르게 물러나 거리를 벌린다.
// 기수를 들어 뒤로 젖힌다. 위가 막혀 많이 짧아지면 수평으로 물러난다. 공격 판정은 없다.
[CreateAssetMenu(menuName = "Enemy/Ability Data/Sky Fencer Backstep")]
public class SkyFencerBackstepDataSO : EnemyAbilityDataSO
{
    [Header("Pose")]
    [Tooltip("물러나는 동안 큰 검 각도(도)입니다. 칼끝을 앞으로 겨눠 막는 자세입니다.")]
    public float guardAngle = -70f;
    [Tooltip("물러날 때 기수를 드는 기울기(도, + = 뒤로 젖힘)입니다.")]
    public float leanDegrees = 14f;

    [Header("Retreat (Execute)")]
    [Tooltip("물러나는 거리(칸)입니다. 실행 시간 동안 처음 빠르고 끝에서 느려지게(ease-out) 움직입니다.")]
    [Min(0f)] public float distance = 4.5f;
    [Tooltip("물러나는 방향의 높이각(도, 수평 기준 위 +)입니다.")]
    [Range(0f, 80f)] public float riseAngle = 35f;
    [Tooltip("대각선 경로가 이 비율보다 짧아지면(천장) 수평 경로와 비교해 더 긴 쪽으로 물러납니다.")]
    [Range(0f, 1f)] public float flatFallbackRatio = .6f;
    [Tooltip("지형 앞에 남기는 여유(칸)입니다.")]
    [Min(0f)] public float wallMargin = .1f;

    [Header("Feedback")]
    [Tooltip("물러나기 시작할 때 코어에서 재생합니다(앞쪽으로 내뿜는 역추진).")]
    public FeedbackDataSO burstFeedback;
}
