using System;
using UnityEngine;

namespace PilotRadio
{
    /// <summary>The headset: the radio, the intercom and the player's own switch, all in one source that Unity's sound thread asks for more.</summary>
    internal sealed class Speaker : MonoBehaviour
    {
        /// <summary>The intercom and the radio, as <see cref="Rules.SetOf"/> has them.</summary>
        public readonly Receiver[] Sets = { new Receiver(true), new Receiver(false) };

        private readonly float[][] _parts = { new float[Receiver.Block], new float[Receiver.Block] };
        private readonly float[] _mix = new float[Receiver.Block];
        private float[] _out = new float[4096];
        private volatile Resampler? _up;
        /// <summary>
        /// How much louder than they come out of the sets the radio and the intercom are at 100 %. Since 0.7.0 that's what 200 % was
        /// before, and a little more for the intercom, which came out softer than the radio.
        /// </summary>
        public const float Team = 1.6f, Crew = 2f;
        private readonly Limiter _limiter = new Limiter();
        private volatile float _volume = 1f, _crewVolume = 1f, _ceiling = 0.85f;
        private volatile int _click, _sample;
        private int _sampleAt = -1, _sampleOf;
        private float _low;
        private int _clickAt = -1, _clickKind;
        private Dice _dice = new Dice(815u);
        private volatile Exception? _fault;
        private int _asked;
        private AudioSource _source = null!;
        private int _rate;
        private float _next;

        private void Awake()
        {
            _source = gameObject.AddComponent<AudioSource>();
            _source.clip = Silent();
            _source.loop = true;
            _source.playOnAwake = false;
            _source.spatialBlend = 0f;
            _source.dopplerLevel = 0f;
            _source.priority = 0;
            _source.bypassListenerEffects = _source.bypassReverbZones = true;
            _source.ignoreListenerPause = true;
        }

        /// <summary>How often Unity has asked for sound since the start. When this stands still, nothing can be heard.</summary>
        public int Asked => _asked;

        /// <summary>For the log.</summary>
        public string State => $"{_rate} Hz, {(_source.isPlaying ? "playing" : "NOT PLAYING")}, {(_source.outputAudioMixerGroup == null ? "without the game's mixer" : "on the game's mixer")}";

        /// <summary>The player's thumb on the switch, down or up.</summary>
        public void Click(bool down) => _click = down ? 1 : 2;

        /// <summary>A moment of the radio's rush, or a soft tone for the intercom, as loud as each of them is set.</summary>
        public void Sample(Net net) => _sample = net == Net.Intercom ? 1 : 2;

        /// <summary>From the game's thread, now and then.</summary>
        public void Tick()
        {
            _volume = Settings.Volume.Value;
            _crewVolume = Settings.CrewVolume.Value;
            // The game turns this down by its own volumes, so there's as much more room above. What comes out in the end stays below the most there is.
            _ceiling = 0.85f / Mathf.Clamp(World.Left, 0.35f, 1f);
            foreach (Receiver set in Sets)
                set.Static = Settings.Static.Value;
            if (_fault != null)
            {
                Exception fault = _fault;
                _fault = null;
                _up = null;
                foreach (Receiver set in Sets)
                    set.Clear();
                throw new InvalidOperationException("The sound failed and starts again.", fault);
            }
            if (Time.unscaledTime < _next)
                return;
            _next = Time.unscaledTime + 1f;
            // Another headset may have another rate, and stops everything that plays.
            if (_up == null || _rate != AudioSettings.outputSampleRate)
            {
                _rate = AudioSettings.outputSampleRate;
                _up = new Resampler(Sound.Rate, _rate);
            }
            if (_source.outputAudioMixerGroup == null && World.Mixer is UnityEngine.Audio.AudioMixerGroup group)
                _source.outputAudioMixerGroup = group;
            if (_source.isPlaying)
                return;
            // Another headset has emptied it.
            if (_source.clip == null || _source.clip.samples == 0)
            {
                AudioClip? old = _source.clip;
                _source.clip = Silent();
                if (old != null)
                    Destroy(old);
            }
            _source.Play();
        }

        /// <summary>Something for the source to play, because it's only asked for sound while it does. What's heard is put in place of it.</summary>
        private static AudioClip Silent() => AudioClip.Create("PilotRadio", 48000, 1, 48000, false);

        private void OnAudioFilterRead(float[] data, int channels)
        {
            _asked++;
            Plugin.Scene?.Pickup.Now(Scene.Clock(AudioSettings.dspTime));
            Resampler? up = _up;
            if (up == null || _fault != null || channels < 1)
                return;
            try
            {
                int count = data.Length / channels;
                if (count > _out.Length)
                    _out = new float[count];
                while (up.Needs(count) > 0)
                {
                    Next();
                    up.Write(_mix, 0, Receiver.Block);
                }
                int there = up.Read(_out, 0, count);
                for (int i = 0; i < there; i++)
                {
                    data[i * channels] = _out[i];
                    if (channels > 1)
                        data[i * channels + 1] = _out[i];
                }
            }
            catch (Exception e)
            {
                _fault = e;
            }
        }

        private void Next()
        {
            for (int i = 0; i < Sets.Length; i++)
                Sets[i].Next(_parts[i]);
            if (_click != 0)
            {
                _clickKind = _click;
                _click = 0;
                _clickAt = 0;
            }
            if (_sample != 0)
            {
                _sampleOf = _sample;
                _sample = 0;
                // While it's being turned it goes on, and doesn't begin again and again.
                _sampleAt = _sampleAt < 0 ? 0 : Math.Min(_sampleAt, Sound.Rate / 50);
            }
            float volume = _volume, crew = _crewVolume, ceiling = _ceiling;
            for (int i = 0; i < Receiver.Block; i++)
            {
                float radio = _parts[1][i], wire = _parts[0][i];
                if (_sampleAt >= 0)
                {
                    float t = (float)_sampleAt / Sound.Rate, swell = Math.Min(1f, t * 80f) * Math.Min(1f, (0.28f - t) * 25f);
                    _low += 0.55f * (_dice.Next() - _low);
                    if (_sampleOf == 1)
                        wire += 0.16f * swell * (float)Math.Sin(t * 2 * Math.PI * 660);
                    else
                        radio += 0.34f * swell * _low;
                    _sampleAt = t > 0.275f ? -1 : _sampleAt + 1;
                }
                float sound = wire * crew * Crew + radio * volume * Team;
                if (_clickAt >= 0)
                {
                    float t = (float)_clickAt / Sound.Rate;
                    sound += (_dice.Next() * 0.5f + (float)Math.Sin(t * 2 * Math.PI * (_clickKind == 1 ? 1900 : 1300))) * 0.10f * (float)Math.Exp(-t * 600) * volume;
                    _clickAt = _clickAt > Sound.Rate / 50 ? -1 : _clickAt + 1;
                }
                _mix[i] = _limiter.Next(sound, ceiling);
            }
        }
    }
}
