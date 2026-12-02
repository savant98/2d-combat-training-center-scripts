using UnityEngine;

// SkyFencer 빠르게 근접(조합의 연결 동작): 칼을 뒤 아래로 늘어뜨린 돌격 자세로 몸을 숙이고 로터를 세게 돌리며 플레이어 앞 위 자리까지 날아든다.
// 경로는 준비 시작에 정한 그 자리까지의 직선을 maxDistance로 자르고 몸 쓸기(CastBody)로 지형 앞까지 줄인다. 공격 판정은 없다(다음 단계 — 보통 2연타 — 가 공격한다).
// 다음 2연타는 높이를 바꾸지 않으므로(2026-12-02) 여기서 정한 높이가 베는 높이다 — 도착 자리를 바닥 위 floorClearance까지 띄워 내려베는 칼끝이 바닥을 뚫지 않게 한다.
[CreateAssetMenu(menuName = "Enemy/Ability Data/Sky Fencer Dash In")]
public class SkyFencerDashInDataSO : EnemyAbilityDataSO
{
    [Header("Pose")]
    [Tooltip("날아드는 동안 큰 검 각도(도). 150 = 칼끝이 뒤 아래로 늘어진 돌격 자세입니다.")]
    public float bladeAngle = 150f;
    [Tooltip("날아드는 동안 작은 검 공전 속도(도/초)입니다.")]
    public float orbitSpeed = 420f;
    [Tooltip("날아들 때 몸을 숙이는 기울기(도, 음수 = 앞)입니다. 이동 속도 기울기에 더해집니다.")]
    public float leanDegrees = -12f;

    [Header("Flight (Execute)")]
    [Tooltip("목표 자리: 플레이어 앞 stopDistance(수평, 칸)·플레이어 위 approachHeight(칸)입니다. 준비를 시작할 때 정하고 날아드는 동안 바꾸지 않습니다.")]
    [Min(0f)] public float stopDistance = 2.2f;
    public float approachHeight = 1.3f;
    [Tooltip("도착 자리에서 몸(Transform)과 그 아래 바닥 사이에 남길 최소 높이(칸)입니다. 다음 2연타가 높이를 바꾸지 않으므로, 앞 아래로 내려베는 큰 검 칼끝이 바닥을 뚫지 않게 여기서 띄웁니다. 0이면 보지 않습니다.")]
    [Min(0f)] public float floorClearance = 2.1f;
    [Tooltip("한 번에 날아드는 최대 거리(칸)입니다.")]
    [Min(0f)] public float maxDistance = 6.5f;
    [Tooltip("이보다 가까우면 움직이지 않고 자세만 잡습니다(칸).")]
    [Min(0f)] public float minDistance = .3f;
    [Tooltip("평균 속도(칸/초)입니다. 처음 빠르고 끝에서 느려지며(ease-out), 실행 시간은 거리 ÷ 평균 속도이고 최소 minTime입니다.")]
    [Min(1f)] public float averageSpeed = 15f;
    [Min(.05f)] public float minTime = .16f;
    [Tooltip("지형 앞에 남기는 여유(칸)입니다.")]
    [Min(0f)] public float wallMargin = .1f;

    [Header("Feedback")]
    [Tooltip("날아들기 시작할 때 코어에서 재생합니다(뒤쪽 추진 분사).")]
    public FeedbackDataSO burstFeedback;
}
