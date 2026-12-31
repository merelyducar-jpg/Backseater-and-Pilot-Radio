using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace CrewStations
{
    /// <summary>
    /// Looking around while the mouse pointer is out. The game doesn't get the mouse then, so the view would stand still. As long
    /// as the right button is held, the mouse turns the head here. The view then stays where it was turned to until the pointer is
    /// put away, which brings it back to straight ahead.
    ///
    /// The game sets the view's direction anew on every frame. With the mouse as the stick it only takes its own two angles for that
    /// while Free Look is held, so setting those isn't enough. This turn goes on top, right after the game has set the view, and
    /// comes off again right before the next time, because the game goes on from where it finds the view.
    /// </summary>
    internal static class Glance
    {
        private static readonly MouseWay _way = new MouseWay();
        private static Harmony? _harmony;
        private static CameraStateManager? _view;
        private static Transform? _head;
        private static Quaternion _game, _set;
        private static bool _holds, _locked, _changed;
        private static float _pan, _tilt, _pixels;
        private static readonly FollowView _follow = new FollowView();
        private static float _followPan, _followTilt;
        /// <summary>The pointer goes with the view now. And it was put away, and the view is still on its way back.</summary>
        private static bool _following, _homing;
        private static int _told, _kept, _lost;
        private static CursorLockMode _before;

        /// <summary>The mouse turns the head now, so it points at nothing.</summary>
        public static bool Turning { get; private set; }

        /// <summary>The one place where this plugin has itself called by the game: before and after it sets the view from a seat.</summary>
        public static void Hook()
        {
            MethodInfo sets = AccessTools.Method(typeof(CameraCockpitState), nameof(CameraCockpitState.UpdateState));
            _harmony = new Harmony(Plugin.Id);
            _harmony.Patch(sets, new HarmonyMethod(typeof(Glance), nameof(Before)), new HarmonyMethod(typeof(Glance), nameof(After)));
            ViewZoom.Hook(_harmony, sets);
        }

        public static void Unhook()
        {
            Drop();
            ViewZoom.PutBack();
            _harmony?.UnpatchSelf();
            _harmony = null;
        }

        /// <summary>Every frame: what the mouse does.</summary>
        public static void Tick()
        {
            CameraStateManager view = SceneSingleton<CameraStateManager>.i;
            bool seated = view != null && view.currentState is CameraCockpitState && !CrewMod.AtGun;
            if (_harmony == null || !seated)
            {
                // Another view, such as from outside or through a gun's camera, has nothing to bring back.
                Drop();
                return;
            }
            bool mine = Pointer.On && !Pointer.OthersWantCursor && !DynamicMap.mapMaximized;
            if (!Settings.LookAround || !mine)
            {
                Stop(false);
                LeaveFollow();
                if (_holds)
                    (_pan, _tilt) = Turned.Home(_pan, _tilt, Time.unscaledDeltaTime);
                _holds &= _pan != 0f || _tilt != 0f;
                return;
            }
            Vector3 mouse = Input.mousePosition;
            if (!_following)
            {
                _following = true;
                _follow.Start(view!.mainCamera == null ? 50f : view.mainCamera.fieldOfView);
            }
            // Out again before the view was back: it still goes there, and with the pointer from then on.
            if (_homing && !Turning)
            {
                (_pan, _tilt) = Turned.Home(_pan, _tilt, Time.unscaledDeltaTime);
                _homing = _pan != 0f || _tilt != 0f;
            }
            // The view goes with the pointer, and with the right button held it stands still, for something small that's to be hit.
            if (Settings.ViewFollows && view!.mainCamera != null)
            {
                Stop(false);
                (_followPan, _followTilt) = _follow.Step(mouse.x / Mathf.Max(1f, Screen.width) * 2f - 1f, mouse.y / Mathf.Max(1f, Screen.height) * 2f - 1f, view.mainCamera.fieldOfView, (float)Screen.width / Mathf.Max(1, Screen.height), Time.unscaledDeltaTime, Input.GetMouseButton(1));
                _holds |= _followPan != 0f || _followTilt != 0f;
                return;
            }
            if (!Turning)
            {
                // After a turn the arrow comes back in the middle, where the view was turned to.
                if (_locked)
                {
                    _way.Rest(mouse.x, mouse.y, Screen.width, Screen.height);
                    if (!_way.Settling)
                        Free();
                }
                if (!Input.GetMouseButtonDown(1))
                    return;
                Free();
                Turning = true;
                _changed = false;
                _pixels = 0f;
                (_kept, _lost) = (0, 0);
                _way.Start(mouse.x, mouse.y);
                return;
            }
            if (!Input.GetMouseButton(1))
            {
                Stop(true);
                return;
            }
            (float across, float away, bool centre) = _way.Step(mouse.x, mouse.y, Screen.width, Screen.height);
            // Near the edge of the screen it goes back to the middle, so the way isn't cut short there.
            if (centre)
                Lock();
            else if (_locked && !_way.Settling)
                Free();
            if (across == 0f && away == 0f)
                return;
            if (!_changed)
            {
                // From where the view is now, which the arrow in the middle would take back otherwise.
                Merge();
                _homing = false;
                _follow.Rest(view!.mainCamera == null ? 50f : view.mainCamera.fieldOfView);
            }
            _pixels += Mathf.Abs(across) + Mathf.Abs(away);
            (_pan, _tilt) = Turned.By(_pan, _tilt, across, away, Settings.LookSpeed, PlayerSettings.viewInvertPitch);
            _holds = _changed = true;
        }

        /// <summary>Lets go of the view at once, wherever it is.</summary>
        public static void Drop()
        {
            Stop(false);
            LeaveFollow();
            TakeOff();
            _holds = false;
            (_pan, _tilt) = (0f, 0f);
        }

        /// <summary>What the pointer has turned becomes part of what's held, so nothing jumps.</summary>
        private static void Merge()
        {
            (_pan, _tilt) = (_pan + _followPan, _tilt + _followTilt);
            (_followPan, _followTilt) = (0f, 0f);
        }

        /// <summary>The pointer is away: from here it's the way back to straight ahead, and to the zoom from before.</summary>
        private static void LeaveFollow()
        {
            if (!_following)
                return;
            _following = false;
            _follow.Stop();
            Merge();
            _homing = true;
        }

        private static void Before() => Part.Glances.Run(TakeOff);

        private static void After(CameraStateManager cam)
        {
            if (!_holds)
                return;
            _view = cam;
            Part.Glances.Run(PutOn);
        }

        /// <summary>The game's own direction is back, unless something else has turned the view since.</summary>
        private static void TakeOff()
        {
            if (_head != null)
            {
                bool still = _head.localRotation == _set;
                if (still)
                    _head.localRotation = _game;
                if (Turning)
                    (_kept, _lost) = still ? (_kept + 1, _lost) : (_kept, _lost + 1);
            }
            _head = null;
        }

        private static void PutOn()
        {
            // The game leaves the seat in here when the pilot is gone, and then the view is no longer from there.
            if (_view == null || !(_view.currentState is CameraCockpitState) || CrewMod.AtGun)
                return;
            _head = _view.transform;
            _game = _head.localRotation;
            Vector3 way = _game.eulerAngles;
            (float pan, float tilt) = Turned.On(Mathf.DeltaAngle(0f, way.y), Mathf.DeltaAngle(0f, way.x), _pan + _followPan, _tilt + _followTilt);
            _head.localRotation = Quaternion.Euler(tilt, pan, way.z);
            _set = _head.localRotation;
        }

        private static void Stop(bool toMiddle)
        {
            if (!Turning)
            {
                if (!toMiddle && _locked)
                    Free();
                return;
            }
            Turning = false;
            if (toMiddle && _changed)
            {
                Lock();
                _way.Settle();
            }
            else
                Free();
            Tell();
        }

        private static void Lock()
        {
            if (!_locked)
                _before = Cursor.lockState;
            _locked = true;
            Cursor.lockState = CursorLockMode.Locked;
        }

        private static void Free()
        {
            if (_locked)
            {
                Cursor.lockState = _before;
                // Put away meanwhile: then the game says how its cursor is, and not what was before.
                if (!Pointer.On)
                    CursorManager.Refresh();
            }
            _locked = false;
        }

        /// <summary>The first few times it goes in the log: how far the mouse went, and whether the view went with it.</summary>
        private static void Tell()
        {
            if (_told >= 5)
                return;
            _told++;
            string sides = $"{Mathf.Abs(_pan):0} degrees {(_pan < 0f ? "left" : "right")} and {Mathf.Abs(_tilt):0} {(_tilt < 0f ? "up" : "down")}";
            Plugin.Log.LogInfo(!_changed ? "Right button in the seat: the mouse didn't move, so the view stays." : $"Right button in the seat: {_pixels:0} pixels of mouse, the view is turned {sides} now. It was still there on {_kept} of {_kept + _lost} frames.");
        }
    }
}
