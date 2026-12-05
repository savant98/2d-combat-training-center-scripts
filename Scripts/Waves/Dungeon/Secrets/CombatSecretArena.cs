using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Pioneer 결투장의 보스 처치 후속 시퀀스와 우측 확장 방 개방을 담당한다.
/// 1) Pioneer 처치 시 보스 HUD를 확실히 닫고 공식 훈련 종료 메시지(StartTrainingCompletePanelEffect)와 전투 시퀀스 종료를 실행한다.
/// 2) 기존 Pioneer 방 오른쪽 벽(x 30..32, y 0..4)을 열어 별도의 대형 승강기 홀(x 33..68, y 0..14)을 생성한다.
/// 3) 승강기 위치(x 46, y 0) 위 천장에 수직 승강로 개구부(x 43..48, y 15..20)를 파서 케이블과 케이지가 플랫폼에 가로막히지 않고 수직으로 이어지게 한다.
/// 4) 우측 끝 통로(x 69..71, y 0..6) 너머로 새로운 훈련 구역 공간(x 72..88, y 0..12)과 봉쇄된 미리보기 장치를 배치한다(비상호작용·진입 불가).
/// </summary>
public sealed class CombatSecretArena : MonoBehaviour
{
    private const int DefaultWallX = 60;
    private const int DoorYMin = 0, DoorYMax = 4;
    private const int HallInYMin = 0, HallInYMax = 14;
    private const int ShaftYMin = 15, ShaftYMax = 20;
    private const int PreviewDoorYMin = 0, PreviewDoorYMax = 6;
    private const int PreviewInYMin = 0, PreviewInYMax = 12;
    private const int WallThickness = 3;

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

    private CombatSecretEventSO settings;
    private Room room;
    private WaveManager waves;
    private WaveCellTerrain terrain;
    private CombatSecretLift lift;
    private GameObject nextWingPreview;
    private Coroutine clearSequence;
    private bool rightRoomOpened;
    private bool completionBannerShown;
    private bool bossHudCleared;
    private Vector2 pendingAnchorLocal;
    private bool pendingOpenRoom;

    public bool IsRightRoomOpened => rightRoomOpened;
    public bool CompletionBannerShown => completionBannerShown;
    public bool BossHudCleared => bossHudCleared;
    public CombatSecretLift ReturnLift => lift;
    public GameObject NextWingPreview => nextWingPreview;

    internal void Configure(CombatSecretEventSO asset, Room targetRoom, bool revisit, bool suppressLiftCarSpawn = false)
    {
        settings = asset;
        room = targetRoom;
        waves = targetRoom != null ? targetRoom.WaveManager : null;
        terrain = GetComponent<WaveCellTerrain>();
        if (terrain == null && waves != null) terrain = waves.GetComponentInParent<WaveCellTerrain>();
        if (waves != null) waves.SuppressCompletionPortal = true;
        ResolveRightWallX();

        if (revisit)
        {
            pendingAnchorLocal = RevisitLocalPosition;
            pendingOpenRoom = true;
            TryOpenRightLiftRoom(RevisitLocalPosition);
            PlaceLift(!suppressLiftCarSpawn, suppressLiftCarSpawn);
            PlaceNextWingPreview();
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
        clearSequence = null;
    }

    private void TryOpenRightLiftRoom(Vector2 anchorLocal)
    {
        if (rightRoomOpened) return;
        if (terrain == null || !terrain.IsPreloaded || waves == null || waves.Data == null) return;
        ResolveRightWallX();
        rightRoomOpened = true;
        pendingOpenRoom = false;

        var baseCells = WaveCellState.Initial(waves.Data, 0);
        var extended = new List<WaveMapCell>(baseCells.Length + 640);
        var added = new List<WaveMapCell>(640);
        var occupied = new HashSet<Vector2Int>();
        int wallStyle = baseCells.Length > 0 ? baseCells[0].style : 0;

        // 1. 기존 Pioneer 결투장 셀에서 우측 대형 승강기 홀로 이어지는 통로(x 30..32, y 0..4)를 비운다.
        for (int i = 0; i < baseCells.Length; i++)
        {
            var c = baseCells[i];
            if (c.position.x >= DoorXMin && c.position.x <= DoorXMax
                && c.position.y >= DoorYMin && c.position.y <= DoorYMax)
                continue;
            extended.Add(c);
            occupied.Add(c.position);
        }

        // 2. 우측 대형 승강기 홀(x 33..68, y 0..14) + 천장 수직 승강로(x 43..48, y 15..20)
        //    + 우측 신규 훈련 구역 통로(x 69..71, y 0..6) & 미리보기 공간(x 72..88, y 0..12) 외곽 지형을 구성한다.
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
        // 우측 신규 훈련 구역 미리보기 방 외곽 벽
        AddWallBox(PreviewDoorXMin, PreviewInXMax + WallThickness, PreviewInYMin - WallThickness, PreviewInYMax + WallThickness);

        terrain.RegisterCells(added);
        terrain.ShowRoom(extended.ToArray(), anchorLocal);
        RaycastMotor2D.InvalidateAttackQuerySync();
    }

    private void PlaceLift(bool docked, bool suppressCarSpawn)
    {
        if (lift != null || settings == null) return;
        var at = Origin() + (Vector3)LiftLocalPosition;
        var prefab = settings.arenaReturnLiftModel != null ? settings.arenaReturnLiftModel : settings.lobbyLiftModel;
        if (prefab == null) return;
        var model = Instantiate(prefab, at, Quaternion.identity, transform);
        if (model.TryGetComponent(out lift)) lift.ConfigureArena(settings, docked, suppressCarSpawn);
    }

    private void PlaceNextWingPreview()
    {
        if (nextWingPreview != null || settings == null || settings.nextWingPreviewModel == null) return;
        var at = Origin() + (Vector3)NextWingPreviewLocalPosition;
        nextWingPreview = Instantiate(settings.nextWingPreviewModel, at, Quaternion.identity, transform);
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
        if (lift != null) Destroy(lift.gameObject);
        if (nextWingPreview != null) Destroy(nextWingPreview);
        Destroy(this);
    }
}
