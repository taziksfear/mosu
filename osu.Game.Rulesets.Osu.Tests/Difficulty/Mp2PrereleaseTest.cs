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
using osu.Game.Rulesets.Osu.Difficulty.Relax.MosuPp2;
using osu.Game.Rulesets.Osu.Mods;
using osu.Game.Rulesets.Osu.Objects;
using osu.Game.Rulesets.Scoring;
using osu.Game.Scoring;
using osu.Game.Tests.Beatmaps;
using Beta = Morasooma.Pp.Beta;

namespace osu.Game.Rulesets.Osu.Tests.Difficulty;

[TestFixture]
[NonParallelizable]
public class Mp2PrereleaseTest : DifficultyCalculatorTest
{
    protected override string ResourceAssembly => "osu.Game.Rulesets.Osu.Tests";
    private ForkRelaxPpSystem previous;

    [SetUp]
    public void SelectPrerelease()
    {
        previous = RelaxPpSystemSelection.Current;
        RelaxPpSystemSelection.Current = ForkRelaxPpSystem.MosuPp;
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
