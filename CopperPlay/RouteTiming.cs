namespace CopperPlay;

// A local winner is a proposal at a particular recorded decision. The host
// supplies the same source observation it used to generate that winner.
public sealed record TimingEdit(int Step,string Source,InputSegment[] Plan);
public sealed record TimingStep(string Source,InputSegment Input);

// Compare at a common deadline. Milestones must be independently observed.
// Progress is a host measurement on the same scale for every replay.
public sealed record TimingOutcome(int Fields,int Milestones,double Progress,string Finish);
public sealed record TimingTrial(int[] Steps,TimingOutcome? Outcome);
public sealed record TimingReview(TimingTrial Baseline,TimingTrial[] Trials,TimingTrial Selected,
    InputSegment[] Inputs,bool Confirmed)
{
    // Record the exact winners. More than one proposal can start at a step.
    public TimingEdit[] Accepted {get;init;}=[];
}

public static class RouteTiming
{
    // Test single changes first. Compose only strict improvements, in order
    // of observed benefit, and verify the actual combined continuation each
    // time. The host can fork for trials but must confirm from the origin.
    public static TimingReview? Search(TimingStep[] route,IEnumerable<TimingEdit> proposals,
        Func<InputSegment[],TimingOutcome?> replay,Func<InputSegment[],TimingOutcome?> confirm,
        CancellationToken cancel=default)
    {
        cancel.ThrowIfCancellationRequested();
        if(route.Length==0 || route.Any(s=>s==null || !Valid(s.Input))) return null;
        var original=TransitionPlans.Copy(route.Select(s=>s.Input).ToArray());
        var offsets=new int[original.Length+1];
        for(int i=0;i<original.Length;i++)
            offsets[i+1]=checked(offsets[i]+original[i].Fields);

        TimingOutcome? Observe(InputSegment[] plan,Func<InputSegment[],TimingOutcome?> run)
        {
            cancel.ThrowIfCancellationRequested();
            var value=run(TransitionPlans.Copy(plan));
            cancel.ThrowIfCancellationRequested();
            return value is {Milestones:>=0} && value.Fields==offsets[^1] &&
                double.IsFinite(value.Progress) && !string.IsNullOrWhiteSpace(value.Finish) ? value : null;
        }
        var initial=Observe(original,replay);
        if(initial==null) return null;
        TimingTrial baseline=new([],initial);
        List<TimingTrial> trials=[];
        List<(Patch Edit,TimingTrial Trial)> gains=[];
        var seen=new HashSet<(int,string)>();
        foreach(var proposal in proposals)
        {
            cancel.ThrowIfCancellationRequested();
            if(proposal==null || (uint)proposal.Step>=route.Length ||
                string.IsNullOrWhiteSpace(proposal.Source) || route[proposal.Step].Source!=proposal.Source ||
                proposal.Plan is not {Length:>0 and <=InputMacro.MaxSegments} ||
                proposal.Plan.Any(p=>!Valid(p) || p.Fields>InputMacro.MaxDuration)) continue;
            int start=offsets[proposal.Step],length=proposal.Plan.Sum(p=>p.Fields);
            if(length>offsets[^1]-start || proposal.Plan.Any(Moves)) continue;
            // Mouse motion is an impulse at the beginning of a segment.
            // Keep unrelated moves intact, but never consume or split one.
            int after=proposal.Step;
            while(offsets[after]<start+length && !Moves(original[after])) after++;
            if(offsets[after]<start+length) continue;
            var patch=new Patch(proposal.Step,start,start+length,TransitionPlans.Copy(proposal.Plan));
            string key=Key(patch.Plan,length);
            if(!seen.Add((start,key)) || key==Key(original.Skip(patch.Step),length)) continue;
            var trial=Test([patch]);
            if(Better(trial,baseline)) gains.Add((patch,trial));
        }
        TimingTrial selected=baseline;
        List<Patch> accepted=[];
        foreach(var gain in gains.OrderByDescending(g=>g.Trial.Outcome!.Milestones)
            .ThenByDescending(g=>g.Trial.Outcome!.Progress).ThenBy(g=>g.Edit.Step))
        {
            var edit=gain.Edit;
            if(accepted.Any(p=>p.Start<edit.End && edit.Start<p.End)) continue;
            var trial=accepted.Count==0 ? gain.Trial : Test([..accepted,edit]);
            if(!Better(trial,selected)) continue;
            accepted.Add(edit);
            selected=trial;
        }
        if(accepted.Count>0)
        {
            var plan=Compose(accepted);
            if(Observe(plan,confirm)==selected.Outcome)
                return new(baseline,trials.ToArray(),selected,plan,true)
                {
                    Accepted=accepted.Select(p=>new TimingEdit(p.Step,route[p.Step].Source,
                        TransitionPlans.Copy(p.Plan))).ToArray()
                };
        }
        return new(baseline,trials.ToArray(),baseline,original,false);

        TimingTrial Test(List<Patch> edits)
        {
            TimingTrial trial=new(edits.Select(p=>p.Step).Order().ToArray(),Observe(Compose(edits),replay));
            trials.Add(trial);
            return trial;
        }

        // Overwrite a time interval, splitting the last consumed hold if
        // necessary. Keep the remaining scheduled inputs at their old times.
        InputSegment[] Compose(List<Patch> edits)
        {
            List<InputSegment> result=[];
            int step=0;
            foreach(var edit in edits.OrderBy(p=>p.Step))
            {
                while(step<edit.Step) result.Add(original[step++]);
                result.AddRange(edit.Plan);
                while(offsets[step]<edit.End) step++;
                if(offsets[step]>edit.End)
                    result.Add(original[step-1] with {Fields=offsets[step]-edit.End});
            }
            result.AddRange(original.Skip(step));
            return result.ToArray();
        }
    }

    sealed record Patch(int Step,int Start,int End,InputSegment[] Plan);

    static bool Better(TimingTrial trial,TimingTrial incumbent)=>trial.Outcome is {} a &&
        incumbent.Outcome is {} b && (a.Milestones>b.Milestones ||
        (a.Milestones==b.Milestones && a.Progress>b.Progress));

    static bool Moves(InputSegment input)=>input.X!=0 || input.Y!=0;

    static bool Valid(InputSegment? input)=>input is {Fields:>0,Held.Length:<=InputMacro.MaxHeld} &&
        input.Held.All(k=>!string.IsNullOrWhiteSpace(k) && !k.Contains('+') && !k.Contains('|')) &&
        input.Held.Distinct().Count()==input.Held.Length;

    static string Key(IEnumerable<InputSegment> plan,int fields)=>string.Join('|',plan.SelectMany(p=>
        Enumerable.Repeat(string.Join('+',p.Held.Order(StringComparer.Ordinal)),p.Fields)).Take(fields));
}
