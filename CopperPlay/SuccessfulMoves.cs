namespace CopperPlay;

// The caller supplies verified observations BEFORE successful actions. Only
// propose short holds from similar places. Never restore a donor state.
public sealed record MotorExample(CourseFrame View, InputSegment Input);
public sealed record RolloutOption(int Source,InputSegment[] Plan);
public sealed record RolloutResult(int Option,string Anchor,bool Unsafe,int? Region,double Error);

public sealed class SuccessfulMoves
{
    readonly string scope;
    readonly byte[][] features;
    readonly InputSegment[] actions;
    public const int Stride=8, Horizon=6;
    public SuccessfulMoves(string scope,IReadOnlyList<MotorExample> examples,IReadOnlySet<string> controls)
    {
        if(!GameMemoryScope.Valid(scope) || examples.Count is <6 or >4096)
            throw new ArgumentException("Expected a bounded scoped demonstration.");
        this.scope=scope;
        features=examples.Select(e=>PlaceIndex.Describe(e.View)).ToArray();
        actions=examples.Select(e=>e.Input).Select(a=>
        {
            if(!InputMacro.Valid([a],controls,1,120) || a.X!=0 || a.Y!=0)
                throw new ArgumentException("Expected allowed digital holds.");
            return a with {Held=[..a.Held]};
        }).ToArray();
    }

    public RolloutOption[] Propose(string key,CourseFrame current,int iteration)
    {
        if(scope!=key || iteration<0) throw new ArgumentException();
        var view=PlaceIndex.Describe(current);
        var candidates=Enumerable.Range(0,features.Length)
            .Select(i=>(Index:i,Cost:PlaceIndex.Distance(view,features[i])))
            .OrderBy(p=>p.Cost).Take(16).ToArray();
        var result=new List<RolloutOption>();
        foreach(var entry in candidates.Skip(iteration%4).Concat(candidates))
        {
            int j=entry.Index, end=actions[j].Fields;
            List<InputSegment> plan=[];
            for(int t=0;t<Horizon*Stride;t+=Stride)
            {
                while(t+Stride/2>=end && j+1<actions.Length) end+=actions[++j].Fields;
                plan.Add(new([..actions[j].Held],Stride,0,0));
            }
            if(end<Horizon*Stride-Stride/2 || result.Any(r=>r.Plan.Zip(plan).All(
                    p=>p.First.Held.SequenceEqual(p.Second.Held)))) continue;
            result.Add(new(entry.Index,plan.ToArray()));
            if(result.Count==2) break;
        }
        // Keep an independent comparison even for a homogeneous demonstration.
        if(result.Count<2)
        {
            var hold=actions.FirstOrDefault(a=>result.Count==0 || !a.Held.SequenceEqual(result[0].Plan[0].Held));
            if(hold!=null) result.Add(new(-1,Enumerable.Range(0,Horizon)
                .Select(_=>new InputSegment([..hold.Held],Stride,0,0)).ToArray()));
        }
        if(result.Count!=2) throw new InvalidOperationException("Need two distinct alternatives.");
        return result.ToArray();
    }

    internal InputSegment[] Extend(RolloutOption seed,int windows,Random rng,int variant)
    {
        var plan=new List<InputSegment>();
        if(variant<2) plan.AddRange(seed.Plan);
        int j=Math.Max(seed.Source,0),elapsed=0;
        while(j+1<actions.Length && elapsed+actions[j].Fields<=plan.Count*Stride)
            elapsed+=actions[j++].Fields;
        while(plan.Count<windows*Horizon)
        {
            if(variant>=2)
            {
                j=rng.Next(actions.Length);
                int repeat=rng.Next(1,5);
                while(repeat-->0 && plan.Count<windows*Horizon)
                    plan.Add(new([..actions[j].Held],Stride,0,0));
            }
            else
            {
                while(j+1<actions.Length && elapsed+actions[j].Fields<=plan.Count*Stride+Stride/2)
                    elapsed+=actions[j++].Fields;
                plan.Add(new([..actions[j].Held],Stride,0,0));
            }
        }
        return plan.ToArray();
    }

    public static int Select(string anchor,RolloutResult[] results,int? preference=null)
    {
        if(!GameMemoryScope.Valid(anchor) || results.Length!=2 ||
           results.Where((r,i)=>r.Option!=i || r.Anchor!=anchor || !double.IsFinite(r.Error) ||
                             r.Error<0 || r.Region<0).Any()) throw new ArgumentException("Invalid branch evidence.");
        var safe=results.Where(r=>!r.Unsafe).ToArray();
        if(safe.Length==0) return -1;
        if(preference.HasValue && safe.Any(r=>r.Option==preference.Value)) return preference.Value;
        return safe.OrderByDescending(r=>r.Region).ThenBy(r=>r.Error).First().Option;
    }
}
