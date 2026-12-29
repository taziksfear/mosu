using System.Linq;
using System.IO;
using System.Collections.Generic;
using System;
namespace Morasooma.Pp.Beta;

internal enum SkillSet { Neutral, Stream, Control, Slop, NmJump, Tech }
internal sealed class RuleProfile
{
    internal const int Sets = 6, Components = 4;
    internal readonly double[,] Parts = new double[Sets, Components];
    private double bpmBonus, slopRelief, nmRelief;
    private readonly double[] readingBonus = new double[Sets];

    internal void Add(Mp2Features f, Mp2NoteTypes t, int i, double weight, double[] parts, double slopWeight, double preludeRelief = 0)
    {
        if (!(weight > 0) || !double.IsFinite(weight)) return;
        var m = t.Membership[i];
        double stream = m[(int)Mp2NoteType.Stream] + m[(int)Mp2NoteType.SpacedStream];
        double control = m[(int)Mp2NoteType.Zigzag] + m[(int)Mp2NoteType.Jitter];
        double jump = m[(int)Mp2NoteType.JumpBackForth] + m[(int)Mp2NoteType.JumpAngular] + m[(int)Mp2NoteType.JumpFlow];
        double slop = jump * slopWeight * Smooth(t.Repeat[i], .45, .8);
        double nm = jump - slop;
        double other = Math.Max(0, 1 - stream - control - slop - nm);
        double weightedMovement = 0;
        for (int j = 0; j < 3; j++)
        {
            double q = weight * parts[j];
            weightedMovement += q;
            Parts[(int)SkillSet.Neutral,j] += q*other;
            Parts[(int)SkillSet.Stream,j] += q*stream;
            Parts[(int)SkillSet.Control,j] += q*control;
            Parts[(int)SkillSet.Slop,j] += q*slop;
            Parts[(int)SkillSet.NmJump,j] += q*nm;
        }
        slopRelief += weightedMovement * slop * preludeRelief;
        nmRelief += weightedMovement * nm * preludeRelief;
        double tech = 0;
        if (f.SliderDuration.Length > i && f.IsSlider[i])
            tech = Smooth(f.SliderDuration[i],.12,.24) * Smooth(f.SliderTravel[i],.8,1.8) * Smooth(f.Track[i] * f.RawRate / f.Rate,5,10);
        Parts[(int)SkillSet.Tech,3] += weight*parts[3]*tech;
        Parts[(int)SkillSet.Neutral,3] += weight*parts[3]*(1-tech);
        double beat=f.BeatLength[i], bpm= beat > 0 ? 60000 * f.RawRate / beat : 300;
        double ar = EffectiveAr(f, i);
        double reading = ControlArBonus(ar, bpm);
        // Only non-stream movement receives reading credit. Stream shares, including spaced streams, remain zero.
        readingBonus[(int)SkillSet.Neutral] += weightedMovement * other * reading;
        readingBonus[(int)SkillSet.Control] += weightedMovement * control * reading;
        readingBonus[(int)SkillSet.Slop] += weightedMovement * slop * reading;
        readingBonus[(int)SkillSet.NmJump] += weightedMovement * nm * reading;
        if (nm > 0 && i > 0 && !t.Break[i] && !t.Chord[i] && beat>0 && Math.Abs(beat-f.BeatLength[i-1]) <= .001*beat)
        {
            double ratio = (f.MapTime[i]-f.MapTime[i-1])*1000/beat;
            double distance = f.Position.Length > i && f.FixedStart.Length > i
                ? (f.Position[i]-(f.FixedStart[i] ?? f.Position[i-1])).Length : 0;
            bpmBonus += weightedMovement * nm * (BpmBonus(ratio,bpm,ar)+WideNmBonus(ratio,bpm,distance,ar));
        }
    }
    internal static double EffectiveAr(Mp2Features f,int i) => Mp2Features.ArFromPreempt(f.Preempt[i]*f.Rate/f.RawRate);
    internal static double Smooth(double x,double lo,double hi)
    {
        x=Math.Clamp((x-lo)/(hi-lo),0,1);
        return x*x*(3-2*x);
    }
    internal static double ControlArBonus(double ar,double bpm)
        => Math.Clamp(.02 * (9 - ar) * Math.Max(0,bpm) / 300, 0, .15);

    // Keep the number of visible half-beat notes equal to 350 BPM / AR10.
    internal static double NmBpmThreshold(double ar)
    {
        double preempt = ar < 5 ? 1800 - 120 * ar : 1950 - 150 * ar;
        return 350 * 450 / Math.Max(150, preempt);
    }

    internal static double BpmBonus(double halfBeatRatio,double bpm,double ar=10)
        => Math.Clamp(.0015*(bpm-NmBpmThreshold(ar)),0,.30) * (1-Smooth(Math.Abs(halfBeatRatio-.5),.03,.07));

    internal static double WideNmBonus(double ratio,double bpm,double distance,double ar=10)
    {
        double threshold = NmBpmThreshold(ar);
        return .10*Smooth(distance,2.7,4.2)*Smooth(bpm,threshold*330/350,threshold)*(1-Smooth(Math.Abs(ratio-.5),.03,.07));
    }

    // Rolling fixed chart-time slices, independent of how fast the chart is played.
    // Count only non-jump movement as supporting evidence for softening the jump combo penalty.
    internal static double[] PreludeRelief(Mp2Features f,Mp2NoteTypes t,double[] load)
    {
        int n=f.Count;
        var relief=new double[n];
        if(n<12) return relief;
        var jump=new double[n+1];
        var support=new double[n+1];
        for(int i=0;i<n;i++)
        {
            var m=t.Membership[i];
            double j=m[(int)Mp2NoteType.JumpBackForth]+m[(int)Mp2NoteType.JumpAngular]+m[(int)Mp2NoteType.JumpFlow];
            jump[i+1]=jump[i]+load[i]*j;
            support[i+1]=support[i]+m[(int)Mp2NoteType.Simple]+m[(int)Mp2NoteType.Stream]+m[(int)Mp2NoteType.SpacedStream]
                +m[(int)Mp2NoteType.Burst]+.5*m[(int)Mp2NoteType.Free];
        }
        for(int i=0,a=0,b=0,c=0;i<n;i++)
        {
            double time=f.MapTime[i];
            while(a<i && f.MapTime[a]<time-12) a++;
            while(b<i && f.MapTime[b]<time-3) b++;
            c=Math.Max(c,i+1);
            while(c<n && f.MapTime[c]<=time+1) c++;
            double before=b-a, now=c-b;
            if(before<12 || now<6 || f.MapTime[b-1]-f.MapTime[a]<2.5) continue;
            double other=(support[b]-support[a])/before;
            double priorAim=(jump[b]-jump[a])/before;
            double currentAim=(jump[c]-jump[b])/now;
            if(currentAim>0)
                relief[i]=Smooth(other,.5,.77)*(1-Smooth(priorAim/currentAim,.22,.65));
        }
        return relief;
    }

    private static double ComboPower(double combo,double exponent,double relief,double mass)
        => Math.Pow(combo,exponent*(mass>0 ? 1-.40*Math.Clamp(relief/mass,0,1) : 1));

    internal double Mass(int i)
    {
        double s=0; for(int j=0;j<Components;j++)s+=Parts[i,j]; return s;
    }
    internal double Factor(int i,double acc,double miss,double combo,double longSlop=0)
    {
        var mass=Mass(i);
        double factor = (SkillSet)i switch
        {
            SkillSet.Stream => Math.Pow(acc,2.5),  // Misses affect the reported accuracy, not a second factor.
            SkillSet.Control => Math.Pow(acc,1.25)*miss,
            SkillSet.Slop => Math.Min(acc*miss*ComboPower(combo,.20,slopRelief,mass), 1.17*((1-longSlop)*Math.Pow(acc,.75)*(1-.9*(1-miss))*ComboPower(combo,.55,slopRelief,mass)
                +longSlop*Math.Pow(acc,.70)*(1-.9*.73*(1-miss))*ComboPower(Math.Min(1,combo/.35),.55,slopRelief,mass))),
            SkillSet.NmJump => acc*miss*ComboPower(combo,.20,nmRelief,mass)*(mass>0?1+bpmBonus/mass:1),
            SkillSet.Tech => 1.25*Math.Pow(acc,1.25)*miss*Math.Pow(combo,.40),
            _ => acc*miss
        };
        return factor * (mass>0 ? 1 + readingBonus[i]/mass : 1);
    }

    internal static double Combo(ScoreInfo s,int prefix,bool classic)
    {
        long heads=(long)s.Great+s.Ok+s.Meh+s.Miss;
        if (heads < 8 || heads != prefix || s.MaxCombo <= 0) return 1;
        long denom=heads+s.LargeTickHit+s.LargeTickMiss+(classic ? 0 : s.SliderTailHit);
        return denom<s.MaxCombo ? 1 : (double)s.MaxCombo/denom;
    }
}
