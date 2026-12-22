using System;
using System.IO;
using System.Collections.Generic;

namespace InterdimensionalLink
{
    internal static class Lanes
    {
        public const int Power = 3, Count = 4;
        public const string Electricity = "J";
        public const float Watts = 1000f, MaxJoules = Watts * .2f;

        public static bool ValidPower(byte[] data) =>
            data != null && data.Length == sizeof(float) &&
            BitConverter.ToSingle(data, 0) > 0 && BitConverter.ToSingle(data, 0) <= MaxJoules;
    }

    // Network callbacks only stage messages. Ports are touched exclusively by the simulation.
    internal interface IPorts
    {
        string Peek(int lane);
        bool CanDeliver(int lane, string item);
        byte[] Take(int lane, string item);
        bool Deliver(int lane, string item, byte[] data);
    }

    internal enum Op : byte { Search, Advertise, Invite, Accept, Reject, Bye, Pulse, Offer, Ready, Cargo, Receipt, Blocked, Withdraw }

    internal sealed class Parcel
    {
        public Guid Id;
        public string Item;
        public byte[] Data;
    }

    internal sealed class Journal
    {
        public readonly Parcel[] Pending = new Parcel[Lanes.Count];
        public readonly Dictionary<System.Tuple<Guid, ulong>, Guid[]> Last = new Dictionary<System.Tuple<Guid, ulong>, Guid[]>();
        public Guid Owner;
        public ulong OwnerAccount; // 0 identifies the original LAN transport.
        public bool Busy => Array.Exists(Pending, p => p != null);

        public byte[] Save()
        {
            using (var stream = new MemoryStream())
            using (var w = new BinaryWriter(stream))
            {
                w.Write((byte)3);
                w.Write(OwnerAccount);
                w.Write(Owner.ToByteArray());
                foreach (var x in Pending)
                {
                    w.Write(x != null);
                    if (x == null) continue;
                    w.Write(x.Id.ToByteArray());
                    w.Write(x.Item);
                    w.Write(x.Data.Length);
                    w.Write(x.Data);
                }
                w.Write(Last.Count);
                foreach (var kv in Last)
                {
                    w.Write(kv.Key.Item1.ToByteArray());
                    w.Write(kv.Key.Item2);
                    foreach (var id in kv.Value) w.Write(id.ToByteArray());
                }
                return stream.ToArray();
            }
        }

        public static Journal Restore(byte[] data)
        {
            var j = new Journal();
            if (data == null || data.Length == 0) return j;
            using (var r = new BinaryReader(new MemoryStream(data)))
            {
                byte version = r.ReadByte();
                if (version < 1 || version > 3) throw new InvalidDataException("Unknown cargo journal");
                int lanes = version < 3 ? 3 : Lanes.Count;
                if (version >= 2) j.OwnerAccount = r.ReadUInt64();
                j.Owner = new Guid(r.ReadBytes(16));
                for (int i = 0; i < lanes; i++)
                {
                    if (!r.ReadBoolean()) continue;
                    Guid id = new Guid(r.ReadBytes(16));
                    string item = r.ReadString();
                    int n = r.ReadInt32();
                    if (n <= 0 || n > Channel.Limit) throw new InvalidDataException();
                    j.Pending[i] = new Parcel { Id = id, Item = item, Data = r.ReadBytes(n) };
                    if (j.Pending[i].Data.Length != n) throw new EndOfStreamException();
                }
                int count = r.ReadInt32();
                for (int i = 0; i < count; i++)
                {
                    var key = Tuple.Create(new Guid(r.ReadBytes(16)), version >= 2 ? r.ReadUInt64() : 0UL);
                    Guid[] ids = j.Last[key] = new Guid[Lanes.Count];
                    for (int k = 0; k < lanes; k++) ids[k] = new Guid(r.ReadBytes(16));
                }
                return j;
            }
        }
    }

    // Each direction has one in-flight parcel per conduit. Session sequence numbers reject
    // stale datagrams. The persistent parcel ID survives lost receipts, re-pairing and saving.
    internal sealed class Channel
    {
        internal const int Chunk = 1000, Limit = 128000;
        const double PowerGrantSeconds = .5;
        readonly int lane;
        readonly Journal book;
        readonly Guid peer;
        readonly ulong account;
        // Steam handles reliable fragmentation itself. UDP datagrams must stay below the MTU.
        int PartSize => account == 0 ? Chunk : Limit;
        readonly IPorts ports;
        readonly System.Action<Op, int, Guid, byte[]> send;
        readonly Guid[] delivered;
        int tx, rx, sentDecision, lastDecision;
        Parcel outgoing, incoming;
        bool granted, reserved, waitingReceipt, powerOffered;
        int fragments, received;
        bool[] seen;
        double retry, answer, grantTime;
        public string Sending = L.Standby, Receiving = L.Standby;
        public double LastFlow { get; private set; } = -10;

        public Channel(int index, Journal state, Guid remote, IPorts io, System.Action<Op, int, Guid, byte[]> emit, ulong steamAccount = 0)
        {
            lane = index;
            book = state;
            peer = remote;
            ports = io;
            send = emit;
            account = steamAccount;
            var key = Tuple.Create(remote, account);
            if (!book.Last.TryGetValue(key, out delivered))
                book.Last.Add(key, delivered = new Guid[Lanes.Count]);
        }

        // A power offer only asks for permission. The circuit simulation commits
        // the actual joules it supplied, including partial ticks during brownouts.
        internal bool CanDrawPower(double now) => lane == Lanes.Power && granted &&
            outgoing != null && outgoing.Data == null && now - grantTime <= PowerGrantSeconds;

        internal void CommitPower(float joules)
        {
            if (lane != Lanes.Power || !granted || outgoing == null || outgoing.Data != null || !(joules > 0)) return;
            Commit(BitConverter.GetBytes(Math.Min(joules, Lanes.MaxJoules)));
            retry = 0;
        }

        void Commit(byte[] data)
        {
            outgoing.Data = data;
            book.Owner = peer;
            book.OwnerAccount = account;
            book.Pending[lane] = outgoing;
        }

        void Respond(Op op)
        {
            // A delayed UDP Ready must not reopen a grant revoked after unplugging.
            powerOffered = lane == Lanes.Power && op == Op.Ready;
            send(op, rx, incoming.Id, lane == Lanes.Power ? BitConverter.GetBytes(++sentDecision) : null);
        }

        public void Receive(Op op, int seq, Guid id, byte[] body, double now)
        {
            if (seq <= 0 || id == Guid.Empty) return;
            if (op == Op.Ready || op == Op.Receipt || op == Op.Blocked)
            {
                if (outgoing == null || tx != seq || outgoing.Id != id) return;
                if (lane == Lanes.Power && op != Op.Receipt)
                {
                    if (body == null || body.Length != sizeof(int)) return;
                    int decision = BitConverter.ToInt32(body, 0);
                    if (decision <= lastDecision) return;
                    lastDecision = decision;
                }
                if (op == Op.Receipt && book.Pending[lane] != null)
                {
                    book.Pending[lane] = outgoing = null;
                    waitingReceipt = false;
                    retry = 0;
                    if (!book.Busy) { book.Owner = Guid.Empty; book.OwnerAccount = 0; }
                    LastFlow = now;
                    Sending = L.Delivered;
                }
                else if (op == Op.Ready)
                {
                    grantTime = now;
                    if (waitingReceipt) return;
                    if (!granted) retry = 0;
                    granted = true;
                }
                else if (op == Op.Blocked)
                {
                    Sending = lane == Lanes.Power ? L.NoDemand : L.PeerBlocked;
                    if (outgoing.Data == null) granted = false;
                }
                return;
            }
            if (seq < rx) return;
            if (op == Op.Withdraw)
            {
                // A cancellation can overtake its offer on UDP. Keep the sequence
                // number so a late offer cannot reserve the destination again.
                if (seq == rx && (incoming?.Id != id || incoming.Data != null)) return;
                rx = seq;
                incoming = null;
                reserved = powerOffered = false;
                Receiving = L.Standby;
                return;
            }
            if (delivered[lane] == id && (op == Op.Offer || op == Op.Cargo))
            {
                if (seq >= rx && now >= answer)
                {
                    rx = seq;
                    send(Op.Receipt, seq, id, null);
                    answer = now + .04;
                }
                return;
            }
            if (op == Op.Offer && seq > rx && body.Length > 0 && body.Length <= 200)
            {
                rx = seq;
                incoming = new Parcel { Id = id, Item = System.Text.Encoding.UTF8.GetString(body) };
                received = fragments = 0;
                reserved = powerOffered = false;
                answer = 0;
                return;
            }
            if (incoming == null || seq != rx || id != incoming.Id) return;
            if (op == Op.Offer) { answer = 0; return; }
            if (!reserved || op != Op.Cargo || body.Length < 6) return;
            int size = BitConverter.ToInt32(body, 0);
            if (lane == Lanes.Power && size != sizeof(float)) return;
            int part = body[4];
            int offset = part * PartSize;
            if (size < 1 || size > Limit || offset >= size || body.Length != 5 + Math.Min(size - offset, PartSize)) return;
            if (incoming.Data == null)
            {
                incoming.Data = new byte[size];
                fragments = (size + PartSize - 1) / PartSize;
                seen = new bool[fragments];
            }
            if (incoming.Data.Length != size || seen[part]) return;
            Buffer.BlockCopy(body, 5, incoming.Data, offset, body.Length - 5);
            seen[part] = true;
            if (++received == fragments) answer = 0;
        }

        public void Simulate(double now, bool enabled)
        {
            // Revoke on the first simulation tick after losing the load. Still
            // accept an already-paid packet into staging until the wire returns.
            if (powerOffered && incoming != null && now < answer &&
                (!enabled || !ports.CanDeliver(lane, incoming.Item))) answer = 0;
            if (incoming != null && now >= answer)
            {
                answer = now + .25;
                if (!enabled || !ports.CanDeliver(lane, incoming.Item))
                {
                    Receiving = L.OutletBlocked;
                    Respond(Op.Blocked);
                }
                else if (received > 0 && received == fragments)
                {
                    if (ports.Deliver(lane, incoming.Item, incoming.Data))
                    {
                        Guid id = delivered[lane] = incoming.Id;
                        incoming = null;
                        powerOffered = false;
                        LastFlow = now;
                        Receiving = L.Received;
                        send(Op.Receipt, rx, id, null);
                    }
                    else
                    {
                        Receiving = L.InvalidCargo;
                        Respond(Op.Blocked);
                    }
                }
                else
                {
                    reserved = true;
                    Receiving = L.Receiving;
                    Respond(Op.Ready);
                }
            }
            if (!enabled || now < retry) return;
            if (outgoing != null && outgoing.Data == null)
            {
                // The pipe may have changed while waiting, or the sender may have paused.
                if (ports.Peek(lane) != outgoing.Item)
                {
                    send(Op.Withdraw, tx, outgoing.Id, null);
                    outgoing = null;
                }
                if (now - grantTime > (lane == Lanes.Power ? PowerGrantSeconds : account == 0 ? .6 : 2.0)) granted = false;
            }
            if (outgoing == null)
            {
                outgoing = book.Pending[lane];
                if (outgoing == null)
                {
                    string item = ports.Peek(lane);
                    if (item == null) { Sending = L.WaitInput; return; }
                    outgoing = new Parcel { Id = Guid.NewGuid(), Item = item };
                }
                tx++;
                granted = false;
                Sending = L.Checking;
            }
            retry = now + .20;
            if (!granted)
            {
                waitingReceipt = false;
                send(Op.Offer, tx, outgoing.Id, System.Text.Encoding.UTF8.GetBytes(outgoing.Item));
                return;
            }
            if (outgoing.Data == null)
            {
                if (lane == Lanes.Power) { Sending = L.WaitPower; return; }
                var data = ports.Take(lane, outgoing.Item);
                if (data == null)
                {
                    send(Op.Withdraw, tx, outgoing.Id, null);
                    outgoing = null;
                    Sending = L.Changed;
                    return;
                }
                Commit(data);
            }
            byte[] bytes = outgoing.Data;
            Sending = L.InTransit;
            // Probe for a receipt before retrying a large reliable message. If the output
            // became blocked the receiver retains its copy and won't issue another Ready.
            if (account != 0) { waitingReceipt = true; granted = false; retry = now + 3; }
            for (int pos = 0; pos < bytes.Length; pos += PartSize)
            {
                int len = Math.Min(PartSize, bytes.Length - pos);
                var body = new byte[len + 5];
                Buffer.BlockCopy(BitConverter.GetBytes(bytes.Length), 0, body, 0, 4);
                body[4] = (byte)(pos / PartSize);
                Buffer.BlockCopy(bytes, pos, body, 5, len);
                send(Op.Cargo, tx, outgoing.Id, body);
            }
        }
    }
}

