#if UNITY_EDITOR || CTC_LOCAL_TEST
using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Threading.Tasks;
using UnityEngine;

/// <summary>테스트 전용 루프백 전송. 지연은 호스트에서 양방향에 한 번씩, 손실은 비신뢰 자세에만 적용한다.</summary>
internal sealed class LocalParty : ICoopTransport
{
    enum Tag : byte { Identify, Accept, Packet, Frame, Ping, Pong }
    static readonly int[] delays = { 0, 50, 100, 200, 400 };
    static readonly int[] losses = { 0, 5, 15, 30, 60 };
    readonly System.Random random = new();
    readonly List<Link> links = new();
    TcpListener listener;
    TcpClient connecting;
    Task connection;
    double deadline, retry, nextPing, sampled;
    int delay, loss, sent, received;
    public int Up { get; private set; }
    public int Down { get; private set; }
    public int Dropped { get; private set; }
    public int Delay => delays[delay];
    public int Loss => losses[loss];
    public int Ping { get; private set; }
    public Vector2? Target { get; private set; }
    public Func<int, Vector2?> FindTarget;
    public Action<ulong> Disconnected;
    public Action<string> Notice { private get; set; }
    public Action Joined { private get; set; }
    public Action Lost { private get; set; }
    public Action<ulong, byte[]> Received { private get; set; }
    public Action<ulong> InviteReceived { set { } }
    public ulong Host { get; private set; }
    public ulong Local => (ulong)LocalCoopLab.Seat;
    public ulong Room => LocalCoopLab.Run;
    public bool Busy => deadline > 0;
    static double Now => Time.realtimeSinceStartupAsDouble;
    double Latency => Local == 1 ? Delay * .001 : 0;

    // TCP의 분할 읽기와 부분 쓰기를 처리한다. 느린 창이 다른 창의 게임 루프를 막지 않도록 제한한다.
    sealed class Link
    {
        public readonly TcpClient Client;
        public readonly Queue<(double at, byte[] data)> Outgoing = new(), Incoming = new();
        public readonly double Opened = Now;
        public ulong Id;
        public int Ping, Offset;
        public byte[] Buffer = new byte[4];
        public int Used;
        public Link(TcpClient client)
        {
            Client = client;
            client.NoDelay = true;
            client.Client.Blocking = false;
        }
    }

    public bool Start() => true;
    public void Create()
    {
        if (Local != 1 || Host != 0) return;
        try
        {
            listener = new TcpListener(IPAddress.Loopback, LocalCoopLab.Port);
            listener.Start(4);
        }
        catch (SocketException e)
        {
            Leave();
            Notice("로컬 방 개설 실패 · " + e.SocketErrorCode);
            return;
        }
        Host = Local;
        Joined();
    }

    public void Join(ulong id)
    {
        if (Local == 1 || id != 1 || Host != 0 || Busy) return;
        deadline = Now + 60;
        retry = 0;
        Notice("1P 로컬 방 대기 중");
    }

    void Connect()
    {
        if (Now > deadline)
        {
            Leave();
            Notice("1P에 연결할 수 없습니다. F8로 재시도");
            return;
        }
        if (links.Count != 0 || Now < retry) return;
        if (connecting == null)
        {
            connecting = new TcpClient(AddressFamily.InterNetwork);
            connection = connecting.ConnectAsync(IPAddress.Loopback, LocalCoopLab.Port);
            return;
        }
        if (!connection.IsCompleted) return;
        if (connection.IsFaulted || !connecting.Connected)
        {
            _ = connection.Exception;
            connecting.Close();
            connecting = null;
            retry = Now + .5;
            return;
        }
        var link = new Link(connecting);
        connecting = null;
        links.Add(link);
        Queue(link, Tag.Identify, w => { w.Write(Room); w.Write((byte)Local); });
    }

    public void NextDelay() => delay = (delay + 1) % delays.Length;
    public void NextLoss() => loss = (loss + 1) % losses.Length;

    public void Tick()
    {
        if (Busy) Connect();
        if (listener != null && links.Count < 6 && listener.Pending())
            links.Add(new Link(listener.AcceptTcpClient()));
        double now = Now;
        bool ping = now >= nextPing;
        if (ping) nextPing = now + .75;
        int worst = 0;
        for (int i = links.Count - 1; i >= 0 && i < links.Count; i--)
        {
            var link = links[i];
            try
            {
                if (link.Id == 0 && now - link.Opened > 8) { Drop(link); continue; }
                if (ping && link.Id != 0) Queue(link, Tag.Ping, w => w.Write(now));
                if (!Transfer(link, now)) { Drop(link); continue; }
                while (link.Incoming.Count > 0 && link.Incoming.Peek().at <= now)
                {
                    Dispatch(link, link.Incoming.Dequeue().data);
                    if (!links.Contains(link)) break;
                }
                worst = Math.Max(worst, link.Ping);
            }
            catch (Exception e) when (e is SocketException || e is IOException || e is InvalidDataException)
            {
                Drop(link);
            }
        }
        Ping = worst;
        if (now - sampled >= 1)
        {
            Up = (int)(sent / (now - sampled));
            Down = (int)(received / (now - sampled));
            sent = received = 0;
            sampled = now;
        }
    }

    bool Transfer(Link link, double now)
    {
        var socket = link.Client.Client;
        if (link.Outgoing.Count > 256 || link.Incoming.Count > 256) return false;
        while (link.Outgoing.Count > 0 && link.Outgoing.Peek().at <= now)
        {
            var bytes = link.Outgoing.Peek().data;
            int n = socket.Send(bytes, link.Offset, bytes.Length - link.Offset, SocketFlags.None, out var error);
            if (error == SocketError.WouldBlock) break;
            if (error != SocketError.Success || n == 0) return false;
            sent += n;
            link.Offset += n;
            if (link.Offset < bytes.Length) break;
            link.Offset = 0;
            link.Outgoing.Dequeue();
        }
        for (int i = 0; i < 128 && socket.Poll(0, SelectMode.SelectRead); i++)
        {
            var bytes = link.Buffer;
            int n = socket.Receive(bytes, link.Used, bytes.Length - link.Used, SocketFlags.None, out var error);
            if (error == SocketError.WouldBlock) break;
            if (error != SocketError.Success || n == 0) return false;
            received += n;
            link.Used += n;
            if (link.Used < bytes.Length) continue;
            link.Used = 0;
            if (bytes.Length == 4)
            {
                int length = BitConverter.ToInt32(bytes, 0);
                if (length < 5 || length > (Local == 1 ? 513 : 262160)) return false;
                link.Buffer = new byte[length];
            }
            else
            {
                link.Incoming.Enqueue((now + Latency, bytes));
                link.Buffer = new byte[4];
            }
        }
        return true;
    }

    void Dispatch(Link link, byte[] bytes)
    {
        using var r = new BinaryReader(new MemoryStream(bytes));
        var tag = (Tag)r.ReadByte();
        if (link.Id == 0)
        {
            if (r.ReadUInt64() != Room) throw new InvalidDataException();
            if (Local == 1 && tag == Tag.Identify)
            {
                ulong seat = r.ReadByte();
                if (seat < 2 || seat > (ulong)LocalCoopLab.Count || Find(seat) != null) throw new InvalidDataException();
                link.Id = seat;
                Queue(link, Tag.Accept, w => w.Write(Room));
            }
            else if (Local != 1 && tag == Tag.Accept && Busy)
            {
                deadline = 0;
                Host = link.Id = 1;
                Joined();
            }
            else throw new InvalidDataException();
            return;
        }
        switch (tag)
        {
            case Tag.Ping:
                var stamp = r.ReadDouble();
                Queue(link, Tag.Pong, w => { w.Write(stamp); w.Write((byte)delay); w.Write((byte)loss); });
                break;
            case Tag.Pong:
                link.Ping = (int)Math.Round((Now - r.ReadDouble()) * 1000);
                if (Local != 1)
                {
                    int d = r.ReadByte(), l = r.ReadByte();
                    if (d >= delays.Length || l >= losses.Length) throw new InvalidDataException();
                    delay = d;
                    loss = l;
                }
                break;
            case Tag.Frame:
                if (Local == 1) throw new InvalidDataException();
                Target = r.ReadBoolean() ? new Vector2(r.ReadSingle(), r.ReadSingle()) : null;
                goto case Tag.Packet;
            case Tag.Packet:
                int length = bytes.Length - (int)r.BaseStream.Position;
                if (length < 9) throw new InvalidDataException();
                Received(link.Id, r.ReadBytes(length));
                break;
            default: throw new InvalidDataException();
        }
    }

    void Queue(Link link, Tag tag, Action<BinaryWriter> write)
    {
        using var stream = new MemoryStream();
        using var w = new BinaryWriter(stream);
        w.Write(0);
        w.Write((byte)tag);
        write(w);
        stream.Position = 0;
        w.Write((int)stream.Length - 4);
        link.Outgoing.Enqueue((Now + Latency, stream.ToArray()));
    }

    public void Send(ulong id, byte[] bytes, bool reliable)
    {
        var link = Find(id);
        if (link == null) return;
        if (!reliable && random.Next(100) < Loss) { Dropped++; return; }
        Queue(link, reliable ? Tag.Packet : Tag.Frame, w =>
        {
            if (!reliable)
            {
                // 자동 조작 입력을 게스트에서 만들 수 있도록 가장 가까운 적의 위치만 덧붙인다.
                var target = FindTarget((int)id - 1);
                w.Write(target.HasValue);
                if (target.HasValue) { w.Write(target.Value.x); w.Write(target.Value.y); }
            }
            w.Write(bytes);
        });
    }

    Link Find(ulong id) => links.Find(l => l.Id == id);

    void Drop(Link link)
    {
        if (!links.Remove(link)) return;
        link.Client.Close();
        if (link.Id == 0) { retry = Now + .5; return; }
        if (Local == 1) Disconnected(link.Id);
        else Lost();
    }

    public void ClosePeer(ulong id)
    {
        var link = Find(id);
        if (link != null) { links.Remove(link); link.Client.Close(); }
    }

    public void Leave()
    {
        listener?.Stop();
        listener = null;
        connecting?.Close();
        connecting = null;
        foreach (var link in links) link.Client.Close();
        links.Clear();
        Target = null;
        deadline = 0;
        Host = 0;
    }

    public void Dispose() => Leave();
    public IEnumerable<(ulong id, string name)> Friends() { yield return (1, "1P"); }
    public IEnumerable<(ulong id, string name)> Online() { yield break; }
    public void Invite() { }
    public void InviteFriend(ulong id) { }
}
#endif
