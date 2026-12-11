/// <summary>
/// 구 로비·관리자 카드키 진행 기록(2026-12-08). 세이브의 완료 기록(SaveData.completedEvents)에 문자열로 남긴다(DataManager는 그대로 쓴다).
/// - AdminKeycard: 관리자 권한 카드키를 가지고 있다. 획득 경로는 나중에 정한다(사용자 결정) — 지금은 개발용 지급(Lobby HUD의 Editor 전용
///   테스트 버튼 '테스트 · 관리자 카드키 획득'(CombatSecretTestButton, 2026-12-09 사용자 요청), Editor 메뉴 Tools/OldLobby,
///   OldLobbySettingsSO.grantKeycardForTesting)으로만 얻는다.
/// - Sector02Opened: Pioneer 결투장 오른쪽 승강기 홀 끝의 SECTOR 02 문을 열었다. 다시 오면 열린 채로 선다.
/// - MineCartCallSeen(2026-12-11 폐광 3차 G6b): 광차 호출 컷씬을 끝까지 보았거나 건너뛰었다. 이 기록이 있으면 다음 호출부터 짧은 판을 재생한다
///   (사용자 10차 결정 D47). 개발 메뉴 Tools/OldLobby에서 지울 수 있다.
/// </summary>
public static class OldLobbyFlags
{
    public const string AdminKeycard = "OldLobby.AdminKeycard";
    public const string Sector02Opened = "OldLobby.Sector02Opened";
    public const string MineCartCallSeen = "OldLobby.MineCartCallSeen";

    public static bool Has(string id)
    {
        var data = DataManager.Instance;
        return data != null && data.HasCompletedEvent(id);
    }

    /// <summary>관리자 권한 카드키를 가지고 있는가(세이브 기록 또는 개발용 지급 설정).</summary>
    public static bool HasAdminKeycard
    {
        get
        {
            if (Has(AdminKeycard)) return true;
            var settings = OldLobbySettingsSO.Load();
            return settings != null && settings.grantKeycardForTesting;
        }
    }

    /// <summary>SECTOR 02 문을 연 적이 있는가.</summary>
    public static bool Sector02IsOpen => Has(Sector02Opened);

    /// <summary>개발용: 지금 세이브의 기록을 켜거나 지우고 바로 저장한다(Editor 메뉴 Tools/OldLobby·검증 도구). 결과를 한 줄로 돌려준다.</summary>
    public static string DebugSet(string id, bool on)
    {
        var data = DataManager.Instance;
        if (data == null || !data.HasSelectedSlot) return "세이브 슬롯이 선택되지 않아 바꾸지 못했습니다.";
        var events = data.CurrentSaveData.completedEvents ??= new System.Collections.Generic.List<string>();
        bool had = events.Contains(id);
        if (on && !had) data.CompleteEvent(id);
        else if (!on && had) { events.Remove(id); data.SaveGame(); }
        return $"{id}: {(had ? "있음" : "없음")} → {(on ? "있음" : "없음")}";
    }
}
