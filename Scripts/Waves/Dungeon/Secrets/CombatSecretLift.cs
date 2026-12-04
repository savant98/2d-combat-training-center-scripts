using System.Collections;
using UnityEngine;

/// <summary>로비의 B1 승강기가 같은 외형으로 Pioneer 결투장 오른쪽에도 정박한다.</summary>
public sealed class CombatSecretLift : MonoBehaviour, IFacilityInteractTarget
{
    [SerializeField] private CombatSecretEventSO settings;
    [SerializeField] private Transform leftDoor;
    [SerializeField] private Transform rightDoor;
    [SerializeField] private GameObject barrier;
    [SerializeField] private GameObject notice;
    [SerializeField] private Transform boardingStand;
    [SerializeField] private FacilityInteractPoint boarding;

    private Vector3 leftHome, rightHome;
    private FieldElevatorCar car;
    private bool inArena, ready, opened;

    public bool Ready => ready;
    public Transform BoardingStand => boardingStand;

    private bool LobbyUnlocked => DataManager.Instance.HasCompletedEvent(CombatSecretEventSO.PioneerClearedEvent);

    private void Awake()
    {
        leftHome = leftDoor.localPosition;
        rightHome = rightDoor.localPosition;
    }

    private void Start()
    {
        if (!inArena) UpdateLobbyState();
    }

    private void Update()
    {
        if (!inArena) UpdateLobbyState();
    }

    private void UpdateLobbyState()
    {
        bool active = GameManager.Instance != null && RoomManager.Instance?.CurrentRoom == GameManager.Instance.LobbyRoom && LobbyUnlocked;
        if (ready == active && opened == active) return;
        ready = active;
        if (active && car == null && settings != null && settings.returnCar != null)
        {
            car = Instantiate(settings.returnCar, transform.position, Quaternion.identity, transform);
            car.SetDoors(true, true);
        }
        if (car != null) car.gameObject.SetActive(active);
        SetOpen(active);
    }

    internal void ConfigureArena(CombatSecretEventSO asset, bool docked)
    {
        settings = asset;
        inArena = true;
        car = Instantiate(asset.returnCar, transform.position, Quaternion.identity, transform);
        car.SetDoors(docked, true);
        if (docked)
        {
            ready = true;
            SetOpen(true);
        }
        else StartCoroutine(LowerCar());
    }

    private IEnumerator LowerCar()
    {
        SetOpen(false);
        car.SetBeacons(true);
        car.SetPanel(FieldElevatorCar.PanelMode.Down);
        Vector3 floor = transform.position;
        const float duration = 1.85f;
        float previous = 16f;
        for (float elapsed = 0f; elapsed < duration; elapsed += Time.deltaTime)
        {
            float height = Mathf.SmoothStep(16f, 0f, elapsed / duration);
            car.transform.position = floor + Vector3.up * height;
            car.SetCableTop(floor + Vector3.up * 21f);
            car.AddTravel(height - previous);
            previous = height;
            yield return null;
        }
        car.transform.position = floor;
        car.SetBeacons(false);
        car.SetPanel(FieldElevatorCar.PanelMode.Idle);
        car.SetDoors(true);
        car.PlayLandingDust();
        if (settings.landingFeedback != null) FeedbackPlayer.Instance?.Play(settings.landingFeedback, floor);
        SetOpen(true);
        ready = true;
    }

    private void SetOpen(bool open)
    {
        opened = open;
        leftDoor.localPosition = leftHome + Vector3.left * (open ? 2.5f : 0f);
        rightDoor.localPosition = rightHome + Vector3.right * (open ? 2.5f : 0f);
        if (notice != null) notice.SetActive(!open);
        if (barrier != null) barrier.SetActive(!open);
        if (boarding != null) boarding.gameObject.SetActive(open);
    }

    public bool ShowFacilityHint(PlayerController player, FacilityInteractPoint point) =>
        ready && settings != null && player != null && player.Health != null && !player.Health.IsDead
        && RoomTransitionManager.Instance != null && !RoomTransitionManager.Instance.IsTransitioning
        && (inArena || !LobbyInteractionLock.IsBlocked(point))
        && (car == null || car.DoorsSettled);

    public void FacilityInteract(PlayerController player, FacilityInteractPoint point)
    {
        if (!ShowFacilityHint(player, point)) { point.Reject(); return; }
        var lobby = GameManager.Instance.LobbyRoom;
        Room target;
        Transform stand;
        if (inArena)
        {
            var lobbyLift = FindLobbyLift(lobby);
            if (lobbyLift == null) { point.Reject(); return; }
            target = lobby;
            stand = lobbyLift.BoardingStand;
        }
        else
        {
            var host = FindFirstObjectByType<TrainingRoomHost>();
            if (host == null) { point.Reject(); return; }
            target = host.GetComponent<Room>();
            stand = host.entryPoint;
        }
        if (target == null || stand == null) { point.Reject(); return; }
        var effect = ScriptableObject.CreateInstance<CombatSecretTransitSO>();
        effect.Configure(settings, inArena ? CombatSecretTransitSO.Destination.Lobby : CombatSecretTransitSO.Destination.PioneerReturn);
        RoomTransitionManager.Instance.RequestTransition(new RoomTransitionRequest
        {
            targetRoom = target,
            teleportPoint = stand,
            waveData = inArena ? null : settings.pioneerArena,
            transitionEffect = effect,
        });
    }

    private static CombatSecretLift FindLobbyLift(Room lobby)
        => lobby != null && lobby.ContentRoot != null ? lobby.ContentRoot.GetComponentInChildren<CombatSecretLift>(true) : null;
}
