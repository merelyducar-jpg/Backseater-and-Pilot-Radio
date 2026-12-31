using System;
using CrewStations;
using TMPro;
using UnityEngine;

namespace PilotRadio
{
    /// <summary>The game's own lettering for the radio and for the notices. Until it's loaded they have the one of our cockpit screens.</summary>
    internal static class Face
    {
        private static float _next;

        /// <summary>When something is about to be written. Looks at most every five seconds, and not again once it's there.</summary>
        public static void Want()
        {
            if (Art.Given || Time.unscaledTime < _next)
                return;
            _next = Time.unscaledTime + 5f;
            if (Array.Exists(Resources.FindObjectsOfTypeAll<TMP_FontAsset>(), font => font != null && font.name.StartsWith("Brass Mono", StringComparison.Ordinal)))
                GameFace.Look();
        }

        /// <summary>Every frame: it's cut on another thread, and used once that's done.</summary>
        public static void Tick() => GameFace.Tick();
    }
}
