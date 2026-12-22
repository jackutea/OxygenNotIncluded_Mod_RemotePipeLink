using System;
using System.Net;
using System.Collections.Generic;
using System.Threading;

namespace InterdimensionalLink
{
    internal class Transport
    {
        class Port : IPorts
        {
            public readonly bool[] Free = { true, true, true, true };
            public readonly byte[][] Input = new byte[Lanes.Count][];
            public readonly List<byte[]>[] Received = { new List<byte[]>(), new List<byte[]>(), new List<byte[]>(), new List<byte[]>() };
            static string Item(int lane) => lane == Lanes.Power ? Lanes.Electricity : "item" + lane;
            public string Peek(int lane) => Input[lane] == null ? null : Item(lane);
            public bool CanDeliver(int lane, string name) => Free[lane] && name == Item(lane);
            public byte[] Take(int lane, string item)
            {
                if (lane == Lanes.Power) throw new Exception("Power must come from the circuit");
                byte[] b = Input[lane];
                Input[lane] = null;
                return b;
            }
            public bool Deliver(int lane, string item, byte[] data)
            {
                if (!CanDeliver(lane, item)) return false;
                if (lane == Lanes.Power && !Lanes.ValidPower(data)) return false;
                Received[lane].Add(data);
                Free[lane] = false;
                return true;
            }
        }

        static void PowerCases(ulong account)
        {
            const int p = Lanes.Power;
            var a = new Port();
            var b = new Port();
            var src = new Journal();
            var dst = new Journal();
            Guid x = Guid.NewGuid(), y = Guid.NewGuid();
            double t = 1;
            Channel left = null, right = null;
            System.Action stale = null;
            bool loseReceipt = true;
            System.Action pair = () =>
            {
                left = new Channel(p, src, y, a, (op, seq, id, data) => right.Receive(op, seq, id, data, t), account);
                right = new Channel(p, dst, x, b, (op, seq, id, data) =>
                {
                    if (op == Op.Receipt && loseReceipt) return;
                    if (op == Op.Ready) stale = () => left.Receive(op, seq, id, data, t);
                    left.Receive(op, seq, id, data, t);
                }, account);
            };
            pair();
            a.Input[p] = new byte[0];
            b.Free[p] = false;
            left.Simulate(t, true);
            right.Simulate(t, true);
            Assert(!left.CanDrawPower(t) && !src.Busy, "unwired receiver draws zero");
            b.Free[p] = true;
            t += .3;
            right.Simulate(t, true);
            Assert(left.CanDrawPower(t) && !left.CanDrawPower(t + 1), "power grant is time limited");
            b.Free[p] = false;
            t += .033;
            right.Simulate(t, true);
            stale();
            Assert(!left.CanDrawPower(t), "unplug revokes even reordered permission");
            b.Free[p] = true;
            t += .3;
            right.Simulate(t, true);
            left.Simulate(t, true);
            left.CommitPower(0);
            Assert(!src.Busy && left.CanDrawPower(t), "zero supply creates no parcel");
            left.CommitPower(37.5f);
            Assert(!left.CanDrawPower(t) && src.Busy, "only one power tick can be outstanding");
            left.Simulate(t, true);
            b.Free[p] = false;
            right.Simulate(t, true);
            Assert(src.Busy && !left.CanDrawPower(t) && b.Received[p].Count == 0, "unplug in flight retains paid energy");
            b.Free[p] = true;
            t += .3;
            right.Simulate(t, true);
            Assert(b.Received[p].Count == 1 && BitConverter.ToSingle(b.Received[p][0], 0) == 37.5f,
                "only actual partial supply arrives");
            src = Journal.Restore(src.Save());
            dst = Journal.Restore(dst.Save());
            Assert(src.Busy && src.Owner == y && src.OwnerAccount == account, "pending power retains destination");
            loseReceipt = false;
            pair();
            t += 1;
            left.Simulate(t, true);
            Assert(!src.Busy && b.Received[p].Count == 1, "lost power receipt survives reload without duplicate");
            b.Input[p] = new byte[0];
            right.Simulate(t, true);
            left.Simulate(t, true);
            Assert(right.CanDrawPower(t), "reverse power is independent");
            right.CommitPower(Lanes.MaxJoules);
            right.Simulate(t, true);
            left.Simulate(t, true);
            Assert(!dst.Busy && a.Received[p].Count == 1, "reverse power acknowledged");
        }
        static int passed;
        static void Assert(bool ok, string msg)
        {
            if (!ok) throw new Exception(msg);
            Console.WriteLine("OK " + msg);
            passed++;
        }

        static void BlockAfterGrant()
        {
            var a = new Port();
            var b = new Port();
            var src = new Journal();
            var dst = new Journal();
            var x = Guid.NewGuid();
            var y = Guid.NewGuid();
            double t = 1;
            Channel left = null, right = null;
            left = new Channel(0, src, y, a, (op, seq, id, body) => right.Receive(op, seq, id, body, t));
            right = new Channel(0, dst, x, b, (op, seq, id, body) => left.Receive(op, seq, id, body, t));
            a.Input[0] = new byte[]{1,2,3};
            left.Simulate(t,true);
            right.Simulate(t,true);
            t+=2;
            left.Simulate(t,true);
            Assert(a.Input[0] != null, "stale permission after pause does not withdraw");
            right.Simulate(t,true);
            left.Simulate(t,true);
            b.Free[0] = false;
            right.Simulate(t,true);
            Assert(src.Busy && b.Received[0].Count == 0, "output blocked while packet in flight");
            a.Input[0] = new byte[]{4};
            t+=1;
            left.Simulate(t,true);
            right.Simulate(t,true);
            Assert(a.Input[0] != null, "no second withdrawal while waiting");
            b.Free[0] = true;
            t+=1;
            right.Simulate(t,true);
            Assert(!src.Busy && b.Received[0].Count == 1, "in-flight packet commits exactly once after unblocking");
        }

        static void LossAndRejoin()
        {
            var a = new Port();
            var b = new Port();
            var src = new Journal();
            var dst = new Journal();
            Guid x = Guid.NewGuid(), y = Guid.NewGuid();
            var bytes = new byte[17642];
            new Random(1).NextBytes(bytes);
            a.Input[2] = bytes;
            double t = 1;
            Channel left = null, right = null;
            var queue = new List<System.Action>();
            bool drop = true, receipt = false;
            left = new Channel(2, src, y, a, (op, seq, id, body) =>
            {
                if (op == Op.Cargo && body[4] == 4 && drop) { drop = false; return; }
                queue.Add(() => right.Receive(op, seq, id, body, t));
            });
            right = new Channel(2, dst, x, b, (op, seq, id, body) =>
            {
                if (op == Op.Receipt) { receipt = true; return; }
                queue.Add(() => left.Receive(op, seq, id, body, t));
            });
            for (int i=0;i<65;i++)
            {
                t+=.05;
                left.Simulate(t,true);
                right.Simulate(t,true);
                queue.Reverse();
                foreach (var f in queue) { f(); f(); }
                queue.Clear();
            }
            Assert(!drop && receipt && b.Received[2].Count == 1 && src.Busy, "loss, reorder, duplicate, lost receipt");
            Assert(Convert.ToBase64String(b.Received[2][0]) == Convert.ToBase64String(bytes), "fragment reconstruction");
            src = Journal.Restore(src.Save());
            dst = Journal.Restore(dst.Save());
            Assert(src.Owner == y && src.Pending[2] != null, "pending destination persisted");
            left = new Channel(2, src, y, a, (op, seq, id, body) => right.Receive(op, seq, id, body, t));
            right = new Channel(2, dst, x, b, (op, seq, id, body) => left.Receive(op, seq, id, body, t));
            t+=1;
            left.Simulate(t,true);
            Assert(!src.Busy && b.Received[2].Count == 1, "saved receipt replay, no duplicate");
        }

        // Simulate authenticated accounts on two separate machines, independently of
        // the native Steam loopback smoke test. Exercise account isolation and recovery.
        sealed class TestSteam : ISteamTransport
        {
            internal readonly ulong Id;
            internal TestSteam Other;
            internal bool LoseReceipt, Offline;
            internal readonly Queue<byte[]> Inbox = new Queue<byte[]>();
            internal int Largest, Sent;
            public string Status => "test";
            public string Error => Offline ? "offline" : null;
            public string Name(ulong id) => "Steam" + id;
            public string Route(ulong id) => "test";
            public TestSteam(ulong id) { Id=id; }
            public void ListFriends(List<Device> results, bool all)
            {
                if (!Offline) results.Add(new Device { Account=Other.Id, Label=Name(Other.Id) });
            }
            public void Send(ulong id, byte[] data, int size, bool open)
            {
                if (id != Other.Id || Offline) return;
                Sent++;
                Largest = Math.Max(size,Largest);
                if ((Op)data[8] == Op.Receipt && LoseReceipt) return;
                var copy = new byte[size];
                Buffer.BlockCopy(data, 0, copy, 0, size);
                Other.Inbox.Enqueue(copy);
            }
            public void Pump(double t, System.Action<ulong,byte[],int> deliver)
            {
                while (Inbox.Count != 0)
                {
                    var b=Inbox.Dequeue();
                    if (!Offline) deliver(Other.Id,b,b.Length);
                }
            }
            public void Dispose() {}
        }

        static void SteamCases()
        {
            var first = new TestSteam(101);
            var second = new TestSteam(202);
            first.Other=second;
            second.Other=first;
            using (var a=new Hub(1,48533,first))
            using (var b=new Hub(1,48534,second))
            {
                var input=new Port();
                var output=new Port();
                var src=new Peer(a,Guid.NewGuid(),"PRIVATE-PC",input,new Journal());
                var dst=new Peer(b,Guid.NewGuid(),"OTHER-PC",output,new Journal());
                var other=new Peer(b,Guid.NewGuid(),"OTHER-PC",new Port(),new Journal());
                double t=1;
                System.Action<int> run=steps=>
                {
                    for(int n=0;n<steps;n++)
                    {
                        t+=.05;
                        a.Pump(t);
                        b.Pump(t);
                        foreach(var p in new[]{src,dst})
                            if(p.Pipes!=null) foreach(var pipe in p.Pipes) pipe.Simulate(t,true);
                    }
                };
                first.Offline=true;
                src.Friends();
                Assert(src.Error=="offline" && src.Found.Count==0,"Steam offline visible");
                src.Search(t,Lan.Parse("127.0.0.1:48534"));
                run(10);
                Assert(src.Found.Count==2 && !src.OnSteam && src.Error==null,"Steam offline does not break UDP");
                first.Offline=false;
                src.Friends();
                Assert(src.Found.Count==1 && first.Sent==0,"listing sends no invitations or probes");
                src.FindFriend(src.Found[0],t);
                run(6);
                Assert(src.Found.Count==2 && src.Found.TrueForAll(d=>d.Account==202 && d.Address==null && d.Label=="Steam202"),"Steam account discovery of two buildings, no LAN name");
                src.Connect(src.Found.Find(d=>d.Id==dst.Id),t);
                run(4);
                Assert(dst.Incoming!=null && dst.Incoming.Account==101 && dst.Incoming.Label=="Steam101" && other.Incoming==null && src.Pipes==null,"request for selected building only");
                dst.Accept(t);
                run(4);
                Assert(src.Partner!=null && dst.Partner!=null && src.Partner.Steam,"Steam paired");
                input.Input[Lanes.Power] = new byte[0];
                output.Free[Lanes.Power] = false;
                run(12);
                Assert(!src.Pipes[Lanes.Power].CanDrawPower(t), "Steam unwired output refuses power");
                output.Free[Lanes.Power] = true;
                run(8);
                Assert(src.Pipes[Lanes.Power].CanDrawPower(t), "Steam grants power after wiring");
                src.Pipes[Lanes.Power].CommitPower(75);
                input.Input[Lanes.Power] = null;
                run(10);
                Assert(output.Received[Lanes.Power].Count == 1 && !src.Book.Busy, "Steam power signed for once");
                var lanPeer=new Peer(a,Guid.NewGuid(),"LanOnly",new Port(),new Journal());
                lanPeer.Search(t,Lan.Parse("127.0.0.1:48534"));
                run(6);
                Assert(lanPeer.Found.Count==1 && lanPeer.Found[0].Id==other.Id && !lanPeer.Found[0].Steam,
                    "LAN does not list busy Steam building");
                lanPeer.Connect(lanPeer.Found[0],t);
                run(4);
                other.Accept(t);
                run(4);
                Assert(lanPeer.Partner!=null && !lanPeer.Partner.Steam && src.Partner!=null && src.Partner.Steam,
                    "concurrent LAN and Steam pairs share the game");
                lanPeer.Disconnect();
                run(4);
                Assert(other.Partner==null && dst.Partner!=null, "LAN disconnect leaves Steam session active");
                output.Free[0]=false;
                input.Input[0]=new byte[]{1};
                input.Input[1]=new byte[]{2};
                var bytes=new byte[Channel.Limit];
                new Random(42).NextBytes(bytes);
                input.Input[2]=bytes;
                output.Input[0]=new byte[]{7};
                second.LoseReceipt=true;
                run(30);
                Assert(output.Received[0].Count==0 && input.Input[0]!=null && input.Received[0].Count==1 && output.Received[1].Count==1,"Steam independent lanes, reverse, backpressure");
                Assert(first.Largest==Hub.MaxMessage && output.Received[2].Count==1 && Convert.ToBase64String(output.Received[2][0])==Convert.ToBase64String(bytes),"Steam single 128000-byte payload");
                Assert(src.Book.Busy && src.Book.OwnerAccount==202,"missing receipt holds Steam account lock");
                var restored=Journal.Restore(src.Book.Save());
                Assert(restored.Owner==dst.Id && restored.OwnerAccount==202 && restored.Pending[2].Data.Length==Channel.Limit,"Steam owner survives save");
                src.Disconnect();
                run(4);
                var token=Guid.NewGuid();
                src.Handle(new Device{Id=dst.Id,Address=Lan.Parse("127.0.0.1")},Op.Invite,token,0,0,Guid.Empty,new byte[0],t);
                src.Handle(new Device{Id=dst.Id,Account=303},Op.Invite,token,0,0,Guid.Empty,new byte[0],t);
                Assert(src.Incoming==null && src.Book.Busy,"LAN and wrong Steam account cannot claim a copied building ID");
                second.LoseReceipt=false;
                src.Friends();
                src.FindFriend(src.Found[0],t);
                run(5);
                Assert(src.Found.Count==1 && src.Found[0].Id==dst.Id,"only original recipient can resume");
                src.Connect(src.Found[0],t);
                run(4);
                dst.Accept(t);
                output.Free[0]=true;
                run(32);
                Assert(!src.Book.Busy && src.Book.OwnerAccount==0 && output.Received[0].Count==1 && output.Received[1].Count==1 && output.Received[2].Count==1,"Steam replay, no duplicate deliveries");
                second.Offline=true;
                run(430);
                Assert(src.Partner==null,"Steam timeout frees building");
            }
        }

        static void TeleporterCases(bool steam)
        {
            var first = new TestSteam(101);
            var second = new TestSteam(202);
            first.Other = second;
            second.Other = first;
            using (var a = new Hub(1,48533,first))
            using (var b = new Hub(1,48534,second))
            {
                var input = new Port();
                var output = new Port();
                var src = new Peer(a,Guid.NewGuid(),"A",input,new Journal(),DeviceKind.Teleporter);
                var dst = new Peer(b,Guid.NewGuid(),"B",output,new Journal(),DeviceKind.Teleporter);
                var link = new Peer(b,Guid.NewGuid(),"B",new Port(),new Journal());
                string mode = steam ? "Steam" : "UDP";
                double t = 1;
                System.Action<int, bool> run = (steps, receiving) =>
                {
                    for (int i = 0; i < steps; i++)
                    {
                        t += .05;
                        a.Pump(t);
                        b.Pump(t);
                        src.Pipes?[0].Simulate(t,true);
                        if (receiving) dst.Pipes?[0].Simulate(t,true);
                        if (!steam) Thread.Sleep(2);
                    }
                };
                System.Action pair = () =>
                {
                    if (steam) { src.Friends(); src.FindFriend(src.Found[0],t); }
                    else src.Search(t,Lan.Parse("127.0.0.1:48534"));
                    run(8,false);
                    Assert(src.Found.Count == 1 && src.Found[0].Id == dst.Id, mode+" only discovers teleporters");
                    var wrong = new Device { Id=link.Id, Address=src.Found[0].Address, Account=src.Found[0].Account };
                    a.Send(src,wrong,Op.Invite,Guid.NewGuid());
                    src.Connect(src.Found[0],t);
                    run(5,false);
                    Assert(link.Incoming == null && dst.Incoming != null,mode+" rejects direct cross-type invitation");
                    dst.Accept(t);
                    run(6,false);
                    Assert(src.Pipes.Length == 1 && dst.Pipes.Length == 1,mode+" single passenger channel");
                };
                pair();
                input.Input[0] = new byte[6800];
                input.Input[0][6799] = 7;
                run(10,false);
                Assert(input.Input[0] != null && !src.Book.Busy,mode+" paused destination keeps passenger at home");
                input.Input[0] = null;
                run(8,true);
                Assert(dst.Pipes[0].Receiving == L.Standby && output.Received[0].Count == 0,mode+" cancelled passenger releases receiver");
                input.Input[0] = new byte[6800];
                input.Input[0][6799] = 7;
                second.LoseReceipt = true;
                for (int i=0; i<40 && output.Received[0].Count==0; i++) run(1,true);
                Assert(output.Received[0].Count==1 && output.Received[0][0][6799]==7 && src.Book.Busy,mode+" passenger arrives before receipt");
                var saved = Journal.Restore(src.Book.Save());
                var receipts = Journal.Restore(dst.Book.Save());
                a.Remove(src);
                b.Remove(dst);
                src = new Peer(a,src.Id,"A",input,saved,DeviceKind.Teleporter);
                dst = new Peer(b,dst.Id,"B",output,receipts,DeviceKind.Teleporter);
                second.LoseReceipt = false;
                run(6,false);
                pair();
                run(20,true);
                Assert(!src.Book.Busy && output.Received[0].Count == 1,mode+" reloaded passenger signed for once");
                output.Input[0] = new byte[] { 5 };
                run(20,true);
                Assert(input.Received[0].Count==1 && !dst.Book.Busy,mode+" reverse passenger transport");
            }
        }

        static void LegacySave(byte version)
        {
            Guid owner=Guid.NewGuid(), item=Guid.NewGuid();
            using (var ms=new System.IO.MemoryStream())
            using (var w=new System.IO.BinaryWriter(ms))
            {
                w.Write(version);
                ulong account = version == 1 ? 0UL : 101UL;
                if (version == 2) w.Write(account);
                w.Write(owner.ToByteArray());
                w.Write(true);
                w.Write(item.ToByteArray());
                w.Write("water");
                w.Write(1);
                w.Write((byte)23);
                w.Write(false);
                w.Write(false);
                w.Write(1);
                w.Write(owner.ToByteArray());
                if (version == 2) w.Write(account);
                for(int i=0;i<3;i++) w.Write(item.ToByteArray());
                var book=Journal.Restore(ms.ToArray());
                var history = book.Last[Tuple.Create(owner,account)];
                Assert(book.Busy && book.Owner==owner && book.OwnerAccount==account && book.Pending[0].Id==item &&
                    history[2]==item && history[Lanes.Power]==Guid.Empty && book.Pending[Lanes.Power]==null,
                    "v"+version+" save with unacknowledged cargo and receipt history");
            }
        }

        static void Main(string[] args)
        {
            Assert(Lan.Parse("192.168.1.3").Port == Lan.Port && Lan.Parse("10.0.0.2:5001").Port == 5001, "manual address");
            Assert(Lan.Parse("1.0.1") == null && Lan.Parse("300.1.2.3") == null && Lan.Parse("10.0.0.1:65536") == null, "bad addresses");
            LossAndRejoin();
            BlockAfterGrant();
            LegacySave(1);
            LegacySave(2);
            PowerCases(0);
            PowerCases(101);
            Assert(!Lanes.ValidPower(new byte[1]) && !Lanes.ValidPower(BitConverter.GetBytes(float.NaN)) &&
                !Lanes.ValidPower(BitConverter.GetBytes(-1f)) && !Lanes.ValidPower(BitConverter.GetBytes(Lanes.MaxJoules + 1)),
                "invalid power packets rejected");
            L.SetLanguage("zh_klei");
            Assert(L.Power == "电力", "Klei locale suffix");
            L.SetLanguage("unknown");
            Assert(L.Power == "Power", "English fallback");
            SteamCases();
            TeleporterCases(false);
            TeleporterCases(true);
            using (var host = new Hub(1, 48533))
            using (var guest = new Hub(1, 48534))
            {
                if (host.Error != null || guest.Error != null) throw new Exception(host.Error + guest.Error);
                var a = new Port();
                var b = new Port();
                var src = new Peer(host, Guid.NewGuid(), "甲", a, new Journal());
                var dst = new Peer(guest, Guid.NewGuid(), "乙", b, new Journal());
                var other = new Peer(guest, Guid.NewGuid(), "乙", new Port(), new Journal());
                double t=1;
                System.Action<int> run = steps =>
                {
                    for (int i=0;i<steps;i++)
                    {
                        t+=.05;
                        host.Pump(t);
                        guest.Pump(t);
                        foreach (var p in new[]{src,dst})
                            if (p.Pipes != null) foreach (var ch in p.Pipes) ch.Simulate(t,true);
                        Thread.Sleep(2);
                    }
                };
                src.Search(t,new IPEndPoint(IPAddress.Loopback,48534));
                run(8);
                Assert(src.Found.Count==2,"real UDP discovery, two connectors on one device");
                src.Connect(src.Found.Find(d=>d.Id==other.Id),t);
                run(5);
                other.Disconnect();
                run(5);
                Assert(src.Dialing==null && other.Incoming==null && src.Partner==null,"rejection clears both invitations");
                src.Search(t,new IPEndPoint(IPAddress.Loopback,48534));
                run(5);
                src.Connect(src.Found.Find(d=>d.Id==dst.Id),t);
                run(4);
                Assert(dst.Incoming != null && src.Partner==null && dst.Partner==null, "requires acceptance");
                dst.Accept(t);
                run(4);
                Assert(src.Partner!=null && dst.Partner!=null && other.Partner==null, "pair by connector ID");
                b.Input[Lanes.Power] = new byte[0];
                run(8);
                Assert(dst.Pipes[Lanes.Power].CanDrawPower(t), "UDP reverse power permission");
                dst.Pipes[Lanes.Power].CommitPower(125);
                b.Input[Lanes.Power] = null;
                run(10);
                Assert(a.Received[Lanes.Power].Count == 1 && !dst.Book.Busy, "UDP power delivered and signed for");
                b.Free[0]=false;
                for(int i=0;i<3;i++) a.Input[i]=new byte[]{(byte)i,255};
                b.Input[0]=new byte[]{7};
                run(30);
                Assert(b.Received[0].Count==0 && a.Input[0]!=null && !src.Book.Busy,"blocked gas stays in pipe");
                Assert(b.Received[1].Count==1 && b.Received[2].Count==1 && a.Received[0].Count==1,"independent lanes and reverse flow");
                b.Free[0]=true;
                run(30);
                Assert(b.Received[0].Count==1 && a.Input[0]==null && !src.Book.Busy,"unblock and acknowledge");
                host.Pump(t+.01);
                host.Pump(t+12);
                Assert(src.Partner==null,"heartbeat timeout");
            }
            using (var sender = new Hub(1, 48533))
            using (var peer = new Hub(1, 48534))
            {
                var client = new Peer(sender,Guid.NewGuid(),"client",new Port(),new Journal());
                var server = new Peer(peer,Guid.NewGuid(),"server",new Port(),new Journal());
                var ticket=Guid.NewGuid();
                var reply=new Device {Id=client.Id, Address=new IPEndPoint(IPAddress.Loopback,48533)};
                var request=Guid.NewGuid();
                server.Handle(reply,Op.Invite,request,0,0,Guid.Empty,new byte[0],0);
                var first=server.Incoming;
                server.Handle(reply,Op.Invite,request,0,0,Guid.Empty,new byte[0],1);
                Assert(first != null && first == server.Incoming && first.Until == 30, "retry preserves one invitation and deadline");
                server.Disconnect();
                server.Handle(reply,Op.Invite,request,0,0,Guid.Empty,new byte[0],1);
                Assert(server.Incoming == null, "late retry cannot reopen a declined invitation");
                var again = new Device { Id = reply.Id, Address = reply.Address };
                server.Handle(again,Op.Invite,Guid.NewGuid(),0,0,Guid.Empty,new byte[0],1);
                Assert(server.Incoming != null && server.Incoming != first, "new invitation replaces old notification");
                server.Tick(31);
                Assert(server.Incoming == null, "invitation expires even without simulation");
                client.Search(1, new IPEndPoint(IPAddress.Loopback,48534));
                peer.Send(server,reply,Op.Advertise,ticket);
                Thread.Sleep(10);
                sender.Pump(1.01);
                Assert(client.Found.Count==0,"ignore reply with wrong search nonce");
                peer.Pump(1.02);
                Thread.Sleep(10);
                sender.Pump(1.03);
                Assert(client.Found.Count==1,"match outstanding discovery");
            }
            if (Array.IndexOf(args, "--broadcast") >= 0)
            {
                using (var client = new Hub(77881,48533))
                using (var server = new Hub(77881))
                {
                    Assert(server.Error == null && client.Error == null, "UDP service binding");
                    Console.WriteLine("LAN candidate " + server.Address);
                    var a = new Peer(client, Guid.NewGuid(), "client", new Port(), new Journal());
                    var b = new Peer(server, Guid.NewGuid(), "server", new Port(), new Journal());
                    a.Search(1);
                    for (int i=0; i<90 && a.Found.Count==0; i++)
                    {
                        server.Pump(1+i*.03);
                        client.Pump(1+i*.03);
                        Thread.Sleep(30);
                    }
                    Assert(a.Found.Count==1 && a.Found[0].Id==b.Id,"directed LAN broadcast and unicast reply");
                }
            }
            Console.WriteLine(passed+" checks passed");
        }
    }
}
