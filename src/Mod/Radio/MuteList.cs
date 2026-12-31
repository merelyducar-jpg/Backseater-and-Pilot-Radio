using System;
using System.Collections.Generic;
using System.Globalization;

namespace PilotRadio
{
    /// <summary>Somebody else in the match.</summary>
    internal readonly struct Mate
    {
        public readonly uint Id;
        public readonly ulong Steam;
        public readonly string Name;
        /// <summary>On the same side.</summary>
        public readonly bool Ours;

        public Mate(uint id, ulong steam, string name, bool ours) => (Id, Steam, Name, Ours) = (id, steam, name, ours);
    }

    /// <summary>The players who aren't heard, by their Steam number, so it lasts whatever they call themselves. No game types.</summary>
    internal sealed class MuteList
    {
        private readonly SortedSet<ulong> _ids = new SortedSet<ulong>();

        /// <param name="text">As it's in the settings. Anything in it that isn't a number is left out.</param>
        public MuteList(string text)
        {
            foreach (string one in text.Split(new[] { ',', ';', ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries))
                if (ulong.TryParse(one, NumberStyles.None, CultureInfo.InvariantCulture, out ulong id) && id != 0)
                    _ids.Add(id);
        }

        public bool Has(ulong id) => _ids.Contains(id);

        public int Count => _ids.Count;

        public void Set(ulong id, bool muted)
        {
            if (id == 0)
                return;
            if (muted)
                _ids.Add(id);
            else
                _ids.Remove(id);
        }

        public override string ToString() => string.Join(", ", _ids);
    }
}
