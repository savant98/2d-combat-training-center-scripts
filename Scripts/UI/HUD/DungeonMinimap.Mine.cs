using UnityEngine;

/// <summary>
/// 폐광 3차 G7b: 미니맵 '지금 방 자세히'의 폐광 표시(DungeonMinimap partial — 11차 기본안 D34·D35·D38).
/// - 원본이 IDungeonMineMapSource이면 MineMapChanged 때 표식 층만 다시 만든다(소환·경유지·하역장 배지 상태 — RefreshMarks).
/// - 광차 표식 층 MineCart0~2(최대 3대): 매 프레임 지금 방에 있는 광차의 자리를 anchoredPosition으로만 옮기고,
///   Mesh는 상태·화물·방향이 바뀔 때만 다시 만든다(DungeonMinimapDetailGraphic.SetMineCart). 터널 대기는 알파 55%, 없으면 알파 0.
///   제자리 정박 광차·파손·퇴역은 원본이 내지 않는다. 층이 Prefab에 없으면 실행 때 Player 핑 앞에 만든다. 할당 없음.
/// </summary>
public sealed partial class DungeonMinimap
{
    /// <summary>지금 방에 그리는 광차 표식 최대 수(= 광차 층 수).</summary>
    public const int MineCartLayerCount = 3;
    /// <summary>광차 층 크기(px) — 가운데 기준, 진행 방향 꺾쇠까지 들어오는 가로 44 × 세로 22.</summary>
    public static readonly Vector2 MineCartLayerSize = new Vector2(44f, 22f);

    [Tooltip("폐광 3차: 지금 방 광차 표식 층(최대 3대 — 비어 있으면 실행 때 만든다)")]
    [SerializeField] private DungeonMinimapDetailGraphic[] mineCartLayers;

    private IDungeonMineMapSource mineSource;
    private int mineCartsShown;

    /// <summary>폐광 지도 원본(없으면 null)·지금 그린 광차 수·광차 층(검증용).</summary>
    public IDungeonMineMapSource MineSource => mineSource;
    public int MineCartsShown => mineCartsShown;
    public int MineCartLayerTotal => mineCartLayers != null ? mineCartLayers.Length : 0;
    public DungeonMinimapDetailGraphic MineCartLayer(int index) =>
        mineCartLayers != null && index >= 0 && index < mineCartLayers.Length ? mineCartLayers[index] : null;

    /// <summary>폐광 지도 원본을 연결한다(같은 원본이면 그대로). null이면 끊는다.</summary>
    public void BindMine(IDungeonMineMapSource mine)
    {
        EnsureInit();
        if (ReferenceEquals(mineSource, mine)) return;
        UnbindMine();
        mineSource = mine;
        if (mineSource != null) mineSource.MineMapChanged += OnMineMapChanged;
        RefreshMarks();
    }

    private void UnbindMine()
    {
        if (mineSource != null) mineSource.MineMapChanged -= OnMineMapChanged;
        mineSource = null;
        HideMineCarts();
    }

    private void OnMineMapChanged() => RefreshMarks();

    private bool MineAlive()
    {
        if (mineSource == null) return false;
        if (mineSource is Object unityObject && unityObject == null) { mineSource = null; return false; }
        return true;
    }

    // EnsureInit: 광차 층이 Prefab에 없으면 만든다(가운데 기준 MineCartLayerSize, Player 핑·Player 점 아래에 그린다).
    private void EnsureMineLayers()
    {
        if (map == null) return;
        if (mineCartLayers == null || mineCartLayers.Length != MineCartLayerCount)
        {
            var old = mineCartLayers;
            mineCartLayers = new DungeonMinimapDetailGraphic[MineCartLayerCount];
            if (old != null)
                for (int i = 0; i < Mathf.Min(old.Length, MineCartLayerCount); i++) mineCartLayers[i] = old[i];
        }
        for (int i = 0; i < MineCartLayerCount; i++)
        {
            if (mineCartLayers[i] != null) continue;
            var layer = CreateDetailLayer(map, "MineCart" + i, DungeonMinimapDetailGraphic.Part.MineCart, true);
            layer.rectTransform.sizeDelta = MineCartLayerSize;
            var above = pingLayer != null ? pingLayer.transform : playerLayer != null ? playerLayer.transform : null;
            if (above != null && above.parent == layer.transform.parent) layer.transform.SetSiblingIndex(above.GetSiblingIndex());
            mineCartLayers[i] = layer;
        }
    }

    private void HideMineCarts()
    {
        mineCartsShown = 0;
        if (mineCartLayers == null) return;
        for (int i = 0; i < mineCartLayers.Length; i++)
            if (mineCartLayers[i] != null) mineCartLayers[i].canvasRenderer.SetAlpha(0f);
    }

    // Advance: 지금 방 광차 표식(자리·알파만 — 모양이 바뀔 때만 Mesh). 방 밖 자리는 가장자리로 붙인다(Player 점과 같은 규칙).
    private void UpdateMineCarts()
    {
        if (mineCartLayers == null || mineCartLayers.Length == 0) return;
        int shown = 0;
        if (detailMode && detailRef != null && roomLayer != null && MineAlive() && mineSource.HasMineMap)
        {
            var area = roomLayer.rectTransform.rect;
            float waiting = DungeonMapMesh.Style.Default.mineWaitingAlpha;
            int count = mineSource.MapCartCount;
            for (int j = 0; j < count && shown < mineCartLayers.Length; j++)
            {
                if (!mineSource.TryGetMapCart(j, out var cart) || cart.room != detailRoom) continue;
                var layer = mineCartLayers[shown];
                if (layer == null) break;
                var p = detailView.ToScreen(cart.local);
                p.x = Mathf.Clamp(p.x, area.xMin + 4f, area.xMax - 4f);
                p.y = Mathf.Clamp(p.y, area.yMin + 4f, area.yMax - 4f);
                var anchored = p - area.center;
                var rt = layer.rectTransform;
                if ((rt.anchoredPosition - anchored).sqrMagnitude > 1e-4f) rt.anchoredPosition = anchored;
                layer.SetMineCart(cart.state, cart.cargo, cart.facing);
                layer.canvasRenderer.SetAlpha(cart.state == DungeonMineMapCartState.Waiting ? waiting : 1f);
                shown++;
            }
        }
        for (int i = shown; i < mineCartLayers.Length; i++)
            if (mineCartLayers[i] != null) mineCartLayers[i].canvasRenderer.SetAlpha(0f);
        mineCartsShown = shown;
    }
}
