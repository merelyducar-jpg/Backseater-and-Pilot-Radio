using System;
using System.Collections.Generic;
using BepInEx;
using BepInEx.Bootstrap;
using BepInEx.Logging;
using CrewStations;
using HarmonyLib;
using Mirage;
using NuclearOption.Networking;
using UnityEngine;

namespace PilotRadio
{
    /// <summary>
    /// The voice radio: a channel for the team, and an intercom for everybody in one aircraft. It began as a mod of its own, PilotRadio, and
    /// its messages still have the same names and shape, so the two hear each other. The team's channel works without a crew, too.
    /// </summary>
    internal sealed class Plugin : CrewCore.Part
    {
        /// <summary>The mod that this was. With both in the game everybody would be heard twice.</summary>
        private const string Alone = "local.nuclearoption.pilotradio";

        public const string Id = CrewCore.Mod.Id + ".radio";
        /// <summary>Apart from the voices: a rest of this one would cost somebody the radio for a whole match.</summary>
        public const string Meeting = "Meeting other radios";
        public const string Network = "Passing voices on", Talking = "Talking", Listening = "Listening", Showing = "The radio's lines on the screen", Fighting = "The sounds of combat", Menu = "The radio on the screen", Notes = "The radio's part of the log";

        internal static ManualLogSource Log { get; private set; } = null!;
        internal static Speaker Speaker { get; private set; } = null!;
        internal static Scene Scene { get; private set; } = null!;

        private static readonly Dictionary<string, Guard> Guards = new Dictionary<string, Guard>();
        private static bool _on, _checked, _twice, _older;
        private Harmony? _harmony;
        private GameObject? _headset;

        /// <summary>There is a radio on this PC, and it's switched on in the settings.</summary>
        public static bool On => _on;

        private void Awake()
        {
            Log = Source("radio");
            try
            {
                Settings.Bind(Config, Alone + ".cfg");
                if (!Settings.On.Value)
                {
                    Log.LogInfo("The radio is switched off in the settings.");
                    return;
                }
                Messages.Register();
                _headset = new GameObject("PilotRadio") { hideFlags = HideFlags.HideAndDontSave };
                DontDestroyOnLoad(_headset);
                Speaker = _headset.AddComponent<Speaker>();
                Scene = _headset.AddComponent<Scene>();
                _harmony = new Harmony(Id);
                _harmony.CreateClassProcessor(typeof(NetworkStarts)).Patch();
                // On their own: if an update changes one of these, everything else still works.
                try { _harmony.CreateClassProcessor(typeof(NetworkLeaves)).Patch(); }
                catch (Exception e) { Log.LogWarning($"Players who leave stay on the radio's list until the match is over: {e.Message}"); }
                Fight.Hook(_harmony);
                _on = true;
                SessionLogs.Plugin.More = Journal.All;
                Log.LogInfo($"The radio is ready. Team: {Settings.Talk.Called}. Intercom: {Settings.Intercom.Called}{(Settings.AlwaysOn.Value ? ", always on" : "")}. Hold {Settings.Hear.Value} to hear yourself. {Settings.Menu.Value} takes the radio out.");
            }
            catch (Exception e)
            {
                Log.LogError($"The radio is off: it doesn't fit this version of the game. Everything else goes on. {e}");
            }
        }

        /// <summary>By now every other mod has been loaded too, whichever came first.</summary>
        private void Start()
        {
            if (!_on)
                return;
            if (Chainloader.PluginInfos.TryGetValue(Alone, out PluginInfo other) && other.Instance != null)
            {
                // Two of them would open the microphone twice, and the older one knows nothing of this crew. It hasn't met anybody yet,
                // so it can simply be taken out for this session.
                try
                {
                    Harmony.UnpatchID(Alone);
                    Destroy(other.Instance);
                    _older = true;
                    Log.LogWarning($"The separate PilotRadio {other.Metadata.Version} was here too, and is switched off now. The radio is part of {CrewCore.Mod.Name}. The folder PilotRadio can go from BepInEx/plugins.");
                }
                catch (Exception e)
                {
                    _on = false;
                    _twice = true;
                    Log.LogError($"The radio in {CrewCore.Mod.Name} is off, because the separate PilotRadio is here too and can't be switched off. Take the folder PilotRadio out of BepInEx/plugins. {e.Message}");
                    return;
                }
            }
            Try(Notes, () => Journal.Note("Settings: " + Journal.Choices()));
        }

        private void OnDestroy()
        {
            bool was = _on;
            _on = false;
            SessionLogs.Plugin.More = null;
            _harmony?.UnpatchSelf();
            if (!was)
                return;
            Talk.Stop();
            RadioMenu.Force();
            Mic.Close();
            if (_headset != null)
                Destroy(_headset);
        }

        private void Update()
        {
            if (_twice || _older)
                Twice();
            if (!_on)
                return;
            Try(Notes, Journal.Tick);
            Try(Listening, Speaker.Tick);
            Try(Listening, () =>
            {
                float jammed = World.Jammed;
                Speaker.Sets[(int)Net.Team].Jamming = jammed;
            });
            Try(Network, Air.Tick);
            Try(Menu, RadioMenu.Tick);
            Try(Fighting, Fight.Tick);
            Try(Talking, Talk.Tick);
            if (!_checked && Air.Playing)
            {
                _checked = true;
                Try(Talking, () =>
                {
                    List<string> clashes = TalkKey.Clashes(("Talk", Settings.Talk.Key), ("Intercom", Settings.Intercom.Key), ("HearYourself", Settings.Hear.Value), ("Radio", Settings.Menu.Value));
                    if (clashes.Count > 0)
                        Log.LogWarning("Keys used twice: " + string.Join(". ", clashes) + ".");
                });
            }
        }

        /// <summary>On its own, because it needs more of the game than the voice does.</summary>
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        private static void Twice()
        {
            if (GameManager.gameState != GameState.Multiplayer || SceneSingleton<GameplayUI>.i == null)
                return;
            CrewCore.CrewClient.Say(_twice ? "No radio: take the folder PilotRadio out of BepInEx/plugins" : "The old PilotRadio is switched off. The radio is built in now");
            _twice = _older = false;
        }

        private void OnGUI()
        {
            if (_on)
                Try(Showing, Display.Draw);
        }

        /// <summary>
        /// A fault here must never cost anyone their flight: a part that fails again and again rests for half a minute, and then it's
        /// tried again. Everything the network calls goes through this too, because an error there can get a player disconnected.
        /// </summary>
        internal static void Try(string part, Action action)
        {
            if (!_on)
                return;
            if (!Guards.TryGetValue(part, out Guard guard))
                Guards[part] = guard = new Guard(int.MaxValue - 1);
            float now = Time.unscaledTime;
            if (!guard.MayRun(now))
                return;
            try { action(); }
            catch (Exception e)
            {
                Log.LogError($"{part}: {e}");
                if (part == Talking)
                    Talk.Stop();
                if (part == Menu)
                    RadioMenu.Force();
                if (guard.Failed(now))
                    Log.LogError($"{part}: too many errors, off for {Guard.Rest:0} seconds, and then it's tried again. Everything else goes on.");
            }
        }
    }

    /// <summary>Where the game registers its own messages.</summary>
    [HarmonyPatch(typeof(NetworkManagerNuclearOption))]
    internal static class NetworkStarts
    {
        [HarmonyPostfix, HarmonyPatch("OnServerStarted")]
        private static void Server(NetworkManagerNuclearOption __instance) => Plugin.Try(Plugin.Meeting, () => Air.ServerStarted(__instance.Server));

        [HarmonyPostfix, HarmonyPatch("OnServerAuthenticated")]
        private static void Accepted(INetworkPlayer player) => Plugin.Try(Plugin.Meeting, () => Air.PlayerAccepted(player));

        [HarmonyPostfix, HarmonyPatch("ClientStarted")]
        private static void Client(NetworkManagerNuclearOption __instance) => Plugin.Try(Plugin.Meeting, () => Air.ClientStarted(__instance.Client));
    }

    [HarmonyPatch(typeof(NetworkManagerNuclearOption), "OnServerDisconnect")]
    internal static class NetworkLeaves
    {
        private static void Postfix(INetworkPlayer networkPlayer) => Plugin.Try(Plugin.Meeting, () => Air.PlayerLeft(networkPlayer));
    }
}
