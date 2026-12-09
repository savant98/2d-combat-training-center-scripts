using System.Collections;
using UnityEngine;

/// <summary>
/// SECTOR 02 복도 ↔ 구 로비 통로 전환(2026-12-08). 실행 중에 만들어 한 번 쓰고 지운다(CombatSecretTransitSO와 같은 방식).
/// 화면을 어둡게 → 방 전환 → 잠시 암전 유지 → 밝게.
/// - 구 로비행: TrainingRoomHost가 없는 보통 방이라 바로 바꾼다. Player는 구 로비 왼쪽 입구(OldLobbyRoom.WestArrival)에 선다.
/// - 결투장행: Pioneer 결투장 WaveData를 불러오고 Wave 자동 시작을 막는다(보스 없음). 비밀방 재방문 구성(CombatSecretArena.ConfigureSector02Return)으로
///   우측 홀·열린 SECTOR 02·정박한 승강기를 세우고, 입장 로딩이 끝나면 홀을 열어 Player를 SECTOR 02 복도에 세운다. 로딩 표시는 그대로 쓴다.
/// </summary>
public sealed class OldLobbyPassageTransitSO : RoomTransitionEffectSO
{
    private OldLobbyPassage.Destination destination;
    private OldLobbySettingsSO settings;

    /// <summary>통로 전환 요청을 만든다. 목적지를 찾지 못하면 경고하고 null.</summary>
    public static RoomTransitionRequest CreateRequest(OldLobbyPassage.Destination destination)
    {
        var settings = OldLobbySettingsSO.Load();
        Room target;
        Transform stand;
        WaveDataSO wave = null;
        if (destination == OldLobbyPassage.Destination.ToOldLobby)
        {
            var oldLobby = OldLobbyRoom.Find();
            if (oldLobby == null || oldLobby.Room == null || oldLobby.WestArrival == null)
            {
                Debug.LogWarning("[OldLobby] 구 로비 방(OldLobbyRoom·WestArrival)을 찾지 못해 통로를 지날 수 없습니다.");
                return null;
            }
            target = oldLobby.Room;
            stand = oldLobby.WestArrival;
        }
        else
        {
            var host = TrainingHome.FindTrainingHost();
            var combat = settings != null ? settings.combatSecret : null;
            if (host == null || host.entryPoint == null || combat == null || combat.pioneerArena == null)
            {
                Debug.LogWarning("[OldLobby] 결투장(TrainingRoomHost·OldLobbySettings.combatSecret.pioneerArena)을 찾지 못해 통로를 지날 수 없습니다.");
                return null;
            }
            target = host.GetComponent<Room>();
            stand = host.entryPoint;
            wave = combat.pioneerArena;
        }
        if (target == null) return null;
        var effect = CreateInstance<OldLobbyPassageTransitSO>();
        effect.name = "OldLobbyPassageTransit";
        effect.destination = destination;
        effect.settings = settings;
        return new RoomTransitionRequest { targetRoom = target, teleportPoint = stand, waveData = wave, transitionEffect = effect };
    }

    public override IEnumerator Play(RoomTransitionContext context)
    {
        try
        {
            float fadeOut = settings != null ? settings.passageFadeOut : .55f;
            float hold = settings != null ? settings.passageDarkHold : .25f;
            float fadeIn = settings != null ? settings.passageFadeIn : .75f;
            var player = GameManager.Instance != null ? GameManager.Instance.Player : null;
            // 걸어 들어가던 속도는 그대로 두면 암전 중 벽에 붙어 미끄러진다. 입력은 전환 관리자가 이미 막았다.
            if (player != null) player.Velocity = new Vector2(0f, player.Velocity.y);
            if (settings != null) FacilityFeedback.Play(settings.passageSound, player != null ? player.transform.position : Vector3.zero);
            yield return CombatSecretShaft.Fade(1f, fadeOut);

            var room = context.request.targetRoom;
            if (destination == OldLobbyPassage.Destination.ToPioneerArena && room != null)
            {
                CombatSecretArena arena = null;
                bool previous = room.SuppressAutomaticWaves;
                room.SuppressAutomaticWaves = true;
                try
                {
                    context.SwitchRoom();
                    if (room.ContentRoot != null && settings != null)
                    {
                        if (!room.ContentRoot.TryGetComponent(out arena)) arena = room.ContentRoot.AddComponent<CombatSecretArena>();
                        arena.ConfigureSector02Return(settings.combatSecret, room);
                    }
                    yield return context.WaitForLoading();
                }
                finally
                {
                    // Room.ActivateRoom은 켜지는 순간에만 이 값을 본다(로딩 뒤 Wave 시작도 그때 정해진다). 되돌려도 Wave는 시작되지 않는다.
                    room.SuppressAutomaticWaves = previous;
                }
                if (arena != null)
                {
                    for (var step = arena.PrepareRightRoom(); step.MoveNext();) yield return step.Current;
                    arena.EnsureRightRoomOpened();
                    arena.PlacePlayerAtSector02();
                }
            }
            else context.SwitchRoom();

            for (float t = 0f; t < hold; t += Time.unscaledDeltaTime) yield return null;
            yield return CombatSecretShaft.Fade(0f, fadeIn);
        }
        finally
        {
            Destroy(this);
        }
    }
}
