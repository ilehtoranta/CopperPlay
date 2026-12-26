namespace CopperPlay;

// Interleave independent searches on a single simulator. Every accepted
// prefix keeps its own episode identity, including equal-valued outcomes.
public sealed class RoutePortfolio
{
    readonly string scope;
    readonly PracticePoint origin;
    readonly PracticePoint[] seeds;
    readonly Dictionary<string,PracticeRestart>[] routes;
    readonly FailureMemory[] memories;
    readonly Dictionary<string,int> visits=new();
    readonly int[] runs;
    readonly int[] failures;
    readonly Dictionary<int,PracticeRestart> pending=new();
    readonly HashSet<int> episodes=new();

    public RoutePortfolio(string key,IReadOnlyList<PracticePoint> path,int width,PracticeBudget budget)
    {
        if(width is <1 or >16 || budget.Reserve<0 || budget.Deadline<0)
            throw new ArgumentException();
        var delays=new RouteAcceleration(key,path,1).Delays;
        scope=key;
        origin=path[0];
        var pool=delays.Select(d=>d.Start).Where(p=>p.Field<=budget.Deadline-budget.Reserve)
            .DistinctBy(p=>p.Anchor).ToList();
        List<PracticePoint> chosen=[];
        while(chosen.Count<width && pool.Count>0)
        {
            var next=chosen.Count==0?pool[0]:pool.MaxBy(p=>chosen.Min(c=>Math.Abs(c.Field-p.Field)))!;
            chosen.Add(next);
            pool.Remove(next);
        }
        if(chosen.Count==0) throw new ArgumentException("No eligible restart.");
        seeds=chosen.ToArray();
        routes=seeds.Select(p=>new Dictionary<string,PracticeRestart>{{p.Anchor,new(0,p)}}).ToArray();
        memories=seeds.Select(_=>new FailureMemory(key)).ToArray();
        runs=new int[seeds.Length];
        failures=new int[seeds.Length];
    }

    public int Width=>seeds.Length;

    public (int Lane,PracticeRestart Restart,FailureMemory Memory) Begin(string key,int episode,PracticeBudget budget)
    {
        if(scope!=key || episode is <1 or >100 || episodes.Contains(episode) ||
           budget.Reserve<0 || budget.Deadline<0) throw new ArgumentException();
        // One turn per lane per sweep. Prefer progress, then lower elapsed
        // cost and fewer unsuccessful refinements when allocating the next turn.
        var pick=Enumerable.Range(0,Width).Where(i=>!pending.ContainsKey(i))
            .SelectMany(i=>routes[i].Values.Where(r=>r.Point.Field<=budget.Deadline-budget.Reserve)
                .Select(r=>(Lane:i,Restart:r)))
            .OrderBy(x=>runs[x.Lane]).ThenBy(x=>failures[x.Lane])
            .ThenBy(x=>visits.GetValueOrDefault(x.Restart.Point.Anchor))
            .ThenByDescending(x=>x.Restart.Point.Height).ThenBy(x=>x.Restart.Point.Field).First();
        pending.Add(pick.Lane,pick.Restart);
        episodes.Add(episode);
        runs[pick.Lane]++;
        var anchor=pick.Restart.Point.Anchor;
        visits[anchor]=visits.GetValueOrDefault(anchor)+1;
        active.Add(episode,pick.Lane);
        return (pick.Lane,pick.Restart,memories[pick.Lane]);
    }

    readonly Dictionary<int,int> active=new();

    public void Verified(string key,int episode,IReadOnlyList<PracticePoint> path,int margin)
    {
        if(key!=scope || !active.TryGetValue(episode,out int lane) || margin<=0 ||
            path.Count is <1 or >512 || path[0]!=origin) throw new ArgumentException();
        var from=pending[lane].Point;
        if(!path.Contains(from) || path.Where((p,i)=>!GameMemoryScope.Valid(p.Anchor) ||
            i>0 && p.Field<=path[i-1].Field).Any()) throw new ArgumentException();
        var pool=routes[lane];
        int previous=pool.Values.Max(r=>r.Point.Height);
        foreach(var p in path.Where(p=>p.Field>from.Field && p.Field<=path[^1].Field-margin))
            if(!pool.TryGetValue(p.Anchor,out var prior) || prior.Point.Field>p.Field)
                pool[p.Anchor]=new(episode,p);
        failures[lane]=pool.Values.Max(r=>r.Point.Height)>previous?0:failures[lane]+1;
        foreach(var p in pool.Values.OrderByDescending(r=>r.Point.Height)
            .ThenBy(r=>r.Point.Field).Skip(63).ToArray())
            if(p.Point!=seeds[lane]) pool.Remove(p.Point.Anchor);
        pending.Remove(lane);
        active.Remove(episode);
    }
}
