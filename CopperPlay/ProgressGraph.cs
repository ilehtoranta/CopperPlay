using System.Text.Json;
using System.Text.RegularExpressions;

namespace CopperPlay;

public enum ProgressResult { Uncertain, Failed, Milestone, Complete }
public enum RouteAim { Normal, Fast, Score, Lives, Bonuses, Safe }
public sealed record RoutePreference(RouteAim Aim=RouteAim.Normal,int? MinimumScore=null,int? MinimumLives=null)
{
    // Keep the underlying objective stable across changes of preference.
    public static (string Objective,RoutePreference Preference) Parse(string goal)
    {
        var match=Regex.Match(goal,@"\s*\[route:\s*([^\]]*)\]\s*$",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
        if(!match.Success) return (goal,new());
        var parts=match.Groups[1].Value.ToLowerInvariant().Split(' ',StringSplitOptions.RemoveEmptyEntries);
        if(parts.Length==0 || !Enum.TryParse<RouteAim>(parts[0],true,out var aim) || !Enum.IsDefined(aim) ||
           !string.Equals(aim.ToString(),parts[0],StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Expected normal, fast, score, lives, safe or bonuses.");
        int? score=null,lives=null;
        foreach(var part in parts.Skip(1))
        {
            var pair=part.Split(">=");
            if(pair.Length!=2 || !int.TryParse(pair[1],out var n) || n<0)
                throw new InvalidDataException("Expected score>=N or lives>=N.");
            if(pair[0]=="score" && score==null) score=n;
            else if(pair[0]=="lives" && lives==null) lives=n;
            else throw new InvalidDataException("Unknown or repeated route constraint.");
        }
        return (goal[..match.Index],new(aim,score,lives));
    }
}

// Null means unreadable. A tentative reading never qualifies for a constraint.
public sealed record RouteReading(int Value,bool Confirmed)
{
    public static int? Known(RouteReading? reading)=>reading is {Confirmed:true} ? reading.Value : null;
}

public sealed record ProgressEdge(string From,string To,string Objective,string Evidence,ProgressResult Result,
    DemonstrationStep[] Trace,RouteReading? Score=null,RouteReading? Lives=null,RouteReading? Bonuses=null)
{
    // Additive cost supplied in consistent units by the observation source.
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public RouteReading? Risk {get;init;}
    public int Fields()=>Trace.Sum(t=>t.Input.Fields);
    public bool Verified()=>Result is ProgressResult.Milestone or ProgressResult.Complete;
    internal bool Valid(IReadOnlySet<string> controls)=>
        GameMemoryScope.Valid(From) && GameMemoryScope.Valid(To) && From!=To &&
        Objective is {Length:<=700} && Evidence is {Length:>0 and <=240} && !string.IsNullOrWhiteSpace(Evidence) &&
        Enum.IsDefined(Result) && Risk is not {Value:<0} && Score is not {Value:<0} && Lives is not {Value:<0} && Bonuses is not {Value:<0} &&
        Trace is {Length:>0 and <=4096} && Trace.All(t=>t!=null && GameMemoryScope.Valid(t.Outcome) &&
            InputMacro.Valid([t.Input],controls,1,InputMacro.MaxDuration) && t.Input.Held.All(h=>h.Length<=48));
}

// Exact states are the vertex keys. Equal pictures, labels or scores never join branches.
public sealed record ProgressGraph(int Version,string Scope,ProgressEdge[] Edges)
{
    public const int MaxBytes=16*1024*1024;
    public static ProgressGraph Empty(string scope)=>new(1,scope,[]);
    private bool Valid(string scope,IReadOnlySet<string> controls)=>Version==1 && GameMemoryScope.Valid(scope) &&
        Scope==scope && Edges is {Length:<=256} && Edges.All(e=>e!=null && e.Valid(controls)) &&
        Edges.Sum(e=>e.Trace.Length)<=32768;

    public static ProgressGraph Open(byte[] bytes,string scope,IReadOnlySet<string> controls)
    {
        if(bytes.Length is >32 and <=MaxBytes &&
           System.Security.Cryptography.SHA256.HashData(bytes.AsSpan(32)).AsSpan().SequenceEqual(bytes.AsSpan(0,32)) &&
           JsonSerializer.Deserialize<ProgressGraph>(bytes.AsSpan(32)) is {} graph && graph.Valid(scope,controls))
            return graph;
        throw new InvalidDataException("Damaged or incompatible progress graph.");
    }

    public byte[] Encode(IReadOnlySet<string> controls)
    {
        if(!Valid(Scope,controls)) throw new InvalidDataException("Invalid graph.");
        byte[] body=JsonSerializer.SerializeToUtf8Bytes(this);
        if(body.Length>MaxBytes-32) throw new InvalidDataException("Oversized graph.");
        return [..System.Security.Cryptography.SHA256.HashData(body),..body];
    }

    public ProgressGraph Remember(ProgressEdge edge,IReadOnlySet<string> controls)
    {
        if(!edge.Valid(controls)) throw new InvalidDataException("Invalid progress observation.");
        var items=Edges.Where(e=>e.From!=edge.From || e.To!=edge.To || e.Objective!=edge.Objective ||
            e.Result!=edge.Result || !e.Trace.SequenceEqual(edge.Trace,TraceComparer.Instance)).Append(edge).ToList();
        // Keep different endpoints even when their measured rewards look dominated.
        // Reserve capacity for failures and tentative evidence independently.
        while(items.Count>256 || items.Sum(e=>e.Trace.Length)>32768 ||
              JsonSerializer.SerializeToUtf8Bytes(items).Length>MaxBytes-256)
        {
            var group=items.GroupBy(e=>e.Verified()?0:(int)e.Result+1)
                .OrderByDescending(g=>g.Sum(e=>e.Trace.Length)/(g.Key==0?6d:1d)).First().ToList();
            items.Remove(group.FirstOrDefault(e=>group.Any(other=>other.To==e.To && other.From==e.From &&
                other.Objective==e.Objective && other.Result==e.Result && other.Fields()<e.Fields() &&
                other.Risk==e.Risk && other.Score==e.Score && other.Lives==e.Lives && other.Bonuses==e.Bonuses))??group.First());
        }
        return this with {Edges=items.ToArray()};
    }

    private sealed class TraceComparer : IEqualityComparer<DemonstrationStep>
    {
        internal static readonly TraceComparer Instance=new();
        public bool Equals(DemonstrationStep? a,DemonstrationStep? b)=>a!=null && b!=null &&
            a.Outcome==b.Outcome && a.Input.Fields==b.Input.Fields && a.Input.X==b.Input.X && a.Input.Y==b.Input.Y &&
            a.Input.Held.SequenceEqual(b.Input.Held);
        public int GetHashCode(DemonstrationStep step)=>step.Outcome.GetHashCode();
    }

    public ProgressEdge[] Plan(string scope,string start,string goal,int availableFields)
    {
        if(scope!=Scope || !GameMemoryScope.Valid(start)) return [];
        var (objective,p)=RoutePreference.Parse(goal);
        var outgoing=Edges.Where(e=>e.Verified() && e.Objective==objective).ToLookup(e=>e.From);
        var queue=new Queue<(string State,ProgressEdge[] Path,int Fields)>();
        queue.Enqueue((start,[],0));
        ProgressEdge[] best=[];
        (bool Complete,int Depth,long Reward) rank=default;
        // Bounded breadth-first traversal. Read absolute counters only at the destination.
        int remaining=4096;
        while(queue.TryDequeue(out var current))
        foreach(var edge in outgoing[current.State])
        {
            if(--remaining<0) return best;
            if(current.Path.Any(e=>e.From==edge.To)) continue;
            int fields=current.Fields+edge.Fields();
            if(fields>availableFields) continue;
            ProgressEdge[] path=[..current.Path,edge];
            bool complete=edge.Result==ProgressResult.Complete;
            if(!complete && path.Length<64) queue.Enqueue((edge.To,path,fields));
            var score=RouteReading.Known(edge.Score);
            var lives=RouteReading.Known(edge.Lives);
            if(p.MinimumScore is int min && !(score>=min) || p.MinimumLives is int count && !(lives>=count)) continue;
            long? reward=p.Aim switch
            {
                RouteAim.Safe=>path.All(e=>RouteReading.Known(e.Risk)!=null)
                    ? -path.Sum(e=>(long)e.Risk!.Value) : null,
                RouteAim.Fast=>-fields,RouteAim.Score=>score,RouteAim.Lives=>lives,
                RouteAim.Bonuses=>RouteReading.Known(edge.Bonuses),_=>0
            };
            if(reward==null) continue;
            var candidate=(complete,complete || p.Aim==RouteAim.Safe?0:path.Length,reward.Value);
            if(best.Length==0 || candidate.CompareTo(rank)>0) (best,rank)=(path,candidate);
        }
        return best;
    }
}
