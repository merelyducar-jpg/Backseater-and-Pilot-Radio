using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace PilotRadio
{
    /// <summary>
    /// What happens to the player's own plane while they talk: its gun, what it launches, what hits it, and its end. It only listens. Each
    /// sound is the game's own clip. Only where the game has none does the radio make one up.
    /// </summary>
    internal static class Combat
    {
        private const float Near = 60f;

        private static readonly List<AudioSource> Found = new List<AudioSource>(), More = new List<AudioSource>();
        private static readonly Dictionary<AudioSource, float> Played = new Dictionary<AudioSource, float>();
        private static readonly Dictionary<AudioSource, Gun> Guns = new Dictionary<AudioSource, Gun>();
        private static AccessTools.FieldRef<Gun, AudioClip[]>? _shots;
        private static AccessTools.FieldRef<Gun, AudioClip>? _start, _loop, _stop;
        private static AccessTools.FieldRef<MountedMissile, AudioClip>? _deploy;
        private static AccessTools.FieldRef<EjectionSeat, AudioClip>? _seat;
        private static AccessTools.FieldRef<Missile, AudioSource>? _motor;
        private static Aircraft? _plane;
        private static Bleed? _bleed;
        private static float _quiet;
        private static bool _home;

        /// <summary>For the log: everything's there, or what isn't.</summary>
        public static string Hook(Harmony harmony)
        {
            var missing = new List<string>();
            AccessTools.FieldRef<T, F>? Field<T, F>(string name) where T : class
            {
                if (AccessTools.Field(typeof(T), name) is System.Reflection.FieldInfo field && field.FieldType == typeof(F))
                    return AccessTools.FieldRefAccess<T, F>(field);
                missing.Add(typeof(T).Name + "." + name);
                return null;
            }
            _shots = Field<Gun, AudioClip[]>("fireSounds");
            _start = Field<Gun, AudioClip>("fireStart");
            _loop = Field<Gun, AudioClip>("fireSustained");
            _stop = Field<Gun, AudioClip>("fireEnd");
            _deploy = Field<MountedMissile, AudioClip>("deploySound");
            _seat = Field<EjectionSeat, AudioClip>("fireSound");
            _motor = Field<Missile, AudioSource>("flightSound");
            foreach ((Type type, string method, string ours) in new[] { (typeof(Gun), "ShotSound", nameof(Shot)), (typeof(MountedMissile), "PlayLaunchSound", nameof(Launched)), (typeof(EjectionSeat), "FireEffects", nameof(Seat)), (typeof(ExplosionAudioManager), "AddExplosionAudio", nameof(Exploded)) })
            {
                System.Reflection.MethodInfo? theirs = AccessTools.Method(type, method);
                if (theirs == null)
                    missing.Add(type.Name + "." + method);
                else
                    harmony.Patch(theirs, postfix: new HarmonyMethod(typeof(Combat), ours));
            }
            return missing.Count == 0 ? "The gun, launches, hits and explosions of your own plane are on the radio, with the game's own sounds." : "Not everything of the plane is on the radio: this version of the game has no " + string.Join(", ", missing) + ".";
        }

        /// <summary>A call begins, and goes into this transmitter.</summary>
        public static void Begin(Bleed bleed, float size)
        {
            (_plane, _bleed) = (World.Mine, bleed);
            bleed.Size = size;
            Played.Clear();
            Guns.Clear();
            (_quiet, _home) = (0f, false);
            if (!Settings.Combat.Value)
                return;
            Plugin.Scene.Begin();
            // What had begun before the call is only taken up if it goes on.
            if (_plane != null)
                foreach (AudioSource one in Sources(_plane))
                    if (one.isPlaying && !one.loop)
                        Played[one] = one.time;
        }

        public static void End()
        {
            (_plane, _bleed) = (null, null);
            Plugin.Scene.End();
        }

        /// <summary>Every frame of a call.</summary>
        public static void Tick()
        {
            if (_bleed == null)
                return;
            if (Plugin.Scene.Live)
            {
                Plugin.Scene.Tick(Stopped);
                if (_plane != null)
                    Look(_plane);
                if (_quiet > 0f && Time.time > _quiet)
                {
                    _bleed.Gun(false, 0f);
                    _quiet = 0f;
                }
            }
            if (!_bleed.Dying && Settings.Combat.Value && Lost(out bool left))
            {
                _bleed.End(left);
                Plugin.Log.LogInfo($"The plane is gone in the middle of a call: {(left ? "ejected" : "destroyed")}.");
            }
        }

        /// <summary>Gone for good. One that's handed back at a base is taken away as well, and that's no crash.</summary>
        private static bool Lost(out bool left)
        {
            left = false;
            if (ReferenceEquals(_plane, null) || _home)
                return false;
            if (_plane == null)
                return true;
            // A moment later it's gone altogether, and then there's nobody left to ask.
            _home = _plane.unitState == Unit.UnitState.Returned;
            left = _plane.HasEjected() || _plane.unitState == Unit.UnitState.Abandoned;
            return !_home && (left || _plane.disabled);
        }

        /// <summary>
        /// Everything on the plane that can be heard. In flight the game takes most of its parts out of the plane's own object, so each of
        /// those is a place of its own to look in.
        /// </summary>
        private static List<AudioSource> Sources(Aircraft plane)
        {
            plane.GetComponentsInChildren(false, Found);
            if (plane.partLookup != null)
                foreach (UnitPart part in plane.partLookup)
                    if (part != null && part.transform.parent == null && part.transform != plane.transform)
                    {
                        part.GetComponentsInChildren(false, More);
                        Found.AddRange(More);
                    }
            return Found;
        }

        private static void Look(Aircraft plane)
        {
            foreach (AudioSource one in Sources(plane))
            {
                if (one.clip == null || !one.isPlaying)
                    continue;
                if (one.loop)
                {
                    // Engines and wind are in the cockpit's own noise already.
                    if (GunOf(one) is Gun gun && Plugin.Scene.Follow(one, Volume(one)))
                        Plugin.Scene.Once(_start?.Invoke(gun), Volume(one), one.pitch);
                    continue;
                }
                // It starts from the beginning whenever its time goes back.
                bool again = !Played.TryGetValue(one, out float before) || one.time < before;
                Played[one] = one.time;
                if (!again || one.clip.length > 12f || one.GetComponentInParent<TurbineEngine>() != null)
                    continue;
                Plugin.Scene.Once(one.clip, Volume(one), one.pitch);
                if (one.GetComponent<UnitPart>() != null)
                    _bleed!.Jolt(0.7f);
            }
            if (_motor == null)
                return;
            // Its own missiles, for as long as they're close: the newest are the last in the list.
            List<Unit> all = UnitRegistry.allUnits;
            for (int i = all.Count - 1; i >= 0 && i >= all.Count - 40; i--)
                if (all[i] is Missile missile && missile != null && missile.timeSinceSpawn < 2.5f && missile.owner == plane && _motor(missile) is AudioSource motor && motor != null && motor.isPlaying)
                {
                    float far = Vector3.Distance(missile.transform.position, plane.transform.position);
                    Plugin.Scene.Follow(motor, Mathf.Clamp01(motor.volume) / (1f + far * far / 900f));
                }
        }

        private static float Volume(AudioSource one) => Mathf.Clamp(one.volume, 0.15f, 1f);

        private static Gun? GunOf(AudioSource one)
        {
            if (Guns.TryGetValue(one, out Gun gun))
                return gun;
            gun = one.GetComponentInParent<Gun>();
            return Guns[one] = gun != null && _loop != null && _loop(gun) == one.clip ? gun : null!;
        }

        private static void Stopped(AudioSource? theirs)
        {
            if (theirs != null && Guns.TryGetValue(theirs, out Gun gun) && gun != null)
                Plugin.Scene.Once(_stop?.Invoke(gun), Volume(theirs));
        }

        private static bool Ours(Weapon one) => _bleed != null && Plugin.Scene.Live && _plane != null && (one.attachedUnit == _plane || one.transform.IsChildOf(_plane.transform));

        // ---- What the game tells by playing it ----

        private static void Shot(Gun __instance) => Plugin.Try(Plugin.Fighting, () =>
        {
            if (!Ours(__instance))
                return;
            AudioClip[]? shots = _shots?.Invoke(__instance);
            if (shots != null && shots.Length > 0)
                Plugin.Scene.Once(shots[UnityEngine.Random.Range(0, shots.Length)], 0.9f, UnityEngine.Random.Range(0.97f, 1.03f));
            else if (_loop == null || _loop(__instance) == null)
            {
                // The game has nothing for this one.
                _bleed!.Gun(true, __instance.info != null && __instance.info.fireInterval > 0f ? 1f / __instance.info.fireInterval : 12f);
                _quiet = Time.time + 0.25f;
            }
        });

        private static void Launched(MountedMissile __instance) => Plugin.Try(Plugin.Fighting, () =>
        {
            if (!Ours(__instance))
                return;
            _bleed!.Jolt(0.35f);
            // With a clip it's a source on the plane, and it's found there.
            if (_deploy == null || _deploy(__instance) == null)
                _bleed.Missile();
        });

        private static void Seat(EjectionSeat __instance) => Plugin.Try(Plugin.Fighting, () =>
        {
            if (_bleed != null && Plugin.Scene.Live && (_plane == null || Vector3.Distance(__instance.transform.position, _plane.transform.position) < Near))
                Plugin.Scene.Once(_seat?.Invoke(__instance), 1f);
        });

        /// <summary>The plane's own end, and what goes off close by.</summary>
        private static void Exploded(AudioSource __0) => Plugin.Try(Plugin.Fighting, () =>
        {
            if (_bleed == null || !Plugin.Scene.Live || _plane == null || __0 == null || __0.clip == null)
                return;
            float far = Vector3.Distance(__0.transform.position, _plane.transform.position);
            if (far > Near)
                return;
            float close = 1f - far / Near;
            Plugin.Scene.Once(__0.clip, 0.25f + 0.75f * close, Mathf.Clamp(__0.pitch, 0.5f, 1.5f));
            _bleed.Jolt(0.3f + 0.7f * close);
        });
    }
}
