using UnityEngine;

/// <summary>
/// 훈련이 끝나고 돌아갈 시설을 정한다(2026-12-08 구 로비).
/// Lobby로 돌아가는 요청은 여러 곳에서 만든다(클리어 포탈, GameManager.RequestReturnToLobby — 사망·결과 보드·단말기 귀환).
/// 그 요청을 각각 고치지 않고 RoomTransitionManager.RequestTransition 맨 앞에서 한 번 바꾼다(Redirect):
/// 지금 방이 훈련 방이고 불러온 훈련이 구 로비 시설 항목이면, 목적지를 구 로비 정거장으로 바꾸고 광차 귀환으로 데려간다.
/// Pioneer 결투장 재방문(카탈로그에 없는 WaveData)이나 Lobby 훈련은 그대로 둔다.
/// </summary>
public static class TrainingHome
{
    /// <summary>바꾼 요청 수(검사용).</summary>
    public static int Redirects { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() => Redirects = 0;

    /// <summary>훈련 방(TrainingRoomHost가 있는 방). CombatSecretLift와 같은 방식으로 찾는다.</summary>
    public static TrainingRoomHost FindTrainingHost() => Object.FindFirstObjectByType<TrainingRoomHost>();

    /// <summary>지금 방에 불러온 훈련의 시설. 훈련 방이 아니거나 카탈로그에 없으면 Lobby.</summary>
    public static TrainingFacility CurrentFacility()
    {
        var current = RoomManager.Instance != null ? RoomManager.Instance.CurrentRoom : null;
        var host = current != null ? current.GetComponent<TrainingRoomHost>() : null;
        if (host == null || host.Data == null) return TrainingFacility.Lobby;
        var entry = TrainingCatalogSO.Load()?.FindByWaveData(host.Data);
        return entry != null ? entry.facility : TrainingFacility.Lobby;
    }

    /// <summary>Lobby로 가는 요청을 지금 훈련의 시설로 바꾼다. 바꿀 것이 없으면 받은 요청을 그대로 돌려준다.</summary>
    public static RoomTransitionRequest Redirect(RoomTransitionRequest request)
    {
        var game = GameManager.Instance;
        if (request == null || game == null || request.targetRoom == null || request.targetRoom != game.LobbyRoom) return request;
        if (CurrentFacility() != TrainingFacility.OldLobby) return request;
        var oldLobby = OldLobbyRoom.Find();
        var redirected = oldLobby != null ? oldLobby.CreateReturnRequest(request) : null;
        if (redirected == null)
        {
            Debug.LogWarning("[TrainingHome] 구 로비 귀환 요청을 만들지 못해 Lobby로 돌아갑니다.");
            return request;
        }
        Redirects++;
        return redirected;
    }
}
