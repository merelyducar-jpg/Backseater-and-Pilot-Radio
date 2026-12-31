using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using Mirage;
using UnityEngine;

namespace CrewCore
{
    /// <summary>
    /// The aircraft's target camera for a crew seat. The game takes it off every aircraft that isn't flown on this PC, and all of that before anybody
    /// sits down, so there's nothing left to start. Here it's made again from the aircraft's type, with everything it's tied to on this aircraft, and
    /// goes again with whoever gets out.
    /// </summary>
    internal static class CrewCam
    {
        private static GameObject? _holder;
        private static Aircraft? _on;

        /// <summary>The camera of this aircraft: the one that's there, or a new one.</summary>
        public static TargetCam? For(Aircraft aircraft)
        {
            if (aircraft.targetCam != null)
                return aircraft.targetCam;
            if (aircraft.GetComponentInChildren<TargetCam>(true) is TargetCam there && there != null)
                return there;
            Leave();
            GameObject? type = aircraft.definition == null ? null : aircraft.definition.unitPrefab;
            TargetCam? model = type == null ? null : type.GetComponentInChildren<TargetCam>(true);
            if (type == null || model == null || !(Same(model.transform, type.transform, aircraft.transform) is Transform place))
                return null;
            // Asleep until everything is in its fields, because it looks at them as soon as it wakes up.
            _holder = new GameObject(Mod.Name + " target camera");
            _holder.SetActive(false);
            _holder.transform.SetParent(place, false);
            _on = aircraft;
            TargetCam made = _holder.AddComponent<TargetCam>();
            foreach (FieldInfo field in AccessTools.GetDeclaredFields(typeof(TargetCam)))
                if (!field.IsStatic && !typeof(Delegate).IsAssignableFrom(field.FieldType))
                    field.SetValue(made, Here(field.GetValue(model), type.transform, aircraft.transform));
            aircraft.targetCam = made;
            _holder.SetActive(true);
            // It may have looked around and gone again.
            return aircraft.targetCam;
        }

        /// <summary>The seat's camera is at its step right now.</summary>
        private static bool _step;

        /// <summary>
        /// With every step the game's camera asks whether the aircraft's player is the one at this PC, and takes itself off if not. For the one in
        /// the seat here the answer is yes, for that step and nothing else.
        /// </summary>
        [HarmonyPatch(typeof(TargetCam), "Update")]
        internal static class Step
        {
            private static void Prefix(TargetCam __instance) => _step = _holder != null && __instance.gameObject == _holder;

            private static void Finalizer() => _step = false;
        }

        [HarmonyPatch(typeof(NetworkIdentity), nameof(NetworkIdentity.IsLocalPlayer), MethodType.Getter)]
        internal static class Whose
        {
            private static void Postfix(ref bool __result) => __result |= _step;
        }

        /// <summary>Nobody sits there any more.</summary>
        public static void Leave()
        {
            if (_holder == null)
                return;
            if (_on != null && _on.targetCam != null && _on.targetCam.gameObject == _holder)
                _on.targetCam = null;
            // What the game has made for it isn't tied to it, and would stay behind with every seat somebody sat in.
            if (_holder.GetComponent<TargetCam>() is TargetCam made && made != null)
                foreach (string part in new[] { "cam", "canvasObjectTarget", "canvasObjectLanding" })
                    if (AccessTools.Field(typeof(TargetCam), part)?.GetValue(made) is UnityEngine.Object left && left != null)
                        UnityEngine.Object.Destroy(left is Component one ? one.gameObject : left);
            UnityEngine.Object.Destroy(_holder);
            _holder = null;
            _on = null;
        }

        /// <summary>What's part of the type is the same part of this aircraft. Everything else stays as it is.</summary>
        private static object? Here(object? value, Transform type, Transform aircraft)
        {
            switch (value)
            {
                case Component part when part != null && (part.transform == type || part.transform.IsChildOf(type)):
                    Transform? there = Same(part.transform, type, aircraft);
                    return there == null ? null : there.GetComponent(part.GetType());
                case GameObject whole when whole != null && whole.transform.IsChildOf(type):
                    Transform? here = Same(whole.transform, type, aircraft);
                    return here == null ? null : here.gameObject;
                default:
                    return value;
            }
        }

        /// <summary>The same place in the other tree, step by step, by name and by its turn among those with that name.</summary>
        internal static Transform? Same(Transform of, Transform type, Transform aircraft)
        {
            var way = new Stack<(string Name, int Turn)>();
            for (Transform at = of; at != type; at = at.parent)
            {
                if (at == null)
                    return null;
                int turn = 0;
                foreach (Transform other in at.parent)
                {
                    if (other == at)
                        break;
                    if (other.name == at.name)
                        turn++;
                }
                way.Push((at.name, turn));
            }
            Transform? now = aircraft;
            while (now != null && way.Count > 0)
            {
                (string name, int turn) = way.Pop();
                Transform? next = null;
                foreach (Transform child in now)
                    if (child.name == name && turn-- == 0)
                    {
                        next = child;
                        break;
                    }
                now = next;
            }
            return now;
        }
    }
}
