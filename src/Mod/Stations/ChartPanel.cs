using System;
using System.Collections.Generic;
using UnityEngine;

namespace CrewStations
{
    /// <summary>
    /// The wide panel's own screen for the map, which is on it all the time. It's only the glass and what's drawn on it. What a
    /// press does is the station's business, as for <see cref="TargetPanel"/>.
    /// </summary>
    internal sealed class ChartPanel : IDisposable
    {
        private readonly Pane _pane;
        private readonly string _title;
        private readonly Artist _artist = new Artist(Pages.Width, Pages.Height);
        private MapView? _drawn;
        private int _turn, _drawing = -1, _shown = -1;
        private bool _on;
        private float _next;

        /// <summary>What can be pressed on what's there now, and the map that's there.</summary>
        public List<Zone> Zones { get; private set; } = new List<Zone>();
        public MapView? Shown { get; private set; }

        public ChartPanel(Renderer inside, Renderer front, Stand stand)
        {
            _pane = new Pane(inside, front, stand.Chart!, Stand.PageLift, "map");
            _title = stand.Title;
        }

        public void Fresh() => _next = 0f;

        /// <param name="on">It has power, and the player looks out of the seat. Otherwise it's dark, and begins anew.</param>
        /// <param name="view">Asked for only when there's something to draw, like the two after it.</param>
        public void Draw(bool on, float now, Func<MapView?> view, Func<Notice> note, Act under)
        {
            if (on != _on)
            {
                _on = on;
                _turn++;
                _next = 0f;
                Zones = new List<Zone>();
                Shown = null;
                _pane.Black();
            }
            if (_artist.TryFetch(out byte[] pixels, out List<Zone> zones) && _drawing == _turn)
            {
                MapView? map = _drawn;
                _pane.Put(pixels, map == null ? (Action?)null : () => MapSource.Ground(map));
                Zones = zones;
                Shown = map;
                _shown = _turn;
            }
            if (on && !_artist.Busy && now >= _next)
            {
                _next = now + 0.1f;
                _drawing = _turn;
                MapView? map = _drawn = view();
                Notice said = note();
                string title = _title;
                _artist.Start((p, into) =>
                {
                    if (map == null)
                        Pages.Nothing(p, Page.Map, "NO MAP OF YOUR SIDE", said);
                    else
                        Pages.Map(p, map, said, into, under);
                    Pages.Whose(p, title);
                });
            }
            _pane.Match();
            _pane.Show(on && _shown == _turn, false);
        }

        public void Dispose() => _pane.Dispose();
    }

    /// <summary>The strip with the flight's figures under the list on the wide panel.</summary>
    internal sealed class StripPanel : IDisposable
    {
        private readonly Pane _pane;
        private readonly Artist _artist = new Artist(StripPage.Width, StripPage.Height);
        private bool _on, _there;
        private float _next;

        public StripPanel(Renderer inside, Renderer front, Stand stand) => _pane = new Pane(inside, front, stand.Strip!, Stand.LetterLift, "strip");

        public void Draw(bool on, float now, Func<StripView> view)
        {
            if (on != _on)
            {
                _on = on;
                _there = false;
                _next = 0f;
            }
            if (_artist.TryFetch(out byte[] pixels, out _) && on)
            {
                _pane.Put(pixels, null);
                _there = true;
            }
            if (on && !_artist.Busy && now >= _next)
            {
                _next = now + 0.1f;
                StripView figures = view();
                _artist.Start((p, into) => StripPage.Draw(p, figures));
            }
            _pane.Match();
            _pane.Show(on && _there, false);
        }

        public void Dispose() => _pane.Dispose();
    }
}
