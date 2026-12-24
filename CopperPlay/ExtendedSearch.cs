namespace CopperPlay;

public sealed record ExtendedTrial(InputSegment[] Plan,int? Parent,int ExtraFields,int ChangedFields,
    RouteProgress Progress,double Novelty,bool Accepted)
{
    public ContinuationEvidence? Evidence {get;init;}
}
public sealed record ExtendedResult(ExtendedTrial[] Trials,ExtendedTrial? Winner)
{
    public ContinuationEvidence[] ReferenceEvidence {get;init;}=[];
    public InputSegment[]? SurvivingReference {get;init;}
}

// The control branch keeps the last held set. Every competing plan receives
// exactly the same additional time. No synthetic reference frames are used.
public static class ExtendedSearch
{
    public static ExtendedResult Explore(InputSegment[] plan,int editable,int round,int extraBudget,
        Func<InputSegment[],int[],PaceObservation[]> simulate,CancellationToken cancel=default)
    {
        ExtendedResult empty=new([],null);
        if(editable<4 || editable>plan.Length || plan.Length>=PartialProgress.Samples ||
            plan.Any(a=>a.Fields is <1 or >InputMacro.MaxDuration || !DemonstrationPolicy.Movable(a))) return empty;
        int original=plan.Sum(a=>a.Fields);
        int slots=PartialProgress.Samples-plan.Length;
        int limit=Math.Min(extraBudget,Math.Min(original/2,slots/2*2*InputMacro.MaxDuration));
        if(limit<144) return empty;
        var controls=plan.Take(editable).DistinctBy(a=>string.Join("+",a.Held.Order())).ToArray();
        if(controls.Length<2) return empty;
        int rotation=Math.Max(0,round)%controls.Length;
        List<ExtendedTrial> trials=[];
        ExtendedTrial? winner=null;
        int[] parents=[];
        List<ContinuationEvidence> controlsSeen=[];
        InputSegment[]? surviving=null;
        foreach(int extra in new[]{limit/2,limit})
        {
            int steps=Math.Clamp(extra/24,6,64);
            int[] times=[..Enumerable.Range(1,12).Select(i=>original*i/12),
                ..Enumerable.Range(1,steps).Select(i=>original+extra*i/steps)];
            var reference=Extend(plan,extra,plan[^1],plan[^1]);
            cancel.ThrowIfCancellationRequested();
            var baseline=simulate(reference,times);
            if(baseline.Length!=times.Length) break;
            var control=ContinuationEvidence.Assess(baseline,12);
            controlsSeen.Add(control);
            if(extra==limit && controlsSeen.All(c=>c.Active)) surviving=reference;
            int first=trials.Count;
            List<byte[]?> finishes=[];
            if(parents.Length==0)
            {
                // Replace a contiguous region by a different control policy,
                // preserving slot lengths and any protected suffix.
                int width=Math.Max(2,editable/3);
                for(int k=0;k<3;k++)
                {
                    int start=(int)(((long)rotation+((editable-width)*k/2))%(editable-width+1));
                    var branch=plan.ToArray();
                    for(int i=start;i<start+width;i++)
                    {
                        var alternatives=controls.Where(a=>!DemonstrationPolicy.Same(a,plan[i])).ToArray();
                        var action=alternatives[(rotation+k+(i-start)*2/width)%alternatives.Length];
                        branch[i]=branch[i] with {Held=action.Held};
                    }
                    Test(Extend(branch,extra,controls[(rotation+k)%controls.Length],
                        controls[(rotation+k+1)%controls.Length]),null);
                }
            }
            else foreach(int parent in parents)
            {
                var seed=trials[parent];
                for(int k=0;k<2;k++)
                {
                    var action=controls[(rotation+parent+k)%controls.Length];
                    Test(Extend(seed.Plan,extra-seed.ExtraFields,action,seed.Plan[^1]),parent);
                }
            }
            // Keep one progress leader and a distinct exploratory alternative.
            // Novelty can earn another simulation, never a winning score.
            var wave=Enumerable.Range(first,trials.Count-first).ToArray();
            if(wave.Length==0) break;
            // A moving transition can obscure a stopped run. Only use an
            // exact convergent endpoint from an independently classified
            // failure at this horizon. Never propagate inferred labels.
            var stopped=wave.Where(i=>trials[i].Evidence is
                {State:ContinuationState.LikelyFailure}).ToArray();
            foreach(int i in wave)
            {
                if(trials[i].Evidence is not {State:ContinuationState.Unknown,Responses:0,LiveIndicators:0} e ||
                   finishes[i-first] is not {} image || trials[i].Progress.DistanceGain!=null ||
                   !stopped.Any(j=>finishes[j-first] is {} other && image.AsSpan().SequenceEqual(other))) continue;
                trials[i]=trials[i] with {Evidence=e with {State=ContinuationState.LikelyFailure,Converged=true},
                    Accepted=false};
            }
            if(extra==limit)
                winner=wave.Select(i=>trials[i]).Where(t=>t.Accepted)
                    .MaxBy(t=>t.Progress.DistanceGain??t.Progress.LeadFields);
            int best=wave.OrderByDescending(i=>trials[i].Accepted)
                .ThenByDescending(i=>trials[i].Evidence?.Active)
                .ThenByDescending(i=>trials[i].Evidence?.State==ContinuationState.Advancing)
                .ThenBy(i=>trials[i].Evidence?.State==ContinuationState.LikelyFailure)
                .ThenByDescending(i=>trials[i].Progress.FrontierFields)
                .ThenByDescending(i=>trials[i].Progress.FrontierGain)
                .ThenByDescending(i=>trials[i].Progress.Matches).First();
            parents=[best,..wave.Where(i=>i!=best).OrderByDescending(i=>trials[i].Novelty).Take(1)];

            void Test(InputSegment[] candidate,int? parent)
            {
                if(candidate.Length>PartialProgress.Samples || trials.Any(t=>t.Plan.SequenceEqual(candidate))) return;
                cancel.ThrowIfCancellationRequested();
                var after=simulate(candidate,times);
                if(after.Length!=times.Length) return;
                var progress=RouteProgress.Measure(baseline[11..],after[11..],times[11..],original);
                if(progress==null) return;
                bool accepted=progress.Advances && progress.FrontierFields>=times[^3] &&
                    (progress.DistanceGain!=null || SectionSearch.Tracks(baseline[^5..],after[^5..]));
                var evidence=ContinuationEvidence.Assess(after,12);
                if(progress.DistanceGain==null)
                {
                    if(evidence.State==ContinuationState.LikelyFailure) accepted=false;
                    // Independent survival advantage requires two successive
                    // horizons of responsive play against a stopped control.
                    if(parent is int source && trials[source].Evidence?.Active==true && evidence.Active &&
                        (controlsSeen.All(c=>c.State==ContinuationState.LikelyFailure) ||
                         evidence.AheadOf(control) && trials[source].Evidence!.AheadOf(controlsSeen[0]))) accepted=true;
                }
                int changed=Enumerable.Range(0,editable).Where(i=>!DemonstrationPolicy.Same(plan[i],candidate[i]))
                    .Sum(i=>plan[i].Fields);
                double novelty=baseline.Zip(after,(a,b)=>Journey.Error(a.Picture,b.Picture)).Average();
                var trial=new ExtendedTrial(candidate,parent,extra,changed,progress,double.IsFinite(novelty)?novelty:0,accepted) {Evidence=evidence};
                finishes.Add(evidence.Motion>0 || evidence.State==ContinuationState.LikelyFailure ? after[^1].View : null);
                trials.Add(trial);

            }
        }
        return new(trials.ToArray(),winner) {ReferenceEvidence=controlsSeen.ToArray(),SurvivingReference=surviving};
    }

    static InputSegment[] Extend(InputSegment[] prefix,int extra,InputSegment first,InputSegment second)
    {
        List<InputSegment> result=[..prefix];
        int slots=(extra+InputMacro.MaxDuration-1)/InputMacro.MaxDuration;
        for(int i=0;i<slots;i++)
            result.Add((2*i<slots?first:second) with {Fields=extra*(i+1)/slots-extra*i/slots});
        return result.ToArray();
    }
}
