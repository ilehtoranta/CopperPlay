namespace CopperPlay;

// Bypass indexes the immutable four-path blocks, starting with the pilot.
// Only the new contact arm is sampled and recorded.
public sealed record ContactProbe(int Bypass,InputSegment[] Plan,EncounterSample[] Path);

public sealed record PairAssessment(int Bypass,ContactObservation? Approach,ContactObservation? Clearance,
    double? Gain,string Reason,ContactCandidate? Match)
{
    public ContactStructure? Structure {get;init;}
    public int OnsetField {get;init;}
    public int ResponseAcrossLayers {get;init;}
    public int ExtendedClearance {get;init;}
    public ContactCandidate[] Candidates {get;init;}=[];
    public UnresolvedContact[] Unresolved {get;init;}=[];
}

public static partial class ObjectAttribution
{
    internal const int MaxContactProbes=8;

    static AttributionResult EvaluatePairs(AttributionTrial trial,PlaceEffect effect,
        AttributionResult baseline,ContactExperiment run,AttributionResult result)
    {
        var expected=ContactPlans(effect,run,result).ToArray();
        if(expected.Length!=run.Probes.Length || expected.Zip(run.Probes).Any(t=>
            t.First.Bypass!=t.Second.Bypass || !SamePlan(t.First.Plan,t.Second.Plan)))
            return baseline with {Reason="invalid paired intervention"};

        var plans=run.Plans.Concat(run.Refinements.SelectMany(r=>r.Plans)).ToArray();
        var paths=run.Paths.Concat(run.Refinements.SelectMany(r=>r.Paths)).ToArray();
        int onset=baseline.PrimaryEvidence!.OnsetField;
        PairAssessment Compare(ContactProbe probe)
        {
            int index=probe.Bypass;
            var approach=probe.Path;
            var clear=paths[index];
            // Use the original holds as context for binding only. This
            // screening stage never promotes an individual observation.
            var screen=Evaluate(trial with {Paths=[approach,clear,trial.Paths[0],trial.Paths[1]],
                ShortComparison=null,FollowUp=null},effect,true);
            if(screen.PrimaryEvidence is not {} stats)
                return new(index,null,null,null,screen.Reason,null);
            double gain=Mean(effect,trial.Times,approach)-Mean(effect,trial.Times,clear);
            var bodies=CommonBodies(trial,[approach,clear],run.Field);
            var a=bodies.FirstOrDefault(b=>b.Root.Id==run.FirstId);
            var b=bodies.FirstOrDefault(b=>b.Root.Id==run.SecondId);
            if(a==null || b==null) return new(index,null,null,gain,"unbound pair",null);
            var hit=ObserveContact(approach,trial.Times,onset,a,b);
            var bypass=ObserveContact(clear,trial.Times,onset,a,b);
            PairAssessment Report(string why,ContactCandidate? match=null)=>new(index,hit,bypass,gain,why,match)
                {
                    OnsetField=stats.OnsetField,Unresolved=stats.Unresolved.ToArray(),
                    ResponseAcrossLayers=stats.ResponseAcrossLayers,ExtendedClearance=stats.ExtendedClearance,
                    Structure=stats.Structure,Candidates=screen.Original
                };
            if(bypass.FirstMissingField!=0 || !(bypass.MinimumGap>=1.25)) return Report("unverified bypass");
            if(hit.FirstTouchField==0) return Report(hit.FirstMissingField==0 ? "no contact" : "lost before contact");
            int prefix=CommonFields(probe.Plan,plans[index]);
            if(hit.FirstTouchField<=prefix) return Report("contact precedes intervention");
            for(int i=0;i<trial.Times.Length && trial.Times[i]<=prefix;i++)
                if(approach[i].Pace!=clear[i].Pace || !approach[i].Objects.SequenceEqual(clear[i].Objects) ||
                   !approach[i].Scene.SequenceEqual(clear[i].Scene)) return Report("inconsistent approach");
            if(stats.OnsetField>0 && hit.FirstTouchField>stats.OnsetField) return Report("effect precedes contact");
            if(stats.Unresolved.FirstOrDefault(c=>c.FirstId==run.FirstId && c.SecondId==run.SecondId ||
               c.FirstId==run.SecondId && c.SecondId==run.FirstId) is {} blocked)
                return Report(blocked.Reason);
            var linked=stats.Structure is {Relation:ContactRelation.SharedObject};
            if(screen.Original.Length!=1 && !linked) return Report(stats.Structure?.Reason??stats.Outcome);
            if(stats.Unresolved.Count!=0) return Report("competing encounter");
            var candidate=screen.Original.FirstOrDefault(c=>c.TargetId==run.FirstId && c.ResponderId==run.SecondId ||
                c.TargetId==run.SecondId && c.ResponderId==run.FirstId);
            if(candidate==null || candidate.ContactField!=hit.FirstTouchField)
                return Report("different contact");
            if(Math.Sign(gain)*(approach[^1].Pace!.Value-clear[^1].Pace!.Value)<.015)
                return Report("transient response");
            return Report(linked ? "linked components" : "isolated",candidate);
        }
        var pairs=run.Probes.Select(Compare).ToArray();
        var report=result.ExperimentResult! with {Pairs=pairs};
        result=result with {ExperimentResult=report};
        var matches=pairs.Select((pair,i)=>(pair,i)).Where(x=>x.pair.Match!=null).ToArray();
        if(matches.Length==0) return result;
        var first=matches[0].pair.Match!;
        if(matches.Any(x=>x.pair.Match!.TargetId!=first.TargetId ||
            x.pair.Match.ResponderId!=first.ResponderId || Math.Sign(x.pair.Match.Gain)!=Math.Sign(first.Gain)))
            return result with {Reason="conflicting paired interventions"};

        // Commit to the first qualifying match per distinct exposure.
        // Never retry combinations until one passes the confirmation gate.
        var chosen=matches.DistinctBy(x=>x.pair.Bypass).Select(x=>run.Probes[x.i]).ToArray();
        if(chosen.Length<2) return result with {Reason="unreplicated paired intervention"};
        var x=chosen[0];var y=chosen[1];
        InputSegment[][] design=[x.Plan,plans[x.Bypass],y.Plan,plans[y.Bypass]];
        var paired=run with {Plans=design,Paths=[x.Path,paths[x.Bypass],y.Path,paths[y.Bypass]]};
        var confirmation=EvaluateWindow(trial,effect,baseline,paired,design);
        return confirmation with
        {
            Reason=confirmation.Cause!=null ? "supported by paired interventions" :
                confirmation.ExperimentResult!.Reason,
            ExperimentResult=report with {Confirmation=confirmation.ExperimentResult}
        };
    }

    static IEnumerable<(int Bypass,InputSegment[] Plan)> ContactPlans(PlaceEffect effect,
        ContactExperiment run,AttributionResult result)
    {
        if(result.Cause!=null || result.Exposure?.Supported!=true ||
            result.ExperimentResult is not {} pilot || result.Original.Length==1 || result.Reordered.Length!=0)
            yield break;
        var lead=run.LeftContact ? effect.First : effect.Second;
        var other=run.LeftContact ? effect.Second : effect.First;
        var plans=run.Plans.Concat(run.Refinements.SelectMany(r=>r.Plans)).ToArray();
        ContactExperimentResult[] reports=[pilot,..pilot.Refinements];
        // Deduplicate by actual held state per field. Adjacent equal segments
        // and split releases do not create independent interventions.
        string Key(InputSegment[] plan)=>new(plan.SelectMany(s=>Enumerable.Repeat(
            s.Held.Length==0 ? '-' : DemonstrationPolicy.Same(s,lead) ? 'a' : 'b',s.Fields)).ToArray());
        var seen=plans.Select(Key).ToHashSet();
        HashSet<(int,int,int)> exposures=[];
        for(int i=0;i<plans.Length && exposures.Count<2;i++)
        {
            var observations=reports[i/4].Observations;
            if(observations.Length!=4 || observations[i%4] is not
                {FirstTouchField:0,FirstMissingField:0,MinimumGap:>=1.25}) continue;
            // A fully observed touch is already a matched arm. Do not retry
            // contradictory outcomes merely to select a favourable sign.
            if(observations[(i%4)^1].FirstTouchField>0) continue;
            string held=Key(plans[i]).TrimEnd('-');
            int a=held.Count(c=>c=='a'),b=held.Count(c=>c=='b'),gap=held.Length-a-b;
            if(a==0 || b==0 || !exposures.Add((a,b,gap))) continue;
            int tail=plans[i].Sum(s=>s.Fields)-held.Length;
            // Move the input associated with contact to the beginning,
            // then move the coast and split pulses around the approach.
            InputSegment idle=new([],1,0,0);
            InputSegment[] Build(params (InputSegment Input,int Fields)[] parts)
            {
                List<InputSegment> segments=[];
                foreach(var (input,count) in parts.Append((idle,tail)))
                    for(int n=count;n>0;n-=InputMacro.MaxDuration)
                        segments.Add(input with {Fields=Math.Min(n,InputMacro.MaxDuration)});
                return segments.ToArray();
            }
            int split=Math.Clamp(run.Field/2,1,a);
            int delay=Math.Clamp(run.Field/4,1,b);
            InputSegment[][] options=[
                Build((lead,a),(other,b),(idle,gap)),
                Build((lead,a),(idle,gap),(other,b)),
                Build((lead,split),(other,b),(idle,gap),(lead,a-split)),
                Build((other,delay),(lead,a),(idle,gap),(other,b-delay)),
                Build((idle,gap),(lead,a),(other,b)),
                Build((other,b),(lead,a),(idle,gap)),
                Build((lead,split),(other,delay),(lead,a-split),(idle,gap),(other,b-delay))
            ];
            int count=0;
            foreach(var option in options)
            {
                if(!seen.Add(Key(option))) continue;
                yield return (i,option);
                if(++count==4) break;
            }
        }
    }
}
