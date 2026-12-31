using System;
using System.Collections.Generic;
using System.Globalization;

namespace PilotRadio
{
    /// <summary>How loud each player is for the one at this PC, by their Steam number, beside the two knobs. Only those that aren't as usual are in it. No game types.</summary>
    internal sealed class VolumeList
    {
        /// <summary>Not down to nothing, because that's what MUTE is for, and it says so in red.</summary>
        public const float Least = 0.1f, Most = 2f;

        private readonly SortedDictionary<ulong, float> _volumes = new SortedDictionary<ulong, float>();

        /// <param name="text">As it's in the settings: number=volume, with commas between them. Anything else in it is left out.</param>
        public VolumeList(string text)
        {
            foreach (string one in text.Split(new[] { ',', ';', ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries))
            {
                int at = one.IndexOf('=');
                if (at > 0 && ulong.TryParse(one.Substring(0, at), NumberStyles.None, CultureInfo.InvariantCulture, out ulong id)
                    && float.TryParse(one.Substring(at + 1), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out float volume))
                    Set(id, volume);
            }
        }

        public float Of(ulong id) => _volumes.TryGetValue(id, out float volume) ? volume : 1f;

        public int Count => _volumes.Count;

        public void Set(ulong id, float volume)
        {
            if (id == 0 || float.IsNaN(volume))
                return;
            volume = Math.Max(Least, Math.Min(Most, volume));
            if (Math.Abs(volume - 1f) < 0.01f)
                _volumes.Remove(id);
            else
                _volumes[id] = volume;
        }

        public override string ToString()
        {
            var all = new List<string>();
            foreach (KeyValuePair<ulong, float> one in _volumes)
                all.Add($"{one.Key}={one.Value.ToString("0.00", CultureInfo.InvariantCulture)}");
            return string.Join(", ", all);
        }
    }
}
