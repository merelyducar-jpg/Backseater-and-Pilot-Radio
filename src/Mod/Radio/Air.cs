using System;
using System.Collections.Generic;
using Mirage;
using NuclearOption.Networking;
using UnityEngine;

namespace PilotRadio
{
    /// <summary>
    /// Every packet goes to the host, and the host passes it on to those it's for. The host says who talks and from where, so nobody
    /// can speak for somebody else, and it never sends anything to the other side.
    /// </summary>
    internal static class Air
    {
        private static NetworkServer? _server;
        private static NetworkClient? _client;
        /// <summary>Host: PCs that answered with the same version. The flight is for those with 0.2.0, and everybody else counts as in the first.</summary>
        private static readonly Dictionary<INetworkPlayer, byte> Ready = new Dictionary<INetworkPlayer, byte>();
        private static readonly Tap Tap = new Tap();
        private static readonly Dictionary<uint, (uint Aircraft, float At)> Seats = new Dictionary<uint, (uint, float)>();
        private static readonly Dictionary<(uint, Net), (ushort Call, Incoming Voice, uint Aircraft)> Calls = new Dictionary<(uint, Net), (ushort, Incoming, uint)>();
        /// <summary>Host: those who know the list of who has the radio.</summary>
        private static readonly HashSet<INetworkPlayer> Readers = new HashSet<INetworkPlayer>();
        /// <summary>When something last came in from each player, muted or not.</summary>
        private static readonly Dictionary<uint, float> Last = new Dictionary<uint, float>();
        private static uint[] _told = Array.Empty<uint>();
        private static uint[]? _with;
        private static bool _retell;
        private static float _listAt;
        private static bool _hostReady;
        private static float _next;

        /// <summary>Goes up with every match, so something can be said once in each.</summary>
        public static int Match { get; private set; }

        private static bool Hosting => _server != null && _server.Active;

        /// <summary>In a match with other players. Alone, the game hosts one too, and there the microphone stays shut.</summary>
        public static bool Playing => _client != null && _client.Active && GameManager.gameState == GameState.Multiplayer;

        /// <summary>And the host has the radio too.</summary>
        public static bool Works => Playing && (Hosting || _hostReady);

        public static void ServerStarted(NetworkServer server)
        {
            Forget();
            Ready.Clear();
            Readers.Clear();
            Tap.Clear();
            _server = server;
            Listen<RadioHello>(server.MessageHandler, OnAnswer, false);
            Listen<RadioTune>(server.MessageHandler, OnTune, false);
            Listen<RadioVoice>(server.MessageHandler, OnVoice, false);
        }

        public static void PlayerAccepted(INetworkPlayer player)
        {
            if (!player.IsHost)
                player.Send(new RadioHello { Protocol = Messages.Protocol });
        }

        public static void ClientStarted(NetworkClient client)
        {
            _client = client;
            Match++;
            _hostReady = false;
            if (client.IsHost)
                return;
            _server = null;
            Forget();
            Listen<RadioHello>(client.MessageHandler, OnGreeting, true);
            Listen<RadioList>(client.MessageHandler, (_, list) => _with = list.Players, false);
            Listen<RadioVoice>(client.MessageHandler, (host, voice) => Deliver(voice), true);
        }

        private static void Listen<T>(MessageHandler messages, Action<INetworkPlayer, T> handler, bool beforeLogin) =>
            messages.RegisterHandler<T>((sender, message) => Plugin.Try(typeof(T) == typeof(RadioVoice) ? Plugin.Network : Plugin.Meeting, () => handler(sender, message)), beforeLogin);

        private static void Forget()
        {
            Calls.Clear();
            Seats.Clear();
            Last.Clear();
            _with = null;
            Mutes.Forget();
            Volumes.Forget();
            foreach (Receiver set in Plugin.Speaker.Sets)
                set.Clear();
        }

        private static void OnGreeting(INetworkPlayer host, RadioHello hello)
        {
            _hostReady = hello.Protocol == Messages.Protocol;
            host.Send(new RadioHello { Protocol = Messages.Protocol });
            if (_hostReady)
            {
                host.Send(new RadioTune { Flight = 1 });
                Plugin.Log.LogInfo("The host has the radio.");
            }
            else
                Plugin.Log.LogWarning("The host has another version of the radio, so it's off in this match.");
        }

        private static void OnAnswer(INetworkPlayer sender, RadioHello hello)
        {
            if (hello.Protocol == Messages.Protocol && !Ready.ContainsKey(sender))
                Ready[sender] = 1;
            Plugin.Log.LogInfo(hello.Protocol == Messages.Protocol ? "A player with the radio joined." : "A player with another version of the radio joined. They can't talk or listen.");
        }

        private static void OnTune(INetworkPlayer sender, RadioTune tune)
        {
            if (!Ready.ContainsKey(sender) || tune.Flight < 1 || tune.Flight > Rules.Flights)
                return;
            Ready[sender] = tune.Flight;
            Readers.Add(sender);
            _retell = true;
        }

        private static void OnVoice(INetworkPlayer sender, RadioVoice voice)
        {
            if (Ready.TryGetValue(sender, out byte flight) && sender.TryGetPlayer(out Player player) && player != null && Tap.Take(player.NetId, Time.unscaledTime))
                PassOn(player, flight, voice);
        }

        /// <summary>From the player at this PC.</summary>
        public static void Send(RadioVoice voice)
        {
            Sent++;
            if (Hosting)
            {
                if (World.Me is Player me)
                    PassOn(me, 0, voice);
            }
            else if (Works)
                _client!.Send(voice, Channel.Unreliable);
        }

        private static void PassOn(Player player, byte flight, RadioVoice voice)
        {
            Person from = PersonOf(player, flight);
            voice.Talker = from.Id;
            voice.Aircraft = from.Aircraft;
            int heard = 0;
            INetworkPlayer? broken = null;
            foreach (KeyValuePair<INetworkPlayer, byte> one in Ready)
                if (one.Key.TryGetPlayer(out Player to) && to != null && Rules.Hears(voice.Net, from, PersonOf(to, one.Value)))
                    try
                    {
                        one.Key.Send(voice, Channel.Unreliable);
                        heard++;
                    }
                    catch (Exception e)
                    {
                        broken = one.Key;
                        Plugin.Log.LogWarning($"Player {to.NetId} can't be sent anything, so they're off the radio: {e.Message}");
                    }
            // Only they lose it, and not everybody.
            if (broken != null)
                PlayerLeft(broken);
            if (World.Me is Player me && Rules.Hears(voice.Net, from, PersonOf(me, 1)))
            {
                Deliver(voice);
                heard++;
            }
            // One line for each call, so a flight's log says who it went to. Only numbers, and no names.
            if (voice.Number == 0)
                Plugin.Log.LogInfo($"{voice.Net} call from player {from.Id}, aircraft {from.Aircraft}: passed on to {heard} of {Ready.Count + (World.Me == null ? 0 : 1) - 1} others with the radio.");
        }

        private static Person PersonOf(Player player, byte flight)
        {
            uint id = player.NetId;
            // Asked four times a second at most: a voice is 25 packets, and this goes for everyone who might hear it.
            if (!Seats.TryGetValue(id, out (uint Aircraft, float At) seat) || Time.unscaledTime - seat.At > 0.25f)
                Seats[id] = seat = (World.AircraftOf(player), Time.unscaledTime);
            return new Person(id, player.HQ != null ? player.HQ.NetId : 0, seat.Aircraft, flight);
        }

        /// <summary>To the headset of this PC.</summary>
        public static void Deliver(RadioVoice voice)
        {
            if (voice.Net > Net.Flight)
                return;
            Last[voice.Talker] = Time.unscaledTime;
            Came++;
            if (Mutes.Silent(voice.Talker))
                return;
            (uint, Net) key = (voice.Talker, voice.Net);
            if (!Calls.TryGetValue(key, out (ushort Call, Incoming Voice, uint Aircraft) call) || call.Call != voice.Call
                // Given up while the line or a PC stood still, and now they're heard again in the middle of it.
                || (call.Voice.Over && !call.Voice.Ended && !voice.End))
            {
                // One that was held up on the way belongs to a call that's over.
                if (call.Voice != null && Incoming.Ahead(voice.Call, call.Call) < 0)
                    return;
                call.Voice?.Skip();
                Calls[key] = call = (voice.Call, new Incoming(voice.Talker, voice.Number), voice.Aircraft);
                call.Voice.Volume = Volumes.For(voice.Talker);
                call.Voice.Clarity = voice.Net == Net.Intercom ? 1f : World.Clarity(voice.Aircraft);
                Plugin.Speaker.Sets[(int)Rules.SetOf(voice.Net)].Add(call.Voice);
                Plugin.Log.LogInfo($"Hearing player {voice.Talker} on {voice.Net}, {call.Voice.Clarity:P0} clear.");
            }
            call.Voice.Add(voice.Number, voice.Sound, voice.End);
        }

        public static void Tick()
        {
            if (_client != null && !_client.Active)
            {
                // The match is over.
                _client = null;
                _server = null;
                _hostReady = false;
                Ready.Clear();
                Readers.Clear();
                Forget();
            }
            if (Hosting && Time.unscaledTime >= _listAt)
                TellList();
            if (!Playing || Time.unscaledTime < _next)
                return;
            _next = Time.unscaledTime + 0.2f;
            foreach (KeyValuePair<(uint, Net Net), (ushort Call, Incoming Voice, uint Aircraft)> call in Calls)
                if (call.Key.Net != Net.Intercom && !call.Value.Voice.Over)
                    call.Value.Voice.Clarity = World.Clarity(call.Value.Aircraft);
        }

        public static void PlayerLeft(INetworkPlayer player)
        {
            Ready.Remove(player);
            Readers.Remove(player);
        }

        /// <summary>Host, once a second: who has the radio, whenever that has changed. A player's number is only there once they're in the match.</summary>
        private static void TellList()
        {
            _listAt = Time.unscaledTime + 1f;
            var with = new List<uint>();
            if (World.Me is Player me)
                with.Add(me.NetId);
            foreach (INetworkPlayer one in Ready.Keys)
                if (one.TryGetPlayer(out Player player) && player != null)
                    with.Add(player.NetId);
            with.Sort();
            _with = with.ToArray();
            bool same = !_retell && _with.Length == _told.Length;
            for (int i = 0; same && i < _with.Length; i++)
                same = _with[i] == _told[i];
            if (same)
                return;
            _told = _with;
            _retell = false;
            foreach (INetworkPlayer reader in Readers)
                reader.Send(new RadioList { Players = _with });
        }

        /// <summary>Packets since the start: from this PC, and to its headset.</summary>
        public static int Sent, Came;

        /// <summary>For the log: who this PC is in the match.</summary>
        public static string Standing => Hosting ? $"Hosting, {Ready.Count} other PCs have the radio" : _hostReady ? "Guest, the host has the radio" : "Guest, THE HOST HASN'T ANSWERED";

        /// <summary>Host, for the log: where each player sits as far as the radio knows, because that decides who's on the same intercom.</summary>
        public static IEnumerable<string> Routes()
        {
            if (!Hosting)
                yield break;
            foreach (INetworkPlayer one in Ready.Keys)
                yield return one.TryGetPlayer(out Player player) && player != null ? $"To player {player.NetId}: side {(player.HQ != null ? player.HQ.NetId : 0)}, aircraft {World.AircraftOf(player)}" : "To a PC whose player isn't in the match yet";
        }

        /// <summary>The players in this match who have the radio, or null with a host whose version doesn't say.</summary>
        public static uint[]? With => _with;

        /// <summary>Whether something is coming in from them now, also while they're muted.</summary>
        public static bool Talks(uint player) => Last.TryGetValue(player, out float at) && Time.unscaledTime - at < 0.3f;

        /// <summary>Makes a player louder or softer at once, also in a call that's on.</summary>
        public static void Volume(uint player, float volume)
        {
            foreach (KeyValuePair<(uint Talker, Net), (ushort Call, Incoming Voice, uint Aircraft)> call in Calls)
                if (call.Key.Talker == player)
                    call.Value.Voice.Volume = volume;
        }

        /// <summary>Takes a player off this PC's headset at once.</summary>
        public static void Silence(uint player)
        {
            foreach (Net net in new[] { Net.Intercom, Net.Team, Net.Flight })
                Calls.Remove((player, net));
            foreach (Receiver set in Plugin.Speaker.Sets)
                set.Drop(player);
        }
    }
}
