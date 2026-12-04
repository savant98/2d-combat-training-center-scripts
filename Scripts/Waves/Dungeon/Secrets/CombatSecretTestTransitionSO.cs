#if UNITY_EDITOR
using System.Collections;
using UnityEngine;

public sealed class CombatSecretTestTransitionSO : RoomTransitionEffectSO
{
    public override IEnumerator Play(RoomTransitionContext context)
    {
        var room = context.request.targetRoom;
        var game = GameManager.Instance;
        var ui = UIManager.Instance;
        bool automaticWavesSuppressed = room.SuppressAutomaticWaves;
        bool pauseBlocked = ui.PauseInputBlocked;
        room.SuppressAutomaticWaves = true;
        ui.PauseInputBlocked = true;
        try
        {
            yield return CombatSecretShaft.Fade(1f, .2f);
            context.SwitchRoom();
            yield return context.WaitForLoading();

            if (room.WaveManager == null || !room.WaveManager.TryGetComponent(out DungeonManager dungeon)
                || !dungeon.TryPreviewStomperCleared(game.Player, room))
            {
                Debug.LogError("[전투 훈련 테스트] Stomper 처치 직후 상태를 준비하지 못했습니다.");
                context.request = new RoomTransitionRequest
                {
                    targetRoom = game.LobbyRoom,
                    teleportPoint = game.LobbySpawnPoint,
                };
                context.SwitchRoom();
            }

            yield return CombatSecretShaft.Fade(0f, .3f);
        }
        finally
        {
            room.SuppressAutomaticWaves = automaticWavesSuppressed;
            ui.PauseInputBlocked = pauseBlocked;
            Destroy(this);
        }
    }
}
#endif
