using UnityEngine;

/// <summary>
/// SECTOR 02 복도 끝 ↔ 구 로비 왼쪽 입구를 잇는 걸어 들어가는 통로(2026-12-08).
/// Player가 트리거에 들어오면 암전 전환(OldLobbyPassageTransitSO)으로 반대편에 내려 준다. 키 입력은 받지 않는다(복도를 걸어 지나가는 느낌).
/// - ToOldLobby: Pioneer 결투장 SECTOR 02 복도 끝 → 구 로비 왼쪽 입구(OldLobbyRoom.WestArrival).
/// - ToPioneerArena: 구 로비 왼쪽 입구 → 결투장 SECTOR 02 복도(재방문 모드, 승강기는 정박 상태).
/// 꺼져 있으면(문이 아직 잠겨 있음) 반응하지 않는다. 켜진 직후 armDelay 동안 들어온 것은 무시하므로, 도착 지점이 트리거와 가까워도
/// 트리거를 나갔다 다시 들어와야 다시 요청한다. 층은 Interact(8) — InteractAbility는 IInteractable이 없는 Collider를 건너뛴다.
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(Collider2D))]
public sealed class OldLobbyPassage : MonoBehaviour
{
    public enum Destination { ToOldLobby, ToPioneerArena }

    [SerializeField] private Destination destination;
    [SerializeField, Min(0f), Tooltip("켜진 직후 이 시간 동안 들어온 것은 무시한다(도착하자마자 되돌아가지 않게)")] private float armDelay = .6f;

    private float armedAt;

    public Destination Target => destination;
    /// <summary>전환을 요청한 횟수(검사용).</summary>
    public int Requests { get; private set; }

    private void OnEnable() => armedAt = Time.time + armDelay;

    private void OnTriggerEnter2D(Collider2D other)
    {
        if (!isActiveAndEnabled || Time.time < armedAt) return;
        if (!other.TryGetComponent<PlayerController>(out var player) || player.Health == null || player.Health.IsDead) return;
        if (RoomTransitionManager.Instance == null || RoomTransitionManager.Instance.IsTransitioning) return;
        var request = OldLobbyPassageTransitSO.CreateRequest(destination);
        if (request == null) return;
        Requests++;
        RoomTransitionManager.Instance.RequestTransition(request);
    }
}
