using UnityEditor;
using UnityEngine;

/// <summary>
/// 구 로비 개발용 메뉴(2026-12-08). 관리자 권한 카드키 획득 경로는 나중에 정하므로(사용자 결정) 지금은 여기서 지급·회수한다.
/// Play 중에 지금 세이브의 기록을 바꾸고 바로 저장한다. 결과는 Console에 한 줄로 남는다.
/// 세이브와 관계없이 늘 가진 것으로 보려면 Resources/OldLobby/OldLobbySettings의 grantKeycardForTesting을 켠다.
/// </summary>
internal static class OldLobbyDevMenu
{
    private const string GrantPath = "Tools/OldLobby/관리자 카드키 지급";
    private const string RevokePath = "Tools/OldLobby/관리자 카드키 회수";
    private const string ResetDoorPath = "Tools/OldLobby/SECTOR 02 문 다시 잠그기";

    [MenuItem(GrantPath)]
    private static void Grant() => Debug.Log("[OldLobby] " + OldLobbyFlags.DebugSet(OldLobbyFlags.AdminKeycard, true));

    [MenuItem(RevokePath)]
    private static void Revoke() => Debug.Log("[OldLobby] " + OldLobbyFlags.DebugSet(OldLobbyFlags.AdminKeycard, false));

    [MenuItem(ResetDoorPath)]
    private static void ResetDoor() => Debug.Log("[OldLobby] " + OldLobbyFlags.DebugSet(OldLobbyFlags.Sector02Opened, false) + " (다음에 결투장에 들어올 때 잠긴 문으로 선다)");

    [MenuItem(GrantPath, true)]
    [MenuItem(RevokePath, true)]
    [MenuItem(ResetDoorPath, true)]
    private static bool CanUse() => Application.isPlaying;
}
