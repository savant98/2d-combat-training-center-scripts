using UnityEngine;

// Fencer 빠르게 근접: 칼끝을 앞으로 겨눈 채 추진기를 뒤로 뿜으며 플레이어 앞까지 빠르게 미끄러져 들어간다(조합의 연결 동작).
// 이동 거리 = 플레이어까지 거리 − stopDistance를 maxDistance로 제한하고, 벽·발판 끝 앞에서 멈춘다. 공격 판정은 없다.
[CreateAssetMenu(menuName = "Enemy/Ability Data/Fencer Dash In")]
public class FencerDashInDataSO : EnemyAbilityDataSO
{
    [Header("Pose")]
    [Tooltip("다가가는 동안 큰 검 각도(도). 칼끝을 앞-위로 겨눠 다음 베기에 바로 잇는다.")]
    public float bladeAngle = -55f;
    [Tooltip("다가가는 동안 작은 검 공전 속도(도/초)입니다.")]
    public float orbitSpeed = 420f;
    [Tooltip("다가갈 때 칼끝이 앞으로 숙여지는 기울기(도, 음수 = 앞)입니다.")]
    public float leanDegrees = -10f;

    [Header("Dash (Execute)")]
    [Tooltip("플레이어 앞 이 거리(칸)에서 멈춥니다.")]
    [Min(0f)] public float stopDistance = 2.4f;
    [Tooltip("한 번에 다가가는 최대 거리(칸)입니다(예전 접근 3.4칸의 1.5배).")]
    [Min(0f)] public float maxDistance = 5.1f;
    [Tooltip("이보다 가까우면 움직이지 않고 자세만 잡습니다(칸).")]
    [Min(0f)] public float minDistance = .3f;
    [Tooltip("플레이어가 이 수평 거리(칸) 안에 있으면 다가가지 않고 곧바로 조합의 다음 단계로 넘깁니다(헤비 펜서 5차 — 2연타 궤적 사거리). 0이면 끕니다(펜서·스카이 펜서).")]
    [Min(0f)] public float skipWithinDistance;
    [Tooltip("평균 속도(칸/초)입니다. 처음 빠르고 끝에서 느려집니다(ease-out). 실행 시간은 거리 ÷ 평균 속도이고 최소 minTime입니다.")]
    [Min(1f)] public float averageSpeed = 17f;
    [Min(.05f)] public float minTime = .16f;
    [Tooltip("벽 앞에 남기는 여유(칸)입니다.")]
    [Min(0f)] public float wallMargin = .1f;
    [Tooltip("경로의 바닥을 확인하는 간격(칸)입니다.")]
    [Min(.1f)] public float floorProbeStep = .4f;
    [Min(0f)] public float ledgeLookAhead = .1f;
    [Min(.05f)] public float ledgeCheckDepth = .5f;

    [Header("Feedback")]
    [Tooltip("다가가기 시작할 때 코어에서 재생합니다(뒤쪽 추진 분사).")]
    public FeedbackDataSO burstFeedback;
}
