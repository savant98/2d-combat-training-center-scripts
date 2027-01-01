using System;
using System.Collections.Generic;

/// <summary>호스트가 인증된 전송 계정에 부여하는 자리. 배열 인덱스는 화면 번호보다 1 작다.</summary>
public sealed class CoopRoster
{
    public const int Capacity = 4;

    public sealed class Seat
    {
        public readonly ulong Account;
        public readonly int Index;
        public bool Connected { get; internal set; }
        public bool Down { get; internal set; }
        public int RoomAtDeath { get; internal set; }
        public readonly Dictionary<string, int> RunValues = new();

        internal Seat(ulong account, int index)
        {
            Account = account;
            Index = index;
            Connected = true;
        }
    }

    readonly Seat[] seats = new Seat[Capacity];
    public Seat this[int i] => seats[i];
    public bool Training { get; private set; }
    public int Room { get; private set; }
    public int Count { get; private set; }
    public int Living
    {
        get
        {
            int count = 0;
            foreach (var seat in seats)
                if (seat is { Connected: true, Down: false }) count++;
            return count;
        }
    }

    public CoopRoster(ulong host)
    {
        if (host == 0) throw new ArgumentOutOfRangeException(nameof(host));
        seats[0] = new Seat(host, 0);
        Count = 1;
    }

    public Seat Find(ulong account)
    {
        foreach (var seat in seats)
            if (seat?.Account == account) return seat;
        return null;
    }

    public Seat Join(ulong account) => JoinAt(account, -1);

    internal Seat JoinAt(ulong account, int preferred)
    {
        if (account == 0 || account == seats[0].Account) return null;
        var seat = Find(account);
        if (seat == null)
        {
            if (Training || Count >= Capacity) return null;
            int slot = preferred == -1 ? Array.IndexOf(seats, null) : preferred;
            if (slot <= 0 || slot >= Capacity || seats[slot] != null) return null;
            seats[slot] = seat = new Seat(account, slot);
        }
        else if (seat.Connected) return seat;
        seat.Connected = true;
        Count++;
        return seat;
    }

    public void Disconnect(ulong account)
    {
        var seat = Find(account);
        if (seat == null || !seat.Connected || seat.Index == 0) return;
        seat.Connected = false;
        Count--;
        if (!Training) seats[seat.Index] = null;
    }

    public void BeginTraining()
    {
        Training = true;
        NextRoom();
    }

    public void NextRoom()
    {
        Room++;
        foreach (var seat in seats)
            if (seat != null) seat.Down = false;
    }

    public void Down(int index)
    {
        if (!Training || seats[index] == null) return;
        seats[index].Down = true;
        seats[index].RoomAtDeath = Room;
    }

    public void ReturnToLobby()
    {
        Training = false;
        for (int i = 0; i < Capacity; i++)
        {
            if (seats[i] == null) continue;
            if (!seats[i].Connected) seats[i] = null;
            else
            {
                seats[i].Down = false;
                seats[i].RunValues.Clear();
            }
        }
    }
}
