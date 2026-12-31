using System;
using System.Collections.Generic;

namespace PilotRadio
{
    /// <summary>
    /// Who a call is for. Flight only comes from players with 0.2.0, which had a second radio. The host still passes it on for them, and here
    /// it's heard on the one radio there is.
    /// </summary>
    internal enum Net : byte { Intercom, Team, Flight }

    /// <summary>One player as the host sees them. An aircraft of 0 is none, a flight of 0 isn't chosen yet.</summary>
    internal readonly struct Person
    {
        public readonly uint Id, Side, Aircraft;
        public readonly byte Flight;
        public Person(uint id, uint side, uint aircraft, byte flight) { Id = id; Side = side; Aircraft = aircraft; Flight = flight; }
    }

    /// <summary>No game code in here, so all of it can be tested.</summary>
    internal static class Rules
    {
        public const int Flights = 8;

        /// <summary>The other side never hears anything.</summary>
        public static bool Hears(Net net, Person from, Person to)
        {
            if (from.Id == to.Id || from.Side != to.Side)
                return false;
            switch (net)
            {
                case Net.Intercom: return from.Aircraft != 0 && from.Aircraft == to.Aircraft;
                case Net.Team: return true;
                case Net.Flight: return from.Flight != 0 && from.Flight == to.Flight;
                default: return false;
            }
        }

        /// <summary>
        /// How clear a call arrives, from 0 to 1. Radio of this kind goes in straight lines, so how high both are counts for more than
        /// how far apart: the horizon is at 4.12 times the root of the height, in km and m.
        /// </summary>
        /// <param name="least">It never gets worse than this. 0 lets a call get lost altogether.</param>
        public static float Clarity(float km, float height, float other, bool behindTerrain, float least)
        {
            float horizon = 4.12f * ((float)Math.Sqrt(Math.Max(height, 2f)) + (float)Math.Sqrt(Math.Max(other, 2f)));
            float far = km / Math.Max(horizon, 8f);
            float clear = 0.95f - 0.3f * Math.Min(km / 150f, 1f);
            if (far > 0.75f)
                clear -= 0.75f * Math.Min((far - 0.75f) / 0.5f, 1f);
            // Close by, enough comes around the hill.
            if (behindTerrain)
                clear -= 0.15f + 0.4f * Math.Min(km / 25f, 1f);
            return Math.Max(least, Math.Max(0f, clear));
        }

        /// <summary>The set that a call is heard on: the intercom or the radio.</summary>
        public static Net SetOf(Net net) => net == Net.Intercom ? Net.Intercom : Net.Team;
    }

    /// <summary>So nobody can flood the host: 25 packets a second are a voice.</summary>
    internal sealed class Tap
    {
        private const float PerSecond = 40f, Most = 60f;
        private readonly Dictionary<uint, (float Left, float At)> _taps = new Dictionary<uint, (float, float)>();

        public bool Take(uint who, float now)
        {
            if (!_taps.TryGetValue(who, out (float Left, float At) tap))
                tap = (Most, now);
            float left = Math.Min(Most, tap.Left + (now - tap.At) * PerSecond);
            bool ok = left >= 1f;
            _taps[who] = (ok ? left - 1f : left, now);
            return ok;
        }

        public void Clear() => _taps.Clear();
    }
}
