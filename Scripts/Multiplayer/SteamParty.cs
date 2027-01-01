using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Steamworks;
using UnityEngine;

/// <summary>방 탐색과 전송만 담당한다. 참가 자격과 게임 명령은 호스트가 다시 검사한다.</summary>
internal sealed class SteamParty : ICoopTransport
{
    const int Channel = 24107;
    const string Key = "ctc_party", Version = "2dctc-v4";
    readonly IntPtr[] incoming = new IntPtr[64];
    readonly List<IDisposable> subscriptions = new();
    readonly HashSet<ulong> peers = new();
    CSteamID lobby;
    CallResult<LobbyCreated_t> create;
    CallResult<LobbyEnter_t> enter;
    float deadline;
    bool ready;
    public ulong Local { get; private set; }
    public ulong Host { get; private set; }
    public ulong Room => lobby.m_SteamID;
    public bool Busy => deadline > 0;
    public Action<string> Notice { private get; set; }
    public Action Joined { private get; set; }
    public Action Lost { private get; set; }
    public Action<ulong, byte[]> Received { private get; set; }
    public Action<ulong> InviteReceived { private get; set; }
    public bool Start()
    {
        if (ready) return true;
        try
        {
            if (!SteamAPI.Init()) { Notice("Steam 로그인과 App ID를 확인하세요."); return false; }
            ready = true;
            Local = SteamUser.GetSteamID().m_SteamID;
            SteamNetworkingUtils.InitRelayNetworkAccess();
            subscriptions.Add(Callback<SteamNetworkingMessagesSessionRequest_t>.Create(request =>
            {
                if (Allowed(request.m_identityRemote.GetSteamID64()))
                    SteamNetworkingMessages.AcceptSessionWithUser(ref request.m_identityRemote);
            }));
            subscriptions.Add(Callback<GameLobbyJoinRequested_t>.Create(e => InviteReceived(e.m_steamIDLobby.m_SteamID)));
            create = CallResult<LobbyCreated_t>.Create(Created);
            enter = CallResult<LobbyEnter_t>.Create(Entered);
            subscriptions.Add(create);
            subscriptions.Add(enter);
            return true;
        }
        catch (Exception e)
        {
            Dispose();
            Notice("Steam 초기화 실패 · " + e.Message);
            return false;
        }
    }

    public IEnumerable<(ulong id, string name)> Friends()
    {
        if (!Start()) yield break;
        var flag = EFriendFlags.k_EFriendFlagImmediate;
        int count = SteamFriends.GetFriendCount(flag);
        for (int i = 0; i < count; i++)
        {
            var friend = SteamFriends.GetFriendByIndex(i, flag);
            if (SteamFriends.GetFriendRichPresence(friend, Key) != Version) continue;
            string connection = SteamFriends.GetFriendRichPresence(friend, "connect");
            const string command = "+connect_lobby ";
            if (!string.IsNullOrEmpty(connection) && connection.StartsWith(command,StringComparison.Ordinal)
                && ulong.TryParse(connection.Substring(command.Length),out var lobbyId))
            {
                yield return (lobbyId,SteamFriends.GetFriendPersonaName(friend));
                continue;
            }
            if (SteamFriends.GetFriendGamePlayed(friend, out var game)
                && game.m_gameID.AppID() == SteamUtils.GetAppID() && game.m_steamIDLobby.IsValid())
                yield return (game.m_steamIDLobby.m_SteamID, SteamFriends.GetFriendPersonaName(friend));
        }
    }

    public void Create()
    {
        if (Busy || Host != 0 || !Start()) return;
        deadline = Time.realtimeSinceStartup + 15;
        create.Set(SteamMatchmaking.CreateLobby(ELobbyType.k_ELobbyTypeFriendsOnly, CoopRoster.Capacity));
    }

    void Created(LobbyCreated_t result, bool error)
    {
        deadline = 0;
        if (error || result.m_eResult != EResult.k_EResultOK) { Notice("방 생성 실패"); return; }
        lobby = new CSteamID(result.m_ulSteamIDLobby);
        Host = Local;
        if (!SteamMatchmaking.SetLobbyData(lobby, Key, Version) ||
            !SteamMatchmaking.SetLobbyData(lobby, "ctc_owner", Local.ToString()))
        {
            Leave();
            Notice("방 정보 등록 실패");
            return;
        }
        SteamFriends.SetRichPresence(Key, Version);
        SteamFriends.SetRichPresence("connect", "+connect_lobby " + Room);
        Joined();
    }

    public void Join(ulong id)
    {
        if (id == 0 || Busy || Host != 0 || !Start()) return;
        deadline = Time.realtimeSinceStartup + 15;
        enter.Set(SteamMatchmaking.JoinLobby(new CSteamID(id)));
    }

    void Entered(LobbyEnter_t result, bool error)
    {
        deadline = 0;
        if (error || result.m_EChatRoomEnterResponse != (uint)EChatRoomEnterResponse.k_EChatRoomEnterResponseSuccess)
        { Notice("방에 들어갈 수 없습니다. 정원과 친구 상태를 확인하세요."); return; }
        lobby = new CSteamID(result.m_ulSteamIDLobby);
        Host = SteamMatchmaking.GetLobbyOwner(lobby).m_SteamID;
        if (Host == 0 || Host == Local || SteamMatchmaking.GetLobbyData(lobby, Key) != Version
            || SteamMatchmaking.GetLobbyData(lobby, "ctc_owner") != Host.ToString()
            || !Friend(Host))
        {
            Leave();
            Notice("친구의 호환되는 훈련 방이 아닙니다.");
            return;
        }
        Joined();
    }

    public IEnumerable<(ulong id, string name)> Online()
    {
        if (Host == 0 || Host != Local) yield break;
        var flag = EFriendFlags.k_EFriendFlagImmediate;
        for (int i=0; i<SteamFriends.GetFriendCount(flag); i++)
        {
            var friend = SteamFriends.GetFriendByIndex(i,flag);
            if (SteamFriends.GetFriendPersonaState(friend) == EPersonaState.k_EPersonaStateOffline) continue;
            yield return (friend.m_SteamID,SteamFriends.GetFriendPersonaName(friend));
        }
    }

    public void InviteFriend(ulong id)
    {
        if (Host == 0 || Host != Local || !Friend(id)) return;
        Notice(SteamMatchmaking.InviteUserToLobby(lobby,new CSteamID(id)) ? "초대를 보냈습니다." : "초대 실패");
    }

    public void Invite()
    {
        if (Host != Local || Host == 0) return;
        if (SteamUtils.IsOverlayEnabled()) SteamFriends.ActivateGameOverlayInviteDialog(lobby);
        else Notice("오버레이가 꺼져 있습니다. 친구가 통신실에서 참가할 수 있습니다.");
    }

    static bool Friend(ulong id) => SteamFriends.HasFriend(new CSteamID(id), EFriendFlags.k_EFriendFlagImmediate);

    bool Allowed(ulong id)
    {
        if (Host == 0 || id == Local || id == 0) return false;
        if (Host != Local) return id == Host;
        if (peers.Contains(id)) return true;
        for (int i = 0; i < SteamMatchmaking.GetNumLobbyMembers(lobby); i++)
            if (SteamMatchmaking.GetLobbyMemberByIndex(lobby, i).m_SteamID == id && Friend(id)) return true;
        return false;
    }

    public void Send(ulong id, byte[] bytes, bool reliable)
    {
        if (!ready || !Allowed(id)) return;
        var destination = new SteamNetworkingIdentity();
        destination.SetSteamID64(id);
        peers.Add(id);
        var pin = GCHandle.Alloc(bytes, GCHandleType.Pinned);
        try
        {
            int flags = reliable ? Constants.k_nSteamNetworkingSend_ReliableNoNagle : Constants.k_nSteamNetworkingSend_UnreliableNoDelay;
            SteamNetworkingMessages.SendMessageToUser(ref destination, pin.AddrOfPinnedObject(), (uint)bytes.Length,
                flags | Constants.k_nSteamNetworkingSend_AutoRestartBrokenSession, Channel);
        }
        finally { pin.Free(); }
    }

    public void Tick()
    {
        if (!ready) return;
        SteamAPI.RunCallbacks();
        if (Busy && Time.realtimeSinceStartup > deadline)
        {
            Leave();
            Notice("Steam 응답 시간 초과");
        }
        if (Host == 0) return;
        var current = SteamMatchmaking.GetLobbyOwner(lobby);
        if (current.IsValid() && current.m_SteamID != Host) { Lost(); return; }
        int count = SteamNetworkingMessages.ReceiveMessagesOnChannel(Channel, incoming, incoming.Length);
        try
        {
            for (int i = 0; i < count; i++)
            {
                var msg = SteamNetworkingMessage_t.FromIntPtr(incoming[i]);
                ulong from = msg.m_identityPeer.GetSteamID64();
                if (!Allowed(from) || msg.m_cbSize < 9 || msg.m_cbSize > (Host == Local ? 512 : 262144)) continue;
                var bytes = new byte[msg.m_cbSize];
                Marshal.Copy(msg.m_pData, bytes, 0, bytes.Length);
                Received(from, bytes);
            }
        }
        finally
        {
            for (int i = 0; i < count; i++) SteamNetworkingMessage_t.Release(incoming[i]);
        }
    }

    public void ClosePeer(ulong id)
    {
        if (!peers.Remove(id)) return;
        var peer = new SteamNetworkingIdentity();
        peer.SetSteamID64(id);
        SteamNetworkingMessages.CloseSessionWithUser(ref peer);
    }

    public void Leave()
    {
        deadline = 0;
        create?.Cancel();
        enter?.Cancel();
        foreach (var id in new List<ulong>(peers)) ClosePeer(id);
        if (Host == Local && Host != 0)
        {
            SteamFriends.SetRichPresence(Key, "");
            SteamFriends.SetRichPresence("connect", "");
        }
        if (Room != 0) SteamMatchmaking.LeaveLobby(lobby);
        lobby = default;
        Host = 0;
    }

    public void Dispose()
    {
        if (!ready) return;
        Leave();
        foreach (var subscription in subscriptions) subscription.Dispose();
        subscriptions.Clear();
        SteamAPI.Shutdown();
        ready = false;
    }
}
