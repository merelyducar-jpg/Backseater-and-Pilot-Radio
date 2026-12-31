using System;
using System.Collections.Generic;
using System.Linq;
using CrewCore;

namespace PilotRadio
{
    /// <summary>Who is aboard one aircraft, by player number.</summary>
    internal readonly struct Aboard
    {
        public readonly uint Aircraft, Pilot;
        public readonly uint[] Crew;

        public Aboard(uint aircraft, uint pilot, uint[] crew) => (Aircraft, Pilot, Crew) = (aircraft, pilot, crew);

        public static Aboard Of(Crew crew) => new Aboard(crew.Aircraft, crew.Pilot, crew.Members.ToArray());

        public bool Has(uint player) => player != 0 && (Pilot == player || Array.IndexOf(Crew, player) >= 0);

        /// <summary>The aircraft somebody sits in with others, or 0.</summary>
        public static uint With(IEnumerable<Crew> crews, uint player)
        {
            foreach (Crew crew in crews)
                if (Of(crew) is Aboard one && one.Crew.Length > 0 && one.Has(player))
                    return one.Aircraft;
            return 0;
        }

        public override string ToString() => $"aircraft {Aircraft}, pilot {Pilot}, crew {(Crew.Length == 0 ? "none" : string.Join(" and ", Crew))}";
    }
}
