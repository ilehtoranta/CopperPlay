namespace CopperPlay;

/// <summary>Expand equally timed tactical suggestions with host-approved digital
/// combinations. Distances are based on the actual held-button trace, not
/// the number or formatting of segments. Pointer macros are not synthesized.</summary>
public static class MacroDiversity
{
    private static InputSegment[] Copy(InputSegment[] p)=>p.Select(x=>x with{Held=x.Held.Order(StringComparer.Ordinal).ToArray()}).ToArray();
    private static int TraceLength(InputSegment[] plan)
    {
        if(plan==null||plan.Length is <1 or >8||plan.Any(p=>p==null||p.Fields is <1 or >120||p.Held==null||p.Held.Length>8||p.X!=0||p.Y!=0||p.Held.Distinct().Count()!=p.Held.Length))
            throw new InvalidDataException("Expected a bounded digital macro.");
        return plan.Sum(p=>p.Fields);
    }
    public static double Distance(InputSegment[] a,InputSegment[] b)
    {
        int length=TraceLength(a);
        if(length!=TraceLength(b))throw new InvalidDataException("Expected equal elapsed fields.");
        int i=0,j=0,left=a[0].Fields,right=b[0].Fields;double difference=0;
        while(i<a.Length&&j<b.Length)
        {
            int overlap=Math.Min(left,right), common=a[i].Held.Intersect(b[j].Held,StringComparer.Ordinal).Count();
            int union=a[i].Held.Length+b[j].Held.Length-common;
            if(union>0)difference+=overlap*(1-common/(double)union);
            left-=overlap;right-=overlap;
            if(left==0&&++i<a.Length)left=a[i].Fields;
            if(right==0&&++j<b.Length)right=b[j].Fields;
        }
        return difference/length;
    }
    // Recent failures are hints only. Never let novelty override measured safety or
    // objective progress. Limit the generated menu and keep an explicit wait control.
    public static InputSegment[][] Create(IReadOnlySet<string> controls,string[][] legal,
        InputSegment[][] suggestions,InputSegment[][] recentFailures,int horizon,int count)
    {
        if(controls==null||legal==null||legal.Length is <1 or >32||horizon is <4 or >120||count is <2 or >8||
            suggestions==null||suggestions.Length>8||recentFailures==null||recentFailures.Length>16)
            throw new InvalidDataException("Invalid macro diversity bounds.");
        bool Valid(InputSegment[] p)=>InputMacro.Valid(p,controls,8,horizon)&&p.Sum(x=>x.Fields)==horizon&&p.All(x=>x.X==0&&x.Y==0);
        if(legal.Any(m=>m==null||!Valid([new(m,horizon,0,0)]))||suggestions.Any(p=>!Valid(p))||recentFailures.Any(p=>!Valid(p)))
            throw new InvalidDataException("Invalid action combination or duration.");
        var approved=legal.Append([]).Select(m=>m.Order(StringComparer.Ordinal).ToArray())
            .DistinctBy(m=>string.Join("\0",m),StringComparer.Ordinal).ToArray();
        bool Allowed(InputSegment p)=>approved.Any(m=>m.SequenceEqual(p.Held.Order(StringComparer.Ordinal)));
        if(suggestions.Concat(recentFailures).SelectMany(p=>p).Any(p=>!Allowed(p)))throw new InvalidDataException("Unapproved simultaneous inputs.");
        var wait=new InputSegment[]{new([],horizon,0,0)};
        List<InputSegment[]> selected=[wait];
        List<InputSegment[]> pool=[];
        void Add(InputSegment[] p)
        {
            if(Valid(p)&&!pool.Any(q=>Distance(p,q)==0)&&Distance(p,wait)>0)pool.Add(Copy(p));
        }
        foreach(var p in suggestions)Add(p);
        foreach(var a in approved)
        {
            Add([new(a,horizon,0,0)]);
            foreach(var b in approved.Where(b=>!a.SequenceEqual(b)))
            {
                Add([new(a,horizon/2,0,0),new(b,horizon-horizon/2,0,0)]);
            }
        }
        // Keep one model-proposed plan if it differs substantially from the neutral
        // baseline and failed actions. Other slots maximize prefix/timing diversity.
        double FailureDistance(InputSegment[] p)=>recentFailures.Length==0?1:recentFailures.Min(f=>Distance(p,f));
        double Diversity(InputSegment[] p)=>selected.Min(q=>Distance(p,q));
        var seed=pool.Take(suggestions.Length).Where(p=>suggestions.Any(s=>Distance(p,s)==0))
            .OrderByDescending(FailureDistance).ThenByDescending(Diversity).FirstOrDefault();
        if(seed!=null&&FailureDistance(seed)>=.25){selected.Add(seed);pool.Remove(seed);}
        while(selected.Count<count&&pool.Count>0)
        {
            var next=pool.OrderByDescending(p=>Math.Min(Diversity(p),FailureDistance(p)))
                .ThenByDescending(FailureDistance).ThenByDescending(Diversity).First();
            selected.Add(next);pool.Remove(next);
        }
        // Non-neutral candidates first only for original positional compatibility;
        // actual ranking uses evidence and novelty, not the ID order.
        return selected.Skip(1).Append(wait).Select(Copy).ToArray();
    }
}

public sealed record HorizonEvidence(StrategicRisk EarlyRisk,StrategicRisk LateRisk,int EarlyProgress,int LateProgress,bool LateMilestone,string Observation)
{
    public StrategicTrial Assess(int id,int revision,PlanningBoundary start,int fields,string endState)
    {
        if(!Enum.IsDefined(EarlyRisk)||!Enum.IsDefined(LateRisk)||EarlyProgress is <-2 or >2||LateProgress is <-2 or >2)
            throw new InvalidDataException("Invalid horizon evidence.");
        var risk=EarlyRisk==StrategicRisk.Loss||LateRisk==StrategicRisk.Loss?StrategicRisk.Loss:
            EarlyRisk==StrategicRisk.Unknown||LateRisk==StrategicRisk.Unknown?StrategicRisk.Unknown:StrategicRisk.Safe;
        // A brief improvement followed by regression is not durable progress.
        // A setup step followed by an advance is valid evidence at the endpoint.
        return new(id,revision,start,fields,endState,risk,LateMilestone&&risk==StrategicRisk.Safe,LateProgress,Observation);
    }
}
