using System.Collections;
using UnityEngine;

/// <summary>
/// 데모 훈련 'Stomper 처치 직후'의 입장 전환. 전투 훈련(CombatBasicWave)을 불러온 뒤 Wave를 시작하지 않고,
/// 암구호 네 개를 푼 Wave 2 보스방을 Stomper 처치 직후 상태로 연다. 빌드에서도 쓴다.
/// 2026-12-22 사용자 요청으로 Lobby의 Editor 전용 시험 버튼을 훈련 목록 항목(TrainingCatalogSO.Entry.arrivalTransition)으로 바꿨다.
/// </summary>
[CreateAssetMenu(menuName = "Room/Transition/CombatSecretTest")]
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
        }
    }
}
