using System;
using System.Linq;
using System.Text;
using UnityEngine;

namespace PilotRadio
{
    /// <summary>
    /// What the radio adds to the log of the session: everything that decides whether a call gets through, whenever it changes. A mark, by the key or
    /// by LOG on the radio's glass, writes it all down at once. Players are only numbers in it. Nothing is sent anywhere.
    /// </summary>
    internal static class Journal
    {
        private const float StateEvery = 1f, HealthEvery = 30f;

        private static int _frames;
        private static float _nextState, _nextHealth, _healthAt;
        private static string _state = "";
        private static (int Asked, int Sent, int Came, int Lost, int Late, int Holes, int Opened, int OpenFor, int Listened, int Ignored) _before;

        public static string Choices() =>
            $"team on {Settings.Talk.Called}, intercom on {Settings.Intercom.Called}{(Settings.AlwaysOn.Value ? ", always on" : "")}. Volumes: team {Settings.Volume.Value:0.00}, crew {Settings.CrewVolume.Value:0.00}, and the game leaves {World.Left:0.00} of that. " +
            $"Microphone \"{Mic.Nameless(Settings.Microphone.Value)}\", ease {Settings.Ease.Value:0.0}. Static {Settings.Static.Value:0.0}, range {Settings.Range.Value}, lose contact {Settings.Lost.Value}, jamming {Settings.Jamming.Value}, combat {Settings.Combat.Value}. The intercom opens for {(Settings.VoiceOnly.Value ? "voices only" : "anything loud")}. Muted players: {Mutes.Count}, with a volume of their own: {Volumes.Count}.";

        /// <summary>Only for the session's log, and not for the loader's.</summary>
        public static void Note(string text) => SessionLogs.Plugin.Note("Radio", text);

        public static void Tick()
        {
            _frames++;
            float now = Time.unscaledTime;
            if (now < _nextState)
                return;
            _nextState = now + StateEvery;
            string state = State();
            if (state != _state)
                Note("Now: " + state);
            _state = state;
            if (now >= _nextHealth)
            {
                if (_nextHealth > 0f && Air.Playing)
                    Note(Health(now));
                Remember(now);
            }
        }

        /// <summary>Everything that a call depends on, in one line.</summary>
        private static string State()
        {
            if (!Air.Playing)
                return "not in a match with others.";
            uint me = CrewCore.Game.MyId;
            Aboard? crew = World.Crew;
            string seat = crew is Aboard aboard ? $"{(aboard.Pilot == me ? "flying" : aboard.Has(me) ? "in the crew of" : "listed beside")} {aboard}" : World.Mine is Aircraft own ? $"alone in aircraft {own.persistentID.Id}" : "in no aircraft";
            return $"{Air.Standing}. Player {me}, side {World.Side}, {seat}. Intercom {(World.Crewed ? "has somebody at the other end" : "has nobody at the other end")}. Microphone {(Mic.Works ? "works" : "doesn't work")}. " +
                $"Radios: {(Air.With is uint[] with ? string.Join(" ", with) : "the host doesn't say")}.";
        }

        private static void Remember(float now)
        {
            _nextHealth = now + HealthEvery;
            _healthAt = now;
            _frames = 0;
            Vox ear = Talk.Ear;
            _before = (Plugin.Speaker.Asked, Air.Sent, Air.Came, Incoming.Lost, Incoming.Late, Incoming.Holes, Talk.Opened, Talk.OpenFor, ear.Listened, ear.Ignored);
        }

        private static string Health(float now)
        {
            float time = Math.Max(0.1f, now - _healthAt);
            return $"Last {time:0} s: {_frames / time:0} frames a second. Sound: {(Plugin.Speaker.Asked - _before.Asked) / time:0} blocks a second, {Plugin.Speaker.State}. " +
                $"Packets: {Air.Sent - _before.Sent} out, {Air.Came - _before.Came} in, {Incoming.Lost - _before.Lost} lost, {Incoming.Late - _before.Late} too late, {Incoming.Holes - _before.Holes} holes.{Ear()}";
        }

        /// <summary>
        /// What the open intercom did, and how the microphone is set. Without it a log says nothing about calls that began by themselves, and those are
        /// most of them: whether breathing opens them, or somebody can't be heard. Only numbers, and nothing of what was said.
        /// </summary>
        private static string Ear()
        {
            Vox ear = Talk.Ear;
            int listened = ear.Listened - _before.Listened;
            string text = listened < 50 ? "" : $" Open intercom: a voice opened it {Talk.Opened - _before.Opened} times for {(Talk.OpenFor - _before.OpenFor) * 0.04f:0.0} of {listened / 50} s, {ear.Ignored - _before.Ignored} sounds were no voice, room {Sound.Db(ear.Floor):0} dB.";
            MicCheck check = Mic.Check;
            return check.Loudness <= 0f ? text : $"{text} Microphone: {check.State}, words {Sound.Db(check.Loudness):0} dB, {check.Cut:P0} of them cut off.";
        }

        /// <summary>Everything as it is now, for a mark.</summary>
        public static string All()
        {
            var all = new StringBuilder($"{State()}\n  {Choices()}\n  {Health(Time.unscaledTime)}\n");
            foreach (Mate mate in World.Others().OrderBy(one => one.Id))
                all.Append($"  Player {mate.Id}: {(mate.Ours ? "our side" : "the other side")}, {(Air.With == null ? "radio unknown" : Array.IndexOf(Air.With, mate.Id) >= 0 ? "has a radio" : "no radio")}{(Mutes.Has(mate.Steam) ? ", muted" : "")}{(Volumes.Of(mate.Steam) is float own && own != 1f ? $", at {own:P0}" : "")}{(Air.Talks(mate.Id) ? ", talking" : "")}\n");
            foreach (string line in Air.Routes())
                all.Append("  ").Append(line).Append('\n');
            return all.ToString();
        }
    }
}
