using System;
using System.Text;
using TMPro;
using UnityEngine;

/// <summary>
/// 던전 추격(최종훈련 W1, 2026-12-08) 연결. 상태 기계는 순수 C# <see cref="DungeonChase"/>에 두고, 여기에는 실물(추적자 적)·출입구·연출·HUD 연결만 둔다.
/// - 규칙: 지금 층 설정(DungeonWaveSettings.chase)에 <see cref="DungeonChaseRulesSO"/>가 있으면 BeginFloor에서 감독을 만든다. 없으면 아무것도 하지 않는다.
/// - 실물: 추적자는 Player와 같은 방에 있을 때만 있다(모든 방이 같은 원점에 서므로). Player 방 출입구 안쪽(StandPoint보다 조금 더 안, 바닥 위)에
///   WaveManager.SpawnEnemy(처치 필수 아님, 등장 연출 없음)로 내고 루트의 <see cref="IDungeonPursuer"/>에 광폭 단계·나온 방향을 알린다.
///   방 교체(SwapRoom)·출구 미리보기·컷씬·층 정리·재도전 때 TargetOverride를 비우고 EnemyPool.Despawn으로 거둔다(수명 번호로 같은 개체인지 확인).
/// - 잠긴 방: 추적자가 문을 다 두드리면 잠금을 풀고(state.locked = false + 출입구 열림) 그 방을 '추적자가 연 방'으로 기록한다. 방은 미클리어로 남고 적 구성은 계속 싸운다.
///   기록된 방은 출입구 통과 조건(DungeonManager.Update)을 미클리어여도 통과시키고(ChaseOpened), Player가 떠나면 기록을 지운다(다시 들어오면 평소처럼 잠김).
/// - 광폭: 운반 중인 샘플 수(<see cref="CarriedSamples"/> — 목표가 샘플 회수일 때 집은 수, 출구 입장 전까지)가 광폭 단계다. 등 뒤 캡슐 표시(<see cref="SampleCarryDisplay"/>)도 같은 값.
/// - 멈춤: 컷씬·출구 미리보기(실물을 거둔다)·Wave 멈춤·Player 사망·층 준비 중에는 시계를 멈추고, 관 통과 중에는 시계는 흐르되 등장만 미룬다. 출구 입장·층 클리어면 끝낸다.
/// UI 접점: <see cref="IDungeonChaseSource"/>(읽기 전용 + 이벤트) → DungeonChaseAlert(실행 중 생성).
/// 개발·검증용 진단: <see cref="ChaseStatus"/>·<see cref="DebugActivateChase"/>·<see cref="ChaseClockScale"/>(정상 플레이에서는 쓰지 않는다).
/// </summary>
public sealed partial class DungeonManager : IDungeonChaseSource, IDungeonObjectiveUnitSource
{
    /// <summary>추적자를 낼 자리: 출입구 가운데에서 방 안쪽으로 이만큼(칸) — 추적자 상자(1.8×1.3) 반폭 0.9 + 벽면 안 0.5(판단값, 상자 2.2 때 정한 2.4를 유지).</summary>
    private const float ChaseEmergeInset = 2.4f;
    /// <summary>추적자를 낼 높이: 출입구 바닥 위 이만큼(칸, 몸 중심) — 상자 높이 1.3의 아래 끝이 바닥 위 0.85(판단값, 상자 2.2 때 정한 1.5를 유지).</summary>
    private const float ChaseEmergeLift = 1.5f;

    private DungeonChase chase;
    private DungeonChaseRulesSO chaseRules;
    private ChaseHost chaseHost;
    private EnemyController chaser;
    private IDungeonPursuer chaserUnit;
    private uint chaserLife;
    private Action chaserDeathHandler;
    private Action<IDungeonPursuer> chaserCaughtHandler;
    private int chaseOpenedRoom = -1;
    private bool chaseStaggered;
    private bool chaseSpawnWarned;
    private float chaseClockScale = 1f;
    private DungeonChaseDoorWarning chaseWarning;
    private SampleCarryDisplay carryDisplay;
    private DungeonChaseAlert chaseAlert;
    private readonly StringBuilder chaseStatusText = new StringBuilder();
    private event Action ChaseStateChanged;
    private event Action ChaseCaught;

    // ── 읽기 전용 상태 ──

    /// <summary>운반 중인 샘플 수(목표가 샘플 회수이고 출구에 들어가기 전 — 집은 수). 추적자 광폭 단계·등 뒤 캡슐 수.</summary>
    public int CarriedSamples => floor != null && floor.objective is SampleObjectiveSO && !objectives.ExitEntered ? Mathf.Max(0, objectives.Done) : 0;

    /// <summary>방 id가 추적자가 부수고 연 방인지(미클리어여도 출입구를 지날 수 있다 — Player가 떠나면 지운다).</summary>
    private bool ChaseOpened(int roomId) => roomId >= 0 && roomId == chaseOpenedRoom;

    bool IDungeonChaseSource.HasChase => chase != null && !chase.Stopped;
    DungeonChaseState IDungeonChaseSource.State => chase != null ? chase.State : DungeonChaseState.Dormant;
    int IDungeonChaseSource.RoomsAway => chase != null ? chase.RoomsAway : -1;
    float IDungeonChaseSource.PhaseRemaining => chase != null ? chase.PhaseRemaining : 0f;
    int IDungeonChaseSource.BerserkLevel => chase != null ? chase.Berserk : 0;
    bool IDungeonChaseSource.PursuerStaggered => chaseStaggered;

    bool IDungeonChaseSource.TryGetPursuerPoint(out Vector3 world)
    {
        world = default;
        if (!ChaserAlive()) return false;
        var body = DungeonEnemyMarkers.FindBody(chaser);
        world = body != null ? body.bounds.center : chaser.transform.position;
        return true;
    }

    event Action IDungeonChaseSource.Changed { add => ChaseStateChanged += value; remove => ChaseStateChanged -= value; }
    event Action IDungeonChaseSource.Caught { add => ChaseCaught += value; remove => ChaseCaught -= value; }

    string IDungeonObjectiveUnitSource.ObjectiveUnitLabel => floor != null && floor.objective != null ? floor.objective.UnitLabel : null;

    // ── 개발·검증용 진단(정상 플레이 영향 없음) ──

    /// <summary>개발·검증용: 추격 상태 한 줄(상태·논리 방·Player 방·남은 방·시계·출입구·광폭·실물·연 방). 추격이 없으면 "none".</summary>
    public string ChaseStatus
    {
        get
        {
            if (chase == null) return "none";
            chaseStatusText.Clear();
            chase.Describe(chaseStatusText);
            chaseStatusText.Append(" body=").Append(ChaserAlive() ? chaser.name : "-")
                .Append(" staggered=").Append(chaseStaggered)
                .Append(" opened=").Append(chaseOpenedRoom)
                .Append(" carried=").Append(CarriedSamples)
                .Append(" clock=x").Append(chaseClockScale.ToString("0.##"));
            return chaseStatusText.ToString();
        }
    }

    /// <summary>개발·검증용: 추격 시계 배속(기본 1, 0~20). 0이면 추격 시계가 멈춘다.</summary>
    public float ChaseClockScale
    {
        get => chaseClockScale;
        set => chaseClockScale = Mathf.Clamp(value, 0f, 20f);
    }

    /// <summary>개발·검증용: 첫 클리어 수와 관계없이 다음 프레임에 추적자를 활성화한다(멈춤 조건은 따른다). 추격 규칙이 없거나 끝났으면 false.</summary>
    public bool DebugActivateChase()
    {
        if (chase == null || chase.Stopped) return false;
        chase.ForceActivate();
        return true;
    }

    /// <summary>검증용: 추적 감독 상태 기계(추격이 없으면 null).</summary>
    public DungeonChase Chase => chase;

    /// <summary>검증용: 지금 방에 나와 있는 추적자 실물(없으면 null).</summary>
    public EnemyController ChaseBody => ChaserAlive() ? chaser : null;

    // ── DungeonManager 훅(한 줄씩) ──

    // BeginFloor: 이 층 설정에 추격 규칙이 있으면 감독을 만든다.
    private void BeginChaseFloor(DungeonFloor next)
    {
        ResetChase();
        var rules = next != null && next.settings != null ? next.settings.chase : null;
        if (rules == null || next.layout == null) return;
        if (rules.pursuerPrefab == null)
        {
            Debug.LogWarning($"[DungeonManager] 추격 규칙 '{rules.name}'에 추적자 Prefab(pursuerPrefab)이 없어 이 층에서는 추적자가 나오지 않습니다.", rules);
            return;
        }
        chaseRules = rules;
        chaseHost ??= new ChaseHost(this);
        chase = new DungeonChase(rules, next.layout, chaseHost, currentRoom);
        chase.Changed += RaiseChaseChanged;
        RaiseChaseChanged();
    }

    // EndFloor: 실물·경고등을 거두고 감독을 버린다.
    private void EndChaseFloor(bool graceful) => ResetChase();

    // 재도전 리셋(OnWavesReset): 층 정리와 같다(EndFloor가 이미 불렀어도 다시 불러도 된다).
    private void ResetChase()
    {
        var old = chase;
        chase = null;
        if (old != null)
        {
            old.Changed -= RaiseChaseChanged;
            old.Stop();
        }
        chaseRules = null;
        WithdrawChaser();
        if (chaseWarning != null) chaseWarning.Hide();
        chaseOpenedRoom = -1;
        chaseStaggered = false;
        chaseSpawnWarned = false;
        if (old != null) RaiseChaseChanged();
    }

    // Update(Lab Tick 앞, 조기 return 전): 매 프레임 감독을 진행한다.
    private void TickChase()
    {
        SyncCarryDisplay();
        if (chase == null) return;
        if (floor == null) { ResetChase(); return; }
        if (floorCleared || objectives.ExitEntered)
        {
            // 출구에 들어갔거나 층을 마쳤다: 실물을 거두고 멈춘다(HUD는 HasChase = false로 사라진다).
            if (!chase.Stopped) chase.Stop();
            return;
        }
        bool hide = CutsceneBlocking || (ActiveStage != null && ActiveStage.IsPreviewing);
        bool paused = hide || WaveHalted() || waves.IsPreparingWave;
        var state = RoomState(currentRoom);
        var room = floor.Room(currentRoom);
        var input = new DungeonChaseInput
        {
            playerRoom = currentRoom,
            paused = paused,
            hideBody = hide,
            passing = passing,
            roomLocked = state != null && state.locked,
            roomPendingLock = state != null && !state.cleared && !state.locked && HasFight(room) && !ChaseOpened(currentRoom),
            roomSafe = chaseRules != null && chaseRules.restRoomsAreSafe && IsRestRoom(room),
            firstClears = threat.ClearedRooms,
            carried = CarriedSamples,
        };
        chase.Tick(Time.deltaTime * chaseClockScale, input);
        bool staggered = false;
        if (ChaserAlive() && chaserUnit != null)
        {
            try { staggered = chaserUnit.IsStaggered; }
            catch (Exception e) { Debug.LogException(e, this); }
        }
        if (staggered != chaseStaggered) { chaseStaggered = staggered; RaiseChaseChanged(); }
        if (chaseWarning != null) chaseWarning.SetSuppressed(hide);
        EnsureChaseAlert();
    }

    // SwapRoom(떠나기 전, currentRoom이 아직 떠나는 방): 같은 원점이라 실물을 거두고, 추적자가 연 방 기록을 지운다.
    private void LeaveChaseRoom()
    {
        chaseOpenedRoom = -1;
        chase?.PlayerLeaving();
    }

    // SwapRoom(새 방을 세운 뒤): 감독에 Player의 새 방과 들어온 출입구(텔레포트면 -1)를 알린다.
    private void EnterChaseRoom(bool teleport, int arrival)
    {
        chase?.PlayerMoved(currentRoom, teleport ? -1 : arrival, teleport);
    }

    // BeginExitPreview: 출구 미리보기 방이 같은 원점에 서므로 실물을 바로 거둔다(끝나면 경고 뒤 다시 나온다).
    private void HideChaser()
    {
        chase?.Hide();
        if (chaseWarning != null) chaseWarning.SetSuppressed(true);
    }

    // ── 실물 ──

    private bool ChaserAlive() => chaser != null && chaser.gameObject.activeInHierarchy && (chaser.Health == null || chaser.Health.LifeVersion == chaserLife);

    private bool EmergeChaser(int socket)
    {
        if (chaseRules == null || chaseRules.pursuerPrefab == null || waves == null || floor == null) return false;
        WithdrawChaser();
        var room = floor.Room(currentRoom);
        if (!TryChaseSpawnPoint(room, socket, out var world, out var inward)) return false;
        EnemyController enemy = null;
        try { enemy = waves.SpawnEnemy(new WaveSpawnInfo { prefab = chaseRules.pursuerPrefab, isRequiredToClear = false, spawnPosition = world - Origin() }, world, true); }
        catch (Exception e) { Debug.LogException(e, this); }
        if (enemy == null)
        {
            if (!chaseSpawnWarned) { chaseSpawnWarned = true; Debug.LogWarning($"[DungeonManager] 추적자 '{chaseRules.pursuerPrefab.name}'를 생성하지 못했습니다(EnemyController·풀 확인). 잠시 뒤 다시 시도합니다.", this); }
            return false;
        }
        chaser = enemy;
        chaserLife = enemy.Health != null ? enemy.Health.LifeVersion : 0u;
        if (!enemy.TryGetComponent(out IDungeonPursuer unit)) unit = enemy.GetComponentInChildren<IDungeonPursuer>(true);
        if (unit is UnityEngine.Object unityUnit && unityUnit == null) unit = null;
        chaserUnit = unit;
        // 파괴되지 않는 적이지만, 만에 하나 처치되면 풀에 돌려보내고 감독이 같은 출입구로 다시 낸다.
        chaserDeathHandler ??= OnChaserDeath;
        enemy.SetWaveDeathHandler(chaserDeathHandler);
        // 비행 무리 적(Swarmer 기반)이면 방 적 구성 무리와 섞이지 않게 추격 전용 무리로 두고 바로 교전한다(감지 거리 0).
        if (enemy.TryGetComponent(out EnemyFlockMember member)) member.ConfigureEncounterGroup($"DungeonChase:{floorSerial}", world, 0f, false);
        if (chaserUnit != null)
        {
            chaserCaughtHandler ??= OnChaserCaught;
            chaserUnit.CaughtPlayer += chaserCaughtHandler;
            int level = chase != null ? chase.Berserk : 0;
            var pursuer = chaserUnit;
            SafeCall(() => pursuer.SetBerserk(level));
            SafeCall(() => pursuer.OnEmerge(inward));
        }
        else if (!chaseSpawnWarned)
        {
            chaseSpawnWarned = true;
            Debug.LogWarning("[DungeonManager] 추적자 Prefab에 IDungeonPursuer가 없습니다 — 광폭·경직·붙잡힘 알림 없이 일반 적처럼 쫓습니다.", enemy);
        }
        RaiseChaseChanged();
        return true;
    }

    private void WithdrawChaser()
    {
        var enemy = chaser;
        var unit = chaserUnit;
        bool owned = ChaserAlive();
        chaser = null;
        chaserUnit = null;
        if (unit != null && chaserCaughtHandler != null) unit.CaughtPlayer -= chaserCaughtHandler;
        if (chaseStaggered) { chaseStaggered = false; RaiseChaseChanged(); }
        if (!owned) return;
        enemy.TargetOverride = null;
        // 풀 반환이 처치 처리기를 지운다(EnemyController.OnDespawn).
        if (EnemyPool.Instance != null) EnemyPool.Instance.Despawn(enemy);
        else enemy.ClearWaveDeathHandler();
    }

    private void OnChaserDeath() => WithdrawChaser();

    private void OnChaserCaught(IDungeonPursuer pursuer)
    {
        if (chaseRules != null) Play(chaseRules.caughtFeedback, PlayerPoint());
        Raise(ChaseCaught);
    }

    private void ApplyChaserBerserk(int level)
    {
        if (ChaserAlive() && chaserUnit != null)
        {
            var pursuer = chaserUnit;
            SafeCall(() => pursuer.SetBerserk(level));
        }
        RaiseChaseChanged();
    }

    // 출입구 socket 안쪽 바닥 위 자리(월드)와 방 안쪽 방향. 세운 출입구가 없으면 배치 데이터로, 출입구가 없으면 방 입장점 위.
    private bool TryChaseSpawnPoint(DungeonRoomData room, int socket, out Vector3 world, out Vector2 inward)
    {
        var origin = Origin();
        var door = socket >= 0 && ActiveStage != null ? ActiveStage.DoorFor(socket) : null;
        if (door != null)
        {
            var outward = door.Outward;
            world = new Vector3(door.transform.position.x - outward.x * ChaseEmergeInset, door.FloorY + ChaseEmergeLift, origin.z);
            inward = -outward;
            return true;
        }
        var placement = room != null && socket >= 0 && socket < room.doors.Length ? room.doors[socket] : null;
        if (placement != null)
        {
            float o = placement.info.side == DungeonDoorSide.Right ? 1f : -1f;
            var p = placement.info.position;
            world = origin + new Vector3(p.x - o * ChaseEmergeInset, p.y - DungeonDoor.Height * .5f + ChaseEmergeLift, 0f);
            inward = new Vector2(-o, 0f);
            return true;
        }
        if (room != null)
        {
            world = origin + (Vector3)(room.entry + Vector2.up * ChaseEmergeLift);
            inward = Vector2.right;
            return true;
        }
        world = default;
        inward = default;
        return false;
    }

    // 출입구 socket의 가운데(월드). 세운 출입구가 없으면 배치 데이터, 그것도 없으면 Player 자리.
    private Vector3 ChaseDoorWorld(int socket, out Vector2 outward)
    {
        var door = socket >= 0 && ActiveStage != null ? ActiveStage.DoorFor(socket) : null;
        if (door != null)
        {
            outward = door.Outward;
            return door.transform.position;
        }
        var room = floor != null ? floor.Room(currentRoom) : null;
        var placement = room != null && socket >= 0 && socket < room.doors.Length ? room.doors[socket] : null;
        if (placement != null)
        {
            outward = placement.info.side == DungeonDoorSide.Right ? Vector2.right : Vector2.left;
            return Origin() + (Vector3)placement.info.position;
        }
        outward = Vector2.right;
        return PlayerPoint();
    }

    private Vector3 ChaseDoorWorld(int socket) => ChaseDoorWorld(socket, out _);

    // ── 출입구·연출 ──

    // 잠긴 Player 방을 연다: 잠금 해제 + 출입구 열림(소리 없이 — 부숨 소리를 따로 낸다) + '추적자가 연 방' 기록. 방은 미클리어로 남는다.
    private void BreachChaseRoom(int socket, bool quiet)
    {
        var state = RoomState(currentRoom);
        if (state == null || floor == null) return;
        chaseOpenedRoom = currentRoom;
        if (state.locked)
        {
            state.locked = false;
            ActiveStage?.SetDoorStates(DoorStateFor, false, true);
            SyncMap();
            NotifyMapChanged();
        }
        if (quiet) return;
        if (chaseRules != null) Play(chaseRules.breachBreakFeedback, ChaseDoorWorld(socket));
        if (chaseWarning != null) chaseWarning.Pulse();
    }

    private void ShowChaseWarning(int socket, DungeonChaseWarning mode)
    {
        if (mode == DungeonChaseWarning.Off || socket < 0)
        {
            if (chaseWarning != null) chaseWarning.Hide();
            return;
        }
        if (chaseWarning == null) chaseWarning = DungeonChaseDoorWarning.Create(transform, chaseRules != null ? chaseRules.doorWarningPrefab : null);
        var center = ChaseDoorWorld(socket, out var outward);
        chaseWarning.Show(center, outward, mode);
    }

    private void PlayChaseActivation()
    {
        if (chaseRules != null) Play(chaseRules.activationFeedback, PlayerPoint());
    }

    private void PlayChaseDoorWarning(int socket)
    {
        if (chaseRules != null) Play(chaseRules.doorWarningFeedback, ChaseDoorWorld(socket));
    }

    private void PlayChaseBreachImpact(int socket)
    {
        if (chaseRules != null) Play(chaseRules.breachImpactFeedback, ChaseDoorWorld(socket));
        if (chaseWarning != null) chaseWarning.Pulse();
    }

    private static bool IsRestRoom(DungeonRoomData room)
        => room != null && room.node != null && room.node.template != null && room.node.template.HasTag(DungeonRoomTags.Rest);

    // ── 표시 ──

    // 등 뒤 샘플 캡슐(추격 규칙과 무관하게 샘플 회수 목표면 보인다). 관 통과·출구 미리보기 중에는 숨긴다.
    private void SyncCarryDisplay()
    {
        int count = CarriedSamples;
        if (count <= 0 && carryDisplay == null) return;
        if (carryDisplay == null) carryDisplay = SampleCarryDisplay.Create(transform);
        bool hidden = passing || (ActiveStage != null && ActiveStage.IsPreviewing);
        var player = GameManager.Instance != null ? GameManager.Instance.Player : null;
        carryDisplay.Sync(player, hidden ? 0 : count);
    }

    // 추격 경보 띠를 방 상태 띠와 같은 Canvas에 한 번 만든다(MainScene 수정 없이 — 글꼴은 방 상태 띠의 esamanru를 빌린다).
    private void EnsureChaseAlert()
    {
        if (chaseAlert != null) return;
        Transform parent = roomStatus != null ? roomStatus.transform.parent : null;
        TMP_FontAsset font = null;
        if (roomStatus != null)
        {
            var text = roomStatus.GetComponentInChildren<TMP_Text>(true);
            if (text != null) font = text.font;
        }
        chaseAlert = DungeonChaseAlert.Create(parent, font);
        if (chaseAlert == null) return;
        PlaceAboveDungeonHud(chaseAlert.transform);
        chaseAlert.Bind(this);
    }

    private void RaiseChaseChanged() => Raise(ChaseStateChanged);

    // 상태 기계가 부르는 실물·연출 명령(DungeonManager 내부로 넘긴다).
    private sealed class ChaseHost : IDungeonChaseHost
    {
        private readonly DungeonManager owner;
        public ChaseHost(DungeonManager owner) => this.owner = owner;
        public bool EmergeAt(int socket) => owner.EmergeChaser(socket);
        public bool BodyAlive => owner.ChaserAlive();
        public void Withdraw() => owner.WithdrawChaser();
        public void SetDoorWarning(int socket, DungeonChaseWarning mode) => owner.ShowChaseWarning(socket, mode);
        public void PlayActivation() => owner.PlayChaseActivation();
        public void PlayDoorWarning(int socket) => owner.PlayChaseDoorWarning(socket);
        public void PlayBreachImpact(int socket) => owner.PlayChaseBreachImpact(socket);
        public void Breach(int socket, bool quiet) => owner.BreachChaseRoom(socket, quiet);
        public void ApplyBerserk(int level) => owner.ApplyChaserBerserk(level);
    }
}
