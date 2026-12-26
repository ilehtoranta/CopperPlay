namespace CopperPlay;

// The caller supplies verified anchors and a direction-normalized progress
// estimate. Never infer that two states coincide from these estimates.
public sealed record PracticePoint(string Anchor,int Field,int Height,int? Region):IDangerPoint;
public sealed record PracticeRestart(int Episode,PracticePoint Point);

// Absolute deadline in the same monotonic units as Field (ticks, moves,
// elapsed time). Reserve includes the expected cost of finishing and slack.
public sealed record PracticeBudget(int Deadline,int Reserve);

public sealed class PracticeFrontier
{
    readonly string scope;
    readonly PracticePoint start;
    readonly Dictionary<string,PracticeRestart> available=new();
    readonly Dictionary<string,int> visits=new();
    int count;
    int? lastEnd;
    int lateFailures;

    public PracticeFrontier(string scope,PracticePoint start)
    {
        if(!GameMemoryScope.Valid(scope) || !GameMemoryScope.Valid(start.Anchor) || start.Field<0)
            throw new ArgumentException();
        this.scope=scope;
        this.start=start;
        available.Add(start.Anchor,new(0,start));
    }

    public PracticeRestart Next(string key)=>Next(key,null)!;

    // Constraints apply to the entire prefix, not just the newly played tail.
    // Return null when even a fresh start cannot fit the requested reserve.
    public PracticeRestart? Next(string key,PracticeBudget? budget)
    {
        if(key!=scope || budget is {Deadline:<0} or {Reserve:<0}) throw new ArgumentException();
        var candidates=available.Values.AsEnumerable();
        if(budget!=null)
        {
            int latest=budget.Deadline-budget.Reserve;
            if(latest<start.Field) return null;
            // Under pressure, try a wider correction after successive late
            // failures. A change of budget must not relax its hard reserve.
            if(lastEnd>latest)
                latest=Math.Max(start.Field,latest-(int)Math.Min(latest-start.Field,
                    (long)budget.Reserve*Math.Min(3,lateFailures)));
            candidates=candidates.Where(c=>c.Point.Field<=latest);
        }
        var ordered=candidates.OrderByDescending(c=>(long)c.Point.Height-24L*visits.GetValueOrDefault(c.Point.Anchor));
        var pick=(budget==null ? ordered.ThenByDescending(c=>c.Point.Field)
            : ordered.ThenBy(c=>c.Point.Field)).First();
        visits[pick.Point.Anchor]=visits.GetValueOrDefault(pick.Point.Anchor)+1;
        return pick;
    }

    // Only keep points with a verified continuation beyond the danger margin.
    // Previously retained branches survive subsequent failed refinements.
    public void Observe(string key,int episode,IReadOnlyList<PracticePoint> path,int end,int margin)
        =>Observe(key,episode,path,end,margin,null);

    public void Observe(string key,int episode,IReadOnlyList<PracticePoint> path,int end,int margin,PracticeBudget? budget)
    {
        if(budget is {Deadline:<0} or {Reserve:<0}) throw new ArgumentException();
        if(key!=scope || episode!=count+1 || episode>100 || path.Count is <1 or >512 ||
           path[0]!=start || end<path[^1].Field || margin is <1 or >1000 ||
           path.Where((p,i)=>!GameMemoryScope.Valid(p.Anchor) || p.Region<0 ||
              i>0 && path[i-1].Field>=p.Field).Any()) throw new ArgumentException();
        count++;
        lastEnd=end;
        lateFailures=budget!=null && end>budget.Deadline-budget.Reserve ? lateFailures+1 : 0;
        foreach(var p in path.Skip(1))
            if(p.Field<=end-margin && p.Height>start.Height)
            {
                if(!available.TryGetValue(p.Anchor,out var old) || p.Field<old.Point.Field)
                    available[p.Anchor]=new(episode,p);
            }
        // Retain earlier alternatives across the entire trajectory even
        // when there are more than 127 high-progress late candidates.
        var points=available.Values.Where(c=>c.Episode!=0).OrderBy(c=>c.Point.Field).ToArray();
        var keep=points.Where((_,i)=>i%Math.Max(1,(points.Length+30)/31)==0)
            .Concat(points.OrderByDescending(c=>c.Point.Height)).Distinct().Take(127).ToHashSet();
        foreach(var old in points.Where(c=>!keep.Contains(c)))
        {
            available.Remove(old.Point.Anchor);
            visits.Remove(old.Point.Anchor);
        }
    }

    public static void Check(PracticeRestart expected,int field,string anchor)
    {
        if(field!=expected.Point.Field || anchor!=expected.Point.Anchor)
            throw new InvalidDataException("Practice restart mismatch.");
    }
}
