namespace CopperPlay;

public sealed record SoundEvidence(string Signature,int Parents,int Shared,int Advance,int Setback,
    int Changed,string[] Controls)
{
    // At most one vote per independent fork. Conflicting or sparse evidence
    // stays neutral, even when a sound is particularly loud or frequent.
    public double Weight => Advance+Setback<2 || 2*(Advance+Setback)<Parents ? 0 :
        Advance>=3*Setback+2 ? 1 : Setback>=3*Advance+2 ? -1 : 0;
}

public sealed class SoundMemory
{
    private sealed class Cluster(string key,byte[] bins)
    {
        public readonly string Key=key;
        public readonly byte[] Bins=bins;
        public readonly Dictionary<int,(bool good,bool bad,bool change)> Votes=[];
        public readonly HashSet<int> Shared=[];
        public readonly HashSet<string> Controls=[];
        public SoundEvidence Summary()=>new(Key,Votes.Count,Shared.Count,
            Votes.Values.Count(v=>v.good && !v.bad),Votes.Values.Count(v=>v.bad && !v.good),
            Votes.Values.Count(v=>v.change),Controls.Take(4).ToArray());
    }

    private readonly List<Cluster> clusters=[];
    private readonly Dictionary<string,Cluster> exact=[];
    private Cluster? Find(string key,bool create)
    {
        if(exact.TryGetValue(key,out var hit)) return hit;
        var bins=Convert.FromHexString(key);
        Cluster? best=null;
        int distance=61;
        foreach(var c in clusters)
        {
            int sum=0;
            for(int j=0;j<8;j++) sum+=Math.Abs(bins[j]-c.Bins[j]);
            if(sum<distance){ best=c; distance=sum; }
        }
        if(best==null && create && clusters.Count<128)
        {
            best=new(key,bins);
            clusters.Add(best);
        }
        if(best!=null) exact[key]=best;
        return best;
    }

    internal void Record(SoundCue cue,int parent,string control,int direction,bool changed)
    {
        var c=Find(cue.Signature,true);
        if(c==null) return;
        if(cue.Shared){ c.Shared.Add(parent); return; }
        c.Controls.Add(control);
        var old=c.Votes.GetValueOrDefault(parent);
        c.Votes[parent]=(old.good || direction>0,old.bad || direction<0,old.change || changed);
    }

    public SoundEvidence[] Evidence()=>clusters.Select(c=>c.Summary()).ToArray();

    public double Bias(SoundCue[] cues,int through)
    {
        double value=0;
        foreach(var cue in cues)
            if(!cue.Shared && cue.Field<=through && Find(cue.Signature,false) is {} c)
                value+=c.Summary().Weight;
        return Math.Clamp(value,-1,1);
    }
}

public sealed partial class EpisodeSearch<T>
{
    // Rebuild from checkpointed observations so pruning a branch also
    // removes its outcome evidence. Never train on an unplayed preview.
    public SoundMemory Sounds()=>Sounds(Consequences());

    private SoundMemory Sounds(Consequence[] consequences)
    {
        var memory=new SoundMemory();
        var votes=consequences.GroupBy(f=>f.Event).ToDictionary(g=>g.Key,g=>Math.Sign(g.Sum(f=>f.Direction)));
        for(int i=1;i<Positions.Count;i++)
        {
            var n=Positions[i];
            if(n.Result.Sounds.Length==0 || n.Action!.RestoresControl) continue;
            var p=Positions[n.Parent].Previews.FirstOrDefault(x=>x.Control==n.Action.Control &&
                x.Target==n.Action.Target && n.Action.Hold?.Fields==x.Fields);
            int direction=votes.GetValueOrDefault(i);
            foreach(var cue in n.Result.Sounds)
            {
                int vote=cue.Field<=n.Result.Elapsed ? direction : 0;
                if(vote==0 && p!=null && p.Sounds.Any(s=>!s.Shared && s.Signature==cue.Signature))
                    vote=p.Assessment switch { "unstable"=>-1,"aligned gain"=>1,_=>0 };
                memory.Record(cue,n.Parent,n.Action.Control+"/"+n.Action.Target,vote,n.Effects.Length>0);
            }
        }
        return memory;
    }
}
