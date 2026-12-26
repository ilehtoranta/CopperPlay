namespace CopperPlay;

// Height is the host's ordered progress estimate. A split is a scheduling hint,
// never a state identity. Only independently replayed paths may be submitted.
public sealed class MilestoneSearch
{
    readonly string scope;
    readonly PracticePoint origin;
    readonly int[] gates;
    readonly Dictionary<int,PracticeRestart> best=new();
    readonly Dictionary<int,PracticePoint[]> verified=new();
    readonly Dictionary<string,int> visits=new();

    public MilestoneSearch(string key,PracticePoint start,params int[] milestones)
    {
        if(!GameMemoryScope.Valid(key) || !GameMemoryScope.Valid(start.Anchor) ||
           milestones.Length is <2 or >64 || milestones[0]<=start.Height ||
           milestones.Zip(milestones.Skip(1)).Any(x=>x.First>=x.Second))
            throw new ArgumentException();
        scope=key;
        origin=start;
        gates=milestones.ToArray();
    }

    public void Observe(string key,int id,PracticePoint[] path,int margin)
    {
        if(key!=scope || id<0 || verified.Count>=128 || verified.ContainsKey(id) ||
           margin<=0 || path.Length is <2 or >512 || path[0]!=origin ||
           path.Where((p,i)=>!GameMemoryScope.Valid(p.Anchor) ||
              i>0 && p.Field<=path[i-1].Field).Any()) throw new ArgumentException();
        var safe=path.Where(p=>p.Field<=path[^1].Field-margin).ToArray();
        verified.Add(id,safe);
        foreach(int gate in gates)
        {
            var hit=safe.FirstOrDefault(p=>p.Height>=gate);
            if(hit==null) break;
            if(!best.TryGetValue(gate,out var old) || hit.Field<old.Point.Field)
                best[gate]=new(id,hit);
        }
    }

    public PracticeRestart Next(string key,PracticeBudget budget)
    {
        if(key!=scope || budget.Reserve<0) throw new ArgumentException();
        // Revisit the largest time deficit against the best observed segment.
        // As that deficit closes, move the search to the next bottleneck.
        var candidates=new List<(PracticeRestart Start,int Deficit)>();
        for(int i=0;i<gates.Length;i++)
        {
            if(!best.TryGetValue(gates[i],out var start) ||
               start.Point.Field>budget.Deadline-budget.Reserve) break;
            int gap=0;
            if(i+1<gates.Length && best.TryGetValue(gates[i+1],out var finish))
            {
                int fastest=verified.Values.Where(p=>p.Any(x=>x.Height>=gates[i+1]))
                    .Min(p=>p.First(x=>x.Height>=gates[i+1]).Field-p.First(x=>x.Height>=gates[i]).Field);
                gap=Math.Max(0,finish.Point.Field-start.Point.Field-fastest);
            }
            candidates.Add((start,gap));
        }
        var pick=candidates.OrderByDescending(c=>(c.Deficit+1.0)/(1+visits.GetValueOrDefault(c.Start.Point.Anchor)))
            .ThenByDescending(c=>c.Start.Point.Height).First().Start;
        visits[pick.Point.Anchor]=visits.GetValueOrDefault(pick.Point.Anchor)+1;
        return pick;
    }

    // Return only ranges of demonstrated inputs. The caller must simulate
    // them from the current state and reject unsafe or divergent results.
    public (int Episode,int Field)[] Suggestions(string key,PracticePoint here,int duration,int tolerance)
    {
        if(key!=scope || !GameMemoryScope.Valid(here.Anchor) || duration<=0 || tolerance<0)
            throw new ArgumentException();
        return verified.SelectMany(pair=>pair.Value.Select(p=>(pair.Key,p,path:pair.Value)))
            .Where(x=>Math.Abs((long)x.p.Height-here.Height)<=tolerance &&
                x.p.Field+ (long)duration<=x.path[^1].Field)
            .Select(x=>(x.Key,x.p.Field,Gain:x.path.Last(p=>p.Field<=x.p.Field+duration).Height-x.p.Height))
            .Where(x=>x.Gain>0).OrderByDescending(x=>x.Gain).ThenBy(x=>x.Field)
            .Select(x=>(x.Key,x.Field)).Take(8).ToArray();
    }
}
