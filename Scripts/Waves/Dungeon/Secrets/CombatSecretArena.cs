using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Pioneer 결투장의 도착 해치와 보스 처치 후속 시퀀스, 우측 확장 방 개방을 담당한다(아래 좌표는 오른쪽 벽 x = 60 기준).
/// 1) 입장 지점 위 천장에 도착 해치를 놓는다. 해치 낙하로 들어오면 열려 있다가 착지 뒤 닫히고, 승강기로 다시 들어오면 닫혀 있다.
/// 2) Pioneer 처치 시 보스 HUD를 확실히 닫고 공식 훈련 종료 메시지(StartTrainingCompletePanelEffect)와 전투 시퀀스 종료를 실행한다.
/// 3) 결투장 오른쪽 벽(x 60..62, y 0..4)을 열어 별도의 대형 승강기 홀(x 63..98, y 0..14)을 만든다.
/// 4) 승강기 위 천장에는 수직 승강로(x 73..78, y 15..20)를 비우고, 그 위 지붕은 결투장 본체와 같은 높이까지 채워 통로가 지나는 지형이 이어지게 한다.
/// 5) 우측 끝 통로(x 99..101, y 0..6)에 SECTOR 02 카드 리더 문(미리보기 장치 안의 Sector02Door)을 둔다. 관리자 카드키로 열면(2026-12-08)
///    그 너머 복도(x 102..118, y 0..12) 끝의 통로(OldLobbyPassage)가 구 로비로 이어진다. 열기 전에는 막는 충돌체로 진입할 수 없다.
/// 6) 홀이 열리면 승강기 자리를 목표 마커로 알리고(던전 출구와 같은 마커), Player가 홀로 들어오면 보스방 쪽 입구를 무너뜨린다(CombatSecretCollapse).
///    승강기로 다시 들어오면 입구는 이미 무너져 있고 마커는 켜지 않는다.
/// </summary>
public sealed class CombatSecretArena : MonoBehaviour, IDungeonObjectiveTargets
{
    private const int DefaultWallX = 60;
    private const int DoorYMin = 0, DoorYMax = 4;
    private const int HallInYMin = 0, HallInYMax = 14;
    private const int ShaftYMin = 15, ShaftYMax = 20;
    private const int PreviewDoorYMin = 0, PreviewDoorYMax = 6;
    private const int PreviewInYMin = 0, PreviewInYMax = 12;
    private const int WallThickness = 3;
    private const int DefaultRockTop = 29;
    private const float DefaultCeiling = 17f;
    // 승강기 바닥에서 마커까지의 높이(케이지 지붕 4.85칸 위).
    private const float LiftMarkerHeight = 5f;

    private int rightWallX = DefaultWallX;
    public int RightWallX => rightWallX;
    public int DoorXMin => rightWallX;
    public int DoorXMax => rightWallX + 2;
    public int HallInXMin => rightWallX + 3;
    public int HallInXMax => rightWallX + 38;
    public int ShaftXMin => rightWallX + 13;
    public int ShaftXMax => rightWallX + 18;
    public int PreviewDoorXMin => rightWallX + 39;
    public int PreviewDoorXMax => rightWallX + 41;
    public int PreviewInXMin => rightWallX + 42;
    public int PreviewInXMax => rightWallX + 58;

    public Vector2 LiftLocalPosition => new(rightWallX + 16f, 0f);
    public Vector2 RevisitLocalPosition => new(rightWallX + 16f, 0.06f);
    public Vector2 NextWingPreviewLocalPosition => new(rightWallX + 40f, 0f);
    /// <summary>
    /// 구 로비에서 돌아왔을 때 Player가 서는 SECTOR 02 복도 자리(문 안쪽, 구 로비로 가는 통로 트리거와 떨어진 곳).
    /// Player 원점 기준이다(바닥 위 0.75칸 + 여유 0.01 — 바닥에 겹쳐 놓고 모터가 밀어 올리게 하지 않는다).
    /// </summary>
    public Vector2 Sector02ArrivalLocal => new(rightWallX + 49.5f, 0.76f);

    private CombatSecretEventSO settings;
    private Room room;
    private WaveManager waves;
    private WaveCellTerrain terrain;
    private CombatSecretLift lift;
    private CombatSecretArrivalHatch arrivalHatch;
    private GameObject nextWingPreview;
    private CombatSecretCollapse entranceCollapse;
    private GameObject liftMarkers;
    private DungeonObjectiveTarget[] liftTargets = Array.Empty<DungeonObjectiveTarget>();
    private Coroutine clearSequence;
    private bool rightRoomOpened;
    private bool completionBannerShown;
    private bool bossHudCleared;
    private Vector2 pendingAnchorLocal;
    private bool pendingOpenRoom;
    private int rockTop = DefaultRockTop;
    private float ceiling = DefaultCeiling;
    private WaveMapCell[] plannedCells;
    private List<WaveMapCell> plannedAdditions;

    public bool IsRightRoomOpened => rightRoomOpened;
    public bool CompletionBannerShown => completionBannerShown;
    public bool BossHudCleared => bossHudCleared;
    public CombatSecretLift ReturnLift => lift;
    public CombatSecretArrivalHatch ArrivalHatch => arrivalHatch;
    public GameObject NextWingPreview => nextWingPreview;
    /// <summary>SECTOR 02 카드 리더 문(미리보기 장치 안). 장치가 아직 없으면 null.</summary>
    public Sector02Door Sector02Door => nextWingPreview != null ? nextWingPreview.GetComponentInChildren<Sector02Door>(true) : null;
    public CombatSecretCollapse EntranceCollapse => entranceCollapse;
    public GameObject LiftMarkers => liftMarkers;
    /// <summary>목표 마커가 읽는 승강기 자리. 처치 뒤 홀이 열렸을 때만 있다.</summary>
    public IReadOnlyList<DungeonObjectiveTarget> CurrentTargets => liftTargets;
    public event Action TargetsChanged;
    internal WaveCellTerrain Terrain => terrain;
    /// <summary>결투장 본체와 승강기 홀 지붕이 끝나는 높이(월드).</summary>
    public float RockTopY => Origin().y + rockTop;

    /// <summary>
    /// revisit: 승강기로 다시 들어왔을 때(보스 없음). suppressLiftCarSpawn: 이동 연출이 케이지를 몰고 오는 중이라 승강기만 세워 두고,
    /// 우측 홀은 그 연출이 어두운 구간에서 PrepareRightRoom·EnsureRightRoomOpened로 연다.
    /// </summary>
    internal void Configure(CombatSecretEventSO asset, Room targetRoom, bool revisit, bool suppressLiftCarSpawn = false)
    {
        Bind(asset, targetRoom);
        PlaceArrivalHatch(!revisit);

        if (revisit)
        {
            pendingAnchorLocal = RevisitLocalPosition;
            pendingOpenRoom = true;
            if (!suppressLiftCarSpawn) TryOpenRightLiftRoom(RevisitLocalPosition);
            PlaceLift(!suppressLiftCarSpawn, suppressLiftCarSpawn);
            PlaceNextWingPreview();
            PlaceEntranceCollapse(true);
            if (!suppressLiftCarSpawn)
            {
                var point = Origin() + (Vector3)RevisitLocalPosition;
                var player = GameManager.Instance?.Player;
                player?.ResetPlayerPosition(point);
            }
        }
        else if (waves != null)
        {
            waves.OnAllWavesCleared += OpenEscape;
        }
    }

    /// <summary>
    /// 구 로비에서 SECTOR 02 통로로 돌아왔을 때(2026-12-08): 승강기 재방문과 같은 구성(보스 없음·입구 무너짐)에 승강기는 케이지가 정박한 채로 세운다
    /// (돌아온 Player가 그 승강기로 Lobby에 갈 수 있게). 우측 홀은 입장 로딩이 끝난 뒤 PrepareRightRoom·EnsureRightRoomOpened로 열고(지형 준비가 로딩 뒤에 된다),
    /// Player는 PlacePlayerAtSector02로 SECTOR 02 복도에 세운다. 둘 다 통로 전환(OldLobbyPassageTransitSO)이 화면이 어두운 동안 부른다.
    /// </summary>
    internal void ConfigureSector02Return(CombatSecretEventSO asset, Room targetRoom)
    {
        Bind(asset, targetRoom);
        PlaceArrivalHatch(false);
        pendingAnchorLocal = Sector02ArrivalLocal;
        pendingOpenRoom = true;
        PlaceLift(true, false);
        PlaceNextWingPreview();
        PlaceEntranceCollapse(true);
    }

    /// <summary>Player를 SECTOR 02 복도(문 안쪽)에 세우고 방 카메라를 그 자리로 바로 옮긴다.</summary>
    internal void PlacePlayerAtSector02()
    {
        var player = GameManager.Instance != null ? GameManager.Instance.Player : null;
        if (player == null) return;
        player.ResetPlayerPosition(Origin() + (Vector3)Sector02ArrivalLocal);
        if (room != null && room.VirtualCamera != null) room.VirtualCamera.PreviousStateIsValid = false;
    }

    private void Bind(CombatSecretEventSO asset, Room targetRoom)
    {
        settings = asset;
        room = targetRoom;
        waves = targetRoom != null ? targetRoom.WaveManager : null;
        terrain = GetComponent<WaveCellTerrain>();
        if (terrain == null && waves != null) terrain = waves.GetComponentInParent<WaveCellTerrain>();
        if (waves != null) waves.SuppressCompletionPortal = true;
        ResolveRightWallX();
        ResolveRock();
    }

    private void ResolveRightWallX()
    {
        if (waves != null && waves.Data != null)
        {
            var layout = WaveRoomState.LayoutAt(waves.Data, 0);
            if (layout.bounds.width > 1f)
            {
                rightWallX = Mathf.RoundToInt(layout.bounds.xMax);
                return;
            }
        }
        rightWallX = DefaultWallX;
    }

    // 결투장 천장 높이와 그 위 지형의 윗면. 도착 해치·승강로가 지나는 두께를 여기서 읽는다.
    private void ResolveRock()
    {
        if (waves == null || waves.Data == null) return;
        var bounds = WaveRoomState.LayoutAt(waves.Data, 0).bounds;
        if (bounds.height > 1f) ceiling = bounds.yMax;
        int top = int.MinValue;
        foreach (var cell in WaveCellState.Initial(waves.Data, 0))
            if (cell.kind == WaveCellKind.Platform) top = Mathf.Max(top, cell.position.y + 1);
        if (top > ceiling) rockTop = top;
    }

    private void PlaceArrivalHatch(bool open)
    {
        var host = room != null ? room.GetComponent<TrainingRoomHost>() : null;
        if (arrivalHatch != null || settings == null || settings.arrivalHatch == null || host == null || host.entryPoint == null) return;
        var at = new Vector3(host.entryPoint.position.x, Origin().y + ceiling, 0f);
        arrivalHatch = Instantiate(settings.arrivalHatch, at, Quaternion.identity, transform);
        arrivalHatch.Configure(RockTopY, open);
    }

    internal void EnsureRightRoomOpened()
    {
        if (rightRoomOpened) return;
        ResolveRightWallX();
        TryOpenRightLiftRoom(pendingOpenRoom ? pendingAnchorLocal : RevisitLocalPosition);
        if (lift == null) PlaceLift(false, true);
        PlaceNextWingPreview();
    }

    private Vector3 Origin()
    {
        if (terrain != null) return terrain.transform.position;
        return waves != null && waves.SpawnRoot != null ? waves.SpawnRoot.position : transform.position;
    }

    private void OpenEscape()
    {
        if (clearSequence != null) return;
        clearSequence = StartCoroutine(PioneerClearSequence());
    }

    private IEnumerator PioneerClearSequence()
    {
        // 홀을 여는 순간이 끊기지 않도록 처치 여운 동안 지형 칸을 나눠 만들어 둔다.
        StartCoroutine(PrepareRightRoom());
        DataManager.Instance.CompleteEvent(CombatSecretEventSO.PioneerClearedEvent);
        room?.ResetBossEntryCamera();
        var ui = UIManager.Instance;
        ui?.HideWarningLine();

        // 보스 처치 여운 뒤 보스 HUD를 확실히 닫고 공식 훈련 종료 메시지를 재생한다.
        yield return new WaitForSeconds(1.2f);
        var player = GameManager.Instance != null ? GameManager.Instance.Player : null;
        if (player != null && player.Health != null && player.Health.IsDead) yield break;

        if (ui != null)
        {
            ui.ShowBossHP(false);
            bossHudCleared = true;
            ui.StartTrainingCompletePanelEffect();
            completionBannerShown = true;
        }

        yield return new WaitForSeconds(1.5f);
        if (player != null && player.Health != null && player.Health.IsDead) yield break;

        Vector2 anchor = player != null ? (Vector2)(player.transform.position - Origin()) : new Vector2(rightWallX - 6f, 1f);
        TryOpenRightLiftRoom(anchor);
        if (settings != null && settings.openSound != null && settings.openSound.clip != null && SoundManager.Instance != null)
            SoundManager.Instance.PlaySound(settings.openSound, Origin() + new Vector3(DoorXMin, 2f, 0f));
        PlaceNextWingPreview();
        PlaceLift(false, false);
        PlaceEntranceCollapse(false);
        ShowLiftMarker();
        clearSequence = null;
    }

    /// <summary>우측 홀에 더할 지형 칸을 여러 프레임에 나눠 미리 만든다. 화면에는 나타나지 않고, 여는 것은 TryOpenRightLiftRoom이 한 번에 한다.</summary>
    internal IEnumerator PrepareRightRoom()
    {
        if (rightRoomOpened || !PlanRightRoom()) yield break;
        foreach (var step in terrain.RegisterCellsInSteps(plannedAdditions, true)) yield return step;
    }

    private void TryOpenRightLiftRoom(Vector2 anchorLocal)
    {
        if (rightRoomOpened || !PlanRightRoom()) return;
        rightRoomOpened = true;
        pendingOpenRoom = false;
        terrain.RegisterCells(plannedAdditions);
        terrain.ShowRoom(plannedCells, anchorLocal);
        RaycastMotor2D.InvalidateAttackQuerySync();
    }

    private bool PlanRightRoom()
    {
        if (plannedCells != null) return true;
        if (terrain == null || !terrain.IsPreloaded || waves == null || waves.Data == null) return false;
        ResolveRightWallX();

        var baseCells = WaveCellState.Initial(waves.Data, 0);
        var extended = new List<WaveMapCell>(baseCells.Length + 1024);
        var added = new List<WaveMapCell>(1024);
        var occupied = new HashSet<Vector2Int>();
        int wallStyle = baseCells.Length > 0 ? baseCells[0].style : 0;

        // 1. 기존 Pioneer 결투장 셀에서 우측 대형 승강기 홀로 이어지는 통로를 비운다.
        for (int i = 0; i < baseCells.Length; i++)
        {
            var c = baseCells[i];
            if (c.position.x >= DoorXMin && c.position.x <= DoorXMax
                && c.position.y >= DoorYMin && c.position.y <= DoorYMax)
                continue;
            extended.Add(c);
            occupied.Add(c.position);
        }

        // 2. 우측 대형 승강기 홀 + 천장 수직 승강로 + 우측 신규 훈련 구역 통로·미리보기 공간의 외곽 지형을 구성한다.
        bool IsOpenInterior(int x, int y)
        {
            if (x >= DoorXMin && x <= DoorXMax && y >= DoorYMin && y <= DoorYMax) return true;
            if (x >= HallInXMin && x <= HallInXMax && y >= HallInYMin && y <= HallInYMax) return true;
            if (x >= ShaftXMin && x <= ShaftXMax && y >= ShaftYMin && y <= ShaftYMax) return true;
            if (x >= PreviewDoorXMin && x <= PreviewDoorXMax && y >= PreviewDoorYMin && y <= PreviewDoorYMax) return true;
            if (x >= PreviewInXMin && x <= PreviewInXMax && y >= PreviewInYMin && y <= PreviewInYMax) return true;
            return false;
        }

        void AddWallBox(int x0, int x1, int y0, int y1)
        {
            for (int y = y0; y <= y1; y++)
            {
                for (int x = x0; x <= x1; x++)
                {
                    if (IsOpenInterior(x, y)) continue;
                    var pos = new Vector2Int(x, y);
                    if (!occupied.Add(pos)) continue;
                    var cell = new WaveMapCell { position = pos, kind = WaveCellKind.Platform, group = 0, style = wallStyle };
                    extended.Add(cell);
                    added.Add(cell);
                }
            }
        }

        // 대형 승강기 홀 외곽 벽
        AddWallBox(DoorXMin, HallInXMax + WallThickness, HallInYMin - WallThickness, HallInYMax + WallThickness);
        // 천장 수직 승강로 외곽 벽(승강로 좌우·최상단 마감 — 케이블·케이지가 플랫폼에 막히지 않음)
        AddWallBox(ShaftXMin - WallThickness, ShaftXMax + WallThickness, ShaftYMin, ShaftYMax + WallThickness);
        // 홀 지붕: 결투장 본체와 같은 높이까지 채운다. 통로가 지나는 지형이 두 방에서 같은 높이에 끝나 어둠으로 똑같이 이어진다.
        AddWallBox(HallInXMin, HallInXMax + WallThickness, HallInYMax + WallThickness + 1, rockTop - 1);
        // 우측 신규 훈련 구역 미리보기 방 외곽 벽
        AddWallBox(PreviewDoorXMin, PreviewInXMax + WallThickness, PreviewInYMin - WallThickness, PreviewInYMax + WallThickness);

        plannedAdditions = added;
        plannedCells = extended.ToArray();
        return true;
    }

    private void PlaceLift(bool docked, bool suppressCarSpawn)
    {
        if (lift != null || settings == null) return;
        var at = Origin() + (Vector3)LiftLocalPosition;
        var prefab = settings.arenaReturnLiftModel != null ? settings.arenaReturnLiftModel : settings.lobbyLiftModel;
        if (prefab == null) return;
        var model = Instantiate(prefab, at, Quaternion.identity, transform);
        if (model.TryGetComponent(out lift)) lift.ConfigureArena(settings, RockTopY, docked, suppressCarSpawn);
    }

    private void PlaceNextWingPreview()
    {
        if (nextWingPreview != null || settings == null || settings.nextWingPreviewModel == null) return;
        var at = Origin() + (Vector3)NextWingPreviewLocalPosition;
        nextWingPreview = Instantiate(settings.nextWingPreviewModel, at, Quaternion.identity, transform);
    }

    // 보스방과 홀 사이의 문. collapsed가 아니면 Player가 홀로 들어올 때 무너진다.
    private void PlaceEntranceCollapse(bool collapsed)
    {
        if (entranceCollapse != null || settings == null || settings.entranceCollapse == null) return;
        var at = Origin() + new Vector3(DoorXMin, DoorYMin, 0f);
        entranceCollapse = Instantiate(settings.entranceCollapse, at, Quaternion.identity, transform);
        if (collapsed) entranceCollapse.ShowCollapsed();
        else entranceCollapse.Arm();
    }

    // 던전 출구와 같은 목표 마커로 승강기를 알린다. 화면 밖이면 가장자리 화살, 화면 안이면 승강기 위에 뜨고 키 안내가 보이면 숨는다.
    private void ShowLiftMarker()
    {
        var rules = DungeonRulesSO.Default;
        if (liftMarkers != null || lift == null || rules == null) return;
        liftMarkers = DungeonUiPlacement.Instantiate(rules.objectiveMarkersPrefab, DungeonUiPlacement.Slot.AfterScoreboard);
        if (liftMarkers == null) return;
        liftTargets = new[]
        {
            new DungeonObjectiveTarget(lift.transform.position + Vector3.up * LiftMarkerHeight,
                DungeonObjectiveTargetKind.Exit, DungeonObjectiveTargetState.Ready, 0),
        };
        foreach (var markers in liftMarkers.GetComponentsInChildren<IDungeonObjectiveTargetsView>(true)) markers.Bind(this);
        TargetsChanged?.Invoke();
    }

    private void OnDisable()
    {
        if (clearSequence != null) { StopCoroutine(clearSequence); clearSequence = null; }
        if (waves != null)
        {
            waves.OnAllWavesCleared -= OpenEscape;
            waves.SuppressCompletionPortal = false;
        }
        var ui = UIManager.Instance;
        if (ui != null)
        {
            ui.ShowBossHP(false);
            ui.HideWarningLine();
        }
        if (arrivalHatch != null) Destroy(arrivalHatch.gameObject);
        if (lift != null) Destroy(lift.gameObject);
        if (nextWingPreview != null) Destroy(nextWingPreview);
        if (entranceCollapse != null) Destroy(entranceCollapse.gameObject);
        if (liftMarkers != null) Destroy(liftMarkers);
        Destroy(this);
    }
}
