using UnityEngine;

// 쇄석 크러셔 무한궤도 순찰·거리 유지 값(2026-12-19 광산 새 적). 패턴: RockCrusherPatrolAbility.
[CreateAssetMenu(menuName = "Enemy/Ability Data/Rock Crusher Patrol")]
public class RockCrusherPatrolDataSO : EnemyAbilityDataSO
{
    [Header("Crawl")]
    [Tooltip("무한궤도 전진 속도(칸/초)")]
    [Min(0f)] public float crawlSpeed = 2.6f;
    [Tooltip("후진 속도(칸/초) — Player가 너무 가까우면 물러난다")]
    [Min(0f)] public float reverseSpeed = 1.6f;
    [Tooltip("속도 변화(칸/초²)")]
    [Min(.1f)] public float acceleration = 7f;

    [Header("Engagement")]
    [Tooltip("Player를 알아채는 가로·세로 거리(칸)")]
    public Vector2 detectRange = new(18f, 7f);
    [Tooltip("이 가로 거리(칸) 안·밖으로 다가가고 물러난다(차체 가운데 → Player 가운데).")]
    public Vector2 keepDistance = new(5.2f, 7.6f);
    [Tooltip("Player가 뒤에 이만큼(초) 있으면 상부를 선회한다(뒤 공격 — 후진 돌진이 준비돼 시작할 수 있으면 돌아서지 않고 그것을 바로 쓴다).")]
    [Min(0f)] public float turnDelay = .55f;
    [Tooltip("순찰을 시작한 뒤 공격 후보를 고르기까지 기다리는 시간(초, 최소~최대)")]
    public Vector2 holdDuration = new(.9f, 1.5f);
    [Tooltip("공격 후보를 다시 평가하는 간격(초)")]
    [Min(0f)] public float candidateCheckInterval = .2f;

    [Header("Ledge")]
    [Tooltip("순찰 중 발판 끝에서 멈춘다(공격 패턴에는 적용하지 않는다).")]
    [Min(0f)] public float ledgeLookAhead = .2f;
    [Min(.05f)] public float ledgeCheckDepth = .6f;

    [Header("Turn (상부 선회)")]
    [Tooltip("드릴 팔을 운반 자세로 접는 시간(초)")]
    [Min(0f)] public float turnStowTime = .35f;
    [Tooltip("상부가 180도 도는 시간(초, 천천히 출발해 가운데서 빠름 — 90도에서 바라보는 쪽이 바뀐다)")]
    [Min(.05f)] public float turnYawTime = .6f;
    [Tooltip("다시 쉬는 자세로 펴는 시간(초)")]
    [Min(0f)] public float turnUnstowTime = .35f;

    [Header("Feedback")]
    [Tooltip("선회를 시작할 때 재생한다(선회대 구동).")]
    public FeedbackDataSO turnFeedback;
    [Tooltip("선회가 끝나 선회대가 맞물릴 때 재생한다.")]
    public FeedbackDataSO turnLockFeedback;
}
