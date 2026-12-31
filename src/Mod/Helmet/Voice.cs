using System;
using System.IO;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Audio;

namespace HelmetSound
{
    /// <summary>The rush and the breathing. Unity's sound thread asks for more of it.</summary>
    internal sealed class Voice : MonoBehaviour
    {
        public readonly Doing Doing = new Doing();
        private AudioSource _source = null!;
        private volatile Wearer? _wearer;
        private volatile Exception? _fault;
        private Task<Wearer>? _making;
        private int _rate, _asked;

        /// <summary>For the log.</summary>
        public int Asked => _asked;
        public bool Ready => _wearer != null;

        private void Awake()
        {
            _source = gameObject.AddComponent<AudioSource>();
            _source.playOnAwake = false;
            _source.loop = true;
            _source.spatialBlend = 0f;
            _source.dopplerLevel = 0f;
            _source.priority = 1;
        }

        /// <summary>From the game's thread, a few times a second.</summary>
        public void Tick(bool wanted, AudioMixerGroup? group, Func<Stream?> sounds)
        {
            if (_fault != null)
            {
                Exception fault = _fault;
                (_fault, _wearer) = (null, null);
                throw new InvalidOperationException("The helmet's own sounds failed and start again.", fault);
            }
            int rate = AudioSettings.outputSampleRate;
            if (_rate != rate)
                (_rate, _wearer, _making) = (rate, null, null);
            if (wanted && _wearer == null && _making == null)
                _making = Task.Run(() =>
                {
                    using Stream? stream = sounds();
                    return new Wearer(Bank.Read(stream, rate), Doing, rate);
                });
            if (_making != null && _making.IsCompleted)
            {
                Task<Wearer> made = _making;
                _making = null;
                _wearer = made.GetAwaiter().GetResult();
            }
            if (group != null && _source.outputAudioMixerGroup != group)
                _source.outputAudioMixerGroup = group;
            if (_wearer == null || !wanted)
            {
                if (_source.isPlaying && Doing.Worn <= 0f)
                    _source.Stop();
                return;
            }
            if (_source.isPlaying)
                return;
            // It's only asked for sound while it plays something. Another headset empties that, and stops everything.
            if (_source.clip == null || _source.clip.samples == 0)
            {
                AudioClip? old = _source.clip;
                _source.clip = AudioClip.Create("Helmet", 48000, 1, 48000, false);
                if (old != null)
                    Destroy(old);
            }
            _source.Play();
        }

        private void OnAudioFilterRead(float[] data, int channels)
        {
            _asked++;
            Wearer? wearer = _wearer;
            if (wearer == null || _fault != null || channels < 1)
            {
                Array.Clear(data, 0, data.Length);
                return;
            }
            try { wearer.Next(data, channels); }
            catch (Exception e)
            {
                Array.Clear(data, 0, data.Length);
                _fault = e;
            }
        }
    }
}
