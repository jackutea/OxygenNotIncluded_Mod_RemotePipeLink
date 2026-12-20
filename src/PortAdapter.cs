using System;
using System.IO;
using System.Collections.Generic;
using System.Text;
using HarmonyLib;
using KSerialization;
using UnityEngine;

namespace InterdimensionalLink
{
    internal sealed class PortAdapter : IPorts
    {
        internal readonly int[] Input = new int[3], Output = new int[3];
        readonly FlowUtilityNetwork.NetworkItem[] ends = new FlowUtilityNetwork.NetworkItem[6];
        readonly LinkPowerInput powerIn;
        readonly LinkPowerOutput powerOut;
        static SolidConduitFlow Rail => Game.Instance.solidConduitFlow;
        static ConduitFlow Flow(int i) => Conduit.GetFlowManager(LinkConfig.Types[i]);
        internal string Problem;
        public PortAdapter(GameObject go)
        {
            powerIn = go.GetComponent<LinkPowerInput>();
            powerOut = go.GetComponent<LinkPowerOutput>();
            int cell = Grid.PosToCell(go);
            for (int i = 0; i < 3; i++)
            {
                Input[i] = Grid.OffsetCell(cell, LinkConfig.Offset(i, false));
                Output[i] = Grid.OffsetCell(cell, LinkConfig.Offset(i, true));
                ends[i] = new FlowUtilityNetwork.NetworkItem(LinkConfig.Types[i], Endpoint.Sink, Input[i], go);
                ends[i + Input.Length] = new FlowUtilityNetwork.NetworkItem(LinkConfig.Types[i], Endpoint.Source, Output[i], go);
            }
            RefreshEndpoints();
        }

        static IUtilityNetworkMgr Network(ConduitType type) => type == ConduitType.Solid
            ? Game.Instance.solidConduitSystem : Conduit.GetNetworkManager(type);

        // Only a dead end is a port. Two or more physical connections mean
        // through traffic, including corners and branches. Ignore planned pipes.
        internal static bool Through(UtilityConnections connections)
        {
            int bits = (int)connections;
            return (bits & (bits - 1)) != 0;
        }

        internal void RefreshEndpoints()
        {
            foreach (var end in ends)
            {
                var net = Network(end.ConduitType);
                object current = net.GetEndpoint(end.Cell);
                if (Through(net.GetConnections(end.Cell, true)))
                {
                    if (current == end) net.RemoveFromNetworks(end.Cell, end, true);
                }
                else if (current == null) net.AddToNetworks(end.Cell, end, true);
            }
        }

        internal void Detach()
        {
            foreach (var end in ends)
            {
                var net = Network(end.ConduitType);
                if (net.GetEndpoint(end.Cell) == end) net.RemoveFromNetworks(end.Cell, end, true);
            }
        }

        bool IsPort(int index)
        {
            var end = ends[index];
            return Network(end.ConduitType).GetEndpoint(end.Cell) == end;
        }

        bool Attached(int lane) => lane == 2 ? Rail.HasConduit(Output[lane]) : Flow(lane).HasConduit(Output[lane]);
        bool Empty(int lane) => lane == 2 ? Rail.IsConduitEmpty(Output[lane]) : Flow(lane).IsConduitEmpty(Output[lane]);

        public string InputState(int lane, string sending)
        {
            if (lane == Lanes.Power) return powerIn.HasWire ? sending : L.Unwired;
            return IsPort(lane) ? sending : L.Through;
        }

        public string OutputState(int lane)
        {
            if (lane == Lanes.Power) return !powerOut.Wired ? L.Unwired : powerOut.CanReceive() ? L.Ready : L.Standby;
            if (!IsPort(lane + Input.Length)) return L.Through;
            if (!Attached(lane)) return L.NoLine;
            return Empty(lane) ? L.Ready : L.Blocked;
        }

        public bool CanDeliver(int lane, string item)
        {
            if (lane == Lanes.Power) return item == Lanes.Electricity && powerOut.CanReceive();
            if (!IsPort(lane + Input.Length) || !Attached(lane) || !Empty(lane)) return false;
            if (lane == 2) return Cargo.Prefab(item) != null;
            if (!int.TryParse(item, out var hash)) return false;
            var e = ElementLoader.FindElementByHash((SimHashes)hash);
            return e != null && (lane == 0 ? e.IsGas : e.IsLiquid);
        }

        public string Peek(int lane)
        {
            if (lane == Lanes.Power) return powerIn.HasWire ? Lanes.Electricity : null;
            if (!IsPort(lane)) return null;
            int c = Input[lane];
            if (lane == 2)
            {
                if (!Rail.HasConduit(c) || Rail.IsConduitEmpty(c)) return null;
                var p = Rail.GetPickupable(Rail.GetContents(c).pickupableHandle);
                if (p == null || p.GetComponent<SaveLoadRoot>() == null) return null;
                string tag = p.GetComponent<KPrefabID>().GetSaveLoadTag().Name;
                return Cargo.ValidTag(tag) ? tag : null;
            }
            var flow = Flow(lane);
            if (!flow.HasConduit(c)) return null;
            var contents = flow.GetContents(c);
            if (contents.mass <= 0 || contents.mass > (lane == 0 ? 1f : 10f)) return null;
            return ((int)contents.element).ToString();
        }

        public byte[] Take(int lane, string item)
        {
            if (lane == Lanes.Power || Peek(lane) != item) return null;
            int c = Input[lane];
            if (lane == 2)
            {
                var pickup = Rail.GetPickupable(Rail.GetContents(c).pickupableHandle);
                byte[] bytes;
                try { bytes = Cargo.Save(pickup); }
                catch (Exception ex) { Problem = L.SaveFailed; Debug.LogWarning("[InterdimensionalLink] " + ex); return null; }
                if (bytes.Length > Channel.Limit) { Problem = L.TooLarge; return null; }
                if (Rail.RemovePickupable(c) == null) return null;
                Util.KDestroyGameObject(pickup.gameObject);
                Problem = null;
                return bytes;
            }
            var flow = Flow(lane);
            var x = flow.GetContents(c);
            if (!ValidFluid(lane, x.mass, x.temperature, x.diseaseIdx, x.diseaseCount)) return null;
            using (var stream = new MemoryStream())
            using (var w = new BinaryWriter(stream))
            {
                w.Write(x.mass);
                w.Write(x.temperature);
                w.Write(x.diseaseIdx);
                w.Write(x.diseaseCount);
                byte[] data = stream.ToArray();
                return flow.RemoveElement(c, x.mass).mass == x.mass ? data : null;
            }
        }

        static bool ValidFluid(int lane, float kg, float temp, byte disease, int count) =>
            kg > 0 && kg <= (lane == 0 ? 1f : 10f) && temp > 0 && temp <= 10000 &&
            count >= 0 && ((count == 0 && disease == byte.MaxValue) || disease < Db.Get().Diseases.Count);

        public bool Deliver(int lane, string item, byte[] data)
        {
            if (!CanDeliver(lane, item)) return false;
            if (lane == Lanes.Power)
            {
                if (!Lanes.ValidPower(data)) return false;
                powerOut.Receive(BitConverter.ToSingle(data, 0));
                return true;
            }
            int c = Output[lane];
            if (lane == 2)
            {
                try
                {
                    Cargo.LoadOntoRail(Cargo.Prefab(item), data, c);
                    Problem = null;
                    return true;
                }
                catch (Exception ex)
                {
                    if (Problem == null) Debug.LogWarning("[InterdimensionalLink] " + ex);
                    Problem = L.InvalidCargo;
                    return false;
                }
            }
            if (data.Length != 13) return false;
            using (var r = new BinaryReader(new MemoryStream(data)))
            {
                float kg = r.ReadSingle(), temp = r.ReadSingle();
                byte disease = r.ReadByte();
                int count = r.ReadInt32();
                if (!ValidFluid(lane, kg, temp, disease, count)) return false;
                var flow = Flow(lane);
                // An empty output cell is claimed atomically, without rounding germ counts on merging.
                flow.SetContents(c, new ConduitFlow.ConduitContents((SimHashes)int.Parse(item), kg, temp, disease, count));
                return true;
            }
        }
    }

    // Like SolidConduitSerializer, preserve the actual pickupable, its components, modifiers and
    // state machines. Do not transfer world coordinates, type directories or the sender's object ID.
    internal static class Cargo
    {
        [ThreadStatic] internal static bool Restoring;
        static readonly Dictionary<Type, DeserializationMapping> mappings = new Dictionary<Type, DeserializationMapping>();
        static readonly System.Action<GameObject, IReader> load =
            (System.Action<GameObject, IReader>)Delegate.CreateDelegate(typeof(System.Action<GameObject, IReader>),
                AccessTools.Method(typeof(SaveLoadRoot), "LoadInternal"));

        public static bool ValidTag(string name)
        {
            if (string.IsNullOrEmpty(name) || name.Length > 160) return false;
            foreach (char ch in name)
                if (ch < ' ' || ch > '~') return false;
            return true;
        }

        public static GameObject Prefab(string tag)
        {
            if (!ValidTag(tag)) return null;
            var prefab = SaveLoader.Instance.saveManager.GetPrefab(new Tag(tag));
            if (prefab == null || prefab.GetComponent<KPrefabID>().GetSaveLoadTag().Name != tag ||
                !prefab.GetComponent<Pickupable>() || !prefab.GetComponent<SaveLoadRoot>() ||
                prefab.GetComponent<Building>() || prefab.GetComponent<MinionIdentity>()) return null;
            return prefab;
        }

        public static byte[] Save(Pickupable p)
        {
            using (var s = new MemoryStream())
            using (var w = new BinaryWriter(s))
            {
                var scale = p.transform.localScale;
                w.Write(scale.x);
                w.Write(scale.y);
                w.Write(scale.z);
                p.GetComponent<SaveLoadRoot>().SaveWithoutTransform(w);
                return s.ToArray();
            }
        }

        // Only let the selected local prefab read bounded component blocks.
        static void CheckComponents(GameObject prefab, BinaryReader r)
        {
            long start = r.BaseStream.Position;
            var types = new List<string>();
            foreach (var c in prefab.GetComponents<KMonoBehaviour>())
                if (!c.GetType().IsDefined(typeof(SkipSaveFileSerialization), false))
                    types.Add(c.GetType().ToString());
            int n = r.ReadInt32();
            if (n < 1 || n > 256) throw new InvalidDataException();
            bool identity = false, pickup = false;
            for (int i = 0; i < n; i++)
            {
                int len = r.ReadInt32();
                if (len < 1 || len > 512) throw new InvalidDataException();
                string name = Encoding.UTF8.GetString(r.ReadBytes(len));
                if (!types.Remove(name))
                    throw new InvalidDataException("Different component: " + name);
                identity |= name == nameof(KPrefabID);
                pickup |= name == nameof(Pickupable);
                len = r.ReadInt32();
                if (len < 0 || len > r.BaseStream.Length - r.BaseStream.Position) throw new InvalidDataException();
                r.BaseStream.Position += len;
            }
            if (!identity || !pickup || r.BaseStream.Position != r.BaseStream.Length) throw new InvalidDataException();
            r.BaseStream.Position = start;
        }

        public static void LoadOntoRail(GameObject prefab, byte[] data, int cell)
        {
            using (var reader = new KBinaryReader(new MemoryStream(data, false)))
            {
                Vector3 scale = new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
                if (!(scale.sqrMagnitude <= 300f)) throw new InvalidDataException();

                var go = Util.KInstantiate(prefab, Grid.CellToPosCCC(cell, Grid.SceneLayer.SolidConduitContents),
                    Quaternion.identity, initialize_id: false);
                go.transform.localScale = scale;
                try
                {
                    Restoring = true;
                    go.SetActive(true);
                    CheckComponents(go, reader);
                    load(go, reader);
                    if (!reader.IsFinished) throw new InvalidDataException();
                    var p = go.GetComponent<Pickupable>();
                    Game.Instance.solidConduitFlow.AddPickupable(cell, p);
                    foreach (var component in go.GetComponents<KMonoBehaviour>()) component.Spawn();
                }
                catch
                {
                    var rail = Game.Instance.solidConduitFlow;
                    if (rail.GetPickupable(rail.GetContents(cell).pickupableHandle) == go.GetComponent<Pickupable>())
                        rail.RemovePickupable(cell);
                    Util.KDestroyGameObject(go);
                    throw;
                }
                finally { Restoring = false; }
            }
        }

        internal static DeserializationMapping LocalMapping(Type type)
        {
            if (mappings.TryGetValue(type, out var result)) return result;
            var source = Manager.GetSerializationTemplate(type);
            using (var ms = new MemoryStream())
            using (var writer = new BinaryWriter(ms))
            {
                source.SerializeTemplate(writer);
                var dest = new DeserializationTemplate(type.GetKTypeString(), new FastReader(ms.ToArray()));
                return mappings[type] = new DeserializationMapping(dest, source);
            }
        }
    }

    [HarmonyPatch(typeof(Manager), nameof(Manager.GetDeserializationMapping), typeof(Type))]
    internal static class CargoMapping
    {
        static bool Prefix(Type __0, ref DeserializationMapping __result)
        {
            if (!Cargo.Restoring) return true;
            __result = Cargo.LocalMapping(__0);
            return false;
        }
    }

    [HarmonyPatch(typeof(Manager), nameof(Manager.HasDeserializationMapping))]
    internal static class CargoHasMapping
    {
        static bool Prefix(ref bool __result)
        {
            if (!Cargo.Restoring) return true;
            __result = true;
            return false;
        }
    }

    [HarmonyPatch(typeof(KPrefabID), "OnDeserializedMethod")]
    internal static class LocalInstance
    {
        static void Prefix(KPrefabID __instance)
        {
            if (Cargo.Restoring) __instance.InstanceID = KPrefabID.GetUniqueID();
        }
    }
}


