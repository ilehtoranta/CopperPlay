namespace CopperPlay;

public static partial class ObjectAttribution
{
    internal const int MaxRefinements=2;

    // Change the approach only when a comparison did not produce both a
    // continuously measured bypass and a sustained outcome. A missing track
    // can steer exploration but cannot verify that an object was avoided.
    static InputSegment[][]? Refine(AttributionTrial trial,PlaceEffect effect,AttributionResult baseline,
        ContactExperiment run,AttributionResult result,int round)
    {
        if(round>=MaxRefinements || result.Cause!=null || baseline.Exposure?.Supported!=true ||
           baseline.Original.Length==1 || baseline.Reordered.Length!=0 ||
           result.ExperimentResult is not {Observations.Length:4,NarrowGain:double narrow,WideGain:double wide} evidence)
            return null;
        var observations=evidence.Observations;
        bool Clear(ContactObservation o)=>o.FirstMissingField==0 && o.MinimumGap>=1.25;
        bool Isolated(int p)=>observations[p].FirstTouchField>0 && Clear(observations[p+1]) ||
            observations[p+1].FirstTouchField>0 && Clear(observations[p]);
        if(Isolated(0) && Isolated(2) && Math.Min(Math.Abs(narrow),Math.Abs(wide))>=.015) return null;

        int contact=run.Field,horizon=trial.Times[^1],onset=baseline.PrimaryEvidence!.OnsetField;
        var lead=run.LeftContact ? effect.First : effect.Second;
        var other=run.LeftContact ? effect.Second : effect.First;
        // Prefer a complete separation, then a measured near miss, then
        // the stronger response. Do not rank an unobserved gap as clear.
        double Score(int p,double gain)
        {
            var a=observations[p];var b=observations[p+1];
            bool differs=(a.FirstTouchField>0)!=(b.FirstTouchField>0);
            bool observed=(a.FirstMissingField==0 || a.FirstMissingField>contact) &&
                (b.FirstMissingField==0 || b.FirstMissingField>contact);
            return (Isolated(p) ? 4 : differs && observed ? 2 : 0)+Math.Min(1,Math.Abs(gain)/.025);
        }
        bool preferNarrow=Score(0,narrow)>Score(2,wide);
        int best=preferNarrow ? 0 : 2;
        bool weak=Math.Abs(preferNarrow ? narrow : wide)<.015;
        bool bothHit=observations[best].FirstTouchField>0 && observations[best+1].FirstTouchField>0;
        int loss=observations.Skip(best).Take(2).Where(o=>o.FirstMissingField>0)
            .Select(o=>o.FirstMissingField).DefaultIfEmpty(onset).Min();
        // Keep the first input effective closer to the encounter when the
        // original swap was too early. If both routes touched, start on the
        // avoidance route. The second round delays compensation until after
        // the vulnerable interval, with the same neutral time on both arms.
        int prefix=Isolated(best) && preferNarrow ? contact-2*(contact/3) :
            Math.Max(1,Math.Min(contact,loss)/(bothHit ? 4 : 6));
        var approach=bothHit || round==1 && !Isolated(best) ? other : lead;
        int desired=weak ? contact+Math.Max(1,(onset-contact)/2) : Math.Min(contact,loss);
        int pause=round==0 ? 0 : Math.Max(1,Math.Min(onset-contact+1,horizon/5));
        int max=Math.Min(InputMacro.MaxDuration,(horizon-prefix-pause-1)/2);
        if(max<2) return null;
        int width=Math.Clamp(desired-prefix,2,max);
        int shorter=Math.Clamp(width-Math.Max(1,width/4),1,width-1);
        InputSegment[] Plan(int duration,bool reverse)
        {
            List<InputSegment> plan=[approach with {Fields=prefix},
                (reverse ? other : lead) with {Fields=duration}];
            if(pause>0) plan.Add(new([],pause,0,0));
            plan.Add((reverse ? lead : other) with {Fields=duration});
            for(int left=horizon-prefix-pause-2*duration;left>0;left-=InputMacro.MaxDuration)
                plan.Add(new([],Math.Min(left,InputMacro.MaxDuration),0,0));
            return plan.ToArray();
        }
        return [Plan(shorter,false),Plan(shorter,true),Plan(width,false),Plan(width,true)];
    }

    // Reconstruct each next design from the preceding observations. This
    // prevents replay from treating an arbitrary saved plan as confirmation.
    static AttributionResult EvaluateExperiment(AttributionTrial trial,PlaceEffect effect,
        AttributionResult baseline,ContactExperiment run)
    {
        var initial=EvaluateWindow(trial,effect,baseline,run);
        if(run.Isolation.Length>0 && run.Probes.Length==0) return baseline with {Reason="unexpected isolation paths"};
        if(run.Refinements.Length==0 && run.Probes.Length==0) return initial;
        var result=initial;
        List<ContactExperimentResult> history=[];
        foreach(var next in run.Refinements)
        {
            var expected=Refine(trial,effect,baseline,run,result,history.Count);
            if(expected==null) return baseline with {Reason="unexpected intervention"};
            result=EvaluateWindow(trial,effect,baseline,run with {Plans=next.Plans,Paths=next.Paths},expected);
            history.Add(result.ExperimentResult!);
        }
        result=result with {ExperimentResult=initial.ExperimentResult! with {Refinements=history.ToArray()}};
        if(run.Probes.Length==0) return result;
        var paired=EvaluatePairs(trial,effect,baseline,run,result);
        return EvaluateIsolation(trial,effect,baseline,run,paired);
    }
}
