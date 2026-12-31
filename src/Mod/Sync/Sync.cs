using System;
using System.Collections.Generic;
using System.Linq;
using Mirage;
using NuclearOption.Networking;
using UnityEngine;

namespace CrewSync
{
    /// <summary>
    /// The PC that simulates an aircraft knows its real charge: the game drains it there, also for the jammers and lasers crew
    /// run. That PC tells the host, and the host tells the crew. Only people aboard the same aircraft are told anything. Screens
    /// go the same way, each from the PC of whoever sits at it.
    /// </summary>
    internal static class Sync
    {
        private const float PowerEvery = RemoteLevel.Sent, StockEvery = 1f, ReportEvery = 10f, ResendEvery = 2f;

        private static NetworkServer? _server;
        private static NetworkClient? _client;
        /// <summary>Host: PCs that answered with the same version.</summary>
        private static readonly HashSet<INetworkPlayer> Ready = new HashSet<INetworkPlayer>();
        /// <summary>Those of them that take screens too.</summary>
        private static readonly HashSet<INetworkPlayer> Watching = new HashSet<INetworkPlayer>();
        /// <summary>And those that take orders for the jammer.</summary>
        private static readonly HashSet<INetworkPlayer> Jamming = new HashSet<INetworkPlayer>();
        private static readonly Limit Passed = new Limit(), Ordered = new Limit();
        private static bool _hostReady, _hostScreens, _hostJams;
        private static readonly Dictionary<uint, Follower> Followers = new Dictionary<uint, Follower>();
        private static readonly Dictionary<uint, float> TriggerAt = new Dictionary<uint, float>(), Resent = new Dictionary<uint, float>(), Told = new Dictionary<uint, float>();
        private static byte _sequence;
        private static float _nextPower, _nextStock, _nextScreen;

        private static bool Hosting => _server != null && _server.Active;

        /// <summary>For <see cref="SharedScreens"/>.</summary>
        public static bool PassesScreens => Hosting || (_hostScreens && _client != null && _client.Active);

        /// <summary>For <see cref="SharedJammer"/>.</summary>
        public static bool PassesJammer => Jammer.Works && (Hosting || (_hostJams && _client != null && _client.Active));

        public static void ServerStarted(NetworkServer server)
        {
            Forget();
            Ready.Clear();
            Watching.Clear();
            Jamming.Clear();
            Passed.Clear();
            Ordered.Clear();
            _server = server;
            Listen<SyncHello>(server.MessageHandler, OnAnswer, false);
            Listen<SyncPower>(server.MessageHandler, FromPilot, false);
            Listen<SyncStock>(server.MessageHandler, FromPilot, false);
            Listen<SyncAsk>(server.MessageHandler, OnAsk, false);
            Listen<SyncScreen>(server.MessageHandler, FromSeat, false);
            Listen<SyncJam>(server.MessageHandler, FromJammer, false);
            Listen<SyncJammed>(server.MessageHandler, FromPilot, false);
            Plugin.Log.LogInfo("Hosting.");
        }

        public static void PlayerAccepted(INetworkPlayer player)
        {
            if (!player.IsHost)
                player.Send(Hello);
        }

        private static SyncHello Hello => new SyncHello { Protocol = Messages.Protocol, Screens = Messages.Screens, Jammer = Jammer.Works ? Messages.Jammer : (byte)0 };

        public static void ClientStarted(NetworkClient client)
        {
            _client = client;
            _hostReady = _hostScreens = _hostJams = false;
            // The host's own side has started already, and has forgotten everything itself.
            if (client.IsHost)
                return;
            _server = null;
            Forget();
            Listen<SyncHello>(client.MessageHandler, OnGreeting, true);
            Listen<SyncPower>(client.MessageHandler, FromHost, true);
            Listen<SyncStock>(client.MessageHandler, FromHost, true);
            Listen<SyncScreen>(client.MessageHandler, FromHost, true);
            Listen<SyncJam>(client.MessageHandler, FromHost, true);
            Listen<SyncJammed>(client.MessageHandler, FromHost, true);
            Plugin.Log.LogInfo("Joining. Waiting to hear whether the host shares resources and screens.");
        }

        private static void Listen<T>(MessageHandler messages, Action<INetworkPlayer, T> handler, bool beforeLogin)
        {
            string part = typeof(T) == typeof(SyncHello) ? Plugin.Joining : typeof(T) == typeof(SyncScreen) ? Plugin.Screens : typeof(T) == typeof(SyncJam) || typeof(T) == typeof(SyncJammed) ? Plugin.Jam : Plugin.Resources;
            messages.RegisterHandler<T>((sender, message) => Plugin.Try(part, () => handler(sender, message)), beforeLogin);
        }

        private static void Forget()
        {
            Followers.Clear();
            TriggerAt.Clear();
            Resent.Clear();
            Told.Clear();
            SharedScreens.Forget();
            Jammer.Forget();
        }

        private static void OnGreeting(INetworkPlayer host, SyncHello hello)
        {
            _hostReady = hello.Protocol == Messages.Protocol;
            _hostScreens = _hostReady && hello.Screens == Messages.Screens;
            _hostJams = _hostReady && hello.Jammer == Messages.Jammer;
            host.Send(Hello);
            if (_hostReady)
                Plugin.Log.LogInfo($"Resources will be shared{(_hostScreens ? ", and so will screens" : ". Its version doesn't pass on screens, so those stay separate")}. The jammer's page {(_hostJams ? "works with it" : "needs a newer version there")}.");
            else
                Plugin.Log.LogWarning("The host has another version. Nothing is shared until everyone has the same one.");
        }

        private static void OnAnswer(INetworkPlayer sender, SyncHello hello)
        {
            if (hello.Protocol == Messages.Protocol)
                Ready.Add(sender);
            bool screens = hello.Protocol == Messages.Protocol && hello.Screens == Messages.Screens;
            if (screens)
                Watching.Add(sender);
            if (hello.Protocol == Messages.Protocol && hello.Jammer == Messages.Jammer)
                Jamming.Add(sender);
            Plugin.Log.LogInfo(screens ? "A player joined who shares resources and screens." : hello.Protocol == Messages.Protocol ? "A player with an older version joined. Resources are shared with them, but not screens." : "A player with another version of CrewSync joined. Nothing is shared with them.");
        }

        private static Follower FollowerOf(uint aircraft)
        {
            if (!Followers.TryGetValue(aircraft, out Follower follower))
                Followers[aircraft] = follower = new Follower(aircraft);
            return follower;
        }

        // ---- From the pilot's PC, on the host ----

        /// <summary>Only the player in the pilot seat may speak for an aircraft.</summary>
        private static bool FliesIt(INetworkPlayer sender, uint aircraft, out Aboard aboard)
        {
            aboard = CrewMod.All().FirstOrDefault(a => a.Aircraft == aircraft);
            return aboard.Crew != null && Ready.Contains(sender) && sender.TryGetPlayer(out Player player) && player.NetId == aboard.Pilot;
        }

        private static void FromPilot(INetworkPlayer sender, SyncPower power)
        {
            if (!FliesIt(sender, power.Aircraft, out Aboard aboard))
                return;
            FollowerOf(power.Aircraft).Hear(power, Time.unscaledTime);
            foreach (INetworkPlayer crew in CrewOf(aboard))
                crew.Send(power, Channel.Unreliable);
        }

        private static void FromPilot(INetworkPlayer sender, SyncStock stock)
        {
            if (!FliesIt(sender, stock.Aircraft, out Aboard aboard))
                return;
            Resend(stock.Aircraft, FollowerOf(stock.Aircraft).Compare(stock, Time.unscaledTime, true));
            foreach (INetworkPlayer crew in CrewOf(aboard))
                crew.Send(stock);
        }

        private static void OnAsk(INetworkPlayer sender, SyncAsk ask)
        {
            if (Ready.Contains(sender) && sender.TryGetPlayer(out Player player)
                && CrewMod.All().Any(a => a.Aircraft == ask.Aircraft && a.Crew.Contains(player.NetId)))
                Resend(ask.Aircraft, ask.Stations);
        }

        /// <summary>The game's own message for this. It goes to everyone, the pilot too, so all end up with the host's count.</summary>
        private static void Resend(uint id, uint stations)
        {
            if (stations == 0 || !Stock.TryGetAircraft(id, out Aircraft aircraft)
                || Resent.TryGetValue(id, out float at) && Time.unscaledTime - at < ResendEvery)
                return;
            Resent[id] = Time.unscaledTime;
            for (int i = 0; i < aircraft.weaponStations.Count && i < Messages.CountermeasureBit; i++)
            {
                if ((stations & 1u << i) == 0 || !Stock.IsGuns(aircraft.weaponStations[i]))
                    continue;
                aircraft.SendRpcSyncAmmoCount(i);
                Plugin.Log.LogInfo($"Ammunition: sent {Stock.NameOf(aircraft.weaponStations[i])} to everyone again.");
            }
        }

        /// <summary>Host: the crew's PCs, without the host's own.</summary>
        private static IEnumerable<INetworkPlayer> CrewOf(Aboard aboard) =>
            UnitRegistry.playerLookup.Values.Where(p => p != null && p.Owner != null && aboard.Crew.Contains(p.NetId)).Select(p => p.Owner).Where(Ready.Contains);

        // ---- From the host, on a crew member's PC ----

        private static bool IsAboard(uint aircraft) => CrewMod.Mine() is Aboard mine && mine.Aircraft == aircraft;

        private static void FromHost(INetworkPlayer host, SyncPower power)
        {
            if (IsAboard(power.Aircraft))
                FollowerOf(power.Aircraft).Hear(power, Time.unscaledTime);
        }

        private static void FromHost(INetworkPlayer host, SyncStock stock)
        {
            if (!IsAboard(stock.Aircraft))
                return;
            uint resend = FollowerOf(stock.Aircraft).Compare(stock, Time.unscaledTime, false);
            if (resend != 0)
                _client?.Send(new SyncAsk { Aircraft = stock.Aircraft, Stations = resend });
        }

        // ---- Screens ----

        /// <summary>On the host. Only whoever sits at a screen may say what's on it. It goes to everyone else aboard, the pilot too.</summary>
        private static void FromSeat(INetworkPlayer sender, SyncScreen screen)
        {
            if (!Watching.Contains(sender) || !sender.TryGetPlayer(out Player player) || !Passed.Take(player.NetId, Time.unscaledTime)
                || CrewMod.SeatOf(player.NetId, screen.Aircraft) != screen.Seat)
                return;
            screen.Player = player.NetId;
            if (IsAboard(screen.Aircraft))
                SharedScreens.In.Put(screen.Aircraft, screen.Seat, screen.Player, screen.State, Time.unscaledTime);
            PassOn(screen);
        }

        private static void PassOn(SyncScreen screen)
        {
            Aboard aboard = CrewMod.All().FirstOrDefault(a => a.Aircraft == screen.Aircraft);
            if (aboard.Crew == null)
                return;
            foreach (Player to in UnitRegistry.playerLookup.Values.Where(p => p != null && p.Owner != null && p.NetId != screen.Player && (p.NetId == aboard.Pilot || aboard.Crew.Contains(p.NetId))))
                if (Watching.Contains(to.Owner))
                    to.Owner.Send(screen);
        }

        private static void FromHost(INetworkPlayer host, SyncScreen screen)
        {
            if (IsAboard(screen.Aircraft))
                SharedScreens.In.Put(screen.Aircraft, screen.Seat, screen.Player, screen.State, Time.unscaledTime);
        }

        /// <summary>This player's own screen, when there is one and it's time.</summary>
        private static void SendScreen(float now)
        {
            if (!PassesScreens || !(CrewMod.Mine() is Aboard mine) || mine.Aircraft != SharedScreens.Aircraft || mine.Crew.Length == 0 || !SharedScreens.Out.Due(now, out byte[] state))
                return;
            var screen = new SyncScreen { Aircraft = mine.Aircraft, Seat = SharedScreens.Seat, State = state };
            if (!Hosting)
            {
                _client!.Send(screen);
                return;
            }
            // The host's own player. Whoever has that seat is the one who shares it.
            screen.Player = mine.Crew.Append(mine.Pilot).FirstOrDefault(player => CrewMod.SeatOf(player, mine.Aircraft) == screen.Seat);
            if (screen.Player != 0)
                PassOn(screen);
        }

        // ---- The jammer ----

        /// <summary>From this PC's own page.</summary>
        public static void Order(SyncJam jam)
        {
            float now = Time.unscaledTime;
            jam.Player = CrewMod.Mine() is Aboard mine && mine.Crew.Length > 0 && GameManager.GetLocalPlayer(out Player me) && me != null ? me.NetId : 0;
            if (jam.Player == 0)
                Jammer.Hear(jam, now);
            else if (Hosting)
                Obey(jam, now);
            else if (PassesJammer)
                _client!.Send(jam);
        }

        /// <summary>On the host. Only whoever has the jammer of that aircraft may say what it does.</summary>
        private static void FromJammer(INetworkPlayer sender, SyncJam jam)
        {
            float now = Time.unscaledTime;
            if (!Jamming.Contains(sender) || !sender.TryGetPlayer(out Player player) || !Ordered.Take(player.NetId, now) || !CrewMod.Jams(player.NetId, jam.Aircraft))
                return;
            jam.Player = player.NetId;
            Obey(jam, now);
        }

        /// <summary>The host has the pods aim the same way as on the pilot's PC, and hands the order on to that one.</summary>
        private static void Obey(SyncJam jam, float now)
        {
            Jammer.Hear(jam, now);
            Aboard aboard = CrewMod.All().FirstOrDefault(a => a.Aircraft == jam.Aircraft);
            if (aboard.Crew != null)
                foreach (INetworkPlayer pilot in PeopleOf(new[] { aboard.Pilot }))
                    pilot.Send(jam);
        }

        private static IEnumerable<INetworkPlayer> PeopleOf(uint[] players) =>
            UnitRegistry.playerLookup.Values.Where(p => p != null && p.Owner != null && players.Contains(p.NetId)).Select(p => p.Owner).Where(Jamming.Contains);

        private static void FromHost(INetworkPlayer host, SyncJam jam)
        {
            if (IsAboard(jam.Aircraft))
                Jammer.Hear(jam, Time.unscaledTime);
        }

        /// <summary>What the pods do on this PC, which flies the aircraft.</summary>
        public static void Tell(SyncJammed news)
        {
            if (Hosting || !PassesJammer)
                HandOut(news);
            else
                _client!.Send(news);
        }

        private static void FromPilot(INetworkPlayer sender, SyncJammed news)
        {
            if (FliesIt(sender, news.Aircraft, out _))
                HandOut(news);
        }

        private static void HandOut(SyncJammed news)
        {
            Keep(news);
            if (!Hosting)
                return;
            Aboard aboard = CrewMod.All().FirstOrDefault(a => a.Aircraft == news.Aircraft);
            if (aboard.Crew != null)
                foreach (INetworkPlayer crew in PeopleOf(aboard.Crew))
                    crew.Send(news);
        }

        private static void FromHost(INetworkPlayer host, SyncJammed news) => Keep(news);

        /// <summary>For the page on this PC, if this player is aboard.</summary>
        private static void Keep(SyncJammed news)
        {
            if (IsAboard(news.Aircraft) || (GameManager.GetLocalAircraft(out Aircraft own) && own != null && own.persistentID.Id == news.Aircraft))
                SharedJammer.In.Put(news.Aircraft, news.Pods, Time.unscaledTime);
        }

        // ---- Every frame ----

        public static void Apply()
        {
            float now = Time.unscaledTime;
            foreach (Follower follower in Followers.Values)
            {
                // Each by itself, so one aircraft that's faulty doesn't stop the sharing in all the others.
                if (!follower.Safe.MayRun(now))
                    continue;
                try { follower.Apply(now); }
                catch (Exception e)
                {
                    Plugin.Log.LogError($"Shared power of one aircraft: {e}");
                    follower.Safe.Failed(now);
                }
            }
        }

        public static void TickJammer() => Jammer.Tick(Time.unscaledTime);

        public static void TickScreens()
        {
            float now = Time.unscaledTime;
            if (now < _nextScreen)
                return;
            _nextScreen = now + PowerEvery;
            SendScreen(now);
        }

        public static void TickResources()
        {
            float now = Time.unscaledTime;
            bool power = now >= _nextPower, stock = now >= _nextStock;
            if (!power)
                return;
            _nextPower = now + PowerEvery;
            if (stock)
                _nextStock = now + StockEvery;
            if (Hosting)
            {
                foreach (Aboard aboard in CrewMod.All())
                    if (Mine(aboard, now, out Aircraft aircraft))
                        Send(aircraft, stock, now, CrewOf(aboard).ToArray());
            }
            else if (_hostReady && _client != null && _client.Active && CrewMod.Mine() is Aboard mine && mine.Crew.Length > 0 && Mine(mine, now, out Aircraft flown))
                Send(flown, stock, now, null);
        }

        private static bool Mine(Aboard aboard, float now, out Aircraft aircraft)
        {
            if (!Stock.TryGetAircraft(aboard.Aircraft, out aircraft) || !aircraft.LocalSim)
                return false;
            if (aircraft.countermeasureTrigger)
                TriggerAt[aboard.Aircraft] = now;
            return true;
        }

        /// <param name="to">The crew's PCs when this is the host, or null to send it to the host.</param>
        private static void Send(Aircraft aircraft, bool withStock, float now, INetworkPlayer[]? to)
        {
            uint id = aircraft.persistentID.Id;
            if (Stock.TryReadPower(aircraft, out float charge, out float shown))
            {
                var power = new SyncPower { Aircraft = id, Sequence = ++_sequence, Charge = charge, Shown = shown };
                if (to == null)
                    _client!.Send(power, Channel.Unreliable);
                else
                    foreach (INetworkPlayer crew in to)
                        crew.Send(power, Channel.Unreliable);
                if (!Told.TryGetValue(id, out float at) || now - at >= ReportEvery)
                {
                    Told[id] = now;
                    Plugin.Log.LogInfo($"Power: {shown:0.###} on this PC, which flies the aircraft. Sharing it with {(to == null ? "the host" : to.Length + " crew")}.");
                }
            }
            if (!withStock)
                return;
            SyncStock stock = Stock.Read(aircraft, !TriggerAt.TryGetValue(id, out float fired) || now - fired > 1.5f);
            if (to == null)
                _client!.Send(stock);
            else
                foreach (INetworkPlayer crew in to)
                    crew.Send(stock);
        }
    }
}
