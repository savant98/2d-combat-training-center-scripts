using UnityEngine;

/// <summary>
/// 구 로비 방(2026-12-08 사용자 요청: "Lobby와 비슷한 구조의 불 꺼진 폐허, 훈련 메뉴만 작동"). Room 개체에 함께 둔다.
/// 다른 코드가 구 로비의 연결 지점(왼쪽 입구 도착 자리·광차 정거장·훈련 메뉴)을 찾을 때 쓴다.
/// Room 개체는 처음 Awake에서 통째로 꺼지므로 꺼진 개체까지 찾는다(한 번 찾으면 기억한다).
/// </summary>
[DisallowMultipleComponent]
public sealed class OldLobbyRoom : MonoBehaviour
{
    [SerializeField] private Room room;
    [SerializeField, Tooltip("SECTOR 02 통로로 들어왔을 때 서는 곳(왼쪽 입구 안쪽)")] private Transform westArrival;
    [SerializeField] private MineCartStation station;
    [SerializeField] private TrainingMenuController menu;
    [SerializeField, Tooltip("왼쪽 입구 → SECTOR 02 복도로 나가는 통로")] private OldLobbyPassage westPassage;

    private static OldLobbyRoom cached;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() => cached = null;

    public Room Room => room != null ? room : room = GetComponent<Room>();
    public Transform WestArrival => westArrival;
    public MineCartStation Station => station;
    public TrainingMenuController Menu => menu;
    public OldLobbyPassage WestPassage => westPassage;
    /// <summary>지금 구 로비에 있는가.</summary>
    public bool IsCurrent => RoomManager.Instance != null && Room != null && RoomManager.Instance.CurrentRoom == Room;

    /// <summary>Scene의 구 로비(꺼져 있어도 찾는다). 없으면 null.</summary>
    public static OldLobbyRoom Find()
    {
        if (cached != null) return cached;
        cached = FindAnyObjectByType<OldLobbyRoom>(FindObjectsInactive.Include);
        return cached;
    }

    /// <summary>
    /// 훈련을 마치고 구 로비로 돌아오는 요청: 정거장 승강장에 도착하고, 정거장이 있으면 광차 귀환(오른쪽 갱도에서 들어와 정지)으로 데려간다.
    /// 정거장이 없으면 원래 요청의 전환 효과를 그대로 쓴다.
    /// </summary>
    public RoomTransitionRequest CreateReturnRequest(RoomTransitionRequest original)
    {
        if (Room == null) return null;
        Transform stand = station != null ? station.AlightStand : westArrival;
        if (stand == null) return null;
        var effect = station != null && station.Car != null
            ? MineCartTransitSO.Create(MineCartTransitRide.Mode.Return, station)
            : original != null ? original.transitionEffect : null;
        return new RoomTransitionRequest { targetRoom = Room, teleportPoint = stand, transitionEffect = effect };
    }
}
