using System;
using System.IO;
using UnityEngine;
using UnityEngine.InputSystem;

public sealed partial class CoopSession
{
    int voteSerial, proposal, proposer, eligible, approvals;
    string destination;
    float expires;
    Func<bool> stillValid, rejectedAt;
    Func<bool> inMouth;
    internal void HoldDoorUntilExit(Func<bool> inside)
    {
        if (Voting && voteGate is DungeonDoor) inMouth = inside;
    }
    Action onApproved;
    object rejectedGate, voteGate;
    float retryVote;

    internal bool Voting => proposal != 0;

    int LivingMask()
    {
        int mask = 0;
        for (int i=0; i<4; i++)
            if (Party[i] is { Connected:true, Down:false }) mask |= 1 << i;
        return mask;
    }

    // 실제 문·공간·목표는 호스트만 결정한다. 클라이언트는 해당 투표 번호에 대한 자기 의사만 보낸다.
    internal bool RequestTravel(PlayerController player, object gate, string title, Func<bool> valid, Action move)
    {
        if (!Hosting || !Party.Training || Party.Living <= 1) { move(); return true; }
        int slot = Slot(player);
        if (Voting || slot < 0 || (LivingMask() & (1 << slot)) == 0 || !valid()) return false;
        if (ReferenceEquals(gate, rejectedGate) && (Now < retryVote || rejectedAt?.Invoke() == true)) return false;
        voteGate = gate;
        proposal = ++voteSerial;
        proposer = slot;
        destination = title;
        approvals = 1 << slot;
        eligible = LivingMask();
        expires = Now + 15;
        stillValid = valid;
        onApproved = move;
        SyncVote();
        return true;
    }

    void SyncVote()
    {
        Broadcast(Kind.Vote, w =>
        {
            w.Write(proposal);
            if (!Voting) return;
            w.Write(proposer);
            w.Write((byte)eligible);
            w.Write((byte)approvals);
            w.Write(Mathf.Max(0, expires-Now));
            w.Write(destination);
        });
    }

    void ReadVote(BinaryReader r)
    {
        proposal = r.ReadInt32();
        if (!Voting) return;
        proposer = r.ReadInt32();
        eligible = r.ReadByte();
        approvals = r.ReadByte();
        float left = r.ReadSingle();
        destination = r.ReadString();
        if (proposer < 0 || proposer > 3 || !float.IsFinite(left) || destination.Length > 48) throw new InvalidDataException();
        expires = Now + Mathf.Clamp(left,0,15);
    }

    void Answer(int id, int slot, bool yes)
    {
        if (!Hosting || !Voting || id != proposal || slot < 0 || slot > 3 || (LivingMask() & (1 << slot)) == 0) return;
        if (!yes) { FinishVote(false); return; }
        approvals |= 1 << slot;
        SyncVote();
        CheckVote();
    }

    void CheckVote()
    {
        if (rejectedAt != null && (Now >= retryVote && !rejectedAt())) rejectedAt = null;
        if (!Hosting || !Voting) return;
        int living = LivingMask();
        if (!Party.Training || Now >= expires || (living & (1 << proposer)) == 0 || !stillValid())
        { FinishVote(false); return; }
        if (eligible != living)
        {
            eligible = living;
            approvals &= living;
            SyncVote();
        }
        if ((approvals & living) == living) FinishVote(true);
    }

    void FinishVote(bool accepted)
    {
        var next = onApproved;
        if (!accepted)
        {
            rejectedGate = voteGate;
            retryVote = Now + 2;
            rejectedAt = inMouth;
        }
        proposal = 0;
        stillValid = inMouth = null;
        onApproved = null;
        voteGate = null;
        SyncVote();
        if (accepted) next?.Invoke();
        else Notify("이동 취소 · 문에서 나왔다가 다시 제안하세요.");
    }

    void ClearVote()
    {
        if (Hosting && Voting) FinishVote(false);
        proposal = 0;
        rejectedGate = voteGate = null;
        rejectedAt = stillValid = inMouth = null;
        onApproved = null;
    }

    internal void VoteLocal(bool yes)
    {
        if (!Voting || (eligible & (1 << LocalIndex)) == 0) return;
        if (Hosting) Answer(proposal, 0, yes);
        else if (Guest) Send(transport.Host, Kind.Ballot, w => { w.Write(proposal); w.Write(yes); });
    }

    void PollVote()
    {
        CheckVote();
        if (!Voting || !Application.isFocused || panel.Visible) return;
        if (Keyboard.current?.tabKey.wasPressedThisFrame == true || Gamepad.current?.buttonNorth.wasPressedThisFrame == true)
            VoteLocal(true);
    }

    internal string VoteLabel()
    {
        string seats = "";
        for (int i=0; i<4; i++)
            if ((eligible & (1<<i)) != 0)
                seats += (i+1) + "P " + ((approvals & (1<<i)) != 0 ? "동의    " : "대기    ");
        int seconds = Mathf.Max(0, Mathf.CeilToInt(expires-Now));
        string action = (eligible & (1 << LocalIndex)) == 0 ? "관전 중" : "Tab 동의    Esc 취소";
        return $"{proposer+1}P 이동 제안   /   {destination}    {seconds}초\n{seats}   {action}";
    }
}
