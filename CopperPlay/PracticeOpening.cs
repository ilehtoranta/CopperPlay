namespace CopperPlay;

// Infer a candidate handoff from the verified route, never from a game name
// or a single picture. Zero means no confident separation.
public static class PracticeOpening
{
    public static int Detect(PerformanceMemory route)
    {
        if(!route.ValidChain() || route.Earlier is {Length:>0}) return 0;
        var steps=route.Steps;
        int end=0;
        for(int i=0;i<steps.Length;)
        {
            int start=i++;
            int still=0;
            while(i<steps.Length && steps[i].Outcome==steps[start].Outcome)
                still+=steps[i++].Input.Fields;
            if(i-start>=5 && still>=120) end=i;
        }
        if(end==0) return 0;
        const int window=8;
        // Allow a short transition (loading, fades or countdown). Require
        // new pictures and changing controls over a sustained interval.
        for(int i=end;i<=steps.Length-window && i<end+16;i++)
        {
            var active=steps[i..(i+window)];
            if(active.Sum(s=>s.Input.Fields)<90 ||
                active.Select(s=>s.Outcome).Distinct().Count()!=window ||
                steps[(i-4)..i].Any(s=>s.Outcome==active[0].Outcome)) continue;
            var controls=active.Select(s=>s.Input).ToArray();
            if(controls.Zip(controls.Skip(1),(a,b)=>a.X!=b.X || a.Y!=b.Y ||
                !a.Held.Order().SequenceEqual(b.Held.Order())).Count(changed=>changed)>=2)
                return i+1;
        }
        return 0;
    }
}
