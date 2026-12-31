using System;
using UnityEngine;

namespace CrewSync
{
    /// <summary>
    /// For another mod on this PC that draws a page for the jammer. The crew system has one trigger for all jamming pods, and one
    /// target. This carries a switch that stays on and a target for each pod to the PC that flies the aircraft, and brings back
    /// what the pods really do there. Only simple types, so the other mod can find this by name and needs no copy of it.
    /// </summary>
    public static class SharedJammer
    {
        /// <summary>Another number when one of the others gets another meaning.</summary>
        public static int Version => 1;

        /// <summary>The most targets one order may have.</summary>
        public const int Most = Messages.MostPods;

        internal static readonly PodNews In = new PodNews();
        private static readonly Repeated Out = new Repeated(0.05f, 0.5f);
        private static uint _aircraft;
        private static bool _on;

        /// <summary>
        /// Whether an order gets as far as the host. The pilot's PC needs CrewSync 0.3.0 as well. That it has it shows in
        /// <see cref="Latest"/>, which has news every second then.
        /// </summary>
        public static bool Connected => Sync.PassesJammer;

        /// <summary>
        /// What this player wants from the jamming pods now. To be called on every frame for as long as they sit at the jammer,
        /// also while it's off: the trigger goes by the same targets then. When the calls stop, the pods stop 3 seconds later. The host and the pilot's PC only do it for
        /// whoever the pilot has handed the jammer.
        /// </summary>
        /// <param name="aircraft">The number of the aircraft's persistent id.</param>
        /// <param name="on">Jam, for as long as this is true.</param>
        /// <param name="targets">The most important one first. The first pod takes the first, the next pod the next. With fewer targets than pods, they start again at the first.</param>
        public static void Order(uint aircraft, bool on, uint[] targets)
        {
            if (targets == null || targets.Length > Most)
                throw new ArgumentException("A jammer's order has at most " + Most + " targets.");
            // Switching it off never has to wait, because it may be the last call.
            if (aircraft != _aircraft || (_on && !on))
                Out.Again();
            (_aircraft, _on) = (aircraft, on);
            if (Out.Due(on, targets, Time.unscaledTime))
                Sync.Order(new SyncJam { Aircraft = aircraft, On = on, Targets = (uint[])targets.Clone() });
        }

        /// <summary>What each pod does on the PC that flies the aircraft: the target it's jamming, or 0. Null when nothing has come in.</summary>
        /// <param name="age">Seconds since then.</param>
        public static uint[]? Latest(uint aircraft, out float age) => In.Get(aircraft, Time.unscaledTime, out age);

        internal static void Forget()
        {
            In.Clear();
            Out.Again();
        }
    }
}
