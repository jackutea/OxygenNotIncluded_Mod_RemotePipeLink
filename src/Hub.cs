using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Text;

namespace InterdimensionalLink
{
    internal enum DeviceKind : byte { Link, Teleporter }

    // An account comes exclusively from Steam's authenticated connection, never the payload.
    internal sealed class Device
    {
        public Guid Id;
        public IPEndPoint Address;
        public ulong Account;
        public string Label;
        public double Until;
        public bool Steam => Account != 0;
        public string Short => Id.ToString("N").Substring(0, 6);
        public bool Matches(Device other) => Id == other.Id && Account == other.Account && Equals(Address, other.Address);
    }

    internal interface ISteamTransport : IDisposable
    {
        string Status { get; }
        string Error { get; }
        string Name(ulong id);
        string Route(ulong id);
        void ListFriends(List<Device> results, bool all);
        void Send(ulong account, byte[] bytes, int size, bool open);
        void Pump(double now, System.Action<ulong, byte[], int> receive);
    }

    internal sealed class Hub : IDisposable
    {
        const uint Magic = 0x0349444c;
        const int Header = 79;
        internal const int MaxMessage = Header + 5 + Channel.Limit;
        readonly int compatibility;
        readonly Dictionary<Guid, Peer> peers = new Dictionary<Guid, Peer>();
        readonly Lan lan;
        internal readonly ISteamTransport Steam;
        public int Count => peers.Count;
        public string Address => lan.Address;
        public string Error => lan.Error;
        double now;

        public Hub(int version, int listen = Lan.Port, ISteamTransport steam = null)
        {
            compatibility = version;
            lan = new Lan(listen);
            Steam = steam;
        }

        public void Register(Peer peer) => peers.Add(peer.Id, peer);
        public void Remove(Peer peer) { peer.Disconnect(); peers.Remove(peer.Id); }
        public void Dispose() { lan.Dispose(); Steam?.Dispose(); }

        public void Send(Peer from, Device to, Op op, Guid token, int lane = 0, int seq = 0, Guid id = default(Guid), byte[] body = null)
        {
            using (var ms = new MemoryStream(Header + (body?.Length ?? 0)))
            using (var w = new BinaryWriter(ms))
            {
                w.Write(Magic);
                w.Write(compatibility);
                w.Write((byte)op);
                w.Write((byte)from.Kind);
                w.Write(from.Id.ToByteArray());
                w.Write(to.Id.ToByteArray());
                w.Write(token.ToByteArray());
                w.Write((byte)lane);
                w.Write(seq);
                w.Write(id.ToByteArray());
                if (body != null) w.Write(body);
                int size = (int)ms.Length;
                if (to.Steam) Steam?.Send(to.Account, ms.GetBuffer(), size, op == Op.Search || op == Op.Invite);
                else if (to.Address != null) lan.Send(to.Address, ms.GetBuffer(), size);
                else if (op == Op.Search) lan.Broadcast(ms.GetBuffer(), size);
            }
        }

        public void Pump(double time)
        {
            now = time;
            lan.Pump(now, ReceiveLan);
            Steam?.Pump(now, ReceiveSteam);
            foreach (var peer in peers.Values) peer.Tick(now);
        }

        void ReceiveLan(IPEndPoint ep, byte[] data, int size) => Receive(ep, 0, data, size);
        void ReceiveSteam(ulong account, byte[] data, int size)
        {
            if (account != 0) Receive(null, account, data, size);
        }

        void Receive(IPEndPoint address, ulong account, byte[] data, int size)
        {
            if (size < Header || size > MaxMessage || size > data.Length || BitConverter.ToUInt32(data, 0) != Magic ||
                BitConverter.ToInt32(data, 4) != compatibility) return;
            using (var r = new BinaryReader(new MemoryStream(data, 8, size - 8, false)))
            {
                var op = (Op)r.ReadByte();
                var kind = (DeviceKind)r.ReadByte();
                var from = new Device { Id = new Guid(r.ReadBytes(16)), Address = address, Account = account };
                Guid to = new Guid(r.ReadBytes(16)), token = new Guid(r.ReadBytes(16));
                int lane = r.ReadByte(), seq = r.ReadInt32();
                Guid id = new Guid(r.ReadBytes(16));
                if (from.Id == Guid.Empty || token == Guid.Empty || peers.ContainsKey(from.Id) || lane >= Lanes.Count || op > Op.Withdraw) return;
                if (op != Op.Cargo && size > Header + 200) return;
                if (op == Op.Search && to == Guid.Empty)
                {
                    foreach (var local in peers.Values)
                        if (local.Kind == kind) local.Handle(from, op, token, lane, seq, id, Array.Empty<byte>(), now);
                }
                else if (peers.TryGetValue(to, out var target) && target.Kind == kind && lane < target.ChannelCount)
                {
                    // Drop unsolicited payloads before allocating a copy of the message body.
                    if (op >= Op.Offer && !target.InSession(from, token)) return;
                    target.Handle(from, op, token, lane, seq, id, r.ReadBytes(size - Header), now);
                }
            }
        }
    }

    internal sealed class Peer
    {
        readonly Hub hub;
        readonly IPorts ports;
        readonly byte[] label;
        public readonly DeviceKind Kind;
        internal int ChannelCount => Kind == DeviceKind.Teleporter ? 1 : Lanes.Count;
        public readonly Guid Id;
        public string Short => Id.ToString("N").Substring(0, 6);
        public readonly Journal Book;
        public readonly List<Device> Found = new List<Device>();
        public Device Partner { get; private set; }
        public Device Incoming { get; private set; }
        public Device Dialing { get; private set; }
        public Channel[] Pipes { get; private set; }
        public string Notice = L.SearchHint;
        public string Address => hub.Address;
        public string Error => OnSteam ? hub.Steam?.Error : hub.Error;
        public bool OnSteam { get; private set; }
        public bool AllFriends { get; private set; }
        public string SteamStatus => hub.Steam?.Status ?? L.Offline;
        public string Route(Device d) => d.Steam ? hub.Steam.Route(d.Account) : d.Address.ToString();
        public Device SelectedFriend { get; private set; }
        Guid search, invite, session, accepted, closedInvite;
        Device destination;
        double lastSeen, pulse, nextInvite, nextSearch, stopSearch, nextAdvert;
        bool Idle => Partner == null && Dialing == null && Incoming == null;

        public Peer(Hub hub, Guid id, string name, IPorts io, Journal saved, DeviceKind kind = DeviceKind.Link)
        {
            this.hub = hub;
            Kind = kind;
            Id = id;
            label = Encoding.UTF8.GetBytes(name.Substring(0, Math.Min(name.Length, 22)));
            ports = io;
            Book = saved;
            OnSteam = saved.Busy && saved.OwnerAccount != 0;
            hub.Register(this);
        }

        internal bool InSession(Device d, Guid token) => Partner != null && session == token && Partner.Matches(d);
        bool Allowed(Device d) => !Book.Busy || (Book.Owner == d.Id && Book.OwnerAccount == d.Account);

        public void Friends(bool all = false)
        {
            if (!Idle) return;
            search = Guid.Empty;
            SelectedFriend = null;
            OnSteam = true;
            AllFriends = all;
            Found.Clear();
            hub.Steam?.ListFriends(Found, all);
            if (Book.Busy) Found.RemoveAll(f => f.Account != Book.OwnerAccount);
            Notice = (all ? L.All : L.InGame) + " (" + Found.Count + ")";
            if (Book.Busy) Notice = Book.OwnerAccount == 0 ? L.ResumeLan : L.ResumeSteam;
        }

        public void Search(double now, IPEndPoint ip = null) => BeginSearch(now, new Device { Address = ip });

        public void FindFriend(Device friend, double now)
        {
            if (!friend.Steam || friend.Id != Guid.Empty || !Found.Contains(friend)) return;
            BeginSearch(now, friend);
        }

        void BeginSearch(double now, Device to)
        {
            if (!Idle) return;
            Found.Clear();
            OnSteam = to.Steam;
            SelectedFriend = OnSteam ? to : null;
            destination = to;
            search = Guid.NewGuid();
            stopSearch = now + (OnSteam ? 18 : 3);
            nextSearch = now + 1;
            hub.Send(this, to, Op.Search, search);
            Notice = L.Searching;
        }

        public void Connect(Device to, double now)
        {
            if (!Idle || to == null || to.Id == Guid.Empty || !Found.Contains(to) || !Allowed(to)) return;
            Dialing = to;
            Dialing.Until = now + 30;
            invite = Guid.NewGuid();
            search = Guid.Empty;
            nextInvite = now;
            Notice = L.Sent;
        }

        public void Accept(double now)
        {
            if (Incoming == null || Incoming.Until <= now || !Allowed(Incoming)) return;
            accepted = invite;
            Start(Incoming, Guid.NewGuid(), now);
            hub.Send(this, Partner, Op.Accept, accepted, id: session);
        }

        public void Disconnect(string reason = null)
        {
            if (Incoming != null || accepted != Guid.Empty) closedInvite = invite;
            if (Partner != null) hub.Send(this, Partner, Op.Bye, session);
            if (Incoming != null) hub.Send(this, Incoming, Op.Reject, invite);
            if (Dialing != null) hub.Send(this, Dialing, Op.Reject, invite);
            Partner = Incoming = Dialing = SelectedFriend = null;
            Pipes = null;
            search = session = invite = accepted = Guid.Empty;
            Found.Clear();
            Notice = reason ?? L.Disconnected;
        }

        void Start(Device other, Guid token, double now)
        {
            Partner = other;
            Incoming = Dialing = null;
            search = Guid.Empty;
            session = token;
            lastSeen = pulse = now;
            Pipes = new Channel[ChannelCount];
            for (int i = 0; i < Pipes.Length; i++)
            {
                int lane = i;
                Pipes[i] = new Channel(i, Book, other.Id, ports, (op, seq, id, data) =>
                    hub.Send(this, Partner, op, session, lane, seq, id, data), other.Account);
            }
            Found.Clear();
            Notice = L.Connected;
        }

        string Name(Device d, byte[] body)
        {
            if (d.Steam) return hub.Steam.Name(d.Account);
            var s = new StringBuilder();
            foreach (char c in Encoding.UTF8.GetString(body))
                if (s.Length < 22 && (char.IsLetterOrDigit(c) || c == '-' || c == '_')) s.Append(c);
            return s.Length == 0 ? L.Device : s.ToString();
        }

        internal void Handle(Device from, Op op, Guid token, int lane, int seq, Guid id, byte[] body, double now)
        {
            if (op == Op.Search)
            {
                if (Idle && Allowed(from) && now >= nextAdvert)
                {
                    nextAdvert = now + .12;
                    hub.Send(this, from, Op.Advertise, token, body: from.Steam ? null : label);
                }
                return;
            }
            if (Partner != null)
            {
                if (!Partner.Matches(from)) return;
                if (op == Op.Invite && token == accepted) { hub.Send(this, Partner, Op.Accept, token, id: session); return; }
                if (session != token) return;
                lastSeen = now;
                if (op == Op.Bye) { Disconnect(L.PeerLeft); return; }
                if (op >= Op.Offer) Pipes[lane].Receive(op, seq, id, body, now);
                return;
            }
            if (op == Op.Advertise && token == search && now <= stopSearch && Allowed(from) &&
                destination.Account == from.Account && (destination.Address == null || destination.Address.Equals(from.Address)))
            {
                if (Found.Count < 64 && !Found.Exists(d => d.Matches(from)))
                {
                    from.Label = Name(from, body);
                    Found.Add(from);
                }
                Notice = (Kind == DeviceKind.Teleporter ? L.FoundGates : L.Found) + " (" + Found.Count + ")";
                if (OnSteam) stopSearch = Math.Min(stopSearch, now + 2);
            }
            if (op == Op.Invite)
            {
                if (Incoming != null && Incoming.Matches(from) && token == invite) return;
                if (token == closedInvite || !Idle || !Allowed(from))
                {
                    hub.Send(this, from, Op.Reject, token);
                    return;
                }
                Incoming = from;
                Found.Clear();
                OnSteam = from.Steam;
                Incoming.Label = Name(from, body);
                Incoming.Until = now + 30;
                invite = token;
                search = Guid.Empty;
                Notice = L.Incoming;
            }
            if (invite != token) return;
            var pending = Dialing ?? Incoming;
            if (pending == null || !pending.Matches(from)) return;
            if (op == Op.Accept && Dialing != null && id != Guid.Empty) Start(Dialing, id, now);
            else if (op == Op.Reject) Disconnect(L.Cancelled);
        }

        internal void Tick(double now)
        {
            if (Partner != null)
            {
                if (now - lastSeen > (OnSteam ? 20 : 10)) { Disconnect(L.Timeout); return; }
                if (now >= pulse) { hub.Send(this, Partner, Op.Pulse, session); pulse = now + 1; }
            }
            else if (Dialing != null)
            {
                if (now >= Dialing.Until) { Disconnect(L.Expired); return; }
                if (now >= nextInvite)
                {
                    nextInvite = now + (OnSteam ? 5 : 1);
                    hub.Send(this, Dialing, Op.Invite, invite, body: OnSteam ? null : label);
                }
            }
            else if (Incoming != null && now >= Incoming.Until) Disconnect(L.Expired);
            else if (search != Guid.Empty && now >= nextSearch)
            {
                if (now >= stopSearch)
                {
                    search = Guid.Empty;
                    if (Found.Count == 0) Notice = Kind == DeviceKind.Teleporter ? L.NoGates : L.NotFound;
                }
                else { nextSearch = now + 1; hub.Send(this, destination, Op.Search, search); }
            }
        }
    }
}
