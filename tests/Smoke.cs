#if LINK_SMOKE
using HarmonyLib;
using UnityEngine;
using System;
using System.IO;
using Klei.AI;

namespace InterdimensionalLink
{
    [HarmonyPatch(typeof(MainMenu), "OnSpawn")]
    static class StartSmoke
    {
        static void Postfix(MainMenu __instance)
        {
            if (!File.Exists(Smoke.FileName)) return;
            Debug.Log("[LinkTest] menu");
            __instance.StartCoroutine(Begin());
        }

        static System.Collections.IEnumerator Begin()
        {
            yield return new WaitForSecondsRealtime(1);
            Smoke.previous = SaveLoader.GetActiveSaveFilePath();
            SaveLoader.SetActiveSaveFilePath(Smoke.FileName);
            LoadingOverlay.Load(SaveLoader.LoadScene);
        }
    }

    [HarmonyPatch(typeof(Game), "LateUpdate")]
    static partial class Smoke
    {
        public static readonly string FileName = Environment.GetEnvironmentVariable("ONI_LINK_TEST_SAVE");
        public static string previous;
        static int ticks, origin;
        static GameObject building;
        static Connector link;
        static bool done;
        static readonly string[] conduits = {"GasConduit","LiquidConduit","SolidConduit"};

        static void Check(bool ok, string note)
        {
            if (!ok) throw new Exception(note);
            Debug.Log("[LinkTest] OK " + note);
        }

        static void Postfix()
        {
            if (done || string.IsNullOrEmpty(previous) || !DetailsScreen.Instance || !SpeedControlScreen.Instance) return;
            try
            {
                ++ticks;
                var gateTest = Environment.GetEnvironmentVariable("ONI_LINK_TEST_GATE");
                if (gateTest == "1" || gateTest == "steam") { TestTeleport(gateTest == "steam"); return; }
                if (ticks == 10)
                {
                    SpeedControlScreen.Instance.Pause(false);
                    var def = Assets.GetBuildingDef(LinkConfig.ID);
                    Check(def != null && def.WidthInCells == 3 && def.HeightInCells == 4 && def.CraftRecipe.Ingredients[0].amount == 1, "3x4 / 1 kg / " + def.Name);
                    Check(def.GetUISprite() != null && def.BuildingComplete.GetComponents<ISecondaryInput>().Length == 3 &&
                        def.BuildingPreview.GetComponents<ISecondaryOutput>().Length == 3, "icon, preview, ports");
                    Check(def.RequiresPowerInput && def.RequiresPowerOutput && def.BuildingComplete.GetComponent<RequireInputs>() == null &&
                        def.BuildingComplete.GetComponents<EnergyConsumer>().Length == 1, "optional power ports, single consumer");
                    for (int mask = 0; mask < 16; mask++)
                    {
                        int count = 0;
                        for (int bit = 1; bit <= 8; bit <<= 1) if ((mask & bit) != 0) count++;
                        if (PortAdapter.Through((UtilityConnections)mask) != (count >= 2))
                            throw new Exception("wrong endpoint for connection mask " + mask);
                    }
                    Check(true, "all straight, corner, branch and end masks");
                    Grid.GetVisibleCellRangeInActiveWorld(out var min, out var max);
                    int middle = Grid.XYToCell((min.x+max.x)/2, (min.y+max.y)/2);
                    for (int i=0; i<Grid.CellCount; i++)
                    {
                        int c = (i+middle)%Grid.CellCount;
                        if (!Grid.IsValidCell(c) || Grid.WorldIdx[c]!=ClusterManager.Instance.activeWorldId || Grid.Visible[c]==0) continue;
                        if (!Grid.IsValidCell(Grid.OffsetCell(c,0,-1)) || !Grid.Solid[Grid.OffsetCell(c,0,-1)]) continue;
                        bool free=true;
                        for(int dx=-1;dx<=1;dx++)
                        for(int dy=-1;dy<4;dy++)
                        {
                            int cell=Grid.OffsetCell(c,dx,dy);
                            if (dy == 3 && Grid.IsValidCell(cell) && Grid.Objects[cell,(int)ObjectLayer.Wire]) free=false;
                            if (!Grid.IsValidCell(cell) || Grid.Visible[cell]==0 || (dy<0 ? !Grid.Solid[cell] : Grid.Solid[cell] || Grid.Objects[cell,(int)ObjectLayer.Building]!=null || Grid.Objects[cell,(int)ObjectLayer.GasConduit]!=null || Grid.Objects[cell,(int)ObjectLayer.LiquidConduit]!=null || Grid.Objects[cell,(int)ObjectLayer.SolidConduit]!=null))
                                free=false;
                        }
                        if (free && def.IsValidPlaceLocation(def.BuildingPreview, c, Orientation.Neutral, out _))
                        { origin=c; break; }
                    }
                    Check(origin>0,"placement");
                    var material = new[]{new Tag("Cuprite")};
                    building = def.Build(origin, Orientation.Neutral, null, material, 295f, false);
                    CameraController.Instance.SetTargetPos(Grid.CellToPosCCC(origin,Grid.SceneLayer.Building)+Vector3.up*1.6f,5f,false);
                    for(int i=0;i<3;i++)
                    {
                        var cd=Assets.GetBuildingDef(conduits[i]);
                        for (int dx=-1;dx<=1;dx++)
                        for (int dy=0;dy<4;dy++)
                        {
                            int cell = Grid.OffsetCell(origin, dx, dy);
                            if (!cd.IsValidPlaceLocation(cd.BuildingPreview, cell, Orientation.Neutral, out var reason))
                                throw new Exception(conduits[i] + " at " + dx + "," + dy + " " + reason);
                        }
                        Check(true, conduits[i] + " can be placed across all 12 cells");
                        foreach (int cell in TestLine(i))
                            cd.Build(cell,Orientation.Neutral,null,material,295f,false);
                    }
                }
                if(ticks==18)
                {
                    link=building.GetComponent<Connector>();
                    Check(link.Link!=null && link.Link.Error==null,"spawn / UDP "+link.Link?.Error);
                    var powerIn = building.GetComponent<LinkPowerInput>();
                    var powerOut = building.GetComponent<LinkPowerOutput>();
                    Check(powerIn.PowerCell == Grid.OffsetCell(origin,-1,3) && powerOut.PowerCell == Grid.OffsetCell(origin,1,3) &&
                        ((IEnergyConsumer)powerIn).WattsUsed == 0 && link.Active, "top power ports, no idle draw, materials active");
                    Game.Instance.gasConduitSystem.Update();
                    Game.Instance.liquidConduitSystem.Update();
                    Game.Instance.solidConduitSystem.Update();
                    SelectTool.Instance.Select(building.GetComponent<KSelectable>());
                    CameraController.Instance.SetTargetPos(Grid.CellToPosCCC(origin,Grid.SceneLayer.Building)+Vector3.up*1.6f,5f,false);
                }
                if(ticks==56) link.StartCoroutine(Capture(".png"));
                if(ticks==32)
                {
                    Check(UnityEngine.Object.FindFirstObjectByType<LinkScreen>()!=null,"selection side screen");
                    Debug.Log("[LinkTest] address "+link.Link.Address);
                    for (int lane = 0; lane < 3; lane++) TestBypass(lane);
                    var a=link.Ports;
                    for(int i=0;i<2;i++)
                    {
                        var f=Conduit.GetFlowManager(LinkConfig.Types[i]);
                        var e=i==0?SimHashes.Oxygen:SimHashes.Water;
                        Check(f.HasConduit(a.Output[i]) && f.HasConduit(a.Input[i]),"connected "+i);
                        f.SetContents(a.Input[i],new ConduitFlow.ConduitContents(e,.42f,301.5f,0,1923));
                        f.SetContents(a.Output[i],new ConduitFlow.ConduitContents(e,.42f,300f,0,1));
                        string tag=a.Peek(i);
                        Check(tag!=null && !a.CanDeliver(i,tag),"backpressure "+i);
                        f.RemoveElement(a.Output[i],100);
                        Check(a.CanDeliver(i,tag) && a.Deliver(i,tag,a.Take(i,tag)),"delivery "+i);
                        var x=f.GetContents(a.Output[i]);
                        Check(x.element==e && x.mass==.42f && x.temperature==301.5f && x.diseaseCount==1923 && f.IsConduitEmpty(a.Input[i]),"mass, heat, germs "+i);
                    }
                    foreach(string tag in new[]{"Cuprite","Meat","HatchEgg","BasicSingleHarvestPlantSeed","BasicBooster","Atmo_Suit","Oxygen_Mask"}) RailTest(tag);
                    var book=link.Link.Book;
                    var item=new Parcel { Id=Guid.NewGuid(), Item="tag", Data=new byte[]{1,2,3} };
                    book.Pending[0]=item;
                    book.Owner=Guid.NewGuid();
                    using (var ms=new MemoryStream())
                    {
                        KSerialization.Serializer.SerializeTypeless(link,new BinaryWriter(ms));
                        var clone=Assets.GetBuildingDef(LinkConfig.ID).BuildingComplete;
                        var copy=UnityEngine.Object.Instantiate(clone).GetComponent<Connector>();
                        Cargo.LocalMapping(typeof(Connector)).Deserialize(copy, new FastReader(ms.ToArray()));
                        var restored=Journal.Restore(Traverse.Create(copy).Field("journal").GetValue<byte[]>());
                        Check(restored.Busy && restored.Owner==book.Owner && restored.Pending[0].Id==item.Id,"KSerialization pending cargo");
                        UnityEngine.Object.Destroy(copy.gameObject);
                    }
                    book.Pending[0]=null;
                    book.Owner=Guid.Empty;
                    StartNetwork();
                }
                if(ticks>32 && !steamStarted) RunNetwork();
                else if(steamStarted) RunSteam();
            }
            catch(Exception e)
            {
                Debug.LogWarning("[LinkTest] FAIL "+e);
                End();
            }
        }

        // Bend down through the input, across the middle, then up through the output.
        static int[] TestLine(int lane)
        {
            int left = Grid.OffsetCell(origin, LinkConfig.Offset(lane,false));
            int right = Grid.OffsetCell(origin, LinkConfig.Offset(lane,true));
            return new[] { Grid.CellAbove(left), left, Grid.CellRight(left), right, Grid.CellAbove(right) };
        }

        static void TestBypass(int lane)
        {
            var cells = TestLine(lane);
            var type = LinkConfig.Types[lane];
            var game = Game.Instance;
            IUtilityNetworkMgr net = lane == 2 ? game.solidConduitSystem : Conduit.GetNetworkManager(type);
            System.Action refresh = () =>
            {
                link.Ports.RefreshEndpoints();
                game.gasConduitSystem.Update();
                game.liquidConduitSystem.Update();
                game.solidConduitSystem.Update();
            };
            var source = new FlowUtilityNetwork.NetworkItem(type,Endpoint.Source,cells[0],building);
            var sink = new FlowUtilityNetwork.NetworkItem(type,Endpoint.Sink,cells[4],building);
            net.AddToNetworks(cells[0],source,true);
            net.AddToNetworks(cells[4],sink,true);
            var directions = new[] { UtilityConnections.Down, UtilityConnections.Up | UtilityConnections.Right,
                UtilityConnections.Left | UtilityConnections.Right, UtilityConnections.Left | UtilityConnections.Up, UtilityConnections.Down };
            for(int i=0;i<cells.Length;i++) net.SetConnections(directions[i],cells[i],true);
            refresh();
            Check(net.GetEndpoint(cells[1]) == null && net.GetEndpoint(cells[3]) == null, type + " bypass frees both ports");
            if (lane == 2)
            {
                var rail = game.solidConduitFlow;
                var ore = Util.KInstantiate(Assets.GetPrefab(new Tag("Cuprite")),Grid.CellToPosCCC(cells[0],Grid.SceneLayer.SolidConduitContents));
                ore.SetActive(true);
                foreach(var cmp in ore.GetComponents<KMonoBehaviour>()) cmp.Spawn();
                ore.GetComponent<PrimaryElement>().Mass = 1;
                rail.AddPickupable(cells[0],ore.GetComponent<Pickupable>());
                for (int i=0;i<6;i++) rail.Sim200ms(1f);
                Check(!rail.IsConduitEmpty(cells[4]) && rail.RemovePickupable(cells[4]).gameObject == ore, "ore passes through both ports");
                Util.KDestroyGameObject(ore);
            }
            else
            {
                var flow = Conduit.GetFlowManager(type);
                var element = lane == 0 ? SimHashes.Oxygen : SimHashes.Water;
                flow.SetContents(cells[0],new ConduitFlow.ConduitContents(element,.5f,300f,byte.MaxValue,0));
                for (int i=0;i<6;i++) flow.Sim200ms(1f);
                Check(flow.GetContents(cells[4]).mass == .5f && flow.GetContents(cells[4]).element == element, element + " passes through both ports");
                flow.RemoveElement(cells[4], 10);
            }
            net.RemoveFromNetworks(cells[0],source,true);
            net.RemoveFromNetworks(cells[4],sink,true);
            foreach (int cell in cells) net.SetConnections(0,cell,true);
            refresh();
            Check(net.GetEndpoint(cells[1]) != null && net.GetEndpoint(cells[3]) != null, type + " terminals restored after cutting");
        }

        sealed class Sink : IPorts
        {
            public string Peek(int lane) => null;
            public bool CanDeliver(int lane,string item) => link.Ports.CanDeliver(lane,item);
            public byte[] Take(int lane,string item) => null;
            public bool Deliver(int lane,string item,byte[] data) => link.Ports.Deliver(lane,item,data);
        }
        static Hub remote;
        static Peer station;
        static bool accepted, received;
        static double started;
        static System.Collections.IEnumerator Capture(string ext)
        {
            yield return new WaitForEndOfFrame();
            var old = RenderTexture.active;
            var rt=new RenderTexture(Screen.width,Screen.height,24,RenderTextureFormat.ARGB32);
            rt.Create();
            RenderTexture.active=rt;
            var cameras=CameraController.Instance;
            cameras.RenderForTimelapser(ref rt);
            var panel=UnityEngine.Object.FindFirstObjectByType<LinkScreen>();
            var canvas=panel.GetComponentInParent<Canvas>().rootCanvas;
            var cam=canvas.worldCamera ?? cameras.uiCamera;
            Debug.Log("[LinkTest] panel="+panel.GetComponent<RectTransform>().rect+" canvas="+canvas.renderMode+" camera="+cam);
            if(cam!=null)
            {
                var mode=canvas.renderMode;
                var prevCam=canvas.worldCamera;
                var distance=canvas.planeDistance;
                canvas.renderMode=RenderMode.ScreenSpaceCamera;
                canvas.worldCamera=cam;
                canvas.planeDistance=cam.nearClipPlane+1;
                Canvas.ForceUpdateCanvases();
                var prev=cam.targetTexture;
                var flag=cam.clearFlags;
                cam.targetTexture=rt;
                cam.clearFlags=CameraClearFlags.Depth;
                cam.Render();
                cam.targetTexture=prev;
                cam.clearFlags=flag;
                canvas.planeDistance=distance;
                canvas.worldCamera=prevCam;
                canvas.renderMode=mode;
            }
            RenderTexture.active=rt;
            var tex=new Texture2D(Screen.width, Screen.height,TextureFormat.RGB24,false);
            tex.ReadPixels(new Rect(0,0,tex.width,tex.height),0,0);
            tex.Apply();
            File.WriteAllBytes(Path.ChangeExtension(FileName,ext),tex.EncodeToPNG());
            UnityEngine.Object.Destroy(tex);
            RenderTexture.active=old;
            rt.Release();
        }
        static void StartNetwork()
        {
            var g=Game.Instance.gasConduitFlow;
            g.SetContents(link.Ports.Input[0],new ConduitFlow.ConduitContents(SimHashes.Oxygen,.71f,314.25f,0,123));
            int hash=Hash.SDBMLower(KleiVersion.ChangeList + "/" + DlcManager.GetActiveContentLetters() + "/" + typeof(Game).Assembly.ManifestModule.ModuleVersionId);
            remote = new Hub(hash,48536);
            station = new Peer(remote,Guid.NewGuid(),"Loopback",new Sink(),new Journal());
            started=Connector.Now;
            link.Link.Search(started,Lan.Parse("127.0.0.1:48536"));
        }
        static void RunNetwork()
        {
            double t=Connector.Now;
            remote.Pump(t);
            if (t-started>12) throw new Exception("timeout: "+link.Link.Notice+" "+link.Link.Pipes?[0].Sending+" "+building.GetComponent<Operational>().IsOperational);
            if(ticks>60 && link.Link.Found.Count>0 && link.Link.Dialing==null)
            {
                var ui=UnityEngine.Object.FindFirstObjectByType<LinkScreen>();
                foreach(var b in ui.GetComponentsInChildren<UnityEngine.UI.Button>()) if(b.name==L.Connect) { b.onClick.Invoke(); break; }
            }
            if(station.Incoming!=null && !accepted)
            {
                station.Accept(t);
                accepted=true;
            }
            if(station.Pipes==null || link.Link.Pipes==null) return;
            foreach(var ch in station.Pipes) ch.Simulate(t,true);
            link.Sim33ms(.033f);
            var gas=Game.Instance.gasConduitFlow;
            if(ticks==90)
            {
                Check(link.Link.Partner!=null && gas.GetContents(link.Ports.Input[0]).mass==.71f,"UI connect, actual UDP backpressure");
                gas.RemoveElement(link.Ports.Output[0],10);
            }
            if(!received && gas.GetContents(link.Ports.Output[0]).mass==.71f && !link.Link.Book.Busy)
            {
                received=true;
                Check(gas.IsConduitEmpty(link.Ports.Input[0]),"UDP sent to actual ONI output and acknowledged");
                link.StartCoroutine(Capture(".connected.png"));
                Debug.Log("[LinkTest] LAN checks complete");
            }
            if(ticks==123) OverlayScreen.Instance.ToggleOverlay(OverlayModes.GasConduits.ID,false);
            if(ticks==137) link.StartCoroutine(Capture(".ports.png"));
            if(ticks==145) OverlayScreen.Instance.ToggleOverlay(OverlayModes.LiquidConduits.ID,false);
            if(ticks==156) link.StartCoroutine(Capture(".liquid.png"));
            if(ticks==165) OverlayScreen.Instance.ToggleOverlay(OverlayModes.SolidConveyor.ID,false);
            if(ticks==178) link.StartCoroutine(Capture(".rails.png"));
            if(received && ticks>194 && TestPower(t)) { link.Link.Disconnect(); remote.Dispose(); StartSteam(); }
        }

        // Use two isolated wires and temporary batteries in the paused test save.
        // The UDP peer delivers back through this building's separate output.
        static Battery supply, load;
        static int wiredAt;
        static double addedLoad;
        static Battery TestBattery()
        {
            var def = Assets.GetBuildingDef("Battery");
            for (int i = 0; i < Grid.CellCount; i++)
            {
                int cell = (origin + i) % Grid.CellCount;
                if (Grid.WorldIdx[cell] != ClusterManager.Instance.activeWorldId || Grid.Visible[cell] == 0 ||
                    Grid.Solid[cell] || Grid.Objects[cell, (int)ObjectLayer.Wire] ||
                    !def.IsValidPlaceLocation(def.BuildingPreview, cell, Orientation.Neutral, out _)) continue;
                var go = def.Build(cell, Orientation.Neutral, null, new[] {new Tag("Cuprite")}, 295f, false);
                var battery = go.GetComponent<Battery>();
                battery.joulesLostPerSecond = 0;
                return battery;
            }
            throw new Exception("no space for test battery");
        }

        static bool TestPower(double now)
        {
            var input = building.GetComponent<LinkPowerInput>();
            var output = building.GetComponent<LinkPowerOutput>();
            var circuits = Game.Instance.circuitManager;
            if (wiredAt == 0)
            {
                Check(!output.Wired && !output.CanReceive(), "unwired output rejects power");
                foreach (int cell in new[] { input.PowerCell, output.PowerCell })
                    Assets.GetBuildingDef("Wire").Build(cell, Orientation.Neutral, null, new[] {new Tag("Cuprite")}, 295f, false);
                supply = TestBattery();
                load = TestBattery();
                wiredAt = ticks;
                return false;
            }
            if (ticks - wiredAt < 5) return false;
            if (addedLoad == 0)
            {
                circuits.Sim200msFirst(.2f);
                input.EnergySim200ms(.2f);
                Check(input.IsConnected && output.Wired && input.CircuitID != output.CircuitID, "separate input and output circuits");
                Check(!output.CanReceive(), "bare output wire rejects power");
                supply.EnergySim200ms(.2f);
                load.EnergySim200ms(.2f);
                supply.AddEnergy(125f);
                circuits.GetBatteriesOnCircuit(input.CircuitID).Add(supply);
                circuits.Sim200msLast(.2f);
                Check(supply.JoulesAvailable == 125f && ((IEnergyConsumer)input).WattsUsed == 0, "no draw before grant");
                circuits.GetBatteriesOnCircuit(output.CircuitID).Add(load);
                Check(output.CanReceive(), "battery enables output");
                addedLoad = now;
                return false;
            }
            if (now - addedLoad > 3) throw new Exception("power timeout " + link.Link.Pipes[Lanes.Power].Sending +
                " source=" + supply.JoulesAvailable + " output=" + output.JoulesAvailable + " received=" + load.JoulesAvailable);
            if (supply.JoulesAvailable > 0 && ((IEnergyConsumer)input).WattsUsed > 0)
            {
                circuits.Sim200msLast(.2f);
                var packet = link.Link.Book.Pending[Lanes.Power];
                Check(supply.JoulesAvailable == 0 && packet != null && BitConverter.ToSingle(packet.Data,0) == 125f,
                    "power circuit debits and journals actual partial supply");
            }
            output.EnergySim200ms(.2f);
            if (output.JoulesAvailable > 0) circuits.Sim200msLast(.2f);
            if (load.JoulesAvailable == 0 || link.Link.Book.Busy) return false;
            Check(load.JoulesAvailable == 125f && output.JoulesAvailable == 0, "UDP power delivered to battery exactly once");
            circuits.GetBatteriesOnCircuit(input.CircuitID).Remove(supply);
            circuits.GetBatteriesOnCircuit(output.CircuitID).Remove(load);
            Util.KDestroyGameObject(supply.gameObject);
            Util.KDestroyGameObject(load.gameObject);
            return true;
        }
        static void RailTest(string tag)
        {
            var rail=Game.Instance.solidConduitFlow;
            var a=link.Ports;
            var prefab=Assets.GetPrefab(new Tag(tag));
            GameObject go=Util.KInstantiate(prefab,Grid.CellToPosCCC(origin,Grid.SceneLayer.SolidConduitContents));
            go.SetActive(true);
            foreach(var cmp in go.GetComponents<KMonoBehaviour>()) cmp.Spawn();
            var p=go.GetComponent<Pickupable>();
            var primary=p.PrimaryElement;
            primary.Temperature=296.75f;
            if(tag=="Cuprite") primary.Mass=17.5f;
            var amount=tag=="Meat"?Db.Get().Amounts.Rot:tag=="HatchEgg"?Db.Get().Amounts.Incubation:null;
            float val=0, kg=primary.Mass;
            if(amount!=null)
            {
                var at=amount.Lookup(go);
                if (tag=="Meat") go.GetSMI<Rottable.Instance>().RotValue=.37f*at.GetMax(); else at.SetValue(.37f*at.GetMax());
                val=at.value;
            }
            int old=go.GetComponent<KPrefabID>().InstanceID;
            rail.AddPickupable(a.Input[2],p);
            string item=a.Peek(2);
            Check(item!=null && a.CanDeliver(2,item),"rail ready "+tag+" as "+item);
            var bytes=a.Take(2,item);
            Check(bytes!=null && a.Deliver(2,item,bytes),"rail restored "+tag);
            var output=rail.GetPickupable(rail.GetContents(a.Output[2]).pickupableHandle);
            Check(output.PrefabID()==go.PrefabID() && output.PrimaryElement.Mass==kg &&
                output.GetComponent<KPrefabID>().InstanceID!=old && output.PrimaryElement.Temperature==296.75f,
                "prefab, local ID, mass, temperature "+tag);
            if(amount!=null)
            {
                float actual=amount.Lookup(output).value;
                Check(Math.Abs(actual-val)<.01f,tag+" amount expected="+val+" actual="+actual);
            }
            Util.KDestroyGameObject(rail.RemovePickupable(a.Output[2]).gameObject);
        }

        static void End()
        {
            done=true;
            SaveLoader.SetActiveSaveFilePath(previous);
            App.Quit();
        }
    }
}
#endif
