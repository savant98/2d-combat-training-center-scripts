using System;
using System.Collections;
using UnityEngine;

public sealed class CombatSecretGate : MonoBehaviour, IFacilityInteractTarget
{
    [SerializeField] private Transform leftDoor;
    [SerializeField] private Transform rightDoor;
    [SerializeField] private Transform carDock;
    [SerializeField] private GameObject readyLamp;

    private CombatSecretEventSO settings;
    private CombatSecretKeypad keypad;
    private WaveManager waves;
    private Room room;
    private FieldElevatorCar car;
    private readonly int[] combination = new int[CombatSecretEventSO.ColorCount];
    private bool unlocked, opening;
    private CombatSecretShaft ride;

    public bool IsUnlocked => unlocked;

    internal void Configure(CombatSecretEventSO asset, DungeonSecretRoom[] clues, Room owner, WaveManager host)
    {
        settings = asset;
        room = owner;
        waves = host;
        Array.Fill(combination, -1);
        foreach (var clue in clues) combination[clue.ColorSlot] = clue.Digit;
    }

    private bool CanUse(PlayerController player)
    {
        if (settings == null || room == null || room != RoomManager.Instance?.CurrentRoom || waves == null
            || waves.IsWaveActive || player == null || player.Health == null || player.Health.IsDead
            || RoomTransitionManager.Instance == null || RoomTransitionManager.Instance.IsTransitioning
            || keypad != null || ride != null || opening) return false;
        var portal = room.GetComponent<TrainingRoomHost>()?.Content?.clearPortal;
        return portal != null && portal.gameObject.activeInHierarchy;
    }

    public bool ShowFacilityHint(PlayerController player, FacilityInteractPoint point)
        => CanUse(player) && (unlocked ? point.Slot == 1 : point.Slot == 0);

    public void FacilityInteract(PlayerController player, FacilityInteractPoint point)
    {
        if (!ShowFacilityHint(player, point)) { point.Reject(); return; }
        if (unlocked)
        {
            if (settings.shaft == null) return;
            ride = Instantiate(settings.shaft, transform);
            ride.BeginWornDescent(settings, room, player);
            if (car != null) car.gameObject.SetActive(false);
            return;
        }
        if (settings.keypad == null) return;
        var instance = DungeonUiPlacement.Instantiate(settings.keypad.gameObject, DungeonUiPlacement.Slot.BeforeFade);
        if (instance != null && instance.TryGetComponent(out keypad)) keypad.Open(TryUnlock);
    }

    private bool TryUnlock(int[] entries)
    {
        if (unlocked || entries == null || entries.Length != combination.Length) return false;
        for (int i = 0; i < entries.Length; i++)
            if (entries[i] != combination[i]) return false;
        unlocked = true;
        opening = true;
        StartCoroutine(OpenDoors());
        return true;
    }

    private IEnumerator OpenDoors()
    {
        if (settings.wornCar != null)
        {
            car = Instantiate(settings.wornCar, carDock.position, Quaternion.identity, carDock);
            car.SetDoors(true, true);
        }
        if (readyLamp != null) readyLamp.SetActive(true);
        var left = leftDoor.localPosition;
        var right = rightDoor.localPosition;
        const float duration = .85f;
        for (float elapsed = 0f; elapsed < duration; elapsed += Time.deltaTime)
        {
            float offset = Mathf.SmoothStep(0f, 3.2f, elapsed / duration);
            leftDoor.localPosition = left - Vector3.right * offset;
            rightDoor.localPosition = right + Vector3.right * offset;
            yield return null;
        }
        leftDoor.localPosition = left - Vector3.right * 3.2f;
        rightDoor.localPosition = right + Vector3.right * 3.2f;
        opening = false;
    }

    private void OnDisable()
    {
        if (keypad != null) keypad.Close();
        keypad = null;
    }
}
