#if LINK_SMOKE
using HarmonyLib;
using Steamworks;
using UnityEngine;
using System;

namespace InterdimensionalLink
{
    // Test code is compiled separately. Self is the only target ever used by the smoke test.
    [HarmonyPatch(typeof(SteamTransport), "Friend")]
    static class AllowLocalTest
    {
        public static bool Enabled;
        static bool Prefix(ulong __0, ref bool __result)
        {
            if (!Enabled || __0 != SteamUser.GetSteamID().m_SteamID) return true;
            __result = true;
            return false;
        }
    }

    internal sealed partial class SteamTransport
    {
        internal bool Listening => listener != HSteamListenSocket.Invalid;
        internal bool RejectsSelf => !Friend(self);
        internal void LogState()
        {
            Debug.Log("[LinkTest] Steam status " + Status + " links=" + links.Count);
            foreach (var l in links.Values)
                if (SteamNetworkingSockets.GetConnectionInfo(l.Handle, out var info))
                    Debug.Log("[LinkTest] Steam connection " + info.m_eState + " flags=" + info.m_nFlags);
        }
    }

    [HarmonyPatch(typeof(SteamTransport), "Changed")]
    static class LogConnections
    {
        static void Prefix(SteamNetConnectionStatusChangedCallback_t __0)
        {
            var info = __0.m_info;
            Debug.Log("[LinkTest] event " + info.m_eState + " flags=" + info.m_nFlags + " reason=" + info.m_eEndReason + " " + info.m_szEndDebug);
        }
    }

    static partial class Smoke
    {
        static bool steamStarted;
        static int stage;
        static double stepTime;
        static SteamTransport client, server;
        static float incubation;
        static void LoadCargo()
        {
            var liquid = Game.Instance.liquidConduitFlow;
            liquid.RemoveElement(link.Ports.Output[1], 20);
            liquid.SetContents(link.Ports.Input[1],new ConduitFlow.ConduitContents(SimHashes.Water,7.25f,311f,0,444));
            var rail=Game.Instance.solidConduitFlow;
            var go=Util.KInstantiate(Assets.GetPrefab(new Tag("HatchEgg")),Grid.CellToPosCCC(origin,Grid.SceneLayer.SolidConduitContents));
            go.SetActive(true);
            foreach(var cmp in go.GetComponents<KMonoBehaviour>()) cmp.Spawn();
            var egg=go.GetComponent<Pickupable>();
            var amount=Db.Get().Amounts.Incubation.Lookup(go);
            amount.SetValue(.37f*amount.GetMax());
            incubation=amount.value;
            egg.PrimaryElement.Temperature=297.75f;
            rail.AddPickupable(link.Ports.Input[2],egg);
        }

        static bool CheckCargo()
        {
            var liquid=Game.Instance.liquidConduitFlow;
            var rail=Game.Instance.solidConduitFlow;
            if (link.Link.Book.Busy || liquid.IsConduitEmpty(link.Ports.Output[1]) || rail.IsConduitEmpty(link.Ports.Output[2])) return false;
            var water=liquid.GetContents(link.Ports.Output[1]);
            Check(liquid.IsConduitEmpty(link.Ports.Input[1]) && water.mass==7.25f && water.temperature==311f &&
                water.diseaseCount==444 && water.element==SimHashes.Water, "Steam liquid mass, temperature and germs");
            var egg=rail.GetPickupable(rail.GetContents(link.Ports.Output[2]).pickupableHandle);
            Check(rail.IsConduitEmpty(link.Ports.Input[2]) && egg.PrefabID().Name=="HatchEgg" &&
                egg.PrimaryElement.Temperature==297.75f &&
                Math.Abs(Db.Get().Amounts.Incubation.Lookup(egg.gameObject).value-incubation)<.01f, "Steam rail HatchEgg incubation and temperature");
            return true;
        }

        static void Click(string name)
        {
            var ui = UnityEngine.Object.FindFirstObjectByType<LinkScreen>();
            Traverse.Create(ui).Method("Refresh").GetValue();
            foreach (var b in ui.GetComponentsInChildren<UnityEngine.UI.Button>())
                if (b.name == name) { b.onClick.Invoke(); return; }
            throw new Exception("Button not found " + name);
        }

        static void StartSteam()
        {
            steamStarted = true;
            OverlayScreen.Instance.ToggleOverlay(OverlayModes.SolidConveyor.ID,false);
            Click(L.Friends);
            var hub = Traverse.Create(typeof(Connector)).Field("hub").GetValue<Hub>();
            server = (SteamTransport)hub.Steam;
            server.LogState();
            Check(link.Link.OnSteam && server.Listening && SteamUser.BLoggedOn() && SteamUtils.GetAppID().m_AppId == 457140,
                "Steam signed in, app 457140, virtual port open");
            Check(server.RejectsSelf, "normal Steam policy rejects self");
            Check(link.Link.Error == null, "Steam friends query / panel");
            Click(L.All);
            Check(link.Link.AllFriends && link.Link.Found.TrueForAll(d=>d.Steam && d.Id==Guid.Empty), "Steam all friends filter");
            Click(L.All);
            Check(!link.Link.AllFriends, "Steam in-game filter");
            AllowLocalTest.Enabled = true;
            int hash=Hash.SDBMLower(KleiVersion.ChangeList + "/" + DlcManager.GetActiveContentLetters() + "/" + typeof(Game).Assembly.ManifestModule.ModuleVersionId);
            client = new SteamTransport(742,741);
            remote = new Hub(hash,48536,client);
            station = new Peer(remote,Guid.NewGuid(),"Loopback",new Sink(),new Journal());
            started = stepTime = Connector.Now;
            remote.Pump(started);
            var friend = new Device { Account = SteamUser.GetSteamID().m_SteamID, Label = "Steam local test" };
            station.Found.Add(friend);
            station.FindFriend(friend,started);
        }

        static void RunSteam()
        {
            double t = Connector.Now;
            remote.Pump(t);
            if (t-started > 27)
            {
                client.LogState();
                server.LogState();
                throw new Exception("Steam test timeout at " + stage + " " + station.Notice + " " + link.Link.Notice);
            }
            if (stage == 0 && station.Found.Exists(d => d.Id == link.Link.Id) && t-stepTime > 1)
            {
                var target = station.Found.Find(d => d.Id == link.Link.Id);
                Check(target.Steam, "Steam P2P discovery on second virtual port");
                link.StartCoroutine(Capture(".steam.png"));
                station.Connect(target,t);
                stage++;
            }
            if (stage == 1 && link.Link.Incoming != null)
            {
                Check(link.Link.Incoming.Account == SteamUser.GetSteamID().m_SteamID && link.Link.Pipes == null, "Steam identity / approval required");
                stepTime = t;
                stage++;
            }
            if (stage == 2 && t-stepTime > .5)
            {
                var note = Traverse.Create(link).Field("request").GetValue<Notification>();
                var entries = Traverse.Create(NotificationScreen.Instance).Field("entriesByMessage").GetValue<System.Collections.IDictionary>();
                Check(note != null && note.clickFocus == link.transform && entries.Contains(note.titleText),
                    "request on HUD while paused with correct building focus");
                Click(L.Accept);
                stage++;
            }
            if (stage == 3 && station.Partner != null)
            {
                Check(Traverse.Create(link).Field("request").GetValue<Notification>() == null, "accepted request removed");
                Check(link.Link.Partner.Steam && station.Partner.Steam, "Steam approval via ONI panel");
                Game.Instance.gasConduitFlow.SetContents(link.Ports.Input[0],new ConduitFlow.ConduitContents(SimHashes.Oxygen,.61f,306.5f,0,217));
                stepTime=t;
                stage++;
            }
            if (stage >= 4 && stage < 6)
            {
                link.Sim33ms(.033f);
                foreach(var ch in station.Pipes) ch.Simulate(t,true);
                var g=Game.Instance.gasConduitFlow;
                if (stage == 4 && t-stepTime > .7)
                {
                    Check(g.GetContents(link.Ports.Input[0]).mass==.61f && station.Pipes[0].Receiving==L.OutletBlocked,"Steam backpressure");
                    g.RemoveElement(link.Ports.Output[0],10);
                    stage++;
                }
                if (stage == 5 && g.GetContents(link.Ports.Output[0]).mass==.61f && !link.Link.Book.Busy)
                {
                    Check(g.IsConduitEmpty(link.Ports.Input[0]) && g.GetContents(link.Ports.Output[0]).diseaseCount==217,"Steam reliable delivery and receipt");

                    stepTime=t;
                    stage++;
                }
            }
            if (stage == 6 && t-stepTime > .6)
            {
                Click(L.Stop);
                stage++;
            }
            if (stage == 7 && station.Partner == null)
            {
                Check(link.Link.Partner == null, "Steam disconnect");
                // Replace the list with just this process before driving the outgoing UI.
                link.Link.Found.Clear();
                link.Link.Found.Add(new Device { Account = SteamUser.GetSteamID().m_SteamID, Label = "Steam local test" });
                Click(L.Connect);
                Check(link.Link.SelectedFriend != null && link.Link.SelectedFriend.Account==SteamUser.GetSteamID().m_SteamID,
                    "outgoing friend search button");
                stage++;
            }
            if (stage==8 && link.Link.Found.Count>0)
            {
                Check(link.Link.Found[0].Id==station.Id, "Steam search result matches test building");
                Click(L.Connect);
                stage++;
            }
            if (stage==9 && station.Incoming!=null)
            {
                station.Accept(t);
                stage++;
            }
            if (stage==10 && link.Link.Partner!=null)
            {
                Check(link.Link.Partner.Id==station.Id, "outgoing Steam pairing via panel");
                LoadCargo();
                stage++;
            }
            if (stage==11)
            {
                link.Sim33ms(.033f);
                foreach(var ch in station.Pipes) ch.Simulate(t,true);
                if(CheckCargo())
                {
                    stepTime=t;
                    stage++;
                }
            }
            if (stage==12 && t-stepTime>.4)
            {
                link.StartCoroutine(Capture(".steam-connected.png"));
                stepTime=t;
                stage++;
            }
            if (stage==13 && t-stepTime>.6)
            {
                station.Disconnect();
                stage++;
            }
            if (stage==14 && link.Link.Partner==null)
            {
                Check(link.Link.Notice==L.PeerLeft, "remote disconnect");
                Click(L.Scan);
                Check(!link.Link.OnSteam && link.Link.Error == null, "return to LAN");
                client.LogState();
                server.LogState();
                AllowLocalTest.Enabled = false;
                remote.Dispose();
                Debug.Log("[LinkTest] PASS");
                End();
            }
        }
    }
}
#endif
