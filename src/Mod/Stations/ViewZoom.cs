using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;

namespace CrewStations
{
    /// <summary>
    /// The wheel zooms the view while the mouse pointer is out, too. The game has no mouse then, so it's handed the wheel at the one place
    /// where it reads its zoom for a view from a seat. Speed, limits and everything else about it stay the game's own.
    /// </summary>
    internal static class ViewZoom
    {
        private static readonly WheelShare Share = new WheelShare();
        private static int _over = -9;

        /// <summary>The pointer is on a screen that the wheel is for, in this frame.</summary>
        public static void Over() => _over = Time.frameCount;

        /// <summary>The wheel is for the view. With Ctrl held it's for the screen under the pointer: its range, or the next page of a list.</summary>
        private static bool ForScreens => Input.GetKey(KeyCode.LeftControl) && !Glance.Turning;

        /// <summary>What a screen gets of the wheel.</summary>
        public static float Wheel => ForScreens ? Input.mouseScrollDelta.y : 0f;

        // What the game keeps the player's zoom in. It's put back as it was, whatever it means.
        private static readonly FieldInfo? Zoom = AccessTools.Field(typeof(CameraCockpitState), "FOVAdjustment");
        private static CameraCockpitState? _of;
        private static object? _before;

        /// <summary>The pointer comes out, and the zoom may change from here on.</summary>
        public static void Remember(CameraCockpitState view) => (_of, _before) = (view, Zoom?.GetValue(view));

        public static void PutBack()
        {
            if (_of != null && _before != null)
                Zoom!.SetValue(_of, _before);
            (_of, _before) = (null, null);
        }

        /// <summary>Every frame, after the screens.</summary>
        public static void Tick()
        {
            bool mine = Pointer.On && !Pointer.OthersWantCursor;
            // In every view that the game zooms this way, also along a gun and with looking around switched off.
            if (mine && _of == null && SceneSingleton<CameraStateManager>.i is CameraStateManager view && view != null)
                Remember(view.cockpitState);
            else if (!mine)
                PutBack();
            if (mine)
                Share.Turn(Input.mouseScrollDelta.y, _over == Time.frameCount && ForScreens, false);
        }

        public static void Hook(Harmony harmony, MethodInfo sets)
        {
            try
            {
                harmony.Patch(sets, transpiler: new HarmonyMethod(typeof(ViewZoom), nameof(Reads)));
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning($"The wheel doesn't zoom while the mouse pointer is out: {e.Message}");
            }
        }

        /// <summary>Right after the game has read its zoom, our share goes on top.</summary>
        private static IEnumerable<CodeInstruction> Reads(IEnumerable<CodeInstruction> code)
        {
            MethodInfo axis = AccessTools.Method(typeof(Rewired.Player), nameof(Rewired.Player.GetAxis), new[] { typeof(string) }), with = AccessTools.Method(typeof(ViewZoom), nameof(With));
            var all = new List<CodeInstruction>();
            string? name = null;
            int found = 0;
            foreach (CodeInstruction one in code)
            {
                all.Add(one);
                if (one.opcode == OpCodes.Ldstr)
                    name = one.operand as string;
                else if (axis != null && one.Calls(axis) && name == "Zoom View")
                {
                    all.Add(new CodeInstruction(OpCodes.Call, with));
                    found++;
                }
            }
            if (found == 0)
                Plugin.Log.LogWarning("The wheel doesn't zoom while the mouse pointer is out: the game doesn't read its zoom the way it did.");
            return all;
        }

        private static float _last;

        private static float With(float game)
        {
            // Only what has changed: a key or a lever for the zoom may be held at the same time.
            float step = game - _last;
            _last = game;
            if (!Pointer.On)
            {
                if (Rewired.ReInput.isReady && Rewired.ReInput.controllers.Mouse is Rewired.Mouse mouse && mouse.enabled && Share.Learn(step, Input.mouseScrollDelta.y))
                    Plugin.Log.LogInfo($"One step of the wheel is {Share.Step:0.###} to the game's zoom.");
                Share.Take();
                return game;
            }
            return game + Share.Take();
        }
    }
}
