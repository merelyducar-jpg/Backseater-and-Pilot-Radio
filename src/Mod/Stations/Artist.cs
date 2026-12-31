using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace CrewStations
{
    /// <summary>
    /// Draws one page at a time on another thread, because a busy map takes longer than a frame of the game can spare. The
    /// page is either being drawn or free to be used, never both. No Unity types: what the drawing needs is handed over as
    /// plain values that nobody changes afterwards.
    /// </summary>
    internal sealed class Artist
    {
        private readonly Painter _painter;
        private List<Zone> _zones = new List<Zone>();
        private Task? _work;

        public Artist(int width, int height) => _painter = new Painter(width, height);

        /// <summary>Drawing, or drawn and not fetched yet.</summary>
        public bool Busy => _work != null;

        public void Start(Action<Painter, List<Zone>> draw)
        {
            if (_work != null)
                throw new InvalidOperationException("The last page hasn't been fetched yet.");
            var zones = _zones = new List<Zone>();
            _work = Task.Run(() => draw(_painter, zones));
        }

        /// <summary>The finished page, once. Good until the next start. A fault while drawing comes out here.</summary>
        public bool TryFetch(out byte[] pixels, out List<Zone> zones)
        {
            pixels = _painter.Pixels;
            zones = _zones;
            if (_work == null || !_work.IsCompleted)
                return false;
            Task done = _work;
            _work = null;
            done.GetAwaiter().GetResult();
            return true;
        }
    }
}
