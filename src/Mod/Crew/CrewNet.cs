using System;
using System.Collections.Generic;
using System.Linq;
using Mirage;
using Mirage.Serialization;
using NuclearOption.Networking;
using UnityEngine;

namespace CrewCore
{
    /// <summary>Host first, then answered. PCs with another number leave each other alone.</summary>
    internal struct CrewHello { public byte Protocol; public string Version; }

    /// <summary>To the host: please do this.</summary>
    internal struct CrewWish { public uint Aircraft; public byte Wish; public uint Whom; public byte Seat; public byte Job; }

    /// <summary>From the host: this crew as it is now.</summary>
    internal struct CrewNow { public byte[] Bytes; }

    /// <summary>From the host: that wasn't possible, and why.</summary>
    internal struct CrewNo { public string Why; }

    /// <summary>A crew member's hands, by way of the host to the PC that flies the aircraft.</summary>
    internal struct CrewHands { public uint Aircraft; public uint Player; public byte[] Bytes; }

    /// <summary>What the pilot feels, from the PC that flies, for everybody else aboard. A lost one doesn't matter.</summary>
    internal struct CrewPull { public uint Aircraft; public short Hundredths; }

    /// <summary>From the host: what they allow in this match. Only for versions that know it.</summary>
    internal struct CrewAllows { public byte What; }

    /// <summary>From the host to the pilot and whoever is meant: everybody who's invited into this aircraft now. Only for versions that know it.</summary>
    internal struct CrewInvites { public uint Aircraft; public uint[] Players; public byte[] Seats; }

    /// <summary>What somebody aboard has locked, newest first, for everyone else aboard.</summary>
    internal struct CrewTargets { public uint Aircraft; public uint Player; public uint[] Ids; }

    /// <summary>
    /// The crews between the PCs. The host has them, decides who gets what, and tells everyone on the same side who has this mod.
    /// Hands and targets only go to people aboard, and the host only takes them from somebody who sits there.
    /// </summary>
    internal static class CrewNet
    {
        /// <summary>Goes up whenever a message changes.</summary>
        public const byte Protocol = 2;

        private const float LookEvery = 0.5f, RepeatEvery = 5f, TargetsAgain = 2f;

        private static NetworkServer? _server;
        private static NetworkClient? _client;
        private static readonly HashSet<INetworkPlayer> Ready = new HashSet<INetworkPlayer>();
        /// <summary>Those of them who can be told what the host allows.</summary>
        private static readonly HashSet<INetworkPlayer> Hears = new HashSet<INetworkPlayer>();
        /// <summary>And those who know about invites.</summary>
        private static readonly HashSet<INetworkPlayer> Welcome = new HashSet<INetworkPlayer>();
        /// <summary>On the host all that are open, and elsewhere those that this player has given or got.</summary>
        private static readonly Invites Invited = new Invites();
        private static bool _hostInvites;
        /// <summary>On the host what everyone was told last, and elsewhere what the host has said.</summary>
        private static Allow _allowed;
        private static readonly Dictionary<uint, Crew> Crews = new Dictionary<uint, Crew>();
        private static readonly Dictionary<uint, float> Told = new Dictionary<uint, float>();
        /// <summary>On the host, who has heard of which crew. Whoever isn't meant to hear of it any more is told once that it's over.</summary>
        private static readonly Dictionary<uint, HashSet<INetworkPlayer>> Knows = new Dictionary<uint, HashSet<INetworkPlayer>>();
        /// <summary>Who has another version, until the host has been told. Their name may only be known a moment later.</summary>
        private static readonly Dictionary<INetworkPlayer, string> Differ = new Dictionary<INetworkPlayer, string>();
        /// <summary>Players whose version doesn't go together with this one. Said once for each.</summary>
        private static readonly HashSet<INetworkPlayer> Others = new HashSet<INetworkPlayer>();
        private static readonly Dictionary<uint, (uint Aircraft, uint[] Ids)> Locked = new Dictionary<uint, (uint, uint[])>();
        private static readonly CrewSync.Limit Asked = new CrewSync.Limit(), Moved = new CrewSync.Limit(80), Pulled = new CrewSync.Limit(40), Aimed = new CrewSync.Limit();
        private static bool _hostReady;

        /// <summary>The highest count that any crew has had. A new one starts above it, so nobody takes it for an old one of the same aircraft.</summary>
        private static uint _turns;
        private static string _hostVersion = "";
        private static float _nextLook, _targetsAt;
        private static uint[] _sent = Array.Empty<uint>();

        /// <summary>What crew members do, on the PC that flies them.</summary>
        public static readonly LastHands Hands = new LastHands();

        public static bool Hosting => _server != null && _server.Active;

        /// <summary>This PC is in a match whose host has the same mod.</summary>
        public static bool Works => Hosting || (_hostReady && _client != null && _client.Active);

        /// <summary>What the host allows in this match. Nothing until they have said so.</summary>
        public static Allow Allowed => Hosting ? HostRules.Mine : Works ? _allowed : Allow.None;

        /// <summary>The host knows about invites, so a pilot can give some.</summary>
        public static bool CanInvite => Hosting || (Works && _hostInvites);

        public static List<Invites.One> InvitedTo(uint aircraft) => Invited.Of(aircraft);

        /// <summary>What this player is invited into, while they could come.</summary>
        public static Invites.One? MyInvite =>
            Works && Invited.Any && Game.Own == null && Mine == null && Invited.For(Game.MyId) is Invites.One one && Game.Find(one.Aircraft) is Aircraft aircraft && Game.HasSeats(aircraft) ? one : (Invites.One?)null;

        /// <summary>For the crew window, while nothing works: what's in the way.</summary>
        public static string Why => Works ? "" : _client == null || !_client.Active ? "JOIN A MATCH FIRST" : _hostVersion.Length > 0 ? $"THE HOST HAS VERSION {_hostVersion}, YOU HAVE {Mod.Version}" : "THE HOST DOESN'T HAVE THIS MOD";

        public static IEnumerable<Crew> All => Crews.Values;

        public static Crew? Of(uint aircraft) => Crews.TryGetValue(aircraft, out Crew crew) ? crew : null;

        /// <summary>The crew this player is in, as the pilot or not. Null for a pilot alone.</summary>
        public static Crew? Mine
        {
            get
            {
                uint me = Game.MyId;
                if (me != 0)
                    foreach (Crew crew in Crews.Values)
                        if (crew.SeatOf(me) >= 0)
                            return crew;
                return null;
            }
        }

        public static void Register()
        {
            Writer<CrewHello>.Write = (w, m) => { w.WriteByte(m.Protocol); w.WriteString(m.Version); };
            Reader<CrewHello>.Read = r => new CrewHello { Protocol = r.ReadByte(), Version = r.ReadString() ?? "" };
            Writer<CrewWish>.Write = (w, m) => { w.WriteUInt32(m.Aircraft); w.WriteByte(m.Wish); w.WriteUInt32(m.Whom); w.WriteByte(m.Seat); w.WriteByte(m.Job); };
            Reader<CrewWish>.Read = r => new CrewWish { Aircraft = r.ReadUInt32(), Wish = r.ReadByte(), Whom = r.ReadUInt32(), Seat = r.ReadByte(), Job = r.ReadByte() };
            Writer<CrewNow>.Write = (w, m) => Put(w, m.Bytes, CrewBytes.Most);
            Reader<CrewNow>.Read = r => new CrewNow { Bytes = Take(r, CrewBytes.Most) };
            Writer<CrewNo>.Write = (w, m) => w.WriteString(m.Why);
            Reader<CrewNo>.Read = r => new CrewNo { Why = r.ReadString() ?? "" };
            Writer<CrewHands>.Write = (w, m) => { w.WriteUInt32(m.Aircraft); w.WriteUInt32(m.Player); Put(w, m.Bytes, CrewCore.Hands.Length); };
            Reader<CrewHands>.Read = r => new CrewHands { Aircraft = r.ReadUInt32(), Player = r.ReadUInt32(), Bytes = Take(r, CrewCore.Hands.Length) };
            Writer<CrewPull>.Write = (w, m) => { w.WriteUInt32(m.Aircraft); w.WriteByte((byte)(m.Hundredths >> 8)); w.WriteByte((byte)m.Hundredths); };
            Reader<CrewPull>.Read = r => new CrewPull { Aircraft = r.ReadUInt32(), Hundredths = (short)(r.ReadByte() << 8 | r.ReadByte()) };
            Writer<CrewAllows>.Write = (w, m) => w.WriteByte(m.What);
            Reader<CrewAllows>.Read = r => new CrewAllows { What = r.ReadByte() };
            Writer<CrewInvites>.Write = (w, m) =>
            {
                w.WriteUInt32(m.Aircraft);
                int count = Math.Min(Math.Min(m.Players.Length, m.Seats.Length), Invites.Most);
                w.WriteByte((byte)count);
                for (int i = 0; i < count; i++)
                {
                    w.WriteUInt32(m.Players[i]);
                    w.WriteByte(m.Seats[i]);
                }
            };
            Reader<CrewInvites>.Read = r =>
            {
                uint aircraft = r.ReadUInt32();
                int count = r.ReadByte();
                if (count > Invites.Most)
                    throw new FormatException("Too many invites in a crew message.");
                var read = new CrewInvites { Aircraft = aircraft, Players = new uint[count], Seats = new byte[count] };
                for (int i = 0; i < count; i++)
                    (read.Players[i], read.Seats[i]) = (r.ReadUInt32(), r.ReadByte());
                return read;
            };
            Writer<CrewTargets>.Write = (w, m) =>
            {
                w.WriteUInt32(m.Aircraft); w.WriteUInt32(m.Player);
                int count = Math.Min(m.Ids.Length, CrewCore.Hands.MostTargets);
                w.WriteByte((byte)count);
                for (int i = 0; i < count; i++)
                    w.WriteUInt32(m.Ids[i]);
            };
            Reader<CrewTargets>.Read = r =>
            {
                var read = new CrewTargets { Aircraft = r.ReadUInt32(), Player = r.ReadUInt32() };
                int count = r.ReadByte();
                if (count > CrewCore.Hands.MostTargets)
                    throw new FormatException("Too many targets in a crew message.");
                read.Ids = new uint[count];
                for (int i = 0; i < count; i++)
                    read.Ids[i] = r.ReadUInt32();
                return read;
            };
        }

        private static void Put(NetworkWriter w, byte[] bytes, int most)
        {
            int length = Math.Min(bytes.Length, most);
            w.WriteByte((byte)(length >> 8));
            w.WriteByte((byte)length);
            w.WriteBytes(bytes, 0, length);
        }

        private static byte[] Take(NetworkReader r, int most)
        {
            int length = r.ReadByte() << 8 | r.ReadByte();
            if (length > most)
                throw new FormatException("A crew message that's too long.");
            var bytes = new byte[length];
            r.ReadBytes(bytes, 0, length);
            return bytes;
        }

        // ---- Meeting ----

        public static void ServerStarted(NetworkServer server)
        {
            Forget();
            Ready.Clear();
            Hears.Clear();
            Welcome.Clear();
            Others.Clear();
            Differ.Clear();
            _server = server;
            _allowed = HostRules.Mine;
            Mod.Log.LogInfo($"When this PC hosts: {Allowance.Told(_allowed)}.");
            Listen<CrewHello>(server.MessageHandler, OnAnswer, false);
            Listen<CrewWish>(server.MessageHandler, (sender, wish) =>
            {
                if (Ready.Contains(sender) && sender.TryGetPlayer(out Player player) && Asked.Take(player.NetId, Time.unscaledTime) && Decide(player.NetId, wish) is string why)
                    sender.Send(new CrewNo { Why = why });
            }, false);
            Listen<CrewHands>(server.MessageHandler, (sender, hands) =>
            {
                if (!Ready.Contains(sender) || !sender.TryGetPlayer(out Player player) || !Moved.Take(player.NetId, Time.unscaledTime))
                    return;
                hands.Player = player.NetId;
                Hold(hands);
            }, false);
            Listen<CrewPull>(server.MessageHandler, (sender, pull) =>
            {
                if (Ready.Contains(sender) && sender.TryGetPlayer(out Player player) && Pulled.Take(player.NetId, Time.unscaledTime))
                    Pass(player.NetId, pull);
            }, false);
            Listen<CrewTargets>(server.MessageHandler, (sender, targets) =>
            {
                if (!Ready.Contains(sender) || !sender.TryGetPlayer(out Player player) || !Aimed.Take(player.NetId, Time.unscaledTime))
                    return;
                targets.Player = player.NetId;
                Share(targets);
            }, false);
        }

        public static void PlayerAccepted(INetworkPlayer player)
        {
            if (!player.IsHost)
                player.Send(new CrewHello { Protocol = Protocol, Version = Mod.Version });
        }

        public static void ClientStarted(NetworkClient client)
        {
            _client = client;
            _hostReady = false;
            _hostVersion = "";
            _hostInvites = false;
            if (client.IsHost)
                return;
            _allowed = Allow.None;
            _server = null;
            Forget();
            Listen<CrewHello>(client.MessageHandler, (host, hello) =>
            {
                _hostReady = hello.Protocol == Protocol;
                string version = CrewStations.Letters.Plain(hello.Version, "?", 20);
                _hostVersion = _hostReady ? "" : version;
                _hostInvites = _hostReady && Invites.Knows(version);
                host.Send(new CrewHello { Protocol = Protocol, Version = Mod.Version });
                Mod.Log.LogInfo(_hostReady ? $"The host has {Mod.Name} {version}. You can fly with a crew." : $"The host has {Mod.Name} {version}, which doesn't go together with {Mod.Version}.");
            }, true);
            Listen<CrewNow>(client.MessageHandler, (_, now) => Hear(now), true);
            Listen<CrewNo>(client.MessageHandler, (_, no) => CrewClient.Say(CrewStations.Letters.Plain(no.Why, "NOT POSSIBLE", 80)), true);
            Listen<CrewHands>(client.MessageHandler, (_, hands) => Feel(hands), true);
            Listen<CrewTargets>(client.MessageHandler, (_, targets) => Keep(targets), true);
            Listen<CrewPull>(client.MessageHandler, (_, pull) => Feel(pull), true);
            Listen<CrewInvites>(client.MessageHandler, (_, invites) => Invited.Set(invites.Aircraft, invites.Players, invites.Seats), true);
            Listen<CrewAllows>(client.MessageHandler, (_, allows) =>
            {
                _allowed = Allowance.Read(allows.What);
                Mod.Log.LogInfo($"The host says: {Allowance.Told(_allowed)}.");
            }, true);
        }

        private static void Listen<T>(MessageHandler messages, Action<INetworkPlayer, T> handler, bool beforeLogin) =>
            messages.RegisterHandler<T>((sender, message) => Mod.Try($"{typeof(T).Name} from {System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(sender)}", () => handler(sender, message)), beforeLogin);

        /// <summary>What the game does on the host when the pilot presses the key. The pilot's own call for it only works on their PC.</summary>
        private static void SwitchRadar(Aircraft aircraft) => aircraft.UserCode_CmdToggleRadar_1821461427();

        private static void OnAnswer(INetworkPlayer sender, CrewHello hello)
        {
            if (hello.Version != Mod.Version && !Ready.Contains(sender) && !Others.Contains(sender))
                Differ[sender] = CrewStations.Letters.Plain(hello.Version, "?", 20);
            if (hello.Protocol != Protocol)
            {
                if (Others.Add(sender))
                    Mod.Log.LogInfo($"A player has {Mod.Name} {CrewStations.Letters.Plain(hello.Version, "?", 20)}, which doesn't go together with {Mod.Version}.");
                return;
            }
            // The crews of their side come within a few seconds, once they have one.
            Ready.Add(sender);
            if (Invites.Knows(hello.Version))
                Welcome.Add(sender);
            if (Allowance.Hears(hello.Version) && Hears.Add(sender))
                sender.Send(new CrewAllows { What = (byte)HostRules.Mine });
        }

        /// <summary>The host has switched something, in the crew window or in the settings.</summary>
        private static void TellRules()
        {
            if (_allowed == HostRules.Mine)
                return;
            _allowed = HostRules.Mine;
            Mod.Log.LogInfo($"As the host you have now: {Allowance.Told(_allowed)}.");
            foreach (INetworkPlayer to in Hears)
                to.Send(new CrewAllows { What = (byte)_allowed });
        }

        private static void Forget()
        {
            Crews.Clear();
            Told.Clear();
            Knows.Clear();
            CrewPay.Forget();
            Mod.ForgetSenders();
            Locked.Clear();
            Invited.Clear();
            Hands.Clear();
            Asked.Clear();
            Moved.Clear();
            Aimed.Clear();
            Pulled.Clear();
            _sent = Array.Empty<uint>();
        }

        // ---- Deciding, on the host ----

        /// <summary>From this PC's own player.</summary>
        public static void Ask(uint aircraft, Wish wish, uint whom = 0, byte seat = 0, byte job = 0)
        {
            var asks = new CrewWish { Aircraft = aircraft, Wish = (byte)wish, Whom = whom, Seat = seat, Job = job };
            if (Hosting)
            {
                if (Decide(Game.MyId, asks) is string why)
                    CrewClient.Say(why);
            }
            else if (Works)
                _client!.Send(asks);
        }

        private static string? Decide(uint who, CrewWish asks)
        {
            var wish = (Wish)asks.Wish;
            Aircraft? aircraft = Game.Find(asks.Aircraft);
            if (who == 0 || aircraft == null || !Game.HasSeats(aircraft) || aircraft.Player == null)
                return "THAT AIRCRAFT ISN'T THERE ANY MORE";
            if (wish == Wish.Invite || wish == Wish.Uninvite)
                return Invite(who, asks, aircraft, wish == Wish.Invite);
            if (wish == Wish.Join || wish == Wish.Let)
            {
                Player? comes = Game.PlayerOf(wish == Wish.Join ? who : asks.Whom);
                if (comes == null || comes.HQ != aircraft.NetworkHQ)
                    return "NOT ON THE SAME SIDE";
                if (comes.Aircraft != null)
                    return "THEY HAVE AN AIRCRAFT OF THEIR OWN";
                if (!Game.CanBoard(aircraft))
                    return "ONLY ON THE GROUND, STANDING STILL";
                if (wish == Wish.Join && aircraft.Player.NetId != Game.MyId && !Ready.Contains(aircraft.Player.Owner))
                    return "THE PILOT DOESN'T HAVE THIS MOD, OR ANOTHER VERSION";
            }
            if (!Crews.TryGetValue(asks.Aircraft, out Crew crew))
            {
                if (wish != Wish.Join)
                    return "THERE'S NO CREW ABOARD";
                crew = new Crew(asks.Aircraft, aircraft.pilots.Length);
                crew.Seats[0] = aircraft.Player.NetId;
                crew.Turn = _turns;
                Crews[asks.Aircraft] = crew;
            }
            Func<int, bool> open = OpenIn(aircraft);
            int left = wish == Wish.Leave ? crew.SeatOf(who) : wish == Wish.Remove ? asks.Seat : -1;
            Invites.One? invite = wish == Wish.Join && Invited.Has(asks.Aircraft, who) ? Invited.Of(asks.Aircraft).Find(one => one.Player == who) : (Invites.One?)null;
            // Whoever is invited may have asked before that. Then they only have to be let in.
            string? why = invite != null && crew.Waiting.Contains(who) ? null : CrewRules.Do(crew, wish, who, asks.Whom, asks.Seat, asks.Job, open, Game.JobsOf(aircraft));
            if (why == null && invite is Invites.One given)
                why = CrewRules.Do(crew, Wish.Let, crew.Pilot, who, given.Seat, 0, open, Game.JobsOf(aircraft));
            if (why == null && (wish == Wish.Let || invite != null))
                Over(Invited.DropAll(wish == Wish.Let ? asks.Whom : who));
            if (why == null && wish == Wish.Switch)
                SwitchRadar(aircraft);
            if (why == null && left > 0)
                Mod.Try("Ejecting", () => CrewExit.Out(aircraft, left));
            // Somebody is only ever in one crew, and waits for one. A place elsewhere is only given up once this one took them.
            if (why == null && wish == Wish.Join)
                foreach (Crew other in Crews.Values.ToList())
                    if (other.Aircraft != asks.Aircraft && (other.SeatOf(who) > 0 || other.Waiting.Contains(who)) && CrewRules.Do(other, Wish.Leave, who, 0, 0, 0, _ => true, Array.Empty<Fitted>()) == null)
                        Tell(other);
            if (why == null)
                Tell(crew);
            else if (crew.Empty)
                Crews.Remove(asks.Aircraft);
            return why;
        }

        private static Func<int, bool> OpenIn(Aircraft aircraft)
        {
            string vehicle = Game.Vehicle(aircraft);
            return seat => Game.Open(vehicle, seat) && aircraft.pilots[seat] != null && !aircraft.pilots[seat].dead && !aircraft.pilots[seat].ejected;
        }

        /// <summary>A pilot invites somebody, or takes that back. Or whoever is invited doesn't want to.</summary>
        private static string? Invite(uint who, CrewWish asks, Aircraft aircraft, bool on)
        {
            float now = Time.unscaledTime;
            uint pilot = aircraft.Player.NetId, whom = asks.Whom;
            if (!on)
            {
                var gone = new List<Invites.One> { new Invites.One(asks.Aircraft, who == pilot ? whom : who, 0) };
                if (who == pilot ? !Invited.Drop(asks.Aircraft, whom) : !Invited.Refuse(asks.Aircraft, who, now))
                    return "THAT INVITE IS OVER";
                if (who != pilot)
                    Inform(pilot, CrewStations.Letters.Plain(Game.NameOf(who), "THEY", 24) + " CAN'T COME ABOARD NOW");
                Over(gone);
                return null;
            }
            if (who != pilot)
                return "ONLY THE PILOT CAN DO THAT";
            Player? guest = Game.PlayerOf(whom);
            if (guest == null || whom == pilot || guest.HQ != aircraft.NetworkHQ)
                return "NOT ON THE SAME SIDE";
            Crew? crew = Of(asks.Aircraft);
            if (crew != null && crew.SeatOf(whom) > 0)
                return "ALREADY ABOARD";
            if (guest.Aircraft != null)
                return "THEY HAVE AN AIRCRAFT OF THEIR OWN";
            if (Crews.Values.Any(other => other.SeatOf(whom) > 0))
                return "THEY SIT IN ANOTHER AIRCRAFT";
            if (!Game.CanBoard(aircraft))
                return "ONLY ON THE GROUND, STANDING STILL";
            if (whom != Game.MyId && !Ready.Contains(guest.Owner))
                return "THEY DON'T HAVE THIS MOD, OR ANOTHER VERSION";
            if (crew != null && CrewRules.FreeSeat(crew, OpenIn(aircraft)) < 0)
                return "NO FREE SEAT";
            // They have asked already, so this is the yes.
            if (crew != null && crew.Waiting.Contains(whom))
                return Decide(who, new CrewWish { Aircraft = asks.Aircraft, Wish = (byte)Wish.Let, Whom = whom, Seat = asks.Seat });
            if (whom != Game.MyId && !Welcome.Contains(guest.Owner))
                return "THEY NEED A NEWER VERSION FOR THAT";
            if (Invited.Add(asks.Aircraft, whom, asks.Seat, now) is string why)
                return why;
            Mod.Log.LogInfo($"Player {pilot} has invited player {whom} aboard aircraft {asks.Aircraft}, into seat {asks.Seat}.");
            Tell(asks.Aircraft, pilot, whom);
            return null;
        }

        /// <summary>A line of text for one player, on whatever PC they are.</summary>
        private static void Inform(uint player, string text)
        {
            if (player == Game.MyId)
                CrewClient.Say(text);
            else if (Game.PlayerOf(player) is Player one && one.Owner != null && Ready.Contains(one.Owner))
                one.Owner.Send(new CrewNo { Why = text });
        }

        /// <summary>To the pilots and to those who were invited: these are over.</summary>
        private static void Over(List<Invites.One> gone)
        {
            foreach (IGrouping<uint, Invites.One> each in gone.GroupBy(one => one.Aircraft))
                Tell(each.Key, each.Select(one => one.Player).Append(Game.Find(each.Key) is Aircraft aircraft && aircraft.Player != null ? aircraft.Player.NetId : 0).ToArray());
        }

        /// <summary>To these players, who is invited into that aircraft now.</summary>
        private static void Tell(uint aircraft, params uint[] players)
        {
            List<Invites.One> open = Invited.Of(aircraft);
            var message = new CrewInvites { Aircraft = aircraft, Players = open.ConvertAll(one => one.Player).ToArray(), Seats = open.ConvertAll(one => one.Seat).ToArray() };
            foreach (uint player in players)
                if (player != 0 && player != Game.MyId && Game.PlayerOf(player) is Player to && to.Owner != null && !to.Owner.IsHost && Welcome.Contains(to.Owner))
                    to.Owner.Send(message);
        }

        /// <summary>To everyone on that side who has the mod.</summary>
        private static void Tell(Crew crew)
        {
            Told[crew.Aircraft] = Time.unscaledTime;
            _turns = Math.Max(_turns, crew.Turn);
            var now = new CrewNow { Bytes = CrewBytes.Write(crew) };
            FactionHQ? side = Game.Find(crew.Aircraft) is Aircraft aircraft ? aircraft.NetworkHQ : null;
            if (!Knows.TryGetValue(crew.Aircraft, out HashSet<INetworkPlayer> knows))
                Knows[crew.Aircraft] = knows = new HashSet<INetworkPlayer>();
            foreach (INetworkPlayer to in Ready.ToList())
                if (to.TryGetPlayer(out Player player) && (side == null || player.HQ == side || crew.SeatOf(player.NetId) >= 0))
                {
                    to.Send(now);
                    knows.Add(to);
                }
                else if (knows.Remove(to))
                    // On the other side now, or between two missions. For them it's over, or they'd sit in that seat for good.
                    to.Send(new CrewNow { Bytes = CrewBytes.Write(new Crew(crew.Aircraft, 1) { Turn = crew.Turn }) });
            if (crew.Empty)
            {
                Crews.Remove(crew.Aircraft);
                Knows.Remove(crew.Aircraft);
                Told.Remove(crew.Aircraft);
            }
        }

        /// <summary>Twice a second on the host: who has gone, who has another aircraft, and what's still fitted.</summary>
        private static void Look(float now)
        {
            if (Invited.Any)
                Over(Invited.Clean(id => Game.Find(id) is Aircraft there && !there.disabled && !there.HasEjected() && there.Player != null ? Game.CanBoard(there) : (bool?)null,
                    one => Game.PlayerOf(one.Player) is Player guest && guest.Aircraft == null && Game.Find(one.Aircraft) is Aircraft to && guest.HQ == to.NetworkHQ && to.Player != guest && !Crews.Values.Any(crew => crew.SeatOf(one.Player) > 0), now));
            foreach (Crew crew in Crews.Values.ToList())
            {
                Aircraft? aircraft = Game.Find(crew.Aircraft);
                bool changed;
                if (aircraft == null || aircraft.disabled || aircraft.HasEjected() || aircraft.Player == null)
                {
                    for (int seat = 1; seat < crew.Seats.Length; seat++)
                        crew.Seats[seat] = 0;
                    crew.Waiting.Clear();
                    crew.Handed.Clear();
                    crew.Wanted.Clear();
                    crew.Turn++;
                    changed = true;
                }
                else
                {
                    // The pilot is hit, and somebody beside them can still fly.
                    bool lost = aircraft.pilots[0] != null && aircraft.pilots[0].dead && crew.Seats.Length > 1 && crew.Seats[1] != 0 && !aircraft.pilots[1].dead && crew.HolderOf(Job.Flight) == 0;
                    if (lost)
                    {
                        crew.Handed[Job.Flight] = 1;
                        crew.Turn++;
                        Mod.Log.LogInfo("The pilot is lost. The second seat has the stick.");
                    }
                    changed = lost | CrewRules.Clean(crew, aircraft.Player.NetId, player => Game.PlayerOf(player) is Player one && one.Aircraft == null && one.HQ == aircraft.NetworkHQ, Game.JobsOf(aircraft));
                }
                if (changed || !Told.TryGetValue(crew.Aircraft, out float at) || now - at >= RepeatEvery)
                    Tell(crew);
            }
        }

        // ---- Hearing, on everyone else's PC ----

        private static void Hear(CrewNow now)
        {
            if (!(CrewBytes.Read(now.Bytes) is Crew crew))
                return;
            if (Crews.TryGetValue(crew.Aircraft, out Crew had) && (int)(crew.Turn - had.Turn) < 0)
                return;
            if (crew.Empty)
                Crews.Remove(crew.Aircraft);
            else
                Crews[crew.Aircraft] = crew;
        }

        // ---- Hands ----

        /// <summary>From this PC's own crew member.</summary>
        public static void Send(uint aircraft, Hands hands)
        {
            var message = new CrewHands { Aircraft = aircraft, Player = Game.MyId, Bytes = hands.Write() };
            if (Hosting)
                Hold(message);
            else if (Works)
                _client!.Send(message, Channel.Unreliable);
        }

        /// <summary>On the host: only from somebody who sits there, and on to the pilot's PC.</summary>
        private static void Hold(CrewHands message)
        {
            if (!(Of(message.Aircraft) is Crew crew) || crew.SeatOf(message.Player) <= 0 || !CrewCore.Hands.TryRead(message.Bytes, out Hands hands))
                return;
            CrewPay.Note(crew, message.Player, hands);
            if (Game.PlayerOf(crew.Pilot) is Player pilot && pilot.Owner != null && !pilot.Owner.IsHost)
                pilot.Owner.Send(message, Channel.Unreliable);
            else
                Hands.Put(message.Player, hands, Time.unscaledTime);
        }

        /// <summary>On the pilot's PC.</summary>
        private static void Feel(CrewHands message)
        {
            if (Mine is Crew crew && crew.Aircraft == message.Aircraft && crew.Pilot == Game.MyId && crew.SeatOf(message.Player) > 0 && CrewCore.Hands.TryRead(message.Bytes, out Hands hands))
                Hands.Put(message.Player, hands, Time.unscaledTime);
        }

        // ---- What the pilot feels ----

        /// <summary>From this PC's own pilot.</summary>
        public static void SendPull(uint aircraft, float g)
        {
            var message = new CrewPull { Aircraft = aircraft, Hundredths = Pull.Pack(g) };
            if (Hosting)
                Pass(Game.MyId, message);
            else if (Works)
                _client!.Send(message, Channel.Unreliable);
        }

        /// <summary>On the host: only from the one who sits in front, and only to those who sit with them.</summary>
        private static void Pass(uint from, CrewPull message)
        {
            if (!(Of(message.Aircraft) is Crew crew) || crew.Pilot != from || from == 0)
                return;
            foreach (uint member in crew.Members)
                if (Game.PlayerOf(member) is Player to && to.Owner != null)
                    if (to.Owner.IsHost)
                        Feel(message);
                    else if (Ready.Contains(to.Owner))
                        to.Owner.Send(message, Channel.Unreliable);
        }

        private static void Feel(CrewPull message)
        {
            if (Mine is Crew crew && crew.Aircraft == message.Aircraft && crew.SeatOf(Game.MyId) > 0)
                Strain.Felt.Hear(Pull.Unpack(message.Hundredths), Time.unscaledTime);
        }

        // ---- Targets ----

        /// <summary>What somebody aboard has locked, as far as this PC knows. Newest first.</summary>
        public static uint[] TargetsOf(uint player, uint aircraft) => Locked.TryGetValue(player, out (uint Aircraft, uint[] Ids) one) && one.Aircraft == aircraft ? one.Ids : Array.Empty<uint>();

        /// <summary>This PC's own, whenever they change, and now and then for whoever came aboard since.</summary>
        public static void SendTargets(uint aircraft, List<Unit> units)
        {
            uint[] ids = units.Where(unit => unit != null && !unit.disabled).Select(unit => unit.persistentID.Id).Take(CrewCore.Hands.MostTargets).ToArray();
            float now = Time.unscaledTime;
            if (now - _targetsAt < (ids.SequenceEqual(_sent) ? TargetsAgain : 0.1f))
                return;
            _targetsAt = now;
            _sent = ids;
            var message = new CrewTargets { Aircraft = aircraft, Player = Game.MyId, Ids = ids };
            if (Hosting)
                Share(message);
            else if (Works)
                _client!.Send(message);
        }

        private static void Share(CrewTargets message)
        {
            if (!(Of(message.Aircraft) is Crew crew) || crew.SeatOf(message.Player) < 0)
                return;
            Locked[message.Player] = (message.Aircraft, message.Ids);
            foreach (uint aboard in crew.Seats)
                if (aboard != 0 && aboard != message.Player && Game.PlayerOf(aboard) is Player to && to.Owner != null && !to.Owner.IsHost && Ready.Contains(to.Owner))
                    to.Owner.Send(message);
        }

        private static void Keep(CrewTargets message)
        {
            if (Mine is Crew crew && crew.Aircraft == message.Aircraft && crew.SeatOf(message.Player) >= 0)
                Locked[message.Player] = (message.Aircraft, message.Ids);
        }

        // ---- Every frame ----

        public static void Tick()
        {
            float now = Time.unscaledTime;
            if (!Hosting || now < _nextLook)
                return;
            _nextLook = now + LookEvery;
            Ready.RemoveWhere(one => one == null || one.Connection == null || !one.IsAuthenticated);
            Hears.RemoveWhere(one => !Ready.Contains(one));
            Welcome.RemoveWhere(one => !Ready.Contains(one));
            foreach (INetworkPlayer one in Differ.Keys.ToList())
                if (one == null || one.Connection == null || !one.IsAuthenticated)
                    Differ.Remove(one!);
                else if (one.TryGetPlayer(out Player player))
                {
                    string told = $"{CrewStations.Letters.Plain(Game.NameOf(player.NetId), "A PLAYER", 24)} HAS VERSION {Differ[one]}, YOU HAVE {Mod.Version}";
                    Differ.Remove(one);
                    Mod.Log.LogWarning($"Player {player.NetId} has another version than this PC, {Mod.Version}. Everyone should have the same.");
                    CrewClient.Say(told);
                }
            TellRules();
            Look(now);
        }
    }
}
