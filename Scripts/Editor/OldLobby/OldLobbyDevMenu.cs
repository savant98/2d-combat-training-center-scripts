using UnityEditor;
using UnityEngine;

/// <summary>
/// 구 로비 개발용 메뉴(2026-12-08). 관리자 권한 카드키 획득 경로는 나중에 정하므로(사용자 결정) 지금은 여기서 지급·회수한다.
/// Play 중에 지금 세이브의 기록을 바꾸고 바로 저장한다. 결과는 Console에 한 줄로 남는다.
/// 세이브와 관계없이 늘 가진 것으로 보려면 Resources/OldLobby/OldLobbySettings의 grantKeycardForTesting을 켠다.
/// 광차 호출 컷씬(2026-12-11 폐광 3차 G6b): 설정 에셋 열기(Edit·Play), 첫 관람 기록 지우기(Play — 다음 호출이 전체 판),
/// 시험 재생(Play, 구 로비에 있을 때 — 광차를 갱도 대기 자리로 돌린 뒤 지금 호출한 훈련 또는 카탈로그의 첫 구 로비 훈련으로 부른다).
/// </summary>
internal static class OldLobbyDevMenu
{
    private const string GrantPath = "Tools/OldLobby/관리자 카드키 지급";
    private const string RevokePath = "Tools/OldLobby/관리자 카드키 회수";
    private const string ResetDoorPath = "Tools/OldLobby/SECTOR 02 문 다시 잠그기";
    private const string OpenCallCutscenePath = "Tools/OldLobby/광차 호출 컷씬 설정 열기";
    private const string ClearCallSeenPath = "Tools/OldLobby/광차 호출 컷씬 첫 관람 기록 지우기";
    private const string PlayCallCutscenePath = "Tools/OldLobby/시험: 광차 호출 컷씬 재생";
    private const string CallCutsceneAssetPath = "Assets/Data/OldLobby/MineCartCallCutscene.asset";

    [MenuItem(GrantPath)]
    private static void Grant() => Debug.Log("[OldLobby] " + OldLobbyFlags.DebugSet(OldLobbyFlags.AdminKeycard, true));

    [MenuItem(RevokePath)]
    private static void Revoke() => Debug.Log("[OldLobby] " + OldLobbyFlags.DebugSet(OldLobbyFlags.AdminKeycard, false));

    [MenuItem(ResetDoorPath)]
    private static void ResetDoor() => Debug.Log("[OldLobby] " + OldLobbyFlags.DebugSet(OldLobbyFlags.Sector02Opened, false) + " (다음에 결투장에 들어올 때 잠긴 문으로 선다)");

    [MenuItem(OpenCallCutscenePath)]
    private static void OpenCallCutscene()
    {
        var settings = OldLobbySettingsSO.Load();
        var asset = settings != null ? settings.callCutscene : null;
        if (asset == null) asset = AssetDatabase.LoadAssetAtPath<MineCartCallCutsceneSO>(CallCutsceneAssetPath);
        if (asset == null)
        {
            var guids = AssetDatabase.FindAssets("t:" + nameof(MineCartCallCutsceneSO));
            if (guids.Length > 0) asset = AssetDatabase.LoadAssetAtPath<MineCartCallCutsceneSO>(AssetDatabase.GUIDToAssetPath(guids[0]));
        }
        if (asset == null)
        {
            Debug.LogWarning("[OldLobby] 광차 호출 컷씬 설정 에셋이 없습니다. 광차 이동 생성 도구(MineCartTransitSetup)를 먼저 실행하세요.");
            return;
        }
        Selection.activeObject = asset;
        EditorGUIUtility.PingObject(asset);
        if (settings == null || settings.callCutscene != asset)
            Debug.LogWarning($"[OldLobby] OldLobbySettings.callCutscene이 {AssetDatabase.GetAssetPath(asset)}를 가리키지 않습니다. 실행 중에는 OldLobbySettings가 가리키는 설정을 씁니다.");
    }

    [MenuItem(ClearCallSeenPath)]
    private static void ClearCallSeen() => Debug.Log("[OldLobby] " + OldLobbyFlags.DebugSet(OldLobbyFlags.MineCartCallSeen, false) + " (다음 호출은 첫 호출 재생 방식 — 기본 전체 판)");

    [MenuItem(PlayCallCutscenePath)]
    private static void PlayCallCutscene()
    {
        var oldLobby = OldLobbyRoom.Find();
        var station = oldLobby != null ? oldLobby.Station : null;
        if (station == null) { Debug.LogWarning("[OldLobby] 구 로비 광차 정거장이 없습니다."); return; }
        if (!oldLobby.IsCurrent) { Debug.LogWarning("[OldLobby] 구 로비에 있을 때만 시험 재생합니다."); return; }
        var cutscene = station.GetComponent<MineCartCallCutscene>();
        if (cutscene == null) { Debug.LogWarning("[OldLobby] 정거장에 광차 호출 감독(MineCartCallCutscene)이 없습니다. 광차 이동 생성 도구를 먼저 실행하세요."); return; }
        var ride = MineCartTransitRide.Instance;
        if (station.IsCallBusy || (ride != null && ride.IsRiding))
        {
            Debug.LogWarning("[OldLobby] 광차 호출 도착이나 탑승 이동이 진행 중입니다. 끝난 뒤 다시 시험하세요.");
            return;
        }
        var wave = station.PendingWave != null ? station.PendingWave : FirstOldLobbyWave();
        if (wave == null) { Debug.LogWarning("[OldLobby] 훈련 카탈로그에 구 로비 훈련이 없습니다."); return; }
        station.DebugStowAway();
        station.RequestCall(wave);
        string state = cutscene.IsPending ? "컷씬 시작 대기" : $"컷씬 없음({cutscene.LastCut})";
        Debug.Log($"[OldLobby] 광차 호출 컷씬 시험: 훈련 {wave.name}, {state}, 첫 관람 기록 {(OldLobbyFlags.Has(OldLobbyFlags.MineCartCallSeen) ? "있음(짧은 판)" : "없음(전체 판)")}");
    }

    private static WaveDataSO FirstOldLobbyWave()
    {
        var catalog = TrainingCatalogSO.Load();
        if (catalog == null) return null;
        for (int i = 0; i < catalog.Count; i++)
        {
            var entry = catalog.GetEntry(i);
            if (entry != null && entry.facility == TrainingFacility.OldLobby && entry.waveData != null) return entry.waveData;
        }
        return null;
    }

    [MenuItem(GrantPath, true)]
    [MenuItem(RevokePath, true)]
    [MenuItem(ResetDoorPath, true)]
    [MenuItem(ClearCallSeenPath, true)]
    [MenuItem(PlayCallCutscenePath, true)]
    private static bool CanUse() => Application.isPlaying;
}
