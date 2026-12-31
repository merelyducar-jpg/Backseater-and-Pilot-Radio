using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using HarmonyLib;
using NuclearOption.Networking;
using UnityEngine;
using UnityEngine.Audio;

namespace PilotRadio
{
    /// <summary>Everything the radio wants to know from the game: which aircraft someone is in, how loud it is in there, and what's between two of them.</summary>
    internal static class World
    {
        private static Aboard? _crew;
        private static int _crewAt = -1;
        private static Aircraft? _known, _jammed;
        private static Place _place;
        private static float _jam, _jamAt = float.NegativeInfinity;

        /// <summary>The crew this player is in, asked once in a frame.</summary>
        public static Aboard? Crew
        {
            get
            {
                if (_crewAt != Time.frameCount)
                {
                    _crewAt = Time.frameCount;
                    _crew = CrewCore.CrewNet.Mine is CrewCore.Crew crew ? Aboard.Of(crew) : (Aboard?)null;
                }
                return _crew;
            }
        }

        /// <summary>The number of this player's side, or 0.</summary>
        public static uint Side => Me is Player me && me.HQ != null ? me.HQ.NetId : 0;

        public static Player? Me => GameManager.GetLocalPlayer(out Player me) && me != null ? me : null;

        /// <summary>The aircraft the player is in, as crew or as its pilot. The crew comes first: whoever rides along may still have one of their own.</summary>
        public static Aircraft? Mine => Crew is Aboard aboard && Find(aboard.Aircraft) is Aircraft shared ? shared : GameManager.GetLocalAircraft(out Aircraft own) && own != null && !own.disabled ? own : null;

        /// <summary>Whether there's anybody at the other end of the intercom.</summary>
        public static bool Crewed => Crew is Aboard aboard && aboard.Crew.Length > 0;

        /// <summary>The aircraft with that number, as long as it flies or could.</summary>
        public static Aircraft? Find(uint id)
        {
            if (id == 0)
                return null;
            UnitRegistry.TryGetUnit(new PersistentID { Id = id }, out Unit unit);
            var there = unit as Aircraft;
            return there == null || there.disabled ? null : there;
        }

        /// <summary>Host: the aircraft someone is in, or 0.</summary>
        public static uint AircraftOf(Player player)
        {
            uint id = player.NetId;
            uint shared = CrewCore.CrewNet.Hosting ? Aboard.With(CrewCore.CrewNet.All, id) : 0;
            return shared != 0 ? shared : player.Aircraft != null && !player.Aircraft.disabled ? player.Aircraft.persistentID.Id : 0;
        }

        /// <summary>What it sounds like in there. If an update has changed the engines, it's a jet, and nobody loses their voice over it.</summary>
        public static Place PlaceOf(Aircraft? aircraft)
        {
            try { return Kind(aircraft); }
            catch (Exception) { return aircraft == null ? Place.Ground : Place.Jet; }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static Place Kind(Aircraft? aircraft)
        {
            if (aircraft == null)
                return Place.Ground;
            if (aircraft != _known)
            {
                _known = aircraft;
                // The type and not the aircraft itself: on the PC that flies it the game takes the parts off it, and the rotor with them.
                GameObject type = aircraft.definition != null && aircraft.definition.unitPrefab != null ? aircraft.definition.unitPrefab : aircraft.gameObject;
                _place = type.GetComponentInChildren<RotorShaft>(true) != null ? Place.Helicopter
                    : type.GetComponentInChildren<ConstantSpeedProp>(true) != null || type.GetComponentInChildren<PropFan>(true) != null ? Place.Prop : Place.Jet;
            }
            return _place;
        }

        /// <summary>From 0 to 1, how loud it is in there: the wind outside and the engines.</summary>
        public static float EffortOf(Aircraft? aircraft)
        {
            try { return Effort(aircraft); }
            catch (Exception) { return aircraft == null ? 0f : 0.6f; }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static float Effort(Aircraft? aircraft)
        {
            if (aircraft == null)
                return 0f;
            float turning = 0f;
            int engines = 0;
            if (aircraft.engines != null)
                foreach (IEngine engine in aircraft.engines)
                    if (engine is UnityEngine.Object there && there != null)
                    {
                        turning += Mathf.Clamp01(engine.GetRPMRatio());
                        engines++;
                    }
            turning = engines > 0 ? turning / engines : 0.5f;
            float wind = Mathf.Clamp01(aircraft.speed / (PlaceOf(aircraft) == Place.Jet ? 320f : 110f));
            return Mathf.Clamp01(0.1f + 0.45f * turning + 0.45f * wind);
        }

        /// <summary>How clear a call from that aircraft is here. Whoever is on the ground, at either end, has a base's big antenna.</summary>
        public static float Clarity(uint from)
        {
            Aircraft? here = Mine, there = Find(from);
            if (!Settings.Range.Value || here == null || there == null || here == there)
                return 0.96f;
            Vector3 a = here.transform.position, b = there.transform.position;
            Vector3 up = Vector3.up * 3f;
            bool hidden = Physics.Linecast(a + up, b + up, PhysicsLayers.StaticsMask);
            return Rules.Clarity(Vector3.Distance(a, b) / 1000f, a.ToGlobalPosition().y, b.ToGlobalPosition().y, hidden, Settings.Lost.Value ? 0f : 0.25f);
        }

        /// <summary>From 0 to 1, how strongly the player's aircraft is being jammed right now.</summary>
        public static float Jammed
        {
            get
            {
                Aircraft? mine = Mine;
                if (mine != _jammed)
                {
                    if (_jammed != null)
                        _jammed.onJam -= OnJam;
                    _jammed = mine;
                    _jamAt = float.NegativeInfinity;
                    if (mine != null)
                        mine.onJam += OnJam;
                }
                return Settings.Jamming.Value && Time.unscaledTime - _jamAt < 0.6f ? Mathf.Clamp01(_jam / 0.5f) : 0f;
            }
        }

        private static void OnJam(Unit.JamEventArgs jam)
        {
            _jam = jam.jamAmount;
            _jamAt = Time.unscaledTime;
        }

        /// <summary>A player's Steam number, or 0 while it isn't known.</summary>
        public static ulong SteamOf(uint player)
        {
            foreach (Player one in UnitRegistry.playerLookup.Values)
                if (one != null && one.NetId == player)
                    return one.SteamID;
            return 0;
        }

        /// <summary>Everybody else in the match.</summary>
        public static List<Mate> Others()
        {
            var others = new List<Mate>();
            Player? me = Me;
            foreach (Player one in UnitRegistry.playerLookup.Values)
                if (one != null && one != me && one.SteamID != 0)
                    others.Add(new Mate(one.NetId, one.SteamID, one.GetDisplayName(PlayerNameContext.Other), me != null && me.HQ != null && one.HQ == me.HQ));
            return others;
        }

        public static string NameOf(uint player)
        {
            foreach (Player one in UnitRegistry.playerLookup.Values)
                if (one != null && one.NetId == player)
                    return one.GetDisplayName(PlayerNameContext.Other);
            return "?";
        }

        /// <summary>What the game's own volumes leave of the radio, from 0 to 1: the one for its interface, and the one for everything.</summary>
        public static float Left => AudioMixerVolume.GetPref("InterfaceVolume") * AudioMixerVolume.GetPref("MasterVolume");

        private static Func<AudioMixerGroup?>? _mixer;

        /// <summary>
        /// Where the game plays its own radio messages, so its volume settings count, and so does everything it does to the sound when
        /// the pilot blacks out. Null until the game has loaded it. Asking the game itself before that writes an error into its log.
        /// </summary>
        public static AudioMixerGroup? Mixer
        {
            get
            {
                if (_mixer == null)
                {
                    object? loader = AccessTools.Field(typeof(SoundManager), "loader")?.GetValue(null);
                    System.Reflection.MethodInfo? loaded = loader == null ? null : AccessTools.PropertyGetter(loader.GetType(), "IsLoaded");
                    _mixer = loaded == null ? (Func<AudioMixerGroup?>)(() => null) : () => (bool)loaded.Invoke(loader, null) ? SoundManager.i.InterfaceMixer : null;
                }
                return _mixer();
            }
        }
    }
}
