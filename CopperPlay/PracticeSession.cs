namespace CopperPlay;

// The host owns the simulator. A replay is an independent list of exact
// observations, including the prefix up to the selected restart.
public sealed class PracticeSession
{
    readonly string scope;
    readonly PracticeFrontier frontier;
    readonly DangerMemory danger;
    readonly int stride;
    PracticeBudget? budget;
    PracticeRestart? pending;
    PracticeRestart? rewind;
    readonly List<PracticePoint[]> journals=new();

    public PracticeSession(string scope,PracticePoint origin,int stride)
    {
        this.scope=scope;
        this.stride=stride;
        journals.Add([origin]);
        frontier=new(scope,origin);
        danger=new(scope,origin,stride);
    }

    public PracticeRestart? Begin(string key,PracticeBudget budget)
    {
        if(key!=scope || budget.Deadline<0 || budget.Reserve<0) throw new ArgumentException();
        if(pending!=null || journals.Count>100) throw new InvalidOperationException();
        pending=rewind is { } r && r.Point.Field<=budget.Deadline-budget.Reserve
            ? r : frontier.Next(key,budget);
        if(pending!=null) { rewind=null; this.budget=budget; }
        return pending;
    }

    bool MatchesPrefix(IReadOnlyList<PracticePoint> path)
    {
        if(pending==null || path.Count is <1 or >512) return false;
        var source=journals[pending.Episode];
        int end=Array.IndexOf(source,pending.Point);
        return end>=0 && path.Count>end && source.Take(end+1).SequenceEqual(path.Take(end+1));
    }

    public SearchEffort Effort(string key,IReadOnlyList<PracticePoint> observed,int stalled,
        int recentLosses,bool sharedClock=false,PlaceProgress? location=null)
    {
        if(!MatchesPrefix(observed)) throw new InvalidOperationException();
        int? lead=danger.EstimateLead(key,observed,sharedClock);
        var normal=AdaptivePlanner.Effort(stalled,recentLosses);
        if(location is {Status:"tracked",Stuck:true,At:not null})
            normal=AdaptivePlanner.Effort(Math.Max(5,stalled),recentLosses);
        return lead.HasValue && lead.Value<=2L*stride ? new(8,4) : normal;
    }

    public void Verify(string key,IReadOnlyList<PracticePoint> observed,
        IReadOnlyList<PracticePoint> replay,int margin,bool confirmedLoss)
    {
        if(pending==null) throw new InvalidOperationException();
        if(key!=scope || observed.Count is <2 or >512 || observed.Count!=replay.Count ||
           !MatchesPrefix(observed) || observed[^1].Field<=pending.Point.Field ||
           observed[^1].Field>budget!.Deadline ||
           !observed.SequenceEqual(replay)) throw new InvalidDataException("Practice replay mismatch.");
        int id=journals.Count;
        frontier.Observe(key,id,observed,observed[^1].Field,margin,budget);
        if(confirmedLoss)
        {
            danger.ObserveVerifiedLoss(key,observed,margin);
            if(danger.RestartIndex(key,observed) is int index)
                rewind=new(id,observed[index]);
        }
        journals.Add(observed.ToArray());
        pending=null;
    }

    // A simulator mismatch never contributes a new checkpoint.
    public void Cancel() => pending=null;
}

// A delayed second opinion may choose from the two leading safe options
// of one simulation batch. No external control stream can be injected.
public sealed class PracticeDecision
{
    readonly string scope,anchor;
    readonly int[] ranked;
    readonly long expires;
    readonly int issued;
    bool closed;

    public PracticeDecision(string scope,string anchor,int issued,int lifetime,
        IReadOnlyList<TrialEvidence> trials,IReadOnlyList<int[]>? traces=null)
    {
        if(!GameMemoryScope.Valid(scope) || issued<0 || lifetime<0) throw new ArgumentException();
        this.scope=scope;
        this.anchor=anchor;
        this.issued=issued;
        expires=(long)issued+lifetime;
        ranked=traces==null ? AdaptivePlanner.Rank(anchor,trials) : RecoverySearch.Rank(anchor,trials,traces);
    }

    public int[] Candidates => ranked.Take(2).ToArray();

    public int? Choose(string key,string actualAnchor,int now,int? preference=null)
    {
        if(closed) throw new InvalidOperationException();
        closed=true;
        if(scope!=key || anchor!=actualAnchor || now<issued || ranked.Length==0) return null;
        return preference is int option && now<=expires && Candidates.Contains(option)
            ? option : ranked[0];
    }
}
