using System.Collections;
using UnityEngine;

/// <summary>
/// 잠금해제장치 바닥 해치 자유낙하(PioneerFreeFall) 및
/// Pioneer 우측 확장 방 ↔ Lobby 원형 승강기 실시간 이동 연출(Lobby / PioneerReturn)을 방 전환 흐름에 연결한다.
/// </summary>
public sealed class CombatSecretTransitSO : RoomTransitionEffectSO
{
    internal enum Destination { PioneerFreeFall, PioneerReturn, Lobby }

    private CombatSecretEventSO settings;
    private Destination destination;
    private CombatSecretShaft activeShaft;
    private CombatSecretLift sourceLift;
    private Vector3 hatchFloor;
    private float initialFallSpeed;
    private GameObject pitVisual;

    /// <summary>pit: 해치가 그려 둔 구덩이 통로. 이동 연출이 같은 자리에서 통로를 이어 그리면서 대신한다.</summary>
    internal void ConfigureFreeFall(CombatSecretEventSO asset, CombatSecretShaft shaft, Vector3 floor, float fallSpeed, GameObject pit)
    {
        settings = asset;
        destination = Destination.PioneerFreeFall;
        activeShaft = shaft;
        hatchFloor = floor;
        initialFallSpeed = Mathf.Max(0f, fallSpeed);
        pitVisual = pit;
    }

    internal void ConfigureLiftRide(CombatSecretEventSO asset, Destination target, CombatSecretShaft shaft, CombatSecretLift fromLift)
    {
        settings = asset;
        destination = target;
        activeShaft = shaft;
        sourceLift = fromLift;
    }

    public override IEnumerator Play(RoomTransitionContext context)
    {
        var player = GameManager.Instance != null ? GameManager.Instance.Player : null;
        var room = context.request.targetRoom;

        if (destination == Destination.PioneerFreeFall && activeShaft != null)
        {
            try
            {
                yield return activeShaft.RunFreeFallDescent(context, settings, room, player, hatchFloor, initialFallSpeed, pitVisual);
            }
            finally
            {
                Destroy(this);
            }
            yield break;
        }

        if (activeShaft != null && sourceLift != null)
        {
            try
            {
                bool toLobby = destination == Destination.Lobby;
                yield return activeShaft.RunElevatorRide(context, settings, room, player, sourceLift, toLobby);
            }
            finally
            {
                Destroy(this);
            }
            yield break;
        }

        // 안전 폴백(리그 미연결 시)
        try
        {
            yield return CombatSecretShaft.Fade(1f, 0.2f);
            bool prevSuppress = room.SuppressAutomaticWaves;
            room.SuppressAutomaticWaves = destination == Destination.PioneerReturn || prevSuppress;
            context.SwitchRoom();
            if (destination == Destination.PioneerReturn && room.ContentRoot != null)
            {
                var arena = room.ContentRoot.AddComponent<CombatSecretArena>();
                arena.Configure(settings, room, true);
            }
            yield return context.WaitForLoading();
            room.SuppressAutomaticWaves = prevSuppress;
            yield return CombatSecretShaft.Fade(0f, 0.3f);
        }
        finally
        {
            Destroy(this);
        }
    }
}
