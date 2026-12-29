using System.Linq;
using System.IO;
using System.Collections.Generic;
using System;
namespace Morasooma.Pp.Beta;

public static class PackageCalculator
{
    public static CalculatorSession<Attributes> Create(Beatmap map, Beatmap reference)
        => new(map, reference, new Difficulty(LongDtWeight(map)), new Performance());

    // Server callers retain aggregate difficulty attributes for many maps. Retain only
    // fields used by the exact performance rule, not detached objects or per-note loads.
    internal static Attributes PrepareAggregate(Beatmap map, Beatmap reference)
    {
        var attributes = new Difficulty(LongDtWeight(map)).Calculate(map, reference);
        Mp2Difficulty compact(Mp2Difficulty d) => new()
        {
            PpSs = d.PpSs,
            FinalModMultiplier = d.FinalModMultiplier,
            HardNotes = d.HardNotes,
            SkillShares = d.SkillShares,
            Profile = d.Profile,
        };
        return new Attributes
        {
            Model = compact(attributes.Model),
            WithoutDaOdBonus = attributes.WithoutDaOdBonus is { } capped ? compact(capped) : null,
            Multiplier = attributes.Multiplier,
            Prefix = attributes.Prefix,
            Classic = attributes.Classic,
            LongSlop = attributes.LongSlop,
        };
    }

    internal static PerformanceAttributes CalculateAggregate(ScoreInfo score, Attributes attributes)
        => new Performance().Calculate(score, attributes);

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

    // The clock is priced once, linearly. Native/lower AR earns 0.55% per 0.01x;
    // raising AR fades it to 0.30% over a rate-proportional AR band: small at
    // 1.01x, broad enough at high rates to avoid an AR threshold cliff.
    internal static double DtPremium(double rate, double arRaise = 0)
        => Math.Max(0, rate - 1) * (.55 - .25 * RuleProfile.Smooth(arRaise, 0, Math.Max(.01, rate - 1)));

    internal static double ArPenalty(double nativeAr, double effectiveAr)
    {
        if (effectiveAr <= nativeAr) return 1;
        double normalLoss = nativeAr < 11
            ? .15 * Math.Clamp((effectiveAr - nativeAr) / (11 - nativeAr), 0, 1)
            : 0;
        // Extended DA/DT can exceed AR11. Continue without a flat or discontinuous
        // branch; maps already at AR11+ only receive the modest per-AR slope.
        double extendedLoss = .05 * Math.Max(0, effectiveAr - Math.Max(11, nativeAr));
        return Math.Max(.70, 1 - normalLoss - extendedLoss);
    }

    public sealed class Attributes : DifficultyAttributes
    {
        public Mp2Difficulty Model { get; init; } = new();
        public Mp2Difficulty? WithoutDaOdBonus { get; init; }
        public double Multiplier { get; init; }
        public int Prefix { get; init; }
        public bool Classic { get; init; }
        public double LongSlop { get; init; }
    }

    internal static bool IsNeutral(string mod) => mod is "RX" or "MRX" or "CL" or "NF" or "FX" or "MR" or "SO" or "MU" or "CN" or "SD" or "PF";

    internal static (double Multiplier, bool RescaleDt) Policy(IReadOnlyList<string> mods, double rate, double playedAr, double? nativeAr, double? finalAr, bool lockArOd = false)
    {
        bool dt = rate >= 1 && mods.Any(m => m is "DT" or "NC");
        double effective = finalAr ?? playedAr;
        double original = nativeAr ?? effective;
        // A mod's presence alone never changes the base multiplier. AR changes are
        // evaluated after all difficulty and rate mods; low-AR reading is weighted per skill.
        double multiplier = 1.25 * ArPenalty(original, effective);
        if (dt) multiplier *= 1 + DtPremium(rate, Math.Max(0, effective - original));
        return (multiplier, dt);
    }

    private static HitObject? FirstNote(Beatmap map)
    {
        foreach (ref readonly var o in map.HitObjects.Span)
            if (o.Type != HitObjectType.Spinner) return o;
        return null;
    }

    // Do not change score rules discontinuously at native AR or at 1.00x.
    internal static double SlopWeight(double rate, double playedAr, double? nativeAr)
        => RuleProfile.Smooth(rate, 1, 1.5) * RuleProfile.Smooth(playedAr - (nativeAr ?? playedAr), 0, .25);

    private sealed class Difficulty(double longSlop) : DifficultyCalculator<Attributes>
    {
        public override Attributes Calculate(Beatmap beatmap, Beatmap reference)
        {
            var first = FirstNote(beatmap);
            if (first == null) return new Attributes();
            var clean = reference.Mods.All(m => m is "RX" or "MRX") ? FirstNote(reference) : null;
            double? nativeAr = clean is HitObject c ? Mp2Features.ArFromPreempt(c.TimePreempt) : null;
            double playedAr = Mp2Features.ArFromPreempt(first.Value.TimePreempt);
            double finalAr = Mp2Features.ArFromPreempt(first.Value.TimePreempt / beatmap.ClockRate);
            double slopWeight = beatmap.Mods.Any(m=>m is "DT" or "NC") ? SlopWeight(beatmap.ClockRate,finalAr,nativeAr) : 0;
            var policy = Policy(beatmap.Mods, beatmap.ClockRate, playedAr, nativeAr, finalAr);
            double? scoringRate = policy.RescaleDt ? 1 : null;
            var features = Mp2Features.Extract(beatmap, scoringRate);
            var baseline = (features.ModTags & Mp2ModTags.RelaxOnly) != 0 ? features
                : clean.HasValue ? Mp2Features.Extract(reference) : null;
            var model = Mp2Model.Evaluate(features, Mp2Parameters.Default, noMod: baseline, slopWeight:slopWeight, suppressControlHd:beatmap.Mods.Contains("HD"));
            double capWindow = Math.Min(19.5, clean is HitObject orig && orig.GreatWindow > 0 ? orig.GreatWindow : 19.5);
            Mp2Difficulty? capped = null;
            double great = scoringRate == 1 && beatmap.LockDifficultyAdjust ? first.Value.GreatWindow / beatmap.ClockRate : first.Value.GreatWindow;
            if (beatmap.Mods.Contains("DA") && great > 0 && great < capWindow - 1e-4)
                capped = Mp2Model.Evaluate(Mp2Features.Extract(beatmap, scoringRate, capWindow), Mp2Parameters.Default, noMod: baseline,slopWeight:slopWeight,suppressControlHd:beatmap.Mods.Contains("HD"));
            return new Attributes { Model = model, WithoutDaOdBonus = capped, Multiplier = policy.Multiplier, Prefix=beatmap.HitObjects.Length, Classic=beatmap.Mods.Contains("CL"), LongSlop=longSlop };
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
            if (!double.IsFinite(pp) || pp is < 0 or > 1_000_000) throw new InvalidDataException("PP outside SDK limits.");
            return new PerformanceAttributes(pp) { Breakdown = new PerformanceBreakdown(pp * (1 - agilityShare), pp * agilityShare, 0, 0, 0) };
        }
    }
}
