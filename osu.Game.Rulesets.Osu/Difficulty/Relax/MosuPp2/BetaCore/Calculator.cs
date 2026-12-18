using System.Linq;
using System.IO;
using System.Collections.Generic;
using System;
namespace Morasooma.Pp.Beta;

public static class PackageCalculator
{
    public static CalculatorSession<Attributes> Create(Beatmap map, Beatmap reference)
        => new(map, reference, new Difficulty(LongDtWeight(map)), new Performance());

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
    }

    internal static bool IsNeutral(string mod) => mod is "RX" or "MRX" or "CL" or "NF";

    internal static (double Multiplier, bool RescaleDt) Policy(IReadOnlyList<string> mods, double rate, double playedAr, double? nativeAr, double? finalAr, bool lockArOd = false)
    {
        bool dt = rate >= 1 && mods.Any(m => m is "DT" or "NC");
        bool da = mods.Contains("DA"), ez = mods.Contains("EZ"), hr = mods.Contains("HR");
        double? noDaAr = ez ? nativeAr / 2 : hr && nativeAr.HasValue ? Math.Min(10, nativeAr.Value * 1.4) : nativeAr;
        bool daLowDt = da && noDaAr.HasValue && playedAr < noDaAr.Value - 1e-4 && finalAr.HasValue && finalAr.Value <= 10 + 1e-4;
        bool linear = dt && !daLowDt && !lockArOd;
        double multiplier = 1.7;
        // A DA tag is not a reading bonus by itself. Within the NM family,
        // keep the normal base unless DA actually lowered native AR.
        bool nonLoweringDa = da && (!nativeAr.HasValue || playedAr >= nativeAr.Value - 1e-4);
        if (rate == 1 && mods.All(m => IsNeutral(m) || m is "HD" or "HR" || (m == "DA" && nonLoweringDa))) multiplier = 1.25;
        else if (!dt && ez) multiplier = da && nativeAr - playedAr >= 1 - 1e-4 ? 1.4 : 1.6;
        else if (!dt && da && nativeAr > playedAr)
        {
            double x = Math.Clamp(nativeAr.Value - playedAr, 0, 1);
            multiplier -= .1 * x * x * (3 - 2 * x);
        }
        if (linear) multiplier *= 1 + DtPremium(rate);
        return (multiplier, linear);
    }

    private static HitObject? FirstNote(Beatmap map)
    {
        foreach (ref readonly var o in map.HitObjects.Span)
            if (o.Type != HitObjectType.Spinner) return o;
        return null;
    }

    internal static bool NmFamily(bool dt,double playedAr,double? nativeAr) => !dt || (nativeAr.HasValue && playedAr <= nativeAr.Value + 1e-4);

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
            bool nmJump=NmFamily(beatmap.ClockRate > 1 && beatmap.Mods.Any(m=>m is "DT" or "NC"),finalAr,nativeAr);
            var policy = Policy(beatmap.Mods, beatmap.ClockRate, playedAr, nativeAr, finalAr);
            double? scoringRate = policy.RescaleDt ? 1 : null;
            var features = Mp2Features.Extract(beatmap, scoringRate);
            var baseline = (features.ModTags & Mp2ModTags.RelaxOnly) != 0 ? features
                : clean.HasValue ? Mp2Features.Extract(reference) : null;
            var model = Mp2Model.Evaluate(features, Mp2Parameters.Default, noMod: baseline, nmJump:nmJump, suppressControlHd:beatmap.Mods.Contains("HD"));
            double capWindow = Math.Min(19.5, clean is HitObject orig && orig.GreatWindow > 0 ? orig.GreatWindow : 19.5);
            Mp2Difficulty? capped = null;
            if (beatmap.Mods.Contains("DA") && first.Value.GreatWindow > 0 && first.Value.GreatWindow < capWindow - 1e-4)
                capped = Mp2Model.Evaluate(Mp2Features.Extract(beatmap, scoringRate, capWindow), Mp2Parameters.Default, noMod: baseline,nmJump:nmJump,suppressControlHd:beatmap.Mods.Contains("HD"));
            return new Attributes { Model = model, WithoutDaOdBonus = capped, Multiplier = policy.Multiplier, Prefix=beatmap.HitObjects.Length, Classic=beatmap.Mods.Contains("CL"), LongSlop=nmJump ? 0 : longSlop };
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
