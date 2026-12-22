#if LINK_SMOKE
using System;
using HarmonyLib;
using Klei.AI;
using UnityEngine;

namespace InterdimensionalLink
{
    static partial class Smoke
    {
        static Connector receiver;
        static int population, oldID, oldSkill, landed;
        static string passengerName, traits;
        static float oldXP;
        static HashedString personality;

        static void TestTeleport(bool steam)
        {
            double now = Connector.Now;
            if (ticks == 10)
            {
                SpeedControlScreen.Instance.Pause(false);
                var def = Assets.GetBuildingDef(TeleporterConfig.ID);
                var material = def.CraftRecipe.Ingredients[0];
                Check(def.WidthInCells == 2 && def.HeightInCells == 3 && material.amount == 1 &&
                    material.tag == GameTags.RefinedMetal && def.GetUISprite() != null, "2x3 / 1 kg refined metal / " + def.Name);
                var first = Components.LiveMinionIdentities[0];
                for (int radius = 0; radius <= 80 && !receiver; radius++)
                for (int dx = -radius; dx <= radius && !receiver; dx++)
                for (int dy = -radius; dy <= radius && !receiver; dy++)
                {
                    if (Math.Max(Math.Abs(dx),Math.Abs(dy)) != radius) continue;
                    int c = Grid.OffsetCell(Grid.PosToCell(first),dx,dy);
                    if (radius < 2 || !Grid.IsValidCell(c) || Grid.Visible[c] == 0 || !Grid.Solid[Grid.CellBelow(c)] ||
                        !def.IsValidPlaceLocation(def.BuildingPreview,c,Orientation.Neutral,out _) ||
                        !first.GetComponent<Navigator>().CanReach(c)) continue;
                    var go = def.Build(c,Orientation.Neutral,null,new[]{new Tag("Copper")},295f,false);
                    if (!building) { building = go; origin = c; }
                    else receiver = go.GetComponent<Connector>();
                }
                Check(building && receiver, "two reachable teleporter placements");
                started = now;
            }
            if (ticks == 20)
            {
                link = building.GetComponent<Connector>();
                Check(link.Active && link.Ports == null && link.Passengers != null && receiver.Active, "independent passenger ports");
                SelectTool.Instance.Select(building.GetComponent<KSelectable>());
                CameraController.Instance.SetTargetPos(Grid.CellToPosCCC(origin,Grid.SceneLayer.Building)+Vector3.up*1.4f,5f,false);
            }
            if (ticks < 40) return;
            if (ticks == 40)
            {
                int hash=Hash.SDBMLower(KleiVersion.ChangeList + "/" + DlcManager.GetActiveContentLetters() + "/" + typeof(Game).Assembly.ManifestModule.ModuleVersionId);
                if (steam)
                {
                    AllowLocalTest.Enabled = true;
                    client = new SteamTransport(742,741);
                }
                remote = new Hub(hash,48536,client);
                station = new Peer(remote,Guid.NewGuid(),"Loopback",receiver.Passengers,new Journal(),DeviceKind.Teleporter);
                if (steam)
                {
                    remote.Pump(now);
                    var self = new Device { Account = Steamworks.SteamUser.GetSteamID().m_SteamID, Label = "Loopback" };
                    station.Found.Add(self);
                    station.FindFriend(self,now);
                }
                else link.Link.Search(now,Lan.Parse("127.0.0.1:48536"));
            }
            if (now-started > 25) throw new Exception("teleporter timeout " + link.Link.Notice + " " + link.Passengers.Problem +
                " " + receiver.Passengers.Problem + " " + link.Link.Pipes?[0].Sending);
            remote.Pump(now);
            if (steam)
            {
                if (station.Dialing == null && station.Partner == null)
                    station.Connect(station.Found.Find(d => d.Id == link.Link.Id),now);
                if (link.Link.Incoming != null) Click(L.Accept);
            }
            else if (link.Link.Found.Count > 0 && link.Link.Dialing == null) Click(L.Connect);
            if (station.Incoming != null) station.Accept(now);
            if (link.Link.Partner == null || station.Partner == null) return;
            if (!accepted)
            {
                Check(link.Link.Pipes.Length == 1 && link.Link.Partner.Steam == steam, (steam ? "Steam" : "UDP") + " teleporter pairing");
                population = Components.LiveMinionIdentities.Count;
                Click(L.NextDupe);
                Click(L.PrevDupe);
                Click(L.SendDupe);
                Check(!link.Passengers.Passenger, "first click only confirms");
                Click(L.SendDupe);
                var who = link.Passengers.Passenger;
                Check(who, "departure ordered " + link.Passengers.Problem);
                Click(L.SendDupe);
                Check(!link.Passengers.Passenger, "cancel before departure");
                Click(L.SendDupe);
                Click(L.SendDupe);
                Check(link.Passengers.Passenger == who, "confirmed same Duplicant");
                passengerName = who.GetProperName();
                oldID = who.GetComponent<KPrefabID>().InstanceID;
                personality = who.personalityResourceId;
                oldSkill = who.GetComponent<AttributeLevels>().GetLevel(Db.Get().Attributes.Athletics);
                oldXP = who.GetComponent<MinionResume>().TotalExperienceGained;
                traits = string.Join(",",who.GetComponent<Traits>().GetTraitIds());
                Db.Get().Amounts.Stress.Lookup(who).SetValue(42f);
                link.StartCoroutine(Capture(".teleporter.png"));
                SpeedControlScreen.Instance.SetSpeed(2);
                while (SpeedControlScreen.Instance.IsPaused) SpeedControlScreen.Instance.Unpause(false);
                accepted = true;
            }
            if (link.Link.Book.Busy && !received)
            {
                SpeedControlScreen.Instance.Pause(false);
                var restored = Journal.Restore(link.Link.Book.Save());
                Check(restored.Busy && restored.Owner == station.Id && Components.LiveMinionIdentities.Count == population-1,
                    "departed, saved while waiting, bytes=" + restored.Pending[0].Data.Length);
                received = true;
            }
            station.Pipes[0].Simulate(now,true);
            if (receiver.Passengers.Problem != null) throw new Exception(receiver.Passengers.Problem);
            if (!received || link.Link.Book.Busy) return;
            if (landed++ == 0)
            {
                var who = Components.LiveMinionIdentities[population-1];
                Check(Components.LiveMinionIdentities.Count == population && passengerName == who.GetProperName() &&
                    who.personalityResourceId == personality && who.GetComponent<KPrefabID>().InstanceID != oldID &&
                    Grid.PosToCell(who) == Grid.PosToCell(receiver), "arrived once at destination with name, personality and fresh ID");
                Check(who.GetComponent<AttributeLevels>().GetLevel(Db.Get().Attributes.Athletics) == oldSkill &&
                    who.GetComponent<MinionResume>().TotalExperienceGained >= oldXP &&
                    ReferenceEquals(who.assignableProxy.Get().target, who) && who.GetComponent<Schedulable>().GetSchedule() != null,
                    "levels, experience, local ownership and schedule");
                Check(traits == string.Join(",",who.GetComponent<Traits>().GetTraitIds()) &&
                    Math.Abs(Db.Get().Amounts.Stress.Lookup(who).value - 42f) < 1f, "traits and stress retained");
                while (SpeedControlScreen.Instance.IsPaused) SpeedControlScreen.Instance.Unpause(false);
            }
            if (landed > 180)
            {
                Check(Components.LiveMinionIdentities.Count == population, "simulation after arrival");
                AllowLocalTest.Enabled = false;
                remote.Dispose();
                Debug.Log("[LinkTest] PASS");
                End();
            }
        }
    }
}
#endif
