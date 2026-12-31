using System;
using CrewStations;
using UnityEngine;

namespace PilotRadio
{
    /// <summary>The microphones of this PC, for the panel beside the radio. Asking for their names doesn't open any of them.</summary>
    internal static class MicList
    {
        private const string Usual = "AS IN WINDOWS";

        private static string[] _devices = Array.Empty<string>(), _names = { Usual };
        private static float _next;

        /// <summary>The first one is whichever Windows uses.</summary>
        public static int Count => _names.Length;

        public static string NameOf(int at) => _names[at];

        /// <summary>The name as Windows has it, or nothing for the first.</summary>
        public static string Whole(int at) => at == 0 ? "" : _devices[at - 1];

        /// <summary>The one that's set. If that one isn't plugged in, it's the one Windows uses.</summary>
        public static int Used => MicCheck.Find(_devices, Settings.Microphone.Value) + 1;

        /// <summary>Every frame while the list is out: another one may be plugged in meanwhile.</summary>
        public static void Tick()
        {
            if (Time.unscaledTime < _next)
                return;
            _next = Time.unscaledTime + 2f;
            _devices = Microphone.devices;
            string[] names = MicCheck.Names(_devices);
            _names = new string[names.Length + 1];
            _names[0] = Usual;
            for (int i = 0; i < names.Length; i++)
                _names[i + 1] = Letters.Plain(names[i], "MICROPHONE " + (i + 1), 60);
        }

        public static void Press(int at)
        {
            if (at != Used)
                Mic.Use(Whole(at));
        }
    }
}
