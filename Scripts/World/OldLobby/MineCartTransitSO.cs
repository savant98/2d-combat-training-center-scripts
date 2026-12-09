using System.Collections;
using UnityEngine;

/// <summary>
/// 광차 이동 전환(2026-12-08). 연출 본체는 Scene 루트의 MineCartTransitRide가 맡는다(ScriptableObject는 Scene 개체를 직렬화로 가리킬 수 없다 —
/// ElevatorRideTransitionSO와 같은 구조). 실행 중에 만들어 한 번 쓰고 지운다.
/// - Outbound: 구 로비 정거장에서 타고 오른쪽 갱도로 → 훈련 방 시작 지점 왼쪽 갱도에서 들어와 선다.
/// - Return: 훈련을 마치고 구 로비로(화면을 어둡게 한 뒤 오른쪽 갱도에서 들어와 정거장에 선다).
/// 이동 장치가 없거나 시작하지 못하면 암전 전환으로 대신한다(전환 관리자를 대기 상태에 남기지 않는다).
/// </summary>
public sealed class MineCartTransitSO : RoomTransitionEffectSO
{
    private MineCartTransitRide.Mode mode;
    private MineCartStation station;

    public static MineCartTransitSO Create(MineCartTransitRide.Mode mode, MineCartStation station)
    {
        var effect = CreateInstance<MineCartTransitSO>();
        effect.name = "MineCartTransit_" + mode;
        effect.mode = mode;
        effect.station = station;
        return effect;
    }

    public override IEnumerator Play(RoomTransitionContext context)
    {
        try
        {
            var ride = MineCartTransitRide.Ensure();
            if (ride == null || !ride.Begin(context, mode, station))
            {
                yield return CombatSecretShaft.Fade(1f, .35f);
                context.SwitchRoom();
                yield return context.WaitForLoading();
                yield return CombatSecretShaft.Fade(0f, .5f);
                yield break;
            }
            while (ride != null && ride.IsRiding) yield return null;
            // 보루: 이동이 방을 바꾸지 못하고 끝났으면 여기서 바꾼다.
            if (RoomManager.Instance != null && context.request != null && RoomManager.Instance.CurrentRoom != context.request.targetRoom)
                context.SwitchRoom();
        }
        finally
        {
            Destroy(this);
        }
    }
}
