namespace CopperPlay;

// One instance per attempt. Timing error is independent of
// the extra time granted by the pace controller.
public sealed class RecoveryClock
{
    public int Offset {get; private set;}
    public RecoveryClock() { }
    public RecoveryClock(int offset)
    {
        if(offset is < -2*InputMacro.MaxDuration or > 2*InputMacro.MaxDuration)
            throw new InvalidDataException("Invalid correction clock.");
        Offset=offset;
    }
    public bool Observe(int expected,int actual)
    {
        if(expected is <1 or >InputMacro.MaxDuration || actual is <1 or >InputMacro.MaxDuration ||
           actual*2<expected || actual>2*expected || Math.Abs(Offset+actual-expected)>InputMacro.MaxDuration)
            return false;
        Offset+=actual-expected;
        return true;
    }

    // A shortened corrective pulse must not lengthen the next distinct
    // action. Complete the interval with the demonstrated baseline instead.
    public InputSegment? Complete(InputSegment baseline,InputSegment correction,InputSegment following)
    {
        if(Offset>=0 || !DemonstrationPolicy.Movable(baseline) ||
           !DemonstrationPolicy.Same(correction,following) || DemonstrationPolicy.Same(baseline,correction))
            return null;
        int fields=Math.Min(-Offset,InputMacro.MaxDuration);
        Offset+=fields;
        return baseline with {Fields=fields};
    }

    public int Align(int planned,int nominal,int actual,bool counterPulse)
    {
        if(Offset==0) return planned;
        // Match a corrective pulse to the actual exposure first. Repay
        // outstanding time gradually on subsequent unchanged holds.
        int bound=Math.Max(1,planned/2);
        int delta=counterPulse ? (int)Math.Round((double)planned*(actual-nominal)/nominal) : -Offset;
        int duration=Math.Clamp(planned+Math.Clamp(delta,-bound,bound),1,InputMacro.MaxDuration);
        Offset+=duration-planned;
        return duration;
    }
}

public static class ObjectiveRecovery
{
    // Use the nearest verified objective as a destination. Compare pairs of
    // changing observations within that section, scoring routes by remaining
    // duration to the objective. Never copy a click from another context.
    public static int? TowardGoal(PerformanceMemory route,DemonstrationPolicy policy,int next,
        byte[] previous,byte[] current)
    {
        if(!route.ValidChain() || next<=policy.Start+1 || next>=route.Steps.Length ||
           DemonstrationPolicy.Distance(previous,current)<.006) return null;
        int start=policy.Start,end=route.Steps.Length;
        foreach(var b in route.Earlier??[])
            if(b.End<=next) start=Math.Max(start,b.End);
            else {end=b.End;break;}
        double Pair(int k)=>DemonstrationPolicy.Distance(policy.Frames[k-1-policy.Start],current)+
            DemonstrationPolicy.Distance(policy.Frames[k-2-policy.Start],previous);
        if(next<start+2) return null;
        double limit=Math.Min(.135,.6*Pair(next));
        // Compare the demonstrated effect with the verified endpoint.
        // Penalize effects that move away from it without requiring that
        // every intermediate action monotonically approach the finish.
        var goal=policy.Frames[end-1-policy.Start];
        double distance=DemonstrationPolicy.Distance(current,goal);
        int remaining=0,best=-1;
        double score=double.PositiveInfinity;
        var candidates=new List<(int Index,double Cost,double Progress)>();
        for(int k=end-1;k>=start+2;k--)
        {
            var action=route.Steps[k].Input;
            remaining+=action.Fields;
            if(!DemonstrationPolicy.Movable(action) || k==next) continue;
            double error=Pair(k);
            if(error>=limit || DemonstrationPolicy.Distance(policy.Frames[k-1-policy.Start],
                policy.Frames[k-2-policy.Start])<.006) continue;
            double after=DemonstrationPolicy.Distance(policy.Frames[k-policy.Start],goal);
            double progress=Math.Clamp(distance-after,-.1,.1);
            double cost=error+.025*remaining/(remaining+10.0*InputMacro.MaxDuration);
            score=Math.Min(score,cost);
            candidates.Add((k,cost,progress));
        }
        // An endpoint can resemble an unrelated scene. Only use it to
        // disambiguate controls with equally strong trajectory evidence.
        var tied=candidates.Where(c=>c.Cost<=score+.004).OrderByDescending(c=>c.Progress).ToArray();
        if(tied.Length==0) return null;
        best=tied[0].Index;
        foreach(var c in tied.Skip(1))
            if(!DemonstrationPolicy.Same(route.Steps[best].Input,route.Steps[c.Index].Input) &&
               tied[0].Progress-c.Progress<.03) return null;
        return best;
    }
}
