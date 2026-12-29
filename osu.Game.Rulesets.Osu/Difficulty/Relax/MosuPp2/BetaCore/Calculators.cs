using System.Linq;
using System.IO;
using System.Collections.Generic;
using System;
namespace Morasooma.Pp.Beta;

public enum HitObjectType : byte { Circle, Slider, Spinner }
public enum HitResult : byte { Great, Ok, Meh, Miss, SmallTickHit, SmallTickMiss, LargeTickHit, LargeTickMiss, SliderTailHit }

public readonly record struct SliderSample(double Time, float X, float Y);
public readonly record struct PathPoint(float X, float Y, byte Kind);
public readonly record struct TimingPoint(double Time, double BeatLength);
public readonly record struct DifficultyPoint(double Time, double SliderVelocity, bool GenerateTicks);
public sealed record ObjectGeometry(float X, float Y, int Repeats, double? ExpectedDistance, PathPoint[] ControlPoints);
public sealed record MapGeometry(int Version, float ApproachRate, float OverallDifficulty, float DrainRate,
    double SliderMultiplier, double SliderTickRate, TimingPoint[] TimingPoints, DifficultyPoint[] DifficultyPoints,
    ReadOnlyMemory<ObjectGeometry> Objects);

/// <summary>One top-level playable object. Times are map milliseconds; positions are stacked osu! pixels.</summary>
public readonly record struct HitObject(HitObjectType Type, double StartTime, double EndTime, float X, float Y,
    double TimePreempt, double GreatWindow, double BeatLength, ReadOnlyMemory<SliderSample> SliderPath);

public sealed class Beatmap
{
    private readonly string[] mods;

    public Beatmap(ReadOnlyMemory<HitObject> hitObjects, double circleSize, double clockRate, string[] mods, MapGeometry? geometry = null, bool lockDifficultyAdjust = false)
    {
        HitObjects = hitObjects;
        CircleSize = circleSize;
        ClockRate = clockRate;
        this.mods = mods;
        Geometry = geometry;
        LockDifficultyAdjust = lockDifficultyAdjust;
    }

    public ReadOnlyMemory<HitObject> HitObjects { get; }
    public double CircleSize { get; }
    public double ClockRate { get; }
    public IReadOnlyList<string> Mods => mods;
    public MapGeometry? Geometry { get; }
    public bool LockDifficultyAdjust { get; }
    public Beatmap Prefix(int count) => new(HitObjects[..count], CircleSize, ClockRate, mods,
        Geometry == null ? null : Geometry with { Objects = Geometry.Objects[..count] }, LockDifficultyAdjust);
    internal Beatmap WithGeometry(MapGeometry geometry) => new(HitObjects, CircleSize, ClockRate, mods, geometry, LockDifficultyAdjust);
}

public readonly record struct ScoreInfo(double Accuracy, int MaxCombo, int Great, int Ok, int Meh, int Miss,
    int SmallTickHit, int SmallTickMiss, int LargeTickHit, int LargeTickMiss, int SliderTailHit)
{
    public int GetCount(HitResult result) => result switch
    {
        HitResult.Great => Great, HitResult.Ok => Ok, HitResult.Meh => Meh, HitResult.Miss => Miss,
        HitResult.SmallTickHit => SmallTickHit, HitResult.SmallTickMiss => SmallTickMiss,
        HitResult.LargeTickHit => LargeTickHit, HitResult.LargeTickMiss => LargeTickMiss,
        HitResult.SliderTailHit => SliderTailHit, _ => 0,
    };
}

public abstract class DifficultyAttributes
{
    public double StarRating { get; init; }
}

public readonly record struct PerformanceAttributes(double Total)
{
    public PerformanceBreakdown? Breakdown { get; init; }
}

/// <summary>Optional PP components. They do not have to sum to Total.</summary>
public readonly record struct PerformanceBreakdown(double Aim, double Speed, double Accuracy, double Flashlight, double Reading);

internal readonly record struct CalculationResult(double Stars, PerformanceAttributes Performance);

/// <summary>Like a ruleset difficulty calculator, but operates on data detached from the game.</summary>
public abstract class DifficultyCalculator<T> where T : DifficultyAttributes
{
    public abstract T Calculate(Beatmap beatmap, Beatmap reference);
}

public abstract class PerformanceCalculator<T> where T : DifficultyAttributes
{
    public abstract PerformanceAttributes Calculate(ScoreInfo score, T attributes);
}

public abstract class Skill
{
    public abstract void Process(in HitObject hitObject);
}

/// <summary>Owned by one play session. Override CalculateDifficulty for incremental work if appropriate.</summary>
public class CalculatorSession<T> where T : DifficultyAttributes
{
    private readonly Beatmap map;
    private readonly Beatmap reference;
    private readonly DifficultyCalculator<T> difficulty;
    private readonly PerformanceCalculator<T> performance;
    private int cachedCount = -1;
    private T? cached;

    public CalculatorSession(Beatmap map, Beatmap reference, DifficultyCalculator<T> difficulty, PerformanceCalculator<T> performance)
        => (this.map, this.reference, this.difficulty, this.performance) = (map, reference, difficulty, performance);

    protected virtual T CalculateDifficulty(int prefix) => difficulty.Calculate(map.Prefix(prefix), reference.Prefix(Math.Min(prefix, reference.HitObjects.Length)));

    public (double Stars, double Pp) Calculate(int prefix, ScoreInfo score)
    {
        var result = CalculateAttributes(prefix, score);
        return (result.Stars, result.Performance.Total);
    }

    internal CalculationResult CalculateAttributes(int prefix, ScoreInfo score)
    {
        if ((uint)prefix > (uint)map.HitObjects.Length)
            throw new ArgumentOutOfRangeException(nameof(prefix));
        if (cached == null || prefix != cachedCount)
        {
            cached = CalculateDifficulty(prefix);
            cachedCount = prefix;
        }
        return new CalculationResult(cached.StarRating, performance.Calculate(score, cached));
    }
}
