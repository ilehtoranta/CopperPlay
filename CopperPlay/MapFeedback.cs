namespace CopperPlay;

// Advisory only. A map index is an ordinal in a selected path, never a save-state
// identity, elapsed time, world distance or proof of level completion.
public sealed record PlaceProgress(string Status,int? At,int Best,int SinceAdvance,bool Stuck);

public sealed class MapFeedback
{
    readonly string scope;
    readonly PlaceIndex map;
    readonly Queue<CourseFrame> history = new();
    readonly Queue<int?> votes = new();
    int last=-1, best=-1, advanced, evidence=-1;

    public MapFeedback(string scope,IReadOnlyList<CourseFrame> reference,IReadOnlyList<int> regionStarts)
    {
        this.scope=scope;
        map=new(scope,reference,regionStarts);
    }

    public PlaceProgress Observe(string key, int field, CourseFrame sample)
    {
        if(scope!=key) throw new ArgumentException("Map scope changed.");
        if(field<=last) throw new ArgumentOutOfRangeException(nameof(field));
        if(sample.Pixels.Length!=6144) throw new ArgumentException("Expected 96x64.");
        if(last<0 || field-last>64)
        {
            history.Clear();
            votes.Clear();
            advanced=field;
            evidence=-1;
        }
        last=field;
        history.Enqueue(new((int[])sample.Pixels.Clone()));
        if(history.Count>PlaceIndex.Window) history.Dequeue();
        var match=map.Locate(key,history.ToArray());
        var candidate=match.Status=="suggestion" ? match.Candidate : null;
        votes.Enqueue(candidate);
        if(votes.Count>5) votes.Dequeue();
        var valid=votes.OfType<int>().Order().ToArray();
        int? at=null;
        if(candidate.HasValue && valid.Length>=3 && valid[^1]==valid[0])
        {
            at=valid[valid.Length/2];
            if(evidence<0 || field-evidence>64) advanced=field;
            evidence=field;
            if(best<0 || at>best)
            {
                best=at.Value;
                advanced=field;
            }
        }
        int elapsed=field-advanced;
        return new(at.HasValue?"tracked":match.Status=="suggestion"?"pending":match.Status,
                   at,best,elapsed,at.HasValue && elapsed>=128);
    }
}
