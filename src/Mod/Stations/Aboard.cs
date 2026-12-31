using System.Collections.Generic;
using NuclearOption.Networking;
using UnityEngine;

namespace CrewStations
{
    /// <summary>
    /// Who is aboard with this player and what each of them has locked, as the crew system tells every PC anyway. Nothing is sent
    /// for it. Looked up once a frame.
    /// </summary>
    internal static class Aboard
    {
        private static readonly Dictionary<uint, List<Unit>> Units = new Dictionary<uint, List<Unit>>();
        private static List<Holder> _order = new List<Holder>();
        private static Aircraft? _aircraft;
        private static int _frame = -1;

        /// <summary>The aircraft that this player shares with others now: one they're crew in, or one they fly with a crew. Null without anybody else.</summary>
        public static Aircraft? Ours(out bool flies)
        {
            flies = false;
            if (CrewMod.Boarded is Aircraft boarded && boarded != null)
                return boarded;
            if (!(CrewMod.Crew is object crew) || CrewMod.Members(crew).Count == 0 || !GameManager.GetLocalAircraft(out Aircraft own) || own == null)
                return null;
            flies = true;
            return own;
        }

        /// <summary>Everyone aboard in the order of <see cref="TargetOrder"/>, with what they have locked. The game's own AI pilot isn't one of them.</summary>
        public static List<Holder> Order(Aircraft aircraft)
        {
            if (_frame == Time.frameCount && ReferenceEquals(aircraft, _aircraft))
                return _order;
            _frame = Time.frameCount;
            _aircraft = aircraft;
            Units.Clear();
            var all = new List<Holder>();
            if (CrewMod.Crew is object crew && GameManager.GetLocalPlayer(out Player me) && me != null)
            {
                uint pilot = CrewMod.PlayerIsPilot(crew) ? CrewMod.Pilot(crew) : 0;
                if (pilot != 0)
                    Add(all, pilot, 0, CrewMod.SeatAt(aircraft, 0), pilot == me.NetId ? Own(aircraft) : CrewMod.PilotTargets(aircraft));
                foreach (uint member in CrewMod.Members(crew))
                {
                    if (member == 0 || member == pilot)
                        continue;
                    int seat = CrewMod.SeatOf(crew, member);
                    Add(all, member, seat < 0 ? Holder.NoSeat : seat, seat < 0 ? "GUNNER" : CrewMod.SeatAt(aircraft, seat), member == me.NetId ? Own(aircraft) : CrewMod.TargetsOf(member));
                }
            }
            return _order = TargetOrder.Sort(all);
        }

        /// <summary>All of it for one of their screens.</summary>
        public static Locks LocksFor(Aircraft aircraft, uint viewer) => new Locks(Order(aircraft), viewer);

        /// <summary>What one of them has locked, as of the last look.</summary>
        public static List<Unit> UnitsOf(uint player) => Units.TryGetValue(player, out List<Unit> units) ? units : new List<Unit>();

        private static void Add(List<Holder> to, uint player, int seat, string word, List<Unit> locked)
        {
            List<Unit> there = locked.FindAll(unit => unit != null && !unit.disabled);
            Units[player] = there;
            to.Add(new Holder(player, seat, word, there.ConvertAll(unit => unit.persistentID.Id)));
        }

        /// <summary>This player's own, newest first.</summary>
        private static List<Unit> Own(Aircraft aircraft)
        {
            CombatHUD hud = SceneSingleton<CombatHUD>.i;
            return hud != null && hud.aircraft == aircraft && hud.GetTargetList() is List<Unit> own ? own : new List<Unit>();
        }
    }
}
