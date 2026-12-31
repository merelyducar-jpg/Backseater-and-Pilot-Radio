using System.Collections.Generic;

namespace CrewStations
{
    /// <summary>What the game's target camera has on: nothing, the locked targets, or the landing picture.</summary>
    internal enum Showing { Nothing, Targets, Landing }

    /// <summary>The three things the game itself tells that camera.</summary>
    internal enum CameraCall { None, Targets, Landing, Cancel }

    /// <summary>
    /// One targeting camera for the whole aircraft, and for every aircraft: each PC aboard shows the targets of whoever comes first in
    /// <see cref="TargetOrder"/>, the pilot's too. Only somebody who aims a gun, or looks through the crew system's own camera, keeps their own.
    /// </summary>
    internal static class OnePicture
    {
        /// <param name="shared">The setting for this player's seat.</param>
        /// <param name="atGun">They look through a gun's camera or the crew system's targeting camera, where a box shows what they aim at.</param>
        /// <returns>Why the target camera on this PC is on this player's own targets whoever comes first, or null when it goes by the order.</returns>
        public static string? OwnBecause(bool shared, bool atGun) => !shared ? "sharing is switched off in the settings" : atGun ? "the view is at a gun or the targeting camera" : null;

        /// <summary>Whether this plugin has the camera now. Otherwise the game does, with this player's own targets.</summary>
        /// <param name="other">Somebody else aboard leads.</param>
        /// <param name="mine">This player does, or had a target on it until a moment ago while nobody else has any.</param>
        /// <param name="landing">The pilot has the landing picture on. It's the same camera, so for the crew it comes first.</param>
        /// <param name="on">It had the camera a frame ago.</param>
        /// <param name="flies">This player is the pilot. Without a target of the crew's nothing of theirs is touched.</param>
        public static bool Follows(bool other, bool mine, bool landing, bool on, bool flies) => other || (landing && !flies) || (!mine && (on || !flies));

        /// <summary>
        /// What the camera is told when it goes back to a player who has targets of their own. The landing picture stays, unless the
        /// pilot is known to have it off by now: news of that takes a moment, and nobody else would turn it off here.
        /// </summary>
        public static CameraCall Back(Showing shows, Showing? pilot) => shows == Showing.Landing && (pilot == null || pilot == Showing.Landing) ? CameraCall.None : CameraCall.Targets;

        /// <summary>
        /// Which page a crew member's own copy of the cockpit screen has to be on: the pilot's. When this PC's camera has something
        /// else on than theirs, it's the radar's until it has the same. Another picture is never shown in its place.
        /// </summary>
        /// <param name="pilot">What the pilot has on.</param>
        /// <param name="shows">What the target camera on this PC has on.</param>
        /// <param name="same">It goes by the same order as the pilot's.</param>
        public static Showing PageFor(Showing pilot, Showing shows, bool same) => pilot != shows || (shows == Showing.Targets && !same) ? Showing.Nothing : shows;
    }

    /// <summary>
    /// Keeps the target camera on this PC with somebody else's targets. The game still moves it for this player's own picks,
    /// because it only knows one player per aircraft, and this puts it back. Numbers only, no game types, so it can be tried
    /// outside the game.
    /// </summary>
    internal sealed class Follower
    {
        /// <summary>How long the picture may stay on a destroyed target. The game mostly ends it sooner by itself.</summary>
        public const float Linger = 5f;

        /// <summary>How often a picture that doesn't come is asked for once a second. After that it's every <see cref="Later"/> seconds.</summary>
        public const int Tries = 3;

        public const float Later = 5f;

        private readonly HashSet<uint> _had = new HashSet<uint>();
        private Showing _was;
        private Showing? _page;
        private float _lingers, _retry = float.MinValue, _patience = float.MinValue, _steady = -1f;
        private int _tries, _own;

        /// <summary>Once a frame.</summary>
        /// <param name="now">Seconds.</param>
        /// <param name="locked">What whoever leads has locked, without anything that's destroyed.</param>
        /// <param name="destroyed">Something from the last frame's list has been destroyed, and not let go.</param>
        /// <param name="own">How many targets this player has locked for themselves.</param>
        /// <param name="shows">What the camera has on now.</param>
        /// <param name="page">What the pilot has on their own screen, if their PC tells it.</param>
        public CameraCall Next(float now, List<uint> locked, bool destroyed, int own, Showing shows, Showing? page = null)
        {
            bool gained = locked.Exists(id => !_had.Contains(id)), emptied = _had.Count > 0 && locked.Count == 0, dropped = _own > 0 && own == 0, picked = own > _own, turned = page != _page;
            _own = own;
            _page = page;
            _had.Clear();
            _had.UnionWith(locked);
            if (shows != Showing.Targets)
                _steady = -1f;
            else if (_steady < 0f)
                _steady = now;
            else if (now - _steady >= 2f)
                _tries = 0;

            bool landing = page == Showing.Landing;
            if (locked.Count > 0 || landing)
            {
                // The landing picture stays when the pilot has it too. When their PC doesn't tell, they do with the gear down.
                if (landing ? shows == Showing.Landing : !gained && (shows == Showing.Targets || (shows == Showing.Landing && page == null)))
                    return CameraCall.None;
                // Not on although the pilot has it on: this crew member picked a target of their own or let go of their last one, and
                // the game took that for the pilot's. That's put right at once. Otherwise nobody knows why, so it's asked for now and then.
                if ((gained && !landing) || dropped || picked || turned)
                    _tries = 0;
                else if (now < _retry)
                    return CameraCall.None;
                _retry = now + (++_tries > Tries ? Later : 1f);
                return landing ? CameraCall.Landing : CameraCall.Targets;
            }
            if (emptied)
                _lingers = destroyed ? now + Linger : now;
            // The pilot has nothing locked, so what's on is either the last of a destroyed target, for as long as they have it, or this crew member's own pick.
            if (shows != Showing.Targets || now < _patience || (own == 0 && (page == null ? now < _lingers : page == Showing.Targets)))
                return CameraCall.None;
            return _was == Showing.Landing ? CameraCall.Landing : CameraCall.Cancel;
        }

        /// <summary>After the call, with what the camera has on then. If the game takes its time, it gets a second before the next one.</summary>
        public void Done(float now, CameraCall call, Showing shows)
        {
            _was = shows;
            if ((call == CameraCall.Cancel || call == CameraCall.Landing) && shows == Showing.Targets)
                _patience = now + 1f;
        }
    }

    /// <summary>A missile as this player's side knows it.</summary>
    internal readonly struct Threat
    {
        public readonly uint Id;

        /// <summary>Metres from the aircraft to where the side has it, or as far as it gets when nobody knows.</summary>
        public readonly float Away;

        /// <summary>It finds its target by radar, which a jammer can disturb.</summary>
        public readonly bool Radar;

        /// <summary>It goes for heat.</summary>
        public readonly bool Heat;

        /// <summary>This aircraft's own missile warning has it. Otherwise it's only on the map.</summary>
        public readonly bool Warned;

        public Threat(uint id, float away, bool radar, bool heat, bool warned) { Id = id; Away = away; Radar = radar; Heat = heat; Warned = warned; }
    }

    /// <summary>Which missile the key takes, and what the crew member is told.</summary>
    internal static class Threats
    {
        /// <summary>Within this many seconds the key goes on to the next missile. After that it starts at the nearest again.</summary>
        public const float Again = 3f;

        /// <summary>The ones a jammer can disturb: those this aircraft is warned of first, then the others, and each from near to far.</summary>
        public static List<Threat> ToJam(List<Threat> known)
        {
            List<Threat> order = known.FindAll(threat => threat.Radar);
            order.Sort((a, b) => a.Warned != b.Warned ? (a.Warned ? -1 : 1) : a.Away != b.Away ? a.Away.CompareTo(b.Away) : a.Id.CompareTo(b.Id));
            return order;
        }

        /// <param name="order">From <see cref="ToJam"/>.</param>
        /// <param name="last">The one the key took last, or 0.</param>
        /// <param name="ago">How many seconds ago that was.</param>
        public static bool TryNext(List<Threat> order, uint last, float ago, out Threat next)
        {
            next = default;
            if (order.Count == 0)
                return false;
            // The last one of that number, so that one that's listed twice can't hold the key up.
            int at = ago <= Again ? order.FindLastIndex(threat => threat.Id == last) : -1;
            next = order[(at + 1) % order.Count];
            return true;
        }

        /// <summary>The one to name to a crew member: the nearest a jammer can disturb, or else the nearest.</summary>
        public static bool TryLead(List<Threat> known, out Threat lead)
        {
            lead = default;
            bool any = false;
            foreach (Threat threat in known)
            {
                if (!threat.Warned || (any && (threat.Radar != lead.Radar ? lead.Radar : threat.Away >= lead.Away)))
                    continue;
                lead = threat;
                any = true;
            }
            return any;
        }

        /// <summary>What comes next for a missile that's named, in the few words there is room for.</summary>
        /// <param name="key">The name of the missile key, or nothing when there is none.</param>
        /// <param name="newest">It's the crew member's newest target, which is the one their jammer goes for.</param>
        /// <param name="fitted">There is a jammer aboard.</param>
        /// <param name="mine">This player runs it.</param>
        /// <param name="picked">It's the weapon they have picked.</param>
        public static string Hint(Threat threat, string key, bool newest, bool fitted, bool mine, bool picked) =>
            !threat.Radar ? threat.Heat ? "Use flares" : "Can't be jammed"
            : !fitted ? "No jamming pod"
            : !newest ? key.Length > 0 ? key + " locks it" : ""
            : !mine ? "Ask for the jammer" : !picked ? "Pick the jammer" : "Hold the trigger";
    }
}
