using UnityEngine;

/// <summary>기존 Pioneer 결투장의 보스 처치를 지하 귀환 승강기와 연결한다.</summary>
public sealed class CombatSecretArena : MonoBehaviour
{
    private CombatSecretEventSO settings;
    private WaveManager waves;
    private CombatSecretLift lift;

    internal void Configure(CombatSecretEventSO asset, Room room, bool revisit)
    {
        settings = asset;
        waves = room.WaveManager;
        waves.SuppressCompletionPortal = true;
        if (revisit)
        {
            var point = waves.SpawnRoot.position + (Vector3)settings.pioneerLiftPosition;
            var player = GameManager.Instance?.Player;
            player?.ResetPlayerPosition(point + new Vector3(-2.6f, .06f));
            PlaceLift(true);
        }
        else waves.OnAllWavesCleared += OpenEscape;
    }

    private void OpenEscape()
    {
        DataManager.Instance.CompleteEvent(CombatSecretEventSO.PioneerClearedEvent);
        PlaceLift(false);
    }

    private void PlaceLift(bool docked)
    {
        if (lift != null) return;
        var at = waves.SpawnRoot.position + (Vector3)settings.pioneerLiftPosition;
        var model = Instantiate(settings.lobbyLiftModel, at, Quaternion.identity, transform);
        if (model.TryGetComponent(out lift)) lift.ConfigureArena(settings, docked);
    }

    private void OnDisable()
    {
        if (waves != null)
        {
            waves.OnAllWavesCleared -= OpenEscape;
            waves.SuppressCompletionPortal = false;
        }
        if (lift != null) Destroy(lift.gameObject);
        Destroy(this);
    }
}
