using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 연구소 던전(광학병기훈련 W1, 2026-11-30 · 2차 2026-12-01 · 3차 2026-12-01) 연결. 진행 로직은 DungeonServerSiege(습격·서버)와
/// 목표 추적기(전투 구역 제압 — RoomClearObjectiveSO)에 두고 여기에는 연결만 둔다.
/// - 상시 서버 홀: 서버 방어 규칙이 있는 던전은 시작 방(서버 홀)을 두 번째 무대(hallStage)에 던전 내내 세워 둔다. 다른 방은 실행 데이터에서 원격 오프셋으로
///   옮겨져 있고(DungeonRunBuilder.OffsetRoom) 주 무대(stage)가 하나씩 세운다 — 그동안 지형은 그 방 셀 ∪ 홀 셀(stage.PinnedCells)이다.
/// - 2차: 서버 = 출구 문. 서버 홀 출구 자리(DungeonExitSlot)에 목표 SO의 출구 문 LabServerGate(PropExitGate + PropServerCore + LabServerGate)가 선다.
///   모든 전투 구역을 제압하면(출구 해금) 습격이 끝나고(Secured — 남은 습격 적은 Player를 노림, 서버 무적), Player가 홀에서 출구 해금 연출을 보면 서버가 문으로 변한다.
///   2026-12-04 사용자: Player가 홀 밖이면 그 자리에서 서버 변신 컷씬(DungeonCutsceneDirector.TryPlayServerReveal — 홀 실시간 영상)으로 보인다.
/// - 3차: 송신기·수신기(귀환 터널)를 지우고 원격 방어로 바꿨다(사용자 3차 — DungeonManager.Remote.cs). 서버 홀 이동은 일반 출입구·텔레포트로 한다.
/// UI 접점: IDungeonServerSource(읽기 전용 + 이벤트), IDungeonRemoteDefenseSource(원격 조종 — Remote.cs).
/// </summary>
public sealed partial class DungeonManager
{
    // ── 상시 서버 홀 ──
    private DungeonRoomStage hallStage;
    private int hallRoom = -1;
    private readonly DungeonServerSiege siege = new DungeonServerSiege();
    private readonly List<PropServerCore> coreBuffer = new List<PropServerCore>();
    private readonly List<PropSiegeHatch> hatchBuffer = new List<PropSiegeHatch>();
    private DungeonServerCctv cctv;
    private int shownRoomsDone = -1, shownRoomsTotal = -1;
    // 9차(2026-12-03 사용자 — '서버실 내부의 전투 소리가 들리는 건 없애 줘, 원격 방어 시설을 이용할 때만'): 홀 소리 차단 판정(SoundManager.WorldMuted에 등록).
    private Func<Vector3, bool> hallMute;
    private const float HallMuteMargin = 4f;
    // 서버 변신 컷씬(2026-12-04): 홀 실시간 시야를 컷씬 감독이 화면 가득 까는 동안(홀 소리를 열고 습격 적 절감을 푼다)과 아직 보이지 못한 컷씬.
    private bool hallShowcase;
    private bool serverRevealPending;

    /// <summary>상시 서버 홀을 쓰는 던전인지.</summary>
    public bool HallMode => floor != null && hallStage != null && hallRoom >= 0;
    /// <summary>지금 방을 세운 무대(서버 홀이면 hallStage).</summary>
    private DungeonRoomStage ActiveStage => hallStage != null && hallRoom >= 0 && currentRoom == hallRoom ? hallStage : stage;
    /// <summary>서버 방어 진행(읽기 전용으로 쓸 것 — 회귀 검사용).</summary>
    public DungeonServerSiege Siege => siege;
    /// <summary>서버 홀 무대(검사용).</summary>
    public DungeonRoomStage HallStage => hallStage;
    /// <summary>서버 홀의 서버 문(출구 자리에 선 LabServerGate, 없으면 null — 검사용).</summary>
    public LabServerGate ServerGate => HallMode && hallStage.Exit is Component exit && exit != null ? exit.GetComponent<LabServerGate>() : null;

    // ── IDungeonServerSource ──
    public bool HasServer => HallMode && siege.Active && siege.Core != null;
    public float ShieldCurrent => HasServer ? siege.Shield : 0f;
    public float ShieldMax => HasServer ? siege.ShieldMax : 0f;
    public float HealthCurrent => HasServer ? siege.Health : 0f;
    public float HealthMax => HasServer ? siege.HealthMax : 0f;
    public DungeonSiegePhase SiegePhase => HasServer ? siege.Phase : DungeonSiegePhase.Dormant;
    public float PhaseTimeRemaining => HasServer ? siege.PhaseTimeRemaining : 0f;
    public int RaidNumber => HasServer ? siege.RaidNumber : 0;
    public int RoomsUntilSiege => HasServer ? siege.RoomsUntilSiege : 0;
    public IReadOnlyList<DungeonRaiderInfo> Raiders => siege.Raiders;
    public int RoomsCleared => HasServer && TracksSectors ? objectives.Done : 0;
    public int RoomsTotal => HasServer && TracksSectors ? objectives.Total : 0;
    public bool PlayerInHall => HallMode && currentRoom == hallRoom && !passing;
    public int HallRoom => HallMode ? hallRoom : -1;
    public Rect HallInterior => HallMode && floor.Room(hallRoom) is DungeonRoomData hall ? hall.interior : default;
    public Texture CctvTexture => cctv != null ? cctv.Texture : null;
    /// <summary>서버 변신 컷씬이 홀 실시간 시야를 쓰는 중인지(검사용).</summary>
    public bool HallShowcaseActive => hallShowcase;
    public Rect CctvLocalRect => cctv != null ? cctv.LocalRect : default;
    public event Action ServerChanged;
    public event Action<DungeonSiegeAlert> Alert;

    // 목표가 전투 구역 제압(방 클리어 집계)인지.
    private bool TracksSectors => floor != null && floor.objective != null && floor.objective.TracksRoomClears && objectives.HasObjective;

    public bool RequestCctvFrame(float aspect = 16f / 9f)
    {
        if (!HasServer) return false;
        EnsureCctv();
        var hall = floor.Room(hallRoom);
        if (cctv == null || hall == null) return false;
        return cctv.Render(hall.interior, Origin(), terrain != null ? terrain.transform : transform, HallViewKit(hall), PlayerInHall, aspect);
    }

    // 홀 밖에서 찍는 CCTV·원격 시야의 배경 키트: 방 설정의 벽면 키트(벽면 방), 없으면(시차 배경 방) 서버 방어 규칙의 CCTV 키트.
    private GameObject HallViewKit(DungeonRoomData hall)
    {
        var kit = hall != null ? hall.ResolveWallKit(Rules) : null;
        return kit != null ? kit : siege.Rules != null ? siege.Rules.cctvWallKit : null;
    }

    // ── 던전 시작·끝 연결 ──
    private void ConfigureLab(WaveCellTerrain cells, Transform looseParent)
    {
        hallStage = new DungeonRoomStage(cells, Origin, looseParent);
    }

    // BeginFloor가 시작 방을 세우기 전에 부른다: 서버 방어 던전이면 hallRoom을 정하고 주 무대에 홀 셀을 붙여 둔다.
    private void PrepareLabFloor(DungeonFloor next, DungeonRoomData start)
    {
        ResetRemote();
        hallRoom = -1;
        shownRoomsDone = shownRoomsTotal = -1;
        if (stage != null) stage.PinnedCells = null;
        if (next == null || start == null || next.settings == null || !next.settings.UsesServerDefense || hallStage == null) return;
        hallRoom = start.Id;
        if (stage != null) stage.PinnedCells = start.cells;
    }

    // BeginFloor가 시작 방(서버 홀)을 세운 뒤: 서버(출구 자리의 서버 문)·해치를 찾아 습격 진행을 시작한다.
    private void BeginLabFloor(DungeonFloor next)
    {
        siege.End(true);
        if (!HallMode) return;
        siege.Begin(this, next.settings.serverDefense);
        var core = FindServerCore();
        hatchBuffer.Clear();
        hallStage.FindInProps(hatchBuffer);
        if (core == null) Debug.LogWarning($"[DungeonManager] 서버 방어 던전인데 시작 방 '{floor.Room(hallRoom)?.node?.template?.name}'에 서버(출구 자리의 LabServerGate — PropServerCore)가 없습니다. 목표 SO의 출구 문과 템플릿 출구 자리를 확인하세요.", this);
        siege.Bind(core, hatchBuffer);
        shownRoomsDone = shownRoomsTotal = -1;
        PushSectorProgress();
        hallMute ??= HallMutedAt;
        SoundManager.WorldMuted = hallMute;
        ServerChanged?.Invoke();
    }

    /// <summary>
    /// 9차: 서버 홀 소리 차단 — Player가 홀(사방 4칸 여백 포함) 밖에 있고 원격 시야로 홀을 보고 있지도 않으면 홀 안의 효과음(습격 적·방어 장치·서버)을
    /// 재생하지 않는다(SoundManager·FeedbackPlayer가 묻는다). 홀에 들어오거나 원격 콘솔로 홀을 보면 다시 들린다. CCTV는 보기만 하므로 소리를 열지 않는다.
    /// UI 소리는 원점(Vector3.zero)이나 UI 캔버스(카메라 앞 100칸 — z가 큼)에서 재생되므로 제외한다(홀이 원점 근처라 원점 소리를 막지 않게).
    /// </summary>
    public bool HallMutedAt(Vector3 world)
    {
        if (this == null || !HallMode || RemoteViewingHall || hallShowcase || world == Vector3.zero || Mathf.Abs(world.z) > 20f) return false;
        var hall = floor.Room(hallRoom);
        var player = GameManager.Instance != null ? GameManager.Instance.Player : null;
        if (hall == null || player == null) return false;
        var origin = (Vector2)Origin();
        var area = new Rect(hall.interior.position + origin - Vector2.one * HallMuteMargin, hall.interior.size + Vector2.one * (HallMuteMargin * 2f));
        // 방 이동 중(passing)이라도 Player가 아직 홀 안이면 막지 않는다(문 연출 소리 보존) — 위치로 판정한다.
        return area.Contains((Vector2)world) && !area.Contains((Vector2)player.transform.position);
    }

    // 서버 코어: 홀 출구 자리에 선 서버 문(2차), 없으면 홀 Prop(1차 배치 호환).
    private PropServerCore FindServerCore()
    {
        if (hallStage == null) return null;
        if (hallStage.Exit is Component exit && exit != null && exit.GetComponent<PropServerCore>() is PropServerCore gateCore) return gateCore;
        coreBuffer.Clear();
        hallStage.FindInProps(coreBuffer);
        return coreBuffer.Count > 0 ? coreBuffer[0] : null;
    }

    private void EndLabFloor(bool graceful)
    {
        if (hallMute != null && SoundManager.WorldMuted == hallMute) SoundManager.WorldMuted = null;
        EndHallShowcase();
        serverRevealPending = false;
        ResetRemote();
        siege.End(true);
        if (hallStage != null) hallStage.Leave(!graceful);
        if (stage != null) stage.PinnedCells = null;
        hallRoom = -1;
        if (cctv != null) cctv.Release();
        ServerChanged?.Invoke();
    }

    // Update 맨 앞(일찍 돌아가는 조건 전 — 습격 시계는 Player가 어느 방에 있든 흐른다).
    private void TickLab()
    {
        // 3차 원격 조종(조건이 깨지면 저절로 끝남)과 모인 변화 알림은 홀 여부와 상관없이 먼저 돌린다.
        TickRemote();
        FlushRemoteChanged();
        if (!HallMode) return;
        siege.Tick(Time.deltaTime);
        PushSectorProgress();
        // 모든 전투 구역 제압(출구 해금) = 습격 끝. 서버가 문으로 변하는 연출은 Player가 홀에서 본다(PushExit — 지연 재생).
        if (siege.Active && !siege.Destroyed && siege.Phase != DungeonSiegePhase.Secured && TracksSectors && objectives.ExitUnlocked)
        {
            siege.Secure();
            Alert?.Invoke(DungeonSiegeAlert.SectorSecured);
            ServerChanged?.Invoke();
            // 2026-12-04 사용자: 홀 밖이면 서버 변신 컷씬. 지금 시작하지 못하면(방 이동·다른 컷씬 중) 조건이 맞을 때 다시 시도한다.
            serverRevealPending = !PlayerInHall;
        }
        if (serverRevealPending) TryServerReveal();
    }

    // 서버 변신 컷씬 시도: 홀에 들어왔거나 이미 보였거나 출구에 들어갔거나 컷씬을 끈 설정이면 그만둔다(홀에서는 기존 지연 재생이 보인다).
    private void TryServerReveal()
    {
        if (!HallMode || cutscenes == null || !cutscenes.ServerRevealEnabled || objectives.ExitEntered || objectives.ExitShownUnlocked || PlayerInHall)
        {
            serverRevealPending = false;
            return;
        }
        if (passing || CutsceneBlocking || IsHalted) return;
        if (remoteWeapon != null) EndRemoteSession(true);
        if (cutscenes.TryPlayServerReveal()) serverRevealPending = false;
    }

    // ── 서버 변신 컷씬 접점(DungeonCutsceneDirector가 부른다) ──

    /// <summary>
    /// 홀 실시간 시야(원격 조종과 같은 카메라 — 메인 카메라 후처리)를 화면 크기로 켠다: 서버 문을 가로 가운데, 서버 전체(바닥 받침 ~ 꼭대기 요람)와 둘레를 담는다.
    /// 그동안 홀 소리를 열고(HallMutedAt·LabFeedback.RemoteListener) 습격 적 절감을 푼다. 텍스처(실패하면 null).
    /// </summary>
    internal Texture BeginHallShowcase()
    {
        if (!HallMode) return null;
        if (hallShowcase) return cctv != null ? cctv.LiveTexture : null;
        if (remoteWeapon != null) EndRemoteSession(true);
        EnsureCctv();
        var hall = floor.Room(hallRoom);
        var gate = ServerGate;
        if (cctv == null || hall == null || gate == null) return null;
        var main = Camera.main;
        float ortho = main != null && main.orthographic ? main.orthographicSize : 0f;
        // 서버 문 루트 = 출구 자리 가운데(바닥 위 3칸). 바닥 아래 1칸 ~ 꼭대기 요람 위(루트 위 6칸), 좌우 6칸.
        Vector2 anchor = gate.transform.position;
        var keep = Rect.MinMaxRect(anchor.x - 6f, anchor.y - 4f, anchor.x + 6f, anchor.y + 6f);
        if (!cctv.BeginLive(hall.interior, Origin(), terrain != null ? terrain.transform : transform, HallViewKit(hall), PlayerInHall,
            new DungeonServerCctv.LiveFrame(anchor, keep), ortho)) return null;
        hallShowcase = true;
        LabFeedback.RemoteListener = cctv.LiveCenter;
        return cctv.LiveTexture;
    }

    /// <summary>홀 실시간 시야 매 프레임(화면 크기 변화 반영).</summary>
    internal void TickHallShowcase()
    {
        if (!hallShowcase || cctv == null) return;
        cctv.TickLive();
        LabFeedback.RemoteListener = cctv.LiveCenter;
    }

    /// <summary>지금 홀 실시간 영상(컷씬 중이 아니면 null).</summary>
    internal Texture HallShowcaseTexture => hallShowcase && cctv != null ? cctv.LiveTexture : null;

    /// <summary>홀 실시간 시야를 끄고 홀 소리를 다시 닫는다(여러 번 불러도 된다).</summary>
    internal void EndHallShowcase()
    {
        if (!hallShowcase) return;
        hallShowcase = false;
        if (remoteWeapon != null) return;
        if (cctv != null) cctv.EndLive();
        LabFeedback.RemoteListener = null;
    }

    /// <summary>
    /// 서버 홀 출구(서버 문)에 지금 진행을 연출과 함께 밀어 넣고 보인 것으로 기록한다(서버 변신 컷씬 — Player가 홀 밖이어도. 홀은 원점에 계속 서 있다).
    /// 서버 문이 없거나 출구가 홀에 없으면 null.
    /// </summary>
    internal PropExitGate RevealHallExit()
    {
        if (!HallMode || !objectives.UsesExit || objectives.ExitRoom != hallRoom) return null;
        var exit = hallStage.Exit;
        if (exit == null) return null;
        int done = objectives.Done, total = objectives.Total;
        bool unlocked = objectives.ExitUnlocked;
        SafeCall(() => exit.SetProgress(done, total, unlocked, false));
        objectives.MarkExitShown(done, unlocked);
        return exit as PropExitGate;
    }

    // 구역 제압 진행을 서버 진행 칸·화면에 밀어 넣는다(바뀐 때만).
    private void PushSectorProgress()
    {
        int done = RoomsCleared, total = RoomsTotal;
        if (done == shownRoomsDone && total == shownRoomsTotal) return;
        shownRoomsDone = done;
        shownRoomsTotal = total;
        if (siege.Core != null) siege.Core.ShowProgress(done, total);
        ServerChanged?.Invoke();
    }

    // ── 방 이동 연결 ──
    // SwapRoom의 방 세우기 부분: 서버 홀로 돌아오면 주 무대를 비우고 홀 셀만 켠다(홀 Prop은 그대로). 아니면 기존 그대로(주 무대 — 홀 셀은 PinnedCells로 함께 켜 둠).
    private void EnterRoomStage(DungeonRoomData room, DungeonRoomState state, Vector2 roomPoint)
    {
        if (HallMode && room.Id == hallRoom)
        {
            stage.Leave(true);
            if (terrain != null) terrain.ShowRoom(room.cells, roomPoint);
            hallStage.ReapplyBackdrop();
            // 홀 출입구는 던전 내내 서 있으므로 들어올 때 잠금·봉인 규칙을 다시 맞춘다.
            hallStage.SetDoorStates(DoorStateFor, true, true);
            return;
        }
        // 폐광 3차 G5a: 함정이 늘 작동하는 층이면 클리어한 방도 함정을 작동 자세로 세운다(HazardsAlwaysOn).
        stage.Enter(room, state, true, roomPoint, DoorStateFor, floor.objective, ExitPrefabFor(room), ArrivalPrefabFor(room), HazardsAlwaysOn);
    }

    // ── IDungeonSiegeHost ──
    bool IDungeonSiegeHost.SiegeClockRunning => floor != null && !floorCleared && waves != null && waves.IsWaveActive && !waves.IsPreparingWave && !WaveHalted();
    int IDungeonSiegeHost.SiegeTier => Mathf.Clamp((int)threat.ThreatLevel, 0, 4);
    int IDungeonSiegeHost.SiegeFirstClears => threat.ClearedRooms;
    // 3차: 원격 콘솔로 서버 홀을 보는 동안에는 '홀에 있음'으로 본다(습격 적 체력바·소리 절감을 푼다).
    bool IDungeonSiegeHost.PlayerInHall => PlayerInHall || RemoteViewingHall || hallShowcase;
    Vector3 IDungeonSiegeHost.SiegeOrigin => Origin();
    int IDungeonSiegeHost.HallRoomId => hallRoom;
    int IDungeonSiegeHost.SiegeFloorSerial => floorSerial;
    DungeonEncounterRulesSO IDungeonSiegeHost.SiegeEncounterRules => floor != null ? floor.EncounterRules : null;
    int IDungeonSiegeHost.SiegeSeed => run != null ? run.Seed ^ (floor != null ? floor.waveIndex * 7919 : 0) : 1;

    EnemyController IDungeonSiegeHost.SpawnRaider(GameObject prefab, Vector3 world)
    {
        if (waves == null || prefab == null) return null;
        // 2차: 기본 등장 연출 없이 즉시(격리 해치 문 연출이 등장을 맡는다 — 사용자 2차 지적 13).
        return waves.SpawnEnemy(new WaveSpawnInfo { prefab = prefab, isRequiredToClear = false, spawnPosition = world - Origin() }, world, true);
    }

    void IDungeonSiegeHost.OnSiegeAlert(DungeonSiegeAlert alert) => Alert?.Invoke(alert);
    void IDungeonSiegeHost.OnServerChanged() => ServerChanged?.Invoke();

    void IDungeonSiegeHost.OnServerDestroyed()
    {
        // 서버 본체 파괴 = 훈련 실패(성적 미흡 자동 패배와 같은 경로 — 결과 확정 뒤 다음 프레임 사망 처리, Wave 정지).
        var tracker = UnityEngine.Object.FindFirstObjectByType<TrainingRunTracker>();
        if (tracker == null || !tracker.FailRun(TrainingFailReason.ServerDestroyed))
        {
            var player = GameManager.Instance != null ? GameManager.Instance.Player : null;
            if (player != null && player.Health != null) player.Health.ForceDeath();
        }
        ServerChanged?.Invoke();
    }

    private void EnsureCctv()
    {
        if (cctv != null || !HallMode) return;
        cctv = new DungeonServerCctv(transform);
    }
}
