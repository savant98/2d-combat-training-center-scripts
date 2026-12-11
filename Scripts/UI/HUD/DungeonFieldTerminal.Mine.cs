using UnityEngine;

/// <summary>
/// 폐광 3차 G7b: 현장 단말기 큰 지도의 폐광 표시(DungeonFieldTerminal partial — 11차 기본안 D33·D34·D37).
/// - 원본이 IDungeonMineMapSource이면 MineMapChanged 때 지도를 다시 만들게 한다(MarkDirty — 열려 있을 때만 실제로 다시 그린다).
///   소환·경유지·하역장 배지는 큰 지도 Map 층이 상세 원본에서 상태를 읽어 그린다(DungeonMapMesh.Mine).
/// - 광차 층(mineCartGraphic — MapArea와 같은 사각형): RefitView 끝에서 모델·보기·원본을 넘긴다. 열린 동안은 게임이 멈춰 있어 매 프레임 갱신은 하지 않는다.
/// - 범례: 폐광 지도가 있으면 광차·소환 지점·경유지·하역장 칸을 켜고 레버 칸을 끈다(목표가 지점 배지로 보인다 — D37 10칸).
/// </summary>
public sealed partial class DungeonFieldTerminal
{
    [Tooltip("폐광 3차: 광차 실시간 위치 층(MapArea와 같은 사각형 — DungeonFieldTerminalMapGraphic MineCarts)")]
    [SerializeField] private DungeonFieldTerminalMapGraphic mineCartGraphic;

    private IDungeonMineMapSource mineSource;

    public DungeonFieldTerminalMapGraphic MineCartGraphic => mineCartGraphic;
    /// <summary>폐광 지도 원본(없으면 null — 검증용).</summary>
    public IDungeonMineMapSource MineSource => mineSource;

    private void BindMine(IDungeonMineMapSource mine)
    {
        if (ReferenceEquals(mineSource, mine)) return;
        if (mineSource != null) mineSource.MineMapChanged -= MarkDirty;
        mineSource = mine;
        if (mineSource != null) mineSource.MineMapChanged += MarkDirty;
        MarkDirty();
    }

    private bool MineAlive()
    {
        if (mineSource == null) return false;
        if (mineSource is Object unityObject && unityObject == null) { mineSource = null; return false; }
        return true;
    }

    private bool MineMapActive => !IsWaveMode && MineAlive() && mineSource.HasMineMap;

    // 광차 층: 지금 모델·보기로 다시 그리게 한다(지도가 없거나 폐광이 아니면 비운다).
    private void RefreshMineCarts()
    {
        if (mineCartGraphic == null) return;
        if (model == null || !MineMapActive)
        {
            if (mineCartGraphic.HasMap || mineCartGraphic.HasMineSource)
            {
                mineCartGraphic.ClearFloor();
                mineCartGraphic.SetMineCarts(null);
            }
            return;
        }
        mineCartGraphic.SetFloor(model, CurrentRoom, view, null, null);
        mineCartGraphic.SetMineCarts(mineSource);
    }

    // 범례 마스크의 폐광 칸: 폐광이면 4칸을 켜고 레버 칸을 끈다. 아니면 4칸을 끈다.
    private int ApplyMineLegend(int mask)
    {
        if (!MineMapActive) return mask & ~DungeonMapMesh.LegendMineMask;
        return (mask | DungeonMapMesh.LegendMineMask) & ~(1 << DungeonMapMesh.LegendLever);
    }
}
