using System.Linq;
using System.IO;
using System.Collections.Generic;
using System;
namespace Morasooma.Pp.Beta;

internal static class PatternDiscount
{
    internal static double[] Compute(Vector2d[] p, double[] time, bool[] afterBreak, double[]? beatLength = null,double rawRate=1)
    {
        var factors = new double[time.Length];
        Array.Fill(factors, 1);
        for (int i = 0; i + 5 < p.Length; i++)
            if (Matches(p, time, afterBreak, i, 5))
                for (int j = i + 1; j <= i + 5; j++) factors[j] = .66;
        for (int i = 0; i + 3 < p.Length; i++)
        {
            double factor=TriangleFactor(p,time,afterBreak,i,beatLength,rawRate);
            if(factor==1) continue;
            for (int j = i + 1; j <= i + 3; j++)
                if (factors[j] == 1) factors[j] = factor;
        }
        return factors;
    }
    private static double Angle(Vector2d a, Vector2d b, Vector2d c)
    {
        var u = a-b; var v = c-b;
        return Math.Atan2(Math.Abs(u.X*v.Y-u.Y*v.X),Vector2d.Dot(u,v))*180/Math.PI;
    }

    private static double TriangleFactor(Vector2d[] p,double[] time,bool[] breaks,int k,double[]? beats,double rawRate)
    {
        Span<double> gaps=stackalloc double[3];
        for(int i=0;i<3;i++)
        {
            gaps[i]=time[k+i+1]-time[k+i];
            if(breaks[k+i+1] || !(gaps[i]>=.035 && gaps[i]<=.45)) return 1;
        }
        gaps.Sort();
        if(gaps[2]>gaps[0]*1.65) return 1;
        var a=(p[k]+p[k+3])*.5; var b=p[k+1]; var c=p[k+2];
        Span<double> edges=stackalloc double[3]{D2(a,b),D2(b,c),D2(c,a)};
        edges.Sort();
        if(!(edges[0]>=.5625 && edges[2]<=6.25*edges[0] && D2(p[k],p[k+3])<=.04*edges[0])) return 1;
        if(!(Math.Abs(Side(a,b,c))>=.035*edges[2])) return 1;
        double x=Angle(b,a,c), y=Angle(a,b,c), z=Angle(a,c,b);
        double angle=Math.Max(x,Math.Max(y,z));
        if(Math.Min(x,Math.Min(y,z))<5 || angle>=165) return 1;
        if(angle<100)
        {
            // Minor fade near the cutoff: prevent a tiny movement from creating a rating cliff.
            return .495 + .505*RuleProfile.Smooth(angle,97,100);
        }

        if (beats==null || k+3>=beats.Length) return 1;
        Span<double> bpms=stackalloc double[3];
        for(int i=0;i<3;i++)
        {
            var beat=beats[k+i+1];
            if(!(beat>0) || !double.IsFinite(beat)) return 1;
            bpms[i]=60000*rawRate/beat;
        }
        bpms.Sort();
        double effectiveBpm=Math.Min(bpms[1],30*rawRate/gaps[1]);
        double tempo=RuleProfile.Smooth(effectiveBpm,180,360);
        double spacing=RuleProfile.Smooth(Math.Sqrt(edges[1]),1.2,3.8);
        double angleWeight=RuleProfile.Smooth(angle,100,108)*(1-RuleProfile.Smooth(angle,157,165));
        return 1 + .12*tempo*spacing*angleWeight;
    }

    private static double D2(Vector2d a, Vector2d b) => Vector2d.Dot(b - a, b - a);
    private static double Side(Vector2d a, Vector2d b, Vector2d c) => (b.X-a.X)*(c.Y-a.Y)-(b.Y-a.Y)*(c.X-a.X);
    private static bool Cross(double a, double b, double c) => (a > c && b < -c) || (b > c && a < -c);
    private static bool Matches(Vector2d[] p, double[] time, bool[] breaks, int first, int edges)
    {
        double shortest = double.PositiveInfinity, longest = 0, fastest = double.PositiveInfinity, slowest = 0;
        for (int j = first; j < first + edges; j++)
        {
            double gap = time[j + 1] - time[j], len2 = D2(p[j],p[j + 1]);
            if (breaks[j+1] || !(gap >= .035 && gap <= .45 && len2 >= .5625 && double.IsFinite(len2))) return false;
            shortest=Math.Min(shortest,len2); longest=Math.Max(longest,len2);
            fastest=Math.Min(fastest,gap); slowest=Math.Max(slowest,gap);
        }
        if (longest > 2.56*shortest || slowest > 1.65*fastest || !(D2(p[first],p[first+edges]) <= .0625*shortest)) return false;
        int sign=0;
        for (int i=0;i<edges;i++)
        {
            var turn=Side(p[first+i],p[first+(i+1)%edges],p[first+(i+2)%edges]);
            if (!(Math.Abs(turn)>=.25*shortest)) return false;
            if (i==0) sign=Math.Sign(turn); else if (sign!=Math.Sign(turn)) return false;
        }
        if(edges==3) return true;
        int intersections=0; double limit=.07*shortest;
        for(int i=0;i<edges;i++) for(int j=i+2;j<edges;j++)
        {
            if(i==0 && j==edges-1) continue;
            var a=p[first+i]; var b=p[first+(i+1)%edges]; var c=p[first+j]; var d=p[first+(j+1)%edges];
            if(Cross(Side(a,b,c),Side(a,b,d),limit) && Cross(Side(c,d,a),Side(c,d,b),limit)) intersections++;
        }
        return intersections>=4;
    }
}
