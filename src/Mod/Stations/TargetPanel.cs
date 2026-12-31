using System;
using System.Collections.Generic;
using UnityEngine;

namespace CrewStations
{
    /// <summary>
    /// A second monitor of ours under the first one or beside it, with the list of targets on it all the time. It's only the glass, the unit it
    /// stands in and what's drawn on it. What a press does is the station's business. It goes away as one, and nothing of the
    /// game's is changed for it.
    /// </summary>
    internal sealed class TargetPanel : IDisposable
    {
        private readonly Pane _pane;

        /// <summary>On a glass of the aircraft's own: dark behind the list, where the game's picture would look out above and below it.</summary>
        private readonly Pane? _dark;
        private readonly Arm? _body;
        private readonly Artist _artist = new Artist(Pages.Width, Pages.Height);
        private int _turn, _drawing = -1, _shown = -1;
        private bool _on;
        private float _next, _cueUntil;
        private string _cue = "";

        /// <summary>What can be pressed on what's there now.</summary>
        public List<Zone> Zones { get; private set; } = new List<Zone>();

        /// <param name="inside">The seat's own renderer, for a unit without a shell.</param>
        public static TargetPanel In(Aircraft aircraft, Renderer inside, Renderer front, Stand stand)
        {
            if (stand.Shell.Length == 0)
                return new TargetPanel(inside, front, stand);
            Renderer? shell = Specialist.Named(aircraft, stand.Shell);
            Mesh? mesh = shell == null || !shell.TryGetComponent(out MeshFilter filter) ? null : filter.sharedMesh;
            if (shell == null || mesh == null || mesh.name != stand.ShellMesh || mesh.vertexCount != stand.ShellPoints || shell.GetComponentInParent<UnitPart>() != inside.GetComponentInParent<UnitPart>())
                throw new InvalidOperationException($"the {stand.Name}'s cockpit isn't the one that was measured ({(mesh == null ? "not found" : $"{mesh.name}, {mesh.vertexCount} points")})");
            return new TargetPanel(shell, front, stand);
        }

        private TargetPanel(Renderer inside, Renderer front, Stand stand)
        {
            _pane = new Pane(inside, front, stand.Lower!, Stand.PageLift, "targets");
            try
            {
                _dark = stand.LowerOwn == null ? null : new Pane(inside, front, stand.LowerOwn.Plain(8, 8), Stand.DarkLift, "targets' edge");
                // On the wide panel it's one of three glasses in the same unit.
                _body = stand.LowerBody.Length == 0 ? null : new Arm(inside, stand.LowerBody);
            }
            catch
            {
                _dark?.Dispose();
                _pane.Dispose();
                throw;
            }
        }

        /// <summary>Something on it is new, so it's drawn again as soon as it can be.</summary>
        public void Fresh() => _next = 0f;

        public void Say(string text)
        {
            _cue = text;
            _cueUntil = Time.unscaledTime + 2f;
            Fresh();
        }

        /// <param name="on">It has power, and the player looks out of the seat. Otherwise it's dark, and begins anew.</param>
        /// <param name="view">Asked for only when there's something to draw.</param>
        /// <param name="missile">A missile on its way, which takes all of the bottom line, and nothing without one.</param>
        public void Draw(bool on, float now, Func<RosterView> view, Notice missile)
        {
            if (on != _on)
            {
                _on = on;
                _turn++;
                _next = 0f;
                Zones = new List<Zone>();
                _pane.Black();
                _dark?.Black();
            }
            if (_artist.TryFetch(out byte[] pixels, out List<Zone> zones) && _drawing == _turn)
            {
                _pane.Put(pixels, null);
                Zones = zones;
                _shown = _turn;
            }
            if (on && !_artist.Busy && now >= _next)
            {
                _next = now + 0.2f;
                _drawing = _turn;
                RosterView list = view();
                string cue = now < _cueUntil ? _cue : "";
                Notice note = Notice.First(missile.Text ?? "", missile.Hint ?? "", cue, "");
                _artist.Start((p, into) => RosterPage.Draw(p, list, note, into));
            }
            _pane.Match();
            _pane.Show(on && _shown == _turn, false);
            _dark?.Show(on && _shown == _turn, false);
        }

        public void Dispose()
        {
            _pane.Dispose();
            _dark?.Dispose();
            _body?.Dispose();
        }
    }
}
