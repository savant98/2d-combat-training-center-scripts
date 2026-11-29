using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

/// <summary>필수 전투 방을 제압한 뒤 시작 방의 출구를 사용할 수 있게 한다.</summary>
[CreateAssetMenu(menuName = "Training/Dungeon/Room Clear Objective", fileName = "RoomClearObjective")]
public sealed class RoomClearObjectiveSO : DungeonObjectiveSO
{
    public override bool TracksRoomClears => true;

    public override bool TryPlace(DungeonObjectivePlanContext context, System.Random rng,
        List<DungeonObjectiveAssignment> result, StringBuilder notes) => true;

    public override GameObject PrefabFor(int index) => null;
}
