using System;
using System.Collections.Generic;
using UnityEngine;

namespace RadarsLayer
{
    /// <summary>
    /// Lives on the game's map panel and goes with it. Looks at the state of the game a few times a second instead of
    /// subscribing to its events, so there are no listeners to leave behind.
    /// </summary>
    internal sealed class RadarsController : MonoBehaviour
    {
        private const float Interval = 0.1f;

        private static readonly List<RadarsController> All = new List<RadarsController>();

        private readonly Session _session = new Session();
        private VirtualMFD _panel = null!;
        private RadarsButton? _button;
        private float _next;
        private bool _wasMaximized;
        private bool _justPressed;
        private bool _failed;
        private View _lastView = (View)(-1);

        public static void AttachTo(VirtualMFD panel)
        {
            if (panel == null || GameManager.gameState == GameState.Editor || Of(panel) != null)
                return;
            try
            {
                RadarsController controller = panel.gameObject.AddComponent<RadarsController>();
                controller._panel = panel;
                All.Add(controller);
            }
            catch (Exception e)
            {
                Plugin.Log.LogError($"Couldn't attach to the map panel: {e}");
            }
        }

        public static RadarsController? Of(VirtualMFD panel)
        {
            foreach (RadarsController controller in All)
            {
                if (controller != null && controller._panel == panel)
                    return controller;
            }
            return null;
        }

        public static void RemoveAll()
        {
            foreach (RadarsController controller in All.ToArray())
            {
                if (controller != null)
                    DestroyImmediate(controller);
            }
            All.Clear();
        }

        public void RefreshSoon() => _next = 0f;

        private void Pressed()
        {
            if (_failed)
                return;
            _session.Toggle();
            _justPressed = _session.On;
            Guarded(Refresh);
        }

        private void Update()
        {
            if (_failed)
                return;
            bool maximized = DynamicMap.mapMaximized;
            if (maximized == _wasMaximized && Time.unscaledTime < _next)
                return;
            _wasMaximized = maximized;
            _next = Time.unscaledTime + Interval;
            Guarded(Refresh);
        }

        /// <summary>The panel can be switched off with the map, and then Update stops.</summary>
        private void OnDisable()
        {
            RingLayer.Clear();
            _next = 0f;
        }

        private void OnDestroy()
        {
            All.Remove(this);
            RingLayer.Clear();
            EmitterReports.Clear();
            _button?.Detach();
            _button = null;
        }

        private void Refresh()
        {
            if (_button == null || !_button.Alive)
            {
                _button = RadarsButton.Attach(_panel, Pressed, out string problem);
                if (_button == null)
                    throw new InvalidOperationException(problem);
                Plugin.Log.LogInfo($"Button ready: {_button.Where}.");
            }

            GameView view = GameView.Read();
            if (_session.Sync(view.Map, view.Side, view.Sortie))
            {
                RingLayer.Clear();
                EmitterReports.Clear();
                Plugin.Log.LogInfo("Map, side or sortie changed. The layer is off and its memory is cleared.");
            }
            if (view.View != _lastView)
            {
                _lastView = view.View;
                Plugin.Log.LogInfo($"Map view: {view.View}.");
            }

            bool available = Rules.MayShow(view.View, Plugin.AllowInCrewSeat.Value);
            _button.Show(_session.On, available);
            if (!_session.On || !available || !DynamicMap.mapMaximized)
            {
                RingLayer.Clear();
                _justPressed = false;
                return;
            }

            TestLog.Tally? tally = _justPressed && Plugin.TestLog.Value ? new TestLog.Tally() : null;
            _justPressed = false;
            RingLayer.Draw(view.Map!, view.Side!, Plugin.IncludeCapableAircraft.Value, tally);
            if (tally != null)
            {
                TestLog.TypesOnce();
                tally.Write(view.View);
            }
        }

        /// <summary>One failure switches the layer off for this map. It must never take the game's map down with it.</summary>
        private void Guarded(Action work)
        {
            try
            {
                work();
            }
            catch (Exception e)
            {
                _failed = true;
                Plugin.Log.LogError($"The layer is off until the next mission: {e}");
                try
                {
                    RingLayer.Clear();
                    _button?.Detach();
                }
                catch (Exception again)
                {
                    Plugin.Log.LogError($"Cleaning up failed too: {again.Message}");
                }
                _button = null;
            }
        }
    }
}
