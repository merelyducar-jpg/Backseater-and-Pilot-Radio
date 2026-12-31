using System;
using System.Collections.Generic;
using UnityEngine;

namespace PilotRadio
{
    /// <summary>
    /// The game's own sounds for the microphone. While a call is on, each clip that the game plays in this plane is played once more, in step
    /// with it, by a source that nobody hears: what it plays goes to the microphone and is wiped before it gets to the loudspeakers. That way
    /// the radio has the real gun, and nothing of the game's sound is touched, copied to a file or sent on as it is.
    /// </summary>
    internal sealed class Scene : MonoBehaviour
    {
        /// <summary>A source without a voice.</summary>
        internal sealed class Shadow : MonoBehaviour
        {
            public AudioSource Player = null!;
            /// <summary>What it follows, or nothing.</summary>
            public AudioSource? Of;
            public Pickup To = null!;

            private void OnAudioFilterRead(float[] data, int channels)
            {
                if (channels > 0)
                    To.Add(data, channels, Clock(AudioSettings.dspTime));
                Array.Clear(data, 0, data.Length);
            }
        }

        private static volatile int _rate = 48000;
        private readonly List<Shadow> _loops = new List<Shadow>();
        private Shadow _shots = null!;

        public readonly Pickup Pickup = new Pickup();

        /// <summary>The moment on the sound's clock, in samples.</summary>
        internal static long Clock(double time) => (long)Math.Round(time * _rate);

        private void Awake()
        {
            _rate = AudioSettings.outputSampleRate;
            _shots = Make("shots");
            for (int i = 0; i < 6; i++)
                _loops.Add(Make("loop"));
        }

        private Shadow Make(string name)
        {
            var holder = new GameObject("PilotRadio " + name) { hideFlags = HideFlags.HideAndDontSave };
            holder.transform.SetParent(transform, false);
            AudioSource player = holder.AddComponent<AudioSource>();
            player.playOnAwake = false;
            player.spatialBlend = 0f;
            player.dopplerLevel = 0f;
            player.priority = 1;
            player.bypassListenerEffects = player.bypassReverbZones = true;
            Shadow shadow = holder.AddComponent<Shadow>();
            (shadow.Player, shadow.To) = (player, Pickup);
            return shadow;
        }

        public bool Live => Pickup.Live;

        public void Begin()
        {
            _rate = AudioSettings.outputSampleRate;
            Pickup.Start(_rate);
        }

        public void End()
        {
            Pickup.Stop();
            _shots.Player.Stop();
            foreach (Shadow loop in _loops)
                Drop(loop);
        }

        /// <summary>A clip that plays once, now.</summary>
        public void Once(AudioClip? clip, float volume, float pitch = 1f)
        {
            if (!Live || clip == null || volume <= 0.001f)
                return;
            _shots.Player.pitch = pitch;
            _shots.Player.PlayOneShot(clip, volume);
        }

        /// <summary>A source of the game's that goes on for a while: the same clip from the same place, for as long as the game plays it.</summary>
        /// <returns>False when it had been followed already.</returns>
        public bool Follow(AudioSource theirs, float volume)
        {
            if (!Live || theirs.clip == null)
                return false;
            Shadow? free = null;
            foreach (Shadow loop in _loops)
            {
                if (ReferenceEquals(loop.Of, theirs))
                {
                    loop.Player.volume = volume;
                    loop.Player.pitch = theirs.pitch;
                    return false;
                }
                if (loop.Of == null)
                    free ??= loop;
            }
            if (free == null)
                return false;
            (free.Of, free.Player.clip, free.Player.loop, free.Player.volume, free.Player.pitch) = (theirs, theirs.clip, theirs.loop, volume, theirs.pitch);
            free.Player.time = Mathf.Clamp(theirs.time, 0f, Mathf.Max(0f, theirs.clip.length - 0.01f));
            free.Player.Play();
            return true;
        }

        /// <summary>What the game has stopped stops here too.</summary>
        /// <param name="over">Told for each of them.</param>
        public void Tick(Action<AudioSource?> over)
        {
            foreach (Shadow loop in _loops)
            {
                if (ReferenceEquals(loop.Of, null) || (loop.Of != null && loop.Of.isPlaying && loop.Of.clip == loop.Player.clip))
                    continue;
                AudioSource? gone = loop.Of;
                Drop(loop);
                over(gone);
            }
        }

        private static void Drop(Shadow loop)
        {
            loop.Player.Stop();
            loop.Player.clip = null;
            loop.Of = null;
        }
    }
}
