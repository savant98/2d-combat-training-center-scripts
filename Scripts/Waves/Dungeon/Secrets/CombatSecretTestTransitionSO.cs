#if UNITY_EDITOR
using System.Collections;
using UnityEngine;

public sealed class CombatSecretTestTransitionSO : RoomTransitionEffectSO
{
    public override IEnumerator Play(RoomTransitionContext context)
    {
        var room = context.request.targetRoom;
        var game = GameManager.Instance;
        var player = game != null ? game.Player : null;
        var motor = player != null ? player.Motor : null;
        var ui = UIManager.Instance;
        bool automaticWavesSuppressed = room.SuppressAutomaticWaves;
        bool pauseBlocked = ui.PauseInputBlocked;
        bool confined = false;
        room.SuppressAutomaticWaves = true;
        ui.PauseInputBlocked = true;
        try
        {
            yield return CombatSecretShaft.Fade(1f, .2f);
            context.SwitchRoom();

            // 로딩 대기 중 Player가 임시 시작 방 지형에서 낙하하거나 밀리지 않도록 제자리에 붙잡아 둔다.
            if (motor != null)
            {
                motor.ConfineAroundBody(0.05f, 0.05f);
                confined = true;
            }
            yield return context.WaitForLoading();

            if (confined && motor != null)
            {
                motor.ClearConfinement();
                confined = false;
            }

            if (room.WaveManager == null || !room.WaveManager.TryGetComponent(out DungeonManager dungeon)
                || !dungeon.TryPreviewStomperCleared(player, room))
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
            if (confined && motor != null) motor.ClearConfinement();
            room.SuppressAutomaticWaves = automaticWavesSuppressed;
            ui.PauseInputBlocked = pauseBlocked;
            Destroy(this);
        }
    }
}
#endif
