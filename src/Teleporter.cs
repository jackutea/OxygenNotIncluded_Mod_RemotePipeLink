using System;
using System.IO;
using Klei.AI;
using KSerialization;
using TUNING;
using UnityEngine;

namespace InterdimensionalLink
{
    public sealed class TeleporterConfig : IBuildingConfig
    {
        public const string ID = "InterdimensionalTeleporter";

        public override BuildingDef CreateBuildingDef()
        {
            var def = BuildingTemplates.CreateBuildingDef(ID, 2, 3, "interdimensional_teleporter_kanim", 100, 10f,
                new[] { 1f }, MATERIALS.REFINED_METALS, 1600f, BuildLocationRule.OnFloor,
                BUILDINGS.DECOR.NONE, NOISE_POLLUTION.NONE);
            def.Overheatable = false;
            def.DefaultAnimState = "idle";
            return def;
        }

        public override void DoPostConfigureComplete(GameObject go)
        {
            go.AddOrGet<Notifier>();
            go.AddOrGet<Connector>();
            go.AddOrGet<BoardTeleporter>();
        }
    }

    public sealed class BoardTeleporter : Workable
    {
        protected override void OnPrefabInit()
        {
            base.OnPrefabInit();
            SetOffsets(new[] { CellOffset.none });
            SetWorkTime(30f);
            resetProgressOnStop = true;
            synchronizeAnims = showProgressBar = shouldTransferDiseaseWithWorker = false;
            workAnims = new HashedString[] { "idle_loop" };
            workingPstComplete = workingPstFailed = new HashedString[0];
        }
    }

    // One explicit departure per confirmation. Neither a reconnect nor a replacement
    // Duplicant at the same list index may inherit the order.
    internal sealed class PassengerPort : IPorts
    {
        readonly Connector gate;
        readonly int cell;
        readonly BoardTeleporter boarding;
        Chore order;
        Device destination;
        string ticket;
        public MinionIdentity Passenger { get; private set; }
        public string Problem { get; private set; }
        public string LastArrival { get; private set; }
        public bool AtGate => Passenger && boarding.worker && boarding.worker.gameObject == Passenger.gameObject;

        public PassengerPort(Connector gate)
        {
            this.gate = gate;
            boarding = gate.GetComponent<BoardTeleporter>();
            cell = Grid.PosToCell(gate);
        }

        public bool Eligible(MinionIdentity who) => who && who.gameObject.activeInHierarchy &&
            who.GetMyWorldId() == gate.GetMyWorldId() && Components.LiveMinionIdentities.Items.Contains(who) &&
            !who.GetComponent<Health>().IsIncapacitated() && !who.HasTag(GameTags.Dead) &&
            !who.HasTag(GameTags.Stored) && (who.model == MinionConfig.MODEL || who.model == BionicMinionConfig.MODEL);

        public void Send(MinionIdentity who, Device partner)
        {
            if (ticket != null || gate.Link.Book.Busy || partner == null || gate.Link.Partner != partner) return;
            Problem = null;
            var move = who ? who.GetSMI<MoveToLocationMonitor.Instance>() : null;
            if (!gate.Active || !Eligible(who) || move == null || move.HasInvalidTagsToMove() ||
                !who.GetComponent<Navigator>().CanReach(cell)) { Problem = L.Unreachable; return; }
            if (Components.LiveMinionIdentities.Count <= 1) { Problem = L.LastDupe; return; }
            Passenger = who;
            destination = partner;
            ticket = who.model.Name + "/" + Guid.NewGuid().ToString("N");
            order = new WorkChore<BoardTeleporter>(Db.Get().ChoreTypes.MoveTo, boarding,
                who.GetComponent<ChoreProvider>(), ignore_schedule_block: true, allow_prioritization: false,
                priority_class: PriorityScreen.PriorityClass.compulsory, allow_in_context_menu: false,
                on_complete: chore => { if (order == chore) { order = null; Problem = L.Timeout; Cancel(); } });
        }

        public void Cancel()
        {
            var chore = order;
            order = null;
            Passenger = null;
            destination = null;
            ticket = null;
            chore?.Cancel("End teleport");
        }

        public void CheckSession()
        {
            if (ticket == null) return;
            if (gate.Link.Partner != destination) Cancel();
            else if (!Eligible(Passenger) || !gate.Active || Components.LiveMinionIdentities.Count <= 1)
            {
                Problem = Components.LiveMinionIdentities.Count <= 1 ? L.LastDupe : L.Unreachable;
                Cancel();
            }
        }

        public string Peek(int lane)
        {
            CheckSession();
            return AtGate ? ticket : null;
        }

        public byte[] Take(int lane, string item)
        {
            if (item == null || Peek(lane) != item) return null;
            var who = Passenger;
            Cancel();
            try
            {
                who.GetComponent<ChoreDriver>().StopChore();
                who.GetComponent<Storage>().DropAll();
                who.GetEquipment().UnequipAll();
                var bytes = PassengerData.Save(who);
                if (bytes.Length > Channel.Limit) { Problem = L.TooLarge; return null; }
                // Otherwise unassigning an installed booster ejects a second copy onto the floor.
                var upgrades = who.GetSMI<BionicUpgradesMonitor.Instance>();
                if (upgrades != null)
                    foreach (var slot in upgrades.upgradeComponentSlots) slot.UnsubscribeFromInstalledUpgradeAssignable();
                who.GetSoleOwner().UnassignAll();
                PassengerData.RemoveInternals(who.gameObject);
                Util.KDestroyGameObject(who.gameObject);
                return bytes;
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[InterdimensionalLink] Departure: " + ex);
                Problem = L.PassengerFailed;
                return null;
            }
        }

        public bool CanDeliver(int lane, string item) => PassengerData.Prefab(item) != null &&
            !Grid.Solid[cell] && !Grid.Solid[Grid.CellAbove(cell)] && Grid.Solid[Grid.CellBelow(cell)];

        public bool Deliver(int lane, string item, byte[] data)
        {
            if (!CanDeliver(lane, item)) return false;
            try
            {
                var who = PassengerData.Load(PassengerData.Prefab(item), data, cell);
                LastArrival = who.GetProperName();
                Problem = null;
                return true;
            }
            catch (Exception ex)
            {
                if (Problem != L.PassengerFailed) Debug.LogWarning("[InterdimensionalLink] Arrival: " + ex);
                Problem = L.PassengerFailed;
                return false;
            }
        }
    }

    // Restore only portable state on a fresh local prefab. Chores, navigation,
    // assignments, schedule and world coordinates belong to the origin colony.
    internal static class PassengerData
    {
        static readonly Type[] portable = {
            typeof(MinionIdentity), typeof(PrimaryElement), typeof(Traits), typeof(AttributeLevels),
            typeof(MinionResume), typeof(Effects), typeof(Accessorizer), typeof(WearableAccessorizer),
            typeof(ConsumableConsumer), typeof(ChoreConsumer)
        };

        public static GameObject Prefab(string ticket)
        {
            if (ticket == null) return null;
            int split = ticket.IndexOf('/');
            if (split <= 0 || !Guid.TryParseExact(ticket.Substring(split + 1), "N", out _)) return null;
            string id = ticket.Substring(0, split);
            return id == MinionConfig.ID || id == BionicMinionConfig.ID ? Assets.GetPrefab(new Tag(id)) : null;
        }

        public static byte[] Save(MinionIdentity who)
        {
            using (var stream = new MemoryStream())
            using (var w = new BinaryWriter(stream))
            {
                foreach (var type in portable) Serializer.SerializeTypeless(who.GetComponent(type), w);
                who.GetComponent<MinionModifiers>().Serialize(w);
                if (who.model == BionicMinionConfig.MODEL) SaveBionic(who, w);
                return stream.ToArray();
            }
        }

        public static MinionIdentity Load(GameObject prefab, byte[] data, int cell)
        {
            var go = Util.KInstantiate(prefab, Grid.CellToPosCBC(cell, Grid.SceneLayer.Move));
            try
            {
                go.SetActive(true);
                var who = go.GetComponent<MinionIdentity>();
                using (var r = new KBinaryReader(new MemoryStream(data, false)))
                {
                    Cargo.Restoring = true;
                    foreach (var type in portable)
                    {
                        Cargo.LocalMapping(type).Deserialize(go.GetComponent(type), r);
                        if (type == typeof(MinionIdentity))
                        {
                            // Never resolve an origin proxy against the destination's object IDs.
                            who.assignableProxy = new Ref<MinionAssignablesProxy>();
                            if (who.model != prefab.PrefabID() || Db.Get().Personalities.Get(who.personalityResourceId) == null)
                                throw new InvalidDataException();
                            who.arrivalTime = GameClock.Instance.GetCycle();
                        }
                    }
                    go.GetComponent<MinionModifiers>().Deserialize(r);
                    if (who.model == BionicMinionConfig.MODEL) LoadBionic(go, r);
                    if (!r.IsFinished) throw new InvalidDataException();
                }
                Cargo.Restoring = false;
                who.ValidateProxy();
                foreach (var component in go.GetComponents<KMonoBehaviour>()) component.Spawn();
                return who;
            }
            catch
            {
                RemoveInternals(go);
                Util.KDestroyGameObject(go);
                throw;
            }
            finally { Cargo.Restoring = false; }
        }

        static bool Internal(Storage s) => s.storageID == GameTags.StoragesIds.BionicBatteryStorage ||
            s.storageID == GameTags.StoragesIds.BionicUpgradeStorage || s.storageID == GameTags.StoragesIds.BionicOxygenTankStorage;

        public static void RemoveInternals(GameObject go)
        {
            foreach (var s in go.GetComponents<Storage>())
                if (Internal(s)) s.ConsumeAllIgnoringDisease();
        }

        // The stock stored-minion hooks record whether starting supplies have already
        // been issued and which booster occupies each slot. No origin slot IDs travel.
        static readonly Type[] monitors = { typeof(BionicBatteryMonitor.Instance), typeof(BionicUpgradesMonitor.Instance),
            typeof(BionicOxygenTankMonitor.Instance) };

        static bool Compatible(Storage s, GameObject item)
        {
            if (!item || !item.GetComponent<PrimaryElement>()) return false;
            if (s.storageID == GameTags.StoragesIds.BionicBatteryStorage) return item.GetComponent<Electrobank>();
            if (s.storageID == GameTags.StoragesIds.BionicUpgradeStorage) return item.GetComponent<BionicUpgradeComponent>();
            return false;
        }

        static void SaveBionic(MinionIdentity who, BinaryWriter w)
        {
            var holder = who.GetComponent<MinionStorageDataHolder>();
            holder.OnCopyBegins?.Invoke(null);
            foreach (var type in monitors)
                Serializer.SerializeTypeless(holder.Internal_GetDataPack(type.ToString()).PeekData(), w);
            foreach (var s in who.GetComponents<Storage>())
            {
                if (!Internal(s)) continue;
                if (s.items.Count > 64) throw new InvalidDataException();
                w.Write(s.items.Count);
                foreach (var item in s.items)
                {
                    var primary = item.GetComponent<PrimaryElement>();
                    if (s.storageID == GameTags.StoragesIds.BionicOxygenTankStorage)
                    {
                        if (!primary.Element.IsGas) throw new InvalidDataException();
                        w.Write((int)primary.ElementID);
                        w.Write(primary.Mass);
                        w.Write(primary.Temperature);
                        w.Write(primary.DiseaseIdx);
                        w.Write(primary.DiseaseCount);
                        continue;
                    }
                    if (!Compatible(s, item)) throw new InvalidDataException();
                    w.Write(item.PrefabID().Name);
                    Serializer.SerializeTypeless(primary, w);
                    var bank = item.GetComponent<Electrobank>();
                    if (bank) Serializer.SerializeTypeless(bank, w);
                }
            }
        }

        static void LoadBionic(GameObject go, KBinaryReader r)
        {
            var holder = go.GetComponent<MinionStorageDataHolder>();
            foreach (var type in monitors)
            {
                var data = new MinionStorageDataHolder.DataPackData();
                Cargo.LocalMapping(data.GetType()).Deserialize(data, r);
                if (data.Bools?.Length != (type == typeof(BionicBatteryMonitor.Instance) ? 2 : 1) ||
                    (type == typeof(BionicUpgradesMonitor.Instance) && data.Tags?.Length != BionicUpgradesMonitor.MAX_POSSIBLE_SLOT_COUNT))
                    throw new InvalidDataException();
                holder.Internal_UpdateData(type.ToString(), data);
                holder.Internal_GetDataPack(type.ToString()).SetData(data, true);
            }
            foreach (var s in go.GetComponents<Storage>())
            {
                if (!Internal(s)) continue;
                int count = r.ReadInt32();
                if (count < 0 || count > 64) throw new InvalidDataException();
                for (int i = 0; i < count; i++)
                {
                    if (s.storageID == GameTags.StoragesIds.BionicOxygenTankStorage)
                    {
                        var element = ElementLoader.FindElementByHash((SimHashes)r.ReadInt32());
                        float mass = r.ReadSingle(), temperature = r.ReadSingle();
                        byte disease = r.ReadByte();
                        int germs = r.ReadInt32();
                        if (element == null || !element.IsGas || !(mass > 0 && mass <= s.capacityKg) ||
                            !(temperature > 0 && temperature <= 10000) || germs < 0 ||
                            (disease != byte.MaxValue && disease >= Db.Get().Diseases.Count)) throw new InvalidDataException();
                        s.AddElement(element.id, mass, temperature, disease, germs, do_disease_transfer: false);
                        continue;
                    }
                    string name = r.ReadString();
                    if (!Cargo.ValidTag(name)) throw new InvalidDataException();
                    var prefab = Assets.GetPrefab(new Tag(name));
                    if (!Compatible(s, prefab)) throw new InvalidDataException();
                    var item = Util.KInstantiate(prefab, go.transform.position);
                    try
                    {
                        item.SetActive(true);
                        var primary = item.GetComponent<PrimaryElement>();
                        Cargo.LocalMapping(typeof(PrimaryElement)).Deserialize(primary, r);
                        if (primary.ElementID != prefab.GetComponent<PrimaryElement>().ElementID) throw new InvalidDataException();
                        var bank = item.GetComponent<Electrobank>();
                        if (bank) Cargo.LocalMapping(typeof(Electrobank)).Deserialize(bank, r);
                        s.Store(item, hide_popups: true, do_disease_transfer: false);
                    }
                    catch { Util.KDestroyGameObject(item); throw; }
                }
            }
        }
    }
}
