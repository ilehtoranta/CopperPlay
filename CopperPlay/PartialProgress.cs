namespace CopperPlay;

// Each anchor describes the picture BEFORE the associated input.
public sealed record PaceAnchor(int Fields,double[] Picture,InputSegment Input);
public sealed record PaceRun(string Id,string Section,PaceAnchor[] Anchors);
public sealed record PaceLesson(InputSegment Input,int Fields,int OtherFields,int Sources);

public sealed partial class PartialProgress
{
    public const int Limit=12, Samples=128;
    public List<PaceRun> Runs {get;init;}=[];

    public bool Learn(string id,string section,IReadOnlyList<ControlTransition> steps)
    {
        if(steps.Count<5 || Runs.Any(r=>r.Id==id)) return false;
        int elapsed=0;
        List<PaceAnchor> anchors=[];
        // Skip the terminal transition and its immediate predecessor. Keep the
        // beginning even on attempts too long for the outcome predictor.
        int count=steps.Count-2;
        for(int i=0;i<count;i++)
        {
            var s=steps[i];
            if(count<=Samples || i==0 || i*Samples/count!=(i-1)*Samples/count)
                anchors.Add(new(elapsed,s.State[..s.Next.Length],s.Input));
            elapsed+=s.Input.Fields;
        }
        Runs.Add(new(id,section,anchors.ToArray()));
        if(Runs.Count>Limit)
        {
            // Reserve half the library for the strongest comparable pairs.
            // Retain peers so their lead remains independently measurable.
            var protectedIds=Runs.Select(r=>r.Section).Distinct()
                .SelectMany(scope=>Journey.Leaders(Runs,scope))
                .OrderByDescending(f=>f.Lead*Math.Min(12,f.Support)).Take(Limit/4)
                .SelectMany(f=>new[]{f.Source,f.Peer}).ToHashSet();
            Runs.RemoveAt(Runs.FindIndex(r=>!protectedIds.Contains(r.Id)));
        }
        return true;
    }

    private static double Distance(double[] a,double[] b)=>a.Length!=b.Length ?
        double.PositiveInfinity : ControlKnowledge.Change(a,b)/Math.Sqrt(a.Length);

    // Time alone cannot establish progress. Require a distinctive start and
    // two later, ordered visual landmarks on both routes.
    private static int Match(PaceAnchor[] route,double[] picture,MotionModel? model=null,MotionTrace? trace=null)
    {
        double Difference(int i)
        {
            double visual=Distance(route[i].Picture,picture);
            if(visual>=.030 || model==null || trace==null || trace.Fields==0) return visual;
            return visual+.5*model.Difference(picture,trace,MotionTrace.Before(route,i),route[i].Input);
        }
        int best=-1;
        double distance=.026;
        for(int i=0;i<route.Length;i++)
        {
            double d=Difference(i);
            if(d<distance) (best,distance)=(i,d);
        }
        if(best<0) return -1;
        for(int i=0;i<route.Length;i++)
            if(Math.Abs(route[i].Fields-route[best].Fields)>120 &&
                Difference(i)<=distance+.004) return -1;
        return best;
    }

    public PaceLesson? Suggest(string section,double[] picture,MotionModel? model=null,MotionTrace? trace=null)
    {
        var routes=Runs.Where(r=>r.Section==section)
            .Select(r=>(Route:r.Anchors,Start:Match(r.Anchors,picture,model,trace))).Where(r=>r.Start>=0).ToArray();
        if(routes.Length<2) return null;
        PaceLesson? best=null;
        foreach(var (route,start) in routes)
        {
            var first=route[start];
            if(first.Input.X!=0 || first.Input.Y!=0) continue;
            foreach(var (other,index) in routes)
            {
                if(route==other || ResponseMemory.Same(first.Input,other[index].Input) &&
                    first.Input.Fields==other[index].Input.Fields) continue;
                int mid=-1;
                for(int i=start+1;i<route.Length;i++)
                {
                    int elapsed=route[i].Fields-first.Fields;
                    if(elapsed>360) break;
                    if(elapsed<30 || Distance(first.Picture,route[i].Picture)<.04) continue;
                    int j=Match(other,route[i].Picture);
                    if(j<=index || Distance(other[index].Picture,other[j].Picture)<.04) continue;
                    if(mid<0) { mid=j; continue; }
                    if(j<=mid || Distance(other[mid].Picture,other[j].Picture)<.035) continue;
                    int slower=other[j].Fields-other[index].Fields;
                    if(slower<=600 && slower-elapsed>=Math.Max(12,slower*.15) &&
                       (best==null || slower-elapsed>best.OtherFields-best.Fields))
                        best=new(first.Input,elapsed,slower,2);
                    break;
                }
            }
        }
        return best;
    }
}
