namespace CopperPlay;

// A delay is a search hint only. The caller must replay the prefix,
// resimulate every proposed edit and confirm the same objective.
public sealed record RouteDelay(PracticePoint Start,PracticePoint Target)
{
    public int Cost=>Target.Field-Start.Field;
}

public sealed class RouteAcceleration
{
    readonly string scope;
    public RouteDelay[] Delays {get;}

    public RouteAcceleration(string scope,IReadOnlyList<PracticePoint> path,int minimumCost)
    {
        if(!GameMemoryScope.Valid(scope) || minimumCost<=0 || path.Count is <2 or >512 ||
            path.Where((p,i)=>!GameMemoryScope.Valid(p.Anchor) || p.Field<0 ||
                i>0 && path[i-1].Field>=p.Field).Any()) throw new ArgumentException();
        this.scope=scope;
        var peak=path[0];
        List<RouteDelay> delays=[];
        foreach(var point in path.Skip(1))
        {
            if(point.Height<=peak.Height) continue;
            if(point.Field-peak.Field>=minimumCost) delays.Add(new(peak,point));
            peak=point;
        }
        Delays=delays.OrderByDescending(x=>x.Cost).ToArray();
    }

    public InputSegment[][] Cuts(string key,PracticePoint current,RouteDelay delay,
        InputSegment[] recorded,int length,IReadOnlySet<string> controls)
    {
        if(key!=scope || current!=delay.Start || !Delays.Contains(delay) ||
           length is <1 or >128 || recorded.Length>4096 ||
           recorded.Any(a=>!InputMacro.Valid([a],controls,1,120)) ||
           recorded.Sum(a=>a.Fields)!=delay.Cost) throw new ArgumentException();
        if(recorded.Length<=length) return [];
        int gap=recorded.Length-length;
        return new[]{0,length/2,length-1}.Distinct().Select(i=>recorded.Take(i)
            .Concat(recorded.Skip(i+gap)).Select(a=>a with {Held=[..a.Held]}).ToArray()).ToArray();
    }

    // The host runs each candidate from Start and certifies the target
    // using its own success and safety predicates. Replay a winner afresh.
    public (InputSegment[] Plan, PracticePoint End, int Saved)? Optimize(
        string key,RouteDelay delay,InputSegment[] recorded,int length,IReadOnlySet<string> controls,
        Func<PracticePoint,InputSegment[],(PracticePoint Start,PracticePoint End,bool Passed)> simulate)
    {
        foreach(var plan in Cuts(key,delay.Start,delay,recorded,length,controls)
            .OrderBy(p=>p.Sum(a=>a.Fields)))
        {
            InputSegment[] Copy()=>plan.Select(a=>a with {Held=[..a.Held]}).ToArray();
            var trial=simulate(delay.Start,Copy());
            if(!trial.Passed || trial.Start!=delay.Start ||
                (long)trial.End.Field-delay.Start.Field!=plan.Sum(a=>a.Fields)) continue;
            var replay=simulate(delay.Start,Copy());
            if(!replay.Passed || replay.Start!=trial.Start || replay.End!=trial.End) continue;
            if(Saving(key,delay,trial.Start,trial.End,replay.End.Anchor,true) is int saved)
                return (plan,trial.End,saved);
        }
        return null;
    }
    public int? Saving(string key,RouteDelay delay,PracticePoint start,PracticePoint finish,
        string replayAnchor,bool confirmed)
    {
        if(key!=scope || !Delays.Contains(delay) || delay.Start!=start ||
           !GameMemoryScope.Valid(replayAnchor) || finish.Anchor!=replayAnchor ||
           finish.Field<=start.Field) throw new ArgumentException();
        return confirmed && finish.Field<delay.Target.Field ? delay.Target.Field-finish.Field : null;
    }
}
