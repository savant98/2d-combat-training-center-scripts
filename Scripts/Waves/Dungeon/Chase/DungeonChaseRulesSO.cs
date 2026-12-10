using UnityEngine;

/// <summary>
/// 던전 추격 규칙(최종훈련 W1, 2026-12-08). DungeonWaveSettings.chase로 연결하면 그 던전에 파괴되지 않는 추적자가 나온다.
/// - 훈련 한 판의 첫 클리어 방 수가 activateAfterFirstClears에 닿으면 활성화 알림 뒤, Player 방에서 spawnDistanceRooms(BFS) 떨어진 방에서 출발한다.
/// - 추적자는 Player와 같은 방에 있을 때만 실물로 있고, 다른 방에 있을 때는 방 단위 논리 위치로 출입구 링크를 따라 다가온다(<see cref="DungeonChase"/>).
/// - 운반 중인 샘플 수(목표가 샘플 회수일 때)가 광폭 단계이고, 광폭이면 시간 값은 berserk 값을 쓴다.
/// 값은 판단값(사용자 미확인)이다.
/// </summary>
[CreateAssetMenu(menuName = "Training/Dungeon Chase Rules", fileName = "ChaseRules")]
public sealed class DungeonChaseRulesSO : ScriptableObject
{
    [Header("추적자")]
    [Tooltip("추적자 Prefab(루트에 IDungeonPursuer — 파괴되지 않는 적).")]
    public GameObject pursuerPrefab;

    [Header("활성화")]
    [Tooltip("훈련 한 판의 첫 클리어 방 수가 이 값에 닿으면 추적자가 활성화된다.")]
    [Min(0)] public int activateAfterFirstClears = 3;
    [Tooltip("활성화 때 Player 방에서 이 BFS 거리(출입구 링크 기준)의 방에서 출발한다. 그런 방이 없으면 가장 먼 방.")]
    [Min(1)] public int spawnDistanceRooms = 2;
    [Tooltip("활성화 알림(경보·HUD) 시간(초). 이 동안 추적자 이동 시계는 멈춘다.")]
    [Min(0f)] public float activationAlertSeconds = 2.5f;

    [Header("이동(평상 / 광폭)")]
    [Tooltip("Player가 없는 방 하나를 지나는 시간(초, 평상).")]
    [Min(.1f)] public float roomTraverseSeconds = 5f;
    [Tooltip("Player가 없는 방 하나를 지나는 시간(초, 광폭).")]
    [Min(.1f)] public float berserkRoomTraverseSeconds = 3.5f;
    [Tooltip("같은 방에 있다가 Player가 출입구로 나갔을 때 뒤따라 들어가기까지(초, 평상).")]
    [Min(0f)] public float followDelaySeconds = 1.5f;
    [Tooltip("같은 방에 있다가 Player가 출입구로 나갔을 때 뒤따라 들어가기까지(초, 광폭).")]
    [Min(0f)] public float berserkFollowDelaySeconds = 1f;
    [Tooltip("열린 출입구로 나오기 전 경고(문 경고등·소리) 시간(초, 평상).")]
    [Min(0f)] public float doorWarningSeconds = 1.2f;
    [Tooltip("열린 출입구로 나오기 전 경고(문 경고등·소리) 시간(초, 광폭).")]
    [Min(0f)] public float berserkDoorWarningSeconds = .9f;

    [Header("잠긴 방(문 부수기)")]
    [Tooltip("잠긴 방 문을 두드리는 시간(초, 평상). 끝나면 부수고 들어오며 잠금이 풀린다(방은 미클리어로 남는다).")]
    [Min(0f)] public float breachSeconds = 5f;
    [Tooltip("잠긴 방 문을 두드리는 시간(초, 광폭).")]
    [Min(0f)] public float berserkBreachSeconds = 3f;
    [Tooltip("두드림 간격(초) — 소리·진동·경고등 번쩍.")]
    [Min(.1f)] public float breachImpactInterval = .8f;

    [Header("안전 방")]
    [Tooltip("휴식 방(Rest 꼬리표)에는 들어오지 않는다(문 밖 대기).")]
    public bool restRoomsAreSafe = true;
    [Tooltip("안전 방 밖에서 기다리다 포기하고 물러나는 시간(초). 포기하면 Player 방에서 2방 떨어진 방으로 물러나 다시 다가온다.")]
    [Min(0f)] public float safeRoomGiveUpSeconds = 6f;

    [Header("연출(소리·흔들림·입자 — 비우면 없음)")]
    [Tooltip("활성화 알림.")]
    public FeedbackDataSO activationFeedback;
    [Tooltip("열린 출입구 경고가 시작될 때.")]
    public FeedbackDataSO doorWarningFeedback;
    [Tooltip("잠긴 문 두드림(간격마다).")]
    public FeedbackDataSO breachImpactFeedback;
    [Tooltip("잠긴 문을 부수고 들어오는 순간.")]
    public FeedbackDataSO breachBreakFeedback;
    [Tooltip("추적자가 Player를 붙잡은 순간.")]
    public FeedbackDataSO caughtFeedback;
    [Tooltip("출입구 경고등(붉은 번쩍임) Prefab. 비우면 코드로 만든다.")]
    public GameObject doorWarningPrefab;

    /// <summary>방 하나를 지나는 시간(광폭이면 berserk 값).</summary>
    public float TraverseSeconds(bool berserk) => Mathf.Max(.1f, berserk ? berserkRoomTraverseSeconds : roomTraverseSeconds);

    /// <summary>같은 방에서 나간 Player를 뒤따라 들어가기까지(광폭이면 berserk 값).</summary>
    public float FollowSeconds(bool berserk) => Mathf.Max(0f, berserk ? berserkFollowDelaySeconds : followDelaySeconds);

    /// <summary>열린 출입구 경고 시간(광폭이면 berserk 값).</summary>
    public float WarningSeconds(bool berserk) => Mathf.Max(0f, berserk ? berserkDoorWarningSeconds : doorWarningSeconds);

    /// <summary>잠긴 문 두드림 시간(광폭이면 berserk 값).</summary>
    public float BreachSeconds(bool berserk) => Mathf.Max(0f, berserk ? berserkBreachSeconds : breachSeconds);
}
