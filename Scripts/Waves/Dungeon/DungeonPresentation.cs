using Unity.Cinemachine;
using UnityEngine;

// 컷씬과 통로가 공유하는 화면 처리. 오버레이의 수명과 몸통 중심 계산은 연출마다 다르다.
internal static class DungeonPresentation
{
    internal static DungeonPassageOverlay ResolveOverlay(ref DungeonPassageOverlay overlay, DungeonRulesSO rules, GameObject overlayPrefab = null)
    {
        if (overlay != null) return overlay;
        var prefab = overlayPrefab != null ? overlayPrefab : rules != null ? rules.passageOverlayPrefab : null;
        var instance = DungeonUiPlacement.Instantiate(prefab, DungeonUiPlacement.Slot.BeforeFade);
        if (instance == null) return null;
        if (!instance.TryGetComponent(out overlay))
        {
            Object.Destroy(instance);
            overlay = null;
            return null;
        }
        overlay.Hide();
        return overlay;
    }

    // 통과 방식에 따라 구속 영역 또는 시설 판정의 중심을 전달한다.
    internal static void Warp(PlayerController player, Vector2 currentCenter, Vector2 destination)
    {
        Vector2 offset = currentCenter - (Vector2)player.transform.position;
        Vector3 target = new Vector3(destination.x - offset.x, destination.y - offset.y, player.transform.position.z);
        WavePlayerStart.Relocate(player, target, false);
        var room = RoomManager.Instance != null ? RoomManager.Instance.CurrentRoom : null;
        InvalidateCamera(room != null ? room.VirtualCamera : null);
    }

    internal static void InvalidateCamera(CinemachineCamera camera)
    {
        if (camera != null) camera.PreviousStateIsValid = false;
        var view = Camera.main;
        if (view != null && view.TryGetComponent(out CinemachineBrain brain) && brain.ActiveVirtualCamera is CinemachineVirtualCameraBase active)
            active.PreviousStateIsValid = false;
    }

    internal static void Face(PlayerController player, float sign)
    {
        if (player == null || Mathf.Abs(sign) < .01f || player.UsesMouseAim || player.LockFacing) return;
        int facing = sign > 0f ? 1 : -1;
        player.FacingUpdate(facing);
        if (player.facingModel != null) player.facingModel.transform.localScale = new Vector3(facing, 1f, 1f);
    }
}
