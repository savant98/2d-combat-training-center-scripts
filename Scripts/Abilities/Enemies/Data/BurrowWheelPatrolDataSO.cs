using UnityEngine;

// 굴착 휠 순찰·간 보기 값(2026-12-19 광산 새 적 — Roller 자리 일반 적). 패턴: BurrowWheelPatrolAbility.
[CreateAssetMenu(menuName = "Enemy/Ability Data/Burrow Wheel Patrol")]
public class BurrowWheelPatrolDataSO : EnemyAbilityDataSO
{
    [Header("Roll")]
    [Tooltip("구르는 속도(칸/초)")]
    [Min(0f)] public float rollSpeed = 3.4f;
    [Tooltip("Player를 모를 때 순찰 속도 비율")]
    [Range(0f, 1f)] public float wanderRatio = .6f;
    [Tooltip("속도 변화(칸/초²)")]
    [Min(.1f)] public float acceleration = 14f;

    [Header("Engagement")]
    [Tooltip("Player를 알아채는 가로·세로 거리(칸)")]
    public Vector2 detectRange = new(16f, 8f);
    [Tooltip("이 가로 거리(칸) 밖이면 다가가고 안쪽이면 물러난다(바퀴 가운데 → Player 가운데).")]
    public Vector2 keepDistance = new(3.2f, 5.5f);
    [Tooltip("Player 발이 이만큼(칸) 이상 높으면(더 높은 발판) 아래 '높은 발판 유지 거리'를 쓴다.")]
    [Min(0f)] public float elevatedHeight = .75f;
    [Tooltip("Player가 더 높은 발판에 있을 때 유지할 가로 거리(칸). 발판 밑에 붙으면 도약 강습 포물선이 발판 옆면에 막히므로 도약할 거리를 둔다.")]
    public Vector2 elevatedKeepDistance = new(6.5f, 8.5f);
    [Tooltip("Player가 뒤에 이만큼(초) 있으면 돌아선다.")]
    [Min(0f)] public float turnDelay = .25f;
    [Tooltip("순찰을 시작한 뒤 공격 후보를 고르기까지 기다리는 시간(초, 최소~최대)")]
    public Vector2 holdDuration = new(.6f, 1.1f);
    [Tooltip("공격 후보를 다시 평가하는 간격(초)")]
    [Min(0f)] public float candidateCheckInterval = .2f;

    [Header("Searchlight")]
    [Tooltip("탐조등 빛이 닿는 최대 거리(칸, 렌즈 면에서) — 지형 앞에서 끊는다. 폐광 어둠에서는 같은 길이로 실제로 비춘다.")]
    [Min(1f)] public float beamRange = 9f;

    [Header("Ledge")]
    [Tooltip("순찰 중 발판 끝에서 멈춘다(공격 패턴에는 적용하지 않는다).")]
    [Min(0f)] public float ledgeLookAhead = .15f;
    [Min(.05f)] public float ledgeCheckDepth = .6f;

    [Header("Feedback")]
    [Tooltip("돌아설 때 재생한다(바닥 긁힘).")]
    public FeedbackDataSO turnFeedback;
}
