using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 폐광 3차 던전 루프 연결(G5a — 잔해·방 클리어·함정 상시 작동). 층 목표(floor.objective)가 MineHaulObjectiveSO면 그 층은 '루프'다(X23 — objectives.Objective로 판정하지 않는다).
/// - 잔해 장부(MineRubbleBook): 층 시작(BeginLoop)에 시작 방에 닿지 않은 모든 연결을 잔해로 막는다. 체력의 원본은 장부뿐이다(방을 나갔다 와도 유지, 층 재시작은 처음 값).
/// - 출입구 상태: 잔해가 남은 출입구는 Blocked(D79 — 잠금·봉인보다 먼저). 치우면 그 출입구만 조용히 Open으로(잔해 파괴음이 해제음을 대신한다).
/// - 잔해 실물(MineDoorRubble): 지금 방의 Blocked 출입구 파인 칸에 세우고 방을 떠날 때 거둔다(EnterMineRoom·LeaveMineRoom). 피해는 IMineRubbleHost.HitRubble로 장부에 넘어온다.
/// - 방 클리어(X20): 그 방에 닿는 잔해가 모두 치워졌을 때만이다. 적 전멸은 방 클리어가 아니다(OnRoomCleared가 루프에서는 전투 상태만 None으로 되돌린다 — 순찰 전멸과 같음).
///   닿는 잔해가 없는 방은 들어오는 순간 조용히 클리어된다(SwapRoom — 이어지는 Discover가 텔레포트 짝도 알린다). 클리어는 난이도 첫 클리어로 세지 않는다(D23).
/// - 함정(D31): 클리어와 무관하게 늘 작동한다(HazardsAlwaysOn — 방 세우기·HaltRoomHazards). 크레인·운반대는 들어오자마자 켠다(LoopArrival).
/// - 전투(G5c — X20·D20·D21): 동적 전투 방에 들어올 때마다(클리어한 방 재입장 포함 — spawnOnClearedRooms) 입장 1회 생성(LoopFight)을 낸다.
///   수 = min(목표, 동시 생존 상한), 전멸해도 더 내지 않고 방 클리어로 치지 않는다. 걸어서 들어오면 가로 띠 고르게(Spread, 감지 거리 반응),
///   광차를 타고 들어오면 광차 근처 가까운 순(Focus, 즉시 교전·적재 광차 조준 — 한쪽 무리 D75, Player 최소 거리 4칸 D74). 레일 걷는 면도 지상 적 받침(X24),
///   남은 잔해 출입구 근처에 가중(X25). 적은 방 단위로 생성·회수되므로 '광차를 따라옴'은 같은 방 안까지다(방을 넘어 따라오지 않는다).
/// - 탑승 반응(X12): 루프 방에서 광차에 타면 살아 있는 입장 생성 적 전부가 즉시 교전하고 적재 광차를 노린다(새 적은 만들지 않는다).
/// - 난이도(D22·D23): 규칙 SO의 threatMeasure가 HaulProgress면 운송 진행(적재 'load:{소환 번호}'·하역 'drop:{소환 번호}' 0~6점)으로 단계를 정한다(LoopProgress).
/// 루프가 아닌 층은 BeginLoop가 장부를 비우기만 하고 아무것도 바꾸지 않는다(LoopActive가 거짓 — 모든 분기가 기존 그대로).
/// </summary>
public sealed partial class DungeonManager : IDungeonRubbleSource, IMineRubbleHost, IDungeonThreatMeasureSource
{
    private readonly MineRubbleBook rubble = new MineRubbleBook();
    // 지금 방에 세운 잔해 실물(부품, 풀 개체, 대여 번호). 방을 떠나거나 층이 끝나면 거둔다.
    private readonly List<(MineDoorRubble part, DungeonProp entity, uint lease)> loopRubble = new List<(MineDoorRubble, DungeonProp, uint)>();
    private bool rubbleHooked;
    private bool rubbleHeld;
    private int rubbleWarnedSerial = -1;
    // G5c: 탑승 반응 구독(광차 기록은 DungeonManager마다 하나라 한 번만 건다)·생성 직전 다시 고르기용 진행 레일 임시 목록.
    private bool loopRideHooked;
    private readonly List<Vector2> loopLaneScratch = new List<Vector2>();

    /// <summary>G5c 검사용: 루프 입장 생성을 짠 수·탑승 반응 수·센 운송 진행 수(던전 인스턴스 누적).</summary>
    public int LoopFightsComposed { get; private set; }
    public int LoopBoardReactions { get; private set; }
    public int LoopProgressRecorded { get; private set; }

    // ── IDungeonThreatMeasureSource(HUD 문구 — 읽기 전용) ──
    DungeonThreatMeasure IDungeonThreatMeasureSource.Measure => threat.Measure;

    /// <summary>이 층의 루프 목표(층 목표가 MineHaulObjectiveSO가 아니면 null). floor 기준이라 BeginFloor 초반부터 EndFloor까지 같은 값이다(X23).</summary>
    public MineHaulObjectiveSO LoopObjective => floor != null ? floor.objective as MineHaulObjectiveSO : null;
    /// <summary>폐광 3차 던전 루프 층인지.</summary>
    public bool LoopActive => LoopObjective != null;
    /// <summary>함정이 방 클리어와 무관하게 늘 작동하는 층인지(루프 목표의 hazardsAlwaysOn — 6차 D31).</summary>
    public bool HazardsAlwaysOn => LoopObjective is MineHaulObjectiveSO haul && haul.hazardsAlwaysOn;
    /// <summary>잔해 장부(검사용 — 읽기 전용으로 쓸 것). 루프가 아닌 층은 비어 있다.</summary>
    public MineRubbleBook RubbleBook => rubble;

    // ── IDungeonRubbleSource(지도·HUD — 읽기 전용) ──
    public int RubbleTotal => rubble.Total;
    public int RubbleCleared => rubble.Cleared;
    public event Action<int, int> RubbleChanged;

    public bool RubbleAt(int roomId, int socket, out float health, out float healthMax)
    {
        health = healthMax = 0f;
        if (!rubble.TryGetLink(roomId, socket, out var link)) return false;
        health = rubble.Health(link);
        healthMax = rubble.HealthMax;
        return health > 0f;
    }

    // ── IMineRubbleHost(잔해 실물 → 장부) ──
    /// <summary>잔해 link에 Player 출처 피해 damage를 준다(출처 확인·피해 보정은 실물이 이미 했다). 장부가 받아들이면 true.</summary>
    public bool HitRubble(MineRubbleLink link, float damage)
    {
        if (floor == null || !LoopActive) return false;
        return rubble.TryDamage(link, damage, out _);
    }

    /// <summary>잔해 link의 남은 체력(장부에 없거나 치웠으면 0).</summary>
    public float RubbleHealth(MineRubbleLink link) => rubble.Health(link);

    /// <summary>지금 방 socket번 출입구에 세운 잔해 실물(없거나 이미 거뒀으면 null — 검사용).</summary>
    public MineDoorRubble LoopRubblePart(int socket)
    {
        foreach (var (part, entity, lease) in loopRubble)
            if (Alive(entity, lease) && part != null && part.Link.SocketIn(currentRoom) == socket) return part;
        return null;
    }

    /// <summary>지금 방에 세운 잔해 실물 수(이미 거둔 것 제외 — 검사용).</summary>
    public int LoopRubbleCount
    {
        get
        {
            int count = 0;
            foreach (var (_, entity, lease) in loopRubble) if (Alive(entity, lease)) count++;
            return count;
        }
    }

    // BeginFloor(방 상태를 만들고 시작 방을 발견한 직후, 시작 방을 세우기 전): 장부를 새로 만든다.
    // 루프가 아닌 층은 장부를 비우기만 한다(출입구·클리어·함정 규칙이 기존 그대로).
    private void BeginLoop(DungeonFloor next)
    {
        if (!rubbleHooked)
        {
            rubble.Changed += OnRubbleChanged;
            rubbleHooked = true;
        }
        ReturnLoopRubble();
        rubbleHeld = false;
        if (!(next != null && next.objective is MineHaulObjectiveSO haul)) { rubble.Reset(0f); return; }
        rubble.Reset(haul.rubbleHealth);
        int start = next.layout != null ? next.layout.startRoom : -1;
        // 시작 방(하역장)에 닿지 않은 모든 연결 출입구를 막는다(한 연결 = 잔해 하나 — 양쪽 방에서 같은 장부 값).
        for (int i = 0; i < next.rooms.Length; i++)
        {
            var room = next.rooms[i];
            if (room == null || room.Id < 0 || room.Id == start) continue;
            foreach (var door in room.doors)
            {
                if (door == null || !door.Connected || door.toRoom == start || next.Room(door.toRoom) == null) continue;
                rubble.Add(new MineRubbleLink(room.Id, door.socket, door.toRoom, door.toSocket));   // 반대편에서 이미 넣었으면 거절(같은 값)
            }
        }
    }

    // EndFloor: 잔해 실물을 거두고 장부를 비운다.
    private void EndLoop()
    {
        ReturnLoopRubble();
        rubbleHeld = false;
        rubble.Reset(0f);
    }

    // 출입구 상태 규칙의 첫 갈래(D79): 루프 층에서 이 출입구에 남은 잔해가 있으면 Blocked.
    private bool LoopBlocks(int roomId, DungeonDoorPlacement placement)
        => placement != null && LoopActive && rubble.Blocks(roomId, placement.socket);

    // AfterArrival(루프 층, G5c X20): 클리어한 방은 출구 재생·던전 조건을 먼저 보고, 클리어 안 한 방은 이동 시설(크레인·운반대)을 바로 켠다.
    // 그 뒤 입장 생성 대상(동적 전투 방 — 시작·보스·휴식 제외, 클리어한 방의 재방문은 spawnOnClearedRooms일 때만 — 첫 방문은 늘 생성)이면 입장 1회 생성을 낸다(순찰 전투 대신 — G5a 남은 문제 해소).
    // 손 배치 전투 방(동적 아님)은 G5a처럼 기존 습격형 전투를 쓴다.
    private void LoopArrival(DungeonRoomData room, DungeonRoomState state, int serial)
    {
        HookLoopRide();
        if (state.cleared)
        {
            PushExit(true);
            if (FloorConditionMet()) { BeginFloorClear(); return; }
        }
        else StartCoroutine(PowerUpRoom(room.Id, serial, RaidPowered));
        if (LoopFightEligible(room, state)) StartCoroutine(LoopFight(room, state, serial));
        else if (!state.cleared && !IsDynamicRoom(room) && HasFight(room)) StartCoroutine(RoomFight(room, state, serial));
    }

    // 루프 입장 생성 대상인지(D20: 클리어한 방 재입장도 spawnOnClearedRooms면 새로 생성). 첫 방문(visits 1 — SwapRoom이 방금 센 값)은
    // spawnOnClearedRooms와 상관없이 생성한다(X20 — 잔해 없는 방은 들어오는 순간 클리어되므로 cleared만 보면 D20 대안이 첫 입장까지 막는다).
    private bool LoopFightEligible(DungeonRoomData room, DungeonRoomState state)
    {
        var loop = LoopObjective;
        if (loop == null || state == null || floorCleared || !IsDynamicRoom(room)) return false;
        if (room.Kind != DungeonRoomKind.Combat || room.Id == floor.layout.startRoom || room.Id == floor.layout.bossRoom) return false;
        var template = room.node.template;
        if (template != null && template.HasTag(DungeonRoomTags.Rest)) return false;
        return !state.cleared || state.visits <= 1 || loop.spawnOnClearedRooms;
    }

    /// <summary>
    /// 루프 입장 1회 생성(G5c — X20·D20·D21): 도착한 프레임에 지금 Player·광차 자리로 구성을 짜서(구속 해제를 기다리지 않는다 — 탑승 중에는 늘 구속) 낸다.
    /// 잠그지 않고(bypass) 떠나면 SwapRoom이 거둔다. 전멸하면 전투 상태만 None으로 돌린다(방 클리어 아님 — 클리어는 잔해 치움). 보충 생성 없음.
    /// 이번 방문에 이미 전투가 있으면(같은 방문의 도착 처리가 두 번 불림) 다시 짜지 않는다(PatrolFight와 같은 확인 — 거두지 못하는 생성이 남지 않게).
    /// </summary>
    private IEnumerator LoopFight(DungeonRoomData room, DungeonRoomState state, int serial)
    {
        int visit = roomVisitSerial;
        if (serial != floorSerial || visit != roomVisitSerial || currentRoom != room.Id || encounter != null || floorCleared || WaveHalted() || LoopObjective == null) yield break;
        var request = LoopRequest(room);
        var items = ComposeDynamic(room, state, false, request, out var pacing);
        LoopFightsComposed++;
        if (!HasRequiredEnemy(items)) yield break;
        var rules = Rules;
        float startDelay = rules != null ? rules.encounterStartDelay : .5f;
        var fight = new DungeonEncounter(waves, items, Origin(), startDelay, terrain != null ? terrain.transform : transform, pacing, true);
        encounter = fight;
        int id = room.Id;
        bool focus = request.placement == DungeonSpawnPlacement.Focus;
        fight.Cleared += () => OnPatrolCleared(id, serial, fight);
        fight.RequiredChanged += (remaining, total) =>
        {
            if (serial != floorSerial || encounter != fight || phase != DungeonRoomPhase.Hostile) return;
            Raise(HostilesChanged, remaining, total);
        };
        fight.EnemySpawned += (enemy, position) =>
        {
            if (serial != floorSerial || encounter != fight) return;
            // 교전·무리 키·광차 조준을 생성 연출(PlayAnchor)보다 먼저 건다.
            OnLoopEnemySpawned(room, enemy, position, focus);
            PlayAnchor(enemy, position);
        };
        // 붉은 상태 띠(HOSTILES n). 잠그지 않으므로 출입구는 그대로다.
        phase = DungeonRoomPhase.Hostile;
        Raise(RoomHostile);
        Raise(HostilesChanged, fight.RequiredRemaining, fight.RequiredTotal);
        yield return fight.Run();
    }

    /// <summary>
    /// 루프 입장 생성 요청(G5c): 입장 1회(oneShot), 레일 받침(spawnOnRails), 남은 잔해 출입구 가중(X25). Player가 광차에 타 있으면 Focus
    /// (광차 차체 선분 = 지금 핀 ± 진행 방향 × 차체 반길이, 빈 광차면 제동 거리까지 진행 레일 띠 제외, Player 최소 거리 focusPlayerClearance — D74),
    /// 아니면 Spread(spreadBands). 좌표는 방 로컬(월드 − Origin()). 기본 필드(규칙·맵·단계·시드)는 ComposeDynamic이 채운다.
    /// </summary>
    private DungeonEncounterRequest LoopRequest(DungeonRoomData room)
    {
        var loop = LoopObjective;
        var request = new DungeonEncounterRequest
        {
            oneShot = true,
            railSupport = loop.spawnOnRails,
            guardPoints = new List<Vector2>(),
            guardWeight = loop.rubbleGuardWeight,
            guardRadius = loop.rubbleGuardRadius,
        };
        GuardPoints(room.Id, request.guardPoints);
        var lane = new List<Vector2>();
        if (mineFleet != null && mineFleet.TryGetRideCart(lane, out _, out var pin, out var forward, out _, out float half))
        {
            Vector2 origin = Origin();
            Vector2 local = pin - origin;
            for (int i = 0; i < lane.Count; i++) lane[i] -= origin;
            request.placement = DungeonSpawnPlacement.Focus;
            request.focusA = local - forward * half;
            request.focusB = local + forward * half;
            request.focusScale = loop.rideNearScale;
            request.focusClearance = loop.rideCartClearance;
            request.focusLane = lane;
            request.focusLaneHalfWidth = loop.emptyLaneHalfWidth;
            request.focusPlayerClearance = loop.focusPlayerClearance;
        }
        else
        {
            request.placement = DungeonSpawnPlacement.Spread;
            request.spreadBands = loop.spreadBands;
        }
        return request;
    }

    /// <summary>
    /// roomId 방의 남은 잔해 출입구 기준점(방 로컬 — 출입구 앞 생성 제외 구역 4칸 폭의 실내 쪽 가장자리 바닥, X25·D77)을 into에 채우고 수를 돌려준다.
    /// 장부(RubbleAt)와 방 데이터 출입구(wallFaceX·floorY·side)만 읽는다. 루프가 아니면 0.
    /// </summary>
    public int GuardPoints(int roomId, List<Vector2> into)
    {
        into?.Clear();
        var room = floor != null ? floor.Room(roomId) : null;
        if (into == null || room == null || !LoopActive) return 0;
        foreach (var door in room.doors)
            if (door != null && RubbleAt(roomId, door.socket, out _, out _)) into.Add(DungeonRoomSpawnInput.DoorFrontEdge(door.info));
        return into.Count;
    }

    // 생성 직전 다시 고르기(D74): 지금 탄 광차 자리로 Focus 차체 선분·진행 레일을 갱신한다(못 찾으면 구성 때 자리 그대로).
    private void RefreshLoopFocus(DungeonSpawnWeights spots, Vector2 origin)
    {
        if (spots == null || mineFleet == null) return;
        if (!mineFleet.TryGetRideCart(loopLaneScratch, out _, out var pin, out var forward, out _, out float half)) return;
        Vector2 local = pin - origin;
        for (int i = 0; i < loopLaneScratch.Count; i++) loopLaneScratch[i] -= origin;
        spots.SetFocus(local - forward * half, local + forward * half, loopLaneScratch);
    }

    // 루프 입장 생성 적 하나(생성 연출 전): 광차를 타고 있으면(구성이 Focus였거나 지금 탑승 중) 즉시 교전 + 적재 광차 조준, 아니면 감지 거리 반응 + 무리 감지 공유.
    private void OnLoopEnemySpawned(DungeonRoomData room, EnemyController enemy, Vector3 position, bool focus)
    {
        if (room == null || enemy == null) return;
        TrackSecretBoss(room, enemy);
        MineCart rideCart = null;
        bool riding = mineFleet != null && mineFleet.TryGetRideCart(null, out rideCart, out _, out _, out _, out _);
        bool engage = focus || riding;
        DungeonEnemyEngagement.Configure(enemy, position, floorSerial, room.Id, !engage, floor != null ? floor.EncounterRules : null, engage);
        MineEnemySpawned(enemy);
        if (riding) mineFleet.Aggro.Prefer(enemy, rideCart, MineCartAggro.HoldTime);
    }

    // 탑승 반응 구독(광차 기록이 생긴 뒤 한 번).
    private void HookLoopRide()
    {
        if (loopRideHooked || mineFleet == null) return;
        mineFleet.RiderBoarded += OnLoopRiderBoarded;
        loopRideHooked = true;
    }

    // 탑승 반응(X12): 루프 층에서 지금 방 광차에 탔다 → 살아 있는 입장 생성 적 전부 즉시 교전(감지 거리 0) + 적재 광차면 그 광차를 노림(빈 광차면 덮어쓰지 않음).
    // 새 적은 만들지 않는다(보충 없음).
    private void OnLoopRiderBoarded(MineCart cart)
    {
        if (floor == null || !LoopActive || cart == null || mineFleet == null) return;
        var fight = encounter;
        if (fight == null || fight.IsStopped) return;
        var rules = floor.EncounterRules;
        foreach (var enemy in fight.Enemies)
        {
            if (enemy == null || !enemy.isActiveAndEnabled) continue;
            DungeonEnemyEngagement.Configure(enemy, enemy.transform.position, floorSerial, currentRoom, false, rules, true);
        }
        mineFleet.Aggro.Prefer(cart, MineCartAggro.HoldTime);
        LoopBoardReactions++;
    }

    // 운송 진행(D22, MineCartFleet → IMineFleetHost.LoopProgress): (층, 키)마다 한 번만 센다. 측정 방식이 HaulProgress면 단계가 오른다.
    private void LoopProgress(string kind, int index)
    {
        if (floor == null || !LoopActive || !threat.HasThreat || string.IsNullOrEmpty(kind) || index < 0) return;
        if (threat.RecordProgress(floor.waveIndex, kind + ":" + index)) LoopProgressRecorded++;
    }

    void IMineFleetHost.LoopProgress(string kind, int index) => LoopProgress(kind, index);

    // 지금 방(ActiveStage)의 Blocked 출입구마다 잔해 실물을 세운다(EnterMineRoom·BeginMineFloor — 출입구를 세운 뒤).
    private void SpawnRubbleFor(DungeonRoomStage target)
    {
        ReturnLoopRubble();
        if (floor == null || !LoopActive || target == null || target.Room == null || rubble.Remaining == 0) return;
        int roomId = target.Room.Id;
        if (rubble.RemainingIn(roomId) == 0) return;
        var prefab = RubblePrefab();
        if (prefab == null || WorldEntityPool.Instance == null) return;
        foreach (var door in target.Doors)
        {
            if (door == null || !rubble.Blocks(roomId, door.Socket) || !rubble.TryGetLink(roomId, door.Socket, out var link)) continue;
            var entity = WorldEntityPool.Instance.Spawn(prefab, door.transform.position, Quaternion.identity);
            if (entity == null) continue;
            if (!(entity is DungeonProp prop) || !prop.TryGetComponent(out MineDoorRubble part))
            {
                entity.ForceReturnToPool();
                WarnRubble($"잔해 Prefab '{prefab.name}'의 루트에 MineDoorRubble이 없습니다.");
                continue;
            }
            part.Bind(this, link, rubble.HealthMax, door.Outward.x > 0f ? 1 : -1);
            loopRubble.Add((part, prop, prop.Lease));
        }
        // 미리보기 중에 세울 일은 없지만(방 이동은 미리보기 밖), 보류 표시를 새 실물에 맞춘다.
        if (rubbleHeld)
            foreach (var (part, entity, lease) in loopRubble)
                if (Alive(entity, lease)) part.SetHeld(true);
    }

    // 루프 목표의 잔해 Prefab(루트 DungeonProp). 없거나 잘못되면 층마다 한 번만 경고한다.
    private DungeonProp RubblePrefab()
    {
        var source = LoopObjective != null ? LoopObjective.rubblePrefab : null;
        if (source == null) { WarnRubble("루프 목표에 잔해 Prefab(rubblePrefab)이 없어 잔해 실물을 세우지 않습니다(출입구는 Blocked로 막힌 채입니다)."); return null; }
        if (!source.TryGetComponent(out DungeonProp prop) || !source.TryGetComponent(out MineDoorRubble _))
        {
            WarnRubble($"잔해 Prefab '{source.name}'의 루트에 DungeonProp과 MineDoorRubble이 함께 있어야 합니다.");
            return null;
        }
        return prop;
    }

    private void WarnRubble(string message)
    {
        if (rubbleWarnedSerial == floorSerial) return;
        rubbleWarnedSerial = floorSerial;
        Debug.LogWarning("[DungeonManager] " + message, this);
    }

    // 세운 잔해 실물을 모두 풀로 돌려보낸다(같은 대여일 때만 — 이미 스스로 돌아간 것은 건너뛴다).
    private void ReturnLoopRubble()
    {
        for (int i = 0; i < loopRubble.Count; i++)
        {
            var (_, entity, lease) = loopRubble[i];
            if (Alive(entity, lease)) entity.ForceReturnToPool();
        }
        loopRubble.Clear();
    }

    private static bool Alive(DungeonProp entity, uint lease) => entity != null && entity.IsLive && entity.Lease == lease;

    // TickMine: 레버 컷씬 미리보기(다른 방을 같은 원점에 잠깐 세움) 동안 잔해 실물을 숨긴다(표시·Collider). 끝나면 되돌린다.
    private void TickLoop()
    {
        if (loopRubble.Count == 0) { rubbleHeld = false; return; }
        bool hold = ActiveStage != null && ActiveStage.IsPreviewing;
        if (hold == rubbleHeld) return;
        rubbleHeld = hold;
        foreach (var (part, entity, lease) in loopRubble)
            if (Alive(entity, lease) && part != null) part.SetHeld(hold);
    }

    // 장부 알림(금 단계가 바뀌었거나 치워짐): 치웠으면 출입구·방 클리어를 맞추고, 지도·HUD에 알린다.
    private void OnRubbleChanged(MineRubbleLink link)
    {
        if (floor != null && LoopActive && rubble.IsCleared(link)) LoopRubbleCleared(link);
        Raise(RubbleChanged, link.roomA, link.roomB);
        NotifyMapChanged();
    }

    // 잔해 하나를 치웠다: 지금 방의 그 출입구를 Blocked → Open으로(조용히 — 잔해 파괴음이 해제음을 대신한다), 양쪽 방의 루프 클리어를 확인한다.
    private void LoopRubbleCleared(MineRubbleLink link)
    {
        if (link.Touches(currentRoom) && ActiveStage != null && !ActiveStage.IsPreviewing)
            ActiveStage.SetDoorStates(DoorStateFor, false, true);
        EnsureLoopClear(link.roomA);
        if (link.roomB != link.roomA) EnsureLoopClear(link.roomB);
    }

    /// <summary>
    /// 루프 방 클리어(X20): roomId 방에 닿는 잔해가 모두 치워졌으면 클리어로 바꾼다. 방 상태·미니맵·목표 기록·시설 전원·던전 조건만 맞추고
    /// 함정 정지·장치 접기·해제음·ROOM CLEAR 효과음·흔들림·난이도 첫 클리어는 하지 않는다(D23·D31). RoomCleared는 지금 방일 때만 낸다(방 상태 띠).
    /// </summary>
    private void EnsureLoopClear(int roomId)
    {
        if (!LoopActive) return;
        var state = RoomState(roomId);
        if (state == null || state.cleared || !rubble.RoomClear(roomId)) return;
        state.cleared = true;
        state.locked = false;
        bool here = currentRoom == roomId;
        if (here && phase != DungeonRoomPhase.Hostile && phase != DungeonRoomPhase.Patrol) phase = DungeonRoomPhase.Cleared;
        DiscoverTeleportPartners(roomId);
        SyncMap();
        if (here) RoomCleared?.Invoke(roomId);
        objectives.RecordRoomClear(roomId);
        NotifyMapChanged();
        if (here)
        {
            RebuildTargets();
            StartCoroutine(PowerUpRoom(roomId, floorSerial));
        }
        if (FloorConditionMet()) BeginFloorClear();
    }
}
