using System.IO;
// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;

namespace Morasooma.Pp.Beta
{
    /// <summary>
    /// What a map + mods asks of the cursor in Relax, before any parameter: one entry per note (circle or slider head), in
    /// real time (rate applied) and in circle diameters (CS applied). Computed once; <see cref="Mp2Model"/> applies the
    /// parameters (cheap, so the fitter can evaluate thousands of parameter sets).
    /// </summary>
    public sealed class Mp2Features
    {
        /// <summary>Follow circle radius in circle radii (osu! slider ball follow area).</summary>
        public const double FOLLOW_AREA = 2.4;

        /// <summary>The slider tail is judged this much before the slider end (lazer SliderEventGenerator.TAIL_LENIENCY).</summary>
        public const double TAIL_LENIENCY_MS = 36;

        /// <summary>Slider path sampling step, map milliseconds (lazer checks tracking every frame).</summary>
        public const double SLIDER_STEP_MS = 10;

        /// <summary>Playfield area the cursor can reach, osu! pixels: notes outside are clamped to it (off-screen notes would make
        /// arbitrarily long movements).</summary>
        public const float MIN_X = -171, MAX_X = 683, MIN_Y = -48, MAX_Y = 432;

        /// <summary>The cursor is free at least this share of the head-to-head gap before a note, even inside a slider that is
        /// still running (a note during a slider is a slider break risk, not a teleport).</summary>
        public const double MIN_FREE_SHARE = 0.25;

        /// <summary>Circle diameter in osu! pixels after mods (CS, HR / EZ / DA).</summary>
        public double Diameter { get; init; }

        /// <summary>Clock rate of the mods (DT 1.5, HT 0.75; the mean rate for Wind Up / Down): map time ≈ real time × rate.</summary>
        public double Rate { get; init; } = 1;

        /// <summary>Note time, map seconds (as in the editor; rate-independent).</summary>
        public double[] MapTime { get; init; } = Array.Empty<double>();

        /// <summary>Beat length at each note, map milliseconds (for rhythm snapping).</summary>
        public double[] BeatLength { get; init; } = Array.Empty<double>();

        /// <summary>The note is a slider head.</summary>
        public bool[] IsSlider { get; init; } = Array.Empty<bool>();

        /// <summary>Lazy cursor travel of the slider starting at the note, diameters (0 for circles).</summary>
        public double[] SliderTravel { get; init; } = Array.Empty<double>();

        /// <summary>The note starts a new sequence: first note, or the first note after a spinner.</summary>
        public bool[] AfterBreak { get; init; } = Array.Empty<bool>();

        // Original AR is obtained from the separate RX-only features, not inferred from EZ / DA.
        // This is the map's AR after difficulty mods but before the clock (HD uses per-note real Preempt instead).
        internal double ApproachRate { get; init; }
        internal Mp2ModTags ModTags { get; init; }

        public bool Hidden { get; init; }
        public bool Flashlight { get; init; }

        /// <summary>Note centre, diameters.</summary>
        public Vector2d[] Position { get; init; } = Array.Empty<Vector2d>();

        /// <summary>Note time, real seconds.</summary>
        public double[] Time { get; init; } = Array.Empty<double>();

        /// <summary>When the cursor is free to move to this note (previous note time, slider end or spinner end), real seconds.</summary>
        public double[] FreeTime { get; init; } = Array.Empty<double>();

        /// <summary>Where the cursor is when it becomes free, if fixed by the previous object (a slider's lazy end or a spinner),
        /// diameters; null when the previous object is a circle (then the lazy cursor position at that circle is used).</summary>
        public Vector2d?[] FixedStart { get; init; } = Array.Empty<Vector2d?>();

        /// <summary>Extra time a late arrival is allowed for a 300 (half the 300 window), real seconds.</summary>
        public double[] Window { get; init; } = Array.Empty<double>();

        /// <summary>Relax hits a note once the cursor is over it from this long before its time, real seconds (RELAX_LENIENCY).</summary>
        public double Leniency { get; init; }

        /// <summary>Slider tracking: path the cursor must travel to stay in the follow circle, diameters per real second (0 for
        /// circles and short sliders).</summary>
        public double[] Track { get; init; } = Array.Empty<double>();

        /// <summary>Spaced upcoming notes already on screen when the note is hit (moves below half a diameter do not count).</summary>
        public double[] Visible { get; init; } = Array.Empty<double>();

        /// <summary>Approach time of the note, real milliseconds (AR after mods and rate).</summary>
        public double[] Preempt { get; init; } = Array.Empty<double>();

        public int Count => Time.Length;

        private Mp2NoteTypes? types;
        private double[]? localGap;

        /// <summary>Classifier result (parameter-free, computed once).</summary>
        public Mp2NoteTypes Types => types ??= Mp2Classifier.Classify(this);

        /// <summary>Median head-to-head gap (above 5 ms) among the 4 notes on each side, real seconds: the local rhythm.</summary>
        public double[] LocalGap => localGap ??= computeLocalGap();

        private double[] computeLocalGap()
        {
            int n = Count;
            var result = new double[n];
            var gaps = new List<double>(9);

            for (int i = 0; i < n; i++)
            {
                gaps.Clear();
                for (int j = Math.Max(1, i - 4); j <= Math.Min(n - 1, i + 4); j++)
                {
                    if (Time[j] - Time[j - 1] > 0.005)
                        gaps.Add(Time[j] - Time[j - 1]);
                }

                gaps.Sort();
                result[i] = gaps.Count > 0 ? gaps[gaps.Count / 2] : 0;
            }

            return result;
        }

        internal static double ArFromPreempt(double ms) => ms > 1200 ? 5 + (1200 - ms) / 120 : (1950 - ms) / 150;
        public double RawRate { get; init; } = 1;
        public double[] SliderDuration { get; init; } = Array.Empty<double>();
        internal static double DiameterForCs(double cs) => 2 * Math.Max(4, 64 * (1 - 0.7 * (cs - 5) / 5) / 2 * 1.00041);

        public static Mp2Features Extract(Beatmap map, double? scoringRate = null, double? minimumGreatWindow = null)
        {
            double rate = scoringRate ?? map.ClockRate;
            if (!(rate > 0) || !double.IsFinite(rate)) throw new InvalidDataException("Invalid clock rate.");
            var objects = map.HitObjects.Span;
            var notes = map.HitObjects.ToArray().Where(o => o.Type != HitObjectType.Spinner).ToArray();
            int n = notes.Length;
            double diameter = DiameterForCs(map.CircleSize);
            double[] time = new double[n], mapTime = new double[n], freeTime = new double[n], window = new double[n],
                track = new double[n], visible = new double[n], preempt = new double[n], beatLength = new double[n], travel = new double[n], duration = new double[n];
            var position = new Vector2d[n];
            var fixedStart = new Vector2d?[n];
            bool[] isSlider = new bool[n], afterBreak = new bool[n];
            Vector2d? nextStart = null;
            double nextFree = double.NaN;
            bool spinnerBefore = false;
            int k = 0;
            foreach (ref readonly var o in objects)
            {
                if (o.Type == HitObjectType.Spinner)
                {
                    nextStart = new Vector2d(256, 192) / diameter;
                    spinnerBefore = true;
                    nextFree = o.EndTime / rate / 1000;
                    continue;
                }
                int i = k++;
                position[i] = Clamp(o.X, o.Y) / diameter;
                time[i] = o.StartTime / rate / 1000;
                mapTime[i] = o.StartTime / 1000;
                afterBreak[i] = double.IsNaN(nextFree) || spinnerBefore;
                spinnerBefore = false;
                freeTime[i] = double.IsNaN(nextFree) ? time[i] - 1 : Math.Min(nextFree, time[i]);
                if (i > 0) freeTime[i] = Math.Min(freeTime[i], time[i] - MIN_FREE_SHARE * (time[i] - time[i - 1]));
                fixedStart[i] = double.IsNaN(nextFree) ? position[i] : nextStart;
                // Removing the clock from movement also removes the clock's compensation
                // for a locked hit window. DA OD itself is still evaluated.
                double rawGreat = scoringRate == 1 && map.LockDifficultyAdjust ? o.GreatWindow / map.ClockRate : o.GreatWindow;
                var great = minimumGreatWindow is double min && rawGreat > 0 ? Math.Max(min, rawGreat) : rawGreat;
                window[i] = great / rate / 1000;
                preempt[i] = o.TimePreempt / rate;
                beatLength[i] = o.BeatLength;
                if (o.Type == HitObjectType.Slider)
                {
                    double end = Math.Max(o.StartTime, o.EndTime - TAIL_LENIENCY_MS);
                    (Vector2d cursor, double dist) = LazyPath(o, end, diameter);
                    track[i] = dist / Math.Max(0.01, (end - o.StartTime) / rate / 1000);
                    travel[i] = dist;
                    duration[i] = Math.Max(0, (o.EndTime-o.StartTime)/1000/map.ClockRate);
                    isSlider[i] = true;
                    nextStart = cursor;
                    nextFree = end / rate / 1000;
                }
                else { nextStart = null; nextFree = time[i]; }
            }
            for (int i = 0; i < n; i++)
                for (int j = i + 1; j < n && notes[j].StartTime - notes[j].TimePreempt <= notes[i].StartTime; j++)
                    visible[i] += Math.Clamp((position[j] - position[j - 1]).Length - 0.5, 0, 1);

            double ar = n > 0 ? ArFromPreempt(notes[0].TimePreempt) : 5;
            return new Mp2Features
            {
                Diameter = diameter, ApproachRate = ar, ModTags = Mp2ModBalance.TagsFor(map.Mods, scoringRate == 1),
                Hidden = map.Mods.Any(m => m is "HD" or "TC"), Flashlight = map.Mods.Contains("FL"),
                Position = position, Time = time, FreeTime = freeTime, FixedStart = fixedStart, Window = window,
                Leniency = .012 / rate, Track = track, Visible = visible, Preempt = preempt, Rate = rate,
                MapTime = mapTime, BeatLength = beatLength, IsSlider = isSlider, SliderTravel = travel, AfterBreak = afterBreak,
                SliderDuration=duration,RawRate=map.ClockRate
            };
        }
        private static Vector2d Clamp(float x, float y) => new(Math.Clamp(x, MIN_X, MAX_X), Math.Clamp(y, MIN_Y, MAX_Y));
        private static (Vector2d Cursor, double Travel) LazyPath(HitObject obj, double end, double diameter)
        {
            Vector2d cursor = Clamp(obj.X, obj.Y) / diameter, previous = cursor;
            double travelled = 0, previousTime = obj.StartTime;
            const double follow = FOLLOW_AREA / 2;
            foreach (ref readonly var sample in obj.SliderPath.Span)
            {
                var ball = Clamp(sample.X, sample.Y) / diameter;
                if (sample.Time > end)
                {
                    if (sample.Time > previousTime)
                        ball = previous + (ball - previous) * Math.Clamp((end - previousTime) / (sample.Time - previousTime), 0, 1);
                    else break;
                }
                var offset = ball - cursor; double length = offset.Length;
                if (length > follow) { double step = length - follow; cursor += offset * (step / length); travelled += step; }
                if (sample.Time >= end) break;
                previousTime = sample.Time; previous = ball;
            }
            return (cursor, travelled);
        }
    }
}
