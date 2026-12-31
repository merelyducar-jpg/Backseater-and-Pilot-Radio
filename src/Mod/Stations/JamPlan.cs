using System;
using System.Collections.Generic;

namespace CrewStations
{
    /// <summary>How the jamming pods are shared out.</summary>
    internal enum JamMode { One, Split, Auto }

    /// <summary>What a pod does, as far as this PC knows. Only the pilot's PC can say that one is jamming.</summary>
    internal enum PodState { Idle, Ready, Asked, Jamming }

    /// <summary>What the specialist wants from the jammer: whether it's on, and what for. Numbers only, no game types, so it can be tried outside the game.</summary>
    internal sealed class JamPlan
    {
        /// <summary>In AUTO the pods stay with a missile until another is this much nearer, so they don't go to and fro between two.</summary>
        public const float Nearer = 0.7f;

        private static readonly uint[] Nothing = new uint[0];
        private uint _missile;

        public JamMode Mode { get; private set; }

        public bool On { get; private set; }

        /// <summary>The one after this, for the key that goes through them.</summary>
        /// <param name="auto">The host allows AUTO.</param>
        public JamMode After(bool auto) => (JamMode)(((int)Mode + 1) % (auto ? 3 : 2));

        public void Press() => On = !On;

        /// <returns>It was on until now.</returns>
        public bool Off()
        {
            bool was = On;
            On = false;
            return was;
        }

        public void Set(JamMode mode)
        {
            Mode = mode;
            _missile = 0;
        }

        /// <summary>What the pods go for now, the most important first. The same whether it's on or not, because the trigger goes by it too.</summary>
        /// <param name="locked">This player's own targets, newest first.</param>
        /// <param name="warned">What the aircraft's missile warning has.</param>
        public uint[] Targets(List<uint> locked, List<Threat> warned, int pods)
        {
            if (Mode != JamMode.Auto)
                return locked.Count == 0 ? Nothing : locked.GetRange(0, Mode == JamMode.One ? 1 : Math.Min(locked.Count, Math.Max(1, pods))).ToArray();
            List<Threat> order = Threats.ToJam(warned);
            if (order.Count == 0)
            {
                _missile = 0;
                return Nothing;
            }
            int at = order.FindIndex(threat => threat.Id == _missile);
            if (at < 0 || order[0].Away < order[at].Away * Nearer)
                _missile = order[0].Id;
            return new[] { _missile };
        }

        /// <summary>Which of those a pod gets. CrewSync shares them out the same way.</summary>
        public static uint For(int pod, uint[] targets) => targets.Length == 0 ? 0 : targets[pod % targets.Length];

        /// <param name="target">What it's meant for, or 0.</param>
        /// <param name="doing">What the pilot's PC says it's jamming, or 0.</param>
        public static PodState StateOf(bool on, uint target, uint doing) => doing != 0 ? PodState.Jamming : target == 0 ? PodState.Idle : on ? PodState.Asked : PodState.Ready;
    }

    /// <summary>What the jammer's page and the missile warning say about it.</summary>
    internal static class JamWords
    {
        public static string Of(JamMode mode) => mode == JamMode.One ? "ONE" : mode == JamMode.Split ? "SPLIT" : "AUTO";

        /// <summary>What the mode does with what there is now, or what it's waiting for.</summary>
        /// <param name="locks">How many targets this player has locked.</param>
        /// <param name="missiles">How many radar-guided missiles are on their way here.</param>
        public static string About(JamMode mode, int locks, int missiles, int pods) =>
            mode == JamMode.Auto ? missiles == 0 ? "WAITS FOR RADAR MISSILES" : missiles == 1 ? "ON THE RADAR MISSILE" : $"NEAREST OF {missiles} RADAR MISSILES"
            : locks == 0 ? mode == JamMode.One || pods < 2 ? "LOCK A TARGET FIRST" : "LOCK A TARGET FOR EACH POD"
            : mode == JamMode.One || pods < 2 ? (pods < 2 ? "ON YOUR NEWEST LOCK" : "ALL PODS ON YOUR NEWEST LOCK")
            : locks == 1 ? "ONE LOCK, SO ALL PODS ON IT" : "EACH POD TAKES ITS OWN LOCK";

        /// <summary>What the bottom line says beside a missile that's on its way.</summary>
        /// <param name="usual">What it says without the switch.</param>
        /// <param name="radar">A jammer can disturb it.</param>
        /// <param name="jammed">The pilot's PC says that a pod is on it.</param>
        /// <param name="can">This player has the jammer, and the switch works.</param>
        /// <param name="newest">It's this player's newest target.</param>
        /// <param name="key">The switch's key, or nothing.</param>
        public static string Hint(string usual, bool radar, bool jammed, bool can, bool on, JamMode mode, bool newest, string key) =>
            !radar ? usual : jammed ? "Being jammed" : !can || (mode != JamMode.Auto && !newest) ? usual : on ? "" : key.Length > 0 ? key + " jams it" : usual;
    }
}
