namespace CopperPlay;

// Ordinal pairs are hypotheses about shared progress, never completion evidence.
public sealed record JourneyMatch(int Left,int Right,double Error);
public sealed record Frontier(string Source,string Peer,int Lead,int Support,PaceAnchor[] Path)
{
    public int Fields=>Path[^1].Fields;
}

public static class Journey
{
    public static double Error(double[] a,double[] b)
    {
        if(a.Length==0 || a.Length!=b.Length) return double.PositiveInfinity;
        double sum=0;
        for(int i=0;i<a.Length;i++) sum+=(a[i]-b[i])*(a[i]-b[i]);
        return Math.Sqrt(sum/a.Length);
    }

    public static JourneyMatch[] Align(PaceAnchor[] a,PaceAnchor[] b)
    {
        if(a.Length==0 || b.Length==0 || Error(a[0].Picture,b[0].Picture)>.018) return [];
        // Reciprocal nearest neighbors, then a maximum-weight monotone chain.
        var left=new int[a.Length];
        var right=new int[b.Length];
        var x=Enumerable.Repeat(.018,a.Length).ToArray();
        var y=Enumerable.Repeat(.018,b.Length).ToArray();
        for(int i=1;i<a.Length;i++)
        for(int j=1;j<b.Length;j++)
        {
            double e=Error(a[i].Picture,b[j].Picture);
            if(e<x[i]) (x[i],left[i])=(e,j);
            if(e<y[j]) (y[j],right[j])=(e,i);
        }
        List<JourneyMatch> points=[new(0,0,0)];
        List<int> previous=[-1];
        List<double> score=[0];
        int best=0;
        for(int i=1;i<a.Length;i++)
        {
            int j=left[i];
            if(j==0 || right[j]!=i) continue;
            int parent=-1;
            double high=double.NegativeInfinity;
            for(int k=0;k<points.Count;k++)
            {
                var p=points[k];
                int da=a[i].Fields-a[p.Left].Fields,db=b[j].Fields-b[p.Right].Fields;
                if(Math.Min(da,db)<24 || Math.Max(da,db)>480 ||
                   Math.Max(da,db)>2.5*Math.Min(da,db) ||
                   Error(a[i].Picture,a[p.Left].Picture)<.012 ||
                   Error(b[j].Picture,b[p.Right].Picture)<.012) continue;
                double value=score[k]+1-x[i]*24-.25*Math.Abs(Math.Log((double)da/db));
                if(value>high) (high,parent)=(value,k);
            }
            if(parent<0) continue;
            previous.Add(parent);
            points.Add(new(i,j,x[i]));
            score.Add(high);
            if(high>score[best]) best=points.Count-1;
        }
        List<JourneyMatch> chain=[];
        for(int k=best;k>=0;k=previous[k]) chain.Add(points[k]);
        chain.Reverse();
        return chain.ToArray();
    }

    public static IEnumerable<Frontier> Leaders(IEnumerable<PaceRun> runs,string section)
    {
        var pool=runs.Where(r=>r.Section==section && r.Anchors.Length>=6 &&
            r.Anchors[0].Fields==0 && r.Anchors.All(a=>a.Input.X==0 && a.Input.Y==0) &&
            r.Anchors.Zip(r.Anchors.Skip(1),(a,b)=>a.Fields+a.Input.Fields==b.Fields).All(v=>v)).ToArray();
        for(int i=0;i<pool.Length;i++)
        for(int j=0;j<i;j++)
        {
            var a=pool[i];
            var b=pool[j];
            var chain=Align(a.Anchors,b.Anchors);
            for(int n=chain.Length-1;n>=4;n--)
            {
                var mark=chain[n];
                // Leave room for exploration before either recorded failure.
                if(mark.Left>=a.Anchors.Length-2 || mark.Right>=b.Anchors.Length-2) continue;
                var leads=chain[(n-2)..(n+1)].Select(m=>b.Anchors[m.Right].Fields-a.Anchors[m.Left].Fields).ToArray();
                if(leads.Any(d=>Math.Abs(d)<12 || Math.Sign(d)!=Math.Sign(leads[0]))) continue;
                bool first=leads[0]>0;
                var path=first ? a.Anchors[..(mark.Left+1)] : b.Anchors[..(mark.Right+1)];
                yield return new(first?a.Id:b.Id,first?b.Id:a.Id,leads.Min(d=>Math.Abs(d)),n,path);
                break;
            }
        }
    }

    public static Frontier? Best(IEnumerable<PaceRun> runs,string section,double[] current)=>
        Leaders(runs,section).Where(f=>Error(f.Path[0].Picture,current)<=.018)
            .OrderByDescending(f=>f.Lead*Math.Min(12,f.Support)).ThenByDescending(f=>f.Fields).FirstOrDefault();

    // Compare each candidate against the same fixed target including the
    // approach, so repeated small edits cannot move the objective.
    public static bool Tracks(PaceAnchor[] path,IReadOnlyList<double[]> after)
    {
        if(after.Count!=path.Length-1 || after.Count<4) return false;
        int near=0;
        for(int i=0;i<after.Count;i++)
        {
            double error=Error(path[i+1].Picture,after[i]);
            if(!double.IsFinite(error) || error>.075 || i>=after.Count-3 && error>.018) return false;
            if(error<=.026) near++;
        }
        return near*5>=after.Count*4;
    }

    public static double MomentumLoss(IReadOnlyList<MotionEstimate> baseline,IReadOnlyList<MotionEstimate> actual)
    {
        if(baseline.Count!=actual.Count) throw new ArgumentException();
        List<double> losses=[];
        for(int i=0;i<baseline.Count;i++)
        {
            var a=baseline[i];
            var b=actual[i];
            if(!a.Reliable || !b.Reliable || a.Scrolling || b.Scrolling || a.Speed<=0 || a.Stability<.5) continue;
            double relative=b.Speed*b.Stability/(a.Speed*a.Stability);
            losses.Add(a.X*b.X+a.Y*b.Y<0 ? 1 : Math.Clamp(1-relative,0,1));
        }
        return losses.Count<2 ? 0 : losses.Average();
    }

    public static IEnumerable<InputSegment[]> Experiments(InputSegment[] plan,int round)
    {
        if(plan.Length<4 || plan.Any(p=>p.X!=0 || p.Y!=0)) yield break;
        // Move the experiment upstream from the handoff on successive calls.
        int end=plan.Length-2-(round%((plan.Length-3)/4+1))*4;
        int begin=Math.Max(0,end-4);
        int index=Enumerable.Range(begin,end-begin).MaxBy(i=>plan[i].Fields);
        if(plan[index].Fields<4) yield break;
        var cut=plan.ToArray();
        cut[index]=plan[index] with {Fields=plan[index].Fields-Math.Max(1,plan[index].Fields/10)};
        yield return cut;
        int edge=Enumerable.Range(begin,end-begin).FirstOrDefault(i=>!plan[i].Held.SequenceEqual(plan[i+1].Held),-1);
        if(edge<0) yield break;
        var shift=cut.ToArray();
        shift[edge]=shift[edge] with {Held=plan[edge+1].Held};
        yield return shift;
    }
}
