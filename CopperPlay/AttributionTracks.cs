namespace CopperPlay;

// The first path supplies canonical IDs. Other paths can assign completely
// different numbers. Each binding is local to this one experiment.
internal sealed class AttributionTracks
{
    internal sealed record Binding(ObjectTrack Track,int Start,int[] Local);
    internal List<Binding> Bindings {get;}
    internal EncounterSample[][] Paths {get;}
    internal int LateCount {get;}

    internal static bool Same(ObjectTrack a,ObjectTrack b)=>a.Missing==0 && b.Missing==0 &&
        a.Color==b.Color && a.Area==b.Area && a.Width==b.Width && a.Height==b.Height &&
        a.X==b.X && a.Y==b.Y;

    // Paths come in contrast pairs. Follow-ups can share the same binding
    // pass with the original trial, but only before the proposed contact.
    internal static List<Binding> Bind(AttributionTrial trial,int start,int limit=int.MaxValue)
    {
        var raw=trial.Paths;
        List<Binding> bindings=[];
        var anchor=start==0 ? trial.Origin : raw[0][start-1].Objects;
        var previous=start<2 ? trial.Origin : raw[0][start-2].Objects;
        foreach(var o in anchor.Where(o=>o.Missing==0 && o.Samples>=2 &&
            previous.Any(t=>t.Missing==0 && o.Continues(t))))
            bindings.Add(new(o,start,Enumerable.Repeat(o.Id,raw.Length).ToArray()));

        // Only bind an arrival if two consecutive visible observations
        // agree exactly and uniquely across all paths. Stop before
        // the first outcome split to avoid using the effect as identity.
        for(int i=start;i<trial.Times.Length-1 && trial.Times[i]<limit;i++)
        {
            bool split=false;
            for(int p=0;p<raw.Length;p+=2)
                if(Math.Abs(raw[p][i].Pace!.Value-raw[p+1][i].Pace!.Value)>=.025) split=true;
            if(split) break;
            if(i==0) continue;
            foreach(var o in raw[0][i].Objects.Where(t=>t.Samples==2 && t.Missing==0))
            {
                var old=raw[0][i-1].Objects.FirstOrDefault(t=>t.Id==o.Id && t.Missing==0 && t.Samples==1);
                if(old==null || !o.Continues(old)) continue;
                int[] ids=new int[raw.Length];
                int p=0;
                for(;p<raw.Length;p++)
                {
                    var path=raw[p];
                    var matches=path[i].Objects.Where(t=>Same(o,t)).ToArray();
                    var prior=path[i-1].Objects.Where(t=>Same(old,t)).ToArray();
                    if(matches.Length!=1 || prior.Length!=1 || matches[0].Samples!=2 ||
                        prior[0].Samples!=1 || prior[0].Id!=matches[0].Id ||
                        bindings.Any(b=>b.Local[p]==matches[0].Id)) break;
                    ids[p]=matches[0].Id;
                }
                if(p==raw.Length) bindings.Add(new(o,i+1,ids));
            }
        }
        return bindings;
    }

    public AttributionTracks(AttributionTrial trial,int start)
    {
        var raw=trial.Paths;
        Bindings=Bind(trial,start);
        LateCount=Bindings.Count(b=>b.Start>start);
        Paths=new EncounterSample[4][];
        for(int p=0;p<4;p++)
        {
            var map=Bindings.ToDictionary(b=>b.Local[p]);
            Paths[p]=raw[p].Select((s,k)=>s with
            {
                Objects=s.Objects.Where(o=>o.Missing==0 && map.TryGetValue(o.Id,out var b) && k>=b.Start-1)
                    .Select(o=>o with {Id=map[o.Id].Track.Id}).ToArray(),
                Additional=s.Additional.Where(o=>map.TryGetValue(o.Id,out var b) && k>=b.Start)
                    .Select(o=>o with {Id=map[o.Id].Track.Id}).ToArray()
            }).ToArray();
        }
    }
}
