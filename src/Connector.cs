using System;
using System.Runtime.Serialization;
using HarmonyLib;
using KSerialization;
using TUNING;
using UnityEngine;

[assembly: System.Reflection.AssemblyVersion("0.3.0.0")]

namespace InterdimensionalLink
{
    public sealed class LinkMod : KMod.UserMod2
    {
        public override void OnLoad(Harmony harmony)
        {
            base.OnLoad(harmony);
            Debug.Log("[InterdimensionalLink] Loaded " + typeof(LinkMod).Assembly.GetName().Version);
        }
    }

    [HarmonyPatch(typeof(GeneratedBuildings), nameof(GeneratedBuildings.LoadGeneratedBuildings))]
    internal static class RegisterBuilding
    {
        static void Prefix()
        {
            string code = Localization.GetLocale()?.Code;
            L.SetLanguage(string.IsNullOrEmpty(code) ? Localization.GetCurrentLanguageCode() : code);
            Register(LinkConfig.ID, L.Name, L.Description, L.Effect, "GasReservoir");
            Register(TeleporterConfig.ID, L.Teleporter, L.Description, L.TeleporterEffect, LinkConfig.ID);
        }

        static void Register(string id, string name, string desc, string effect, string after)
        {
            string k = "STRINGS.BUILDINGS.PREFABS." + id.ToUpperInvariant() + ".";
            Strings.Add(k + "NAME", name);
            Strings.Add(k + "DESC", desc);
            Strings.Add(k + "EFFECT", effect);
            BUILDINGS.PLANSUBCATEGORYSORTING[id] = "storage";
            ModUtil.AddBuildingToPlanScreen("Base", id, "storage", after);
        }
    }

    public sealed class LinkConfig : IBuildingConfig
    {
        public const string ID = "InterdimensionalLink";
        internal static readonly ConduitType[] Types = { ConduitType.Gas, ConduitType.Liquid, ConduitType.Solid };
        internal static CellOffset Offset(int lane, bool output) => new CellOffset(output ? 1 : -1, 2 - lane);

        public override BuildingDef CreateBuildingDef()
        {
            var def = BuildingTemplates.CreateBuildingDef(ID, 3, 4, "interdimensional_link_kanim", 100, 10f,
                new[] { 1f }, MATERIALS.ALL_METALS, 1600f, BuildLocationRule.OnFloor,
                BUILDINGS.DECOR.NONE, NOISE_POLLUTION.NONE);
            GeneratedBuildings.RegisterWithOverlay(OverlayScreen.GasVentIDs, ID);
            GeneratedBuildings.RegisterWithOverlay(OverlayScreen.LiquidVentIDs, ID);
            GeneratedBuildings.RegisterWithOverlay(OverlayScreen.SolidConveyorIDs, ID);
            GeneratedBuildings.RegisterWithOverlay(OverlayScreen.WireIDs, ID);
            def.RequiresPowerInput = def.RequiresPowerOutput = true;
            def.AddLogicPowerPort = false;
            def.PowerInputOffset = new CellOffset(-1, 3);
            def.PowerOutputOffset = new CellOffset(1, 3);
            def.EnergyConsumptionWhenActive = def.GeneratorWattageRating = Lanes.Watts;
            def.GeneratorBaseCapacity = Lanes.MaxJoules;
            def.Overheatable = false;
            def.Floodable = false;
            def.DefaultAnimState = "idle";
            return def;
        }

        public override void ConfigureBuildingTemplate(GameObject go, Tag prefabTag)
        {
            go.AddOrGet<Klei.AI.Modifiers>();
            go.AddOrGet<LinkPowerInput>();
            go.AddOrGet<LinkPowerOutput>();
        }

        static void Ports(GameObject go)
        {
            for (int i = 0; i < Types.Length; i++)
            {
                go.AddComponent<ConduitSecondaryInput>().portInfo = new ConduitPortInfo(Types[i], Offset(i, false));
                go.AddComponent<ConduitSecondaryOutput>().portInfo = new ConduitPortInfo(Types[i], Offset(i, true));
            }
            go.AddOrGet<BuildingCellVisualizer>();
        }
        public override void DoPostConfigurePreview(BuildingDef def, GameObject go) => Ports(go);
        public override void DoPostConfigureUnderConstruction(GameObject go) => Ports(go);
        public override void DoPostConfigureComplete(GameObject go)
        {
            // The power ports are optional. BuildingLoader adds this for every power input.
            UnityEngine.Object.DestroyImmediate(go.GetComponent<RequireInputs>());
            Ports(go);
            go.AddOrGet<Notifier>();
            go.AddOrGet<Connector>();
        }
    }

    [SerializationConfig(MemberSerialization.OptIn)]
    public sealed class Connector : KMonoBehaviour, ISim33ms
    {
        [Serialize] string identity;
        [Serialize] byte[] journal;
        static Hub hub;
        static int pumped = -1;
        internal Peer Link { get; private set; }
        internal PortAdapter Ports { get; private set; }
        internal PassengerPort Passengers { get; private set; }
        Operational operational;
        Deconstructable dismantle;
        KBatchedAnimController anim;
        Notifier notifier;
        Notification request;
        Device notified;
        bool locked;
        string state;
        internal static double Now => Time.realtimeSinceStartup;
        internal bool Active => operational.IsOperational && !dismantle.IsMarkedForDeconstruction();

        protected override void OnSpawn()
        {
            base.OnSpawn();
            if (hub == null)
                hub = new Hub(Hash.SDBMLower(KleiVersion.ChangeList + "/" + DlcManager.GetActiveContentLetters() +
                    "/" + typeof(Game).Assembly.ManifestModule.ModuleVersionId), steam: SteamTransport.Create());
            if (string.IsNullOrEmpty(identity)) identity = Guid.NewGuid().ToString("N");
            operational = GetComponent<Operational>();
            dismantle = GetComponent<Deconstructable>();
            anim = GetComponent<KBatchedAnimController>();
            notifier = GetComponent<Notifier>();
            bool teleport = gameObject.PrefabID() == TeleporterConfig.ID;
            if (teleport) Passengers = new PassengerPort(this);
            else Ports = new PortAdapter(gameObject);
            Link = new Peer(hub, Guid.Parse(identity), Environment.MachineName,
                (IPorts)Passengers ?? Ports, Journal.Restore(journal), teleport ? DeviceKind.Teleporter : DeviceKind.Link);
            LockCargo();
        }

        [OnSerializing]
        void SaveCargo()
        {
            if (Link != null) journal = Link.Book.Save();
        }

        protected override void OnCleanUp()
        {
            ShowRequest(null);
            Passengers?.Cancel();
            if (Link != null && hub != null)
            {
                hub.Remove(Link);
                if (hub.Count == 0) { hub.Dispose(); hub = null; }
                Link = null;
            }
            if (Game.Instance != null) Ports?.Detach();
            base.OnCleanUp();
        }

        void ShowRequest(Device incoming)
        {
            if (incoming == notified) return;
            if (request != null && notifier) notifier.Remove(request);
            request = null;
            notified = null;
            if (incoming == null || !notifier || !NotificationManager.Instance || !NotificationScreen.Instance) return;
            // ONI groups entries by title. Identify the target, and let the native
            // click handler switch worlds, move the camera and select the building.
            string title = L.Request + " #" + Link.Short + "  " + incoming.Label;
            request = new Notification(title, NotificationType.Neutral, (list, data) => L.RequestTip,
                expires: false, delay: 0f, click_focus: transform, volume_attenuation: false);
            notifier.Add(request);
            if (request.Notifier != null) notified = incoming;
            else request = null;
        }

        void LockCargo()
        {
            if (locked == Link.Book.Busy) return;
            locked = !locked;
            dismantle.SetAllowDeconstruction(!locked);
        }

        // Real time keeps invitations and heartbeats working while the colony is paused.
        void Update()
        {
            if (Link == null || hub == null) return;
            double now = Now;
            if (pumped != Time.frameCount) { pumped = Time.frameCount; hub.Pump(now); }
            Passengers?.CheckSession();
            LockCargo();
            ShowRequest(Link.Incoming);
            string next = Link.Partner == null ? "idle" : "connected";
            if (Link.Pipes != null)
                foreach (var channel in Link.Pipes)
                    if (now - channel.LastFlow < .85) next = "working";
            if (next != state) { state = next; anim.Play(state, KAnim.PlayMode.Loop); }
        }

        public void Sim33ms(float dt)
        {
            Ports?.RefreshEndpoints();
            if (Link?.Pipes == null) return;
            bool active = Active;
            double now = Now;
            foreach (var channel in Link.Pipes) channel.Simulate(now, active);
            LockCargo();
        }
    }
}
