namespace CopperPlay;

// Event is the suspected cause. Observed is where later evidence became
// sufficient. Fork is a simulator history, never a visual approximation.
public sealed record Consequence(int Event,int Observed,int Fork,int Direction,string Evidence);

public sealed partial class EpisodeSearch<T>
{
    private const string RecoveryReason="recover at earlier fork";

    public Consequence[] Consequences()
    {
        var facts=new List<Consequence>();
        var lost=new Consequence?[Positions.Count];
        var silent=new int[Positions.Count];
        var repairs=new int[Positions.Count];
        for(int i=1;i<Positions.Count;i++)
        {
            var n=Positions[i];
            int parent=n.Parent;
            if(n.Result.SceneChange || n.Review!=null) continue;
            bool repair=n.Action!.RestoresControl;
            double gain=Progress(i);
            if(Math.Abs(gain)>.2)
                facts.Add(new(i,i,parent,Math.Sign(gain),"relative route displacement"));
            if(n.Effects.Length==0 && gain<=0)
            {
                silent[i]=silent[parent]+(repair ? 0 : 1);
                repairs[i]=repairs[parent]+(repair ? 1 : 0);
                if(silent[i]>=4 && repairs[i]>=2 && (silent[parent]<4 || repairs[parent]<2))
                {
                    int first=i;
                    while(Positions[first].Parent>0 && silent[Positions[first].Parent]>0)
                        first=Positions[first].Parent;
                    facts.Add(new(first,i,Positions[first].Parent,-1,"repeated repairs without world response"));
                }
            }

            // Compare the range reachable under different controls, regardless
            // of whether a larger or smaller reading would be desirable.
            lost[i]=lost[parent];
            if(repair || n.Visual==null) continue;
            foreach(var field in n.Visual.Indicators)
            {
                if(field.Missing!=0 || field.Changes<2) continue;
                string key=$"response {field.Kind} {field.X},{field.Y}";
                // A rewind is a sibling of the failed action. Compare its
                // measured menu to the fork, without inheriting the loss.
                var retry=n.Reason==RecoveryReason && facts.Any(f=>f.Direction<0 &&
                    f.Fork==parent && f.Evidence==key);
                if(lost[i]!=null && lost[i]!.Evidence!=key) continue;
                double Spread(int id)
                {
                    double min=double.MaxValue,max=double.MinValue;
                    int probes=0;
                    foreach(var p in Positions[id].Previews)
                    foreach(var d in p.Indicators)
                    {
                        if(d.Kind!=field.Kind || d.X!=field.X || d.Y!=field.Y) continue;
                        min=Math.Min(min,Math.Min(d.Actual,d.Idle));
                        max=Math.Max(max,Math.Max(d.Actual,d.Idle));
                        probes++;
                        break;
                    }
                    return probes>=2 ? max-min : 0;
                }
                if(retry && Spread(parent)>0 && Spread(i)>=Spread(parent)*.6)
                {
                    facts.Add(new(i,i,parent,1,"alternative retained "+key));
                    break;
                }
                if(lost[i] is {} previous)
                {
                    if(Spread(i)>=Spread(previous.Fork)*.6)
                    {
                        facts.Add(new(i,i,parent,1,"restored "+key));
                        lost[i]=null;
                    }
                    break;
                }
                if(gain>.2 || n.Previews.Length==0) continue;
                var path=new List<int>();
                for(int j=i;j>=0 && path.Count<14;j=Positions[j].Parent)
                {
                    var q=Positions[j];
                    if(q.Review!=null || q.Result.SceneChange ||
                        q.Visual?.Indicators.Any(f=>f.Missing==0 && VisualMemory.SameField(field,f))!=true) break;
                    path.Add(j);
                }
                if(path.Count<6) continue;
                var recent=path.Take(3).ToArray();
                if(recent.Select(j=>Positions[j].Action!.Target).Distinct().Count()<2) continue;
                var earlier=path.Skip(3).Select(j=>(id:j,width:Spread(j))).ToArray();
                double scale=earlier.Select(e=>e.width).OrderDescending().Skip(1).First();
                if(scale<4) continue;
                var widths=recent.Select(Spread).ToArray();
                if(widths.Count(w=>w>0)<2 || widths.Max()>scale*.25) continue;
                var values=recent.Select(j=>Positions[j].Visual!.Indicators.First(f=>
                    f.Missing==0 && VisualMemory.SameField(field,f)).Value).ToArray();
                if(values.Max()-(double)values.Min()>scale*.25) continue;
                int fork=earlier.First(e=>e.width>=scale*.6).id;
                int cause=path[path.IndexOf(fork)-1];
                var fact=new Consequence(cause,i,fork,-1,key);
                facts.Add(fact);
                lost[i]=fact;
                break;
            }
        }
        return facts.ToArray();
    }

    private ExperimentRequest<T>? Recover(int maxDepth,Consequence[] facts,ILookup<int,Position<T>> children)
    {
        int tip=Positions.Count-1;
        // A lazy survey can reveal the loss after another branch has
        // advanced. Allow one retry within the normal rollout horizon.
        var loss=facts.LastOrDefault(f=>f.Observed>tip-Horizon && f.Direction<0 &&
            (f.Observed==tip || f.Event!=f.Observed));
        if(loss==null) return null;
        for(int i=loss.Observed+1;i<=tip;i++)
            if(Positions[i].Reason==RecoveryReason ||
                facts.Any(f=>f.Observed==i && f.Direction>0 && f.Evidence=="restored "+loss.Evidence))
                return null;
        var failed=Positions[loss.Event].Action!;
        for(int j=loss.Fork,depth=0;j>=0 && depth<4;j=Positions[j].Parent,depth++)
        {
            var fork=Positions[j];
            if(fork.Review!=null || fork.Result.SceneChange) break;
            if(fork.Depth>=maxDepth || fork.Choices==null || children[j].Any(c=>c.Reason==RecoveryReason)) continue;
            var alternative=fork.Choices.Where(a=>!a.RestoresControl &&
                !children[j].Any(c=>SameIntent(a,c.Action!)))
                .OrderByDescending(a=>a.Control!=failed.Control || a.Target!=failed.Target)
                .ThenByDescending(a=>fork.Previews.Any(p=>p.Control==a.Control && p.Target==a.Target &&
                    p.Assessment!="unstable" && p.Indicators.Length>0))
                .ThenByDescending(a=>fork.Previews.FirstOrDefault(p=>p.Control==a.Control &&
                    p.Target==a.Target)?.Advantage ?? 0)
                .ThenBy(a=>a.Hold?.Fields ?? 0).FirstOrDefault();
            if(alternative!=null) return new(j,alternative,RecoveryReason);
        }
        return null;
    }
}
