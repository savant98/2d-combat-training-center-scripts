using System.Collections;
using UnityEngine;

/// <summary>갱도 연출에서 기존 방 전환과 Pioneer 결투장 로딩으로 이어 준다.</summary>
public sealed class CombatSecretTransitSO : RoomTransitionEffectSO
{
    internal enum Destination { PioneerFight, PioneerReturn, Lobby }

    private CombatSecretEventSO settings;
    private Destination destination;
    private bool alreadyDark;

    internal void Configure(CombatSecretEventSO asset, Destination target, bool dark = false)
    {
        settings = asset;
        destination = target;
        alreadyDark = dark;
    }

    public override IEnumerator Play(RoomTransitionContext context)
    {
        CombatSecretShaft ride = null;
        var room = context.request.targetRoom;
        bool previousSuppress = room.SuppressAutomaticWaves;
        var ui = UIManager.Instance;
        bool previousPause = ui != null && ui.PauseInputBlocked;
        if (ui != null) ui.PauseInputBlocked = true;
        try
        {
            if (!alreadyDark)
            {
                yield return CombatSecretShaft.Fade(1f, .23f);
                ride = Instantiate(settings.shaft);
                yield return ride.RideService(settings, GameManager.Instance.Player, destination == Destination.Lobby);
                Destroy(ride.gameObject);
                ride = null;
            }

            room.SuppressAutomaticWaves = destination == Destination.PioneerReturn || previousSuppress;
            context.SwitchRoom();
            if (destination != Destination.Lobby)
            {
                var arena = room.ContentRoot.AddComponent<CombatSecretArena>();
                arena.Configure(settings, room, destination == Destination.PioneerReturn);
            }
            yield return context.WaitForLoading();
            if (destination == Destination.PioneerFight && settings.landingFeedback != null)
                FeedbackPlayer.Instance?.Play(settings.landingFeedback, GameManager.Instance.Player.transform.position);
            yield return CombatSecretShaft.Fade(0f, .38f);
        }
        finally
        {
            if (ride != null) Destroy(ride.gameObject);
            if (room != null) room.SuppressAutomaticWaves = previousSuppress;
            if (ui != null) ui.PauseInputBlocked = previousPause;
            Destroy(this);
        }
    }
}
