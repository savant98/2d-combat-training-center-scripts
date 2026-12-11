using UnityEngine;

/// <summary>
/// 구 로비에서 유일하게 작동하는 훈련 메뉴 장치(2026-12-08, 비상 전원). 상호작용하면 구 로비 시설의 훈련 목록(TrainingMenuController.facility = OldLobby)을 열고,
/// 훈련을 고르면('광차 호출') 오른쪽 정거장의 광차를 호출한다. 훈련 방으로는 정거장에서 광차에 타야 들어간다.
/// Lobby의 RoomTrigger(메뉴 → 바로 방 이동)는 고치지 않고 이 장치가 따로 맡는다.
/// </summary>
[DisallowMultipleComponent]
public sealed class OldLobbyTrainingTerminal : MonoBehaviour, IFacilityInteractTarget
{
    [SerializeField] private TrainingMenuController menu;
    [SerializeField] private MineCartStation station;
    [SerializeField, Tooltip("메뉴를 열 때(비상 전원 단말기 기동음)")] private SoundOptions openSound;

    public TrainingMenuController Menu => menu;
    public MineCartStation Station => station;
    public int Opens { get; private set; }

    // 광차 호출 도착(컷씬 대기·재생, 배경 도착)이 끝날 때까지 메뉴를 다시 열지 않는다(2026-12-11 폐광 3차 G6a).
    public bool ShowFacilityHint(PlayerController player, FacilityInteractPoint point) =>
        menu != null && !menu.IsOpen && player != null && player.Health != null && !player.Health.IsDead
        && (RoomTransitionManager.Instance == null || !RoomTransitionManager.Instance.IsTransitioning)
        && (MineCartTransitRide.Instance == null || !MineCartTransitRide.Instance.IsRiding)
        && (station == null || !station.IsCallBusy);

    public void FacilityInteract(PlayerController player, FacilityInteractPoint point)
    {
        if (!ShowFacilityHint(player, point)) { point.Reject(); return; }
        point.HideHint();
        Opens++;
        FacilityFeedback.Play(openSound, point.transform.position);
        menu.OnConfirmEnterRoom -= HandleConfirm;
        menu.Show();
        menu.OnConfirmEnterRoom += HandleConfirm;
    }

    private void OnDisable()
    {
        if (menu != null) menu.OnConfirmEnterRoom -= HandleConfirm;
    }

    private void HandleConfirm()
    {
        menu.OnConfirmEnterRoom -= HandleConfirm;
        var wave = menu.SelectedWaveData;
        if (wave == null || station == null)
        {
            Debug.LogWarning("[OldLobbyTrainingTerminal] 고른 훈련이나 광차 정거장이 없어 광차를 호출하지 못했습니다.", this);
            return;
        }
        station.RequestCall(wave);
    }
}
