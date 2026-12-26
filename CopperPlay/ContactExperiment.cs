namespace CopperPlay;

public sealed record ContactExperiment(int FirstId,int SecondId,int Field,bool LeftContact,
    InputSegment[][] Plans,EncounterSample[][] Paths)
{
    public ContactProbe[] Isolation {get;init;}=[];
    public ContactProbe[] Probes {get;init;}=[];
    public InterventionRound[] Refinements {get;init;}=[];
}

public sealed record InterventionRound(InputSegment[][] Plans,EncounterSample[][] Paths);

// Descriptive evidence through the original effect onset, independent of
// the gauge response. A truncated observation cannot establish avoidance.
public sealed record ContactObservation(int FirstTouchField,int FirstMissingField,double? MinimumGap);
public sealed record ContactExperimentResult(string Reason,ContrastDiagnostics? Narrow,ContrastDiagnostics? Wide,
    ContactCandidate[] NarrowContacts,ContactCandidate[] WideContacts)
{
    public IsolationComparison[] Comparisons {get;init;}=[];
    public PairAssessment[] Pairs {get;init;}=[];
    public ContactExperimentResult? Confirmation {get;init;}
    public ContactExperimentResult[] Refinements {get;init;}=[];
    public ContactObservation[] Observations {get;init;}=[];
    public double? NarrowGain {get;init;}
    public double? WideGain {get;init;}
    public double? StartingGap {get;init;}
    public ApproachStart? Approach {get;init;}
    public MotionRetry? Retry {get;init;}
    public string NarrowGeometry=>Geometry(0);
    public string WideGeometry=>Geometry(2);

    // Describe the nominated pair independently of the gauge. Seeing
    // different release times does not establish a fresh contact.
    string Geometry(int p)
    {
        if(Observations.Length!=4 || StartingGap==null) return "unbound pair";
        if(StartingGap<1.25) return "already close at anchor";
        var a=Observations[p];var b=Observations[p+1];
        if(a.FirstTouchField>0 && b.FirstTouchField>0) return "both touched";
        if(a.FirstTouchField==0 && b.FirstTouchField==0)
            return a.FirstMissingField!=0 || b.FirstMissingField!=0 ? "lost before touch" : "neither touched";
        var other=a.FirstTouchField>0 ? b : a;
        if(other.FirstMissingField!=0) return "lost bypass";
        return other.MinimumGap>=1.25 ? "touch and clearance" : "near bypass";
    }
}

public static partial class ObjectAttribution
{
    static ContactObservation ObserveContact(EncounterSample[] path,int[] times,int onset,
        ContactBody a,ContactBody b)
    {
        var x=a.Members;var y=b.Members;
        double? min=null;
        int touch=0;
        for(int i=a.Start;i<times.Length && times[i]<=onset;i++)
        {
            if(a.Read(path[i]) is not {} p || b.Read(path[i]) is not {} q)
            {
                if(touch==0 && x.Length==1 && y.Length==1 && times[i]<onset &&
                   SeparatedThrough(path,path,i,Array.FindLastIndex(times,t=>t<=onset),x[0],y[0],out var gap))
                    return new(0,0,Math.Min(min??gap,gap));
                return new(touch,times[i],min);
            }
            double distance=Interval(x,y,p,q,out _);
            min=Math.Min(min??distance,distance);
            if(touch==0 && distance<=1) touch=times[i];
            x=p;y=q;
        }
        return new(touch,0,min);
    }

    static ContactBody[] CommonBodies(AttributionTrial trial,EncounterSample[][] paths,int limit)
    {
        int common=0;
        var all=trial.Paths.Concat(paths).ToArray();
        while(common<trial.Times.Length && trial.Times[common]<limit &&
              all.All(p=>p[common].Pace==all[0][common].Pace &&
                  p[common].Objects.SequenceEqual(all[0][common].Objects))) common++;
        return ContactBody.Bind(trial,new AttributionTracks(trial,common),common)
            .Where(body=>body.Start==common).ToArray();
    }

    // An unrelated object can end the shared prefix before the pair arrives.
    // Use local IDs only to measure the intervention and guide refinement.
    // These observations never extend the anchors used for causal promotion.
    static ContactObservation[] ObserveArrivals(AttributionTrial trial,ContactExperiment run,
        ContactBody[] anchors,int limit,int onset)
    {
        var all=trial with {Paths=[..trial.Paths,..run.Paths]};
        int common=SharedPrefix(all);
        if(common>=trial.Times.Length || trial.Times[common]>=limit) return [];
        var bindings=AttributionTracks.Bind(all,common,limit);
        ContactBody? Local(int id,int p)
        {
            if(anchors.FirstOrDefault(b=>b.Root.Id==id) is {} anchor) return anchor;
            var b=bindings.FirstOrDefault(b=>b.Track.Id==id && b.Start>common);
            if(b==null) return null;
            var path=all.Paths[p];
            var local=b.Local[p];
            for(int i=b.Start-2;i<b.Start;i++)
            {
                var canonical=trial.Paths[0][i].Objects.Single(o=>o.Id==id);
                var sample=path[i];
                if(sample.Objects.Single(o=>o.Id==local).Shape!=canonical.Shape ||
                   sample.Groups.Any(g=>g.Parts.Any(o=>o.Id==local))) return null;
            }
            var track=path[b.Start-1].Objects.Single(o=>o.Id==local);
            return new(track,b.Start,[track]);
        }

        List<ContactObservation> observations=[];
        for(int p=0;p<all.Paths.Length;p++)
        {
            var path=all.Paths[p];
            var a=Local(run.FirstId,p);
            var b=Local(run.SecondId,p);
            if(a==null || b==null) return [];
            int start=Math.Max(a.Start,b.Start);
            if(Align(a,path,start) is not {} first || Align(b,path,start) is not {} second ||
               Gap(first.Members,second.Members)<1.25) return [];
            if(p>=trial.Paths.Length)
                observations.Add(ObserveContact(path,trial.Times,onset,first,second));
        }
        return observations.ToArray();
    }

    static bool SamePlan(InputSegment[] a,InputSegment[] b)=>a.Length==b.Length &&
        a.Zip(b).All(t=>t.First.Fields==t.Second.Fields && t.First.X==t.Second.X &&
            t.First.Y==t.Second.Y && DemonstrationPolicy.Same(t.First,t.Second));

    static int CommonFields(InputSegment[] a,InputSegment[] b)
    {
        static IEnumerable<InputSegment> Fields(InputSegment[] plan)=>
            plan.SelectMany(s=>Enumerable.Repeat(s,s.Fields));
        return Fields(a).Zip(Fields(b)).TakeWhile(t=>DemonstrationPolicy.Same(t.First,t.Second)).Count();
    }

    static AttributionResult EvaluateWindow(AttributionTrial trial,PlaceEffect effect,
        AttributionResult baseline,ContactExperiment run,InputSegment[][]? design=null,ContactCandidate? isolated=null)
    {
        AttributionResult? test=null;
        ContactObservation[] observations=[];
        double? narrow=null,wide=null,startingGap=null;
        ApproachStart? approach=null;
        AttributionResult Finish(string reason,ObjectCause? cause=null)=>baseline with
        {
            Cause=cause,Reason=cause!=null ? "supported by targeted experiment" : baseline.Reason,
            ExperimentResult=new(reason,test?.PrimaryEvidence,test?.RepeatEvidence,
                test?.Original??[],test?.Reordered??[])
            {
                Observations=observations,NarrowGain=narrow,WideGain=wide,StartingGap=startingGap,
                Approach=approach,Retry=cause==null ? RetryMotion(baseline,run,observations) : null
            }
        };
        // Re-evaluate the hypothesis against the original evidence. Re-tracking
        // must never silently attach a saved intervention to another pair.
        var focus=baseline.PrimaryEvidence?.Hypotheses.FirstOrDefault(c=>c.FirstId==run.FirstId &&
            c.SecondId==run.SecondId && c.ContactField==run.Field && c.LeftContact==run.LeftContact);
        if(focus==null || run.Field<5) return Finish("unconfirmed original encounter");
        var expected=design??Windows(effect,focus,trial.Times[^1]);

        if(run.Plans.Length!=4 || run.Paths.Length!=4 ||
           !expected.Zip(run.Plans).All(t=>SamePlan(t.First,t.Second))) return Finish("invalid intervention");
        var probe=trial with {Paths=run.Paths,ShortComparison=null,FollowUp=null};
        test=Evaluate(probe,effect,true);
        if(test.PrimaryEvidence==null) return Finish(test.Reason);
        double Gain(int p)=>Mean(effect,trial.Times,run.Paths[p])-Mean(effect,trial.Times,run.Paths[p+1]);
        narrow=Gain(0);wide=Gain(2);
        // Bind before divergence across the two experiments. A late arrival
        // is usable only if the shared history already established the ID.
        int limit=test.Cause is {} hitPair ? Math.Min(run.Field,
            Math.Min(hitPair.ContactField,hitPair.ReorderedContactField)) : run.Field;
        var anchors=CommonBodies(trial,run.Paths,limit);
        var first=anchors.FirstOrDefault(b=>b.Root.Id==run.FirstId);
        var second=anchors.FirstOrDefault(b=>b.Root.Id==run.SecondId);
        if(first!=null && second!=null)
        {
            startingGap=Gap(first.Members,second.Members);
            if(startingGap<1.25)
            {
                (first,second,approach)=EarlierAnchor(trial,run,first,second);
                startingGap=Gap(first.Members,second.Members);
            }
            observations=run.Paths.Select(path=>ObserveContact(path,trial.Times,
                baseline.PrimaryEvidence!.OnsetField,first,second)).ToArray();
        }
        else
            observations=ObserveArrivals(trial,run,anchors,limit,baseline.PrimaryEvidence!.OnsetField);
        if(baseline.Animated(run.FirstId,run.SecondId)) return Finish("component animation");
        if(test.Cause is not {} cause) return Finish(test.Reason);
        if(baseline.Exposure?.Supported!=true) return Finish("unsupported original effect");
        bool Includes(bool target,int id)=>(target ? cause.Target : cause.Responder).Id==id ||
            cause.Components is {} parts && parts.OnTarget==target && parts.Additional.Any(o=>o.Id==id);
        if(isolated!=null ? !Includes(true,isolated.TargetId) || !Includes(false,isolated.ResponderId) :
            !(Includes(true,run.FirstId) && Includes(false,run.SecondId) ||
              Includes(true,run.SecondId) && Includes(false,run.FirstId)))
            return Finish("different pair");
        if(Math.Sign(cause.ContactGain)!=Math.Sign(effect.MeanGain)*(run.LeftContact ? 1 : -1))
            return Finish("opposite contact effect");
        if(test.PrimaryEvidence!.Unresolved.Count!=0 || test.RepeatEvidence!.Unresolved.Count!=0 ||
            isolated==null && (baseline.Original.Length!=0 || baseline.Reordered.Length!=0))
            return Finish("competing encounter");
        bool Bound(ObjectTrack root,ObjectTrack[]? parts)
        {
            var body=anchors.FirstOrDefault(b=>root.Continues(b.Root));
            return body!=null && (parts??[root]).Length==body.Members.Length &&
                (parts??[root]).All(p=>body.Members.Any(p.Continues));
        }
        if(cause.Components?.Additional.Any(o=>!Bound(o,null))==true || !Bound(cause.Target,cause.Group?.TargetParts) ||
           !Bound(cause.Responder,cause.Group?.ResponderParts))
            return Finish("unverified identity across experiments");
        for(int p=0;p<4;p+=2)
        {
            var a=run.Paths[p];var b=run.Paths[p+1];
            var plan=expected[p];
            int prefix=CommonFields(plan,expected[p+1]);
            int hit=p==0 ? cause.ContactField : cause.ReorderedContactField;
            if(hit<=prefix || hit>baseline.PrimaryEvidence!.OnsetField)
                return Finish("contact outside intervention window");
            for(int i=0;i<trial.Times.Length && trial.Times[i]<=prefix;i++)
                if(a[i].Pace!=b[i].Pace || !a[i].Objects.SequenceEqual(b[i].Objects) ||
                   !a[i].Scene.SequenceEqual(b[i].Scene)) return Finish("inconsistent shared approach");
            if(!(Journey.Error(a[^1].Scene,trial.Paths[0][^1].Scene)<=.065) ||
               !(Journey.Error(b[^1].Scene,trial.Paths[1][^1].Scene)<=.065))
                return Finish("different final scene");
            double gain=p==0 ? narrow.Value : wide.Value;
            if(Math.Sign(gain)*(a[^1].Pace!.Value-b[^1].Pace!.Value)<.015)
                return Finish("transient response");
        }
        return Finish("supported",cause);
    }

    // Use one bounded search per fork, even for simultaneous
    // contacts. A missed measurement is a hypothesis, never a positive label.
    static UnresolvedContact? Focus(AttributionResult result)
    {
        if(result.Cause!=null || result.PrimaryEvidence==null) return null;
        var repeat=result.RepeatEvidence?.Hypotheses??[];
        return result.PrimaryEvidence.Hypotheses
            .Where(c=>c.ContactField>=5 && !result.Animated(c.FirstId,c.SecondId))
            .OrderByDescending(c=>repeat.Any(d=>c.FirstId==d.FirstId && c.SecondId==d.SecondId &&
                c.LeftContact==d.LeftContact))
            // Among equally replicated hypotheses, test measured relative
            // travel first. It cannot supply a missing contact or bypass.
            .ThenByDescending(c=>result.Motions.Any(m=>m.Relation==ContactRelation.SeparateMotion &&
                m.Matches(c.FirstId,c.SecondId)))
            .ThenBy(c=>c.Reason=="different release")
            .ThenBy(c=>c.ContactField).ThenBy(c=>c.FirstId).ThenBy(c=>c.SecondId).FirstOrDefault();
    }

    // Preserve the observed approach, then exchange two equal pulses before
    // the predicted encounter. Use a second intervention window for replication.
    static InputSegment[][] Windows(PlaceEffect effect,UnresolvedContact focus,int horizon)
    {
        // For exploratory contacts begin the contrast immediately. A
        // short swap ending at impact can be invisible to buffered input.
        // Compensate later while keeping both arms equally exposed.
        if(focus.Reason is "unobserved alternative" or "different release" or "different proximity")
        {
            int width=Math.Min(Math.Min(InputMacro.MaxDuration,(horizon-1)/2),
                Math.Max(effect.First.Fields,focus.ContactField));
            InputSegment[] Pulse(int fields,bool reverse)
            {
                List<InputSegment> segments=[
                    (reverse ? effect.Second : effect.First) with {Fields=fields},
                    (reverse ? effect.First : effect.Second) with {Fields=fields}];
                // Do not replay an existing short or long ordering verbatim.
                int pause=fields==effect.First.Fields || 2*fields==effect.First.Fields ? 1 : 0;
                if(pause!=0) segments.Insert(1,new([],pause,0,0));
                for(int left=horizon-2*fields-pause;left>0;left-=InputMacro.MaxDuration)
                    segments.Add(new([],Math.Min(left,InputMacro.MaxDuration),0,0));
                return segments.ToArray();
            }
            int shortPulse=Math.Max(1,width*2/3);
            return [Pulse(shortPulse,false),Pulse(shortPulse,true),Pulse(width,false),Pulse(width,true)];
        }
        int end=focus.ContactField;
        var lead=focus.LeftContact ? effect.First : effect.Second;
        var other=focus.LeftContact ? effect.Second : effect.First;
        InputSegment[] Plan(int width,bool reverse)
        {
            int prefix=end-2*width;
            List<InputSegment> plan=[];
            if(prefix>0) plan.Add(lead with {Fields=prefix});
            plan.Add((reverse ? other : lead) with {Fields=width});
            plan.Add((reverse ? lead : other) with {Fields=width});
            // The intervention can end much earlier than the original
            // hold. Split the longer neutral tail at the macro boundary.
            for(int left=horizon-end;left>0;left-=InputMacro.MaxDuration)
                plan.Add(new([],Math.Min(left,InputMacro.MaxDuration),0,0));
            return plan.ToArray();
        }
        int wide=end/2,narrow=Math.Max(1,end/3);
        return [Plan(narrow,false),Plan(narrow,true),Plan(wide,false),Plan(wide,true)];
    }

    static AttributionTrial Target(AttributionTrial trial,PlaceEffect effect,
        Func<InputSegment[],int[],EncounterSample[]> sample,CancellationToken cancel)
    {
        var baseline=Assess(trial,effect);
        var focus=Focus(baseline);
        if(focus==null) return trial;
        EncounterSample[][] Capture(InputSegment[][] plans)
        {
            var paths=plans.Select(plan=>
            {
                cancel.ThrowIfCancellationRequested();
                return sample([..plan],[..trial.Times]);
            }).ToArray();
            cancel.ThrowIfCancellationRequested();
            return paths;
        }
        var initial=Windows(effect,focus,trial.Times[^1]);
        var run=new ContactExperiment(focus.FirstId,focus.SecondId,focus.ContactField,focus.LeftContact,
            initial,Capture(initial));
        List<InterventionRound> rounds=[];
        var result=EvaluateWindow(trial,effect,baseline,run);
        var pilot=result.ExperimentResult!;
        List<ContactExperimentResult> history=[];
        while(Refine(trial,effect,baseline,run,result,rounds.Count) is {} plans)
        {
            var paths=Capture(plans);
            rounds.Add(new(plans,paths));
            result=EvaluateWindow(trial,effect,baseline,run with {Plans=plans,Paths=paths},plans);
            history.Add(result.ExperimentResult!);
        }
        run=run with {Refinements=rounds.ToArray()};
        var evidence=result with {ExperimentResult=pilot with {Refinements=history.ToArray()}};
        var probes=ContactPlans(effect,run,evidence).Select(p=>
        {
            cancel.ThrowIfCancellationRequested();
            return new ContactProbe(p.Bypass,p.Plan,sample([..p.Plan],[..trial.Times]));
        }).ToArray();
        cancel.ThrowIfCancellationRequested();
        run=run with {Probes=probes};
        if(probes.Length==0) return trial with {FollowUp=run};
        var paired=EvaluatePairs(trial,effect,baseline,run,evidence);
        var isolation=IsolationPlans(effect,run,paired).Select(p=>
        {
            cancel.ThrowIfCancellationRequested();
            return new ContactProbe(p.Bypass,p.Plan,sample([..p.Plan],[..trial.Times]));
        }).ToArray();
        cancel.ThrowIfCancellationRequested();
        return trial with {FollowUp=run with {Isolation=isolation}};
    }
}
