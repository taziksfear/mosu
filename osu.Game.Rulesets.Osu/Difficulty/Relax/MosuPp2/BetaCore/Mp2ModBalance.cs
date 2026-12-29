using System.Linq;
using System.IO;
// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;


namespace Morasooma.Pp.Beta;

[Flags]
internal enum Mp2ModTags
{
    None = 0,
    RelaxOnly = 1,
    Easy = 2,
    HardRock = 4,
    Hidden = 8,
    DoubleTimeFamily = 16,
    AdjustedAr = 32,
    AdjustedCs = 64,
}

/// <summary>
/// Leaderboard policy on top of the cursor model; no unmodded reference means a physics-only laboratory run.
/// Baseline, EZ and DA reading premiums are alternatives, never stacked. The HR multiplier is paid once,
/// after the cap. CS relief and the HD reduction change only the terms they describe.
/// </summary>
internal readonly struct Mp2ModBalance
{
    // Provisional balance constants; original AR / actual reduction, not low target AR alone, earn the premium.
    private const double relax_only_premium = 0.03;
    private const double ez_base_premium = 0.04;
    private const double ez_max_ar_premium = 0.08;
    private const double da_max_ar_premium = 0.12;
    private const double hr_factor = 0.89;
    private const double da_cs_relief = 0.35;
    private const double hd_min_reading_scale = 0.50;

    private readonly Mp2ModTags tags;
    private readonly double nativeDiameter;
    public double FinalMultiplier { get; }

    private Mp2ModBalance(Mp2ModTags tags, double nativeDiameter, double multiplier)
    {
        this.tags = tags;
        this.nativeDiameter = nativeDiameter;
        FinalMultiplier = multiplier;
    }

    public static Mp2ModTags TagsFor(IReadOnlyList<string> mods, bool ignoreRate = false)
    {
        var result = Mp2ModTags.RelaxOnly;
        foreach (string mod in mods)
        {
            if (mod is "RX" or "MRX" or "FX" || (ignoreRate && mod is ("DT" or "NC"))) continue;
            result &= ~Mp2ModTags.RelaxOnly;
            result |= mod switch
            {
                "EZ" => Mp2ModTags.Easy,
                "HR" => Mp2ModTags.HardRock,
                "HD" => Mp2ModTags.Hidden,
                "DT" or "NC" => Mp2ModTags.DoubleTimeFamily,
                "DA" => (ignoreRate ? Mp2ModTags.None : Mp2ModTags.AdjustedAr) | Mp2ModTags.AdjustedCs,
                _ => Mp2ModTags.None
            };
        }
        return result;
    }

    public static Mp2ModBalance For(Mp2Features played, Mp2Features? noMod)
    {
        if (noMod == null || (noMod.ModTags & Mp2ModTags.RelaxOnly) == 0)
            return new Mp2ModBalance(Mp2ModTags.None, 0, 1);

        Mp2ModTags tags = played.ModTags;
        double drop = Math.Clamp((noMod.ApproachRate - played.ApproachRate) / 5, 0, 1);
        double sourceWeight = Math.Clamp(noMod.ApproachRate / 10, 0, 1);
        double premium = 0;
        if ((tags & Mp2ModTags.RelaxOnly) != 0)
            premium = relax_only_premium;
        else if ((tags & Mp2ModTags.Easy) != 0)
            premium = ez_base_premium + ez_max_ar_premium * drop * sourceWeight;
        else if ((tags & (Mp2ModTags.AdjustedAr | Mp2ModTags.DoubleTimeFamily)) == Mp2ModTags.AdjustedAr)
            premium = da_max_ar_premium * drop * sourceWeight;

        return new Mp2ModBalance(tags, noMod.Diameter, (1 + premium) * ((tags & Mp2ModTags.HardRock) != 0 ? hr_factor : 1));
    }

    /// <summary>
    /// Restore 35% of the DA-induced drop in the log size ratio, never more than the native ratio. The bigger hit
    /// area, lazy travel and other geometry still describe the circles the player saw; native easy CS is not boosted.
    /// </summary>
    public double AdjustSizeRatio(double playedRatio, double referenceDiameter)
    {
        if ((tags & Mp2ModTags.AdjustedCs) == 0 || nativeDiameter <= 0)
            return playedRatio;

        double nativeRatio = Math.Clamp(referenceDiameter / nativeDiameter, 0.5, 2);
        return nativeRatio > playedRatio ? playedRatio * Math.Pow(nativeRatio / playedRatio, da_cs_relief) : playedRatio;
    }

    // Very large circles make precise changes of direction easier even if the
    // raw movement between centres was wide. DA relief above CS3 stays unchanged.
    internal double ExtremeCsAimScale(double playedDiameter)
    {
        if ((tags & Mp2ModTags.AdjustedCs)==0 || nativeDiameter<=0 || playedDiameter<=nativeDiameter)
            return 1;
        double radiusRatio=playedDiameter/nativeDiameter;
        double diameterCs3=Mp2Features.DiameterForCs(3), diameterCs2=Mp2Features.DiameterForCs(2);
        double extreme=RuleProfile.Smooth(playedDiameter,diameterCs3,diameterCs2);
        return Math.Exp(-.68*extreme*Math.Min(Math.Log(radiusRatio),Math.Log(1.40)));
    }

    /// <summary>Scale only the incremental HD reading cost, not the whole play. 525 ms = effective AR 9.5,
    /// 375 ms = AR 10.5. DT/NC or high AR can reduce the term to half, but never halve it twice.</summary>
    public double HiddenScale(double realPreemptMs)
    {
        if ((tags & Mp2ModTags.Hidden) == 0)
            return 1;
        if ((tags & Mp2ModTags.DoubleTimeFamily) != 0)
            return hd_min_reading_scale;

        return 1 - (1 - hd_min_reading_scale) * Math.Clamp((525 - realPreemptMs) / 150, 0, 1);
    }
}
