using System;
using UnityEngine;
using UnityEngine.Audio;

namespace HelmetSound
{
    /// <summary>
    /// The game's side: whether this player sits in a jet and looks out of it, what the aircraft is doing, and the game's own muffling. The game has a filter over
    /// everything that's an effect: engines, wind, guns, hits, explosions. With the canopy shut it stands at 8000 Hz, and with a helmet on far lower. Alarms, voices,
    /// the radio, menus and music go another way through its mixer, so they stay as clear as they were.
    /// </summary>
    internal static class Cabin
    {
        /// <summary>Where the filter stands with the helmet on, and where the game has it with the canopy shut, in Hz.</summary>
        private const float Helmet = 720f, Shut = 8000f;
        /// <summary>The same for the volume that goes with the filter, so all of it together is about as loud as before.</summary>
        private const float HelmetLoud = 0.5f, ShutLoud = 0.7f;

        private static AudioMixer? _mixer;
        private static AudioMixerGroup? _inside;
        private static bool _ours;

        /// <summary>The jet that this player sits in and looks out of, or nothing.</summary>
        public static Aircraft? Seat
        {
            get
            {
                CameraStateManager view = SceneSingleton<CameraStateManager>.i;
                if (view == null || view.currentState != view.cockpitState || !(view.followingUnit is Aircraft aircraft) || aircraft == null || aircraft.disabled)
                    return null;
                bool own = GameManager.GetLocalAircraft(out Aircraft mine) && mine == aircraft, crew = CrewCore.SeatView.Aircraft == aircraft;
                return (own || crew) && PilotRadio.World.PlaceOf(aircraft) == PilotRadio.Place.Jet ? aircraft : null;
            }
        }

        private static AudioMixer? Mixer
        {
            get
            {
                if (_mixer == null && SoundManager.i != null && SoundManager.i.EffectsMixer != null)
                    _mixer = SoundManager.i.EffectsMixer.audioMixer;
                return _mixer;
            }
        }

        /// <summary>The group for sounds inside the cockpit. The filter isn't on that one, or nobody would hear the mask.</summary>
        public static AudioMixerGroup? Group
        {
            get
            {
                if (_inside == null && Mixer is AudioMixer mixer && mixer != null)
                {
                    AudioMixerGroup[] found = mixer.FindMatchingGroups("Effects_Internal");
                    _inside = found.Length > 0 ? found[0] : SoundManager.i.InterfaceMixer;
                }
                return _inside;
            }
        }

        /// <summary>After the game has had its turn in this frame: it sets the filter itself, when the canopy or the view changes.</summary>
        /// <param name="worn">0 without the helmet, 1 with it.</param>
        public static void Muffle(float worn)
        {
            if (worn <= 0f)
            {
                Leave();
                return;
            }
            if (!(Mixer is AudioMixer mixer) || mixer == null)
                return;
            // Step by step in tones and not in Hz, as it's heard.
            mixer.SetFloat(AudioMixerVolume.EffectLowPassCutoff, Shut * Mathf.Pow(Helmet / Shut, Mathf.Clamp01(worn)));
            mixer.SetFloat(AudioMixerVolume.EffectChorusDryMix, Mathf.Lerp(ShutLoud, HelmetLoud, worn));
            _ours = true;
        }

        /// <summary>The game puts its filter where it belongs, by the canopy of the aircraft in view, or all open.</summary>
        public static void Leave()
        {
            if (!_ours)
                return;
            _ours = false;
            CameraStateManager view = SceneSingleton<CameraStateManager>.i;
            if (view != null && view.followingUnit is Aircraft aircraft && aircraft != null)
                aircraft.UpdateCanopyAudioFilter();
            else if (Mixer is AudioMixer mixer && mixer != null)
            {
                mixer.SetFloat(AudioMixerVolume.EffectLowPassCutoff, 22000f);
                mixer.SetFloat(AudioMixerVolume.EffectChorusDryMix, 1f);
            }
        }

        /// <summary>What the rush and the breathing go by.</summary>
        public static void Tell(Aircraft aircraft, Doing doing)
        {
            doing.Speed = aircraft.speed;
            doing.Density = aircraft.airDensity;
            doing.Power = Power(aircraft);
            doing.G = CrewCore.SeatView.Aircraft == aircraft ? CrewCore.Strain.Felt.At(Time.unscaledTime) : aircraft.gForce;
            bool radio = PilotRadio.Plugin.On;
            doing.Talking = radio && PilotRadio.Talk.On != null;
            doing.Called = radio && (PilotRadio.Display.Anyone(PilotRadio.Net.Team) || PilotRadio.Display.Anyone(PilotRadio.Net.Intercom));
        }

        private static float Power(Aircraft aircraft)
        {
            float all = 0f;
            int count = 0;
            if (aircraft.engineStates != null)
                foreach (IEngine engine in aircraft.engineStates)
                    if (engine is UnityEngine.Object there && there != null)
                    {
                        all += engine.GetRPMRatio();
                        count++;
                    }
            // Nothing to go by: the throttle isn't far off.
            return count > 0 ? all / count : 0.62f + 0.38f * aircraft.GetInputs().throttle;
        }
    }
}
