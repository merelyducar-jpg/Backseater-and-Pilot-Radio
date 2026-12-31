using System;
using System.Collections.Generic;
using NuclearOption.MissionEditorScripts;
using UnityEngine;

namespace PilotRadio
{
    /// <summary>
    /// From the key going down to the key coming up. The radio has a line, and the intercom has its own, which can
    /// also be open by itself whenever the player speaks. While the radio's key is down, only the radio counts.
    /// </summary>
    internal static class Talk
    {
        /// <summary>The player as heard by themselves.</summary>
        public const uint Myself = uint.MaxValue;
        /// <summary>The microphone is a little behind, so what was said just before the key came up is still on its way.</summary>
        private const float Trail = 0.12f;
        /// <summary>A key that something lies on doesn't block the radio for good.</summary>
        private const float Longest = 60f;
        /// <summary>The intercom's key let go this soon wasn't held to talk.</summary>
        private const float Tap = 0.25f;

        private sealed class Line
        {
            public readonly Transmitter Set;
            public readonly float[] Packet = new float[Codec.Samples], Around = new float[Codec.Samples];
            /// <summary>There's something in it.</summary>
            public bool Heard;
            public Net Net;
            public TalkKey? Key;
            public bool On, Echo, ByVoice;
            public float Since, Until, Loudest;
            public int Filled, Index;
            public ushort Call, Number;

            public Line(bool intercom) => Set = new Transmitter(intercom);
        }

        private static readonly Line Radio = new Line(false), Wire = new Line(true);
        private static readonly Vox Vox = new Vox();
        private static readonly float[] Raw = new float[Codec.Samples], Around = new float[Codec.Samples], Then = new float[Codec.Samples], ThenAround = new float[Codec.Samples];
        private static bool _heard;
        /// <summary>The last moment before a voice was noticed, so the first letter isn't missing.</summary>
        private static readonly Lead Lead = new Lead();
        private static readonly Queue<RadioVoice> Echo = new Queue<RadioVoice>();
        private static bool _playing, _spent;
        /// <summary>The match in which the player has been told, because once is enough.</summary>
        private static int _toldIn = -1;
        private static float _nextEcho;

        /// <summary>What the player talks on now, or null.</summary>
        public static Net? On => Radio.On && !Radio.Echo ? Radio.Net : Wire.On ? Net.Intercom : (Net?)null;

        /// <summary>How the test goes: "SPEAK", "LISTEN" or nothing.</summary>
        public static string Test => Radio.On && Radio.Echo ? "SPEAK" : _playing ? "LISTEN" : "";

        /// <summary>The intercom would open for a voice right now.</summary>
        public static bool Hot => Settings.AlwaysOn.Value && Air.Works && World.Crewed && Application.isFocused;

        /// <summary>For the log: what listens for a voice, and how often one has opened the intercom so far, and for how many packets.</summary>
        internal static Vox Ear => Vox;
        internal static int Opened { get; private set; }
        internal static int OpenFor { get; private set; }

        public static void Tick()
        {
            float now = Time.unscaledTime;
            bool test = (Settings.Hear.Value != KeyCode.None && Input.GetKey(Settings.Hear.Value)) || RadioMenu.Testing;
            if (Air.Works || test || Radio.On || Wire.On || _playing)
                Mic.Open();
            else
                Mic.Close();
            Replay();
            foreach (TalkKey key in new[] { Settings.Talk, Settings.Intercom })
                if (key.Listen() is string news)
                    Display.Tell(news);

            bool hot = Hot, silent = !Radio.On && !Wire.On;
            // While the page with the microphones is out, its bar shows what comes in. In a match the microphone is open anyway, and this goes nowhere.
            bool shown = PlayerPanel.Listens && Air.Works;
            if (silent && !hot && !shown)
                Mic.Drop();
            if (!hot && !Wire.On)
                Lead.Clear();
            Keys(test);
            Hold(Radio, Radio.Echo ? test : Radio.Key?.Held == true, now);
            if (!Wire.ByVoice)
                Hold(Wire, Wire.Key?.Held == true, now);
            else if (Wire.On && !hot && (!Wire.Set.Bleed.Dying || !Mic.Works))
                End(Wire);

            if (Radio.On || Wire.On || hot || shown)
                for (int count; (count = Mic.Read(Raw)) > 0;)
                    Pass(count, hot);
            foreach (Line line in new[] { Radio, Wire })
                // The end of a plane goes by what comes from the microphone. If that has gone too, it's over all the same.
                if (line.On && line.Until > 0f && now >= line.Until && (!line.Set.Bleed.Dying || now >= line.Until + 1.5f))
                    End(line);
        }

        /// <summary>What's held now opens nothing until it's let go.</summary>
        public static void Rest() => _spent = true;

        /// <summary>A key that has just gone down.</summary>
        private static void Keys(bool test)
        {
            bool talk = Settings.Talk.Held, intercom = Settings.Intercom.Held;
            _spent &= talk || intercom || test;
            if (_spent || Radio.On || Recorder.On || !Application.isFocused || InputFieldChecker.InsideInputField)
                return;
            if (talk)
                Begin(Radio, Net.Team, Settings.Talk);
            else if (intercom && (!Wire.On || Wire.ByVoice))
                Begin(Wire, Net.Intercom, Settings.Intercom);
            else if (test && !_playing)
                Begin(Radio, Net.Team, null, true);
        }

        private static void Hold(Line line, bool held, float now)
        {
            if (!line.On || line.Until > 0f)
                return;
            held &= Application.isFocused;
            if (held && now - line.Since > Longest)
            {
                _spent = true;
                held = false;
            }
            if (held)
                return;
            line.Until = now + Trail;
            Plugin.Speaker.Click(false);
            if (line == Wire && Settings.Tap.Value && now - line.Since < Tap)
                Always(!Settings.AlwaysOn.Value);
        }

        /// <summary>What has just come in from the microphone, to wherever it's for.</summary>
        private static void Pass(int count, bool hot)
        {
            _heard = Plugin.Scene.Pickup.Read(Around, count);
            if (hot || Wire.ByVoice)
            {
                Vox.Ease = Settings.Ease.Value;
                Vox.VoiceOnly = Settings.VoiceOnly.Value;
                Vox.Hear(Raw, count);
            }
            if (Radio.On)
                Take(Radio, Raw, count, _heard ? Around : null);
            else if (hot && !Wire.On)
            {
                Lead.Keep(Raw, _heard ? Around : null, count);
                if (!Vox.Open)
                    return;
                int since = Vox.Since;
                if (Begin(Wire, Net.Intercom, null))
                {
                    Lead.Open(since);
                    TakeDue();
                }
            }
            else if (Wire.On && Wire.ByVoice)
            {
                Lead.Add(Raw, _heard ? Around : null, count, Vox.Quiet);
                TakeDue();
                if (Wire.On && !Vox.Open && !Wire.Set.Bleed.Dying)
                    End(Wire);
            }
            else if (Wire.On)
                Take(Wire, Raw, count, _heard ? Around : null);
        }

        /// <summary>Out of the last moment, as much as may go now.</summary>
        private static void TakeDue()
        {
            for (int count; Wire.On && (count = Lead.Take(Then, ThenAround, out bool any)) > 0;)
                Take(Wire, Then, count, any ? ThenAround : null);
        }

        /// <param name="around">What the game played in the plane at the same time, or nothing.</param>
        private static void Take(Line line, float[] samples, int count, float[]? around)
        {
            for (int at = 0; at < count && line.On;)
            {
                int part = Math.Min(count - at, line.Packet.Length - line.Filled);
                Array.Copy(samples, at, line.Packet, line.Filled, part);
                for (int i = at; i < at + part; i++)
                    line.Loudest = Math.Max(line.Loudest, Math.Abs(samples[i]));
                if (around != null)
                {
                    Array.Copy(around, at, line.Around, line.Filled, part);
                    line.Heard = true;
                }
                at += part;
                line.Filled += part;
                if (line.Filled == line.Packet.Length)
                    Go(line, false);
            }
        }

        /// <param name="key">What's held for it. Without one, and if it isn't the test, the player's voice has opened it.</param>
        private static bool Begin(Line line, Net net, TalkKey? key, bool echo = false)
        {
            bool byVoice = key == null && !echo;
            string? why = echo ? null : !Air.Playing ? "" : !Air.Works ? "THE HOST HAS NO RADIO" : net == Net.Intercom && !World.Crewed ? "NOBODY ELSE ABOARD" : null;
            if (why != null || !Mic.Works)
            {
                // Opened by the test's own key, it needs a moment.
                _spent = why != null || !echo;
                if (why != "")
                    Display.Tell(why ?? "NO MICROPHONE", true);
                return false;
            }
            // The others aboard hear a radio anyway, and nobody wants to hear everything twice.
            if (Wire.On)
                End(Wire);
            Aircraft? mine = World.Mine;
            // In the menu there's no aircraft, and what one wants to hear there is the cockpit.
            bool menu = echo && !Air.Playing && mine == null;
            line.Set.At(menu ? Place.Jet : World.PlaceOf(mine));
            line.Set.Effort = menu ? 0.65f : World.EffortOf(mine);
            line.Set.Cockpit = Settings.Cockpit.Value;
            line.Set.Key();
            (line.Net, line.Key, line.Echo, line.ByVoice, line.On, line.Since, line.Until, line.Filled, line.Index, line.Number) = (net, key, echo, byVoice, true, Time.unscaledTime, 0f, 0, 0, 0);
            line.Call++;
            if (byVoice)
                Opened++;
            line.Loudest = 0f;
            if (echo)
                Echo.Clear();
            line.Heard = false;
            Array.Clear(line.Around, 0, line.Around.Length);
            // The crew hears the real thing beside it.
            Fight.Begin(line.Set.Bleed, net == Net.Intercom ? 0.4f : 1f);
            if (!byVoice)
                Plugin.Speaker.Click(true);
            Plugin.Speaker.Sets[(int)net].Talking = net != Net.Intercom;
            return true;
        }

        private static void Go(Line line, bool end)
        {
            if (line.Number % 5 == 0 && World.Mine is Aircraft mine)
                line.Set.Effort = World.EffortOf(mine);
            line.Set.Process(line.Packet, line.Packet.Length, line.Heard ? line.Around : null);
            if (line.Heard)
                Array.Clear(line.Around, 0, line.Around.Length);
            line.Heard = false;
            // The set went with the plane, so no thumb comes off its switch, and it's no use holding it.
            bool gone = line.Set.Bleed.Over;
            if (end && !gone && line.Net != Net.Intercom)
                line.Set.Release(line.Packet, line.Packet.Length);
            end |= gone;
            var voice = new RadioVoice { Talker = Myself, Net = line.Net, Call = line.Call, Number = line.Number++, End = end, Sound = Codec.Pack(line.Packet, ref line.Index) };
            line.Filled = 0;
            if (line.ByVoice)
                OpenFor++;
            if (line.Echo)
                Echo.Enqueue(voice);
            else
            {
                Air.Send(voice);
                // The last one says that it's over, so it goes twice in case one gets lost.
                if (end)
                    Air.Send(voice);
            }
            if (gone)
            {
                _spent = true;
                Close(line);
            }
        }

        private static void End(Line line)
        {
            Array.Clear(line.Packet, line.Filled, line.Packet.Length - line.Filled);
            Go(line, true);
            if (line.On)
                Close(line);
        }

        private static void Close(Line line)
        {
            line.On = false;
            Fight.End();
            Plugin.Speaker.Sets[(int)line.Net].Talking = false;
            // Windows hands out silence when it doesn't let the game have the microphone, and a headset's own switch does the same.
            if (MicCheck.WasSilent(line.Loudest, line.Number))
                Display.Tell("YOUR MICROPHONE IS SILENT", true);
            // Nobody hears about themselves that it's cut off at the top. In flight it's only on the radio itself, and not on the screen.
            else if (Mic.Check.State == MicState.Loud && (line.Echo || (World.Mine == null && _toldIn != Air.Match)))
            {
                _toldIn = Air.Match;
                Display.Tell("MICROPHONE TOO LOUD: TURN IT DOWN IN WINDOWS", true);
            }
            if (!line.ByVoice)
                Plugin.Log.LogInfo($"{(line.Echo ? "Radio check" : line.Net + " call")}: {Time.unscaledTime - line.Since:0.0} s, {line.Number} packets, microphone {Sound.Db(line.Loudest):0} dB.");
            // What was said there isn't said again on the intercom.
            Vox.Shut();
            Lead.Clear();
            if (!line.Echo)
                return;
            _playing = true;
            _nextEcho = Time.unscaledTime + 0.35f;
        }

        /// <summary>The test comes back in the same steps as it would from the network.</summary>
        private static void Replay()
        {
            if (!_playing)
                return;
            for (; Echo.Count > 0 && Time.unscaledTime >= _nextEcho; _nextEcho += (float)Codec.Samples / Sound.Rate)
                Air.Deliver(Echo.Dequeue());
            _playing = Echo.Count > 0;
        }

        /// <summary>The intercom without a key, or by key again.</summary>
        public static void Always(bool on)
        {
            Settings.AlwaysOn.Value = on;
            Vox.Shut();
            Display.Tell(on ? "INTERCOM ALWAYS ON" : "INTERCOM BY KEY");
        }

        /// <summary>After a fault: nobody's radio stays blocked.</summary>
        public static void Stop()
        {
            Radio.On = Wire.On = _playing = false;
            foreach (Receiver set in Plugin.Speaker.Sets)
                set.Talking = false;
            Echo.Clear();
            Fight.End();
        }
    }
}
