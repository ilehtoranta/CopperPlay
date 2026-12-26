using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace CopperPlay;

public sealed partial class EncounterMemory
{
    // The first two paths of an attribution trial are equal-duration holds
    // followed by release. Do not look at the crossed paths during calibration.
    public ContrastTransfer? BeginContrastTransfer(PlaceEffect target,int[] times,
        EncounterSample[] first,EncounterSample[] second)
    {
        if(!Valid(target) || !times.SequenceEqual(ObjectAttribution.ObservationFields(target.First.Fields)) ||
            first.Length!=times.Length || second.Length!=times.Length) return null;
        return ContrastTransfer.Start(target,times,first,second,StateSources(target));
    }
}

// A paired forecast of two later indicator readings. These sparse samples
// do not establish early-input causality and cannot create a ResponseState.
public sealed class ContrastTransfer
{
    readonly StateModels models;
    readonly InputSegment high,low;
    readonly int[] marks;
    readonly double[][] higher,lower;
    readonly double[] upperReadings,lowerReadings;
    public int Through=>marks[^3];
    public int Confirmation=>marks[^1];
    public int InitialRules {get;}
    public int RemainingRules=>models.Remaining;

    static bool ValidScene(EncounterSample sample,int size)=>sample is {Scene.Length:>0} &&
        sample.Scene.Length==size && sample.Scene.All(x=>double.IsFinite(x) && Math.Abs(x)<=4);

    internal static ContrastTransfer? Start(PlaceEffect target,int[] times,
        EncounterSample[] first,EncounterSample[] second,ResponseState[] sources)
    {
        if(first[0]?.Scene is not {Length:>0} initial) return null;
        int n=initial.Length;
        for(int i=0;i<times.Length-1;i++)
        {
            if(!ValidScene(first[i],n) || !ValidScene(second[i],n) ||
               first[i].Pace is not (>=0 and <=1) || second[i].Pace is not (>=0 and <=1)) return null;
            double gap=first[i].Pace!.Value-second[i].Pace!.Value;
            if(Math.Abs(gap)<.025) continue;
            // Do not move the forecast past an early, transient divergence.
            if(i<2 || times[i-1]<3 || !initial.AsSpan().SequenceEqual(second[0].Scene) ||
               first[i+1]?.Pace is not (>=0 and <=1) || second[i+1]?.Pace is not (>=0 and <=1) ||
               (first[i+1].Pace!.Value-second[i+1].Pace!.Value)*Math.Sign(gap)<.025) return null;
            return gap>0 ? new(target.First,target.Second,times[..(i+2)],first,second,sources)
                         : new(target.Second,target.First,times[..(i+2)],second,first,sources);
        }
        return null;
    }

    ContrastTransfer(InputSegment a,InputSegment b,int[] marks,EncounterSample[] upper,
        EncounterSample[] bottom,ResponseState[] sources)
    {
        high=a with {Held=[..a.Held]};
        low=b with {Held=[..b.Held]};
        this.marks=marks;
        int count=marks.Length-2;
        double[][] Pictures(EncounterSample[] path)=>path.Take(count).Select(s=>s.Scene.ToArray()).ToArray();
        double[] Readings(EncounterSample[] path)=>[path[count].Pace!.Value,path[count+1].Pace!.Value];
        higher=Pictures(upper);
        lower=Pictures(bottom);
        upperReadings=Readings(upper);
        lowerReadings=Readings(bottom);
        bool visual=higher.Zip(lower).Any(p=>!p.First.AsSpan().SequenceEqual(p.Second));
        models=new(visual);
        int held=Math.Min(a.Fields,Through);
        string Reference(char c)=>new string(c,held).PadRight(Through,'-');
        models.Add(new(Reference('1'),visual ? 1 : .5,false,Frames(upper)));
        models.Add(new(Reference('0'),visual ? 0 : .5,true,Frames(bottom)));
        models.Calibrate(sources);
        InitialRules=models.Remaining;
    }

    byte[][] Frames(EncounterSample[] path)=>path.Take(marks.Length-2)
        .Select(p=>SHA256.HashData(MemoryMarshal.AsBytes(p.Scene.AsSpan()))).ToArray();

    // A neutral span advances time without being evidence for either hold.
    string? Code(InputSegment[] plan)
    {
        char[] result=new char[Through];
        int i=0;
        foreach(var part in plan)
        {
            if(part is not {Fields:>0,Held:not null} || !DemonstrationPolicy.Movable(part)) return null;
            char c=part.Held.Length==0 ? '-' : DemonstrationPolicy.Same(part,high) ? '1' :
                DemonstrationPolicy.Same(part,low) ? '0' : '?';
            if(c=='?') return null;
            int n=Math.Min(Through-i,part.Fields);
            Array.Fill(result,c,i,n);
            i+=n;
            if(i==Through) return result.All(v=>v=='-') ? null : new(result);
        }
        return null;
    }

    (string Code,double Motion,bool Extrapolated)? Read(InputSegment[] plan,int[] times,EncounterSample[] path)
    {
        int count=marks.Length-2;
        if(models.Inconsistent || times.Length<count || path.Length<count ||
           !times.AsSpan(0,count).SequenceEqual(marks.AsSpan(0,count)) ||
           Code(plan) is not {} code) return null;
        // Project the observed changes onto the difference between the
        // two reference velocities. Unrelated motion perpendicular to
        // that difference must not pull the answer towards the midpoint.
        double along=0,energy=0,recentAlong=0,recentEnergy=0;
        for(int i=0;i<count;i++)
        {
            if(!ValidScene(path[i],higher[i].Length)) return null;
            var scene=path[i].Scene;
            if(i==0)
            {
                if(!scene.AsSpan().SequenceEqual(higher[0])) return null;
                continue;
            }
            int span=marks[i]-marks[i-1];
            double dot=0,power=0;
            for(int j=0;j<scene.Length;j++)
            {
                double baseline=lower[i][j]-lower[i-1][j];
                double axis=higher[i][j]-higher[i-1][j]-baseline;
                dot+=(scene[j]-path[i-1].Scene[j]-baseline)*axis;
                power+=axis*axis;
            }
            // Integrate squared velocity over elapsed fields. Keep the
            // full prefix and a decaying estimate for late changes.
            double decay=Math.Pow(.75,span);
            along+=dot/span;
            energy+=power/span;
            recentAlong=decay*recentAlong+dot/span;
            recentEnergy=decay*recentEnergy+power/span;
        }
        if(energy==0) return (code,.5,false);
        double full=Math.Clamp(along/energy,0,1);
        double recent=recentEnergy>0 ? Math.Clamp(recentAlong/recentEnergy,0,1) : full;
        bool extrapolated=along<0 || along>energy || recentAlong<0 || recentAlong>recentEnergy;
        return (code,(full+recent)/2,extrapolated);
    }

    public bool? PredictLower(InputSegment[] plan,int[] times,EncounterSample[] path)=>
        Read(plan,times,path) is {} p ? models.Decide(p.Code,p.Motion,p.Extrapolated).PredictedLower : null;

    public StateAverage? LocalAverage(InputSegment[] plan,int[] times,EncounterSample[] path)=>
        Read(plan,times,path) is {} p ? models.Fit(p.Code,p.Motion).Average : null;

    public StateProjection[] Project(InputSegment[] plan,int[] times,EncounterSample[] path)=>
        models.Remaining>0 && Read(plan,times,path) is {} p ? models.Projections(p.Code,p.Motion,p.Extrapolated) : [];

    public StateTrial Observe(InputSegment[] plan,int[] times,EncounterSample[] path)
    {
        if(times.Length<marks.Length || path.Length<marks.Length ||
           !times.AsSpan(0,marks.Length).SequenceEqual(marks) || Read(plan,times,path) is not {} p)
            return new("unknown");
        var forecast=models.Decide(p.Code,p.Motion,p.Extrapolated);
        bool Fits(double[] readings)
        {
            for(int i=0;i<2;i++)
            {
                var value=path[marks.Length-2+i]?.Pace;
                if(value is not (>=0 and <=1) || Math.Abs(value.Value-readings[i])>=.025) return false;
            }
            return true;
        }
        bool lower=Fits(lowerReadings);
        if(lower==Fits(upperReadings)) return new("unknown");
        var frames=Frames(path);
        if(models.Duplicate(p.Code,lower,frames) is {} status) return new(status);
        models.Add(new(p.Code,p.Motion,lower,frames));
        return forecast with {Status="measured",ActualLower=lower};
    }
}
