namespace CopperPlay;

public sealed record SectionScore(int Boundary,int Shift,double Coverage,double GainFields,
    double[] QuarterGains,bool OnRoute,bool Accepted)
{
    public string Strategy {get;init;}="timing";
    public int[] ChangedControls {get;init;}=[];
    public SectionAdjustment[] Adjustments {get;init;}=[];
    public int? ParentTrial {get;init;}
    public int? ComparedWith {get;internal set;}
    public int? AdjustmentIndex {get;internal set;}
    public RouteProgress? Progress {get;init;}
    public int Supported {get;init;}
    public int Avoided {get;init;}
}
public sealed record SectionSearchResult(InputSegment[] Plan,SectionScore[] Trials,SectionScore? Winner)
{
    public ExtendedResult? Extension {get;init;}
}

// Compare at the same clock positions, even when control boundaries move.
// The suffix beyond the editable prefix acts as a delayed outcome test.
public static class SectionSearch
{
    // A faster branch may see an earlier landmark at a different clock
    // position. Match locally in order, never jumping over a long detour.
    internal static bool Tracks(PaceObservation[] before,PaceObservation[] after)
    {
        int near=0,last=0;
        for(int i=0;i<before.Length;i++)
        {
            double best=double.PositiveInfinity;
            int match=last;
            for(int j=Math.Max(last,i-2);j<=Math.Min(i+2,before.Length-1);j++)
            {
                double error=Journey.Error(before[j].Picture,after[i].Picture);
                if(error<best || error==best && Math.Abs(i-j)<Math.Abs(i-match))
                    (best,match)=(error,j);
            }
            if(best>.075) return false;
            if(best<=.026) near++;
            last=match;
        }
        // Keep a comparable handoff. The host checks the original anchors
        // separately before saving any executable prefix.
        return last>=before.Length-2 && near*5>=before.Length*4 &&
            Journey.Error(before[^1].Picture,after[^1].Picture)<=.045;
    }

    public static SectionSearchResult Optimize(InputSegment[] plan,int editable,int round,
        Func<InputSegment[],int[],PaceObservation[]> simulate,CancellationToken cancel=default)=>
        Search(plan,editable,round,simulate,null,cancel);

    public static SectionSearchResult Explore(InputSegment[] plan,int editable,int round,
        Func<InputSegment[],int[],SectionPilot?,PaceObservation[]> simulate,CancellationToken cancel=default,AdjustmentSession? learning=null)=>
        Search(plan,editable,round,(p,t)=>simulate(p,t,null),simulate,cancel,learning);

    private static SectionSearchResult Search(InputSegment[] plan,int editable,int round,
        Func<InputSegment[],int[],PaceObservation[]> simulate,
        Func<InputSegment[],int[],SectionPilot?,PaceObservation[]>? adaptive,CancellationToken cancel,AdjustmentSession? learning=null)
    {
        SectionSearchResult unchanged=new(plan,[],null);
        if(editable<3 || editable>plan.Length || plan.Length>PartialProgress.Samples ||
           plan.Any(a=>a.Fields is <1 or >InputMacro.MaxDuration || !DemonstrationPolicy.Movable(a))) return unchanged;
        int total=plan.Sum(a=>a.Fields);
        if(total<120) return unchanged;
        int count=Math.Clamp(total/24,16,160);
        int[] times=Enumerable.Range(1,count).Select(i=>i*total/count).ToArray();
        cancel.ThrowIfCancellationRequested();
        var baseline=simulate(plan,times);
        if(baseline.Length!=count) return unchanged;
        var gauge=PaceTrace.Learn(baseline.Select(b=>b.Bars).ToArray());
        bool visual=baseline.All(o=>o.View!=null);
        bool measured=baseline.All(o=>o.GoalDistance is >=0 and <double.PositiveInfinity);
        if(gauge==null && !visual && !measured) return unchanged;
        var values=gauge?.Values??new long?[count];
        double high=gauge==null ? 1 : values.OfType<long>().OrderDescending().ElementAt(count/8);
        if(high<=0) return unchanged;

        // Rank transitions by the integrated shortfall shortly after the change.
        // Revisit different parts of the section on subsequent practice rounds.
        List<(int Edge,double Debt)> edges=[];
        int elapsed=0;
        for(int i=0;i<editable-1;i++)
        {
            elapsed+=plan[i].Fields;
            if(DemonstrationPolicy.Same(plan[i],plan[i+1])) continue;
            double debt=0;
            for(int j=1;j<count;j++)
                if(times[j]>=elapsed && times[j]<=elapsed+InputMacro.MaxDuration)
                {
                    if(measured) debt+=Math.Max(0,baseline[j].GoalDistance!.Value-baseline[j-1].GoalDistance!.Value)+1e-6;
                    else if(values[j] is long v) debt+=(times[j]-times[j-1])*Math.Max(0,high-v);
                    else if(gauge==null) debt+=times[j]-times[j-1];
                }
            if(debt>0 || visual) edges.Add((i,debt));
        }
        var ranked=edges.OrderByDescending(e=>e.Debt).ToArray();
        List<SectionScore> trials=[];
        List<InputSegment[]> seeds=[];
        List<PaceObservation[]> observed=[];
        SectionScore? winner=null;
        var best=plan;
        foreach(var (edge,_) in Enumerable.Range(0,Math.Min(2,ranked.Length))
            .Select(k=>ranked[((long)Math.Max(0,round)*2+k)%ranked.Length]))
        foreach(int sign in new[]{-1,1})
        {
            var a=plan[edge];
            var b=plan[edge+1];
            int available=sign<0 ? Math.Min(a.Fields-1,InputMacro.MaxDuration-b.Fields)
                                 : Math.Min(b.Fields-1,InputMacro.MaxDuration-a.Fields);
            if(available<=0) continue;
            int shift=sign*Math.Min(available,Math.Max(1,Math.Min(a.Fields,b.Fields)/3));
            var trial=plan.ToArray();
            trial[edge]=a with {Fields=a.Fields+shift};
            trial[edge+1]=b with {Fields=b.Fields-shift};
            Evaluate(trial,edge,shift,"timing");
        }
        var timingBest=best;
        var edits=gauge==null ? Array.Empty<SectionStrategies.Edit>() : SectionStrategies.Alternatives(plan,editable,round,times,baseline,gauge).ToArray();
        foreach(var edit in edits)
        {
            var trial=plan.ToArray();
            edit.Apply(trial);
            Evaluate(trial,edit.Start,0,"sequence");
        }
        if(edits.Length>1)
        {
            var combined=plan.ToArray();
            foreach(var edit in edits) edit.Apply(combined);
            Evaluate(combined,edits[0].Start,0,"combined");
        }
        if(timingBest!=plan && edits.Length>0)
        {
            var mixed=timingBest.ToArray();
            foreach(var edit in edits) edit.Apply(mixed);
            Evaluate(mixed,edits[0].Start,0,"mixed");
        }
        if(SectionStrategies.Sustain(plan,editable,round) is {} sustained)
            Evaluate(sustained,Enumerable.Range(0,editable).First(i=>!DemonstrationPolicy.Same(plan[i],sustained[i])),0,"sustain");
        if(adaptive!=null && gauge!=null)
        {
            // Give control changes and timing changes separate opportunities.
            // A fixed comparison stays eligible if the feedback branch loses.
            var retry=Enumerable.Range(0,trials.Count).Select(i=>(Index:i,Support:Preview(seeds[i],observed[i])))
                .Where(x=>x.Support>=0).OrderByDescending(x=>x.Support)
                .ThenByDescending(x=>trials[x.Index].Progress?.FrontierFields)
                .ThenByDescending(x=>trials[x.Index].GainFields).Select(x=>x.Index).ToArray();
            foreach(int i in retry.DistinctBy(i=>trials[i].Strategy=="timing")
                .Concat(retry).Distinct().Take(2))
            {
                var parent=trials[i];
                var pilot=new SectionPilot(plan,seeds[i],editable,baseline,times,gauge,learning);
                var adjusted=seeds[i].ToArray();
                int complete=trials.Count;
                var outcome=Evaluate(adjusted,parent.Boundary,parent.Shift,parent.Strategy,pilot,i);
                if(learning?.SectionWide!=true || outcome==null) continue;

                // Evaluate the nested prefixes, not every combination. Consecutive
                // trials differ by exactly one edit. The original and the fully
                // adjusted route are already measured, so reuse both endpoints.
                int previous=i;
                var before=observed[i];
                var prefix=seeds[i].ToArray();
                for(int k=0;k<pilot.Changes.Count;k++)
                {
                    var change=pilot.Changes[k];
                    int index=change.Index;
                    prefix[index]=adjusted[index];
                    prefix[index+1]=adjusted[index+1];
                    bool last=k+1==pilot.Changes.Count;
                    int current=last?complete:trials.Count;
                    var after=last?outcome:Evaluate(prefix.ToArray(),parent.Boundary,parent.Shift,
                        "prefix",null,i,pilot.Changes.Take(k+1).ToArray());
                    if(after==null) break;
                    trials[current].ComparedWith=previous;
                    trials[current].AdjustmentIndex=index;
                    if(pilot.Contexts.TryGetValue(index,out var context))
                    {
                        int start=prefix.Take(index).Sum(a=>a.Fields);
                        var evidence=SectionCredit.Measure(context,start,times,before,after,gauge,
                            trials[previous].OnRoute,trials[current].OnRoute);
                        if(evidence!=null) learning.Pending.Add(evidence);
                    }
                    previous=current;
                    before=after;
                }
            }
        }
        // If no branch pulled ahead, probe a new continuation at a
        // reproducible landmark. Rotate the starting point across rounds.
        if(visual && !measured && !trials.Any(t=>t.Progress is {FrontierGain:>0}))
        {
            int offset=(int)((long)Math.Max(0,round)*7%editable);
            for(int k=0;k<editable;k++)
            {
                int index=(offset+editable/2+k)%editable;
                int at=plan.Take(index).Sum(a=>a.Fields);
                int sample=Array.FindLastIndex(times,t=>t<=at);
                if(sample<2 || sample>=count-2) continue;
                if(RouteProgress.Measure(baseline[..(sample+1)],baseline[..(sample+1)],times[..(sample+1)]) is not {Aligned:true,Matches:>=3}) continue;
                var alternate=plan.Take(editable).FirstOrDefault(a=>!DemonstrationPolicy.Same(a,plan[index]));
                if(alternate==null) break;
                var probe=plan.ToArray();
                probe[index]=probe[index] with {Held=alternate.Held};
                Evaluate(probe,index,0,"landmark");
                break;
            }
        }
        // Re-expand promising partial paths even if the remaining recorded
        // controls failed. Re-rank after each pair of real simulations.
        HashSet<int> expanded=[];
        for(int depth=0;depth<2;depth++)
        {
            int parent=Enumerable.Range(0,trials.Count)
                .Where(i=>!expanded.Contains(i) && trials[i].Progress is {FrontierGain:>0})
                .OrderByDescending(i=>trials[i].Progress!.FrontierFields)
                .ThenByDescending(i=>trials[i].Progress!.FrontierGain)
                .ThenByDescending(i=>trials[i].Strategy=="frontier")
                .FirstOrDefault(-1);
            if(parent<0) break;
            expanded.Add(parent);
            var seed=seeds[parent];
            int target=trials[parent].Progress!.FrontierFields;
            int edge=0,end=seed[0].Fields;
            while(edge<editable-1 && end<=target) end+=seed[++edge].Fields;
            // A lead in the immutable suffix can only be influenced by
            // changing the last editable hold.
            if(end-seed[edge].Fields<target && edge+1<editable) edge++;
            // Change the next slot, or the final slot for a terminal lead. Try a new
            // continuation with controls already demonstrated by this host.
            var choices=plan.Take(editable).DistinctBy(a=>string.Join("+",a.Held))
                .Where(a=>!DemonstrationPolicy.Same(a,seed[edge])).ToArray();
            for(int k=0;k<Math.Min(2,choices.Length);k++)
            {
                var trial=seed.ToArray();
                var action=choices[((long)Math.Max(0,round)+depth+k)%choices.Length];
                for(int j=edge;j<Math.Min(editable,edge+1+k);j++)
                    trial[j]=trial[j] with {Held=action.Held};
                if(seeds.Append(plan).Any(p=>p.Zip(trial).All(pair=>pair.First.Fields==pair.Second.Fields &&
                    DemonstrationPolicy.Same(pair.First,pair.Second)))) continue;
                Evaluate(trial,edge,0,"frontier",null,parent);
            }
        }
        return new(best,trials.ToArray(),winner);

        int Preview(InputSegment[] seed,PaceObservation[] samples)
        {
            if(gauge==null) return -1;
            // Screen for a first intervention only. Subsequent choices must
            // use the actual new branch, never this prerecorded suffix.
            var pilot=new SectionPilot(plan,seed,editable,baseline,times,gauge,learning);
            var copy=seed.ToArray();
            List<double[]> images=[];
            List<Indicator[]> bars=[];
            int elapsed=0;
            for(int i=0;i<editable;i++)
            {
                while(images.Count<times.Length && times[images.Count]<=elapsed)
                {
                    var sample=samples[images.Count];
                    images.Add(sample.Picture);
                    bars.Add(sample.Bars);
                }
                pilot.BeforeHold(copy,i,images,bars);
                if(pilot.Changes.Count>0) return pilot.Support;
                elapsed+=seed[i].Fields;
            }
            return -1;
        }

        PaceObservation[]? Evaluate(InputSegment[] trial,int edge,int shift,string strategy,
            SectionPilot? pilot=null,int? parent=null,SectionAdjustment[]? prefixChanges=null)
        {
            cancel.ThrowIfCancellationRequested();
            var after=pilot==null ? simulate(trial,times):adaptive!(trial,times,pilot);
            if(after.Length!=count) return null;
            var readings=after.Select(o=>gauge?.Read(o.Bars)).ToArray();
            var progress=RouteProgress.Measure(baseline,after,times);
            // A detour may leave the reference entirely. Admit a visual
            // rejoin only with a recent sustained lead, a comparable final
            // segment and the independent spatial finish check.
            int tail=Math.Max(5,count/5);
            bool rejoins=progress is {Advances:true,FrontierGain:>0} &&
                progress.FrontierFields>=times[^3] && Tracks(baseline[^tail..],after[^tail..]);
            bool tracks=progress?.Aligned!=false &&
                (progress?.DistanceGain!=null || rejoins || Tracks(baseline,after));
            var gains=new double[4];
            var covered=new int[4];
            for(int j=1;j<count;j++)
            {
                if(values[j-1] is not long x || values[j] is not long y ||
                   readings[j-1] is not long u || readings[j] is not long v) continue;
                for(int q=0;q<4;q++)
                {
                    int left=Math.Max(times[j-1],q*total/4),right=Math.Min(times[j],(q+1)*total/4);
                    if(right<=left) continue;
                    double mid=(.5*(left+right)-times[j-1])/(times[j]-times[j-1]);
                    gains[q]+=(right-left)*((1-mid)*(u-x)+mid*(v-y))/high;
                    covered[q]+=right-left;
                }
            }
            double gain=gains.Sum(),coverage=covered.Sum()/(double)total;
            bool paceImproved=coverage>=.8 && covered.All(t=>t>=.15*total) &&
                gain>=Math.Max(1,total*.002) && gains[^1]>=0 && gains.Min()>=-gain*.25;
            bool accept=tracks && (progress?.Advances??paceImproved);
            var score=new SectionScore(edge,shift,coverage,gain,gains,tracks,accept)
            {
                Progress=progress,Supported=pilot?.Support??0,Avoided=pilot?.Avoided??0,
                Strategy=strategy,ParentTrial=parent,Adjustments=prefixChanges??pilot?.Changes.ToArray()??[],
                ChangedControls=Enumerable.Range(0,editable).Where(i=>!DemonstrationPolicy.Same(plan[i],trial[i])).ToArray()
            };
            trials.Add(score);
            seeds.Add(trial);
            if(adaptive!=null && parent==null) observed.Add(after);
            static double Rank(SectionScore s)=>s.Progress?.DistanceGain??s.Progress?.LeadFields??0;
            if(accept && (winner==null || Rank(score)>Rank(winner) ||
               Rank(score)==Rank(winner) && gain>winner.GainFields)) (best,winner)=(trial,score);
            return after;
        }
    }
}
