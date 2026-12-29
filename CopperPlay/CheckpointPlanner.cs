namespace CopperPlay;

// Place and facts are observations, never simulator identities. Facts describe
// current inventory, equipment, switches etc. They are replaced on each edge.
public sealed record CheckpointView(string Place,string[] Facts);
public sealed record CheckpointGoal(string Name,string? Place,string[] Requires);
public sealed record CheckpointMove(string Target,string[] Requires,InputSegment[] Inputs);
public sealed record CheckpointNode(int Id,string Picture,CheckpointView View,int Stage,int Depth);

// One picture per segment. Null means unsafe, unrecognized or still moving.
public sealed record CheckpointTrace(string Origin,string[] Pictures,CheckpointView? BeforeTail,CheckpointView? AfterTail);
public sealed record CheckpointAttempt(int Parent,CheckpointMove Move,CheckpointTrace Trial,CheckpointTrace? Replay);
public sealed record CheckpointArchive(int Version,string Scope,CheckpointView Start,string Picture,
    CheckpointGoal[] Goals,int Tail,CheckpointAttempt[] Attempts);

public static class CheckpointTiming
{
    // Interleave shorter and longer holds. The final observation tail is fixed.
    public static IEnumerable<CheckpointMove> Sweep(CheckpointMove seed,int segment,int radius,int stride=1)
    {
        if(segment<0 || segment>=seed.Inputs.Length-1 || radius is <0 or >InputMacro.MaxDuration ||
            stride is <1 or >InputMacro.MaxDuration) throw new ArgumentOutOfRangeException();
        int original=seed.Inputs[segment].Fields;
        if(original is <1 or >InputMacro.MaxDuration) throw new ArgumentException(nameof(seed));
        for(int d=0;d<=radius;d+=stride)
        foreach(int length in d==0 ? new[]{original} : new[]{original-d,original+d})
        {
            if(length is <1 or >InputMacro.MaxDuration) continue;
            var inputs=TransitionPlans.Copy(seed.Inputs);
            inputs[segment]=inputs[segment] with {Fields=length};
            yield return seed with {Requires=[..seed.Requires],Inputs=inputs};
        }
    }
}

/// <summary>Single-owner search over disposable simulations. Each accepted node
/// is an exact prefix. The caller owns restoration, recognition and persistence.</summary>
public sealed class CheckpointPlanner
{
    readonly string scope;
    readonly HashSet<string> controls;
    readonly CheckpointGoal[] goals;
    readonly int tail;
    readonly List<CheckpointAttempt> attempts=[];
    readonly Dictionary<int,CheckpointNode> nodes=[];
    readonly Dictionary<int,HashSet<string>> tried=[];
    readonly Dictionary<(string View,string Target),int> failures=[];
    readonly Dictionary<string,int> visits=[];
    public int Simulations { get; private set; }
    public int Fields { get; private set; }
    public int? Solution { get; private set; }
    public int Count=>attempts.Count;
    public IEnumerable<CheckpointNode> Map=>nodes.Values.Select(Copy);

    public CheckpointPlanner(string scope,IEnumerable<string> controls,CheckpointView start,
        string picture,CheckpointGoal[] goals,int tail)
    {
        if(!GameMemoryScope.Valid(scope) || !Label(picture) || tail is <1 or >InputMacro.MaxDuration ||
            goals is not {Length:>0} || goals.Any(g=>g==null || !Label(g.Name) ||
                g.Place!=null && !Label(g.Place) || !Valid(g.Requires) ||
                g.Place==null && g.Requires.Length==0) ||
            goals.Select(g=>g.Name).Distinct().Count()!=goals.Length) throw new ArgumentException();
        this.scope=scope;
        this.controls=new(controls,StringComparer.Ordinal);
        if(this.controls.Any(c=>!Label(c))) throw new ArgumentException(nameof(controls));
        this.goals=Copy(goals);
        this.tail=tail;
        Add(0,picture,Normalize(start),0,0);
    }

    static bool Label(string? s)=>!string.IsNullOrWhiteSpace(s);
    static bool Valid(string[]? names)=>names!=null && names.All(Label) && names.Distinct().Count()==names.Length;
    static CheckpointView Normalize(CheckpointView view)=>
        view==null || !Label(view.Place) || !Valid(view.Facts) ? throw new ArgumentException(nameof(view)) :
        view with {Facts=view.Facts.Order(StringComparer.Ordinal).ToArray()};
    static CheckpointNode Copy(CheckpointNode n)=>n with {View=Normalize(n.View)};
    static CheckpointGoal[] Copy(CheckpointGoal[] goals)=>goals.Select(g=>g with {Requires=[..g.Requires]}).ToArray();
    static CheckpointMove Copy(CheckpointMove m)=>m with {Requires=[..m.Requires],Inputs=TransitionPlans.Copy(m.Inputs)};
    static CheckpointTrace Copy(CheckpointTrace t)=>t with {Pictures=[..t.Pictures],
        BeforeTail=t.BeforeTail==null ? null : Normalize(t.BeforeTail),
        AfterTail=t.AfterTail==null ? null : Normalize(t.AfterTail)};
    static string Encode(string s)=>s.Length+":"+s;
    static string Key(CheckpointView view)=>Encode(view.Place)+string.Concat(view.Facts.Select(Encode));

    // Canonicalize held sets and segment splits, preserving one-shot motion.
    // The target or model's description cannot turn a repeated input into a new one.
    internal static string Key(InputSegment[] plan)
    {
        var result=new System.Text.StringBuilder();
        string? last=null;
        int fields=0;
        foreach(var part in plan)
        {
            string held=string.Concat(part.Held.Order(StringComparer.Ordinal).Select(Encode));
            if(held!=last || part.X!=0 || part.Y!=0)
            {
                result.Append(fields).Append('/').Append(part.X).Append('/').Append(part.Y).Append('/').Append(Encode(held));
                last=held;
                fields=0;
            }
            fields+=part.Fields;
        }
        return result.Append(fields).ToString();
    }

    void Add(int id,string picture,CheckpointView view,int stage,int depth)
    {
        while(stage<goals.Length && (goals[stage].Place==null || goals[stage].Place==view.Place)
            && !goals[stage].Requires.Except(view.Facts).Any()) stage++;
        nodes.Add(id,new(id,picture,view,stage,depth));
        tried.Add(id,[]);
        if(stage==goals.Length) Solution=id;
    }

    bool Legal(CheckpointNode n,CheckpointMove m)=>m!=null && Label(m.Target) && Valid(m.Requires) &&
        !m.Requires.Except(n.View.Facts).Any() &&
        InputMacro.Valid(m.Inputs,controls,InputMacro.MaxSegments,int.MaxValue) && m.Inputs.Length>=2 &&
        m.Inputs[^1] is {Held.Length:0,X:0,Y:0} && m.Inputs[^1].Fields>=tail;

    // At a familiar place offer interactions that worked with this inventory.
    // The host can incorporate these into its menu. An alias still needs a trial.
    public IEnumerable<CheckpointMove> Suggestions(int id)
    {
        var here=nodes[id];
        var used=new HashSet<string>(tried[id]);
        foreach(var edge in attempts)
        {
            if(edge.Replay==null || Key(nodes[edge.Parent].View)!=Key(here.View) ||
                !used.Add(Key(edge.Move.Inputs))) continue;
            yield return Copy(edge.Move);
        }
    }

    // Reserve both runs before starting. Never cache an interrupted, mis-restored
    // or divergent run as a gameplay failure.
    public bool Step(EpisodeLimits limits,Func<CheckpointNode,IEnumerable<CheckpointMove>> propose,
        Func<int,InputSegment[],CheckpointTrace> simulate,CancellationToken cancel=default)
        =>Advance(limits,propose,simulate,null,null,cancel);

    // A projected destination is in the source viewport's coordinate system.
    // It may change ordering, never eligibility, evidence or goal acceptance.
    public bool StepWithCoverage(EpisodeLimits limits,Func<CheckpointNode,IEnumerable<CheckpointMove>> propose,
        Func<int,InputSegment[],CheckpointTrace> simulate,WorldCoverage coverage,
        Func<CheckpointNode,CheckpointMove,PixelPoint?>? destination=null,CancellationToken cancel=default)
    {
        if(coverage.Scope!=scope) throw new ArgumentException("Wrong coverage scope.");
        return Advance(limits,propose,simulate,coverage,destination,cancel);
    }

    // The host may use the selected mode to offer specialized candidates.
    // Missing or exhausted menus fall back to ordinary proposals. Only
    // replay-verified new views or goal advances count as productive.
    public bool StepAdaptive(EpisodeLimits limits,
        Func<CheckpointNode,ExplorationMode,IEnumerable<CheckpointMove>> propose,
        Func<int,InputSegment[],CheckpointTrace> simulate,AdaptiveExploration policy,
        WorldCoverage? coverage=null,Func<CheckpointNode,CheckpointMove,PixelPoint?>? destination=null,
        CancellationToken cancel=default)
    {
        if(policy.Scope!=scope || coverage!=null && (coverage.Scope!=scope ||
            coverage.Width!=policy.Width || coverage.Height!=policy.Height))
            throw new ArgumentException("Mismatched exploration scope or scene.");
        var mode=policy.Mode;
        if(Advance(limits,n=>propose(n,mode),simulate,
            mode==ExplorationMode.Spatial ? coverage : null,destination,cancel,policy,mode)) return true;
        return mode!=ExplorationMode.Fallback && Advance(limits,n=>propose(n,ExplorationMode.Fallback),
            simulate,null,null,cancel,policy);
    }

    bool Advance(EpisodeLimits limits,Func<CheckpointNode,IEnumerable<CheckpointMove>> propose,
        Func<int,InputSegment[],CheckpointTrace> simulate,WorldCoverage? coverage,
        Func<CheckpointNode,CheckpointMove,PixelPoint?>? destination,CancellationToken cancel,
        AdaptiveExploration? policy=null,ExplorationMode mode=ExplorationMode.Fallback)
    {
        cancel.ThrowIfCancellationRequested();
        if(Solution!=null || attempts.Count+1>=limits.Nodes || limits.Transitions<2 ||
            Simulations>limits.Transitions-2 || Fields>=limits.Fields) return false;
        // Periodic exploration gives earlier forks a chance even after a milestone.
        bool explore=Count%5==4;
        int Pressure(CheckpointNode n)=>coverage?.VisitCount(n)??1;
        // A puzzle may present the same inventory or switch configuration
        // at many places. Share restart pressure without merging the nodes.
        static string Facts(CheckpointNode n)=>string.Concat(n.View.Facts.Select(Encode));
        var stateTrials=mode==ExplorationMode.State
            ? nodes.Values.GroupBy(Facts).ToDictionary(g=>g.Key,g=>g.Sum(n=>tried[n.Id].Count))
            : null;
        foreach(var n in nodes.Values.Where(n=>n.Depth<limits.Depth)
            .OrderByDescending(n=>explore ? 0 : n.Stage)
            .ThenBy(n=>stateTrials==null ? 0 : stateTrials[Facts(n)])
            .ThenBy(n=>explore ? Pressure(n) : 0)
            .ThenBy(n=>visits.GetValueOrDefault(Key(n.View)))
            .ThenBy(n=>explore ? 0 : Pressure(n))
            .ThenBy(n=>tried[n.Id].Count)
            .ThenBy(n=>coverage?.Exposure(n.Id)??0).ThenBy(n=>n.Id))
        {
            cancel.ThrowIfCancellationRequested();
            var view=Key(n.View);
            int Cost(CheckpointMove m)
            {
                if(destination==null || coverage?.VisitCount(n)==null ||
                    destination(Copy(n),Copy(m)) is not {} point) return 0;
                var cell=coverage.At(n.Id,point);
                return cell.Visits>0 ? cell.Visits : cell.Views==0 ? -2 : -1;
            }
            var move=propose(Copy(n)).Where(m=>
            {
                cancel.ThrowIfCancellationRequested();
                return Legal(n,m) &&
                    m.Inputs.Sum(s=>s.Fields)<=(limits.Fields-Fields)/2 && !tried[n.Id].Contains(Key(m.Inputs));
            })
                .OrderBy(m=>failures.GetValueOrDefault((view,m.Target)))
                .ThenByDescending(m=>m.Target==goals[n.Stage].Name)
                .ThenBy(Cost)
                .ThenBy(m=>explore ? 0 : policy?.Cost(mode,m.Target)??0).FirstOrDefault();
            if(move==null) continue;
            var plan=Copy(move);
            CheckpointTrace Run()
            {
                cancel.ThrowIfCancellationRequested();
                var inputs=TransitionPlans.Copy(plan.Inputs);
                var t=simulate(n.Id,inputs);
                cancel.ThrowIfCancellationRequested();
                if(!TransitionPlans.Unchanged(plan.Inputs,inputs)) throw new InvalidDataException("Modified input.");
                return Check(n,plan,t);
            }
            var first=Run();
            var replay=Changed(n,first) ? Run() : null;
            Record(n,plan,first,replay);
            if(policy!=null)
            {
                bool novel=nodes.TryGetValue(Count,out var child) && (child.Stage>n.Stage ||
                    !nodes.Values.Any(other=>other.Id!=child.Id && other.View.Place==child.View.Place &&
                        other.View.Facts.SequenceEqual(child.View.Facts)));
                policy.Record(mode,plan.Target,novel);
            }
            return true;
        }
        return false;
    }

    static CheckpointTrace Check(CheckpointNode n,CheckpointMove move,CheckpointTrace t)
    {
        if(t==null || t.Origin!=n.Picture || t.Pictures==null || t.Pictures.Length!=move.Inputs.Length ||
            !t.Pictures.All(Label)) throw new InvalidDataException("Wrong origin or incomplete trial.");
        return Copy(t);
    }

    static bool Changed(CheckpointNode n,CheckpointTrace t)=>t.BeforeTail!=null && t.AfterTail!=null &&
        t.Pictures[^2]!=n.Picture && t.Pictures[^1]!=n.Picture &&
        Key(t.BeforeTail)==Key(t.AfterTail) && Key(t.AfterTail)!=Key(n.View);

    void Record(CheckpointNode n,CheckpointMove move,CheckpointTrace trial,CheckpointTrace? replay)
    {
        bool changed=Changed(n,trial);
        if(changed!=(replay!=null) || replay!=null && (!Changed(n,replay) ||
            !trial.Pictures.SequenceEqual(replay.Pictures) || Key(trial.AfterTail!)!=Key(replay.AfterTail!)))
            throw new InvalidDataException("Missing or divergent checkpoint replay.");
        int runs=changed ? 2 : 1;
        int fields=checked(Fields+runs*move.Inputs.Sum(s=>s.Fields));
        if(!tried[n.Id].Add(Key(move.Inputs))) throw new InvalidDataException("Duplicate experiment.");
        attempts.Add(new(n.Id,move,trial,replay));
        Fields=fields;
        Simulations+=runs;
        var key=Key(n.View);
        visits[key]=visits.GetValueOrDefault(key)+1;
        if(changed) Add(Count,trial.Pictures[^1],trial.AfterTail!,n.Stage,n.Depth+1);
        else failures[(key,move.Target)]=failures.GetValueOrDefault((key,move.Target))+1;
    }

    public ColdStep<InputSegment>[] Route(int id)
    {
        if(!nodes.ContainsKey(id)) throw new ArgumentOutOfRangeException(nameof(id));
        Stack<CheckpointAttempt> path=new();
        while(id!=0)
        {
            var edge=attempts[id-1];
            path.Push(edge);
            id=edge.Parent;
        }
        return path.SelectMany(a=>TransitionPlans.Copy(a.Move.Inputs).Zip(a.Trial.Pictures,
            (s,p)=>new ColdStep<InputSegment>(s,p))).ToArray();
    }

    public CheckpointArchive Save()=>new(1,scope,Normalize(nodes[0].View),nodes[0].Picture,Copy(goals),tail,
        attempts.Select(a=>new CheckpointAttempt(a.Parent,Copy(a.Move),Copy(a.Trial),
            a.Replay==null ? null : Copy(a.Replay))).ToArray());

    public static CheckpointPlanner Restore(string scope,IEnumerable<string> controls,string picture,CheckpointArchive archive)
    {
        if(archive is not {Version:1,Attempts:not null} || archive.Scope!=scope || archive.Picture!=picture)
            throw new InvalidDataException("Checkpoint archive mismatch.");
        var planner=new CheckpointPlanner(scope,controls,archive.Start,picture,archive.Goals,archive.Tail);
        foreach(var a in archive.Attempts)
        {
            if(a==null || planner.Solution!=null || !planner.nodes.TryGetValue(a.Parent,out var n) ||
                !planner.Legal(n,a.Move)) throw new InvalidDataException("Invalid checkpoint branch.");
            planner.Record(n,Copy(a.Move),Check(n,a.Move,a.Trial),a.Replay==null ? null : Check(n,a.Move,a.Replay));
        }
        return planner;
    }
}
