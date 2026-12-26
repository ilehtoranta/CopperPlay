namespace CopperPlay;

// A matched clearance describes geometry only. Moving a pulse after impact
// can reproduce the same pre-impact history and cannot confirm its cause.
public sealed record BypassAttempt(InputSegment[] Plan,EncounterSample[] Path);
public sealed record BypassEvidence(int TargetId,int ResponderId,int ContactPath,int ThroughField,
    int Attempt,ContactObservation Clearance,double Gain,bool FullRecovery,BypassTiming Timing);

// Only the timing is reusable. Every new trial must measure both objects again.
public sealed record BypassTiming(int ContactPath,int OnsetField,int Schedule,bool FullRecovery);

public static partial class ObjectAttribution
{
    internal const int MaxBypassAttempts=4;

    // Keep the measured contact arm unchanged. Match its total active and
    // neutral fields without inserting a compensating input before onset.
    internal static IEnumerable<InputSegment[]> AvoidancePlans(InputSegment pulse,int onset,int horizon)
    {
        int n=pulse.Fields;
        InputSegment Idle(int fields)=>new([],fields,0,0);
        if(onset<=InputMacro.MaxDuration && onset+2*n<=horizon) yield return [Idle(onset),pulse,Idle(horizon-onset-n)];
        // If a delayed pulse just moves the touch, break up the exposure.
        // Leave at least one hold's duration to observe the last response.
        for(int parts=2;parts<=Math.Min(n,4);parts++)
        {
            int spacing=(horizon-2*n)/parts;
            List<InputSegment> plan=[];
            for(int i=0;i<parts;i++)
            {
                plan.Add(Idle(spacing));
                plan.Add(pulse with {Fields=(i+1)*n/parts-i*n/parts});
            }
            // Reserve a final observation interval within the macro limit.
            if(plan.Count==InputMacro.MaxSegments) plan.RemoveAt(0);
            plan.Add(Idle(horizon-plan.Sum(s=>s.Fields)));
            yield return plan.ToArray();
        }
    }

    sealed record BypassTarget(int OnsetField,int Hit,ContactBody A,ContactBody B);

    static BypassTarget? BypassFocus(
        AttributionTrial trial,AttributionResult result)
    {
        if(result.Cause!=null || result.Reordered.Length!=0 ||
           result.PrimaryEvidence is not {Unresolved.Count:0,OnsetField:>0} primary) return null;
        if(trial.FollowUp is {} run)
        {
            // When every pilot arm touched, require a measured starting
            // gap and an actual touch on both simple holds before probing.
            if(result.Animated(run.FirstId,run.SecondId) || result.Original.Length!=0 || result.ExperimentResult is not
               {StartingGap:>=1.25,Observations.Length:4} report ||
               report.Observations.Any(o=>o.FirstTouchField==0))
                return null;
            int limit=report.Approach is {Moved:true} start
                ? trial.Times.First(t=>t>start.StartField) : run.Field;
            var common=CommonBodies(trial,run.Paths,limit);
            var first=common.FirstOrDefault(x=>x.Root.Id==run.FirstId);
            var second=common.FirstOrDefault(x=>x.Root.Id==run.SecondId);
            if(first==null || second==null || Gap(first.Members,second.Members)<1.25) return null;
            for(int i=0;i<2;i++)
            {
                var observation=ObserveContact(trial.Paths[i],trial.Times,primary.OnsetField,first,second);
                if(observation.FirstTouchField==0 || observation.FirstMissingField!=0) return null;
            }
            return new(primary.OnsetField,run.LeftContact ? 0 : 1,first,second);
        }
        return OriginalTarget(trial,result);
    }

    static BypassTarget? OriginalTarget(AttributionTrial trial,AttributionResult result)
    {
        if(result.Original.Length!=1) return null;
        var pair=result.Original[0];
        var anchors=CommonBodies(trial,[],pair.ContactField);
        var a=anchors.FirstOrDefault(b=>b.Root.Id==pair.TargetId);
        var b=anchors.FirstOrDefault(b=>b.Root.Id==pair.ResponderId);
        if(a==null || b==null || Gap(a.Members,b.Members)<1.25) return null;
        var left=ObserveContact(trial.Paths[0],trial.Times,pair.OnsetField,a,b);
        var right=ObserveContact(trial.Paths[1],trial.Times,pair.OnsetField,a,b);
        int hit=left.FirstTouchField==pair.ContactField ? 0 : 1;
        var clear=hit==0 ? right : left;
        if((hit==0 ? left : right).FirstTouchField!=pair.ContactField ||
           clear.FirstMissingField!=0 || !(clear.MinimumGap>=1.25)) return null;
        return new(pair.OnsetField,hit,a,b);
    }

    static BypassEvidence? CheckBypass(AttributionTrial trial,PlaceEffect effect,
        BypassTarget focus,int index,int schedule,EncounterSample[] path)
    {
        var (onset,hit,a,b)=focus;
        var times=trial.Times;
        var contact=trial.Paths[hit];
        if(path.Length!=times.Length || path.Any(s=>s.Pace is not (>=0 and <=1) ||
           s.Objects.Concat(s.Additional).Where(o=>o.Missing==0).GroupBy(o=>o.Id).Any(g=>g.Count()>1)) ||
           !(Journey.Error(contact[^1].Scene,path[^1].Scene)<=.065)) return null;
        // Never transfer a local ID between runs on its number alone.
        for(int i=0;i<a.Start;i++)
            if(!path[i].Objects.SequenceEqual(contact[i].Objects) || path[i].Pace!=contact[i].Pace)
                return null;
        if(a.Start>0 && (a.Read(path[a.Start-1],true)==null || b.Read(path[b.Start-1],true)==null))
            return null;
        int end=Array.IndexOf(times,onset);
        bool Clear(int k)=>ClearThrough(path,a.Start,k,a,b,a.Members,b.Members);
        if(end<a.Start || !Clear(end)) return null;
        var observation=ObserveContact(path,times,times[^1],a,b);
        bool full=observation.FirstMissingField==0 && observation.MinimumGap>=1.25 && Clear(times.Length-1);
        if(observation.FirstMissingField is >0 && observation.FirstMissingField<=onset)
        {
            // Later samples may corroborate clearance through onset without
            // establishing the entire recovery interval. Keep the bound.
            observation=ObserveContact(path,times,onset,a,b);
            if(observation.FirstMissingField!=0 || !(observation.MinimumGap>=1.25)) return null;
        }
        return new(a.Root.Id,b.Root.Id,hit,full ? times[^1] : times[end],index,observation,
            Mean(effect,times,contact)-Mean(effect,times,path),full,new(hit,onset,schedule,full));
    }

    static BypassEvidence? VerifyBypasses(AttributionTrial trial,PlaceEffect effect,AttributionResult result)
    {
        if(trial.Bypasses.Length is 0 or >MaxBypassAttempts || BypassFocus(trial,result) is not {} focus)
            return null;
        var pulse=focus.Hit==0 ? effect.First : effect.Second;
        var plans=AvoidancePlans(pulse,focus.OnsetField,trial.Times[^1]).ToArray();
        HashSet<int> seen=[];
        BypassEvidence? best=null;
        for(int i=0;i<trial.Bypasses.Length;i++)
        {
            var probe=trial.Bypasses[i];
            int schedule=Array.FindIndex(plans,p=>SamePlan(p,probe.Plan));
            if(schedule<0 || !seen.Add(schedule)) return null;
            var evidence=CheckBypass(trial,effect,focus,i,schedule,probe.Path);
            if(best==null || evidence?.FullRecovery==true) best=evidence;
        }
        return best;
    }

    public static AttributionTrial ExploreBypasses(AttributionTrial trial,PlaceEffect effect,
        Func<InputSegment[],int[],EncounterSample[]> sample,CancellationToken cancel=default,
        EncounterMemory? memory=null)
    {
        if(trial.Bypasses.Length!=0 || BypassFocus(trial,Assess(trial,effect)) is not {} focus) return trial;
        var pulse=focus.Hit==0 ? effect.First : effect.Second;
        List<BypassAttempt> probes=[];
        var plans=AvoidancePlans(pulse,focus.OnsetField,trial.Times[^1]).ToArray();
        var last=memory?.PreferredBypass(effect);
        int preferred=last!=null && last.ContactPath==focus.Hit && last.OnsetField==focus.OnsetField
            ? last.Schedule : -1;
        foreach(int schedule in Enumerable.Range(0,plans.Length).OrderByDescending(i=>i==preferred))
        {
            var plan=plans[schedule];
            cancel.ThrowIfCancellationRequested();
            var path=sample([..plan],[..trial.Times]);
            cancel.ThrowIfCancellationRequested();
            probes.Add(new(plan,path));
            if(CheckBypass(trial,effect,focus,probes.Count-1,schedule,path)?.FullRecovery==true) break;
        }
        return trial with {Bypasses=probes.ToArray()};
    }
}
