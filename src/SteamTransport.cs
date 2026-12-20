using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using Steamworks;
using Sockets = Steamworks.SteamNetworkingSockets;
using State = Steamworks.ESteamNetworkingConnectionState;
using Availability = Steamworks.ESteamNetworkingAvailability;

namespace InterdimensionalLink
{
    // SteamAPI and the callback dispatcher belong to ONI. Only own our virtual port,
    // our callback and our connection handles. Never drain a game-wide message queue.
    internal sealed partial class SteamTransport : ISteamTransport
    {
        const int Port = 741;
        const int Capacity = 16;
        const int UnsafeFlags = Steamworks.Constants.k_nSteamNetworkConnectionInfoFlags_Unauthenticated |
                                 Steamworks.Constants.k_nSteamNetworkConnectionInfoFlags_Unencrypted;
        const EFriendFlags Friends = EFriendFlags.k_EFriendFlagImmediate;
        sealed class Link
        {
            public HSteamNetConnection Handle;
            public ulong Account;
            public bool Connected, Outbound, Relayed;
            public double Activity;
        }

        readonly Dictionary<ulong, Link> links = new Dictionary<ulong, Link>();
        readonly List<Link> snapshot = new List<Link>();
        readonly IntPtr[] messages = new IntPtr[24];
        readonly byte[] buffer = new byte[Hub.MaxMessage];
        readonly int listenPort, targetPort;
        HSteamListenSocket listener;
        Callback<SteamNetConnectionStatusChangedCallback_t> callback;
        ulong self;
        double now, nextCheck, retryRelay;
        public string Status { get; private set; } = "Steam 初始化中";
        public string Error { get; private set; }
        public SteamTransport(int listen = Port, int target = Port)
        {
            listenPort = listen;
            targetPort = target;
        }

        internal static ISteamTransport Create()
        {
            try { return new SteamTransport(); }
            catch (Exception e) { Debug.LogWarning("[InterdimensionalLink] Steam: " + e.Message); return null; }
        }

        bool Friend(ulong id)
        {
            var user = new CSteamID(id);
            return id != self && user.IsValid() && user.BIndividualAccount() &&
                SteamFriends.GetFriendRelationship(user) == EFriendRelationship.k_EFriendRelationshipFriend;
        }

        public string Name(ulong id)
        {
            var name = new StringBuilder();
            foreach (char c in SteamFriends.GetFriendPersonaName(new CSteamID(id)) ?? "")
                if (!char.IsControl(c) && c != '<' && c != '>' && !char.IsSurrogate(c) &&
                    char.GetUnicodeCategory(c) != System.Globalization.UnicodeCategory.Format && name.Length < 32) name.Append(c);
            return name.Length == 0 ? "Steam 好友" : name.ToString();
        }

        public string Route(ulong id)
        {
            if (!links.TryGetValue(id, out var link)) return "Steam · 未连接";
            if (!link.Connected) return "Steam · 正在连接";
            return link.Relayed ? "Steam · SDR 中继" : "Steam · P2P";
        }

        public void ListFriends(List<Device> results, bool all)
        {
            if (listener == HSteamListenSocket.Invalid) return;
            try
            {
                var app = SteamUtils.GetAppID();
                int count = SteamFriends.GetFriendCount(Friends);
                if (count < 0) { Error = "好友列表暂不可用"; return; }
                for (int i = 0; i < count; i++)
                {
                    var user = SteamFriends.GetFriendByIndex(i, Friends);
                    if (!Friend(user.m_SteamID)) continue;
                    if (!all && (!SteamFriends.GetFriendGamePlayed(user, out var game) || game.m_gameID.AppID() != app)) continue;
                    results.Add(new Device { Account = user.m_SteamID, Label = Name(user.m_SteamID) });
                }
                results.Sort((a, b) => string.Compare(a.Label, b.Label, StringComparison.CurrentCultureIgnoreCase));
            }
            catch (Exception e) { Unavailable(e); }
        }

        void CheckService()
        {
            nextCheck = now + 2;
            if (!SteamAPI.IsSteamRunning() || !SteamUser.BLoggedOn())
            {
                if (listener != HSteamListenSocket.Invalid) Dispose();
                Error = Status = "Steam 离线，请登录客户端";
                return;
            }
            ulong current = SteamUser.GetSteamID().m_SteamID;
            if (current != self && listener != HSteamListenSocket.Invalid) Dispose();
            self = current;
            if (listener == HSteamListenSocket.Invalid)
            {
                SteamNetworkingUtils.InitRelayNetworkAccess();
                retryRelay = now + 30;
                callback = Callback<SteamNetConnectionStatusChangedCallback_t>.Create(Changed);
                listener = Sockets.CreateListenSocketP2P(listenPort, 0, null);
                if (listener == HSteamListenSocket.Invalid)
                {
                    Dispose();
                    nextCheck = now + 15;
                    Error = Status = "Steam P2P 监听失败";
                    return;
                }
            }
            Error = null;
            var relay = SteamNetworkingUtils.GetRelayNetworkStatus(out _);
            bool ready = relay == Availability.k_ESteamNetworkingAvailability_Current;
            Status = ready ? "Steam 在线 · SDR 就绪" : (int)relay < 0 ? "Steam 在线 · SDR 暂不可用" : "Steam 在线 · SDR 初始化中";
            if (!ready && now >= retryRelay)
            {
                SteamNetworkingUtils.InitRelayNetworkAccess();
                retryRelay = now + 30;
            }
        }

        void Changed(SteamNetConnectionStatusChangedCallback_t evt)
        {
            try
            {
                var info = evt.m_info;
                var handle = evt.m_hConn;
                var id = info.m_identityRemote.GetSteamID64();
                var state = info.m_eState;
                links.TryGetValue(id, out var link);
                if (state == State.k_ESteamNetworkingConnectionState_Connecting &&
                    listener != HSteamListenSocket.Invalid && info.m_hListenSocket == listener)
                {
                    // Deterministic tie break if both friends search at the same time.
                    if (!Friend(id) || (link == null ? links.Count >= Capacity :
                        link.Connected || !link.Outbound || self < id))
                    {
                        Close(handle);
                        return;
                    }
                    if (link != null) Drop(link);
                    if (Sockets.AcceptConnection(handle) != EResult.k_EResultOK) { Close(handle); return; }
                    links[id] = new Link { Account = id, Handle = handle, Activity = now };
                    return;
                }
                if (link == null || link.Handle != handle) return;
                if (state == State.k_ESteamNetworkingConnectionState_Connected)
                {
                    if (!Friend(id) || (info.m_nFlags & UnsafeFlags) != 0) { Drop(link); return; }
                    link.Connected = true;
                    link.Relayed = (info.m_nFlags & Steamworks.Constants.k_nSteamNetworkConnectionInfoFlags_Relayed) != 0;
                    link.Activity = now;
                }
                else if (state == State.k_ESteamNetworkingConnectionState_ClosedByPeer ||
                         state == State.k_ESteamNetworkingConnectionState_ProblemDetectedLocally)
                    Drop(link);
            }
            catch (Exception e) { Unavailable(e); }
        }

        public void Send(ulong account, byte[] bytes, int size, bool open)
        {
            if (listener == HSteamListenSocket.Invalid || size > buffer.Length) return;
            try
            {
                if (!links.TryGetValue(account, out var link))
                {
                    if (!open || links.Count >= Capacity || !Friend(account)) return;
                    var remote = new SteamNetworkingIdentity();
                    remote.SetSteamID64(account);
                    var handle = Sockets.ConnectP2P(ref remote, targetPort, 0, null);
                    if (handle == HSteamNetConnection.Invalid) return;
                    link = links[account] = new Link { Account = account, Handle = handle, Activity = now, Outbound = true };
                }
                if (!link.Connected) return; // Discovery/invitations retry after the route is ready.
                var pin = GCHandle.Alloc(bytes, GCHandleType.Pinned);
                try
                {
                    var result = Sockets.SendMessageToConnection(link.Handle, pin.AddrOfPinnedObject(), (uint)size,
                        Steamworks.Constants.k_nSteamNetworkingSend_ReliableNoNagle, out _);
                    if (result == EResult.k_EResultOK) link.Activity = now;
                }
                finally { pin.Free(); }
            }
            catch (Exception e) { Unavailable(e); }
        }

        public void Pump(double time, System.Action<ulong, byte[], int> receive)
        {
            now = time;
            try
            {
                bool check = now >= nextCheck;
                if (check) CheckService();
                if (listener == HSteamListenSocket.Invalid || links.Count == 0) return;
                snapshot.Clear();
                snapshot.AddRange(links.Values);
                foreach (var link in snapshot)
                {
                    if (now - link.Activity > (link.Connected ? 75 : 20) || (check && !Friend(link.Account)))
                    {
                        Drop(link);
                        continue;
                    }
                    if (!link.Connected) continue;
                    if (check)
                    {
                        // The active route can change without a connection state change.
                        if (!Sockets.GetConnectionInfo(link.Handle, out var info) ||
                            info.m_identityRemote.GetSteamID64() != link.Account || (info.m_nFlags & UnsafeFlags) != 0)
                        {
                            Drop(link);
                            continue;
                        }
                        link.Relayed = (info.m_nFlags & Steamworks.Constants.k_nSteamNetworkConnectionInfoFlags_Relayed) != 0;
                    }
                    int count = Sockets.ReceiveMessagesOnConnection(link.Handle, messages, messages.Length);
                    if (count < 0) { Drop(link); continue; }
                    try
                    {
                        for (int i = 0; i < count; i++)
                        {
                            var m = SteamNetworkingMessage_t.FromIntPtr(messages[i]);
                            if (m.m_conn != link.Handle || m.m_identityPeer.GetSteamID64() != link.Account ||
                                m.m_cbSize <= 0 || m.m_cbSize > buffer.Length || m.m_pData == IntPtr.Zero) continue;
                            link.Activity = now;
                            Marshal.Copy(m.m_pData, buffer, 0, m.m_cbSize);
                            receive(link.Account, buffer, m.m_cbSize);
                        }
                    }
                    finally
                    {
                        for (int i = 0; i < count; i++) SteamNetworkingMessage_t.Release(messages[i]);
                    }
                }
            }
            catch (Exception e) { Unavailable(e); }
        }

        void Unavailable(Exception e)
        {
            if (Error == null) Debug.LogWarning("[InterdimensionalLink] Steam: " + e.Message);
            Error = Status = "Steam 暂不可用，可使用局域网";
            nextCheck = now + 15;
            Dispose();
        }

        static void Close(HSteamNetConnection handle) => Sockets.CloseConnection(handle, 1000, "InterdimensionalLink", false);
        void Drop(Link link) { links.Remove(link.Account); Close(link.Handle); }

        public void Dispose()
        {
            try
            {
                callback?.Dispose();
                foreach (var link in links.Values) Close(link.Handle);
                if (listener != HSteamListenSocket.Invalid) Sockets.CloseListenSocket(listener);
            }
            catch (Exception) { /* Steam may have shut down before the game destroys the last building. */ }
            callback = null;
            listener = HSteamListenSocket.Invalid;
            links.Clear();
        }
    }
}
