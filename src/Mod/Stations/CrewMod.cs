using System;
using System.Collections.Generic;
using System.Linq;
using CrewCore;
using UnityEngine;

namespace CrewStations
{
    /// <summary>
    /// What the screens ask of the crews. It only asks. Nothing here changes a crew, a seat, a job or a setting, and nothing is sent.
    /// </summary>
    internal static class CrewMod
    {
        /// <summary>The crew this player is in with somebody else, or null. Handed back to the questions below.</summary>
        public static object? Crew => CrewNet.Mine is Crew crew && crew.Members.Any() ? crew : null;

        /// <summary>The host allows what jams or locks by itself: the jammer's AUTO mode and the missile key.</summary>
        public static bool AutoJamming => HostRules.AutoJamming;

        /// <summary>The aircraft whose cockpit screens this player has as crew, or null. Never one they fly as the pilot.</summary>
        public static Aircraft? Boarded => SeatView.Aircraft;

        /// <summary>Nothing has power yet, because the engine hasn't been started.</summary>
        public static bool Dark => SeatView.Aircraft is Aircraft aircraft && !aircraft.Ignition;

        /// <summary>For a crew member: looking out of their own seat, and not along a gun or out of the target camera.</summary>
        public static bool InOwnSeat => SeatView.InCockpit && !SeatView.Outside;

        public static bool AtGun => SeatView.Outside;

        /// <summary>This player has a weapon picked that they have to aim. The jammer isn't one: it works from the screens.</summary>
        public static bool Armed => SeatView.Aircraft != null && SeatView.Station is WeaponStation station && !Game.IsJammer(station);

        /// <summary>This player is crew and has the countermeasures.</summary>
        public static bool HasCounters => SeatView.Aircraft != null && Crew is object crew && Counters(crew, Game.MyId);

        public static bool WindowOpen => BoardWindow.Open;

        private static Crew Of(object crew) => (Crew)crew;

        public static int SeatOf(object crew, uint player) => Of(crew).SeatOf(player);

        public static bool Flies(object crew, uint player) => Of(crew).Runs(player, Job.Flight);
        public static bool Jams(object crew, uint player) => Of(crew).Runs(player, Job.Jammer);
        public static bool Counters(object crew, uint player) => Of(crew).Runs(player, Job.Flares);

        /// <summary>A player has the pilot's seat, also while the copilot holds the stick.</summary>
        public static bool PlayerIsPilot(object crew) => Of(crew).Pilot != 0;

        /// <summary>What the pilot has locked, newest first.</summary>
        public static List<Unit> PilotTargets(Aircraft aircraft) => CrewNet.Of(aircraft.persistentID.Id) is Crew crew ? CrewArms.Units(CrewNet.TargetsOf(crew.Pilot, crew.Aircraft)) : new List<Unit>();

        /// <summary>The same for one of the crew.</summary>
        public static List<Unit> TargetsOf(uint player) => CrewNet.Mine is Crew crew ? CrewArms.Units(CrewNet.TargetsOf(player, crew.Aircraft)) : new List<Unit>();

        /// <summary>A line of text for a few seconds, on this PC only.</summary>
        public static void Show(string text) => CrewClient.Say(text);

        /// <summary>Who may look through the aircraft's camera: anybody in a crew seat who isn't flying.</summary>
        public static bool MayWatch(object crew, uint player) => Of(crew).SeatOf(player) > 0 && !Flies(crew, player);

        /// <summary>The gun turret this player has now, or null. Only to look at.</summary>
        public static Turret? GunOf(uint player) =>
            player == Game.MyId && SeatView.Aircraft != null && SeatView.Station is WeaponStation station && station.HasTurret() ? station.Turrets.Find(one => one != null) : null;

        /// <summary>Whether the aircraft's own camera is known and still on it.</summary>
        public static bool HasCamera(Aircraft aircraft) => aircraft.targetCam != null && aircraft.targetCam.GetCamMount() != null;

        /// <summary>What the game's target camera shows of this player's own targets, and the lettering to go over it.</summary>
        public static bool TargetPicture(out Texture picture, out Texture? symbols)
        {
            (picture, symbols) = (null!, null);
            return SeatView.Aircraft is Aircraft aircraft && Screens.TargetPicture(aircraft, out picture, out symbols);
        }

        /// <summary>Where the aircraft's own camera is, how near it sees, and how far it turns.</summary>
        public static bool TryGetMount(Aircraft aircraft, out Transform mount, out float near, out Func<float, float, (float Yaw, float Pitch)> limit)
        {
            mount = aircraft.targetCam == null ? null! : aircraft.targetCam.GetCamMount();
            near = 0.5f;
            limit = (yaw, pitch) => (Mathf.Clamp(yaw, -110f, 110f), Mathf.Clamp(pitch, -30f, 80f));
            return mount != null;
        }

        /// <summary>Nobody sends targets one by one any more: everyone sees what the others have locked, and takes it over with a key.</summary>
        public static bool TryGetOffer(out uint from, out Unit unit, out int count)
        {
            (from, unit, count) = (0, null!, 0);
            return false;
        }

        /// <summary>Who flies, as a seat with the name of whoever is in it.</summary>
        public static string FlownBy(object crew, Aircraft aircraft)
        {
            Crew of = Of(crew);
            int seat = of.HolderOf(Job.Flight);
            string word = SeatAt(aircraft, seat), name = Letters.Plain(Game.NameOf(of.Seats[seat]), "", 24);
            return of.Seats[seat] == 0 ? "NOBODY" : name.Length > 1 ? word + " " + name : word;
        }

        /// <summary>Every job that can be handed over, who runs it, and who asks for it. By their seats, because everyone aboard reads the same screen.</summary>
        public static List<SystemRow> Systems(object crew, Aircraft aircraft)
        {
            Crew of = Of(crew);
            var rows = new List<SystemRow>();
            foreach (Fitted job in Game.JobsOf(aircraft))
            {
                int asks = of.Wanted.FindIndex(one => one.Job == job.Id);
                rows.Add(new SystemRow { Name = job.Name, Operator = SeatAt(aircraft, of.HolderOf(job.Id)), Asked = asks < 0 ? "" : SeatAt(aircraft, of.Wanted[asks].Seat) });
            }
            return SystemRow.Merged(rows);
        }

        public static string Seat(object crew, Aircraft aircraft, uint player) => SeatOf(crew, player) is int seat && seat >= 0 ? SeatAt(aircraft, seat) : "CREW";

        public static string SeatAt(Aircraft aircraft, int seat) => Game.SeatName(aircraft, seat);

        public static string NameOf(uint player) => Game.NameOf(player);

        public static uint Pilot(object crew) => Of(crew).Pilot;

        /// <summary>Everyone aboard but the pilot.</summary>
        public static List<uint> Members(object crew) => Of(crew).Members.ToList();
    }
}
