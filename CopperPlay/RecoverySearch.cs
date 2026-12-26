namespace CopperPlay;

// Each rehearsal starts before a verified dead end. Progress is an ordered
// host estimate. Never splice states using progress or elapsed time.
public sealed class RecoverySearch
{
    public DangerMemory Danger { get; }
    PracticeRestart? early;
    readonly string scope;
    readonly PracticePoint origin;
    readonly int stride;
    readonly Dictionary<string,PracticeRestart> starts=new();
    readonly Dictionary<string,int> visits=new();
    readonly HashSet<int> episodes=new();

    public RecoverySearch(string key,PracticePoint initial,int step)
    {
        if(!GameMemoryScope.Valid(key) || !GameMemoryScope.Valid(initial.Anchor) ||
           initial.Field<0 || step<1) throw new ArgumentException();
        Danger=new(key,initial,step);
        scope=key;
        origin=initial;
        stride=step;
    }

    public void ObserveVerified(string key,int id,IReadOnlyList<PracticePoint> path,int margin,bool confirmedLoss=false)
    {
        if(key!=scope || id<0 || episodes.Count>=100 || margin<=0 ||
           path.Count is <2 or >512 || path[0]!=origin ||
           path.Where((p,i)=>!GameMemoryScope.Valid(p.Anchor) ||
               i>0 && p.Field<=path[i-1].Field).Any() || !episodes.Add(id))
            throw new ArgumentException();
        if(confirmedLoss)
        {
            Danger.ObserveVerifiedLoss(key,path,margin);
            if(Danger.RestartIndex(key,path) is int index)
                early=new(id,path[index]);
        }
        // Keep alternative lead times. A late warning can require moving
        // much earlier than the last point known to be outside the hazard.
        for(int i=0;i<5;i++)
        {
            long cutoff=(long)path[^1].Field-margin-(long)i*stride;
            var point=path.LastOrDefault(p=>p.Field<=cutoff);
            if(point!=null) starts.TryAdd(point.Anchor,new(id,point));
        }
    }

    public PracticeRestart Next(string key,PracticeBudget budget)
    {
        if(key!=scope || budget.Reserve<0 || budget.Deadline<0) throw new ArgumentException();
        var pick=early is { } e && e.Point.Field<=budget.Deadline-budget.Reserve
            ? e : starts.Values.Where(x=>x.Point.Field<=budget.Deadline-budget.Reserve)
            .OrderBy(x=>visits.GetValueOrDefault(x.Point.Anchor))
            .ThenByDescending(x=>x.Point.Height).ThenBy(x=>x.Point.Field).First();
        early=null;
        visits[pick.Point.Anchor]=visits.GetValueOrDefault(pick.Point.Anchor)+1;
        return pick;
    }

    // Score sustained recovery across a complete simulated horizon. An early
    // retreat is allowed, but a loss anywhere invalidates the whole proposal.
    public static int[] Rank(string anchor,IReadOnlyList<TrialEvidence> trials,
        IReadOnlyList<int[]> progress)
    {
        if(progress.Count!=trials.Count || progress.Count<2 ||
           progress.Any(p=>p.Length is <2 or >4 || p.Length!=progress[0].Length) ||
           progress.Where((p,i)=>p[^1]!=trials[i].Advance).Any()) throw new ArgumentException();
        return AdaptivePlanner.Rank(anchor,trials)
            .OrderByDescending(i=>2L*progress[i][^1]+Math.Min(progress[i][^2],progress[i][^1])
                -6L*trials[i].Risk).ToArray();
    }
}
