// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Collections.Generic;
using Newtonsoft.Json;
using osu.Game.Rulesets.Difficulty;

namespace osu.Game.Rulesets.Osu.Difficulty
{
    public class OsuPerformanceAttributes : PerformanceAttributes
    {
        [JsonProperty("aim")]
        public double Aim { get; set; }

        [JsonProperty("speed")]
        public double Speed { get; set; }

        [JsonProperty("accuracy")]
        public double Accuracy { get; set; }

        [JsonProperty("flashlight")]
        public double Flashlight { get; set; }

        [JsonProperty("reading")]
        public double Reading { get; set; }

        [JsonProperty("effective_miss_count")]
        public double EffectiveMissCount { get; set; }

        [JsonProperty("speed_deviation")]
        public double? SpeedDeviation { get; set; }

        [JsonProperty("combo_based_estimated_miss_count")]
        public double ComboBasedEstimatedMissCount { get; set; }

        [JsonProperty("score_based_estimated_miss_count")]
        public double? ScoreBasedEstimatedMissCount { get; set; }

        [JsonProperty("aim_estimated_slider_breaks")]
        public double AimEstimatedSliderBreaks { get; set; }

        [JsonProperty("speed_estimated_slider_breaks")]
        public double SpeedEstimatedSliderBreaks { get; set; }

        /// <summary>MosuPp "RP Balance (RX)": respect points of the map + mods (diagnostics, not serialised). Null outside MosuPp.</summary>
        [JsonIgnore]
        public double? MosuPpRespectPoints { get; set; }

        /// <summary>MosuPp "RP Balance (RX)": multiplier applied to this score's PP (diagnostics, not serialised). Null outside MosuPp.</summary>
        [JsonIgnore]
        public double? MosuPpRespectPointsMultiplier { get; set; }

        /// <summary>MosuPp "Aim Control (RX)": control PP of the map + mods (diagnostics, not serialised). Null outside MosuPp.</summary>
        [JsonIgnore]
        public double? MosuPpControlPp { get; set; }

        /// <summary>MosuPp "Aim Control (RX)": multiplier applied to this score's PP (diagnostics, not serialised). Null outside MosuPp.</summary>
        [JsonIgnore]
        public double? MosuPpControlMultiplier { get; set; }

        /// <summary>MosuPp Arles content confidence (0–1), shared with the lab. Null outside MosuPp.</summary>
        [JsonIgnore]
        public double? MosuPpArlesConfidence { get; set; }

        /// <summary>MosuPp Arles multiplier (1–1.3), independent of score accuracy and misses.</summary>
        [JsonIgnore]
        public double? MosuPpArlesMultiplier { get; set; }

        /// <summary>MosuPp: Realistik "spike + filler" weight used by this score (diagnostics, not serialised). Null outside MosuPp.</summary>
        [JsonIgnore]
        public double? MosuPpSpikeFillerWeight { get; set; }

        /// <summary>MosuPp "CS Reduction (RX)": multiplier applied for bigger circles than the map has (diagnostics, not serialised).</summary>
        [JsonIgnore]
        public double? MosuPpCsReductionMultiplier { get; set; }

        /// <summary>MosuPp: multiplier of every rule in calculation order, "aim:" keys scale the aim part only (diagnostics, not serialised).</summary>
        [JsonIgnore]
        public List<KeyValuePair<string, double>>? MosuPpBreakdown { get; set; }

        /// <summary>MosuPp: RP type of the map as played (diagnostics, not serialised).</summary>
        [JsonIgnore]
        public string? MosuPpRpType { get; set; }

        /// <summary>MosuPp: share of the map's difficulty by pattern — jumps, streams, aim control, sliders (diagnostics, not serialised).</summary>
        [JsonIgnore]
        public Dictionary<string, double>? MosuPpComposition { get; set; }

        /// <summary>MosuPp: share of the map's PP earned in its streams, by section difficulty (diagnostics, not serialised).</summary>
        [JsonIgnore]
        public double? MosuPpStreamWeight { get; set; }

        /// <summary>MosuPp CS Gain: final SS PP with the same mods at the reference CS (diagnostics, not serialised).</summary>
        [JsonIgnore]
        public double? MosuPpCsReferencePp { get; set; }

        /// <summary>MosuPp: type of a stream map outside its streams (Section Types; diagnostics, not serialised).</summary>
        [JsonIgnore]
        public string? MosuPpRpRemainderType { get; set; }

        /// <summary>TazikPp "RP Balance (RX)": respect points of the map + mods (diagnostics, not serialised). Null outside TazikPp.</summary>
        [JsonIgnore]
        public double? TazikPpRespectPoints { get; set; }

        /// <summary>TazikPp "RP Balance (RX)": multiplier applied to this score's PP (diagnostics, not serialised). Null outside TazikPp.</summary>
        [JsonIgnore]
        public double? TazikPpRespectPointsMultiplier { get; set; }

        /// <summary>TazikPp "Aim Control (RX)": control PP of the map + mods (diagnostics, not serialised). Null outside TazikPp.</summary>
        [JsonIgnore]
        public double? TazikPpControlPp { get; set; }

        /// <summary>TazikPp "Aim Control (RX)": multiplier applied to this score's PP (diagnostics, not serialised). Null outside TazikPp.</summary>
        [JsonIgnore]
        public double? TazikPpControlMultiplier { get; set; }

        /// <summary>TazikPp Arles content confidence (0–1), shared with the lab. Null outside TazikPp.</summary>
        [JsonIgnore]
        public double? TazikPpArlesConfidence { get; set; }

        /// <summary>TazikPp Arles multiplier (1–1.3), independent of score accuracy and misses.</summary>
        [JsonIgnore]
        public double? TazikPpArlesMultiplier { get; set; }

        /// <summary>TazikPp: Realistik "spike + filler" weight used by this score (diagnostics, not serialised). Null outside TazikPp.</summary>
        [JsonIgnore]
        public double? TazikPpSpikeFillerWeight { get; set; }

        /// <summary>TazikPp "CS Reduction (RX)": multiplier applied for bigger circles than the map has (diagnostics, not serialised).</summary>
        [JsonIgnore]
        public double? TazikPpCsReductionMultiplier { get; set; }

        /// <summary>TazikPp: multiplier of every rule in calculation order, "aim:" keys scale the aim part only (diagnostics, not serialised).</summary>
        [JsonIgnore]
        public List<KeyValuePair<string, double>>? TazikPpBreakdown { get; set; }

        /// <summary>TazikPp: RP type of the map as played (diagnostics, not serialised).</summary>
        [JsonIgnore]
        public string? TazikPpRpType { get; set; }

        /// <summary>TazikPp: share of the map's difficulty by pattern — jumps, streams, aim control, sliders (diagnostics, not serialised).</summary>
        [JsonIgnore]
        public Dictionary<string, double>? TazikPpComposition { get; set; }

        /// <summary>TazikPp: share of the map's PP earned in its streams, by section difficulty (diagnostics, not serialised).</summary>
        [JsonIgnore]
        public double? TazikPpStreamWeight { get; set; }

        /// <summary>TazikPp CS Gain: final SS PP with the same mods at the reference CS (diagnostics, not serialised).</summary>
        [JsonIgnore]
        public double? TazikPpCsReferencePp { get; set; }

        /// <summary>TazikPp: type of a stream map outside its streams (Section Types; diagnostics, not serialised).</summary>
        [JsonIgnore]
        public string? TazikPpRpRemainderType { get; set; }

        /// <summary>Loaded map sections used by the original tazikpp 2.0.0 calculation; never serialised.</summary>
        [JsonIgnore]
        internal Relax.TazikPpRelax.RxLoadSections.Result? TazikPpLoad { get; set; }

        /// <summary>MosuPP 2.1.1 cursor agility component (diagnostics, not serialised).</summary>
        [JsonIgnore]
        public double? MosuPpCursorAgility { get; set; }

        public override IEnumerable<PerformanceDisplayAttribute> GetAttributesForDisplay()
        {
            foreach (var attribute in base.GetAttributesForDisplay())
                yield return attribute;

            yield return new PerformanceDisplayAttribute(nameof(Aim), "Aim", Aim);
            if (MosuPpCursorAgility is double agility)
            {
                yield return new PerformanceDisplayAttribute(nameof(MosuPpCursorAgility), "Cursor Agility", agility);
                yield break;
            }

            yield return new PerformanceDisplayAttribute(nameof(Speed), "Speed", Speed);
            yield return new PerformanceDisplayAttribute(nameof(Accuracy), "Accuracy", Accuracy);
            yield return new PerformanceDisplayAttribute(nameof(Flashlight), "Flashlight Bonus", Flashlight);
            yield return new PerformanceDisplayAttribute(nameof(Reading), "Reading", Reading);
        }
    }
}
