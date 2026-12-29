// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using osu.Game.Beatmaps;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Osu.Mods;
using osu.Game.Rulesets.Osu.Objects;
using osu.Game.Rulesets.Scoring;
using osu.Game.Scoring;
using osu.Game.Utils;
using Beta = Morasooma.Pp.Beta;

namespace osu.Game.Rulesets.Osu.Difficulty.Relax.TazikPp2;

internal static class Mp2BetaCalculator
{
    private static readonly ConditionalWeakTable<OsuDifficultyAttributes, PreparedMap> prepared = new();
    private static readonly ConditionalWeakTable<OsuDifficultyAttributes, AggregateMap> aggregatePrepared = new();

    // Preserve the prerelease path for unknown/custom or changing rate mods.
    private static bool usesLegacyFallback(IEnumerable<Mod> mods)
        => mods.Any(m => m is IApplicableToRate && m is not ModRateAdjust);

    public static void PrepareForAggregateScores(IBeatmap playable, Mod[] mods, IWorkingBeatmap working, OsuDifficultyAttributes attributes)
    {
        if (usesLegacyFallback(mods))
        {
            Mp2PrereleaseCalculator.PrepareForAggregateScores(playable, mods, working, attributes);
            return;
        }

        var (map, reference) = createMaps(playable, mods, working);
        aggregatePrepared.AddOrUpdate(attributes, new AggregateMap(working.BeatmapInfo.OnlineID,
            Beta.PackageCalculator.PrepareAggregate(map, reference)));
    }

    public static void Prepare(IBeatmap playable, Mod[] mods, IWorkingBeatmap working, OsuDifficultyAttributes attributes)
        => PrepareTimed(playable, mods, working, new[] { attributes });

    public static void PrepareTimed(IBeatmap playable, Mod[] mods, IWorkingBeatmap working, IEnumerable<OsuDifficultyAttributes> attributes)
    {
        if (usesLegacyFallback(mods))
        {
            Mp2PrereleaseCalculator.PrepareTimed(playable, mods, working, attributes);
            return;
        }

        var map = new PreparedMap(playable, mods, working);
        foreach (var attribute in attributes)
            prepared.AddOrUpdate(attribute, map);
    }

    public static OsuPerformanceAttributes CalculatePerformance(ScoreInfo score, OsuDifficultyAttributes attributes)
    {
        int count = attributes.HitCircleCount + attributes.SliderCount + attributes.SpinnerCount;
        int get(HitResult result) => Math.Max(0, score.Statistics.GetValueOrDefault(result));
        var input = new Beta.ScoreInfo(score.Accuracy, score.MaxCombo, get(HitResult.Great), get(HitResult.Ok), get(HitResult.Meh),
            get(HitResult.Miss), get(HitResult.SmallTickHit), get(HitResult.SmallTickMiss), get(HitResult.LargeTickHit),
            get(HitResult.LargeTickMiss), get(HitResult.SliderTailHit));
        Beta.PerformanceAttributes result;
        int beatmapId;
        if (aggregatePrepared.TryGetValue(attributes, out var compact))
        {
            result = Beta.PackageCalculator.CalculateAggregate(input, compact.Attributes);
            beatmapId = compact.BeatmapId;
        }
        else if (prepared.TryGetValue(attributes, out var map))
        {
            result = map.Calculate(count, input);
            beatmapId = map.BeatmapId;
        }
        else
            return ApplyMapMultiplier(Mp2PrereleaseCalculator.CalculatePerformance(score, attributes), score.BeatmapInfo?.OnlineID ?? -1);
        double agility = result.Breakdown?.Speed ?? 0;
        return ApplyMapMultiplier(new OsuPerformanceAttributes
        {
            Total = result.Total,
            Aim = result.Total - agility,
            MosuPpCursorAgility = agility,
            EffectiveMissCount = input.Miss,
        }, beatmapId);
    }

    // Final PP exceptions for specific online difficulties, independent of mods or score.
    private static OsuPerformanceAttributes ApplyMapMultiplier(OsuPerformanceAttributes attributes, int beatmapId)
    {
        double multiplier = beatmapId switch
        {
            3057801 => 0.50,
            4654706 => 0.60,
            2599201 => 0.50,
            5325405 => 0.10,
            _ => 1.0,
        };

        if (multiplier == 1)
            return attributes;

        attributes.Total *= multiplier;
        attributes.Aim *= multiplier;
        attributes.Speed *= multiplier;
        attributes.Accuracy *= multiplier;
        attributes.Reading *= multiplier;
        attributes.Flashlight *= multiplier;
        attributes.MosuPpCursorAgility *= multiplier;
        return attributes;
    }

    private sealed record AggregateMap(int BeatmapId, Beta.PackageCalculator.Attributes Attributes);

    private static (Beta.Beatmap Map, Beta.Beatmap Reference) createMaps(IBeatmap played, Mod[] mods, IWorkingBeatmap working)
    {
        var relax = mods.Where(m => m is OsuModRelax or OsuModMosuRelax).ToArray();
        IWorkingBeatmap original() => working.SourceForAlternateMods
            ?? throw new InvalidOperationException("MosuPP 2.1.1 requires the original working beatmap for the RX-only reference.");
        Mod[] geometryMods = mods.Where(m => m is not OsuModMirror).ToArray();
        var geometry = geometryMods.Length == mods.Length ? played
            : original().GetPlayableBeatmap(new OsuRuleset().RulesetInfo, geometryMods);
        Beta.Beatmap map = Detach(geometry, mods);
        Beta.Beatmap reference = mods.All(m => m is OsuModRelax or OsuModMosuRelax)
            ? map
            : Detach(original().GetPlayableBeatmap(new OsuRuleset().RulesetInfo, relax), relax);
        return (map, reference);
    }

    private sealed class PreparedMap
    {
        private readonly Lazy<(Beta.CalculatorSession<Beta.PackageCalculator.Attributes> Session,int Count)> session;

        public int BeatmapId { get; }

        public PreparedMap(IBeatmap played, Mod[] mods, IWorkingBeatmap working)
        {
            BeatmapId = working.BeatmapInfo.OnlineID;
            session = new Lazy<(Beta.CalculatorSession<Beta.PackageCalculator.Attributes>, int)>(() =>
            {
                var (map, reference) = createMaps(played, mods, working);
                return (Beta.PackageCalculator.Create(map, reference), map.HitObjects.Length);
            });
        }

        public Beta.PerformanceAttributes Calculate(int count, Beta.ScoreInfo score)
        {
            lock (session)
            {
                var value = session.Value;
                return value.Session.CalculateAttributes(Math.Clamp(count, 0, value.Count), score).Performance;
            }
        }
    }

    internal static Beta.Beatmap Detach(IBeatmap map, IReadOnlyList<Mod> mods)
    {
        var objects = new List<Beta.HitObject>(map.HitObjects.Count);
        foreach (var entry in map.HitObjects)
        {
            if (entry is not OsuHitObject hit)
                continue;

            double time = hit.StartTime;
            double end = hit.GetEndTime();
            var pos = hit.StackedPosition;
            var kind = hit is Slider ? Beta.HitObjectType.Slider : hit is Spinner ? Beta.HitObjectType.Spinner : Beta.HitObjectType.Circle;
            var samples = hit is Slider slider ? SampleSlider(slider) : Array.Empty<Beta.SliderSample>();
            objects.Add(new Beta.HitObject(kind, time, end, pos.X, pos.Y, hit.TimePreempt,
                hit.HitWindows?.WindowFor(HitResult.Great) ?? 0, map.ControlPointInfo.TimingPointAt(time).BeatLength, samples));
        }

        return new Beta.Beatmap(objects.ToArray(), map.Difficulty.CircleSize,
            mods.OfType<IApplicableToRate>().Aggregate(1.0, (rate, m) => m.ApplyToRate(0, rate)), mods.Select(m => m.Acronym).ToArray(), lockDifficultyAdjust: mods.Any(m => m is ModRateAdjust adjust && adjust.LockDifficultyAdjust.Value));
    }

    private static Beta.SliderSample[] SampleSlider(Slider slider)
    {
        double duration = slider.Duration;
        if (!(duration > 0) || !double.IsFinite(duration))
            return Array.Empty<Beta.SliderSample>();

        double step = Math.Max(10, duration / 4096);
        int count = Math.Min(4096, (int)Math.Ceiling(duration / step));
        var samples = new Beta.SliderSample[count + 1];
        for (int i = 0; i <= count; i++)
        {
            double elapsed = i == count ? duration : i * step;
            var p = slider.StackedPositionAt(elapsed / duration);
            samples[i] = new Beta.SliderSample(slider.StartTime + elapsed, p.X, p.Y);
        }
        return samples;
    }
}
