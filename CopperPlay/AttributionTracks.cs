namespace CopperPlay;

// The first path supplies canonical IDs. Other paths can assign completely
// different numbers. Each binding is local to this one experiment.
internal sealed class AttributionTracks
{
    internal sealed record Binding(ObjectTrack Track,int Start,int[] Local);
    internal List<Binding> Bindings {get;}=[];
    internal EncounterSample[][] Paths {get;}
    internal int LateCount {get;}

    internal static bool Same(ObjectTrack a,ObjectTrack b)=>a.Missing==0 && b.Missing==0 &&
        a.Color==b.Color && a.Area==b.Area && a.Width==b.Width && a.Height==b.Height &&
        a.X==b.X && a.Y==b.Y;

    public AttributionTracks(AttributionTrial trial,int start)
    {
        var raw=trial.Paths;
        var anchor=start==0 ? trial.Origin : raw[0][start-1].Objects;
        var previous=start<2 ? trial.Origin : raw[0][start-2].Objects;
        foreach(var o in anchor.Where(o=>o.Missing==0 && o.Samples>=2 &&
            previous.Any(t=>t.Missing==0 && o.Continues(t))))
            Bindings.Add(new(o,start,[o.Id,o.Id,o.Id,o.Id]));
        int initial=Bindings.Count;

        // Only bind an arrival if two consecutive visible observations
        // agree exactly and uniquely across all four paths. Stop before
        // the first outcome split to avoid using the effect as identity.
        for(int i=Math.Max(1,start);i<trial.Times.Length-1;i++)
        {
            if(Math.Abs(raw[0][i].Pace!.Value-raw[1][i].Pace!.Value)>=.025 ||
               Math.Abs(raw[2][i].Pace!.Value-raw[3][i].Pace!.Value)>=.025) break;
            foreach(var o in raw[0][i].Objects.Where(t=>t.Samples==2 && t.Missing==0))
            {
                var old=raw[0][i-1].Objects.FirstOrDefault(t=>t.Id==o.Id && t.Missing==0 && t.Samples==1);
                if(old==null || !o.Continues(old)) continue;
                int[] ids=new int[4];
                int p=0;
                for(;p<4;p++)
                {
                    var path=raw[p];
                    var matches=path[i].Objects.Where(t=>Same(o,t)).ToArray();
                    var prior=path[i-1].Objects.Where(t=>Same(old,t)).ToArray();
                    if(matches.Length!=1 || prior.Length!=1 || matches[0].Samples!=2 ||
                        prior[0].Samples!=1 || prior[0].Id!=matches[0].Id ||
                        Bindings.Any(b=>b.Local[p]==matches[0].Id)) break;
                    ids[p]=matches[0].Id;
                }
                if(p==4) Bindings.Add(new(o,i+1,ids));
            }
        }
        LateCount=Bindings.Count-initial;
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