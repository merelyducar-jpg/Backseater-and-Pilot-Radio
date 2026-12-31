using System;

namespace PilotRadio
{
    /// <summary>
    /// For the intercom that's always on: whether somebody is speaking. It learns how loud the room is, so a fan doesn't open it, and
    /// stays open for a moment after each word. Being louder than the room isn't enough: a voice has a tone in it that stands for a moment,
    /// and breath, keys and an engine from the loudspeakers have none. By the time that's certain a word has begun already, so it also
    /// says since when. No game code.
    /// </summary>
    internal sealed class Vox
    {
        private const int Part = Sound.Rate / 50;
        /// <summary>In parts of 20 ms: two in a row, so a single knock doesn't count, and 0.7 s to the end of a sentence.</summary>
        private const int Sure = 2, Hang = 35;
        /// <summary>A word that ends in a hiss, such as flares, is heard to its end if there was a tone this many parts ago.</summary>
        private const int Hiss = 10;
        /// <summary>From 65 to 400 Hz at 4 kHz, so from a deep voice to a high one, and as much sound as is compared with itself: 30 ms.</summary>
        private const int Slow = Sound.Rate / 4, Highest = Slow / 400, Lowest = Slow / 65, Window = Slow * 3 / 100;
        /// <summary>How alike two pieces of a voice are, one turn of its tone apart, where 1 is the same. Noise hardly ever gets to the first, and a clear voice is above the second.</summary>
        private const float Alike = 0.62f, Clear = 0.9f;
        /// <summary>A warning's beep is alike too, but already after a turn that's shorter than any voice's. And a voice has at least this much of its sound below 900 Hz.</summary>
        private const float Beep = 0.95f, Deep = 0.3f;
        /// <summary>A knock on the desk rings too, but it dies away at once. A voice still has this much of how loud it was 40 ms before.</summary>
        private const float Stands = 0.5f;
        /// <summary>Points in a row: two for a tone, three for a clear one. So it takes 40 to 60 ms of a voice to open it, and less to keep it open.</summary>
        private const int Enough = 6, Still = 4;
        /// <summary>How far back a beginning is looked for, in parts, and how much of the silence in front is kept with it.</summary>
        private const int Back = 16, Margin = 2;

        private readonly float[] _tone = new float[Window + Lowest], _history = new float[Back];
        private readonly Chain _low = new Chain(Biquad.HighPass(90), Biquad.LowPass(900), Biquad.LowPass(900));
        private float _floor = 0.004f;
        private double _sum;
        private int _count, _loud, _left, _points, _without = Hiss + 1, _turn, _since;

        /// <summary>1 is usual. More opens for quieter voices.</summary>
        public float Ease { get; set; } = 1f;

        /// <summary>Without this, anything that's louder than the room opens it.</summary>
        public bool VoiceOnly { get; set; } = true;

        public bool Open => _left > 0;

        /// <summary>There was nothing worth hearing in the last 40 ms, such as between two words.</summary>
        public bool Quiet { get; private set; }

        /// <summary>So many samples ago began the word that has just opened it, with a little silence in front.</summary>
        public int Since => _since * Part + _count;

        /// <summary>For the log: how loud the room is, how long it has listened, in parts of 20 ms, and how often something went on for a while that was no voice.</summary>
        public float Floor => _floor;
        public int Listened { get; private set; }
        public int Ignored { get; private set; }

        public void Hear(float[] samples, int count)
        {
            for (int i = 0; i < count; i++)
            {
                _sum += samples[i] * samples[i];
                float low = _low.Next(samples[i]);
                if (++_turn == Sound.Rate / Slow)
                {
                    Array.Copy(_tone, 1, _tone, 0, _tone.Length - 1);
                    _tone[_tone.Length - 1] = low;
                    _turn = 0;
                }
                if (++_count < Part)
                    continue;
                float loud = (float)Math.Sqrt(_sum / Part);
                (_sum, _count) = (0, 0);
                Judge(loud);
            }
        }

        /// <summary>The next 20 ms.</summary>
        private void Judge(float loud)
        {
            bool open = Open;
            // Down at once and up slowly, and hardly at all while somebody speaks.
            _floor = Sound.Clamp(loud < _floor ? _floor + (loud - _floor) * 0.3f : _floor * (open ? 1.0008f : 1.01f), 0.0001f, 0.05f);
            float least = Math.Max(_floor * 4f, 0.0015f) / Math.Max(Ease, 0.1f), last = _history[Back - 1];
            bool above = loud > least;
            _loud = above ? _loud + 1 : 0;
            float like = VoiceOnly && above && loud > Stands * Math.Max(last, _history[Back - 2]) ? Likeness(loud) : 0f;
            _points = like > Clear ? _points + 3 : like > Alike ? _points + 2 : 0;
            _without = _points >= Still ? 0 : Math.Min(_without + 1, Hiss + 1);
            Quiet = Math.Max(loud, last) < least * 0.6f;
            Array.Copy(_history, 1, _history, 0, Back - 1);
            _history[Back - 1] = loud;

            if (open ? above && (!VoiceOnly || _without <= Hiss) : VoiceOnly ? _points >= Enough : _loud >= Sure)
            {
                if (!open)
                    _since = Began(least);
                _left = Hang;
            }
            else if (_left > 0)
                _left--;
            // For a fifth of a second now, so it isn't a word that's only beginning.
            if (!Open && _loud == 10)
                Ignored++;
            Listened++;
        }

        /// <summary>
        /// Where the word began, in parts before now: back to the first that's no louder than the room. The F of FOX TWO is a good deal
        /// quieter than its O, so it needn't be as loud as what opens the intercom. A short silence inside a word, as in SPLASH, is no beginning.
        /// </summary>
        private int Began(float least)
        {
            float room = Math.Max(_floor * 1.7f, least * 0.3f);
            int first = Back - 1;
            for (int at = first, quiet = 0; at >= 0 && quiet < 4; at--)
                if (_history[at] > room)
                    (first, quiet) = (at, 0);
                else
                    quiet++;
            return Math.Min(Back, Back - first + Margin);
        }

        /// <summary>How much the last 30 ms look like themselves one turn earlier, at the tone where they do most, from 0 to 1. Nothing for what's too high to be a voice.</summary>
        private float Likeness(float loud)
        {
            const double nothing = 1e-12;
            double here = nothing, most = 0;
            bool apart = false;
            int from = _tone.Length - Window;
            for (int i = from; i < _tone.Length; i++)
                here += _tone[i] * _tone[i];
            if (Math.Sqrt(here / Window) < Deep * loud)
                return 0f;
            for (int turn = 2; turn <= Lowest; turn++)
            {
                double same = 0, there = nothing;
                for (int i = from; i < _tone.Length; i++)
                {
                    same += _tone[i] * _tone[i - turn];
                    there += _tone[i - turn] * _tone[i - turn];
                }
                double alike = same > 0 ? same * same / (here * there) : 0;
                if (turn >= Highest)
                    most = Math.Max(most, alike);
                // Next to itself every sound is alike, so it only counts after half a turn that wasn't.
                else if (apart && alike > Beep * Beep)
                    return 0f;
                apart |= same <= 0;
            }
            return (float)Math.Sqrt(most);
        }

        /// <summary>Whoever was speaking has been heard elsewhere, or not at all, and what's said now begins anew.</summary>
        public void Shut()
        {
            (_left, _loud, _points, _without) = (0, 0, 0, Hiss + 1);
            Array.Clear(_history, 0, Back);
        }
    }
}
