using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BepInEx;
using BepInEx.Bootstrap;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

namespace CrewCore
{
    /// <summary>
    /// One mod: the crews themselves, the screens in their seats, what's shared between them, the voice radio, the radar rings on
    /// the map and the log. Its name is written here, in Directory.Build.props and nowhere else.
    /// </summary>
    [BepInPlugin(Id, Name, Version)]
    [BepInProcess("NuclearOption.exe")]
    [BepInIncompatibility(Before)]
    internal sealed class Mod : BaseUnityPlugin
    {
        public const string Name = "Backseater", Id = "Backseater", Version = "1.0.1";

        /// <summary>Its id while it was only tested among friends. The settings were named after it, and two versions at once would do everything twice.</summary>
        private const string Before = "local.nuclearoption.backseater";

        /// <summary>Other mods that seat a second player. Two of them at once would both work the same guns and cameras.</summary>
        private static readonly string[] Others = { "multicrew", "simplewso", "local.nuclearoption.crewstations", "local.nuclearoption.crewsync" };

        internal static ManualLogSource Log { get; private set; } = null!;
        internal static ConfigFile Settings { get; private set; } = null!;
        internal static string Folder { get; private set; } = "";

        /// <summary>Crews can be made.</summary>
        internal static bool On { get; private set; }

        private static Mod? _one;
        private static readonly Dictionary<string, CrewStations.Guard> Guards = new Dictionary<string, CrewStations.Guard>();
        private Harmony? _harmony;

        private void Awake()
        {
            (_one, Log, Settings, Folder) = (this, Logger, Config, Path.GetDirectoryName(Info.Location) ?? "");
            // Nothing is written before everything is bound, and never from within a click. A file that another program has open, or that can't be
            // written, costs nobody the mod or a setting then, and what's taken over from the older radio is there as a whole or not at all.
            Config.SaveOnConfigSet = false;
            CarryOver();
            Config.SettingChanged += (_, _) => _unsaved = true;
            _unsaved = true;
            CrewClient.Bind(Config);
            HostRules.Bind(Config);
            gameObject.AddComponent<SessionLogs.Plugin>();
            // Before anything about crews, because the team's channel doesn't need them.
            gameObject.AddComponent<PilotRadio.Plugin>();
            // Only for this player's ears, so it doesn't need crews either.
            gameObject.AddComponent<HelmetSound.Plugin>();
            _harmony = new Harmony(Id);
            // Out of here an error would switch off this whole component, and with it what looks after the mouse and the settings for the radio.
            try { On = Begin(_harmony); }
            catch (Exception e)
            {
                _harmony.UnpatchSelf();
                Log.LogError($"Off: crews don't fit this version of the game. The game itself isn't affected. {e}");
            }
            if (!On)
                return;
            gameObject.AddComponent<CrewSync.Plugin>();
            gameObject.AddComponent<CrewStations.Plugin>();
            gameObject.AddComponent<RadarsLayer.Plugin>();
            Log.LogInfo($"{Name} {Version} is ready on game {Application.version}. {CrewClient.WindowKey} opens the crew window. The host and everyone in a crew need it.");
        }

        /// <summary>The settings of a test version, once. The old file stays where it is.</summary>
        private void CarryOver()
        {
            string older = Path.Combine(Paths.ConfigPath, Before + ".cfg");
            if (File.Exists(Config.ConfigFilePath) || !File.Exists(older))
                return;
            try
            {
                File.Copy(older, Config.ConfigFilePath);
                Config.Reload();
                Log.LogInfo("The settings of the test version are taken over.");
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                Log.LogWarning($"The settings of the test version couldn't be taken over, so everything is as usual: {e.Message}");
            }
        }

        /// <summary>By now every other mod has been loaded, too.</summary>
        private void Start()
        {
            foreach (KeyValuePair<string, PluginInfo> other in Chainloader.PluginInfos)
                if (On && other.Key != Id && other.Value.Instance != null && Array.Exists(Others, one => other.Key.IndexOf(one, StringComparison.OrdinalIgnoreCase) >= 0))
                {
                    Log.LogError($"Off: {other.Value.Metadata.Name} is here too. Only one crew mod can run at a time. Take one of them out.");
                    Stop();
                }
        }

        private static bool Begin(Harmony harmony)
        {
            if (CrewArms.Missing is string missing)
            {
                Log.LogError($"Off: this version of the game has no {missing}.");
                return false;
            }
            bool all = true;
            foreach ((Type patch, string what, bool needed) in Hooks.All)
                try { harmony.CreateClassProcessor(patch).Patch(); }
                catch (Exception e)
                {
                    all &= !needed;
                    Log.Log(needed ? LogLevel.Error : LogLevel.Warning, $"Not possible with this version of the game: {what}. {e.GetType().Name}: {e.Message}");
                }
            if (!all)
            {
                harmony.UnpatchSelf();
                Log.LogError("Off: crews don't fit this version of the game. The game itself isn't affected.");
                return false;
            }
            CrewNet.Register();
            return true;
        }

        private void Update()
        {
            MouseLoan.Tick();
            if (_unsaved && Time.unscaledTime >= _nextSave)
            {
                Save();
                _nextSave = Time.unscaledTime + 1f;
            }
            if (!On)
                return;
            Try("The view from the seat", SeatView.Hold);
            Try("The crews", CrewNet.Tick);
            Try("The crew seat", CrewClient.Tick);
            Try("The crew window", BoardWindow.Tick);
            Try("The invite", InviteStrip.Tick);
        }

        private void FixedUpdate()
        {
            if (!On)
                return;
            Try("The crew's guns", CrewArms.Tick);
            Try("The crew's stick", CrewClient.FixedTick);
            Try("The G in the crew seat", Strain.Tick);
        }

        private void LateUpdate()
        {
            if (!On)
                return;
            Try("The view from the seat", SeatView.Hold);
            Try("The bodies in the seats", Bodies.Tick);
            Try("The HUD after the map", SeatHud.Tick);
        }

        private bool _unsaved, _toldSave;
        private float _nextSave;

        private void Save()
        {
            if (!_unsaved)
                return;
            _unsaved = false;
            try { Config.Save(); }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                _unsaved = true;
                if (!_toldSave)
                    Log.LogWarning($"The settings can't be saved now, and it's tried again: {e.Message}");
                _toldSave = true;
            }
        }

        private void OnApplicationQuit() => Save();

        private void OnDestroy()
        {
            Save();
            Stop();
        }

        private void Stop()
        {
            if (!On)
                return;
            On = false;
            CrewArms.Forget();
            Bodies.Forget();
            Strain.Leave();
            BoardWindow.Close();
            SeatView.Leave("the mod was unloaded");
            _harmony?.UnpatchSelf();
            foreach (Part part in GetComponents<Part>())
                if (!(part is SessionLogs.Plugin || part is PilotRadio.Plugin || part is HelmetSound.Plugin))
                    Destroy(part);
        }

        internal static void Run(IEnumerator later)
        {
            if (_one != null)
                _one.StartCoroutine(later);
        }

        /// <summary>For a new match: the guards that belonged to one connection each.</summary>
        internal static void ForgetSenders()
        {
            foreach (string part in Guards.Keys.Where(one => one.Contains(" from ")).ToList())
                Guards.Remove(part);
        }

        /// <summary>
        /// A fault here must never cost anyone their flight: a part that fails again and again rests for half a minute, and then
        /// it's tried again. What the network calls goes through this too, because an error there can get a player disconnected.
        /// </summary>
        internal static void Try(string part, Action action)
        {
            if (!Guards.TryGetValue(part, out CrewStations.Guard guard))
                Guards[part] = guard = new CrewStations.Guard(int.MaxValue - 1);
            float now = Time.unscaledTime;
            if (!guard.MayRun(now))
                return;
            try { action(); }
            catch (Exception e)
            {
                Log.LogError($"{part}: {e}");
                if (guard.Failed(now))
                    Log.LogError($"{part}: too many errors, off for {CrewStations.Guard.Rest:0} seconds, and then it's tried again.");
            }
        }
    }

    /// <summary>One part of the mod that used to be a plugin of its own. They share one settings file and start one after the other.</summary>
    internal abstract class Part : MonoBehaviour
    {
        protected static ConfigFile Config => Mod.Settings;

        /// <summary>A name of its own in the log, so it's clear at a glance who says what.</summary>
        protected static ManualLogSource Source(string name) => BepInEx.Logging.Logger.CreateLogSource(Mod.Name + " " + name);
    }
}
