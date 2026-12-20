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
                if (ticks == 10)
                {
                    SpeedControlScreen.Instance.Pause(false);
                    var def = Assets.GetBuildingDef(LinkConfig.ID);
                    Check(def != null && def.WidthInCells == 3 && def.HeightInCells == 4 && def.CraftRecipe.Ingredients[0].amount == 1, "3x4 / 1 kg / " + def.Name);
                    Check(def.GetUISprite() != null && def.BuildingComplete.GetComponents<ISecondaryInput>().Length == 3 &&
                        def.BuildingPreview.GetComponents<ISecondaryOutput>().Length == 3, "icon, preview, ports");
                    Grid.GetVisibleCellRangeInActiveWorld(out var min, out var max);
                    int middle = Grid.XYToCell((min.x+max.x)/2, (min.y+max.y)/2);
                    for (int i=0; i<Grid.CellCount; i++)
                    {
                        int c = (i+middle)%Grid.CellCount;
                        if (!Grid.IsValidCell(c) || Grid.WorldIdx[c]!=ClusterManager.Instance.activeWorldId || Grid.Visible[c]==0) continue;
                        if (!Grid.Objects[Grid.OffsetCell(c,0,-1),(int)ObjectLayer.FoundationTile]) continue;
                        bool free=true;
                        for(int dx=-1;dx<=1;dx++)
                        for(int dy=-1;dy<4;dy++)
                        {
                            int cell=Grid.OffsetCell(c,dx,dy);
                            if (!Grid.IsValidCell(cell) || Grid.Visible[cell]==0 || (dy<0 ? !Grid.Solid[cell] : Grid.Solid[cell] || Grid.Objects[cell,(int)ObjectLayer.Building]!=null || Grid.Objects[cell,(int)ObjectLayer.GasConduit]!=null || Grid.Objects[cell,(int)ObjectLayer.LiquidConduit]!=null || Grid.Objects[cell,(int)ObjectLayer.SolidConduit]!=null))
                                free=false;
                        }
                        if (free) { origin=c; break; }
                    }
                    Check(origin>0,"placement");
                    var material = new[]{new Tag("Cuprite")};
                    building = def.Build(origin, Orientation.Neutral, null, material, 295f, false);
                    CameraController.Instance.SetTargetPos(Grid.CellToPosCCC(origin,Grid.SceneLayer.Building)+Vector3.up*1.6f,5f,false);
                    for(int i=0;i<3;i++)
                    for(int j=0;j<2;j++)
                    {
                        int cell=Grid.OffsetCell(origin, LinkConfig.Offset(i,j==1));
                        var cd=Assets.GetBuildingDef(conduits[i]);
                        if(!Grid.Objects[cell,(int)cd.ObjectLayer]) cd.Build(cell,Orientation.Neutral,null,material,295f,false);
                    }
                }
                if(ticks==18)
                {
                    link=building.GetComponent<Connector>();
                    Check(link.Link!=null && link.Link.Error==null,"spawn / UDP "+link.Link?.Error);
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
                foreach(var b in ui.GetComponentsInChildren<UnityEngine.UI.Button>()) if(b.name=="连接") { b.onClick.Invoke(); break; }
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
            if(received && ticks>194) { link.Link.Disconnect(); remote.Dispose(); StartSteam(); }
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
