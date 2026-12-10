using System.Collections.Generic;
using System.Text;
using UnityEngine;

/// <summary>
/// 샘플 회수 목표(최종훈련 W1, 2026-12-08 — 연구소 1차 샘플 목표를 지금 API에 맞춰 되살림). 전투 방의 목표 자리(4×6)에 샘플 보관 장치를 놓고,
/// 그 방을 클리어하면 장치가 열려 상호작용(↑)으로 샘플을 집는다. 방 클리어를 막지 않는다(gatesRoomClear = false — 추격 중 문 잠금이 길어지지 않게).
/// 모두 집으면 시작 방 출구가 해금되고(finish = ExitInStartRoom) 그 문에 들어가야 던전 클리어다. 반납 단계는 없다(집은 수 = 운반 중인 샘플 수).
/// 방 고르기는 레버와 같은 규칙(DungeonObjectiveRoomPicker — 시작에서 멀고 서로 흩어지게).
/// 운반 중인 샘플 수는 추적자 광폭 단계와 등 뒤 캡슐 표시(DungeonManager.Chase)가 읽는다. 샘플을 집을 때 레버 컷씬(출구 미리보기)은 재생하지 않는다(revealCutscene).
/// </summary>
[CreateAssetMenu(menuName = "Training/Dungeon Objective/Sample")]
public sealed class SampleObjectiveSO : DungeonObjectiveSO
{
    [Tooltip("목표 자리에 세울 샘플 보관 장치 Prefab(IDungeonObjectivePoint를 가진 Prop).")]
    public GameObject samplePrefab;
    [Tooltip("놓을 샘플 수.")]
    [Min(1)] public int count = 3;
    [Tooltip("샘플 방이 시작 방에서 떨어져야 하는 최소 BFS 거리.")]
    [Min(0)] public int minStartDistance = 3;
    [Tooltip("최소 거리 = max(minStartDistance, round(이 비율 × 최대 거리)).")]
    [Range(0f, 1f)] public float startDistanceRatio = .4f;
    [Tooltip("샘플 방끼리의 최소 BFS 거리(모자라면 줄여 가며 완화).")]
    [Min(1)] public int minSpacing = 2;
    [Tooltip("휴식 방(Rest 꼬리표)에도 놓을지.")]
    public bool allowRestRooms = false;
    [Tooltip("덧붙인 방(고리·추가 노드)에도 놓을지.")]
    public bool allowAppendedNodes = true;
    [Tooltip("샘플을 집을 때 시작 방 출구 미리보기 컷씬(레버 컷씬)을 재생할지. 끄면 출구는 시작 방에 돌아왔을 때 지연 재생으로 보인다.")]
    public bool revealCutscene = false;

    public SampleObjectiveSO() => ApplyDefaults();

    private void Reset() => ApplyDefaults();

    // 기본 문구·끝내는 방식(새 에셋·Inspector Reset).
    private void ApplyDefaults()
    {
        title = "샘플 회수";
        shortLabel = "SAMPLES";
        color = new Color(1f, .69f, .13f);
        finish = DungeonObjectiveFinish.ExitInStartRoom;
        exitTitle = "시작 구역 출구로 귀환";
        exitShortLabel = "EXIT";
        gatesRoomClear = false;
    }

    public override DungeonObjectiveTargetKind TargetKind => DungeonObjectiveTargetKind.Sample;

    public override string UnitLabel => "샘플";

    public override bool PlaysRevealCutscene => revealCutscene;

    public override bool TryPlace(DungeonObjectivePlanContext context, System.Random rng, List<DungeonObjectiveAssignment> result, StringBuilder notes)
    {
        result.Clear();
        if (samplePrefab == null)
        {
            notes?.AppendLine($"[목표] {name}: 샘플 보관 장치 Prefab(samplePrefab)이 비어 있어 배치하지 않았습니다.");
            return false;
        }
        var picks = new List<DungeonObjectiveRoomPicker.Pick>();
        var rules = new DungeonObjectiveRoomPicker.Rules
        {
            count = Mathf.Max(1, count),
            minStartDistance = minStartDistance,
            startDistanceRatio = startDistanceRatio,
            minSpacing = minSpacing,
            allowRestRooms = allowRestRooms,
            allowAppendedNodes = allowAppendedNodes,
        };
        if (!DungeonObjectiveRoomPicker.TryPick(context, rng, rules, picks, notes, string.IsNullOrEmpty(title) ? name : title)) return false;
        for (int i = 0; i < picks.Count; i++)
            result.Add(new DungeonObjectiveAssignment { room = picks[i].room, slot = picks[i].slot, index = i });
        return true;
    }

    public override GameObject PrefabFor(int index) => samplePrefab;
}
