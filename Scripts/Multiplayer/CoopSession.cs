using System;
using System.IO;
using System.Collections.Generic;
using UnityEngine;

/// <summary>한 MainScene에 한 세션. 호스트만 실제 캐릭터와 훈련을 실행한다.</summary>
[DefaultExecutionOrder(-80)]
public sealed partial class CoopSession : MonoBehaviour
{
    enum Kind : byte { Hello, Welcome, Control, Frame, Terrain, Result, Leave, HitStop, Reject, RunState, Vote, Ballot, Impact, Shatter, Cinema, Effect, Wipe, Sound }
    public static CoopSession Instance { get; private set; }
    public CoopRoster Party { get; private set; }
    public bool Hosting => Party != null;
    public bool Guest => view != null;
    public int LocalIndex { get; private set; }
    public string Status { get; private set; } = "";
    public bool Busy => transport.Busy || (transport.Host != 0 && !Hosting && !Guest);
    public GameDifficulty Difficulty => Guest ? view.Difficulty : DataManager.Difficulty;
    internal readonly PlayerController[] bodies = new PlayerController[4];
#if CTC_LOCAL_TEST
    readonly ICoopTransport transport = new LocalParty();
    LocalCoopLab lab;
#else
    readonly ICoopTransport transport = new SteamParty();
#endif
    readonly CoopInput input = new();
    readonly float[] last = new float[4];
    readonly int[] sequence = new int[4];
    readonly int[] terrainSent = new int[4];
    CoopOpacity opacity;
    CoopView view;
    CoopPanel panel;
    CoopSnapshot snapshot;
    int serial, inputNumber;
    float nextFrame, nextInput, nextHello, waitingSince;
    Room room;
    DungeonManager dungeon;
    int wave = -1, chamber = -1;
    internal int Chamber => Guest ? view.Chamber : chamber;
    internal DungeonRoomStage Stage => dungeon != null ? dungeon.Stage : null;
    bool defeated, previousBackground;
    string lastResult;
    readonly Dictionary<string,int> replicaValues = new();
    public event Action RunStateChanged;
    /// <summary>개인별 런 상태를 읽는다. 게스트에는 자기 자리의 값만 전송한다.</summary>
    public IReadOnlyDictionary<string,int> LocalRunValues => Hosting ? Party[0].RunValues : replicaValues;

    /// <summary>향후 장비·기술 처리가 호스트 판정을 마친 뒤 호출한다. 키는 저장 데이터와 별개의 안정적인 식별자를 쓴다.</summary>
    public bool SetRunValue(PlayerController owner, string key, int value)
    {
        if (!Hosting || !Party.Training || owner == null || string.IsNullOrEmpty(key) || key.Length > 48) return false;
        int i = Slot(owner);
        if (i < 0 || Party[i] is not { Connected:true } seat) return false;
        if (!seat.RunValues.ContainsKey(key) && seat.RunValues.Count >= 128) return false;
        seat.RunValues[key] = value;
        if (i == 0) RunStateChanged?.Invoke();
        else SendState(seat);
        return true;
    }

    void SendState(CoopRoster.Seat seat)
    {
        Send(seat.Account,Kind.RunState,w =>
        {
            w.Write((byte)seat.RunValues.Count);
            foreach (var item in seat.RunValues) { w.Write(item.Key); w.Write(item.Value); }
        });
    }
    ulong pendingInvite;
    float Now => Time.realtimeSinceStartup;
    bool Lobby => RoomManager.Instance != null && RoomManager.Instance.CurrentRoom == GameManager.Instance.LobbyRoom
        && !RoomTransitionManager.Instance.IsTransitioning;

    void Awake()
    {
        Instance = this;
        opacity = new CoopOpacity(this);
        transport.Notice = Notify;
        transport.Joined = Joined;
        transport.Lost = () => Leave("호스트 연결이 종료되었습니다.");
        transport.Received = Receive;
        transport.InviteReceived = id => { pendingInvite = id; Notify("친구 초대 도착 · 통신실에서 참가하세요."); };
    }

    void Start()
    {
        panel = Instantiate(Resources.Load<CoopPanel>("Multiplayer/CoopPanel"), transform);
        panel.Bind(this);
        BeginCamera();
        if (TrainingRunTracker.Instance != null) TrainingRunTracker.Instance.OnRunEnded += Result;
#if CTC_LOCAL_TEST
        lab = new LocalCoopLab(this, (LocalParty)transport, panel);
#else
        var args = Environment.GetCommandLineArgs();
        int i = Array.IndexOf(args, "+connect_lobby");
        if (i >= 0 && i + 1 < args.Length) ulong.TryParse(args[i + 1], out pendingInvite);
        if (!Application.isBatchMode) transport.Start();
#endif
    }

    public void Open() => panel.Open();
    public void Create() { if (Lobby) transport.Create(); }
    public void Invite() => transport.Invite();
    public IEnumerable<(ulong id,string name)> Online() => transport.Online();
    public void InviteFriend(ulong id) => transport.InviteFriend(id);
    public void Join(ulong id) { if (Lobby) transport.Join(id); }
    public IEnumerable<(ulong id, string name)> Friends()
    {
        if (pendingInvite != 0) yield return (pendingInvite, "받은 초대");
        foreach (var friend in transport.Friends()) yield return friend;
    }

    void Notify(string message)
    {
        Status = message;
        if (panel != null) panel.Notify(message);
    }

    void Joined()
    {
        if (!Lobby) { transport.Leave(); Notify("로비에서만 참가할 수 있습니다."); return; }
        previousBackground = Application.runInBackground;
        Application.runInBackground = true;
        panel.Close();
        pendingInvite = 0;
        if (transport.Host == transport.Local) BeginHost(transport.Local);
        else
        {
            waitingSince = Now;
            nextHello = 0;
            Notify("호스트 응답 대기 중");
        }
    }

    internal void BeginHost(ulong id)
    {
        Party = new CoopRoster(id);
        bodies[0] = GameManager.Instance.Player;
        room = RoomManager.Instance.CurrentRoom;
        snapshot = new CoopSnapshot();
        Notify("협동 방 개설 · 1P");
    }

    internal int Slot(PlayerController player) => Array.IndexOf(bodies, player);
    internal PlayerController Nearest(Vector3 position)
    {
        PlayerController nearest = null;
        float distance = float.MaxValue;
        foreach (var p in bodies)
        {
            if (p == null || !p.isActiveAndEnabled || p.Health.IsDead) continue;
            float d = (p.transform.position - position).sqrMagnitude;
            if (d < distance) { nearest = p; distance = d; }
        }
        return nearest;
    }

    internal CoopRoster.Seat Admit(ulong from)
    {
        var old = Party.Find(from);
        if (old == null && !Lobby) return null;
        bool connected = old != null && old.Connected;
#if CTC_LOCAL_TEST
        var slot = Party.JoinAt(from, (int)from - 1);
#else
        var slot = Party.Join(from);
#endif
        if (slot == null) return null;
        int i = slot.Index;
        last[i] = Now;
        terrainSent[i] = -1;
        sequence[i] = 0;
        if (connected) return slot;
        var gm = GameManager.Instance;
        var p = bodies[i];
        if (p == null)
        {
            p = Instantiate(gm.PlayerPrefab, gm.Player.transform.position, Quaternion.identity).GetComponent<PlayerController>();
            p.name = "Player " + (i + 1);
            using var buffer = new MemoryStream();
            using var w = new BinaryWriter(buffer);
            var catalog = bodies[0].AbilityManager.AttackAbility;
            CoopLoadout.Write(w,catalog);
            buffer.Position = 0;
            p.Remote = new CoopInput { Equipment = CoopLoadout.Read(new BinaryReader(buffer),catalog) };
            bodies[i] = p;
        }
        else if (!slot.Down)
        {
            p.gameObject.SetActive(true);
            if (p.Health.currentHP <= 0) p.ResetPlayerStatus();
            p.ResetPlayerPosition(gm.Player.transform.position);
        }
        CoopBalance.Players = Party.Count;
        Notify($"{i+1}P 참가 · {Party.Count}/4");
        return slot;
    }

    internal void Disconnect(ulong from)
    {
        var seat = Party?.Find(from);
        if (seat == null || !seat.Connected || seat.Index == 0) return;
        int i = seat.Index;
        Party.Disconnect(from);
        if (Voting) approvals &= ~(1 << i);
        ReleasePassenger(i);
        transport.ClosePeer(from);
        var p = bodies[i];
        if (p != null)
        {
            p.Remote.Clear();
            p.ResetCombatState();
            p.gameObject.SetActive(false);
            if (!Party.Training) { Destroy(p.gameObject); bodies[i] = null; }
        }
        CoopBalance.Players = Party.Count;
        if (!defeated && Party.Training) SelectSurvivor();
        Notify($"{i+1}P 연결 종료 · {Party.Count}/4");
    }

    internal bool OnLethal(PlayerController player)
    {
        if (!Hosting || !Party.Training || defeated || player == null) return false;
        int i = Slot(player);
        if (i < 0) return false;
        if (Party[i] == null || Party[i].Down) return true;
        Party.Down(i);
        if (Party.Living > 0) BreakApart(player);
        else
        {
            if (i != 0) WavePlayerStart.Relocate(bodies[0],player.transform.position,false);
            TeamDefeat();
        }
        if (Party.Living == 0 && i == 0)
        {
            defeated = true;
            Follow(player);
            return false;
        }
        player.ResetCombatState();
        player.gameObject.SetActive(false);
        SelectSurvivor();
        return true;
    }

    void SelectSurvivor()
    {
        for (int i = 0; i < 4; i++)
            if (Party[i] is { Connected: true, Down: false }) { Follow(bodies[i]); return; }
        TeamDefeat();
        defeated = true;
        Follow(bodies[0]);
        bodies[0].Health.ForceDeath();
    }

    void TeamDefeat()
    {
        if (defeated || wipe) return;
        ClearVote();
        wipe = true;
        Broadcast(Kind.Wipe);
    }

    bool wipe;
    void Follow(PlayerController p)
    {
        var gm = GameManager.Instance;
        if (gm.Player == p && p.gameObject.activeSelf) return;
        gm.Player = p;
        p.gameObject.SetActive(true);
        var camera = RoomManager.Instance.CurrentRoom.VirtualCamera;
        if (camera != null) camera.Follow = p.transform;
    }

    void Rally(bool reset)
    {
        var anchor = GameManager.Instance.Player.transform.position;
        ClearVote();
        Party.NextRoom();
        for (int i = 0; i < 4; i++)
        {
            var p = bodies[i];
            if (p == null || Party[i] is not { Connected: true }) continue;
            bool revive = !p.gameObject.activeSelf;
            p.gameObject.SetActive(true);
            if (revive || (reset && i != 0)) p.ResetPlayerStatus();
            if (p != GameManager.Instance.Player)
            {
                p.ResetCombatState();
                p.ResetPlayerPosition(anchor);
            }
        }
        Follow(bodies[0]);
        wipe = defeated = false;
    }

    // 승강기는 상승 도중 교장 좌표로 전환한다. 착지하기 전에는 방 집결이 구속을 덮어쓰지 않도록 한다.
    int passengers;

    internal void BoardLift(PlayerController lead, float side, float top)
    {
        if (!Hosting) return;
        for (int i=1; i<4; i++)
        {
            var p = bodies[i];
            if (p == null || p == lead || !p.isActiveAndEnabled) continue;
            p.ResetCombatState();
            p.ResetPlayerPosition(lead.transform.position);
            p.externalForce = Vector2.zero;
            p.Motor.ConfineAroundBody(side,top);
            passengers |= 1<<i;
        }
    }

    internal void MoveLift(Vector2 delta, bool switchRoom = false)
    {
        if (passengers == 0) return;
        for (int i=1; i<4; i++)
        {
            var p = bodies[i];
            if ((passengers & (1<<i)) == 0 || p == null) continue;
            if (switchRoom) p.ResetPlayerPosition(p.transform.position+(Vector3)delta);
            else p.Motor.ShiftConfinement(delta);
        }
    }

    void ReleasePassenger(int i)
    {
        if ((passengers & (1<<i)) == 0) return;
        passengers &= ~(1<<i);
        var p = bodies[i];
        if (p == null) return;
        p.Motor.ClearConfinement();
        p.Velocity = p.externalForce = Vector2.zero;
    }

    internal void ReleaseLift()
    {
        for (int i=1; i<4; i++) ReleasePassenger(i);
    }

    void TrackRoom()
    {
        if (FieldElevatorRide.Instance != null && FieldElevatorRide.Instance.IsRiding) return;
        var current = RoomManager.Instance.CurrentRoom;
        if (current == null) return;
        if (current != room)
        {
            room = current;
            wave = chamber = -1;
            dungeon = null;
            if (current == GameManager.Instance.LobbyRoom)
            {
                Party.ReturnToLobby();
                RunStateChanged?.Invoke();
                for (int i=1; i<4; i++) if (Party[i] != null) SendState(Party[i]);
                for (int i = 1; i < 4; i++)
                    if (Party[i] == null && bodies[i] != null) { Destroy(bodies[i].gameObject); bodies[i] = null; }
            }
            else Party.BeginTraining();
            Rally(true);
        }
        if (!Party.Training || room.WaveManager == null) return;
        var waves = room.WaveManager;
        if (dungeon == null) dungeon = waves.GetComponent<DungeonManager>();
        int index = dungeon != null && dungeon.HasFloor ? dungeon.CurrentRoom : -1;
        if (dungeon != null && dungeon.IsPassing) return;
        if (defeated && (bodies[0].Health.IsDead || waves.IsHalted)) return;
        if (wave != waves.currentWaveIndex || chamber != index || defeated)
        {
            wave = waves.currentWaveIndex;
            chamber = index;
            Rally(false);
        }
    }

    void Update()
    {
        transport.Tick();
        PollVote();
#if CTC_LOCAL_TEST
        lab.Tick(Lobby, view);
#endif
        if (Hosting)
        {
            TrackRoom();
            for (int i = 1; i < 4; i++)
            {
                if (Party[i] is not { Connected: true } seat) continue;
                if (Now - last[i] > 12) Disconnect(seat.Account);
                else if (Now - last[i] > .6f) bodies[i].Remote.Clear();
            }
        }
        else if (transport.Host != 0)
        {
            if (Now - waitingSince > 15) { Leave("호스트 응답 시간 초과"); return; }
            if (!Guest)
            {
                if (Now >= nextHello)
                {
                    Send(transport.Host, Kind.Hello, w => CoopLoadout.Write(w,GameManager.Instance.Player.AbilityManager.AttackAbility));
                    nextHello = Now + 1;
                }
                return;
            }
            input.Capture(panel.Visible || view.Frozen || !view.active[LocalIndex], view.Position);
            view.Preview(input,inputNumber+1);
            if (Now >= nextInput || input.HasEdges)
            {
                Send(transport.Host, Kind.Control, w => { w.Write(++inputNumber); input.Write(w); });
                input.EndFrame();
                nextInput = Mathf.Max(Now, nextInput + 1f/60);
            }
        }
    }

    void LateUpdate()
    {
        cinema?.Refresh();
        if (Hosting)
        {
            if (Party.Count > 1) UpdateCamera();
            else Shot = 0;
            for (int i = 1; i < 4; i++) if (bodies[i] != null) bodies[i].Remote.EndFrame();
            if (Party.Count > 1 && Now >= nextFrame)
            {
                nextFrame = Mathf.Max(Now, nextFrame + 1f/60);
                snapshot.RefreshTerrain(room, wave, chamber);
                for (int i = 1; i < 4; i++)
                {
                    if (Party[i] is not { Connected: true } seat || terrainSent[i] == snapshot.Revision) continue;
                    Send(seat.Account, Kind.Terrain, snapshot.WriteTerrain);
                    terrainSent[i] = snapshot.Revision;
                }
                using var buffer = new MemoryStream();
                using var frame = new BinaryWriter(buffer);
                snapshot.Write(frame, this, ++serial);
                var compressed = CoopPacket.Compress(buffer.ToArray());
                Broadcast(Kind.Frame, w => w.Write(compressed), false);
            }
        }
        if (panel != null) panel.Draw(this, view);
#if CTC_LOCAL_TEST
        lab.Draw();
#endif
    }

    byte[] Encode(Kind kind, Action<BinaryWriter> body)
    {
        using var stream = new MemoryStream();
        using var w = new BinaryWriter(stream);
        w.Write(transport.Room);
        w.Write((byte)kind);
        body?.Invoke(w);
        return stream.ToArray();
    }

    void Send(ulong id, Kind kind, Action<BinaryWriter> body = null) => transport.Send(id, Encode(kind, body), true);
    void Broadcast(Kind kind, Action<BinaryWriter> body = null, bool reliable = true)
    {
        if (!Hosting || Party.Count <= 1) return;
        var bytes = Encode(kind, body);
        for (int i = 1; i < 4; i++)
            if (Party[i] is { Connected: true } seat) transport.Send(seat.Account, bytes, reliable);
    }

    internal void HitStop(float scale, float duration) =>
        Broadcast(Kind.HitStop, w => { w.Write(scale); w.Write(duration); });

    void Result(RunResult result)
    {
        if (!Hosting) return;
        if (!result.cleared)
        {
            TeamDefeat();
            defeated = true;
            Follow(bodies[0]);
        }
        Broadcast(Kind.Result, w => w.Write(JsonUtility.ToJson(result)));
    }

    void Receive(ulong from, byte[] data)
    {
        try
        {
            using var r = new BinaryReader(new MemoryStream(data));
            if (r.ReadUInt64() != transport.Room) return;
            var kind = (Kind)r.ReadByte();
            if (Hosting)
            {
                if (kind == Kind.Hello)
                {
                    var equipment = CoopLoadout.Read(r,bodies[0].AbilityManager.AttackAbility);
                    bool first = Party.Find(from) == null;
                    var joined = Admit(from);
                    if (first && joined != null) bodies[joined.Index].Remote.Equipment = equipment;
                    if (joined == null) Send(from, Kind.Reject);
                    else
                    {
                        Send(from, Kind.Welcome, w => w.Write(joined.Index));
                        SendState(joined);
                        if (Voting) SyncVote();
                    }
                    return;
                }
                var seat = Party.Find(from);
                if (seat == null || !seat.Connected || seat.Index == 0) return;
                if (kind == Kind.Leave) { Disconnect(from); return; }
                if (kind == Kind.Ballot) { Answer(r.ReadInt32(), seat.Index, r.ReadBoolean()); return; }
                if (kind != Kind.Control) return;
                int n = r.ReadInt32(), slot = seat.Index;
                if (n <= sequence[slot]) return;
                bodies[slot].Remote.Read(r);
                sequence[slot] = n;
                last[slot] = Now;
                return;
            }
            if (from != transport.Host) return;
            waitingSince = Now;
            if (kind == Kind.Leave || kind == Kind.Reject) { Leave("방이 종료되었거나 참가할 수 없습니다."); return; }
            if (kind == Kind.Welcome && !Guest)
            {
                LocalIndex = r.ReadInt32();
                if (LocalIndex < 1 || LocalIndex > 3 || !Lobby) { Leave("입장 취소"); return; }
                view = new CoopView(LocalIndex);
                Notify($"{LocalIndex+1}P 연결 완료 · Esc로 방 메뉴");
                return;
            }
            if (!Guest) return;
            switch (kind)
            {
                case Kind.Cinema: cinema.Receive(r); break;
                case Kind.Impact:
                case Kind.Shatter:
                case Kind.Sound:
                case Kind.Effect: ReadEffect(kind,r); break;
                case Kind.Wipe: view.Defeat(); break;
                case Kind.Vote: ReadVote(r); break;
                case Kind.Frame:
                    using (var frame = new BinaryReader(new MemoryStream(CoopPacket.Expand(r)))) view.Read(frame);
                    break;
                case Kind.Terrain: view.Terrain(r); break;
                case Kind.HitStop:
                    float scale = r.ReadSingle(), duration = r.ReadSingle();
                    if (!float.IsFinite(scale) || !float.IsFinite(duration)) throw new InvalidDataException();
                    GameTimeController.Instance.PlayHitStop(Mathf.Clamp01(scale), Mathf.Clamp(duration, 0, 3));
                    break;
                case Kind.RunState:
                    replicaValues.Clear();
                    int count = r.ReadByte();
                    if (count > 128) throw new InvalidDataException();
                    for (int i=0;i<count;i++)
                    {
                        string key = r.ReadString();
                        if (key.Length > 48) throw new InvalidDataException();
                        replicaValues[key] = r.ReadInt32();
                    }
                    RunStateChanged?.Invoke();
                    break;
                case Kind.Result: SaveResult(JsonUtility.FromJson<RunResult>(r.ReadString())); break;
            }
        }
        catch (Exception e) when (e is IOException || e is ArgumentException || e is InvalidDataException || e is FormatException)
        {
            if (Hosting) Disconnect(from); else Leave("잘못된 통신 데이터");
        }
    }

    void SaveResult(RunResult result)
    {
        if (!result.cleared) { Notify("협동 훈련 실패"); return; }
        if (result.endedAtIso == lastResult || result.hitCount < 0 || !float.IsFinite(result.timeSeconds)
            || result.timeSeconds <= 0 || result.grade is not (Grade.Pass or Grade.Excellent or Grade.Flawless)) return;
        foreach (var e in TrainingCatalogSO.Load().entries)
        {
            if (e?.definition == null || e.TrainingId != result.trainingId || e.waveData?.training == null) continue;
            lastResult = result.endedAtIso;
            DataManager.Instance.UpdateTrainingRecord(result);
            DataManager.Instance.AwardTrainingCertificates(result.trainingId);
            Notify($"{e.Title} · {result.grade} · 기록 저장");
            return;
        }
    }

    public void Leave(string message = "방에서 나왔습니다.")
    {
        ClearVote();
        if (Hosting)
        {
            ReleaseLift();
            Broadcast(Kind.Leave);
            Follow(bodies[0]);
            if (!defeated && Party[0].Down) bodies[0].ResetPlayerStatus();
            for (int i = 1; i < 4; i++)
                if (bodies[i] != null) { bodies[i].ResetCombatState(); Destroy(bodies[i].gameObject); bodies[i] = null; }
            Party = null;
            snapshot = null;
        }
        else if (transport.Host != 0) Send(transport.Host, Kind.Leave);
        if (transport.Host != 0) Application.runInBackground = previousBackground;
        transport.Leave();
        Shot = 0;
        tail = 0;
        cinema?.SetShot(0);
        view?.Dispose();
        view = null;
        replicaValues.Clear();
        RunStateChanged?.Invoke();
        input.Clear();
        LocalIndex = 0;
        wipe = defeated = false;
        CoopBalance.Players = 1;
        panel.Close();
        Notify(message);
    }

    void OnDestroy()
    {
        if (Instance != this) return;
        if (TrainingRunTracker.Instance != null) TrainingRunTracker.Instance.OnRunEnded -= Result;
        if (transport.Host != 0) Application.runInBackground = previousBackground;
        cinema?.Dispose();
        opacity?.Dispose();
        transport.Dispose();
        CoopBalance.Players = 1;
        Instance = null;
    }
}
