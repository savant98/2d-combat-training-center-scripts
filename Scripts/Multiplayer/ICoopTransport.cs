using System;
using System.Collections.Generic;

/// <summary>접속과 전송을 담당한다. 세션이 신원별 훈련 참가·입력·기록을 판정한다.</summary>
internal interface ICoopTransport : IDisposable
{
    ulong Local { get; }
    ulong Host { get; }
    ulong Room { get; }
    bool Busy { get; }
    Action<string> Notice { set; }
    Action Joined { set; }
    Action Lost { set; }
    Action<ulong, byte[]> Received { set; }
    Action<ulong> InviteReceived { set; }
    bool Start();
    void Create();
    void Join(ulong id);
    IEnumerable<(ulong id, string name)> Friends();
    IEnumerable<(ulong id, string name)> Online();
    void Invite();
    void InviteFriend(ulong id);
    void Tick();
    void Send(ulong id, byte[] bytes, bool reliable);
    void ClosePeer(ulong id);
    void Leave();
}
