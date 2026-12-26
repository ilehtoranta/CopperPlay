namespace CopperPlay;

// Progress is an absolute measurement, never a reward for repeatedly crossing a boundary.
// A failure key describes an observed outcome, not a diagnosis of a software defect.
public sealed record ColdEvidence(string State, double Progress = 0, string? Failure = null, bool Goal = false,
    bool SuspectedStall = false, string? Concern = null)
{
    public int Territory { get; init; }
    public int Retained { get; init; }
    public int Frontier { get; init; }
    public int StableCounters { get; init; }
    public int Milestones { get; init; }
    public IReadOnlyDictionary<string,decimal> Rewards { get; init; } = new Dictionary<string,decimal>();
    public bool Promising { get; init; }
}
public sealed record ColdStep<T>(T Input, string Picture);
public sealed record ColdFailure<T>(string Kind, string State, int Count, int Example,
    int Rewind, ColdStep<T>[] Reproduction, int[] Alternatives);
public sealed record ColdReplay(int Matched, bool Exact, bool Completed);

// Each position is an exact restorable input prefix. Visual aliases affect priority only.
public sealed class ColdSearch<T>
{
    private readonly EpisodeSearch<T> tree;
    private readonly LessonRecall<T>? recall;
    private readonly List<ColdEvidence> observations = [];
    private readonly List<double> peaks = [];
    private readonly List<int> visits = [], losses = [], children = [];
    private readonly Dictionary<string,int> seen = new();
    private readonly Dictionary<(string,string,string),int> attempts = new();
    private readonly Dictionary<(string Control,string Target,string Timing),int> unresponsive = new();
    private readonly Dictionary<(string State,string Control,string Target,string Timing),int> risks = new();
    private readonly Dictionary<(string Kind,string State),List<int>> failures = new();
    private readonly Dictionary<int,int> rewind = new();
    private readonly HashSet<int> closed = [];
    private int preferred = -1;
    private readonly Dictionary<string,decimal> maxima = new();
    public int Best { get; private set; }
    public IReadOnlyList<ColdEvidence> Evidence => observations.AsReadOnly();

    public ColdSearch(EpisodeSearch<T> episode, ColdEvidence origin)
    {
        tree = episode;
        Record(0,origin);
    }

    // Opt in explicitly. The ordinary constructor remains a session-independent cold search.
    public ColdSearch(EpisodeSearch<T> episode, ColdEvidence origin, LessonLibrary lessons,
        LessonContext context, Func<T,string> inputKey) : this(episode, origin)
    {
        recall = new(lessons, context, inputKey, origin.State, episode.Positions[0].Result.After);
    }

    private static (string,string,string,string) Key(ColdEvidence e, Experiment<T> a) =>
        (e.State,a.Control,a.Target,a.Timing);

    // Also accepts an archived tree in insertion order. No other session's experience is used.
    public void Record(int id, ColdEvidence evidence)
    {
        if(id!=observations.Count || id>=tree.Positions.Count || string.IsNullOrWhiteSpace(evidence.State)
            || evidence.Milestones<0 || evidence.Rewards.Any(r=>r.Value<=0)
            || evidence.Retained<0 || evidence.Frontier<evidence.Retained
            || evidence.StableCounters<0 || evidence.StableCounters>evidence.Rewards.Count
            || !double.IsFinite(evidence.Progress) || ((evidence.Failure!=null || evidence.SuspectedStall) && evidence.Goal))
            throw new ArgumentException("Expected one consistent observation per new position.");
        var node=tree.Positions[id];
        int parent=node.Parent;
        if(id==0 ? parent!=-1 : parent<0 || parent>=id || node.Action==null ||
            node.Action.Inputs.Length==0 || node.Action.Inputs.Length!=node.Result.Pictures.Length ||
            Terminal(parent) || observations[parent].Goal)
            throw new ArgumentException("Invalid branch.");
        recall?.Record(id,node,evidence.State);
        observations.Add(evidence);
        peaks.Add(id==0 ? evidence.Progress : Math.Max(peaks[parent],evidence.Progress));
        visits.Add(0);
        losses.Add(0);
        children.Add(0);
        seen[evidence.State]=seen.GetValueOrDefault(evidence.State)+1;
        if(id==0) { Consider(id); return; }
        children[parent]++;
        var a=node.Action!;
        var intentKey=(a.Control,a.Target,a.Timing);
        attempts[intentKey]=attempts.GetValueOrDefault(intentKey)+1;
        if(Quiet(node) && evidence.Progress<=observations[parent].Progress)
            unresponsive[intentKey]=unresponsive.GetValueOrDefault(intentKey)+1;
        else unresponsive.Remove(intentKey);
        for(int p=parent;p>=0;p=tree.Positions[p].Parent) visits[p]++;
        preferred=-1;
        if(evidence.Failure!=null || evidence.SuspectedStall)
        {
            string kind=evidence.Failure ?? evidence.Concern ?? "possible stall";
            var key=(kind,evidence.State);
            if(!failures.TryGetValue(key,out var cases)) failures.Add(key,cases=[]);
            cases.Add(id);
            // Start near the symptom. Recurrent failures test earlier decisions, even
            // when the intervening actions appeared to improve the objective.
            int distance=1 << Math.Min(20,cases.Count-1);
            int child=id;
            for(int i=0;i<distance && child>0;i++)
            {
                var edge=tree.Positions[child];
                preferred=edge.Parent;
                var intent=Key(observations[preferred],edge.Action!);
                risks[intent]=risks.GetValueOrDefault(intent)+1;
                child=preferred;
            }
            rewind[id]=preferred;
            for(int p=parent;p>=0;p=tree.Positions[p].Parent) losses[p]++;
            return;
        }
        Consider(id);
    }

    // Displacement is in thousandths of a viewport. Ignore small jitter and
    // bound its influence to less than one fully supported counter.
    private static decimal Spatial(int distance) => distance<50 ? 0 : distance/(250m+distance);

    // Compare each counter in its own units. Frequency resolves equal returns.
    private (bool Goal,int Milestones,decimal Return,double Progress,int Stable,long Time) Rank(int id)
    {
        var e=observations[id];
        decimal reward=e.Rewards.Sum(r=>r.Value/maxima[r.Key]);
        return (e.Goal,e.Milestones,reward+Spatial(e.Retained),e.Progress,e.StableCounters,-(long)tree.Positions[id].Time);
    }

    private void Consider(int id)
    {
        bool changed=false;
        foreach(var (key,value) in observations[id].Rewards)
            if(value>maxima.GetValueOrDefault(key))
            {
                maxima[key]=value;
                changed=true;
            }
        // A new scale can change the relative ranking of two older routes.
        if(changed)
            Best=Enumerable.Range(0,id+1).Where(i=>!Terminal(i) && !observations[i].SuspectedStall).MaxBy(Rank);
        else if(Rank(id).CompareTo(Rank(Best))>0) Best=id;
    }

    private bool Terminal(int i) => observations[i].Failure!=null;

    private static bool Quiet(Position<T> p) => p.Effects.Length==0 &&
        p.Result.Activation.Length==0 && !p.Result.SceneChange;

    public ColdEvidence Interpret(int id,OutcomeReading reading)
    {
        var node=tree.Positions[id];
        bool suspect=reading.Kind==OutcomeKind.PossibleDeath;
        bool stalled=!reading.Promising && reading.Kind==OutcomeKind.Unknown && node.Depth>=2 && Quiet(node) &&
            Quiet(tree.Positions[node.Parent]) && node.Action!.Control!="wait";
        string? failure=reading.Kind switch
        {
            OutcomeKind.Death=>"death",
            OutcomeKind.Defeat=>"defeat",
            _=>null
        };
        return new(node.Result.Pictures[^1],reading.Progress,failure,reading.Kind==OutcomeKind.Victory,
            suspect || stalled,suspect ? "possible death" : null)
            {Territory=reading.Territory,Promising=reading.Promising,
                Milestones=reading.Milestones,Rewards=reading.Rewards,
                Retained=reading.Retained,Frontier=reading.Frontier,StableCounters=reading.StableCounters};
    }

    // A matched omission filters passive animations and ticking clocks. Count distinct
    // effects along this path only. Unresponsive branches remain available for delayed effects.
    public void Observe(int id, ColdEvidence? outcome = null)
    {
        if(outcome!=null) { Record(id,outcome); return; }
        var path=tree.Route(id).ToArray();
        var node=path[^1];
        var effects=path.SelectMany(p=>p.Effects).Distinct().Count();
        bool inert=path.Length>=2 && path.TakeLast(2).All(Quiet) && node.Action!.Control!="wait";
        string state=node.Result.Pictures[^1];
        Record(id,new(state,effects,SuspectedStall:inert));
    }

    public ExperimentRequest<T>? Next(EpisodeLimits limits, Func<int,Experiment<T>[]> survey)
    {
        if(observations.Count!=tree.Positions.Count) throw new InvalidOperationException("Missing evidence.");
        if(tree.Limit(limits)!=null || observations[Best].Goal || observations[0].Failure!=null) return null;
        // A periodic least-visited pass gives low-scoring detours a chance.
        bool explore=observations.Count%5==0;
        double Priority(int i)
        {
            var e=observations[i];
            double score=.6*e.Progress+.4*peaks[i];
            // Prefer a restorable position near the frontier over its descendants
            // after a setback. Keep the independent curiosity pass.
            score+=2*(double)(Spatial(e.Retained)-Spatial(e.Frontier-e.Retained));
            double curiosity=1.0/seen[e.State]+1.0/(1+visits[i]);
            double extension=0;
            // Spend a bounded extra horizon after evidence. Decay the bonus on
            // plateaus, keep periodic exploration and never bypass hard limits.
            int budget=3+Math.Min(9,e.Territory+(int)Math.Clamp(e.Progress*3,0,9));
            for(int p=i,age=0;p>0 && age<budget;p=tree.Positions[p].Parent,age++)
                if(observations[p].Promising)
                {
                    extension=1.5*(budget-age)/budget/(1+visits[i]);
                    break;
                }
            return explore ? curiosity : score+extension+.25*Math.Log2(1+e.Territory)+curiosity-.35*children[i]-.5*losses[i]/(1+visits[i])
                -.25*Plateau(i)
                -(e.SuspectedStall ? 1 : 0);
        }
        int Plateau(int i)
        {
            int count=0;
            while(i>0 && count<6)
            {
                int parent=tree.Positions[i].Parent;
                if(peaks[i]>peaks[parent] || observations[i].Frontier>observations[parent].Frontier) break;
                count++;
                i=parent;
            }
            return count;
        }
        var candidates=Enumerable.Range(0,observations.Count)
            .Where(i=>!closed.Contains(i) && observations[i].Failure==null && tree.Positions[i].Depth<limits.Depth)
            .OrderByDescending(i=>i==preferred)
            .ThenByDescending(i=>recall!=null && children[i]==0 && !observations[i].SuspectedStall && recall.HasSuccess(i))
            .ThenByDescending(Priority).ThenBy(i=>children[i]).ThenByDescending(i=>i);
        ExperimentRequest<T>? fallback=null;
        foreach(int i in candidates)
        {
            var n=tree.Positions[i];
            var choices=n.Choices ??= survey(i);
            if(tree.Limit(limits)!=null) return null;
            var tried=tree.Positions.Where(p=>p.Parent==i).Select(p=>Key(observations[i],p.Action!)).ToHashSet();
            // Sample a passive interval when multiple controls appear unresponsive.
            bool passive=unresponsive.Count>=2 && observations[i].Progress==observations[0].Progress;
            var next=choices.Where(a=>a.Inputs.Length>0 && !tried.Contains(Key(observations[i],a)))
                .Select(a=>(Action:a,Preference:recall?.Preference(i,n.Depth,a) ?? 0))
                .OrderBy(x=>x.Preference<0)
                .ThenBy(x=>risks.GetValueOrDefault(Key(observations[i],x.Action)))
                .ThenByDescending(x=>x.Preference)
                .ThenBy(x=>unresponsive.GetValueOrDefault((x.Action.Control,x.Action.Target,x.Action.Timing)))
                .ThenByDescending(x=>passive && x.Action.Control=="wait")
                .ThenBy(x=>explore || Plateau(i)>0 ? attempts.GetValueOrDefault((x.Action.Control,x.Action.Target,x.Action.Timing)) : 0)
                .FirstOrDefault();
            if(next.Action==null) { closed.Add(i); continue; }
            if(next.Preference<0)
            {
                // Try another legal branch first. Leave this node open for a deliberate retry.
                fallback??=new(i,next.Action,"retry confirmed failure");
                continue;
            }
            return new(i,next.Action,next.Preference>0 ? "recall verified route" :
                i==preferred ? "investigate failure" : explore ? "explore" : "extend progress");
        }
        return fallback;
    }

    public ColdStep<T>[] Route(int id)
    {
        if((uint)id>=(uint)observations.Count) throw new ArgumentOutOfRangeException(nameof(id));
        return tree.Route(id).SelectMany(p=>p.Action!.Inputs.Zip(p.Result.Pictures,
            (a,picture)=>new ColdStep<T>(a,picture))).ToArray();
    }

    public IEnumerable<ColdFailure<T>> Archive()
    {
        foreach(var (key,cases) in failures)
        {
            int id=cases.MinBy(i=>tree.Positions[i].Time);
            int fork=cases.Select(i=>rewind[i]).Where(i=>IsAncestor(i,id))
                .MinBy(i=>tree.Positions[i].Depth);
            int[] alternatives=Enumerable.Range(1,observations.Count-1)
                .Where(i=>tree.Positions[i].Parent==fork && observations[i].Failure==null && !observations[i].SuspectedStall &&
                    !IsAncestor(i,id)).ToArray();
            yield return new(key.Kind,key.State,cases.Count,id,fork,Route(id),alternatives);
        }
    }

    private bool IsAncestor(int candidate,int id)
    {
        for(;id>=0;id=tree.Positions[id].Parent) if(candidate==id) return true;
        return false;
    }

    // replay must start a fresh copy at the origin and advance continuously.
    public ColdReplay Verify(int id, Func<T[],IEnumerable<string>> replay, Func<bool> confirmGoal)
    {
        var path=Route(id);
        using var pictures=replay(path.Select(s=>s.Input).ToArray()).GetEnumerator();
        for(int i=0;i<path.Length;i++)
            if(!pictures.MoveNext() || string.IsNullOrEmpty(path[i].Picture) || pictures.Current!=path[i].Picture)
                return new(i,false,false);
        bool exact=!pictures.MoveNext();
        return new(path.Length,exact,exact && observations[id].Goal && confirmGoal());
    }

    /// <summary>
    /// Replay from the original snapshot and independently confirm the recorded goal or failure.
    /// Returns true only for newly stored evidence. A failed verification teaches nothing.
    /// </summary>
    public bool VerifyAndLearn(int id, LessonProof proof, Func<T[],IEnumerable<ColdStep<T>>> replay,
        Func<bool> confirmOutcome)
    {
        if (recall == null) throw new InvalidOperationException("Start the search with a lesson library.");
        var outcome = observations[id];
        if (id == 0 || outcome.SuspectedStall || (!outcome.Goal && outcome.Failure == null) ||
            tree.Positions[id].Depth > LessonLibrary.MaxSteps) return false;
        var inputs = Route(id).Select(s => s.Input).ToArray();
        return recall.VerifyAndRemember(id, tree, proof, outcome.Failure, replay(inputs), confirmOutcome);
    }
}
