using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using KSerialization;

namespace InterdimensionalLink
{
    // Use the game's normal consumer registration and sorting. Its default
    // PoweredFlag would disable the other three lanes on an unwired building.
    public sealed class LinkPowerInput : EnergyConsumer, IEnergyConsumer
    {
        Connector connector;
        float supplied;
        public override bool IsPowered { get; protected set; }

        protected override void OnSpawn()
        {
            connector = GetComponent<Connector>();
            base.OnSpawn();
        }

        float IEnergyConsumer.WattsUsed => connector && connector.Link?.Pipes != null &&
            connector.Active && HasWire && connector.Link.Pipes[Lanes.Power].CanDrawPower(Connector.Now)
            ? Lanes.Watts : 0f;

        internal void Supplied(float joules) => supplied += joules;

        public override void SetConnectionStatus(CircuitManager.ConnectionStatus status)
        {
            IsPowered = status == CircuitManager.ConnectionStatus.Powered;
            if (supplied <= 0f) return;
            connector.Link?.Pipes?[Lanes.Power].CommitPower(supplied);
            supplied = 0f;
        }
    }

    // The circuit can draw from several generators and batteries in one tick.
    // Both methods return the unmet part of the request. Never count a nominal
    // wattage or a Powered status as energy actually removed from the grid.
    [HarmonyPatch]
    internal static class MeasureLinkPower
    {
        static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(CircuitManager), "PowerFromGenerator");
            yield return AccessTools.Method(typeof(CircuitManager), "PowerFromBatteries");
        }

        // The game rewrites its first argument while subtracting the supply.
        static void Prefix(float __0, out float __state) => __state = __0;

        static void Postfix(float __state, IEnergyConsumer __2, float __result)
        {
            if (__2 is LinkPowerInput input && __state > __result) input.Supplied(__state - __result);
        }
    }

    [SerializationConfig(MemberSerialization.OptIn)]
    public sealed class LinkPowerOutput : Generator
    {
        [Serialize] float queued;
        LinkPowerInput input;

        protected override void OnSpawn()
        {
            input = GetComponent<LinkPowerInput>();
            showConnectedConsumerStatusItems = false;
            base.OnSpawn();
            operational.SetFlag(generatorConnectedFlag, true);
        }

        internal bool Wired => CircuitID != CircuitManager.INVALID_ID &&
            Grid.Objects[PowerCell, (int)ObjectLayer.Wire] != null;

        internal bool CanReceive()
        {
            if (!Wired || queued > 0 || JoulesAvailable >= Capacity) return false;
            var circuits = Game.Instance.circuitManager;
            ushort id = CircuitID;
            // A bare wire or our own input on a loop is not a recipient.
            foreach (var battery in circuits.GetBatteriesOnCircuit(id))
                if (battery.JoulesAvailable < battery.Capacity) return true;
            foreach (var transformer in circuits.GetTransformersOnCircuit(id))
                if (transformer.JoulesAvailable < transformer.Capacity) return true;
            foreach (var consumer in circuits.GetConsumersOnCircuit(id))
                if (!ReferenceEquals(consumer, input) && (consumer.WattsUsed > 0 || JoulesAvailable <= 0)) return true;
            return false;
        }

        internal void Receive(float joules) => queued = joules;

        public override bool IsProducingPower() => Wired && JoulesAvailable > 0;

        public override void EnergySim200ms(float dt)
        {
            // Keep partially used packets across ticks. No output-wire flag on
            // Operational: the input and material ports must work independently.
            if (!operational.IsOperational || !Wired || queued <= 0) return;
            float amount = System.Math.Min(queued, Capacity - JoulesAvailable);
            if (amount <= 0) return;
            GenerateJoules(amount);
            queued -= amount;
        }
    }
}
