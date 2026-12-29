using System.Linq;
using System.IO;
using System.Collections.Generic;
using System;
namespace Morasooma.Pp.Beta;

public static class PackageCalculator
{
    public static CalculatorSession<Attributes> Create(Beatmap map, Beatmap reference, Beatmap? withoutRate = null)
        => new(map, reference, new Difficulty(LongDtWeight(map), withoutRate), new Performance());

    internal static double RateBlend(double rate) => RuleProfile.Smooth(rate, 1, 1.5);
    internal static double PhysicalBlend(double playedAr, double? nativeAr, double? finalAr, IReadOnlyList<string> mods)
    {
        if (!mods.Contains("DA") || !nativeAr.HasValue || !finalAr.HasValue) return 0;
        double original = mods.Contains("EZ") ? nativeAr.Value / 2 : mods.Contains("HR") ? Math.Min(10, nativeAr.Value * 1.4) : nativeAr.Value;
        return RuleProfile.Smooth(original - playedAr, 0, .25) * (1 - RuleProfile.Smooth(finalAr.Value, 10, 10.25));
    }

    private static Beatmap WithoutClock(Beatmap map)
        => new(map.HitObjects, map.CircleSize, 1, map.Mods.Where(m => m is not ("DT" or "NC")).ToArray(), map.Geometry);

    internal static double LongDtWeight(Beatmap map)
    {
        if (map.ClockRate <= 1 || !map.Mods.Any(m=>m is "DT" or "NC") || map.HitObjects.Length < 2)
            return 0;
        double start = double.PositiveInfinity, end = double.NegativeInfinity;
        foreach (ref readonly var o in map.HitObjects.Span)
        {
            start=Math.Min(start,o.StartTime);
            end=Math.Max(end,Math.Max(o.StartTime,o.EndTime));
        }
        // This is the full chart span, pinned at session creation, not the current replay prefix.
        return RuleProfile.Smooth((end-start)/(1.5*1000),75,120);
    }

    internal static double DtPremium(double rate) => rate <= 1.5
        ? .24 * Math.Max(0,rate-1)
        : .12 + .01*(rate-1.5);
    public sealed class Attributes : DifficultyAttributes
    {
        public Mp2Difficulty Model { get; init; } = new();
        public Mp2Difficulty? WithoutDaOdBonus { get; init; }
        public double Multiplier { get; init; }
        public int Prefix { get; init; }
        public bool Classic { get; init; }
        public double LongSlop { get; init; }
        internal Attributes? Physical { get; init; }
        internal double PhysicalWeight { get; init; }
        internal Attributes? WithoutRate { get; init; }
        internal double RateWeight { get; init; }
    }

    internal static bool IsNeutral(string mod) => mod is "RX" or "MRX" or "CL" or "NF" or "FX";

    private static double BaseMultiplier(IReadOnlyList<string> mods, double rate, double playedAr, double? nativeAr)
    {
        bool da = mods.Contains("DA"), ez = mods.Contains("EZ");
        double multiplier = 1.7;
        // Exact pre-hotfix non-DT policy, except FX is now neutral.
        bool nonLoweringDa = da && (!nativeAr.HasValue || playedAr >= nativeAr.Value - 1e-4);
        if (rate == 1 && mods.All(m => IsNeutral(m) || m is "HD" or "HR" || (m == "DA" && nonLoweringDa))) multiplier = 1.25;
        else if (ez) multiplier = da && nativeAr - playedAr >= 1 - 1e-4 ? 1.4 : 1.6;
        else if (da && nativeAr > playedAr)
        {
            double x = Math.Clamp(nativeAr.Value - playedAr, 0, 1);
            multiplier -= .1 * x * x * (3 - 2 * x);
        }
        return multiplier;
    }

    private static HitObject? FirstNote(Beatmap map)
    {
        foreach (ref readonly var o in map.HitObjects.Span)
            if (o.Type != HitObjectType.Spinner) return o;
        return null;
    }

    private sealed class Difficulty(double longSlop, Beatmap? withoutRate) : DifficultyCalculator<Attributes>
    {
        public override Attributes Calculate(Beatmap beatmap, Beatmap reference)
        {
            var first = FirstNote(beatmap);
            if (first == null) return new Attributes();
            var clean = reference.Mods.All(m => m is "RX" or "MRX") ? FirstNote(reference) : null;
            double? nativeAr = clean is HitObject c ? Mp2Features.ArFromPreempt(c.TimePreempt) : null;
            double playedAr = Mp2Features.ArFromPreempt(first.Value.TimePreempt);
            double finalAr = Mp2Features.ArFromPreempt(first.Value.TimePreempt / beatmap.ClockRate);
            bool dt = beatmap.ClockRate >= 1 && beatmap.Mods.Any(m => m is "DT" or "NC");
            if (!dt)
                return EvaluateBranch(beatmap, reference, clean, null, BaseMultiplier(beatmap.Mods, beatmap.ClockRate, playedAr, nativeAr), 0, 0);

            // Blend complete legacy outputs, not the underlying approved skill or score formulas.
            // At 1x this is exactly the same chart with DT/NC removed; at >=1.5x
            // the prior full multiplier and speed premium are retained.
            double rateWeight = RateBlend(beatmap.ClockRate);
            Attributes? noRate = null;
            if (rateWeight < 1)
            {
                Beatmap stationary = withoutRate != null
                    ? withoutRate.Prefix(Math.Min(beatmap.HitObjects.Length, withoutRate.HitObjects.Length))
                    : WithoutClock(beatmap);
                var stationaryFirst = FirstNote(stationary);
                if (stationaryFirst != null)
                {
                    double ar = Mp2Features.ArFromPreempt(stationaryFirst.Value.TimePreempt);
                    noRate = EvaluateBranch(stationary, reference, clean, null, BaseMultiplier(stationary.Mods, 1, ar, nativeAr), 0, 0);
                }
            }
            if (rateWeight == 0 && noRate != null) return noRate;

            double familyWeight = nativeAr.HasValue ? RuleProfile.Smooth(finalAr - nativeAr.Value, 0, .25) : 1;
            double physicalWeight = PhysicalBlend(playedAr, nativeAr, finalAr, beatmap.Mods);
            var main = EvaluateBranch(beatmap, reference, clean, physicalWeight == 1 ? null : 1,
                physicalWeight == 1 ? 1.7 : 1.7 * (1 + DtPremium(beatmap.ClockRate)), familyWeight, longSlop);
            var physical = physicalWeight > 0 && physicalWeight < 1
                ? EvaluateBranch(beatmap, reference, clean, null, 1.7, familyWeight, longSlop) : null;
            return new Attributes
            {
                Model = main.Model, WithoutDaOdBonus = main.WithoutDaOdBonus, Multiplier = main.Multiplier,
                Prefix = main.Prefix, Classic = main.Classic, LongSlop = main.LongSlop,
                Physical = physical, PhysicalWeight = physicalWeight, WithoutRate = noRate, RateWeight = rateWeight
            };
        }

        private static Attributes EvaluateBranch(Beatmap beatmap, Beatmap reference, HitObject? clean, double? scoringRate, double multiplier, double familyWeight, double slop)
        {
            var first = FirstNote(beatmap);
            if (first == null) return new Attributes();
            var features = Mp2Features.Extract(beatmap, scoringRate);
            var baseline = (features.ModTags & Mp2ModTags.RelaxOnly) != 0 ? features
                : clean.HasValue ? Mp2Features.Extract(reference) : null;
            var model = Mp2Model.Evaluate(features, Mp2Parameters.Default, noMod: baseline, suppressControlHd:beatmap.Mods.Contains("HD"), dtFamilyWeight:familyWeight);
            double capWindow = Math.Min(19.5, clean is HitObject orig && orig.GreatWindow > 0 ? orig.GreatWindow : 19.5);
            Mp2Difficulty? capped = null;
            if (beatmap.Mods.Contains("DA") && first.Value.GreatWindow > 0 && first.Value.GreatWindow < capWindow - 1e-4)
                capped = Mp2Model.Evaluate(Mp2Features.Extract(beatmap, scoringRate, capWindow), Mp2Parameters.Default, noMod: baseline, suppressControlHd:beatmap.Mods.Contains("HD"), dtFamilyWeight:familyWeight);
            return new Attributes { Model = model, WithoutDaOdBonus = capped, Multiplier = multiplier, Prefix=beatmap.HitObjects.Length, Classic=beatmap.Mods.Contains("CL"), LongSlop=slop };
        }
    }

    internal static (double Pp,double Agility) ApplyRules(Mp2Difficulty d,ScoreInfo score,int prefix,bool classic,double longSlop=0)
    {
        var p=Mp2Parameters.Default;
        double ss=d.PpSs;
        if (!(ss>0)) return default;
        double acc = Math.Clamp(Mp2Model.Performance(d,p,score.Accuracy,0)/ss,0,1);
        double miss = Math.Clamp(Mp2Model.Performance(d,p,1,score.Miss)/ss,0,1);
        double combo = RuleProfile.Combo(score,prefix,classic);
        double mass = 0, sum = 0, agility = 0;
        for (int i=0;i<RuleProfile.Sets;i++)
        {
            double weight=d.Profile.Mass(i);
            mass+=weight;
            if (!(weight>0)) continue;
            double factor=d.Profile.Factor(i,acc,miss,combo,longSlop);
            sum+=weight*factor; agility+=d.Profile.Parts[i,1]*factor;
        }
        if (!(mass>0)) return (ss*acc*miss,ss*acc*miss*d.SkillShares.GetValueOrDefault("agility"));
        return (ss*sum/mass,ss*agility/mass);
    }

    private sealed class Performance : PerformanceCalculator<Attributes>
    {
        public override PerformanceAttributes Calculate(ScoreInfo score, Attributes attributes)
        {
            var (pp, agility) = ApplyRules(attributes.Model,score,attributes.Prefix,attributes.Classic,attributes.LongSlop);
            double agilityShare = pp>0 ? Math.Clamp(agility/pp,0,1) : 0;
            if (attributes.WithoutDaOdBonus is { } capped)
            {
                double baseOd = ApplyRules(capped,score,attributes.Prefix,attributes.Classic,attributes.LongSlop).Pp;
                pp -= .37 * Math.Max(0, pp - baseOd);
            }
            pp *= attributes.Multiplier;
            agility = pp * agilityShare;
            void blend(Attributes other, double weight)
            {
                var value = Calculate(score, other);
                pp = pp * (1 - weight) + value.Total * weight;
                agility = agility * (1 - weight) + (value.Breakdown?.Speed ?? 0) * weight;
            }
            if (attributes.Physical is { } physical) blend(physical, attributes.PhysicalWeight);
            if (attributes.WithoutRate is { } stationary) blend(stationary, 1 - attributes.RateWeight);
            agilityShare = pp > 0 ? Math.Clamp(agility / pp, 0, 1) : 0;
            if (!double.IsFinite(pp) || pp is < 0 or > 1_000_000) throw new InvalidDataException("PP outside SDK limits.");
            return new PerformanceAttributes(pp) { Breakdown = new PerformanceBreakdown(pp * (1 - agilityShare), pp * agilityShare, 0, 0, 0) };
        }
    }
}
