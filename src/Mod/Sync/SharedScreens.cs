using System;
using UnityEngine;

namespace CrewSync
{
    /// <summary>
    /// For another mod on this PC that draws a cockpit screen. Whoever sits at a screen decides what's on it, and this carries
    /// that to everyone else aboard, so they can draw the same. Only bytes, which CrewSync doesn't look into, and only simple
    /// types, so the other mod can find this by name and needs no copy of it.
    /// </summary>
    public static class SharedScreens
    {
        /// <summary>Another number when one of the others gets another meaning.</summary>
        public static int Version => 1;

        /// <summary>The most bytes one state may have.</summary>
        public const int Most = Messages.MostState;

        internal static readonly Inbox In = new Inbox();
        internal static readonly Outbox Out = new Outbox();
        internal static uint Aircraft { get; private set; }
        internal static byte Seat { get; private set; }

        /// <summary>Whether what's shared here reaches the others: this PC is the host, or the host passes it on.</summary>
        public static bool Connected => Sync.PassesScreens;

        /// <summary>
        /// What the screen at this player's own seat shows now. To be called on every frame, and it's sent when it changes. The
        /// host only passes it on for the seat this player really has.
        /// </summary>
        /// <param name="aircraft">The number of the aircraft's persistent id.</param>
        /// <param name="seat">As the crew system counts them, from 0 for the pilot.</param>
        public static void Share(uint aircraft, int seat, byte[] state)
        {
            if (state == null || state.Length > Most || seat < 0 || seat > byte.MaxValue)
                throw new ArgumentException("A shared screen needs a seat and at most " + Most + " bytes.");
            if (aircraft != Aircraft || seat != Seat)
                Out.Again();
            Aircraft = aircraft;
            Seat = (byte)seat;
            Out.Put(state, Time.unscaledTime);
        }

        /// <summary>The last state of the screen at someone else's seat, or null. The array isn't used again here.</summary>
        /// <param name="player">Whose it was, by the number the game's network gives a player.</param>
        /// <param name="age">Seconds since it came in. While they're aboard, there's a new one at least every second.</param>
        public static byte[]? Latest(uint aircraft, int seat, out uint player, out float age)
        {
            player = 0;
            age = float.PositiveInfinity;
            return seat < 0 || seat > byte.MaxValue ? null : In.Get(aircraft, (byte)seat, Time.unscaledTime, out player, out age);
        }

        internal static void Forget()
        {
            In.Clear();
            Out.Again();
        }
    }
}
