namespace CopperPlay;

public enum OutcomeKind { Unknown, Progress, Death, Defeat, Victory, PossibleDeath, Conflict }
public sealed record OutcomeFrame(string[] Lines, Dictionary<string,long> Counters);
public sealed record OutcomeWindow(OutcomeFrame Before, OutcomeFrame End, OutcomeFrame Later,
    OutcomeFrame[] Omitted, bool ReturnedToEarlierView = false);
public sealed record OutcomeReading(OutcomeKind Kind, string Reason, double Progress,
    string[] Advances, bool Shared);

// One instance per search. History is inherited only from the actual parent, never siblings.
public sealed class ColdOutcomes
{
    private sealed record Track(long High, int Advances);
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
        paths.Add(id,path);
        var (before,end,later,controls,returned)=window;
        var kind=Stable(end,later);
        bool shared=kind!=OutcomeKind.Unknown && controls.Any(c=>Stable(c,c)==kind);
        if(kind!=OutcomeKind.Conflict && Stable(before,before)==kind) kind=OutcomeKind.Unknown;
        var gains=new List<string>();
        bool loss=false;
        foreach(var (key,start) in before.Counters)
        {
            if(!end.Counters.TryGetValue(key,out long value) || !later.Counters.TryGetValue(key,out long after)
                || controls.Length==0 || !controls.All(c=>c.Counters.TryGetValue(key,out long passive) && passive==start))
                continue;
            if(value<start && after==value && start>0 && value==start-1) loss=true;
            var old=path.Tracks.GetValueOrDefault(key,new Track(start,0));
            if(value<old.High || after<value)
            {
                // A reversible gauge must earn fresh support. Never reward revisiting its old peak.
                path.Tracks[key]=new(Math.Max(old.High,value),0);
                continue;
            }
            if(value<=start || value<=old.High || after!=value) continue;
            path.Tracks[key]=new(value,old.Advances+1);
            if(old.Advances>=1) gains.Add(key);
        }
        bool milestone=kind==OutcomeKind.Progress && !shared;
        if(milestone)
            foreach(string message in Messages(end).Intersect(Messages(later)).Where(s=>Meaning(s)==OutcomeKind.Progress))
                path.Milestones.Add(message);
        double score=path.Milestones.Count*2.0+path.Tracks.Values.Sum(t=>Math.Log2(Math.Max(1,t.Advances)));
        if(kind==OutcomeKind.Conflict || (kind==OutcomeKind.Victory && loss && returned))
            return new(OutcomeKind.Conflict,"incompatible endpoint evidence",0,[],shared);
        if(kind is OutcomeKind.Death or OutcomeKind.Defeat or OutcomeKind.Victory)
            return new(kind,"persistent result message",score,[],shared);
        if(loss && returned)
            return new(OutcomeKind.PossibleDeath,"unit loss and return to an earlier view",0,[],false);
        if(milestone || gains.Count>0)
            return new(OutcomeKind.Progress,milestone ? "persistent milestone" : "repeated counter gains versus omission",
                score,gains.ToArray(),shared);
        return new(OutcomeKind.Unknown,"no confirmed advance",score,[],shared);
    }
}
