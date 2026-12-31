using System;

namespace PilotRadio
{
    /// <summary>What's around the microphone.</summary>
    internal enum Place : byte { Ground, Jet, Prop, Helicopter }

    /// <summary>
    /// From the player's microphone to what goes on the air: evens out how loud people's microphones are, puts the voice into an
    /// oxygen mask and the mask into a cockpit, and squeezes it all the way a radio does before it transmits. That squeezing is
    /// what makes the cockpit rush up whenever the key is down and nobody speaks.
    /// </summary>
    internal sealed class Transmitter
    {
        /// <summary>Where every voice is brought to, whatever the microphone.</summary>
        private const float Wanted = 0.10f;

        private readonly bool _intercom;
        private readonly Chain _voice, _air, _hum;
        private readonly Wander _rush = new Wander(3f, 77u), _whine = new Wander(5f, 91u);
        private readonly float _attack = Sound.Step(1.5f), _release = Sound.Step(70f), _open = Sound.Step(4f), _shut = Sound.Step(90f);
        private readonly Chain _through = new Chain(Biquad.HighPass(110), Biquad.Peak(420, 0.8, 3), Biquad.LowPass(2900, 0.7));
        private readonly float _blast = Sound.Step(1.5f), _fade = Sound.Step(160f);
        private float _outside;
        private Dice _dice = new Dice(20261229u);
        private float _level = 0.05f, _floor = 0.003f, _heard, _gate, _near, _squeeze;
        private double _turn, _tone;
        private float _noise;
        private Place _place;

        public Transmitter(bool intercom)
        {
            _intercom = intercom;
            // A mask is a small closed box in front of the mouth: a strong hollow note around 500 to 600 Hz, little above and below.
            _voice = intercom
                ? new Chain(Biquad.HighPass(180), Biquad.Peak(620, 1.1, 4), Biquad.Peak(1500, 1.2, 2), Biquad.LowPass(4600))
                : new Chain(Biquad.HighPass(400), Biquad.Peak(560, 1.2, 4), Biquad.Peak(1250, 0.7, 6));
            _hum = new Chain(Biquad.HighPass(210), Biquad.Peak(620, 0.6, 3), Biquad.LowPass(2500, 0.6));
            _air = intercom
                ? new Chain(Biquad.HighPass(170), Biquad.LowPass(4800))
                : new Chain(Biquad.HighPass(230), Biquad.LowPass(3000, 0.8));
        }

        /// <summary>How loud the cockpit is, from 0 parked to 1 flat out.</summary>
        public float Effort { get; set; } = 0.6f;

        /// <summary>1 as measured, 0 for a silent cockpit.</summary>
        public float Cockpit { get; set; } = 1f;

        /// <summary>What the voice was brought to, for a level meter: 0 silence, 1 full.</summary>
        public float Heard { get; private set; }

        public void At(Place place) => _place = place;

        /// <summary>The plane's gun and all else that the microphone picks up beside the voice.</summary>
        public Bleed Bleed { get; } = new Bleed();

        /// <summary>The key goes down. The microphone has been in this cockpit all along, so it's used to the noise by now.</summary>
        public void Key()
        {
            Bleed.Fresh();
            _noise = Loudness;
            _squeeze = 0f;
            _gate = 0.18f;
            _near = 0f;
            for (int i = 0; i < Sound.Rate / 20; i++)
                _squeeze = Math.Max(_squeeze * 0.9995f, Math.Abs(Around() * _noise));
        }

        /// <summary>The cockpit beside a voice, before the squeezing brings the two closer together.</summary>
        private float Loudness
        {
            get
            {
                float under = _place == Place.Ground ? -41f : _place == Place.Jet ? -37f + 8f * Effort : _place == Place.Prop ? -36f + 7f * Effort : -34f + 6f * Effort;
                return Cockpit <= 0.01f ? 0f : Sound.Gain(under + (_intercom ? -4f : 0f)) * Cockpit * 0.7f;
            }
        }

        /// <summary>In place, 16 kHz.</summary>
        /// <param name="scene">As much of the game's own sounds around the microphone, or nothing.</param>
        public void Process(float[] samples, int count, float[]? scene = null)
        {
            Listen(samples, count);
            float gain = Sound.Clamp(Wanted / _level, 0.25f, 30f), threshold = _floor * 2.2f;
            float target = Loudness;
            bool more = Bleed.Busy || scene != null;
            float peak = 0f;
            for (int i = 0; i < count; i++)
            {
                float x = samples[i], size = Math.Abs(x);
                // The player's own room mostly stays outside, or a fan would sit on top of the cockpit.
                _near += (size - _near) * (size > _near ? _open : _shut);
                _gate += ((_near > threshold ? 1f : 0.18f) - _gate) * (_near > threshold ? _open : _shut);
                x = _voice.Next(x * gain * _gate);
                if (more)
                    x = Bleed.Voice(x);

                _noise += (target - _noise) * 0.0005f;
                float around = Around();
                if (_place == Place.Helicopter)
                    x *= 1f + 0.16f * (float)Math.Sin(_turn * 2 * Math.PI);
                x += around * _noise;
                float real = 0f;
                if (more)
                {
                    x += Bleed.Next();
                    if (scene != null)
                        x += Outside(scene[i], out real);
                }

                float now = Math.Abs(x);
                _squeeze += (now - _squeeze) * (now > _squeeze ? _attack : _release);
                float over = _squeeze / 0.045f;
                if (over > 1f)
                    x *= (float)Math.Pow(over, _intercom ? -0.45 : -0.75);
                // A transmitter mustn't go over 100 percent, so the tops are cut off.
                x = (float)Math.Tanh(x * (_intercom ? 6f : 15f)) * 0.82f;
                if (more)
                    x = Bleed.Last(x, real);
                samples[i] = x = _air.Next(x);
                peak = Math.Max(peak, Math.Abs(x));
            }
            Heard = peak;
        }

        /// <summary>
        /// One of the game's sounds as it gets into a mask: through the airframe and the rubber, and never so loud that nobody understands
        /// the voice any more. It shakes that voice by as much as it's loud.
        /// </summary>
        /// <param name="real">How much of it there is, from 0 to 1.</param>
        private float Outside(float x, out float real)
        {
            const float most = 0.17f;
            float size = Math.Abs(x);
            _outside += (size - _outside) * (size > _outside ? _blast : _fade);
            if (_outside < 0.0004f)
            {
                real = 0f;
                return _through.Next(x);
            }
            real = Sound.Clamp(_outside / most, 0f, 1f);
            Bleed.Jolt(0.4f * real);
            return _through.Next(x) * Math.Min(1.4f, most / Math.Max(_outside, 0.02f)) * Bleed.Size;
        }

        /// <summary>The thumb coming off the switch, on top of the last few milliseconds.</summary>
        public void Release(float[] samples, int count)
        {
            int length = Math.Min(count, Sound.Rate / 40), from = count - length;
            for (int i = 0; i < length; i++)
            {
                float t = (float)i / Sound.Rate;
                float knock = (float)(Math.Sin(2 * Math.PI * 620 * t) * 0.5 + _dice.Next() * 0.4) * (float)Math.Exp(-t * 320);
                samples[from + i] = samples[from + i] * (1f - 0.6f * i / length) + knock * 0.55f;
            }
        }

        private float Around()
        {
            float white = _dice.Next();
            if (_place == Place.Ground)
                return _hum.Next(white);
            if (_place == Place.Helicopter)
            {
                // The blades pass about 17 times a second, and each one can be heard.
                _turn = (_turn + 17.0 / Sound.Rate) % 1.0;
                float blade = (float)Math.Exp(-_turn * 5.0);
                return _hum.Next(white * (0.45f + 1.5f * blade) + 0.8f * blade * (float)Math.Sin(_turn * 2 * Math.PI * 22));
            }
            if (_place == Place.Prop)
            {
                _turn = (_turn + 92.0 / Sound.Rate) % 1.0;
                float saw = (float)(1.0 - 2.0 * _turn);
                return _hum.Next(white * 0.7f + saw * 0.55f);
            }
            _tone = (_tone + (1850.0 + 25.0 * _whine.Next()) / Sound.Rate) % 1.0;
            return _hum.Next(white * (1f + 0.25f * _rush.Next()) + 0.05f * (float)Math.Sin(_tone * 2 * Math.PI));
        }

        /// <summary>Learns how loud this person and this room are. It goes on from one call to the next.</summary>
        private void Listen(float[] samples, int count)
        {
            const int part = 320;
            for (int from = 0; from + part <= count; from += part)
            {
                double sum = 0;
                for (int i = from; i < from + part; i++)
                    sum += samples[i] * samples[i];
                float loud = (float)Math.Sqrt(sum / part);
                _floor = Sound.Clamp(loud < _floor ? _floor + (loud - _floor) * 0.3f : _floor * 1.004f, 0.0002f, 0.03f);
                if (loud > _floor * 3.5f && loud > 0.0015f)
                {
                    // The first words settle it quickly, so nobody starts out too quiet to hear.
                    _level += (loud - _level) * Math.Max(loud > _level ? 0.12f : 0.03f, 1f / (1f + _heard));
                    _heard = Math.Min(_heard + 1f, 100f);
                }
            }
        }
    }
}
