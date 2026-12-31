using System;
using HarmonyLib;
using UnityEngine;

namespace CrewCore
{
    /// <summary>
    /// Everybody aboard feels the same G. The game only works out greying and blacking out for whoever flies on their own PC, from a
    /// number it comes to there. That number goes to the crew many times a second, and on their PCs it's put into the game's own code
    /// for it, step by step as for the pilot. So they grey out together, and come round together.
    /// </summary>
    internal static class Strain
    {
        private const float Every = 0.05f;

        /// <summary>On a crew member's PC, what the pilot feels.</summary>
        public static readonly Pull Felt = new Pull();

        private static GLOC? _body;
        private static float _own = 1f, _ownAt = float.NegativeInfinity, _next, _look, _fedAt = -1f, _toldCrew = float.NegativeInfinity;
        private static bool _feeding, _failed, _told, _blind, _piloting;
        private static readonly Daze Body = new Daze();
        private static AccessTools.FieldRef<GLOC, float>? _blood;
        private static AccessTools.FieldRef<GLOC, bool>? _awake;

        /// <summary>The game only makes a blackout for somebody who flies, so for a crew seat there's one of our own.</summary>
        private static GameObject? _made;

        /// <summary>On the pilot's PC, as the game works it out for them.</summary>
        [HarmonyPatch(typeof(GLOC), nameof(GLOC.SimulateGLOC))]
        internal static class Own
        {
            private static void Prefix(ref float gForce)
            {
                if (_feeding)
                    return;
                if (SeatView.Aircraft != null && Game.Own == null)
                {
                    // A crew member who flies: the game's code for the controls may come by here as well. It gets the same number, and this step is done with that.
                    gForce = Felt.At(Time.unscaledTime);
                    _fedAt = Time.fixedTime;
                    return;
                }
                (_own, _ownAt) = (gForce, Time.unscaledTime);
            }

            private static void Postfix(GLOC __instance, float gForce) => Watch(__instance, gForce);
        }

        /// <summary>For the pilot with a crew: on to the others.</summary>
        public static void Tell(Crew crew)
        {
            float now = Time.unscaledTime;
            if (now < _next || now - _ownAt > Pull.Stale)
                return;
            _next = now + Every;
            _toldCrew = now;
            CrewNet.SendPull(crew.Aircraft, _own);
        }

        /// <summary>What the game made of the G, for the log: in a crew seat, and for the pilot while they have a crew.</summary>
        private static void Watch(GLOC body, float g)
        {
            bool seat = SeatView.Aircraft != null && Game.Own == null;
            if (_blind || (!seat && Time.unscaledTime - _toldCrew > 1f))
                return;
            try
            {
                _blood ??= AccessTools.FieldRefAccess<GLOC, float>("bloodPressure");
                _awake ??= AccessTools.FieldRefAccess<GLOC, bool>("conscious");
                _piloting = !seat;
                if (Body.Step(_blood(body), _awake(body), g, Time.fixedTime) is string line)
                    Mod.Log.LogInfo($"{line}, {(seat ? "in the crew seat" : "as the pilot")}.");
            }
            catch (Exception e)
            {
                _blind = true;
                Mod.Log.LogWarning($"The log can't say how gray it gets: {e.Message}");
            }
        }

        private static void Sum(string who)
        {
            if (Body.Sum() is string line)
                Mod.Log.LogInfo($"What {who} felt: {line}.");
        }

        /// <summary>Every physics step in a crew seat.</summary>
        public static void Tick()
        {
            if (SeatView.Aircraft == null || Game.Own != null)
            {
                if (_body is object)
                    Leave();
                else if (_piloting && Time.unscaledTime - _toldCrew > 1f)
                {
                    _piloting = false;
                    Sum("the pilot");
                }
                return;
            }
            if (_failed)
                return;
            if (_body == null)
            {
                if (Time.unscaledTime < _look)
                    return;
                _look = Time.unscaledTime + 1f;
                _body = UnityEngine.Object.FindFirstObjectByType<GLOC>();
                if (_body == null)
                {
                    Drop();
                    _made = new GameObject(Mod.Name + " blackout");
                    _body = _made.AddComponent<GLOC>();
                }
                if (!_told)
                    Mod.Log.LogInfo($"This crew seat feels the pilot's G, with {(_made == null ? "the blackout that was there" : "a blackout of its own")}.");
                _told = true;
            }
            float g = Felt.At(Time.unscaledTime);
            if (_fedAt == Time.fixedTime)
                return;
            _feeding = true;
            try { _body.SimulateGLOC(g); }
            catch (Exception e)
            {
                // Nobody stays in the dark over a fault, and one is enough.
                _failed = true;
                Mod.Log.LogWarning($"This crew seat doesn't feel the G: the game's blackout failed. {e}");
                Leave();
            }
            finally { _feeding = false; }
        }

        /// <summary>Out of the seat, and clear in the head again.</summary>
        public static void Leave()
        {
            GLOC? body = _body;
            _body = null;
            Felt.Forget();
            Sum("this crew seat");
            try
            {
                if (body != null)
                    body.ResetGLOC();
            }
            finally { Drop(); }
        }

        private static void Drop()
        {
            if (_made != null)
                UnityEngine.Object.Destroy(_made);
            _made = null;
        }
    }
}
