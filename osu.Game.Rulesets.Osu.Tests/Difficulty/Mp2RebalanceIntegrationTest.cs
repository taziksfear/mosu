// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using osu.Game.Beatmaps;
using osu.Game.Configuration;
using osu.Game.Rulesets;
using osu.Game.Rulesets.Difficulty;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Osu.Difficulty;
using osu.Game.Rulesets.Osu.Difficulty.Relax.TazikPp2;
using osu.Game.Rulesets.Osu.Mods;
using osu.Game.Rulesets.Osu.Objects;
using osu.Game.Rulesets.Scoring;
using osu.Game.Scoring;
using osu.Game.Tests.Beatmaps;
using Beta = Morasooma.Pp.Beta;

namespace osu.Game.Rulesets.Osu.Tests.Difficulty;

[TestFixture]
[NonParallelizable]
public class Mp2RebalanceIntegrationTest : DifficultyCalculatorTest
{
    protected override string ResourceAssembly => "osu.Game.Rulesets.Osu.Tests";
    private ForkRelaxPpSystem previous;

    [SetUp]
    public void SelectRebalance()
    {
        previous = RelaxPpSystemSelection.Current;
        RelaxPpSystemSelection.Current = ForkRelaxPpSystem.MosuPp211;
    }

    [TearDown]
    public void RestoreSystem() => RelaxPpSystemSelection.Current = previous;

    [TestCase(0, 801165, 1.0)]
    [TestCase(1, 801165, 1.0)]
    [TestCase(2, 801165, 1.0)]
    [TestCase(3, 801165, 1.0)]
    [TestCase(0, 3057801, 0.50)]
    [TestCase(1, 4654706, 0.60)]
    [TestCase(2, 3057801, 0.50)]
    [TestCase(3, 4654706, 0.60)]
    [TestCase(0, 2599201, 0.50)]
    [TestCase(1, 5325405, 0.10)]
    [TestCase(2, 5325405, 0.10)]
    [TestCase(3, 2599201, 0.50)]
    [TestCase(0, 3057802, 1.0)]
    [TestCase(0, 5325406, 1.0)]
    public void MatchesVerifiedBetaCore(int modCase, int beatmapId, double multiplier)
    {
        IWorkingBeatmap working = GetBeatmap("801165");
        ((BeatmapInfo)working.BeatmapInfo).OnlineID = beatmapId;
        Mod[] mods = modCase switch
        {
            1 => new Mod[] { new OsuModRelax(), new OsuModDoubleTime() },
            2 => new Mod[] { new OsuModMosuRelax(), new OsuModDoubleTime { LockDifficultyAdjust = { Value = true } },
                            new OsuModDifficultyAdjust { CircleSize = { Value = 2 }, ApproachRate = { Value = 8 } } },
            3 => new Mod[] { new OsuModRelax(), new OsuModHardRock(), new OsuModHidden() },
            _ => new Mod[] { new OsuModRelax() },
        };
        var attributes = (OsuDifficultyAttributes)new OsuDifficultyCalculator(new OsuRuleset().RulesetInfo, working).Calculate(mods);
        IBeatmap playable = working.GetPlayableBeatmap(new OsuRuleset().RulesetInfo, mods);
        var played = Mp2BetaCalculator.Detach(playable, mods);
        Mod[] rxOnly = mods.Where(m => m is OsuModRelax or OsuModMosuRelax).ToArray();
        var reference = Mp2BetaCalculator.Detach(working.GetPlayableBeatmap(new OsuRuleset().RulesetInfo, rxOnly), rxOnly);
        var core = Beta.PackageCalculator.Create(played,reference);
        var score = perfect(working, attributes, mods);
        var calculator = new OsuPerformanceCalculator();
        var perfectExpected = core.Calculate(played.HitObjects.Length, new Beta.ScoreInfo(1,score.MaxCombo,
            score.Statistics[HitResult.Great],0,0,0,0,0,0,0,attributes.SliderCount)).Pp;
        var perfectActual = (OsuPerformanceAttributes)calculator.Calculate(score, attributes);
        Assert.That(perfectActual.Total, Is.EqualTo(perfectExpected * multiplier).Within(1e-8));
        Assert.That(perfectActual.Aim + perfectActual.MosuPpCursorAgility!.Value, Is.EqualTo(perfectActual.Total).Within(1e-8));

        score.Statistics[HitResult.Great] -= 3;
        score.Statistics[HitResult.Ok] = 2;
        score.Statistics[HitResult.Miss] = 1;
        score.Accuracy = .98;
        score.MaxCombo /= 2;
        var expected = core.Calculate(played.HitObjects.Length, new Beta.ScoreInfo(.98,score.MaxCombo,
            score.Statistics[HitResult.Great],2,0,1,0,0,0,0,attributes.SliderCount)).Pp;
        Assert.That(calculator.Calculate(score, attributes).Total, Is.EqualTo(expected * multiplier).Within(1e-8));

        // The verified guest and the built-in have the same aggregate evidence.
        var notes = playable.HitObjects.OfType<OsuHitObject>().Where(n => n is not Spinner).ToArray();
        score.HitEvents.Add(new HitEvent(0, 1, HitResult.Miss, notes[5], null, null));
        Assert.That(calculator.Calculate(score, attributes).Total, Is.EqualTo(expected * multiplier).Within(1e-8));
    }

    [TestCase(801165, 1.0)]
    [TestCase(3057801, 0.50)]
    [TestCase(4654706, 0.60)]
    [TestCase(2599201, 0.50)]
    [TestCase(5325405, 0.10)]
    public void TimedPerformanceDoesNotIncludeFutureNotes(int beatmapId, double multiplier)
    {
        IWorkingBeatmap working = GetBeatmap("801165");
        ((BeatmapInfo)working.BeatmapInfo).OnlineID = beatmapId;
        Mod[] mods = { new OsuModRelax() };
        var timed = new OsuDifficultyCalculator(new OsuRuleset().RulesetInfo, working).CalculateTimed(mods);
        var attributes = (OsuDifficultyAttributes)timed[20].Attributes;
        int count = attributes.HitCircleCount + attributes.SliderCount + attributes.SpinnerCount;
        IBeatmap playable = working.GetPlayableBeatmap(new OsuRuleset().RulesetInfo, mods);
        var map = Mp2BetaCalculator.Detach(playable,mods);
        var beta = Beta.PackageCalculator.Create(map,map);
        var score = perfect(working,attributes,mods);
        var expected = beta.Calculate(count,new Beta.ScoreInfo(1,score.MaxCombo,
            score.Statistics[HitResult.Great],0,0,0,0,0,0,0,attributes.SliderCount)).Pp;
        Assert.That(new OsuPerformanceCalculator().Calculate(score, attributes).Total, Is.EqualTo(expected * multiplier).Within(1e-8));
    }

    [TestCase(3057801, 0.50)]
    [TestCase(4654706, 0.60)]
    [TestCase(2599201, 0.50)]
    [TestCase(5325405, 0.10)]
    [TestCase(3057802, 1.0)]
    public void LegacyFallbackReceivesOnlyBetaMapOverride(int beatmapId, double multiplier)
    {
        IWorkingBeatmap working = GetBeatmap("801165");
        ((BeatmapInfo)working.BeatmapInfo).OnlineID = beatmapId;
        Mod[] mods = { new OsuModRelax(), new ModWindUp() };
        var attributes = (OsuDifficultyAttributes)new OsuDifficultyCalculator(new OsuRuleset().RulesetInfo, working).Calculate(mods);
        var score = perfect(working, attributes, mods);
        double original = Mp2PrereleaseCalculator.CalculatePerformance(score, attributes).Total;
        Assert.That(original, Is.GreaterThan(0));
        Assert.That(Mp2BetaCalculator.CalculatePerformance(score, attributes).Total, Is.EqualTo(original * multiplier).Within(1e-8));
        Assert.That(Mp2PrereleaseCalculator.CalculatePerformance(score, attributes).Total, Is.EqualTo(original).Within(1e-8));
    }

    [Test]
    public void RebalancePolicyIsContinuousAndPricesRateOnce()
    {
        Assert.That(Beta.PackageCalculator.DtPremium(1.01, .0297), Is.EqualTo(.003).Within(1e-10));
        Assert.That(Beta.PackageCalculator.DtPremium(1.01), Is.EqualTo(.0055).Within(1e-10));
        Assert.That(Beta.PackageCalculator.DtPremium(1), Is.Zero);
        Assert.That(Beta.PackageCalculator.ArPenalty(9,11), Is.EqualTo(.85).Within(1e-10));
        Assert.That(Beta.PackageCalculator.ArPenalty(9,11.5), Is.EqualTo(.825).Within(1e-10));
        Assert.That(Beta.PackageCalculator.ArPenalty(11,11.01), Is.EqualTo(.9995).Within(1e-10));
        Assert.That(Beta.PackageCalculator.ArPenalty(11.5,11.51), Is.EqualTo(.9995).Within(1e-10));
        Assert.That(Beta.PackageCalculator.ArPenalty(11.5,11.5), Is.EqualTo(1));
        var mods = new[] { "RX", "DA", "DT" };
        var baseline = Beta.PackageCalculator.Policy(mods,1.5,8,9,9).Multiplier;
        var last=baseline;
        for (int i=1;i<=200;i++)
        {
            double ar=9+i*.01;
            var current=Beta.PackageCalculator.Policy(mods,1.5,8,9,ar).Multiplier;
            Assert.That(current, Is.LessThanOrEqualTo(last));
            Assert.That(last-current, Is.LessThan(.05));
            last=current;
        }
        Assert.That(Beta.PackageCalculator.Policy(mods,1.5,8,9,8.99).Multiplier, Is.EqualTo(baseline));
    }

    [Test]
    public void RebalanceReadingBpmAndMissRules()
    {
        Assert.That(Beta.RuleProfile.ControlArBonus(9,500), Is.Zero);
        Assert.That(Beta.RuleProfile.ControlArBonus(8,600), Is.EqualTo(2*Beta.RuleProfile.ControlArBonus(8,300)).Within(1e-10));
        Assert.That(Beta.RuleProfile.NmBpmThreshold(10), Is.EqualTo(350));
        Assert.That(Beta.RuleProfile.NmBpmThreshold(8), Is.EqualTo(210));
        Assert.That(Beta.RuleProfile.BpmBonus(.5,350,10), Is.Zero);
        Assert.That(Beta.RuleProfile.BpmBonus(.5,360,10), Is.EqualTo(.015).Within(1e-10));
        // The approved 2.1.0 direct miss loss is constant, without a count-dependent surcharge.
        var parameters = Beta.Mp2Parameters.Default;
        Assert.That(parameters.MissExponent, Is.EqualTo(2));
        Assert.That(parameters.MinMissLossPerMiss, Is.EqualTo(.01));
        foreach (double hard in new[] { 1.0, 100.0, 1000.0 })
        foreach (int miss in new[] { 0, 1, 7, 17, 18, 25, 43, 44, 100 })
        foreach (double? load in new double?[] { null, 0, miss * .5, miss })
        {
            var model = new Beta.Mp2Difficulty { PpSs = 1000, HardNotes = hard };
            double effective = miss == 0 ? 0 : load ?? miss;
            double contextual = Math.Pow(hard / (hard + effective), 2);
            double minimum = Math.Pow(.99, miss);
            double expected = 1000 * Math.Max(0, 1 - 1.09 * (1 - Math.Min(contextual, minimum)));
            Assert.That(Beta.Mp2Model.Performance(model, parameters, 1, miss, load), Is.EqualTo(expected).Within(1e-8));
        }
        var profile=new Beta.RuleProfile();
        profile.Parts[(int)Beta.SkillSet.Stream,0]=1;
        Assert.That(profile.Factor((int)Beta.SkillSet.Stream,.95,.5,.5), Is.EqualTo(Math.Pow(.95,2.5)).Within(1e-10));
    }

    [Test]
    public void RebalanceClosedSquareAndTriangleInteriorAngles()
    {
        var square=new[] { new Beta.Vector2d(0,0), new Beta.Vector2d(2,0), new Beta.Vector2d(2,2), new Beta.Vector2d(0,2),new Beta.Vector2d(0,0) };
        var t=new[] {0.0,.1,.2,.3,.4};
        Assert.That(Beta.PatternDiscount.Compute(square,t,new bool[5])[3], Is.EqualTo(.66));
        square[4]=new Beta.Vector2d(1,1);
        Assert.That(Beta.PatternDiscount.Compute(square,t,new bool[5])[3], Is.EqualTo(1));
        var triangle=new[] {new Beta.Vector2d(0,0),new Beta.Vector2d(2,0),new Beta.Vector2d(1,1.732),new Beta.Vector2d(0,0)};
        Assert.That(Beta.PatternDiscount.Compute(triangle,new[] {0.0,.1,.2,.3},new bool[4])[2], Is.EqualTo(.45));
    }

    [Test]
    public void RebalanceCosmeticModsNativePath()
    {
        IWorkingBeatmap working = GetBeatmap("801165");
        double evaluate(params Mod[] mods)
        {
            var a=(OsuDifficultyAttributes)new OsuDifficultyCalculator(new OsuRuleset().RulesetInfo, working).Calculate(mods);
            return new OsuPerformanceCalculator().Calculate(perfect(working,a,mods),a).Total;
        }
        var rx=evaluate(new OsuModRelax());
        Assert.That(evaluate(new OsuModRelax(),new OsuModAudioEffects()), Is.EqualTo(rx).Within(1e-8));
        Assert.That(evaluate(new OsuModRelax(),new OsuModMirror()), Is.EqualTo(rx).Within(1e-8));
        Assert.That(evaluate(new OsuModRelax(),new OsuModMirror { Reflection = { Value = OsuModMirror.MirrorType.Both } },new OsuModAudioEffects()), Is.EqualTo(rx).Within(1e-8));
        double last=rx;
        double native=working.BeatmapInfo.Difficulty.ApproachRate;
        for(double ar=native+.1;ar<=11.00001;ar+=.1)
        {
            var raised=evaluate(new OsuModRelax(),new OsuModDifficultyAdjust { ExtendedLimits = { Value = true }, ApproachRate = { Value = (float)ar } });
            Assert.That(raised, Is.LessThanOrEqualTo(last+1e-6),$"AR {ar}");
            last=raised;
        }
    }

    [TestCase(0)]
    [TestCase(1)]
    [TestCase(2)]
    [TestCase(3)]
    public void AggregateServerPreparationMatchesOrdinaryScore(int modCase)
    {
        IWorkingBeatmap working = GetBeatmap("801165");
        ((BeatmapInfo)working.BeatmapInfo).OnlineID = 3057801;
        Mod[] mods = modCase switch
        {
            1 => new Mod[] { new OsuModMosuRelax(), new OsuModDoubleTime { LockDifficultyAdjust = { Value = true } },
                new OsuModDifficultyAdjust { ApproachRate = { Value = 8 }, ExtendedLimits = { Value = true }, OverallDifficulty = { Value = 11 } } },
            2 => new Mod[] { new OsuModRelax(), new OsuModMirror(), new OsuModAudioEffects() },
            3 => new Mod[] { new OsuModRelax(), new ModWindUp() },
            _ => new Mod[] { new OsuModRelax() },
        };
        var calculator = new OsuDifficultyCalculator(new OsuRuleset().RulesetInfo, working);
        var normal = (OsuDifficultyAttributes)calculator.Calculate(mods);
        calculator.PrepareAggregateRelaxPerformance = true;
        var compact = (OsuDifficultyAttributes)calculator.Calculate(mods);
        var score = perfect(working, normal, mods);
        var performance = new OsuPerformanceCalculator();
        Assert.That(performance.Calculate(score, compact).Total, Is.EqualTo(performance.Calculate(score, normal).Total).Within(1e-8));
        score.Accuracy = .96;
        score.Statistics[HitResult.Great] -= 18;
        score.Statistics[HitResult.Ok] = 12;
        score.Statistics[HitResult.Miss] = 6;
        score.MaxCombo /= 3;
        Assert.That(performance.Calculate(score, compact).Total, Is.EqualTo(performance.Calculate(score, normal).Total).Within(1e-8));
    }

    [Test]
    public void NewSystemDoesNotRepriceNonRelaxOrExistingSlots()
    {
        IWorkingBeatmap working = GetBeatmap("801165");
        Mod[] mods = { new OsuModDoubleTime() };
        var difficulty = new OsuDifficultyCalculator(new OsuRuleset().RulesetInfo, working);
        var performance = new OsuPerformanceCalculator();
        var newer = (OsuDifficultyAttributes)difficulty.Calculate(mods);
        var newPp = performance.Calculate(perfect(working, newer, mods), newer).Total;
        foreach (var system in new[] { ForkRelaxPpSystem.MosuRealistik, ForkRelaxPpSystem.LazerVanilla,
                    ForkRelaxPpSystem.MosuPp, ForkRelaxPpSystem.TazikPp, ForkRelaxPpSystem.MosuPpPrerelease })
        {
            RelaxPpSystemSelection.Current = system;
            var legacy = (OsuDifficultyAttributes)difficulty.Calculate(mods);
            Assert.That(legacy.StarRating, Is.EqualTo(newer.StarRating));
            Assert.That(performance.Calculate(perfect(working, legacy, mods), legacy).Total, Is.EqualTo(newPp).Within(1e-8));
        }
    }

    private static ScoreInfo perfect(IWorkingBeatmap working, OsuDifficultyAttributes attributes, Mod[] mods)
        => new ScoreInfo((BeatmapInfo)working.BeatmapInfo, new OsuRuleset().RulesetInfo)
        {
            Mods = mods, Accuracy = 1, MaxCombo = attributes.MaxCombo,
            Statistics = new Dictionary<HitResult, int>
            {
                [HitResult.Great] = attributes.HitCircleCount + attributes.SliderCount + attributes.SpinnerCount,
                [HitResult.SliderTailHit] = attributes.SliderCount,
            },
        };

    protected override Ruleset CreateRuleset() => new OsuRuleset();

    protected override DifficultyCalculator CreateDifficultyCalculator(IWorkingBeatmap beatmap)
        => new OsuDifficultyCalculator(new OsuRuleset().RulesetInfo, beatmap);
}
