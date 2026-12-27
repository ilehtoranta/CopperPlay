namespace CopperPlay;

// Local to the original fork, other held inputs, and capture geometry.
// The uncertain interval between the observations is intentionally open.
public sealed record GapBoundary(int Anchor,int Color,int CueField,int DisplayLag,
    int LargestLossGap,int SmallestClearGap)
{
    public bool? Predict(int anchor,int color,int field,int minimumGap)
    {
        if(anchor!=Anchor || color!=Color || field!=CueField+DisplayLag || minimumGap<0) return null;
        if(minimumGap<=LargestLossGap) return true;
        return minimumGap>=SmallestClearGap ? false : null;
    }
}

public sealed record PulseBoundary(string Control,int ShortDuration,int LongDuration,int LastStart,
    int ShortLastLoss,int LongLastLoss)
{
    // Interpolate only where both bracketing experiments agree. Do not
    // extrapolate to new controls, longer holds or untested start fields.
    public bool? Predict(string control,int duration,int start)
    {
        if(control!=Control || duration<ShortDuration || duration>LongDuration ||
            start<1 || start>LastStart) return null;
        if(duration==ShortDuration) return start<=ShortLastLoss;
        if(duration==LongDuration) return start<=LongLastLoss;
        if(start<=ShortLastLoss) return true;
        return start>LongLastLoss ? false : null;
    }
}

public sealed record BoundaryStudy(int TrainingTrials,int ValidationTrials,int PulsePredictions,
    int PulseErrors,int? ObservedPoseLag,PulseBoundary? Pulse,GapBoundary? Gap)
{
    public MotionStudy? Motion {get;init;}
}

public static partial class ObjectAttribution
{
    sealed record BoundarySweep(int Duration,int LastLoss,(ImpactProbe Probe,int Loss,int? Cue)[] Arms);
    sealed record BoundaryFit(PulseBoundary Pulse,int? Lag,GapBoundary? Gap,ImpactProbe Reference)
    {
        internal MotionStudy? Motion {get;init;}
    }

    // The first observable split relative to the sound is measurable
    // even when a hidden spatial boundary cannot be identified. Multiple
    // components can agree on timing without establishing object identity.
    static int? PoseLag(BoundarySweep sweep)
    {
        var a=sweep.Arms[sweep.LastLoss-1];
        var b=sweep.Arms[sweep.LastLoss];
        var paths=a.Probe.Passages(b.Probe,a.Loss,a.Cue);
        if(paths.Length==0 || paths.Any(p=>p.FirstPoseDifference<p.FromField+2 ||
            p.FirstPoseDifference>=a.Loss || p.FirstPoseDifference!=paths[0].FirstPoseDifference))
            return null;
        return paths[0].FirstPoseDifference-a.Cue;
    }

    // Align every trial to the SAME clock, including ones with no sound.
    // Never choose a different observation field based on its outcome.
    // Censor the trial at the first gauge change. No post-loss pose can vote.
    static ImpactPass? Approach(ImpactProbe probe,ImpactProbe reference,int field,int cue)
    {
        var paths=probe.Passages(reference,field,cue);
        if(paths is not [var path] || path.LosingTouch!=0 || path.ClearTouch!=0 ||
           path.LosingGap<=1 || path.ClearGap<=1 ||
           path.FirstPoseDifference!=0 && path.FirstPoseDifference<path.FromField+2) return null;
        return path;
    }

    static BoundaryFit FitBoundary(string control,List<BoundarySweep> training,int cue,int onset)
    {
        var a=training[0];var b=training[1];
        var pulse=new PulseBoundary(control,a.Duration,b.Duration,a.Arms.Length,a.LastLoss,b.LastLoss);
        var reference=a.Arms[a.LastLoss].Probe;
        int? lag=PoseLag(a);
        if(lag!=PoseLag(b)) lag=null;
        BoundaryFit result=new(pulse,lag,null,reference);
        if(lag==null) return result;
        // A split already visible before the cue needs no delay correction.
        int delay=Math.Max(0,lag.Value),field=cue+delay;
        if(field<onset)
            result=result with {Motion=FitMotion(training,reference,field,cue,Math.Min(3,onset-field))};
        int low=0,high=int.MaxValue;
        ImpactPass? first=null;
        foreach(var arm in training.SelectMany(s=>s.Arms))
        {
            if(arm.Loss!=0 && (field>=arm.Loss || arm.Cue!=cue)) return result;
            if(Approach(arm.Probe,reference,field,cue) is not {} p) return result;
            first??=p;
            if(p.Anchor!=first.Anchor || p.Color!=first.Color) return result;
            if(arm.Loss==0) high=Math.Min(high,p.LosingGap);
            else low=Math.Max(low,p.LosingGap);
        }
        if(first==null || high-low<2) return result;
        return result with {Gap=new(first.Anchor,first.Color,cue,delay,low,high)};
    }

    static BoundaryStudy VerifyBoundary(BoundaryFit fit,List<BoundarySweep> sweeps)
    {
        var pulse=fit.Pulse;
        int tested=0,predicted=0,errors=0;
        bool monotone=true;
        int? lag=fit.Lag;
        var gap=fit.Gap;
        int previous=pulse.ShortLastLoss;
        foreach(var sweep in sweeps.Skip(2))
        {
            if(sweep.LastLoss<previous || sweep.LastLoss>pulse.LongLastLoss) monotone=false;
            previous=sweep.LastLoss;
            if(PoseLag(sweep)!=lag) {lag=null;gap=null;}
            foreach(var (arm,i) in sweep.Arms.Select((arm,i)=>(arm,i)))
            {
                tested++;
                bool lost=arm.Loss!=0;
                if(pulse.Predict(pulse.Control,sweep.Duration,i+1) is {} expected)
                {
                    predicted++;
                    if(expected!=lost) errors++;
                }
                if(gap==null) continue;
                int field=gap.CueField+gap.DisplayLag;
                if(lost && (field>=arm.Loss || arm.Cue!=gap.CueField) ||
                   Approach(arm.Probe,fit.Reference,field,gap.CueField) is not {} p ||
                   gap.Predict(p.Anchor,p.Color,field,p.LosingGap)!=lost) gap=null;
            }
        }
        return new(sweeps[0].Arms.Length+sweeps[1].Arms.Length,tested,predicted,errors,lag,
            monotone && errors==0 ? pulse : null,gap)
        {
            Motion=fit.Motion is {} motion ? VerifyMotion(motion,sweeps,fit.Reference,lag!=null) : null
        };
    }
}
