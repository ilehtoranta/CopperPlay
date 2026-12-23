namespace CopperPlay;

public sealed record PracticeSearch(InputSegment[] Plan,double Baseline,double Score,int Trials,int Horizon)
{
    public bool Improved=>Score>Baseline+.025;

    // Reobserve by the first sampling point even when the best plan is one long hold.
    public (InputSegment First,InputSegment[]? Tail) Split(int feedbackLimit=InputMacro.MaxDuration)
    {
        int n=Math.Min(Plan[0].Fields,Math.Min(Horizon/3,Math.Max(1,feedbackLimit)));
        InputSegment[] tail=n==Plan[0].Fields ? Plan[1..] :
            [Plan[0] with {Fields=Plan[0].Fields-n},..Plan.Skip(1)];
        return (Plan[0] with {Fields=n},tail.Length==0 ? null : tail.Take(InputMacro.MaxSegments).ToArray());
    }
}

// Rollout must reset to the same origin and observe at the supplied absolute field offsets.
public static class TrajectoryOptimizer
{
    public const int Limit=8;

    public static PracticeSearch? Search(TrajectoryControl model,InputSegment[] proposal,
        IEnumerable<InputSegment> controls,InputSegment[]? tail,int remaining,
        Func<InputSegment[],int[],double[][]> rollout,CancellationToken cancel=default,ChangeForecast? forecast=null)
    {
        if(proposal.Length==0 || proposal.Any(s=>s.X!=0 || s.Y!=0) ||
            !model.Runs.Any(r=>r.Success) || !model.Runs.Any(r=>!r.Success)) return null;
        int horizon=Math.Min(remaining,forecast is {Warn:true} ? InputMacro.MaxDuration :
            3*Math.Clamp(proposal[0].Fields,12,40));
        if(horizon<12) return null;
        int[] times=[horizon/3,2*horizon/3,horizon];
        static string Key(InputSegment s)=>System.Text.Json.JsonSerializer.Serialize(s.Held.Order(StringComparer.Ordinal));
        var options=controls.Where(s=>s.X==0 && s.Y==0).Concat(proposal)
            .DistinctBy(Key).Where(s=>Key(s)!=Key(proposal[0])).Take(2).ToArray();
        if(options.Length==0 && tail is not {Length:>0}) return null;

        // Equal time windows, including short proposals whose final held state persists.
        InputSegment[] Fit(IEnumerable<InputSegment> source)
        {
            List<InputSegment> result=[];
            int left=horizon;
            foreach(var part in source)
            {
                int n=Math.Min(left,part.Fields);
                if(result.Count>0 && Key(result[^1])==Key(part))
                    result[^1]=part with {Fields=result[^1].Fields+n};
                else result.Add(part with {Fields=n});
                left-=n;
                if(left==0) break;
            }
            result[^1]=result[^1] with {Fields=result[^1].Fields+left};
            return result.ToArray();
        }

        HashSet<string> seen=[];
        var best=Fit(proposal);
        double high=double.NegativeInfinity;
        void Try(IEnumerable<InputSegment> source)
        {
            cancel.ThrowIfCancellationRequested();
            var plan=Fit(source);
            if(seen.Count>=Limit || !seen.Add(string.Join("/",plan.Select(p=>Key(p)+p.Fields)))) return;
            var pictures=rollout(plan,times);
            if(pictures.Length!=times.Length) throw new InvalidDataException("Incomplete practice rollout.");
            double score=0;
            for(int i=0;i<times.Length;i++)
                score+=(i+1)*Value(model,pictures[i])/6;
            if(score>high) (high,best)=(score,plan);
        }
        Try(best);
        double baseline=high;
        if(tail is {Length:>0} && tail.All(p=>p.X==0 && p.Y==0)) Try(tail);
        foreach(var option in options)
        {
            Try([option with {Fields=horizon}]);
            Try([option with {Fields=times[0]},..proposal]);
        }
        // Refine the winning sequence's first switch, including a return to the proposal.
        var elite=best;
        var next=elite.Length>1 ? elite[1] :
            Key(elite[0])!=Key(proposal[0]) ? proposal[0] : options.FirstOrDefault();
        if(next!=null)
        {
            int pivot=elite.Length>1 ? elite[0].Fields : times[0];
            int end=elite.Length>1 ? pivot+next.Fields : horizon;
            foreach(int n in new[]{pivot/2,(pivot+end)/2})
                if(n>0 && n<end)
                    Try([elite[0] with {Fields=n},next with {Fields=end-n},..elite.Skip(2)]);
        }
        return new(best,baseline,high,seen.Count,horizon);
    }

    // Compare the same short pulse before and after the predicted change.
    // Score only after both pulses have ended, at identical elapsed times.
    public static ResponseTrial[] CompareTiming(TrajectoryControl model,string source,double[] context,
        InputSegment held,IEnumerable<InputSegment> controls,Func<InputSegment[],int[],double[][]> rollout,
        CancellationToken cancel=default)
    {
        if(held.X!=0 || held.Y!=0 || !model.Runs.Any(r=>r.Success) || !model.Runs.Any(r=>!r.Success)) return [];
        const int lead=AnticipatoryControl.Lead, pulse=lead/2;
        double? Score(InputSegment[] plan)
        {
            cancel.ThrowIfCancellationRequested();
            var images=rollout(plan,[lead+pulse,2*lead]);
            if(images.Length!=2) throw new InvalidDataException("Incomplete timing trial.");
            double first=Value(model,images[0]),last=Value(model,images[1]);
            return first<=-1 || last<=-1 ? null : (first+2*last)/3;
        }
        var options=controls.Where(c=>c.X==0 && c.Y==0 && !ResponseMemory.Same(c,held))
            .DistinctBy(c=>KeyOf(c)).Take(2).ToArray();
        static string KeyOf(InputSegment c)=>System.Text.Json.JsonSerializer.Serialize(c.Held.Order());
        if(options.Length==0 || Score([held with {Fields=2*lead}]) is not double baseline) return [];
        List<ResponseTrial> trials=[];
        foreach(var option in options)
        {
            var response=option with {Fields=pulse};
            var early=Score([response,held with {Fields=2*lead-pulse}]);
            var delayed=Score([held with {Fields=lead},response,held with {Fields=lead-pulse}]);
            if(early.HasValue && delayed.HasValue)
                trials.Add(new(source,context,held,response,baseline,early.Value,delayed.Value));
        }
        return trials.ToArray();
    }

    // One nearest endpoint per episode. Balance classes and reject extrapolation.
    private static double Value(TrajectoryControl model,double[] picture)
    {
        double Support(bool success)=>model.Runs.Where(r=>r.Success==success).Average(r=>
            r.Steps.Max(s=>
            {
                if(s.Next.Length!=picture.Length || picture.Length==0) return 0d;
                double sum=0;
                for(int i=0;i<picture.Length;i++) sum+=Math.Pow(picture[i]-s.Next[i],2);
                double distance=Math.Sqrt(sum/picture.Length);
                return distance>.10 ? 0 : Math.Exp(-distance/.04);
            }));
        double good=Support(true),bad=Support(false);
        return good==0 && bad==0 ? -1 : good-bad;
    }
}
