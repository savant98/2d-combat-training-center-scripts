using System;
using System.Collections;
using System.Collections.Generic;
using Unity.Cinemachine;
using UnityEngine;

/// <summary>광차 기록이 던전에 묻는 접점(DungeonManager.Mine이 구현한다).</summary>
internal interface IMineFleetHost
{
    /// <summary>지금 방 번호(던전 밖이면 −1).</summary>
    int MineRoom { get; }
    /// <summary>지금 방을 세운 무대(없으면 null).</summary>
    DungeonRoomStage MineStage { get; }
    /// <summary>방 데이터(없으면 null).</summary>
    DungeonRoomData MineRoomData(int id);
    /// <summary>Wave 생성 기준점의 월드 위치(방 로컬 → 월드).</summary>
    Vector3 MineOrigin { get; }
    /// <summary>탑승 광차로 출입구를 넘길 수 있는 때인지(던전·Wave 진행 중, 방 이동·컷씬·패배·미리보기·잠금 아님).</summary>
    bool MinePassageOpen { get; }
    /// <summary>port 출입구로 광차 방 넘기기(MineCartPassageEffectSO)를 시작한다. 시작했으면 true.</summary>
    bool StartMinePassage(MineRailDoorPort port, PlayerController rider);
    /// <summary>화물 목표: room 방 slot 슬롯 도크의 화물(진행 번호 index)을 하역했다. 목표를 채웠으면 true.</summary>
    bool CompleteCargo(int room, int slot, int index);
    /// <summary>이 층의 화물 목표(없으면 null) — 목표가 배정되지 않은 슬롯의 레일 끝 정차 자리를 도크와 같은 자리에 올릴 때 쓴다(2026-12-09 P4).</summary>
    MineCargoObjectiveSO MineCargo { get; }
    /// <summary>자동 재출고 차고가 새 빈 광차를 낼 때인지(던전 진행 중이고 화물 목표가 남음 — 2차 재설계).</summary>
    bool MineWantsEmptyCarts { get; }
}

/// <summary>
/// 목표가 배정되지 않은 슬롯의 레일 끝 정차 자리(2026-12-09 P4 — 폐광 템플릿은 슬롯마다 도크용 레일 끝을 둔다). 도크가 서지 않은 끝은 그대로면
/// 열린 끝이라 광차가 튀어 나가므로, 도크 완충기와 같은 자리에 정차 장치를 올린다. 광차는 도크처럼 끝에서 정차 간격 앞에 서고, 다시 타면 반대로 나간다.
/// </summary>
internal sealed class MineRailSlotStop : IMineRailStop
{
    public MineRailSlotStop(Vector2 point, float gap)
    {
        StopPoint = point;
        StopGap = gap;
    }

    public Vector2 StopPoint { get; }
    public float StopGap { get; }
    public void CartArrived(MineCart cart) { }
}

/// <summary>
/// 던전 광차 기록(2026-12-08 광차 P2 2단계 — 방 사이 광차). 모든 방이 같은 방 로컬 원점에 서므로, 방을 떠날 때 광차를 남겨 두면 다음 방 지형과 겹친다.
/// 그래서 광차마다 기록(도크 하나당 하나 — 재조립하면 같은 기록이 새 광차를 잇는다)을 두고, 방을 떠날 때 자리·상태를 적은 뒤 풀로 돌려보냈다가
/// 그 방에 다시 들어오면 되살린다(아이작식 — Player가 없는 방은 멈춰 있다).
/// - 보관 상태: Docked(도크 대기)·Parked(정차)·Waiting(달리던 광차·터널 대기 — 돌아오면 DepartDelay초 뒤 같은 방향으로 이어 달림)·부서짐.
///   공중에 떠 있던 광차는 자리를 정할 수 없어 부서진 것으로 본다(도크에서 재조립).
/// - 출입구 포트(MineRailDoorPort): 방을 세울 때 출입구 자리마다 올린다. 무인 광차가 열린 포트로 들어가면(Transit) 다음 방 도착 출입구 터널 대기로 옮긴다
///   (사용자 결정 2026-12-08 '다음 방 터널에서 대기'). 탑승 광차가 열린 포트에 다가가면 방 넘기기를 시작한다(RideThrough — 덮기·교체·도착 포트로 이동·걷기).
/// - 도크(IMineCartDockHost — DungeonManager가 넘겨준다): 기록이 없으면 도크가 광차를 내고, 다른 방에 있으면 내지 않으며, 부서졌으면 재조립을 연다.
/// - 같은 도착 출입구에 광차가 여럿 기다리면 QueueSpacing칸씩 안쪽으로 줄 세운다(탑승해 들어오는 광차가 맨 뒤 — 같은 때 함께 출발한다).
/// - 화물 목표(P2 3단계 — MineCargoObjectiveSO): 목표 슬롯에 선 화물 도크는 무대 Prop이 아니라 (방, 목표 슬롯)으로 기록을 찾는다.
///   그 기록의 광차가 하역 단말기에서 화물을 내리면(MineCart.CargoUnloaded) 도크 방 기준으로 목표를 채운다(IMineFleetHost.CompleteCargo — 도크 하나당 한 번).
/// - 빈 광차 회수(사용자 결정 2026-12-08 '승강기로 내려 거둠'·'빈 차도 승강기로 거둠'): 하역 단말기에 선 광차는 하역한 뒤(빈 차면 바로) 승강기가 내려 거둔다
///   (MineCart.Retired → 기록 Retired·풀 반납). 화물을 운송한 도크(Delivered)는 새 광차를 내지 않고 재조립도 열지 않으며(ClaimDock·MarkDestroyed),
///   빈 차를 거둔 도크는 부서진 것처럼 재조립을 연다. 승강기로 내려가는 중에 방을 떠나면 그 자리에서 거둔다.
/// - 2차 재설계(사용자 결정 2026-12-09 '빈 광차로 왕복'): 화물은 도크가 아니라 적재 호퍼(목표 슬롯)가 빈 광차에 싣는다. 기록은 실린 화물의 출처
///   (호퍼 방·목표 슬롯·진행 번호)를 적고(MineCart.CargoLoaded), 하역하면 그 출처로 목표를 채운다. 실은 광차가 부서지면 화물은 호퍼로 돌아간다
///   (지금 방이면 바로, 다른 방이면 방을 다시 세울 때 ClaimHopper가 '실려 나가지 않음'을 돌려준다). 하역장 출발대(자동 재출고 차고)는 운송을 마친
///   것으로 적지 않고, 빈 광차가 승강기로 거둬지면 화물 목표가 남은 동안 새 빈 광차를 낸다. 12-08 화물 도크(광차를 낼 때 화물을 실음)는 그대로 동작한다.
/// </summary>
public sealed class MineCartFleet
{
    /// <summary>Live 살아 있음 · Stored 방에 보관 · Destroyed 부서짐(재조립 대기) · Retired 하역 뒤 승강기로 거둠(다시 내지 않음).</summary>
    public enum Place { Live, Stored, Destroyed, Retired }

    /// <summary>광차 하나의 기록(검사용 — 읽기 전용으로 쓸 것).</summary>
    public sealed class Record
    {
        /// <summary>도크가 선 방·그 방 데이터 props 번호(도크가 무대 Prop이 아니면 −1).</summary>
        public int HomeRoom = -1, HomeProp = -1;
        /// <summary>던전 화물 목표로 선 도크면 그 목표 슬롯·진행 번호(아니면 −1). 이때 기록 열쇠는 (HomeRoom, HomeSlot)이다.</summary>
        public int HomeSlot = -1, ObjectiveIndex = -1;
        /// <summary>이 도크의 화물을 하역했다(화물 목표면 목표 완료). 운송을 마친 도크는 새 광차를 내지 않는다(사용자 결정 2026-12-08).</summary>
        public bool Delivered;
        public WorldEntityBase Prefab;
        public Place Where;
        /// <summary>광차가 있는 방(보관 중이면 되살릴 방).</summary>
        public int Room = -1;
        // 살아 있는 광차.
        public MineCart Cart;
        public MineCartRide Ride;
        public WorldEntityBase Entity;
        public uint Lease;
        // 보관 상태.
        public MineCart.State Mode = MineCart.State.Docked;
        public int RailProp = -1;
        public float Distance;
        public int Direction = 1;
        /// <summary>도착 출입구 번호(터널 대기 — 되살릴 때 그 포트 안쪽에 세운다, 아니면 −1).</summary>
        public int Socket = -1;
        public float Speed;
        public float Health;
        /// <summary>광차의 최대 체력(마지막으로 붙은 광차 값 — 보관 중 HUD 체력 비율에 쓴다).</summary>
        public float MaxHealth;
        public bool Cargo;
        /// <summary>실은 화물의 출처(적재 호퍼의 방·목표 슬롯·진행 번호 — 2차 재설계, 호퍼 화물이 아니면 −1).</summary>
        public int CargoRoom = -1, CargoSlot = -1, CargoIndex = -1;
        /// <summary>화물을 도크가 광차를 낼 때 실었는지(12-08 화물 도크 — 하역하면 도크 기준으로 목표를 채우고 운송을 마친 것으로 적는다).</summary>
        public bool CargoFromHome;
        /// <summary>무인으로 열린 포트에 들어감(다음 Tick에 다음 방으로 옮긴다).</summary>
        public MineRailDoorPort Portal;

        public bool Alive => Cart != null && Entity != null && Entity.PoolLease == Lease && Entity.gameObject.activeSelf;
    }

    private sealed class PendingRide
    {
        public Record Record;
        public MineRailDoorPort Port;
        public int ToSocket;
    }

    private struct Wreck
    {
        public WorldEntityBase Entity;
        public uint Lease;
        public float Clock;
    }

    /// <summary>부서진 광차 잔해를 풀로 돌려보내기까지(초 — 폭발 연출).</summary>
    public const float WreckTime = 2f;
    /// <summary>방에 들어온 뒤 기다리던 광차가 출발하기까지(초).</summary>
    public const float DepartDelay = .6f;
    /// <summary>같은 도착 출입구에 기다리는 광차 사이 간격(칸 — 차체 2.3 + 틈).</summary>
    public const float QueueSpacing = 2.6f;
    /// <summary>탑승 광차가 포트에 이만큼(초 × 지금 속력) 남았을 때 화면 덮기를 시작한다(연출의 덮는 시간과 같게).</summary>
    public const float CoverLead = .15f;
    /// <summary>방 넘기기 화면이 열리고 닫히는 초점: 포트 정지점(레일 높이)에서 이만큼 위(칸 — 2×3 터널 입구의 가운데쯤).</summary>
    public const float PortalFocusHeight = 1.5f;

    private readonly IMineFleetHost host;
    private readonly List<Record> records = new List<Record>();
    private readonly List<MineRailDoorPort> ports = new List<MineRailDoorPort>();
    private readonly List<MineRailSlotStop> slotStops = new List<MineRailSlotStop>();
    private readonly List<Wreck> wrecks = new List<Wreck>();
    private readonly List<MineCart> scratch = new List<MineCart>();
    private readonly List<int> queue = new List<int>();
    private readonly List<PropMineRail> railScratch = new List<PropMineRail>();
    private Record carrying;
    private PendingRide pending;
    private float departClock = -1f;
    private int incomingSocket = -1;
    private float incomingSpeed;

    internal MineCartFleet(IMineFleetHost host) { this.host = host; }

    /// <summary>기록(검사용).</summary>
    public IReadOnlyList<Record> Records => records;
    /// <summary>지금 방에 올린 출입구 포트(검사용).</summary>
    public IReadOnlyList<MineRailDoorPort> Ports => ports;
    /// <summary>방 넘기기로 함께 옮기는 중인 기록(검사용).</summary>
    public Record Carrying => carrying;
    /// <summary>광차 방 넘기기 횟수·무인 터널 이동 횟수·보관·복원 횟수(검사용 — 던전마다 0부터).</summary>
    public int RidePassages { get; private set; }
    public int UnmannedTransfers { get; private set; }
    public int Stored { get; private set; }
    public int Restored { get; private set; }
    /// <summary>화물 목표로 받아들여진 하역 수(검사용 — 던전마다 0부터).</summary>
    public int CargoCompleted { get; private set; }
    /// <summary>하역 단말기 승강기로 거둔 광차 수(검사용 — 던전마다 0부터).</summary>
    public int Collected { get; private set; }
    /// <summary>적재 호퍼가 실어 준 수·실은 광차가 부서져 호퍼로 돌아간 화물 수·자동 재출고 수(검사용 — 던전마다 0부터, 2차 재설계).</summary>
    public int CargoLoads { get; private set; }
    public int CargoReturned { get; private set; }
    public int AutoRespawns { get; private set; }
    // 방을 세워 본 적재 호퍼(진행 번호 → 방 번호) — HUD가 '미확인'과 '대기'를 가른다.
    private readonly Dictionary<int, int> seenHoppers = new Dictionary<int, int>();
    /// <summary>습격 적의 대상 고르기(Player·광차). 방 전투 적을 등록하고 Tick이 고른다.</summary>
    public MineCartAggro Aggro { get; } = new MineCartAggro();

    // ── 던전 시작·끝 ─────────────────────────────

    /// <summary>던전 시작: 기록을 비운다(남은 광차는 거둔다).</summary>
    public void Begin()
    {
        ReturnEverything();
        records.Clear();
        seenHoppers.Clear();
        Aggro.Clear();
        RidePassages = UnmannedTransfers = Stored = Restored = CargoCompleted = Collected = 0;
        CargoLoads = CargoReturned = AutoRespawns = 0;
    }

    /// <summary>던전 끝: 살아 있는 광차·잔해를 거두고 포트를 내린다.</summary>
    public void End()
    {
        ReturnEverything();
        records.Clear();
        seenHoppers.Clear();
        UnregisterPorts();
        Aggro.Clear();
    }

    private void ReturnEverything()
    {
        foreach (var record in records)
        {
            if (record.Where != Place.Live) continue;
            var entity = record.Entity;
            uint lease = record.Lease;
            Unbind(record);
            record.Where = Place.Destroyed;
            Return(entity, lease);
        }
        foreach (var wreck in wrecks) Return(wreck.Entity, wreck.Lease);
        wrecks.Clear();
        ReturnStrays(null);
        carrying = null;
        pending = null;
        departClock = -1f;
        incomingSocket = -1;
    }

    // ── 방 떠나기·들어오기 ─────────────────────────────

    /// <summary>
    /// 지금 방을 떠나기 전(SwapRoom이 방 번호를 바꾸기 전 — 무대는 아직 이 방): 함께 옮기는 광차를 뺀 살아 있는 광차를 기록하고 풀로 돌려보낸다.
    /// 무인으로 포트에 들어간 광차는 다음 방으로 먼저 옮기고, 잔해·기록 없는 광차는 거둔다.
    /// </summary>
    public void LeaveRoom()
    {
        var stage = host.MineStage;
        int room = host.MineRoom;
        foreach (var record in records)
        {
            if (record.Where != Place.Live || record == carrying) continue;
            if (!record.Alive) { Lose(record); continue; }
            if (record.Portal != null && record.Cart.Mode == MineCart.State.Transit && TransferThroughPortal(record)) continue;
            Store(record, stage, room);
        }
        foreach (var wreck in wrecks) Return(wreck.Entity, wreck.Lease);
        wrecks.Clear();
        ReturnStrays(carrying != null ? carrying.Cart : null);
        UnregisterPorts();
        departClock = -1f;
        // 방 전투 적은 SwapRoom이 거둔다 — 대상 기록만 비운다.
        Aggro.Clear();
    }

    /// <summary>화물을 실은 광차가 방 room에 살아 있는지(탑승해 넘어온 광차 포함 — 방 넘기기는 방을 바꾼 순간 Room을 새 방으로 적는다). 적재 광차 습격 구성이 묻는다.</summary>
    public bool CargoCartIn(int room)
    {
        foreach (var record in records)
            if (record.Where == Place.Live && record.Room == room && record.Alive && record.Cart.HasCargo) return true;
        return false;
    }

    /// <summary>방에 들어온 뒤(EnterRoomStage 다음 — 무대에 출입구·레일·도크가 섰다): 출입구 포트를 올리고 이 방에 기록된 광차를 되살린다.</summary>
    public void EnterRoom()
    {
        UnregisterPorts();
        int room = host.MineRoom;
        var data = host.MineRoomData(room);
        var stage = host.MineStage;
        if (data == null || stage == null) return;
        RegisterPorts(room, data, stage);
        queue.Clear();
        foreach (var record in records)
        {
            if (record.Where != Place.Stored || record.Room != room) continue;
            Restore(record, stage, room);
        }
    }

    /// <summary>방 이동이 끝나 Player가 이 방에 섰다: 잠시 뒤 기다리던 광차가 이어 달린다.</summary>
    public void AfterArrival() => departClock = DepartDelay;

    private void Store(Record record, DungeonRoomStage stage, int room)
    {
        var cart = record.Cart;
        var cursor = cart.Cursor;
        record.Health = cart.Health;
        record.Cargo = cart.HasCargo;
        record.Speed = 0f;
        record.Socket = -1;
        switch (cart.Mode)
        {
            case MineCart.State.Docked:
            case MineCart.State.Parked:
                record.Mode = cart.Mode;
                break;
            case MineCart.State.Running:
            case MineCart.State.Waiting:
            case MineCart.State.Transit:
                record.Mode = MineCart.State.Waiting;
                record.Speed = cart.RailSpeed;
                break;
            case MineCart.State.Lowering:
                // 승강기로 내려가는 중에 방을 떠났다 — 그 자리에서 거둔다(하역을 이미 마쳤거나 빈 차다).
                Retire(record);
                return;
            default:
                // 공중(점프대·끊긴 레일)이면 자리를 정할 수 없다 — 잃은 것으로 본다.
                Lose(record);
                return;
        }
        record.RailProp = cursor.IsValid && stage != null && cursor.Track.Rail != null ? stage.PropIndexOf(cursor.Track.Rail) : -1;
        if (record.RailProp < 0) { Lose(record); return; }
        record.Distance = cursor.Distance;
        record.Direction = cursor.Direction >= 0 ? 1 : -1;
        record.Room = room;
        var entity = record.Entity;
        uint lease = record.Lease;
        Unbind(record);
        record.Where = Place.Stored;
        Stored++;
        Return(entity, lease);
    }

    private void Restore(Record record, DungeonRoomStage stage, int room)
    {
        MineRailCursor at;
        if (record.Socket >= 0)
        {
            var port = PortFor(room, record.Socket);
            int slot = Queued(record.Socket) + (record.Socket == incomingSocket ? 1 : 0);
            if (port == null || !TryPortCursor(port, slot, out at))
            {
                Debug.LogWarning($"[MineCartFleet] 방 {room} 출입구 {record.Socket}에 광차를 세울 레일이 없어 터널에서 기다리던 광차를 잃었습니다(출입구 파인 칸 바닥까지 레일을 이어 두세요).");
                Lose(record);
                return;
            }
            queue.Add(record.Socket);
            // 탑승해 들어오는 광차가 바로 뒤에서 출발하므로 앞의 광차가 그보다 느리게 나가지 않게 한다.
            if (record.Socket == incomingSocket) record.Speed = Mathf.Max(record.Speed, incomingSpeed);
        }
        else if (!TryRailCursor(stage, record.RailProp, record.Distance, record.Direction, out at))
        {
            Debug.LogWarning($"[MineCartFleet] 방 {room}의 레일(props {record.RailProp})을 찾지 못해 보관한 광차를 잃었습니다.");
            Lose(record);
            return;
        }
        var cart = Spawn(record, at);
        if (cart == null) { Lose(record); return; }
        if (record.Mode == MineCart.State.Docked) cart.Place(HomeDock(record, stage, room), at, record.Cargo);
        else cart.WarpTo(at, record.Speed, record.Mode == MineCart.State.Parked ? MineCart.State.Parked : MineCart.State.Waiting);
        Bind(record, cart);
        record.Where = Place.Live;
        record.Room = room;
        Restored++;
        cart.Restore(record.Health, record.Cargo, record.CargoRoom, record.CargoSlot, record.CargoIndex);
    }

    private int Queued(int socket)
    {
        int count = 0;
        foreach (int queued in queue) if (queued == socket) count++;
        return count;
    }

    // ── 매 프레임 ─────────────────────────────

    /// <summary>DungeonManager.Update(관 통과 감지보다 먼저)가 부른다: 잔해 정리, 무인 터널 이동, 탑승 광차 방 넘기기 시작, 기다리던 광차 출발.</summary>
    public void Tick(float dt)
    {
        for (int i = wrecks.Count - 1; i >= 0; i--)
        {
            var wreck = wrecks[i];
            wreck.Clock += dt;
            if (wreck.Clock < WreckTime) { wrecks[i] = wreck; continue; }
            Return(wreck.Entity, wreck.Lease);
            wrecks.RemoveAt(i);
        }
        if (carrying == null)
        {
            for (int i = 0; i < records.Count; i++)
            {
                var record = records[i];
                if (record.Where != Place.Live) continue;
                if (!record.Alive) { Lose(record); continue; }
                bool ridden = record.Ride != null && record.Ride.IsRiding;
                if (ridden)
                {
                    if (TryRide(record)) break;   // 방 넘기기를 시작했다(이번 프레임은 여기까지)
                    continue;
                }
                if (record.Portal != null && record.Cart.Mode == MineCart.State.Transit) TransferThroughPortal(record);
            }
        }
        if (departClock >= 0f)
        {
            departClock -= dt;
            if (departClock < 0f) DepartWaiting(-1);
        }
        Aggro.Tick(dt);
    }

    // 기다리던 광차를 출발시킨다(socket ≥ 0이면 그 도착 출입구 줄만). 함께 옮기는 광차는 연출이 따로 출발시킨다.
    private void DepartWaiting(int socket)
    {
        int room = host.MineRoom;
        foreach (var record in records)
        {
            if (record.Where != Place.Live || record == carrying || record.Room != room || !record.Alive) continue;
            if (socket >= 0 && record.Socket != socket) continue;
            if (record.Cart.Mode != MineCart.State.Waiting) continue;
            record.Cart.Depart();
            record.Socket = -1;
        }
    }

    // 무인 광차가 열린 포트로 들어갔다: 다음 방 도착 출입구 터널 대기로 옮긴다(체력·적재물·속력 유지).
    private bool TransferThroughPortal(Record record)
    {
        var port = record.Portal;
        record.Portal = null;
        var data = port != null ? host.MineRoomData(port.RoomId) : null;
        var placement = data != null && data.doors != null && port.Socket >= 0 && port.Socket < data.doors.Length ? data.doors[port.Socket] : null;
        if (placement == null || !placement.Connected || host.MineRoomData(placement.toRoom) == null) return false;
        var cart = record.Cart;
        record.Health = cart.Health;
        record.Cargo = cart.HasCargo;
        record.Speed = cart.RailSpeed;
        record.Mode = MineCart.State.Waiting;
        record.Room = placement.toRoom;
        record.Socket = placement.toSocket;
        record.RailProp = -1;
        var entity = record.Entity;
        uint lease = record.Lease;
        Unbind(record);
        record.Where = Place.Stored;
        UnmannedTransfers++;
        Return(entity, lease);
        return true;
    }

    // 탑승 광차가 열린 포트에 CoverLead초 거리 안으로 다가왔거나 이미 터널 앞에 섰으면 방 넘기기를 시작한다.
    private bool TryRide(Record record)
    {
        if (pending != null || !host.MinePassageOpen) return false;
        var cart = record.Cart;
        MineRailDoorPort port = null;
        if (cart.Mode == MineCart.State.Transit) port = record.Portal;
        else if (cart.TryPortalAhead(cart.MaxSpeed * CoverLead + 1f, out var ahead, out float distance) && distance <= cart.Speed * CoverLead + .05f)
            port = ahead as MineRailDoorPort;
        if (port == null || port.Door == null || !port.PortalOpen || port.RoomId != host.MineRoom) return false;
        var data = host.MineRoomData(port.RoomId);
        var placement = data != null && data.doors != null && port.Socket >= 0 && port.Socket < data.doors.Length ? data.doors[port.Socket] : null;
        var rider = record.Ride.Rider;
        if (placement == null || !placement.Connected || rider == null) return false;
        pending = new PendingRide { Record = record, Port = port, ToSocket = placement.toSocket };
        bool started = host.StartMinePassage(port, rider);
        pending = null;
        return started;
    }

    // ── 광차 방 넘기기(MineCartPassageEffectSO.Play가 부른다) ─────────────────────────────

    /// <summary>
    /// 탑승 광차 방 넘기기 연출. StartMinePassage 안에서 곧바로 불리므로 기다리던 요청을 지금 집는다(본문은 PassageRoutine이 돌린다).
    /// 덮기(광차는 계속 달려 터널에 들어감) → 방 교체(이 광차는 보관하지 않고 함께 옮긴다) → 도착 포트 안쪽에 광차·탑승자 순간이동 → 터널 속 → 걷기와 함께 출발.
    /// 덮는 중에 광차가 부서지거나 터널에 들어가지 못하면 방을 바꾸지 않고 거둔다(context.Cancelled).
    /// 도착 출입구에 레일이 없으면 광차를 잃고 Player만 도착 출입구 앞에 세운다(context.Completed = false → DungeonManager 대체 경로).
    /// </summary>
    internal IEnumerator RideThrough(DungeonPassageContext context, MineCartPassageEffectSO look)
    {
        var ride = pending;
        pending = null;
        return RideRoutine(context, look, ride);
    }

    private IEnumerator RideRoutine(DungeonPassageContext context, MineCartPassageEffectSO look, PendingRide request)
    {
        if (context == null) yield break;
        if (request == null || look == null || !request.Record.Alive || context.Player == null || request.Record.Ride == null || !request.Record.Ride.IsRiding)
        {
            context.Cancelled = true;
            yield break;
        }
        var record = request.Record;
        var cart = record.Cart;
        var ride = record.Ride;
        var player = context.Player;
        var from = request.Port;
        var rules = DungeonRulesSO.Default;
        DungeonPassageOverlay screen = null;
        WavePlayerStart hold = null;
        bool ownsHold = false;
        carrying = record;
        ride.PassageLock = true;
        try
        {
            // 관 통과와 같이 화면이 가려진 동안 피해를 받지 않게 보호 구속을 겹친다(탑승 구속은 그대로 — 풀 때 탑승 구속이 남아 있어 갇힘이 유지된다).
            hold = HoldFor(player, out ownsHold);
            screen = look.Overlay(rules);
            if (screen != null)
            {
                screen.Begin(new Vector2(from.Outward, 0f));
                // 광차가 들어가는 터널 입구 자리에서 덮기가 시작되는 화면(폐광 갱도)만 쓰고, 관 속 화면은 무시한다.
                screen.FocusEntry(from.StopPoint + Vector2.up * PortalFocusHeight);
            }
            Play(look.enterFeedback != null ? look.enterFeedback : rules != null ? rules.passageEnterFeedback : null, from.Door.transform.position);

            // 1) 덮기: 광차는 계속 달려 터널 진입 자리(Transit)에 선다. 다 덮고 터널에 들어간 뒤에 방을 바꾼다.
            float cover = Mathf.Max(.02f, look.coverDuration), limit = cover + Mathf.Max(.1f, look.transitLimit);
            float time = 0f;
            bool cancel = false;
            while (true)
            {
                if (!record.Alive || cart.Mode == MineCart.State.Destroyed || !ride.IsRiding) { cancel = true; break; }
                if (screen != null) screen.SetCoverage(Ease(time / cover), 0f);
                if (time >= cover && cart.Mode == MineCart.State.Transit) break;
                if (time >= limit) { cancel = true; break; }
                yield return null;
                time += Time.deltaTime;
            }
            if (cancel)
            {
                // 터널 앞에서 부서졌거나 다른 갈래·공중으로 빠졌다: 지금 방에 남기고 덮던 화면을 걷는다.
                context.Cancelled = true;
                float shown = Ease(time / cover);
                float reveal = Mathf.Max(.02f, look.revealDuration);
                for (float t = 0f; t < reveal; t += Time.deltaTime)
                {
                    if (screen != null) screen.SetCoverage(shown, Ease(t / reveal));
                    yield return null;
                }
                yield break;
            }
            if (screen != null) screen.SetCoverage(1f, 0f);

            // 2) 방 교체: 이 광차는 보관하지 않는다(carrying). 같은 도착 출입구에 기다리던 광차는 한 칸씩 안쪽에 선다.
            float carry = Mathf.Max(cart.RailSpeed, look.minArrivalSpeed);
            incomingSocket = request.ToSocket;
            incomingSpeed = carry;
            try { context.SwapRoom?.Invoke(); }
            finally { incomingSocket = -1; }
            if (!context.Swapped) { context.Cancelled = true; yield break; }
            record.Room = host.MineRoom;

            // 3) 도착 출입구 포트 안쪽(터널 진입 자리와 같은 자리)에 광차와 탑승자를 옮기고 카메라를 바로 맞춘다.
            var arrival = PortFor(host.MineRoom, request.ToSocket);
            if (arrival == null || !TryPortCursor(arrival, 0, out var at))
            {
                Debug.LogWarning($"[MineCartFleet] 도착 방 {host.MineRoom} 출입구 {request.ToSocket}에 레일이 없어 광차를 잃었습니다. Player만 출입구 앞에 세웁니다(레일 출입구끼리 잇도록 템플릿을 확인하세요).");
                LoseCarried(record);
                yield break;
            }
            cart.WarpTo(at, carry, MineCart.State.Waiting);
            FacilityRide.RelocateFeet(player, cart.Deck);
            ride.Resync();
            SnapCamera();
            RidePassages++;

            // 4) 터널 속.
            float travel = Mathf.Max(0f, look.travelDuration);
            for (float t = 0f; t < travel; t += Time.deltaTime)
            {
                if (screen != null) screen.SetCoverage(1f, 0f);
                yield return null;
            }

            // 5) 걷기와 함께 출발: 같은 출입구에 기다리던 광차가 먼저, 탄 광차가 뒤따라 나온다.
            //    카메라가 새 방을 비춘 뒤라 도착 터널 입구의 화면 자리로 출구가 열린다(그 기능이 있는 화면만).
            if (screen != null) screen.FocusExit(arrival.StopPoint + Vector2.up * PortalFocusHeight);
            DepartWaiting(request.ToSocket);
            if (record.Alive) cart.Depart();
            Play(look.exitFeedback != null ? look.exitFeedback : rules != null ? rules.passageExitFeedback : null,
                arrival.Door != null ? arrival.Door.transform.position : (Vector3)arrival.StopPoint);
            float show = Mathf.Max(.02f, look.revealDuration);
            for (float t = 0f; t < show; t += Time.deltaTime)
            {
                if (screen != null) screen.SetCoverage(1f, Ease(t / show));
                yield return null;
            }
            if (screen != null) screen.Hide();
            context.Completed = true;
        }
        finally
        {
            carrying = null;
            if (ride != null) ride.PassageLock = false;
            try { if (ownsHold && hold != null) hold.Release(); }
            finally { if (screen != null) screen.Hide(); }
        }
    }

    // 도착 레일이 없을 때: 탑승을 풀고 광차를 잃는다(부서진 것으로 — 도크에서 재조립).
    private void LoseCarried(Record record)
    {
        var ride = record.Ride;
        if (ride != null && ride.IsRiding) ride.Dismount(false);
        Lose(record);
    }

    // WaveManager가 쓰는 WavePlayerStart로 보호 구속을 겹친다(관 통과 연출과 같은 경로). 이미 잡고 있으면 그대로 쓰고 풀지 않는다.
    private static WavePlayerStart HoldFor(PlayerController player, out bool owns)
    {
        owns = false;
        var waves = WaveManager.ActiveInstance;
        if (waves == null || player == null) return null;
        if (!waves.TryGetComponent(out WavePlayerStart hold)) hold = waves.gameObject.AddComponent<WavePlayerStart>();
        if (hold.IsHoldingPlayer) return hold;
        hold.HoldForPassage();
        owns = hold.IsHoldingPlayer;
        return hold;
    }

    // 이전 카메라 상태에서 보간하지 않고 새 방(SwapRoom이 맞춘 경계)으로 바로 맞춘다(관 통과 연출과 같음).
    private static void SnapCamera()
    {
        var room = RoomManager.Instance != null ? RoomManager.Instance.CurrentRoom : null;
        if (room != null && room.VirtualCamera != null) room.VirtualCamera.PreviousStateIsValid = false;
        var view = Camera.main;
        if (view != null && view.TryGetComponent(out CinemachineBrain brain) && brain.ActiveVirtualCamera is CinemachineVirtualCameraBase active)
            active.PreviousStateIsValid = false;
    }

    // ── 도크 접점(IMineCartDockHost를 DungeonManager가 넘긴다) ─────────────────────────────

    /// <summary>도크가 처음 광차를 내기 전에 묻는다. 기록이 없으면 Spawn, 광차가 다른 곳에 있으면 Away(이 방에 되살아 있으면 도크가 붙든다), 부서졌으면 Wrecked.</summary>
    public MineDockClaim ClaimDock(PropMineCartDock dock)
    {
        int room = host.MineRoom;
        var record = FindHome(dock, room);
        if (record == null) return MineDockClaim.Spawn;
        // 운송을 마친 도크는 완료 모습(목표 도크는 방 무대도 같은 값을 준다)으로 서고, 광차가 부서졌거나 승강기로 거둬졌어도 새 광차를 내지 않는다.
        if (record.Delivered) dock.SetCompleted(true, true);
        switch (record.Where)
        {
            case Place.Live:
                if (record.Alive && record.Room == room) dock.Adopt(record.Cart);
                return MineDockClaim.Away;
            case Place.Stored:
                return MineDockClaim.Away;
            case Place.Retired when dock.AutoRespawn:
                // 하역장 출발대: 거둔 빈 광차 대신 새 빈 광차를 바로 세운다(화물 목표가 남았을 때만 — 다 운송했으면 비워 둔다).
                return host.MineWantsEmptyCarts ? MineDockClaim.Spawn : MineDockClaim.Away;
            default:
                return record.Delivered ? MineDockClaim.Away : MineDockClaim.Wrecked;
        }
    }

    /// <summary>
    /// 적재 호퍼가 방이 세워진 뒤 처음 묻는다(2차 재설계): 이 호퍼의 화물이 이미 광차에 실려 나갔는지(실은 광차가 살아 있거나 보관 중).
    /// HUD가 '미확인'과 '대기'를 가르도록 본 호퍼도 적는다. 목표 슬롯이 아닌 호퍼는 기록하지 않는다(false).
    /// </summary>
    public bool ClaimHopper(PropMineCartDock hopper)
    {
        if (hopper == null || !hopper.IsObjective) return false;
        int room = hopper.RoomId >= 0 ? hopper.RoomId : host.MineRoom;
        seenHoppers[hopper.Index] = room;
        return CarrierOf(room, hopper.Slot) != null;
    }

    // (방, 목표 슬롯) 호퍼의 화물을 실은 광차 기록(살아 있거나 보관 중). 없으면 null.
    private Record CarrierOf(int room, int slot)
    {
        if (slot < 0) return null;
        foreach (var record in records)
            if ((record.Where == Place.Live || record.Where == Place.Stored) && record.Cargo && !record.CargoFromHome && record.CargoRoom == room && record.CargoSlot == slot)
                return record;
        return null;
    }

    /// <summary>도크가 광차를 냈다(처음·재조립): 기록을 만들거나 새 광차를 잇는다.</summary>
    public void DockSpawnedCart(PropMineCartDock dock, MineCart cart, bool rebuilt)
    {
        if (cart == null) return;
        int room = host.MineRoom;
        var record = FindHome(dock, room);
        if (record == null)
        {
            HomeKey(dock, out int prop, out int slot);
            record = new Record { HomeRoom = room, HomeProp = prop, HomeSlot = slot, ObjectiveIndex = slot >= 0 ? dock.Index : -1 };
            records.Add(record);
        }
        else if (record.Where == Place.Live && record.Cart != cart)
        {
            // 같은 도크 기록이 아직 살아 있는 다른 광차를 들고 있으면(있어선 안 됨) 옛 광차를 거둔다.
            var old = record.Entity;
            uint lease = record.Lease;
            Unbind(record);
            Return(old, lease);
        }
        record.Where = Place.Live;
        record.Room = room;
        record.Socket = -1;
        Bind(record, cart);
        record.Prefab = record.Entity != null && record.Entity.poolPrefab != null ? record.Entity.poolPrefab : dock != null ? dock.CartPrefab : null;
        // 도크가 낸 광차의 화물은 도크가 실은 것이다(12-08 화물 도크). 빈 차(하역장 출발대)는 호퍼에서 실을 때 출처를 적는다.
        record.Cargo = cart.HasCargo;
        record.CargoFromHome = cart.HasCargo;
        ClearCargoSource(record);
        if (rebuilt && dock != null && dock.AutoAssembly) AutoRespawns++;   // 상호작용 재조립은 세지 않는다
    }

    // ── 광차 사건 ─────────────────────────────

    private void OnExploded(MineCart cart, string reason)
    {
        cart.Exploded -= OnExploded;
        var record = Find(cart);
        if (record == null) return;
        wrecks.Add(new Wreck { Entity = record.Entity, Lease = record.Lease, Clock = 0f });
        Unbind(record);
        MarkDestroyed(record);
    }

    // 적재 호퍼가 화물을 다 실었다(2차 재설계): 출처(호퍼 방·목표 슬롯·진행 번호)를 기록에 적는다 — 보관·복원·부서짐·하역이 이 값을 쓴다.
    private void OnCargoLoaded(MineCart cart)
    {
        var record = Find(cart);
        if (record == null) return;
        record.Cargo = true;
        record.CargoFromHome = false;
        record.CargoRoom = cart.CargoRoom;
        record.CargoSlot = cart.CargoSlot;
        record.CargoIndex = cart.CargoIndex;
        CargoLoads++;
    }

    // 하역 단말기가 화물을 내렸다(팔이 화물을 잡은 순간 — 그 뒤 광차가 부서져도 운송은 끝났다).
    // 호퍼에서 실은 화물(2차 재설계)이면 출처 호퍼의 목표를 채운다(하역장 출발대는 운송을 마친 것으로 적지 않는다 — 계속 빈 광차를 낸다).
    // 화물 목표 도크의 광차면 도크 방 기준으로 목표를 채운다(도크 하나당 한 번). 목표가 아닌 화물 도크도 운송을 마친 것으로 적는다
    // (운송을 마친 도크는 새 광차를 내지 않는다 — 빈 광차는 단말기 승강기가 거둔다).
    private void OnCargoUnloaded(MineCart cart)
    {
        var record = Find(cart);
        if (record == null) return;
        bool fromHome = record.CargoFromHome;
        int sourceRoom = record.CargoRoom, sourceSlot = record.CargoSlot, sourceIndex = record.CargoIndex;
        record.Cargo = false;
        record.CargoFromHome = false;
        ClearCargoSource(record);
        if (!fromHome)
        {
            if (sourceIndex < 0) return;   // 목표가 아닌 호퍼의 화물 — 운송만 끝났다
            if (host.CompleteCargo(sourceRoom, sourceSlot, sourceIndex)) CargoCompleted++;
            else Debug.LogWarning($"[MineCartFleet] 방 {sourceRoom} 슬롯 {sourceSlot} 호퍼 화물(목표 {sourceIndex})을 하역했지만 던전 목표가 받아들이지 않았습니다(던전이 끝났거나 이미 채움).");
            return;
        }
        if (record.Delivered) return;
        if (record.ObjectiveIndex < 0)
        {
            record.Delivered = true;
            HomeDock(record, host.MineStage, host.MineRoom)?.SetCompleted(true, false);
            return;
        }
        if (host.CompleteCargo(record.HomeRoom, record.HomeSlot, record.ObjectiveIndex))
        {
            record.Delivered = true;
            CargoCompleted++;
        }
        else Debug.LogWarning($"[MineCartFleet] 방 {record.HomeRoom} 슬롯 {record.HomeSlot} 화물(목표 {record.ObjectiveIndex})을 하역했지만 던전 목표가 받아들이지 않았습니다(던전이 끝났거나 배정이 다름).");
    }

    // 하역 단말기 승강기가 빈 광차를 바닥까지 내렸다: 기록을 '거둠'으로 적고 풀로 돌려보낸다(단말기는 이미 돌아간 광차를 다시 돌려보내지 않는다).
    private void OnRetired(MineCart cart)
    {
        var record = Find(cart);
        if (record != null) Retire(record);
    }

    private void Retire(Record record)
    {
        var entity = record.Entity;
        uint lease = record.Lease;
        Unbind(record);
        record.Where = Place.Retired;
        if (record.Cargo) ReturnCargoToHopper(record);   // 하역 전에 거둬지는 일은 없지만 화물이 남았으면 호퍼로 돌린다
        record.Cargo = false;
        record.CargoFromHome = false;
        ClearCargoSource(record);
        record.Speed = 0f;
        record.Socket = -1;
        record.Portal = null;
        Collected++;
        Return(entity, lease);
        // 하역장 출발대(자동 재출고)는 화물 목표가 남았으면 새 빈 광차를 조립한다(다른 방이면 돌아왔을 때 ClaimDock이 Spawn을 돌려준다).
        // 그 밖의 도크는 운송하지 않은 광차(빈 차)를 거뒀으면 다시 조립할 수 있다(부서진 것과 같다 — 다른 방이면 돌아왔을 때 ClaimDock이 Wrecked를 돌려준다).
        var dock = HomeDock(record, host.MineStage, host.MineRoom);
        if (dock == null) return;
        if (dock.AutoRespawn) dock.BeginAutoRespawn();
        else if (!record.Delivered) dock.MarkWrecked();
    }

    private void OnPortReached(MineRailDoorPort port, MineCart cart)
    {
        var record = Find(cart);
        if (record == null || record == carrying) return;
        // 이 자리에서는 옮기지 않는다(광차의 물리 틱 안이다) — Tick이 무인이면 다음 방으로 옮기고, 탔으면 방 넘기기를 시작한다.
        record.Portal = port;
    }

    // 광차를 잃었다(공중·레일 없음·풀 반납): 살아 있으면 거두고 부서진 것으로 적는다.
    private void Lose(Record record)
    {
        var entity = record.Entity;
        uint lease = record.Lease;
        bool alive = record.Alive;
        Unbind(record);
        MarkDestroyed(record);
        if (alive) Return(entity, lease);
    }

    private void MarkDestroyed(Record record)
    {
        record.Where = Place.Destroyed;
        record.Health = 0f;
        // 호퍼에서 실은 화물은 호퍼로 돌아간다(2차 재설계 — 다시 빈 광차로 가지러 간다).
        if (record.Cargo) ReturnCargoToHopper(record);
        record.Cargo = false;
        record.CargoFromHome = false;
        ClearCargoSource(record);
        record.Socket = -1;
        record.Portal = null;
        // 도크가 지금 방에 서 있으면 바로 재조립을 연다(다른 방이면 돌아왔을 때 ClaimDock이 Wrecked를 돌려준다). 운송을 마친 도크는 열지 않는다.
        if (record.Delivered) return;
        var stage = host.MineStage;
        int room = host.MineRoom;
        var dock = HomeDock(record, stage, room);
        if (dock != null) dock.MarkWrecked();
    }

    // 실은 광차가 사라진 호퍼 화물을 되돌린다: 호퍼가 지금 방에 서 있으면 바로 다시 실을 수 있게 하고, 다른 방이면 기록만 지운다
    // (그 방을 다시 세울 때 ClaimHopper가 '실려 나가지 않음'을 돌려준다). 도크가 실은 화물(12-08)은 되돌릴 곳이 없다.
    private void ReturnCargoToHopper(Record record)
    {
        if (record.CargoFromHome || record.CargoSlot < 0) return;
        CargoReturned++;
        if (record.CargoRoom != host.MineRoom) return;
        var stage = host.MineStage;
        if (stage != null && stage.ObjectiveFor(record.CargoSlot) is PropMineCartDock hopper && hopper.IsHopper) hopper.ReturnCargo();
    }

    private static void ClearCargoSource(Record record)
    {
        record.CargoRoom = record.CargoSlot = record.CargoIndex = -1;
    }

    // ── HUD(읽기 전용) ─────────────────────────────

    /// <summary>
    /// 화물 목표 진행 번호 index 광차의 표시 상태(HUD 광차 줄 — DungeonManager.Mine이 IDungeonMineSource로 넘긴다). 할당 없음.
    /// done = 던전 목표가 이미 채워졌는지(그러면 기록과 상관없이 운송 완료). 도크 방에 아직 가 보지 않아 기록이 없으면 미확인이다.
    /// 파괴의 here는 재조립할 도크가 지금 방에 있는지다(그 줄을 흐리지 않는다).
    /// </summary>
    public DungeonMineCartInfo InfoFor(int index, bool done)
    {
        if (done) return new DungeonMineCartInfo(DungeonMineCartStatus.Delivered, 0f, false);
        if (index < 0) return default;
        int room = host.MineRoom;
        Record record = null;
        for (int i = 0; i < records.Count; i++)
        {
            var candidate = records[i];
            // 2차 재설계: 줄 = 화물. 호퍼 화물을 실은 광차가 있으면 그 광차 상태를 보인다.
            if (candidate.Cargo && !candidate.CargoFromHome && candidate.CargoIndex == index
                && (candidate.Where == Place.Live || candidate.Where == Place.Stored)) { record = candidate; break; }
            if (record == null && candidate.ObjectiveIndex == index) record = candidate;
        }
        if (record == null)
        {
            // 호퍼에서 실리기를 기다리는 화물(실은 광차 없음 — 막대 없이 '대기'). 호퍼 방에 아직 가 보지 않았으면 미확인.
            if (seenHoppers.TryGetValue(index, out int hopperRoom)) return new DungeonMineCartInfo(DungeonMineCartStatus.Docked, -1f, hopperRoom == room);
            return default;
        }
        if (record.Delivered) return new DungeonMineCartInfo(DungeonMineCartStatus.Delivered, 0f, false);
        // 거둔 광차가 운송 전이면(화물 목표 광차는 늘 화물을 싣고 하역부터 하므로 실제로는 없다) 부서진 것처럼 재조립할 도크를 가리킨다.
        if (record.Where == Place.Destroyed || record.Where == Place.Retired) return new DungeonMineCartInfo(DungeonMineCartStatus.Destroyed, 0f, record.HomeRoom == room);
        if (record.Where == Place.Stored)
            return new DungeonMineCartInfo(record.Mode == MineCart.State.Docked ? DungeonMineCartStatus.Docked : DungeonMineCartStatus.Stopped,
                Ratio(record.Health, record.MaxHealth), false);
        var cart = record.Cart;
        if (!record.Alive || cart == null) return new DungeonMineCartInfo(DungeonMineCartStatus.Stopped, Ratio(record.Health, record.MaxHealth), false);
        DungeonMineCartStatus status;
        switch (cart.Mode)
        {
            case MineCart.State.Docked: status = DungeonMineCartStatus.Docked; break;
            case MineCart.State.Running: status = cart.Held ? DungeonMineCartStatus.Stopped : DungeonMineCartStatus.Running; break;   // 줄 서서 멈춤 = 정차
            case MineCart.State.Airborne:
            case MineCart.State.Transit: status = DungeonMineCartStatus.Running; break;
            case MineCart.State.Destroyed: return new DungeonMineCartInfo(DungeonMineCartStatus.Destroyed, 0f, record.HomeRoom == room);
            default: status = DungeonMineCartStatus.Stopped; break;   // Parked(정차 장치)·Waiting(터널 대기)
        }
        if (record.Ride != null && record.Ride.IsRiding) status = DungeonMineCartStatus.Riding;
        return new DungeonMineCartInfo(status, Ratio(cart.Health, cart.MaxHealth), record.Room == room);
    }

    private static float Ratio(float value, float max) => max > 0f ? Mathf.Clamp01(value / max) : 0f;

    // ── 보조 ─────────────────────────────

    private void Bind(Record record, MineCart cart)
    {
        record.Cart = cart;
        record.Ride = cart.GetComponent<MineCartRide>();
        record.Entity = cart.GetComponent<WorldEntityBase>();
        record.Lease = record.Entity != null ? record.Entity.PoolLease : 0;
        record.Portal = null;
        record.MaxHealth = cart.MaxHealth;
        cart.Exploded -= OnExploded;
        cart.Exploded += OnExploded;
        cart.CargoUnloaded -= OnCargoUnloaded;
        cart.CargoUnloaded += OnCargoUnloaded;
        cart.CargoLoaded -= OnCargoLoaded;
        cart.CargoLoaded += OnCargoLoaded;
        cart.Retired -= OnRetired;
        cart.Retired += OnRetired;
    }

    private void Unbind(Record record)
    {
        if (record.Cart != null)
        {
            record.Cart.Exploded -= OnExploded;
            record.Cart.CargoUnloaded -= OnCargoUnloaded;
            record.Cart.CargoLoaded -= OnCargoLoaded;
            record.Cart.Retired -= OnRetired;
        }
        record.Cart = null;
        record.Ride = null;
        record.Entity = null;
        record.Lease = 0;
        record.Portal = null;
    }

    private Record Find(MineCart cart)
    {
        if (cart == null) return null;
        foreach (var record in records) if (record.Cart == cart) return record;
        return null;
    }

    // 도크의 기록 열쇠: 무대 Prop이면 props 번호, 던전 목표 슬롯에 선 화물 도크면 목표 슬롯(둘 다 아니면 열쇠 없음 — 기록을 찾지 않는다).
    private void HomeKey(PropMineCartDock dock, out int prop, out int slot)
    {
        var stage = host.MineStage;
        prop = stage != null && dock != null ? stage.PropIndexOf(dock) : -1;
        slot = prop < 0 && dock != null && dock.IsObjective ? dock.Slot : -1;
    }

    private Record FindHome(PropMineCartDock dock, int room)
    {
        HomeKey(dock, out int prop, out int slot);
        if (prop < 0 && slot < 0) return null;
        foreach (var record in records)
        {
            if (record.HomeRoom != room) continue;
            if (prop >= 0 ? record.HomeProp == prop : record.HomeProp < 0 && record.HomeSlot == slot) return record;
        }
        return null;
    }

    private static PropMineCartDock HomeDock(Record record, DungeonRoomStage stage, int room)
    {
        if (record == null || stage == null || record.HomeRoom != room) return null;
        if (record.HomeProp >= 0)
        {
            var go = stage.PropObject(record.HomeProp);
            return go != null ? go.GetComponentInChildren<PropMineCartDock>() : null;
        }
        return record.HomeSlot >= 0 ? stage.ObjectiveFor(record.HomeSlot) as PropMineCartDock : null;
    }

    private MineCart Spawn(Record record, MineRailCursor at)
    {
        if (record.Prefab == null || WorldEntityPool.Instance == null) return null;
        Vector2 p = at.Position;
        float z = at.Track != null && at.Track.Rail != null ? at.Track.Rail.transform.position.z : 0f;
        var entity = WorldEntityPool.Instance.Spawn(record.Prefab, new Vector3(p.x, p.y, z), Quaternion.identity);
        if (entity == null) return null;
        if (entity.TryGetComponent<MineCart>(out var cart)) return cart;
        entity.ForceReturnToPool();
        return null;
    }

    private static void Return(WorldEntityBase entity, uint lease)
    {
        if (entity != null && entity.PoolLease == lease && entity.gameObject.activeSelf) entity.ForceReturnToPool();
    }

    // 기록에 없는 광차(검사·도구가 직접 낸 것 등)는 방을 떠날 때 거둔다(새 방에 남으면 지형과 겹친다).
    private void ReturnStrays(MineCart keep)
    {
        scratch.Clear();
        scratch.AddRange(MineCart.Active);
        foreach (var cart in scratch)
        {
            if (cart == null || cart == keep) continue;
            var record = Find(cart);
            if (record != null && record.Where == Place.Live) continue;
            if (cart.TryGetComponent<WorldEntityBase>(out var entity) && entity.gameObject.activeSelf) entity.ForceReturnToPool();
        }
        scratch.Clear();
    }

    // 레일이 있는 방에서만 포트를 올린다(폐광이 아닌 던전은 레일 망을 건드리지 않는다 — 레일 없는 방으로 들어온 광차는 어차피 이어 달릴 수 없어 잃는다).
    private void RegisterPorts(int room, DungeonRoomData data, DungeonRoomStage stage)
    {
        railScratch.Clear();
        stage.FindInProps(railScratch);
        bool hasRail = railScratch.Count > 0;
        railScratch.Clear();
        if (!hasRail) return;
        foreach (var door in stage.Doors)
        {
            if (door == null) continue;
            var port = MineRailDoorPort.ForDoor(door, OnPortReached);
            ports.Add(port);
            MineRailNetwork.RegisterStop(port);
        }
        var origin = host.MineOrigin;
        if (data.doors != null)
        {
            foreach (var placement in data.doors)
            {
                if (placement == null || placement.Connected) continue;
                var port = MineRailDoorPort.ForWall(room, placement, origin);
                ports.Add(port);
                MineRailNetwork.RegisterStop(port);
            }
        }
        // 목표가 배정되지 않은 슬롯의 레일 끝(2026-12-09 P4 — 슬롯 정차). 완충기 두 자리 모두 올린다 — 레일 끝이 닿는 쪽만 붙는다.
        var cargo = host.MineCargo;
        if (data.objectives == null || cargo == null) return;
        cargo.TryGetDockGeometry(out var offset, out var bufferLocal, out float gap);
        foreach (var slot in data.objectives)
        {
            if (slot == null || slot.Assigned || slot.info == null) continue;
            MineRailRoutes.SlotBuffers(slot.info.spawnPosition, offset, bufferLocal, out var side0, out var side1);
            foreach (var point in new[] { side0, side1 })
            {
                var stop = new MineRailSlotStop((Vector2)origin + point, gap);
                slotStops.Add(stop);
                MineRailNetwork.RegisterStop(stop);
            }
        }
    }

    private void UnregisterPorts()
    {
        foreach (var port in ports) MineRailNetwork.UnregisterStop(port);
        ports.Clear();
        foreach (var stop in slotStops) MineRailNetwork.UnregisterStop(stop);
        slotStops.Clear();
    }

    private MineRailDoorPort PortFor(int room, int socket)
    {
        foreach (var port in ports) if (port.RoomId == room && port.Socket == socket && !port.Sealed) return port;
        return null;
    }

    // 도착 출입구 포트의 막다른 끝에서 안쪽으로 터널 진입 자리(OpenGap) + slot × QueueSpacing 들어간 자리(갈림길은 곧게 지난다).
    private static bool TryPortCursor(MineRailDoorPort port, int slot, out MineRailCursor at)
    {
        if (!MineRailNetwork.TryFindStop(port, out _, out at)) return false;
        int switches = 0;
        MineRailNetwork.Advance(ref at, port.OpenGap + Mathf.Max(0, slot) * QueueSpacing, 0, out _, ref switches);
        return at.IsValid;
    }

    private static bool TryRailCursor(DungeonRoomStage stage, int railProp, float distance, int direction, out MineRailCursor at)
    {
        at = default;
        var go = stage != null ? stage.PropObject(railProp) : null;
        var rail = go != null ? go.GetComponentInChildren<PropMineRail>() : null;
        if (rail == null) return false;
        foreach (var track in MineRailNetwork.Tracks)
        {
            if (track.Rail != rail) continue;
            at = new MineRailCursor { Track = track, Distance = Mathf.Clamp(distance, 0f, track.Length), Direction = direction >= 0 ? 1 : -1 };
            return true;
        }
        return false;
    }

    private static void Play(FeedbackDataSO data, Vector3 position)
    {
        if (data != null && FeedbackPlayer.Instance != null) FeedbackPlayer.Instance.PlayExact(data, position, Quaternion.identity);
    }

    private static float Ease(float t)
    {
        t = Mathf.Clamp01(t);
        return t * t * (3f - 2f * t);
    }
}
