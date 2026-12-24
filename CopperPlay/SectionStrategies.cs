namespace CopperPlay;

// A replacement changes held sets in existing slots. This keeps every
// observation deadline, the number of handoff anchors and the suffix intact.
internal static class SectionStrategies
{
    internal sealed record Edit(int Start,InputSegment[] Sequence,double Priority)
    {
        public void Apply(InputSegment[] plan)
        {
            for(int i=0;i<Sequence.Length;i++)
                plan[Start+i]=plan[Start+i] with {Held=Sequence[i].Held};
        }
    }

    // Test a section-wide policy: maintain a held set through brief,
    // recurring interruptions. Group identical transitions so unrelated
    // controls are never suppressed by the same experiment.
    public static InputSegment[]? Sustain(InputSegment[] plan,int editable,int round)
    {
        static string Key(InputSegment a)=>System.Text.Json.JsonSerializer.Serialize(a.Held.Order(StringComparer.Ordinal));
        var patterns=Enumerable.Range(1,editable-2)
            .Where(i=>plan[i-1].Held.Length>0 && plan[i].Held.Length>0 &&
                plan[i].Fields<=Math.Min(plan[i-1].Fields,plan[i+1].Fields) &&
                !DemonstrationPolicy.Same(plan[i-1],plan[i]) &&
                DemonstrationPolicy.Same(plan[i-1],plan[i+1]))
            .GroupBy(i=>(Key(plan[i-1]),Key(plan[i])))
            .Where(g=>g.Count()>=2)
            .OrderByDescending(g=>g.Sum(i=>plan[i].Fields)).ToArray();
        if(patterns.Length==0) return null;
        var trial=plan.ToArray();
        foreach(var i in patterns[Math.Max(0,round)%patterns.Length])
            trial[i]=plan[i] with {Held=plan[i-1].Held};
        return trial;
    }

    public static IEnumerable<Edit> Alternatives(InputSegment[] plan,int editable,int round,
        int[] times,PaceObservation[] samples,PaceTrace trace)
    {
        int[] ends=new int[editable+1];
        for(int i=0;i<editable;i++) ends[i+1]=ends[i]+plan[i].Fields;
        int At(int time)=>Math.Max(0,Array.FindLastIndex(times,t=>t<=time));
        // Compare local examples with a similar approach. Rank improvement
        // relative to entry so an already fast entry alone cannot win.
        int width=3+Math.Max(0,round)%3;
        List<(int Start,double Change,double Level,int Entry)> windows=[];
        for(int start=1;start+width<=editable;start++)
        {
            if(ends[start]<times[0]) continue;
            int first=At(ends[start]),last=At(ends[start+width]);
            if(last<=first || trace.Values[first] is not long entry) continue;
            double sum=0;
            int fields=0;
            for(int j=first+1;j<=last;j++)
            {
                if(trace.Values[j-1] is not long a || trace.Values[j] is not long b) continue;
                int dt=times[j]-times[j-1];
                sum+=dt*.5*(a+b);
                fields+=dt;
            }
            if(fields<.75*(times[last]-times[first])) continue;
            windows.Add((start,(sum/fields-entry)/trace.Extent,sum/fields/trace.Extent,first));
        }
        List<Edit> edits=[];
        foreach(var target in windows)
        {
            Edit? best=null;
            foreach(var donor in windows)
            {
                if(Math.Abs(target.Start-donor.Start)<width || donor.Change<=target.Change ||
                   donor.Level<=target.Level) continue;
                double distance=Journey.Error(samples[donor.Entry].Picture,samples[target.Entry].Picture);
                if(!(distance<=.06)) continue;
                var seq=plan[donor.Start..(donor.Start+width)];
                if(seq.All(a=>DemonstrationPolicy.Same(seq[0],a))) continue;
                int changed=0;
                for(int i=0;i<width;i++)
                    if(!DemonstrationPolicy.Same(seq[i],plan[target.Start+i])) changed++;
                if(changed<2) continue;
                double priority=donor.Change-target.Change+donor.Level-target.Level-distance;
                if(priority>0 && (best==null || priority>best.Priority)) best=new(target.Start,seq,priority);
            }
            if(best!=null) edits.Add(best);
        }

        // Partition by elapsed time, not decision count. Rotate the first
        // region each round and keep the two replacements disjoint.
        var ranked=edits.OrderByDescending(e=>e.Priority).ToArray();
        if(ranked.Length==0) yield break;
        int Region(Edit e)=>4*ends[e.Start]/ends[^1];
        var firstEdit=ranked.FirstOrDefault(e=>Region(e)==Math.Max(0,round)%4)??ranked[0];
        yield return firstEdit;
        var second=ranked.FirstOrDefault(e=>Math.Abs(e.Start-firstEdit.Start)>=width &&
            Region(e)!=Region(firstEdit));
        if(second!=null) yield return second;
    }
}
