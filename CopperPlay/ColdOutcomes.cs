namespace CopperPlay;

public enum OutcomeKind { Unknown, Progress, Death, Defeat, Victory, PossibleDeath, Conflict }
public sealed record OutcomeFrame(string[] Lines, Dictionary<string,long> Counters);
public sealed record OutcomeWindow(OutcomeFrame Before, OutcomeFrame End, OutcomeFrame Later,
    OutcomeFrame[] Omitted, bool ReturnedToEarlierView = false)
{
    public PlaceSample? Place { get; init; }
}
// New credits confirmed at this observation. Action is a position on this path.
public sealed record RewardCredit(string Counter,int Action,decimal Amount);
public sealed record OutcomeReading(OutcomeKind Kind, string Reason, double Progress,
    string[] Advances, bool Shared)
{
    public int Milestones { get; init; }
    public RewardCredit[] Credits { get; init; } = [];
    public IReadOnlyDictionary<string,decimal> Rewards { get; init; } = new Dictionary<string,decimal>();
    public int Territory { get; init; }
    public int Retained { get; init; }
    public int Frontier { get; init; }
    public string[] UnverifiedCounters { get; init; } = [];
    public int StableCounters { get; init; }
    public bool Promising { get; init; }
}

// One instance per search. History is inherited only from the actual parent, never siblings.
public sealed class ColdOutcomes
{
    private const int ForecastEdges=3;
    private sealed record Forecast(int Action,long End,long Target,int Remaining);
    private sealed record Track(long High, int Advances, decimal Earned=0, Forecast? Pending=null,
        decimal Largest=0, decimal? ReliableHigh=null)
    {
        // A persistent OCR substitution can survive both samples. Once a scale
        // exists, isolate discontinuities from both the total and its scale.
        public bool Outlier(decimal delta) => Advances>=3 && delta>8*Largest;

        public Track Credit(string key,int action,long baseline,long confirmed,List<RewardCredit> credits)
        {
            decimal amount=(decimal)confirmed-Math.Max(High,baseline);
            credits.Add(new(key,action,amount));
            return new(confirmed,Advances+1,Earned+amount,null,Math.Max(Largest,amount),ReliableHigh+amount);
        }
    }
    private readonly Dictionary<int,ColdPlace?> places = new() { [0]=null };
    private sealed record History(Dictionary<string,Track> Tracks, HashSet<string> Milestones);
    private readonly Dictionary<int,History> paths = new() { [0]=new(new(),new()) };

    // Whole messages only. A menu item, a fragment or a number reaching zero
    // is not sufficient evidence of a terminal outcome.
    private static OutcomeKind Meaning(string line) => line switch
    {
        "YOU WIN" or "YOU WON" or "VICTORY" or "GAME COMPLETE" or "GAME COMPLETED"
            or "YOU HAVE WON" => OutcomeKind.Victory,
        "YOU DIED" or "YOU ARE DEAD" or "LIFE LOST" or "YOU HAVE DIED" => OutcomeKind.Death,
        "DEFEAT" or "YOU LOST" or "YOU LOSE" => OutcomeKind.Defeat,
        "LEVEL COMPLETE" or "STAGE COMPLETE" or "MISSION COMPLETE" or "CHECKPOINT REACHED" or "CHECKPOINT"
            or "LEVEL COMPLETED" or "STAGE CLEARED" => OutcomeKind.Progress,
        _ => OutcomeKind.Unknown
    };

    private static IEnumerable<string> Messages(OutcomeFrame f) => f.Lines
        .Select(s=>string.Join(' ',s.ToUpperInvariant().Split(' ',StringSplitOptions.RemoveEmptyEntries))
            .TrimEnd('!','.')).Distinct();

    public static OutcomeKind Stable(OutcomeFrame end,OutcomeFrame later)
    {
        var a=Messages(end).ToArray();
        var b=Messages(later).ToArray();
        var signs=a.Concat(b).Select(Meaning).Where(k=>k!=OutcomeKind.Unknown).Distinct().ToArray();
        if(signs.Contains(OutcomeKind.Victory) &&
           (signs.Contains(OutcomeKind.Death) || signs.Contains(OutcomeKind.Defeat))) return OutcomeKind.Conflict;
        var common=a.Intersect(b).Select(Meaning).ToArray();
        foreach(var k in new[]{OutcomeKind.Death,OutcomeKind.Defeat,OutcomeKind.Victory,OutcomeKind.Progress})
            if(common.Contains(k)) return k;
        return OutcomeKind.Unknown;
    }

    public OutcomeReading Observe(int id,int parent,OutcomeWindow window)
    {
        if(id<=parent || paths.ContainsKey(id) || !paths.TryGetValue(parent,out var prior))
            throw new ArgumentException("Expected a new child of a known observation.");
        var path=new History(new(prior.Tracks),new(prior.Milestones));
        var place=window.Place==null ? places[parent] : ColdPlace.Advance(places[parent],window.Place);
        places.Add(id,place);
        paths.Add(id,path);
        var (before,end,later,controls,returned)=window;
        var kind=Stable(end,later);
        bool shared=kind!=OutcomeKind.Unknown && controls.Any(c=>Stable(c,c)==kind);
        if(kind!=OutcomeKind.Conflict && Stable(before,before)==kind) kind=OutcomeKind.Unknown;
        var gains=new List<string>();
        var credits=new List<RewardCredit>();
        var unverified=new List<string>();
        bool promising=false;
        bool loss=false;
        foreach(var (key,start) in before.Counters)
        {
            if(!end.Counters.TryGetValue(key,out long value) || !later.Counters.TryGetValue(key,out long after)) continue;
            bool HeldAt(long baseline) => controls.Length>0 &&
                controls.All(c=>c.Counters.TryGetValue(key,out long passive) && passive==baseline);
            bool isolated=HeldAt(start);
            var old=path.Tracks.GetValueOrDefault(key,new Track(start,0));
            if(old.ReliableHigh is decimal reliable && value<old.High &&
                value>=reliable && !old.Outlier(value-reliable))
            {
                // Back on the original scale. Do not earn anything for the
                // correction or discard progress from before the bad reading.
                path.Tracks[key]=old with { High=value,ReliableHigh=null,Pending=null };
                continue;
            }
            if(old.Outlier((decimal)value-old.High) || old.Outlier((decimal)after-Math.Max(old.High,value)))
            {
                unverified.Add(key);
                // Never rebase on a forecast or a one-frame spike. If the new
                // baseline persists, subsequent ordinary deltas remain usable.
                path.Tracks[key]=value==after && old.Outlier((decimal)value-old.High)
                    ? old with { High=value,ReliableHigh=old.ReliableHigh??old.High,Pending=null }
                    : old with { Pending=null };
                continue;
            }
            if(old.Pending is {} pending)
            {
                path.Tracks[key]=old=old with { Pending=null };
                bool continuous=start==pending.End && value>=start && after>=value;
                if(continuous && value>=pending.Target)
                {
                    old=old.Credit(key,pending.Action,old.High,pending.Target,credits);
                    // The omission includes the earlier payoff. Only the excess
                    // over that common baseline can belong to the new input.
                    if(HeldAt(pending.Target))
                    {
                        if(value>pending.Target && after==value)
                            old=old.Credit(key,id,pending.Target,value,credits);
                        else if(after>value)
                            old=old with { Pending=new(id,value,after,ForecastEdges) };
                    }
                    // Skip unattributed drift, retaining the baseline of a new forecast.
                    path.Tracks[key]=old.Pending==null ? old with { High=value } : old;
                    if(old.Advances>=2) gains.Add(key);
                    promising=true;
                    continue;
                }
                // A short action may finish before the predicted payoff. Keep
                // its source only while omission still predicts the same target.
                if(continuous && pending.Remaining>1 && after==pending.Target &&
                    controls.All(c=>c.Counters.TryGetValue(key,out long v) && v>=start && v<=after) &&
                    controls.Any(c=>c.Counters[key]==after))
                {
                    path.Tracks[key]=old with { Pending=pending with { End=value,Remaining=pending.Remaining-1 } };
                    promising=true;
                    continue;
                }
            }
            if(value<old.High || after<value)
            {
                path.Tracks[key]=new(Math.Max(old.High,value),0);
                if(isolated && value<start && after==value && start>0 && value==start-1) loss=true;
                continue;
            }
            if(!isolated) continue;
            if(value<start && after==value && start>0 && value==start-1) loss=true;
            if(after>value && value>=start && after>old.High)
            {
                path.Tracks[key]=old with {High=Math.Max(start,old.High),Pending=new(id,value,after,ForecastEdges)};
                promising=true;
                continue;
            }
            if(value<=start || value<=old.High || after!=value) continue;
            path.Tracks[key]=old.Credit(key,id,start,value,credits);
            promising=true;
            if(old.Advances>=1) gains.Add(key);
        }
        // Missing observations break continuity.
        foreach(var (key,track) in prior.Tracks)
            if(track.Pending!=null && path.Tracks[key]==track)
                path.Tracks[key]=track with {Pending=null};
        bool milestone=kind==OutcomeKind.Progress && !shared;
        if(milestone)
            foreach(string message in Messages(end).Intersect(Messages(later)).Where(s=>Meaning(s)==OutcomeKind.Progress))
                path.Milestones.Add(message);
        double score=path.Milestones.Count*2.0+path.Tracks.Values.Sum(t=>Math.Log2(Math.Max(1,t.Advances)));
        if(kind==OutcomeKind.Conflict || (kind==OutcomeKind.Victory && loss && returned))
            return new(OutcomeKind.Conflict,"incompatible endpoint evidence",0,[],shared);
        OutcomeReading WithRewards(OutcomeReading reading) => reading with
        {
            Milestones=path.Milestones.Count,
            Credits=credits.ToArray(),
            UnverifiedCounters=unverified.ToArray(),
            // Only compare like-for-like endpoints. A recovered reading supports
            // the route, but the unobserved interval earns no new reward.
            StableCounters=path.Tracks.Count(t=>t.Value.Advances>=2 && t.Value.ReliableHigh==null &&
                t.Value.Pending==null && before.Counters.ContainsKey(t.Key) &&
                end.Counters.TryGetValue(t.Key,out long current) && current==t.Value.High &&
                later.Counters.TryGetValue(t.Key,out long followUp) && followUp==current),
            Retained=place?.Retained??0,Frontier=place?.Frontier??0,
            Rewards=path.Tracks.Where(t=>t.Value.Advances>=2).ToDictionary(t=>t.Key,t=>t.Value.Earned)
        };
        if(kind is OutcomeKind.Death or OutcomeKind.Defeat or OutcomeKind.Victory)
            return WithRewards(new(kind,"persistent result message",score,[],shared));
        if(loss && returned)
            return new(OutcomeKind.PossibleDeath,"unit loss and return to an earlier view",0,[],false);
        bool advance=milestone || gains.Count>0;
        int area=place?.Covered??0;
        return WithRewards(new(advance ? OutcomeKind.Progress : OutcomeKind.Unknown,
            milestone ? "persistent milestone" : advance ? "repeated counter gains versus omission" :
            promising ? "counter candidate" : "no confirmed advance",score,gains.ToArray(),shared)
            { Territory=area,Promising=promising || area>(places[parent]?.Covered??0) ||
                (place?.Frontier??0)>(places[parent]?.Frontier??0) });
    }
}
