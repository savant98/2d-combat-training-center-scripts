using UnityEngine;

/// <summary>
/// 폐광 광차 던전 연결(2026-12-08 광차 P2 2단계). 방 사이 광차 기록·방 넘기기 로직은 MineCartFleet에 두고 여기에는 연결만 둔다(Lab.cs 선례).
/// - 방을 떠날 때(SwapRoom이 방 번호를 바꾸기 전) 남은 광차를 기록하고 풀로 돌려보낸다(모든 방이 같은 방 로컬 원점에 서므로 남기면 새 방 지형과 겹친다).
/// - 방에 들어오면(EnterRoomStage 다음) 출입구 레일 포트를 올리고 이 방에 기록된 광차를 되살린다. 도착이 끝나면 기다리던 광차가 이어 달린다.
/// - 탑승 광차가 열린 출입구 포트에 다가가면 광차 방 넘기기(MineCartPassageEffectSO — 기존 PassageRoutine 그대로)를 시작한다.
/// - 도크(PropMineCartDock)는 IMineCartDockHost로 기록에 묻는다(DungeonFacilityHost.Current — 던전 밖 Wave에서는 도크가 혼자 광차를 다룬다).
/// - 화물 목표(P2 3단계 — MineCargoObjectiveSO): 기록이 화물 하역을 알리면 목표 완료 공통 경로(CompleteObjectiveAt)를 도크 방 기준으로 부른다.
/// - HUD(IDungeonMineSource — 선택 인터페이스): 방 상태 HUD가 'is'로 확인해 광차 판에 넘긴다. 줄 번호 = 목표 진행 번호, 값은 기록(MineCartFleet.InfoFor)에서 읽는다.
/// - 적재 광차 습격(2차 재설계 R5): 화물을 실은 광차가 있는 방의 동적 구성은 비행 위주다(ApplyMineEscort — 화물 목표 SO의 배율).
/// </summary>
public sealed partial class DungeonManager : IMineCartDockHost, IMineHopperHost, IMineFleetHost, IDungeonMineSource
{
    private MineCartFleet mineFleet;
    // 광차 방 넘기기 연출: 던전 설정(cartPassage — 폐광 갱도 화면)의 실행 사본, 비면 기본값으로 하나 만든다(2026-12-09 R4c).
    // 사본에 fleet·화면 요소를 붙이므로 원본 에셋은 바뀌지 않는다. minePassageSource는 사본을 만든 원본(설정이 바뀌면 다시 만든다).
    private MineCartPassageEffectSO minePassage, minePassageSource;

    /// <summary>광차 기록(검사용 — 읽기 전용으로 쓸 것). 광차를 한 번도 쓰지 않았으면 null.</summary>
    public MineCartFleet MineFleet => mineFleet;

    private MineCartFleet Fleet => mineFleet ??= new MineCartFleet(this);

    // BeginFloor가 시작 방을 세운 뒤: 기록을 비우고 시작 방 출입구 포트를 올린다.
    private void BeginMineFloor()
    {
        Fleet.Begin();
        Fleet.EnterRoom();
    }

    // EndFloor: 살아 있는 광차·잔해를 거두고 포트를 내린다.
    private void EndMineFloor() => mineFleet?.End();

    // Update(관 통과 감지보다 먼저): 잔해 정리·무인 터널 이동·탑승 광차 방 넘기기·기다리던 광차 출발.
    private void TickMine()
    {
        if (floor != null) mineFleet?.Tick(Time.deltaTime);
    }

    // SwapRoom이 방 번호를 바꾸기 전(무대는 아직 떠나는 방).
    private void LeaveMineRoom()
    {
        if (floor != null) mineFleet?.LeaveRoom();
    }

    // SwapRoom이 새 방을 세운 뒤.
    private void EnterMineRoom()
    {
        if (floor != null) mineFleet?.EnterRoom();
    }

    // AfterArrival(도착 연출이 끝나 Player가 섰다).
    private void MineAfterArrival() => mineFleet?.AfterArrival();

    /// <summary>폐광 습격형 던전인지(DungeonWaveSettings.raidRooms — 전투 방을 잠그지 않는다).</summary>
    public bool RaidRooms => floor != null && floor.settings != null && floor.settings.raidRooms;

    /// <summary>
    /// 습격형 방에서 전투 시작과 함께 켤 시설인지: 이동 수단(고정·경로 크레인, 운반대)만. 잠그지 않는 방이라 클리어 전에도 위층 출입구로
    /// 지나갈 수 있어야 한다(텔레포트·수리대 등 나머지 시설은 일반 방처럼 클리어 뒤에 켠다).
    /// </summary>
    private static bool RaidPowered(IDungeonRoomPowered part) => part is ZipCraneBase || part is PropCraneRail || part is PropConveyor;

    /// <summary>
    /// 적재 광차 습격(2차 재설계 R5 — 작은 비행 위주, 기본값 판단): 화물을 실은 광차가 이 방에 있으면(탑승해 들어왔거나 호퍼에서 실음) 동적 구성(진입·재입장 순찰)의
    /// 종류 가중치를 화물 목표 SO의 배율(escortAirScale·escortGroundScale)로 바꾼다. 적 수·생성 규칙은 그대로다. 화물 목표가 없는 층은 아무것도 바꾸지 않는다.
    /// </summary>
    private void ApplyMineEscort(int room, DungeonEncounterRequest request)
    {
        if (request == null || floor == null || mineFleet == null || !mineFleet.CargoCartIn(room)) return;
        var cargo = floor.settings != null ? floor.settings.objective as MineCargoObjectiveSO : null;
        if (cargo == null) return;
        request.airScale = cargo.escortAirScale;
        request.groundScale = cargo.escortGroundScale;
    }

    // 방 전투 적이 생성됐다(OnEncounterEnemySpawned): 광차가 있는 방이면 습격 적이 Player와 광차 중에서 대상을 고른다.
    // 광차가 없는 던전에서는 등록만 하고 아무것도 바꾸지 않는다(MineCartAggro가 살아 있는 광차가 없으면 대상을 건드리지 않는다).
    private void MineEnemySpawned(EnemyController enemy)
    {
        if (floor != null && enemy != null) mineFleet?.Aggro.Register(enemy);
    }

    private void DestroyMinePassage()
    {
        if (minePassage != null) Destroy(minePassage);
        minePassage = null;
        minePassageSource = null;
    }

    // 이 층 설정의 광차 넘기기 연출 실행 사본(설정이 비면 기본값 — 관 속 화면). 원본이 바뀌었으면 사본을 다시 만든다.
    private MineCartPassageEffectSO MinePassage()
    {
        var source = floor != null && floor.settings != null ? floor.settings.cartPassage : null;
        if (minePassage != null && minePassageSource != source) DestroyMinePassage();
        if (minePassage == null)
        {
            minePassage = source != null ? Instantiate(source) : ScriptableObject.CreateInstance<MineCartPassageEffectSO>();
            minePassage.name = (source != null ? source.name : "MineCartPassage") + " (Runtime)";
            minePassage.hideFlags = HideFlags.HideAndDontSave;
            minePassageSource = source;
        }
        minePassage.fleet = mineFleet;
        return minePassage;
    }

    // ── IMineCartDockHost ──
    MineDockClaim IMineCartDockHost.ClaimDock(PropMineCartDock dock) => floor != null ? Fleet.ClaimDock(dock) : MineDockClaim.Spawn;

    void IMineCartDockHost.DockSpawnedCart(PropMineCartDock dock, MineCart cart, bool rebuilt)
    {
        if (floor != null) Fleet.DockSpawnedCart(dock, cart, rebuilt);
    }

    // ── IMineHopperHost(2차 재설계 '빈 광차로 왕복') ──
    bool IMineHopperHost.ClaimHopper(PropMineCartDock hopper) => floor != null && Fleet.ClaimHopper(hopper);
    bool IMineHopperHost.WantsEmptyCarts => MineWantsEmptyCarts;

    // 하역장 출발대가 새 빈 광차를 낼 때: 던전 진행 중이고, 화물 목표가 있으면 아직 다 채우지 않음(화물 목표가 없는 시험 층이면 늘 낸다).
    private bool MineWantsEmptyCarts => floor != null && !floorCleared && (!MineCargoActive || !objectives.IsComplete);

    // ── IMineFleetHost ──
    int IMineFleetHost.MineRoom => floor != null ? currentRoom : -1;
    DungeonRoomStage IMineFleetHost.MineStage => floor != null ? ActiveStage : null;
    DungeonRoomData IMineFleetHost.MineRoomData(int id) => floor != null ? floor.Room(id) : null;
    Vector3 IMineFleetHost.MineOrigin => Origin();
    // 시설 사용 공통 조건(던전·Wave 진행, 관 통과·컷씬·패배·비밀 통로 아님) + 미리보기 아님 + 지금 방이 잠기지 않음.
    // 방 클리어는 묻지 않는다(습격형 방은 잠그지 않는다 — 열린 출입구가 곧 지나갈 수 있다는 뜻).
    bool IMineFleetHost.MinePassageOpen => FacilitiesOpen && ActiveStage != null && !ActiveStage.IsPreviewing
        && RoomState(currentRoom) is DungeonRoomState state && !state.locked;

    // 화물 목표(P2 3단계): 하역 단말기가 화물 도크 광차의 화물을 내렸다 — 목표 완료 공통 경로를 도크 방 기준으로 부른다.
    // 화물은 이미 광차에서 내렸으므로 레버와 달리 시설 사용 조건(지금 방 클리어·관 통과 아님)을 묻지 않는다(던전 진행 중·조건 미충족만 본다).
    bool IMineFleetHost.CompleteCargo(int room, int slot, int index)
        => floor != null && !floorCleared && objectives.HasObjective && CompleteObjectiveAt(room, slot, index, null);

    // 이 층의 화물 목표(슬롯 정차 자리의 기하 — 2026-12-09 P4).
    MineCargoObjectiveSO IMineFleetHost.MineCargo => floor != null && floor.settings != null ? floor.settings.objective as MineCargoObjectiveSO : null;
    bool IMineFleetHost.MineWantsEmptyCarts => MineWantsEmptyCarts;

    // ── IDungeonMineSource(HUD 광차 판 — 읽기 전용, 할당 없음) ──
    // 화물 목표(MineCargoObjectiveSO)가 있는 던전만 광차 줄을 낸다. 줄 번호 = 목표 진행 번호(시작 방에서 가까운 도크부터).
    private bool MineCargoActive => floor != null && objectives.HasObjective && objectives.Objective is MineCargoObjectiveSO;
    bool IDungeonMineSource.HasMine => MineCargoActive;
    int IDungeonMineSource.CartCount => MineCargoActive ? objectives.Placed : 0;

    DungeonMineCartInfo IDungeonMineSource.CartAt(int index)
    {
        if (!MineCargoActive || index < 0 || index >= objectives.Placed) return default;
        bool done = objectives.IsDone(index);
        if (mineFleet != null) return mineFleet.InfoFor(index, done);
        return done ? new DungeonMineCartInfo(DungeonMineCartStatus.Delivered, 0f, false) : default;
    }

    bool IMineFleetHost.StartMinePassage(MineRailDoorPort port, PlayerController rider)
    {
        if (floor == null || passing || port == null || port.Door == null || rider == null || port.RoomId != currentRoom) return false;
        var room = floor.Room(currentRoom);
        var door = port.Door;
        if (room == null || door.Socket < 0 || door.Socket >= room.doors.Length) return false;
        var placement = room.doors[door.Socket];
        if (!placement.Connected || floor.Room(placement.toRoom) == null) return false;
        StartPassage(new PassageRequest { from = door, fromDoor = door, target = placement.toRoom, teleport = false, arrival = placement.toSocket, effect = MinePassage() }, rider);
        return true;
    }
}
