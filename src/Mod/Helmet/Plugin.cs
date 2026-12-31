using System;
using System.Collections.Generic;
using System.IO;
using BepInEx.Configuration;
using BepInEx.Logging;
using CrewStations;
using UnityEngine;

namespace HelmetSound
{
    /// <summary>
    /// The jets sound as they do in a flight helmet: engines, wind and guns muffled, a steady rush of air over them, and somebody breathing in a mask, faster
    /// and harder under G. Only for this player's ears: nothing goes over the network, and nobody else needs it.
    /// </summary>
    internal sealed class Plugin : CrewCore.Part
    {
        public const string Section = "Helmet", Wearing = "The helmet", Hearing = "The helmet's own sounds";

        public static ConfigEntry<bool> On = null!, Breathes = null!;
        public static ConfigEntry<float> Volume = null!, Breathing = null!;

        internal static ManualLogSource Log { get; private set; } = null!;

        /// <summary>This build and this version of the game have it, so there's something to switch.</summary>
        public static bool Works { get; private set; }

        private static readonly Dictionary<string, Guard> Guards = new Dictionary<string, Guard>();
        private Voice? _voice;
        private GameObject? _holder;
        private bool _told;

        private void Awake()
        {
            Log = Source("helmet");
            On = Config.Bind(Section, "On", false, "On: in a jet you hear engines, wind and guns as through a flight helmet, with a rush of air over them. Off: the game's own sound. Easier to set on the radio: SETTINGS. It can be switched while you fly.");
            Breathes = Config.Bind(Section, "PilotBreathing", false, "On: you hear yourself breathe in the mask, calmly in level flight and in gasps under G. Off: no breathing, and the rest of the helmet stays.");
            Volume = Config.Bind(Section, "Volume", 1f, new ConfigDescription("How loud the rush of air and the breathing are. 1 is as in a real recording.", new AcceptableValueRange<float>(0f, 2f)));
            Breathing = Config.Bind(Section, "BreathingVolume", 1f, new ConfigDescription("How loud the breathing is in there, on top of that.", new AcceptableValueRange<float>(0f, 2f)));
            _holder = new GameObject("Helmet") { hideFlags = HideFlags.HideAndDontSave };
            DontDestroyOnLoad(_holder);
            _voice = _holder.AddComponent<Voice>();
            Works = true;
        }

        /// <summary>After the game's own scripts.</summary>
        private void LateUpdate()
        {
            Try(Wearing, Wear, Off);
            Try(Hearing, () => _voice!.Tick(On.Value && Cabin.Seat != null || _voice.Doing.Worn > 0f, Cabin.Group, Sounds), null);
        }

        private void Wear()
        {
            Aircraft? seat = Cabin.Seat;
            Doing doing = _voice!.Doing;
            // It's put on and taken off softly. Whoever looks at the aircraft from outside, or isn't in one any more, has it off at once.
            doing.Worn = seat == null ? 0f : Mathf.MoveTowards(doing.Worn, On.Value && _voice.Ready ? 1f : 0f, Time.unscaledDeltaTime * 4f);
            Cabin.Muffle(doing.Worn);
            if (seat == null)
                return;
            Cabin.Tell(seat, doing);
            (doing.Volume, doing.Breathing) = (Volume.Value, Breathes.Value ? Breathing.Value : 0f);
            if (_told || doing.Worn < 1f)
                return;
            _told = true;
            Log.LogInfo($"The helmet is on, {(Breathes.Value ? "with" : "without")} breathing. Its sounds go through {(Cabin.Group == null ? "no group of the game's mixer" : Cabin.Group.name)}.");
        }

        /// <summary>Recorded sounds, if a build has some. This one works them out itself.</summary>
        private static Stream? Sounds() => typeof(Plugin).Assembly.GetManifestResourceStream("helmet.bin");

        /// <summary>Whatever happens, the game's own sound is there again.</summary>
        private void Off()
        {
            if (_voice != null)
                _voice.Doing.Worn = 0f;
            Cabin.Leave();
        }

        private void OnDestroy()
        {
            Works = false;
            Off();
            if (_holder != null)
                Destroy(_holder);
        }

        /// <summary>A fault here must never cost anyone their flight, or the sound of it.</summary>
        private static void Try(string part, Action action, Action? after)
        {
            if (!Guards.TryGetValue(part, out Guard guard))
                Guards[part] = guard = new Guard(int.MaxValue - 1);
            float now = Time.unscaledTime;
            if (!guard.MayRun(now))
                return;
            try { action(); }
            catch (Exception e)
            {
                Log.LogError($"{part}: {e}");
                try { after?.Invoke(); }
                catch (Exception again) { Log.LogError($"{part}, taking it off: {again.Message}"); }
                if (guard.Failed(now))
                    Log.LogError($"{part}: too many errors, off for {Guard.Rest:0} seconds, and then it's tried again.");
            }
        }
    }
}
