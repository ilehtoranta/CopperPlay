namespace CopperPlay;

public sealed record ApproachStart(int PreviousField,double PreviousGap,int StartField)
{
    public bool Moved=>StartField<PreviousField;
}

// A request to change timing, never a causal label. IDs belong to the
// current fork only. The earlier fork must rediscover its participants.
public sealed record MotionRetry(int FirstId,int SecondId,int DivergedThrough,int ContactField,
    int OnsetField,int LostAlternatives,int SharedTouches,ExposureOutcome Timing,string? Blocker);

public static partial class ObjectAttribution
{
    static MotionRetry? RetryMotion(AttributionResult baseline,ContactExperiment run,
        ContactObservation[] observations)
    {
        if(observations.Length!=4 || baseline.Cause!=null ||
           baseline.PrimaryEvidence is not {OnsetField:>0} primary ||
           baseline.Exposure is not {} exposure ||
           !exposure.Supported && exposure.Outcome!=ExposureOutcome.Reversed) return null;
        var motion=baseline.Motions.FirstOrDefault(m=>m.Relation==ContactRelation.SeparateMotion &&
            m.Matches(run.FirstId,run.SecondId));
        if(motion?.Divergence is not {} divergence || divergence.EndField>=run.Field ||
           run.Field>primary.OnsetField) return null;
        int lost=0,shared=0;
        for(int p=0;p<4;p+=2)
        {
            var a=observations[p];var b=observations[p+1];
            if(a.FirstTouchField>0 && b.FirstTouchField>0) shared++;
            else if(a.FirstTouchField>0 && b.FirstMissingField>0 ||
                    b.FirstTouchField>0 && a.FirstMissingField>0) lost++;
        }
        if(lost+shared!=2) return null;
        var blocked=primary.Hypotheses.FirstOrDefault(c=>motion.Matches(c.FirstId,c.SecondId) &&
            c.ContactField==run.Field);
        return new(run.FirstId,run.SecondId,divergence.EndField,run.Field,
            primary.OnsetField,lost,shared,exposure.Outcome,blocked?.Reason);
    }

    // Walk back only within the exact common history. Stop at an identity
    // break, including a change in the membership of a component group.
    static (ContactBody,ContactBody,ApproachStart) EarlierAnchor(AttributionTrial trial,
        ContactExperiment run,ContactBody a,ContactBody b)
    {
        int Field(int k)=>k==0 ? 0 : trial.Times[k-1];
        var start=new ApproachStart(Field(a.Start),Gap(a.Members,b.Members),Field(a.Start));
        bool SameBody(ContactBody x,ContactBody y)=>x.Root.Continues(y.Root) &&
            x.Members.Length==y.Members.Length && x.Members.All(p=>y.Members.Any(p.Continues));
        bool Shared(ContactBody body)=>body.Start==0 || body.Members.Length==1 ||
            run.Paths.All(path=>body.Read(path[body.Start-1],true)!=null);
        if(!Shared(a) || !Shared(b)) return (a,b,start);
        for(int k=a.Start-1;k>=0;k--)
        {
            var bodies=CommonBodies(trial,run.Paths,trial.Times[k]);
            var first=bodies.FirstOrDefault(x=>SameBody(a,x));
            var second=bodies.FirstOrDefault(x=>SameBody(b,x));
            if(first==null || second==null || !Shared(first) || !Shared(second)) break;
            if(Gap(first.Members,second.Members)>=1.25)
                return (first,second,start with {StartField=Field(k)});
        }
        return (a,b,start);
    }

    // One bounded private retry per late experiment. Its intervention and
    // outcome belong to the earlier source, never to the current decision.
    public static int EarlierDuration(AttributionResult result,int lead,int duration)
    {
        if(result.Cause!=null || result.Bypass!=null || result.Exposure is not {} exposure ||
           lead is <1 or >60 || duration is <3 or >60) return 0;
        if(result.ExperimentResult?.Retry is {} retry && retry.Timing==exposure.Outcome &&
           (exposure.Supported || exposure.Outcome==ExposureOutcome.Reversed))
        {
            // End the new pulse before the predicted touch. Leave enough
            // free observation time for the original delayed response.
            int width=Math.Clamp(lead+retry.DivergedThrough,3,60);
            return width<lead+retry.ContactField &&
                lead+retry.OnsetField<EncounterProbe.Deadlines(width)[^1] ? width : 0;
        }
        if(!exposure.Supported || result.ExperimentResult?.Approach is not {} start) return 0;
        int hold=Math.Min(60,lead+duration);
        return lead+start.PreviousField<EncounterProbe.Deadlines(hold)[^1] ? hold : 0;
    }
}