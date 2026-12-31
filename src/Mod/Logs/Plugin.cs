using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using BepInEx;
using BepInEx.Bootstrap;
using BepInEx.Configuration;
using BepInEx.Logging;
using UnityEngine;

namespace SessionLogs
{
    /// <summary>
    /// Keeps a log of its own for every time the game is started, with the time in UTC on each line, so logs from several
    /// PCs can be laid side by side. The loader's own log is overwritten at every start and has no times. Sends nothing.
    /// </summary>
    internal sealed class Plugin : CrewCore.Part, ILogListener
    {
        private static readonly ManualLogSource Logger = Source("log");
        private const int Keep = 20;
        private const long MostBytes = 8 * 1024 * 1024;

        private static Plugin? _one;

        /// <summary>What else goes under a mark: how the radio stands.</summary>
        public static Func<string>? More;

        private readonly object _lock = new object();
        private readonly LogText _text = new LogText();
        private StreamWriter? _file;
        private long _written;
        private int _marks;
        private string _said = "";
        private float _nextFlush, _showUntil;
        private bool _hasEarlier;
        private ConfigEntry<KeyCode> _markKey = null!;

        private void Awake()
        {
            _one = this;
            _markKey = Config.Bind("Keys", "Mark", KeyCode.F8, "Puts a numbered mark in the log, for the moment something odd happens. None: no key.");
            if (!Config.Bind("Log", "Keep", true, "On: a log for each start of the game in BepInEx/Logs, to find out what went wrong. The newest 20 are kept, without Steam ids, addresses or your Windows name. It isn't sent anywhere.").Value)
                return;
            try
            {
                string folder = Path.Combine(Paths.BepInExRootPath, "Logs");
                Directory.CreateDirectory(folder);
                foreach (string old in Directory.GetFiles(folder, "session-*.log").OrderByDescending(f => f, StringComparer.Ordinal).Skip(Keep - 1))
                    // One that's open in another program or write-protected stays, and there's a log all the same.
                    try { File.Delete(old); }
                    catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { }
                string path = Path.Combine(folder, $"session-{DateTime.UtcNow:yyyyMMdd-HHmmss}.log");
                _file = new StreamWriter(new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.ReadWrite), new UTF8Encoding(false));
                Write("Info", "Session", $"Started {DateTime.UtcNow:yyyy-MM-dd} (all times are UTC). Nuclear Option {Application.version}, Unity {Application.unityVersion}.");
                BepInEx.Logging.Logger.Listeners.Add(this);
                Logger.LogInfo($"Writing BepInEx/Logs/{Path.GetFileName(path)}. {_markKey.Value} puts a mark in it.");
            }
            catch (Exception e)
            {
                Logger.LogError($"No session log this time: {e.Message}");
            }
        }

        /// <summary>By now every mod has been loaded, or hasn't.</summary>
        private void Start()
        {
            foreach (PluginInfo mod in Chainloader.PluginInfos.Values.OrderBy(m => m.Metadata.Name, StringComparer.Ordinal))
                Write("Info", "Session", $"Mod: {mod.Metadata.Name} {mod.Metadata.Version}, {(mod.Instance == null ? "NOT RUNNING" : "running")}, file {Fingerprint(mod.Location)}");
            foreach (string problem in Chainloader.DependencyErrors)
                Write("Error", "Session", problem);
        }

        /// <summary>
        /// Other mods may have loaded before this one. What they said is only in the loader's log, which reaches the disk a few
        /// seconds later, so it's copied from there once.
        /// </summary>
        private void AddEarlier()
        {
            try
            {
                using var file = new StreamReader(new FileStream(Path.Combine(Paths.BepInExRootPath, "LogOutput.log"), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete));
                while (file.ReadLine() is string line && !line.Contains("Writing BepInEx/Logs/"))
                    Write("Info", "Before this log began", line);
            }
            catch (IOException e)
            {
                Write("Warning", "Session", "Couldn't read the loader's log: " + e.Message);
            }
        }

        /// <summary>The start of the file's SHA-256, to see at a glance whether everyone has the same one.</summary>
        private static string Fingerprint(string path)
        {
            try
            {
                using SHA256 sha = SHA256.Create();
                using FileStream file = File.OpenRead(path);
                return BitConverter.ToString(sha.ComputeHash(file), 0, 6).Replace("-", "").ToLowerInvariant();
            }
            catch (Exception)
            {
                return "unreadable";
            }
        }

        /// <summary>Everything mods log, and the game's own errors. Can come from any thread.</summary>
        public void LogEvent(object sender, LogEventArgs e)
        {
            bool fromGame = e.Source.SourceName == "Unity Log";
            if (fromGame && (e.Level & (LogLevel.Error | LogLevel.Fatal)) == 0 || (e.Level & LogLevel.Debug) != 0)
                return;
            Write(e.Level.ToString(), fromGame ? "Game" : e.Source.SourceName, e.Data?.ToString() ?? "", ReferenceEquals(e.Source, PilotRadio.Plugin.Log));
        }

        /// <summary>For this log alone, and every time.</summary>
        public static void Note(string source, string text) => _one?.Write("Note", source, text, true);

        /// <summary>A numbered mark, for the moment something odd happens.</summary>
        /// <returns>What to tell the player.</returns>
        public static string Mark()
        {
            if (!(_one is Plugin log) || log._file == null)
                return "THERE'S NO LOG THIS TIME";
            log._marks++;
            log.Write("Mark", "Session", $"===== MARK {log._marks} ===== at {Time.timeSinceLevelLoad:0} s into this mission or menu", true);
            if (More is Func<string> more)
                try { Note("Radio", more()); }
                catch (Exception e) { Logger.LogWarning($"The radio's part of the mark: {e.Message}"); }
            log._nextFlush = 0f;
            return $"MARK {log._marks} IS IN THE LOG";
        }

        private void Write(string level, string source, string text, bool always = false)
        {
            lock (_lock)
            {
                if (_file == null)
                    return;
                try
                {
                    string? line = _text.Line(DateTime.UtcNow, level, source, text, always);
                    if (line == null)
                        return;
                    _file.WriteLine(line);
                    _written += line.Length;
                    if (_written < MostBytes)
                        return;
                    _file.WriteLine("The log is full. Nothing more is written this session.");
                    _file.Dispose();
                    _file = null;
                }
                catch (Exception)
                {
                    // A full disk, for example. The game goes on without the log, and so does whoever wanted to say something.
                    _file = null;
                }
            }
        }

        private void Update()
        {
            if (_markKey.Value != KeyCode.None && Input.GetKeyDown(_markKey.Value) && !CrewCore.Typing.On)
            {
                _said = Mark();
                // In the look of everything else on the screen, where the radio's lines are. Without a radio it's the plain box below.
                if (PilotRadio.Plugin.On)
                    PilotRadio.Display.Tell(_said);
                else
                    _showUntil = Time.unscaledTime + 2.5f;
            }
            if (Time.unscaledTime < _nextFlush)
                return;
            _nextFlush = Time.unscaledTime + 1f;
            if (!_hasEarlier && Time.realtimeSinceStartup > 20f)
            {
                _hasEarlier = true;
                AddEarlier();
            }
            lock (_lock)
            {
                try { _file?.Flush(); }
                catch (IOException) { _file = null; }
            }
        }

        private void OnGUI()
        {
            if (Time.unscaledTime < _showUntil)
                GUI.Box(new Rect(Screen.width / 2f - 110f, 60f, 220f, 26f), _said);
        }

        private void OnApplicationQuit() => Write("Info", "Session", "The game was closed normally.");

        private void OnDestroy() => Dispose();

        public void Dispose()
        {
            lock (_lock)
            {
                _file?.Dispose();
                _file = null;
            }
        }
    }
}
