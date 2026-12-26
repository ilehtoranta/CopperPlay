namespace CopperPlay;

// Two measured clear approaches to a pair that touched on a simple hold.
// The first clearance is on the other hold. The second is either a reordered
// comparison or a validated matched bypass. This says nothing about reward.
public sealed record VerifiedAvoidance(int TargetId,int ResponderId,int ContactPath,int ContactField,
    int ThroughField,int? ReorderedPath,int? BypassAttempt);

public static partial class ObjectAttribution
{
    static VerifiedAvoidance? ConfirmAvoidance(AttributionTrial trial,PlaceEffect effect,AttributionResult result)
    {
        if(result.PrimaryEvidence is not {Unresolved.Count:0} ||
           OriginalTarget(trial,result) is not {} focus) return null;
        var (onset,hit,a,b)=focus;
        if(result.Animated(a.Root.Id,b.Root.Id)) return null;
        int contact=result.Original[0].ContactField;
        int end=Array.IndexOf(trial.Times,onset);
        var original=trial.Paths[1-hit];
        bool Clear(EncounterSample[] path)=>ClearThrough(path,a.Start,end,a,b,a.Members,b.Members);
        if(end<a.Start || !Clear(original)) return null;
        var plans=ComparisonPlans(effect,trial.Times[^1],trial.ShortComparison!=null);

        bool Independent(EncounterSample[] path,InputSegment[] plan)
        {
            if(!(Journey.Error(original[^1].Scene,path[^1].Scene)<=.065) || !Clear(path)) return false;
            // Until the controls differ, the two runs must agree. A switch
            // that has yet to move the pair cannot replicate an avoidance.
            int prefix=CommonFields(plans[1-hit],plan);
            int sameHit=CommonFields(plans[hit],plan);
            if(Math.Max(prefix,sameHit)>=contact) return false;
            bool changed=false;
            for(int i=0;i<trial.Times.Length && trial.Times[i]<=contact;i++)
            {
                var sample=path[i];
                bool Matches(EncounterSample s)=>s.Pace==sample.Pace && s.Objects.SequenceEqual(sample.Objects) &&
                    s.Scene.SequenceEqual(sample.Scene);
                if(trial.Times[i]<=prefix && !Matches(original[i]) ||
                   trial.Times[i]<=sameHit && !Matches(trial.Paths[hit][i])) return false;
                if(i<a.Start || trial.Times[i]<=prefix || trial.Times[i]>=contact) continue;
                // Require relative travel of the roots before impact.
                // Camera translation, animation of a part and single-pixel
                // centroid jitter cannot demonstrate a new approach.
                if(VisiblePart(original[i],a.Root) is {} p && VisiblePart(original[i],b.Root) is {} q &&
                   VisiblePart(sample,a.Root) is {} x && VisiblePart(sample,b.Root) is {} y &&
                   (Math.Abs(p.X-q.X-x.X+y.X)>=2 || Math.Abs(p.Y-q.Y-x.Y+y.Y)>=2)) changed=true;
            }
            return changed;
        }

        for(int i=2;i<4;i++)
            if(Independent(trial.Paths[i],plans[i]))
                return new(a.Root.Id,b.Root.Id,hit,contact,onset,i,null);
        if(result.Bypass is {} bypass && bypass.ContactPath==hit &&
           bypass.TargetId==a.Root.Id && bypass.ResponderId==b.Root.Id)
        {
            var probe=trial.Bypasses[bypass.Attempt];
            if(Independent(probe.Path,probe.Plan))
                return new(a.Root.Id,b.Root.Id,hit,contact,onset,null,bypass.Attempt);
        }
        return null;
    }
}
