using System;
using System.Collections.Generic;
using System.Text;

/// <summary>출입구 경고등 표시 방식(<see cref="IDungeonChaseHost.SetDoorWarning"/>).</summary>
public enum DungeonChaseWarning
{
    Off = 0,
    /// <summary>열린 출입구 경고 — 빠른 번쩍임(곧 나온다).</summary>
    Warning = 1,
    /// <summary>잠긴 문 두드림 — 두드릴 때마다 강하게 번쩍인다.</summary>
    Breach = 2,
    /// <summary>안전 방 밖 대기 — 느린 맥동.</summary>
    Waiting = 3,
}

/// <summary>
/// 추적 감독의 실물·연출 명령(DungeonManager.Chase가 구현한다). 상태 기계(<see cref="DungeonChase"/>)는 이 접점만 부르므로 검증에서는 가짜 호스트로 바꿔 끼울 수 있다.
/// 출입구는 Player 방(지금 방)의 템플릿 출입구 번호(socket)로 가리킨다. -1이면 출입구 없음(방 입장점 등 대체 자리).
/// </summary>
public interface IDungeonChaseHost
{
    /// <summary>추적자 실물을 Player 방의 출입구 socket으로 내보낸다. 지금 낼 수 없으면 false(잠시 뒤 다시 부른다).</summary>
    bool EmergeAt(int socket);
    /// <summary>감독이 낸 실물이 아직 살아 있는지(풀 회수·수명 번호 변경이면 false).</summary>
    bool BodyAlive { get; }
    /// <summary>실물을 거둔다(없으면 아무것도 하지 않는다).</summary>
    void Withdraw();
    /// <summary>출입구 경고등을 켜거나 끈다(mode = Off면 socket과 관계없이 끈다).</summary>
    void SetDoorWarning(int socket, DungeonChaseWarning mode);
    /// <summary>활성화 알림 연출(소리·흔들림).</summary>
    void PlayActivation();
    /// <summary>열린 출입구 경고 연출(경고 시작 때 한 번).</summary>
    void PlayDoorWarning(int socket);
    /// <summary>잠긴 문 두드림 연출(간격마다).</summary>
    void PlayBreachImpact(int socket);
    /// <summary>잠긴 Player 방을 연다(잠금 해제 + 출입구 열림 + '추적자가 연 방' 기록). quiet가 아니면 부숨 연출을 낸다.</summary>
    void Breach(int socket, bool quiet);
    /// <summary>광폭 단계가 바뀌었다(실물이 있으면 SetBerserk).</summary>
    void ApplyBerserk(int level);
}

/// <summary>추적 감독이 매 프레임 받는 던전 상태(DungeonManager가 채운다).</summary>
public struct DungeonChaseInput
{
    /// <summary>Player가 있는 방 id.</summary>
    public int playerRoom;
    /// <summary>시계를 멈출지(컷씬·Wave 멈춤·Player 사망·층 준비 중).</summary>
    public bool paused;
    /// <summary>실물을 둘 수 없는지(컷씬·출구 미리보기 — 실물은 거두고 끝나면 경고 뒤 다시 나온다). 켜져 있으면 시계도 멈춘다.</summary>
    public bool hideBody;
    /// <summary>Player가 관을 지나는 중(시계는 흐르되 등장은 미룬다).</summary>
    public bool passing;
    /// <summary>Player 방이 잠겨 있는지.</summary>
    public bool roomLocked;
    /// <summary>Player 방이 곧 잠기는지(미클리어 전투 방인데 아직 잠그지 않음 — 잠기거나 클리어될 때까지 등장을 잠시 미룬다).</summary>
    public bool roomPendingLock;
    /// <summary>Player 방이 안전 방인지(휴식 방 && restRoomsAreSafe).</summary>
    public bool roomSafe;
    /// <summary>훈련 한 판의 첫 클리어 방 수.</summary>
    public int firstClears;
    /// <summary>운반 중인 샘플 수(= 광폭 단계).</summary>
    public int carried;
}

/// <summary>
/// 추적 감독 상태 기계(최종훈련 W1, 2026-12-08, 순수 C# — 시간·방 그래프·상태 전이만 다룬다). 실물 생성·회수·문 열기·연출은 <see cref="IDungeonChaseHost"/>에 맡긴다.
/// - 위치: 추적자가 Player 방에 없을 때는 방 단위 논리 위치(<see cref="Room"/>)만 있다. 경로는 출입구 링크 BFS(<see cref="DungeonGenerator.DistancesFrom"/> — 텔레포트는 빠짐)로
///   Player 방까지 거리가 줄어드는 이웃을 다음 홉으로 고른다. 문 밖 단계(Arriving·Breaching·Waiting)의 논리 위치 = 그 출입구 너머 방.
/// - 흐름: Dormant → (첫 클리어 수 ≥ 문턱) Alerting(알림, 이동 시계 정지) → Roaming(방 하나를 지나는 시간마다 한 홉) → Player 방 옆 방에서 Arriving(출입구 경고)
///   → Present(실물). Player 방이 잠겨 있으면 Breaching(두드림 → 부수고 진입 + 잠금 해제), 안전 방이면 Waiting(대기 → 포기하면 BFS 2 방으로 물러나 Roaming).
/// - Present에서 Player가 출입구로 나가면 논리 위치 = 떠난 방, followDelay 뒤 Player가 들어온 출입구로 Arriving. 텔레포트로 떠나면 BFS로 쫓는다.
///   Player가 추적자 논리 방에 들어가면 그 방의 다른 출입구(온 방 쪽 우선)로 Arriving.
/// - 곧 잠길 방(미클리어 전투 방 잠금 대기)에서는 경고가 끝나도 최대 <see cref="PendingLockWaitLimit"/>초 등장을 미뤄, 잠기면 두드림으로 바꾼다(안에 있는 채로 잠기지 않게).
///   그래도 실물이 있는 방이 잠기면 바로 조용히 연다(추적자가 있는 방은 잠기지 않는다 — 사용자 결정 '부수고 진입하는 순간 잠금 해제'와 같은 결과).
/// - 시간 값은 광폭(운반 샘플 1개 이상)이면 berserk 값이고, 단계가 시작될 때 정한다.
/// </summary>
public sealed class DungeonChase
{
    /// <summary>곧 잠길 방에서 등장을 미루는 최대 시간(초, 판단값 — 잠금 지연 0.25초 + 파인 칸 대기 최대 2초보다 길게).</summary>
    public const float PendingLockWaitLimit = 3f;
    /// <summary>실물을 낼 수 없을 때 다시 시도하는 간격(초).</summary>
    public const float EmergeRetrySeconds = .5f;
    /// <summary>안전 방 앞에서 포기하고 물러나는 거리(Player 방에서 BFS 방 수).</summary>
    public const int RetreatDistance = 2;
    private const int SpawnSeedSalt = 0x5C4A5E;

    private readonly DungeonChaseRulesSO rules;
    private readonly DungeonLayout layout;
    private readonly IDungeonChaseHost host;
    private readonly Random rng;
    private readonly List<int> scratch = new();
    private int[] distances = Array.Empty<int>();
    private int distanceFrom = -1;

    private float timer;
    private float impactTimer;
    private float pendingWait;
    private float retryTimer;
    private int preferredSocket = -1;
    private bool announce;
    private bool forced;
    private bool changed;
    private DungeonChaseState lastState;
    private int lastAway = int.MinValue;
    private DungeonChaseWarning shownWarning = DungeonChaseWarning.Off;
    private int shownSocket = -1;

    /// <summary>상태·남은 방 수·광폭 단계가 바뀌었을 때(Tick 끝에서 한 번).</summary>
    public event Action Changed;

    public DungeonChaseState State { get; private set; } = DungeonChaseState.Dormant;
    /// <summary>논리 위치(방 id). Present면 Player 방, 문 밖 단계면 출입구 너머 방, 활성 전 -1.</summary>
    public int Room { get; private set; } = -1;
    /// <summary>직전 논리 위치(온 방 쪽 출입구를 고를 때 쓴다).</summary>
    public int PreviousRoom { get; private set; } = -1;
    public int PlayerRoom { get; private set; } = -1;
    /// <summary>Player 방의 출입구(Arriving·Breaching·Waiting = 문 밖 자리, Present = 나온 출입구). 없으면 -1.</summary>
    public int Socket { get; private set; } = -1;
    /// <summary>광폭 단계(운반 중인 샘플 수).</summary>
    public int Berserk { get; private set; }
    /// <summary>층이 끝나 멈췄는지(다시 시작하지 않는다).</summary>
    public bool Stopped { get; private set; }
    /// <summary>한 번이라도 활성화됐는지.</summary>
    public bool Activated { get; private set; }

    public DungeonChase(DungeonChaseRulesSO rules, DungeonLayout layout, IDungeonChaseHost host, int playerRoom)
    {
        this.rules = rules;
        this.layout = layout;
        this.host = host;
        PlayerRoom = playerRoom;
        rng = new Random((layout != null ? layout.seed : 0) ^ SpawnSeedSalt);
        lastState = State;
    }

    /// <summary>지금 단계의 남은 시간(초, 0 이상). Dormant·Present는 0.</summary>
    public float PhaseRemaining => State == DungeonChaseState.Dormant || State == DungeonChaseState.Present ? 0f : Math.Max(0f, timer);

    /// <summary>Player 방까지 남은 방 수(Present 0, 문 밖 단계 1, 그 밖 BFS, 활성 전·모름 -1).</summary>
    public int RoomsAway
    {
        get
        {
            switch (State)
            {
                case DungeonChaseState.Dormant: return -1;
                case DungeonChaseState.Present: return 0;
                case DungeonChaseState.Arriving:
                case DungeonChaseState.Breaching:
                case DungeonChaseState.Waiting: return 1;
                default:
                    if (Room == PlayerRoom) return 0;
                    int d = Distance(Room);
                    return d == int.MaxValue ? -1 : d;
            }
        }
    }

    /// <summary>개발·검증용: 첫 클리어 수와 관계없이 다음 Tick에 활성화한다(멈춤 조건은 그대로 따른다).</summary>
    public void ForceActivate() => forced = true;

    /// <summary>매 프레임 진행한다. dt는 이미 배속을 곱한 값.</summary>
    public void Tick(float dt, in DungeonChaseInput input)
    {
        if (Stopped) return;
        if (dt < 0f) dt = 0f;
        int level = Math.Max(0, input.carried);
        if (level != Berserk)
        {
            Berserk = level;
            host.ApplyBerserk(level);
            changed = true;
        }
        // 놓친 방 이동(재도전·다른 경로로 방이 바뀜)은 텔레포트처럼 다룬다.
        if (input.playerRoom >= 0 && input.playerRoom != PlayerRoom) PlayerMoved(input.playerRoom, -1, true);
        if (input.hideBody) Hide();
        if (input.paused || input.hideBody) { Flush(); return; }
        switch (State)
        {
            case DungeonChaseState.Dormant:
                if (forced || input.firstClears >= rules.activateAfterFirstClears) Activate();
                break;
            case DungeonChaseState.Alerting:
                timer -= dt;
                if (timer <= 0f) { State = DungeonChaseState.Roaming; timer = rules.TraverseSeconds(Berserk > 0); changed = true; }
                break;
            case DungeonChaseState.Roaming: TickRoaming(dt); break;
            case DungeonChaseState.Arriving: TickArriving(dt, input); break;
            case DungeonChaseState.Breaching: TickBreaching(dt, input); break;
            case DungeonChaseState.Waiting: TickWaiting(dt, input); break;
            case DungeonChaseState.Present: TickPresent(input); break;
        }
        // 경고등은 상태에서 정한다(바뀔 때만 호스트를 부른다 — 숨김이 끝나면 다시 켜진다).
        ShowWarning(WantedWarning, Socket);
        Flush();
    }

    /// <summary>Player가 지금 방을 떠나기 직전(방 교체 — 같은 원점이라 실물을 거둔다).</summary>
    public void PlayerLeaving()
    {
        if (Stopped) return;
        if (State == DungeonChaseState.Present) host.Withdraw();
        ShowWarning(DungeonChaseWarning.Off, -1);
    }

    /// <summary>
    /// Player가 다른 방에 들어왔다(방 교체 직후). arrivalSocket = 새 방에서 들어온 출입구(텔레포트·모름이면 -1).
    /// </summary>
    public void PlayerMoved(int newRoom, int arrivalSocket, bool teleport)
    {
        int old = PlayerRoom;
        PlayerRoom = newRoom;
        distanceFrom = -1;
        if (Stopped || newRoom == old) return;
        changed = true;
        if (State == DungeonChaseState.Dormant || State == DungeonChaseState.Alerting) return;
        // 방 교체 전에 거두지 못했으면 여기서 거둔다(같은 원점이라 새 방에 남으면 안 된다).
        if (State == DungeonChaseState.Present) host.Withdraw();
        ShowWarning(DungeonChaseWarning.Off, -1);
        bool berserk = Berserk > 0;
        switch (State)
        {
            case DungeonChaseState.Present:
                // 같은 방에 있다가 Player가 나갔다: 논리 위치 = 떠난 방.
                PreviousRoom = -1;
                Room = old;
                Socket = -1;
                State = DungeonChaseState.Roaming;
                if (!teleport && arrivalSocket >= 0 && SocketToward(newRoom, old, arrivalSocket) == arrivalSocket)
                {
                    // 출입구로 나갔다: followDelay 뒤 Player가 들어온 그 출입구로 뒤따른다.
                    preferredSocket = arrivalSocket;
                    timer = rules.FollowSeconds(berserk);
                }
                else
                {
                    preferredSocket = -1;
                    timer = rules.TraverseSeconds(berserk);
                }
                break;
            case DungeonChaseState.Arriving:
            case DungeonChaseState.Breaching:
            case DungeonChaseState.Waiting:
                // 문 밖(출입구 너머 방)에 있다가 Player가 다른 길로 떠났다: 그 방에서 다시 쫓는다.
                Socket = -1;
                preferredSocket = -1;
                State = DungeonChaseState.Roaming;
                timer = rules.TraverseSeconds(berserk);
                break;
        }
        if (State == DungeonChaseState.Roaming && Room == PlayerRoom) MeetInPlayerRoom(arrivalSocket);
    }

    /// <summary>실물을 숨긴다(출구 미리보기·컷씬). 실물이 있었으면 거두고, 끝나면 같은 출입구로 경고 뒤 다시 나온다.</summary>
    public void Hide()
    {
        if (Stopped) return;
        ShowWarning(DungeonChaseWarning.Off, -1);
        if (State != DungeonChaseState.Present) return;
        host.Withdraw();
        BeginArriving(Socket);
    }

    /// <summary>층이 끝났다(출구 입장·층 클리어·층 정리). 실물을 거두고 다시 시작하지 않는다.</summary>
    public void Stop()
    {
        if (Stopped) return;
        if (State == DungeonChaseState.Present) host.Withdraw();
        ShowWarning(DungeonChaseWarning.Off, -1);
        Stopped = true;
        State = DungeonChaseState.Dormant;
        Socket = -1;
        changed = true;
        Flush();
    }

    /// <summary>개발·검증용 상태 한 줄(상태·논리 방·Player 방·남은 방·시계·출입구·광폭).</summary>
    public StringBuilder Describe(StringBuilder builder)
    {
        builder.Append(State);
        if (Stopped) builder.Append("(stopped)");
        builder.Append(" room=").Append(Room).Append(" prev=").Append(PreviousRoom).Append(" player=").Append(PlayerRoom)
            .Append(" away=").Append(RoomsAway).Append(" timer=").Append(Math.Max(0f, timer).ToString("0.00"))
            .Append(" socket=").Append(Socket).Append(" berserk=").Append(Berserk);
        if (State == DungeonChaseState.Arriving && pendingWait > 0f) builder.Append(" pendingLock=").Append(pendingWait.ToString("0.00"));
        if (State == DungeonChaseState.Breaching) builder.Append(" nextImpact=").Append(Math.Max(0f, impactTimer).ToString("0.00"));
        return builder;
    }

    // ── 단계 ──

    private void Activate()
    {
        forced = false;
        Activated = true;
        Room = PickSpawnRoom();
        PreviousRoom = -1;
        Socket = -1;
        preferredSocket = -1;
        State = DungeonChaseState.Alerting;
        timer = Math.Max(0f, rules.activationAlertSeconds);
        host.PlayActivation();
        changed = true;
    }

    private void TickRoaming(float dt)
    {
        if (Room == PlayerRoom) { MeetInPlayerRoom(-1); return; }
        timer -= dt;
        if (timer > 0f) return;
        bool berserk = Berserk > 0;
        int d = Distance(Room);
        if (d == 1) { BeginArriving(SocketToward(PlayerRoom, Room, preferredSocket)); return; }
        int next = d == int.MaxValue ? NeighborOfPlayer() : NextHop(Room, d);
        timer = rules.TraverseSeconds(berserk);
        if (next < 0 || next == Room) return;    // 갈 곳이 없으면 한 홉 시간 뒤 다시 본다
        PreviousRoom = Room;
        Room = next;
        preferredSocket = -1;
        changed = true;
    }

    // Player 방의 출입구 socket 밖에서 경고를 시작한다(잠김·안전 방이면 다음 Tick에 두드림·대기로 바뀐다).
    private void BeginArriving(int socket)
    {
        int beyond = BeyondRoom(PlayerRoom, socket);
        if (beyond >= 0 && beyond != Room) { PreviousRoom = Room; Room = beyond; }
        Socket = socket;
        State = DungeonChaseState.Arriving;
        timer = rules.WarningSeconds(Berserk > 0);
        pendingWait = 0f;
        retryTimer = 0f;
        announce = true;
        changed = true;
    }

    private void TickArriving(float dt, in DungeonChaseInput input)
    {
        if (input.roomSafe) { EnterWaiting(); return; }
        if (input.roomLocked) { EnterBreaching(); return; }
        if (announce)
        {
            announce = false;
            ShowWarning(DungeonChaseWarning.Warning, Socket);
            host.PlayDoorWarning(Socket);
        }
        timer -= dt;
        if (timer > 0f) return;
        // 관 통과 중에는 등장을 미룬다(통과가 끝나면 방이 바뀌었는지 PlayerMoved가 먼저 정한다).
        if (input.passing) return;
        // 곧 잠길 방: 잠기면 두드림, 클리어되면 바로 — 한도까지 기다린다.
        if (input.roomPendingLock && pendingWait < PendingLockWaitLimit) { pendingWait += dt; return; }
        TryEmerge(dt);
    }

    private void EnterBreaching()
    {
        State = DungeonChaseState.Breaching;
        timer = rules.BreachSeconds(Berserk > 0);
        impactTimer = 0f;
        announce = false;
        ShowWarning(DungeonChaseWarning.Breach, Socket);
        changed = true;
    }

    private void TickBreaching(float dt, in DungeonChaseInput input)
    {
        if (input.roomSafe) { EnterWaiting(); return; }
        if (!input.roomLocked)
        {
            // 두드리는 동안 방이 클리어·해제됐다: 이미 경고했으므로 바로 들어온다.
            if (!input.passing) TryEmerge(dt);
            return;
        }
        impactTimer -= dt;
        if (impactTimer <= 0f)
        {
            host.PlayBreachImpact(Socket);
            impactTimer += Math.Max(.1f, rules.breachImpactInterval);
        }
        timer -= dt;
        if (timer > 0f) return;
        host.Breach(Socket, false);
        TryEmerge(dt);
    }

    private void EnterWaiting()
    {
        State = DungeonChaseState.Waiting;
        timer = Math.Max(0f, rules.safeRoomGiveUpSeconds);
        announce = false;
        ShowWarning(DungeonChaseWarning.Waiting, Socket);
        changed = true;
    }

    private void TickWaiting(float dt, in DungeonChaseInput input)
    {
        if (!input.roomSafe) { BeginArriving(Socket); return; }
        timer -= dt;
        if (timer > 0f) return;
        // 포기: Player 방에서 BFS 2 떨어진 방으로 물러나 다시 다가온다.
        ShowWarning(DungeonChaseWarning.Off, -1);
        int target = PickRoomAt(RetreatDistance, Room);
        if (target >= 0 && target != Room) { PreviousRoom = Room; Room = target; }
        Socket = -1;
        preferredSocket = -1;
        State = DungeonChaseState.Roaming;
        timer = rules.TraverseSeconds(Berserk > 0);
        changed = true;
    }

    private void TickPresent(in DungeonChaseInput input)
    {
        // 실물을 잃었다(풀 회수·Wave 정리): 같은 출입구로 경고 뒤 다시 나온다.
        if (!host.BodyAlive) { BeginArriving(Socket); return; }
        // 실물이 있는 방이 잠겼다(경합): 바로 조용히 연다.
        if (input.roomLocked) host.Breach(Socket, true);
    }

    private void TryEmerge(float dt)
    {
        if (retryTimer > 0f) { retryTimer -= dt; return; }
        if (!host.EmergeAt(Socket)) { retryTimer = EmergeRetrySeconds; return; }
        ShowWarning(DungeonChaseWarning.Off, -1);
        if (Room != PlayerRoom) PreviousRoom = Room;
        Room = PlayerRoom;
        State = DungeonChaseState.Present;
        timer = 0f;
        announce = false;
        changed = true;
    }

    // Player가 추적자 논리 방에 들어왔다: 그 방의 다른 출입구(온 방 쪽 우선)로 경고 뒤 나온다. 다른 출입구가 없으면 들어온 출입구.
    private void MeetInPlayerRoom(int excludeSocket)
    {
        int socket = -1;
        var node = layout != null ? layout.Room(PlayerRoom) : null;
        if (node != null)
        {
            foreach (var link in node.links)
                if (link.socket != excludeSocket && link.toRoom == PreviousRoom && (socket < 0 || link.socket < socket)) socket = link.socket;
            if (socket < 0)
                foreach (var link in node.links)
                    if (link.socket != excludeSocket && (socket < 0 || link.socket < socket)) socket = link.socket;
            if (socket < 0) socket = excludeSocket;
        }
        BeginArriving(socket);
    }

    // ── 방 그래프 ──

    private int Distance(int room)
    {
        if (layout == null || PlayerRoom < 0 || PlayerRoom >= layout.rooms.Count) return int.MaxValue;
        if (distanceFrom != PlayerRoom || distances.Length != layout.rooms.Count)
        {
            distances = DungeonGenerator.DistancesFrom(layout, PlayerRoom);
            distanceFrom = PlayerRoom;
        }
        return room >= 0 && room < distances.Length ? distances[room] : int.MaxValue;
    }

    // room에서 Player 방 쪽으로 한 홉(거리 d-1인 이웃 중 출입구 번호가 가장 작은 것 — 결정적).
    private int NextHop(int room, int d)
    {
        var node = layout != null ? layout.Room(room) : null;
        if (node == null) return -1;
        int best = -1, bestSocket = int.MaxValue;
        foreach (var link in node.links)
            if (Distance(link.toRoom) == d - 1 && link.socket < bestSocket) { best = link.toRoom; bestSocket = link.socket; }
        return best;
    }

    // Player 방에 이어진 아무 방(도달할 수 없는 논리 위치의 대체).
    private int NeighborOfPlayer()
    {
        var node = layout != null ? layout.Room(PlayerRoom) : null;
        if (node == null) return -1;
        int best = -1, bestSocket = int.MaxValue;
        foreach (var link in node.links)
            if (link.toRoom >= 0 && link.socket < bestSocket) { best = link.toRoom; bestSocket = link.socket; }
        return best;
    }

    // room(Player 방)에서 from 방으로 이어진 출입구 번호. preferred가 그런 출입구면 그것, 아니면 번호가 가장 작은 것. 없으면 -1.
    private int SocketToward(int room, int from, int preferred)
    {
        var node = layout != null ? layout.Room(room) : null;
        if (node == null) return -1;
        int best = -1;
        foreach (var link in node.links)
        {
            if (link.toRoom != from) continue;
            if (link.socket == preferred) return preferred;
            if (best < 0 || link.socket < best) best = link.socket;
        }
        return best;
    }

    // room의 출입구 socket 너머 방(없으면 -1).
    private int BeyondRoom(int room, int socket)
    {
        var node = layout != null ? layout.Room(room) : null;
        if (node == null || socket < 0) return -1;
        foreach (var link in node.links)
            if (link.socket == socket) return link.toRoom;
        return -1;
    }

    // 활성화 출발 방: Player 방에서 BFS spawnDistanceRooms인 방(여럿이면 난수 — 층 seed 기준), 없으면 가장 먼 방, 방이 하나뿐이면 Player 방.
    private int PickSpawnRoom()
    {
        int want = Math.Max(1, rules.spawnDistanceRooms);
        int pick = PickRoomAt(want, -1);
        return pick >= 0 ? pick : PlayerRoom;
    }

    // Player 방에서 BFS distance인 방 하나(avoid는 되도록 피함). 없으면 그보다 가까운 쪽부터 1까지 줄여 찾고, 그래도 없으면 가장 먼 방. 찾지 못하면 -1.
    private int PickRoomAt(int distance, int avoid)
    {
        if (layout == null) return -1;
        int far = 0;
        for (int i = 0; i < layout.rooms.Count; i++)
        {
            int d = Distance(i);
            if (d != int.MaxValue && d > far) far = d;
        }
        if (far <= 0) return -1;
        for (int want = Math.Min(distance, far); want >= 1; want--)
        {
            int pick = PickAmong(want, avoid);
            if (pick >= 0) return pick;
        }
        return PickAmong(far, -1);
    }

    private int PickAmong(int distance, int avoid)
    {
        scratch.Clear();
        for (int i = 0; i < layout.rooms.Count; i++)
            if (i != PlayerRoom && i != avoid && Distance(i) == distance) scratch.Add(i);
        if (scratch.Count == 0 && avoid >= 0 && avoid != PlayerRoom && Distance(avoid) == distance) scratch.Add(avoid);
        return scratch.Count == 0 ? -1 : scratch[rng.Next(scratch.Count)];
    }

    // 지금 상태가 원하는 경고등(Arriving은 경고를 알린 뒤부터).
    private DungeonChaseWarning WantedWarning
    {
        get
        {
            switch (State)
            {
                case DungeonChaseState.Arriving: return announce ? DungeonChaseWarning.Off : DungeonChaseWarning.Warning;
                case DungeonChaseState.Breaching: return DungeonChaseWarning.Breach;
                case DungeonChaseState.Waiting: return DungeonChaseWarning.Waiting;
                default: return DungeonChaseWarning.Off;
            }
        }
    }

    // 경고등이 바뀔 때만 호스트를 부른다(출입구가 없으면 끈다).
    private void ShowWarning(DungeonChaseWarning mode, int socket)
    {
        if (mode == DungeonChaseWarning.Off || socket < 0) { mode = DungeonChaseWarning.Off; socket = -1; }
        if (mode == shownWarning && socket == shownSocket) return;
        shownWarning = mode;
        shownSocket = socket;
        host.SetDoorWarning(socket, mode);
    }

    private void Flush()
    {
        int away = RoomsAway;
        if (!changed && away == lastAway && State == lastState) return;
        changed = false;
        lastAway = away;
        lastState = State;
        try { Changed?.Invoke(); }
        catch (Exception e) { UnityEngine.Debug.LogException(e); }
    }
}
