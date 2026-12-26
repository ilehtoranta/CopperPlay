using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace CopperPlay;

public sealed record SearchEffort(int Width,int Windows);
public sealed record TrialEvidence(string Anchor,int Option,bool Loss,int Advance,int? Region,double Error,int Risk);

// Trials are suggestions. The host must still validate each executed step against its clone.
public static class AdaptivePlanner
{
    public static SearchEffort Effort(int stalledWindows,int recentLosses)
    {
        if(stalledWindows<0 || recentLosses<0) throw new ArgumentOutOfRangeException();
        return recentLosses>=2 || stalledWindows>=10 ? new(8,4) :
               recentLosses>0 || stalledWindows>=5 ? new(6,3) :
               stalledWindows>=2 ? new(4,2) : new(2,1);
    }

    // Explore contiguous demonstrations plus time variations and combinations
    // of observed button chords. No invented inputs or donor machine states.
    public static RolloutOption[] Expand(SuccessfulMoves policy,string scope,CourseFrame view,
        int iteration,SearchEffort effort)
    {
        if(effort.Width is <2 or >8 || effort.Windows is <1 or >4)
            throw new ArgumentOutOfRangeException();
        var seeds=policy.Propose(scope,view,iteration);
        if(effort==new SearchEffort(2,1)) return seeds;
        var random=new Random(iteration);
        var plans=new List<RolloutOption>();
        var seen=new HashSet<string>();
        for(int i=0;i<64 && plans.Count<effort.Width;i++)
        {
            var seed=seeds[i%2];
            var plan=policy.Extend(seed,effort.Windows,random,i);
            if(seen.Add(JsonSerializer.Serialize(plan))) plans.Add(new(seed.Source,plan));
        }
        if(plans.Count<2) throw new InvalidOperationException("Insufficient independent trials.");
        return plans.ToArray();
    }

    public static int[] Rank(string anchor,IReadOnlyList<TrialEvidence> trials)
    {
        if(!GameMemoryScope.Valid(anchor) || trials.Count is <2 or >8 ||
           trials.Where((t,i)=>t.Anchor!=anchor || t.Option!=i || t.Region<0 ||
               t.Risk is <0 or >12 || !double.IsFinite(t.Error) || t.Error<0).Any())
            throw new ArgumentException("Inconsistent branch evidence.");
        return trials.Where(t=>!t.Loss)
            .OrderByDescending(t=>(long)t.Advance-2*t.Risk)
            .ThenByDescending(t=>t.Region).ThenBy(t=>t.Error).Select(t=>t.Option).ToArray();
    }

    // Robust signed vertical camera displacement in downsampled pixels.
    // Count aligned horizontal edges, ignoring flat sky and weak matches.
    public static int? VerticalShift(CourseFrame before,CourseFrame after)
    {
        if(before.Pixels.Length!=6144 || after.Pixels.Length!=6144) throw new ArgumentException();
        static int Contrast(int a,int b)=>Math.Abs((a&255)-(b&255))+
            Math.Abs(((a>>8)&255)-((b>>8)&255))+Math.Abs((a>>16)-(b>>16));
        int best=0,next=0,shift=0;
        for(int dy=-14;dy<=14;dy++)
        {
            int votes=0;
            for(int y=Math.Max(1,1-dy);y<Math.Min(64,64-dy);y++)
            for(int x=2;x<94;x+=2)
            {
                int i=y*96+x,j=i+dy*96;
                int a=before.Pixels[i],b=before.Pixels[i-96];
                if(Contrast(a,b)<100) continue;
                if(Contrast(a,after.Pixels[j])+Contrast(b,after.Pixels[j-96])<130) votes++;
            }
            if(votes>best){next=best;best=votes;shift=dy;}else next=Math.Max(next,votes);
        }
        return best>=16 && best>=next+5 ? shift : null;
    }
}

// One file per game + route map. A place match can only change a heuristic,
// never grant permission to execute a plan. Unknown places use exact state only.
public sealed class FailureMemory
{
    public sealed record Entry(string Key,bool Loss);
    public sealed record Snapshot(int Version,string Scope,Entry[] Entries);
    readonly string scope;
    readonly Queue<Entry> entries=new();
    public FailureMemory(string scope)
    {
        if(!GameMemoryScope.Valid(scope)) throw new ArgumentException();
        this.scope=scope;
    }

    string Key(string game,string anchor,int? region,InputSegment[] plan)
    {
        if(game!=scope || !GameMemoryScope.Valid(anchor) || region<0 ||
           plan.Length is <6 or >24) throw new ArgumentException();
        var place=region.HasValue ? "region-"+region : anchor;
        // Match a motor prefix across search horizons. Store no raw input or pixels.
        var prefix=plan.Take(6).Select(a=>new { Held=a.Held.Order(StringComparer.Ordinal),a.Fields,a.X,a.Y });
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(place+JsonSerializer.Serialize(prefix))));
    }

    public int Risk(string game,string anchor,int? region,InputSegment[] plan)
    {
        string key=Key(game,anchor,region,plan);
        return Math.Min(12,entries.Where(e=>e.Key==key).Sum(e=>e.Loss?3:1));
    }

    public void Record(string game,string anchor,int? region,InputSegment[] plan,bool loss)
    {
        Add(new(Key(game,anchor,region,plan),loss));
    }

    // Delayed feedback. An association with the end of a life is weaker
    // than a confirmed loss in a simulated rollout.
    readonly Queue<(int End,string Key)> recent=new();

    public void Observe(string game,string anchor,int? region,InputSegment[] plan,int end)
    {
        if(end<0 || recent.Count>0 && recent.Last().End>=end) throw new ArgumentException();
        recent.Enqueue((end,Key(game,anchor,region,plan)));
        while(recent.Count>32) recent.Dequeue();
    }

    public void EndLife(int field,int lookback)
    {
        if(field<0 || lookback is <1 or >600 || recent.Count>0 && recent.Last().End>field)
            throw new ArgumentException();
        foreach(var item in recent.Where(r=>field-r.End<lookback).DistinctBy(r=>r.Key))
            Add(new(item.Key,false));
        recent.Clear();
    }

    void Add(Entry entry)
    {
        entries.Enqueue(entry);
        if(entries.Count>256) entries.Dequeue();
    }

    // The host chooses the storage location and atomic write policy.
    public byte[] Encode()=>JsonSerializer.SerializeToUtf8Bytes(new Snapshot(1,scope,entries.ToArray()));

    public static FailureMemory Open(string scope,ReadOnlySpan<byte> bytes)
    {
        var memory=new FailureMemory(scope);
        if(bytes.Length>65536) throw new InvalidDataException();
        Snapshot? data;
        try { data=JsonSerializer.Deserialize<Snapshot>(bytes); }
        catch(JsonException error) { throw new InvalidDataException("Invalid failure memory.",error); }
        if(data is not {Version:1,Entries:{Length:<=256}} || data.Scope!=scope ||
           data.Entries.Any(e=>e==null || !GameMemoryScope.Valid(e.Key))) throw new InvalidDataException();
        foreach(var entry in data.Entries) memory.entries.Enqueue(entry);
        return memory;
    }
}
