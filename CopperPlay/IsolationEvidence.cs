namespace CopperPlay;

// Arm indexes are local to each bypass. Zero is the recorded bypass,
// one its original partner, then the contact probes and isolation paths.
public sealed record IsolationComparison(int Bypass,int Left,int Right,int ThroughField,
    int Changed,int HeldConstant,int Unknown,string Reason,ContactCandidate? Match)
{
    public IsolationMeasurement[] Interactions {get;init;}=[];
}

public sealed record IsolationMeasurement(int FirstId,int SecondId,ContactObservation? Left,
    ContactObservation? Right,string Outcome);

public static partial class ObjectAttribution
{
    readonly record struct Interaction(int A,int B)
    {
        public static Interaction Of(int a,int b)=>new(Math.Min(a,b),Math.Max(a,b));
        public static Interaction Of(ContactCandidate c)=>Of(c.TargetId,c.ResponderId);
    }

    // A competitor may arrive after unrelated objects have diverged. Require
    // the same unique two-sample arrival in both the original and new paths.
    // Keep local ID agreement here because these paths are not remapped.
    static Dictionary<int,ContactBody> IsolationBodies(AttributionTrial trial,EncounterSample[] left,
        EncounterSample[] right,int limit,HashSet<Interaction> known)
    {
        var bodies=CommonBodies(trial,[left,right],limit).ToDictionary(b=>b.Root.Id);
        if(known.All(e=>bodies.ContainsKey(e.A) && bodies.ContainsKey(e.B))) return bodies;
        var probe=trial with {Paths=[trial.Paths[0],trial.Paths[1],left,right]};
        int start=Math.Min(SharedPrefix(trial),SharedPrefix(probe));
        var original=new AttributionTracks(trial,start);
        var compared=new AttributionTracks(probe,start);
        foreach(var b in compared.Bindings)
        {
            if(b.Start<=start || trial.Times[b.Start-1]>=limit || b.Local.Any(id=>id!=b.Track.Id) ||
               !original.Bindings.Any(o=>o.Start==b.Start && o.Track==b.Track && o.Local.All(id=>id==b.Track.Id)))
                continue;
            bodies.TryAdd(b.Track.Id,new(b.Track,b.Start,[b.Track]));
        }
        return bodies;
    }

    // Re-anchor the earlier body at the arrival of its peer on each arm.
    static ContactBody? Align(ContactBody body,EncounterSample[] path,int start)
    {
        if(body.Start==start) return body;
        var parts=body.Read(path[start-1],true);
        return parts==null ? null : body with {Members=parts,Start=start};
    }

    // Sharing a hit field alone does not control for another interaction.
    // Every near interval must have the same relative geometry, including
    // the approach to contact, with fresh measurements throughout.
    static bool Unchanged(EncounterSample[] left,EncounterSample[] right,int[] times,int through,
        ContactBody a,ContactBody b)
    {
        int start=Math.Max(a.Start,b.Start);
        var p=Align(a,left,start)!.Members;var q=Align(b,left,start)!.Members;
        var r=Align(a,right,start)!.Members;var s=Align(b,right,start)!.Members;
        for(int k=start;k<times.Length && times[k]<=through;k++)
        {
            if(a.Read(left[k]) is not {} x || b.Read(left[k]) is not {} y ||
               a.Read(right[k]) is not {} u || b.Read(right[k]) is not {} v) return false;
            if((Interval(p,q,x,y,out _)<1.25 || Interval(r,s,u,v,out _)<1.25) &&
               (!SameGeometry(p,q,r,s) || !SameGeometry(x,y,u,v))) return false;
            p=x;q=y;r=u;s=v;
        }
        return true;
    }

    static AttributionResult EvaluateIsolation(AttributionTrial trial,PlaceEffect effect,
        AttributionResult baseline,ContactExperiment run,AttributionResult paired)
    {
        var expected=IsolationPlans(effect,run,paired).ToArray();
        // Historical captures may contain only the original matched arms.
        if(run.Isolation.Length!=0 && (expected.Length!=run.Isolation.Length ||
            expected.Zip(run.Isolation).Any(t=>t.First.Bypass!=t.Second.Bypass ||
                !SamePlan(t.First.Plan,t.Second.Plan))))
            return baseline with {Reason="invalid isolation intervention"};
        if(expected.Length==0 || paired.ExperimentResult is not {} report) return paired;
        var plans=run.Plans.Concat(run.Refinements.SelectMany(r=>r.Plans)).ToArray();
        var paths=run.Paths.Concat(run.Refinements.SelectMany(r=>r.Paths)).ToArray();
        var known=new HashSet<Interaction>();
        void Include(IEnumerable<ContactCandidate> contacts,IEnumerable<UnresolvedContact> unresolved)
        {
            foreach(var c in contacts) known.Add(Interaction.Of(c));
            foreach(var c in unresolved) known.Add(Interaction.Of(c.FirstId,c.SecondId));
        }
        Include(baseline.Original,baseline.PrimaryEvidence!.Unresolved);
        Include(baseline.Reordered,baseline.RepeatEvidence!.Unresolved);
        foreach(var pair in report.Pairs) Include(pair.Candidates,pair.Unresolved);
        List<IsolationComparison> comparisons=[];
        List<(int Exposure,ContactProbe Hit,ContactProbe Clear,ContactCandidate Candidate)> matches=[];

        foreach(int exposure in expected.Select(p=>p.Bypass).Distinct())
        {
            ContactProbe Arm(int n)=>new(exposure,plans[n],paths[n]);
            ContactProbe[] arms=[Arm(exposure),Arm(exposure^1),
                ..run.Probes.Concat(run.Isolation).Where(p=>p.Bypass==exposure)];
            for(int i=0;i<arms.Length;i++)
            for(int j=i+1;j<arms.Length;j++)
            {
                var left=arms[i];var right=arms[j];
                if(CommonFields(left.Plan,right.Plan)==trial.Times[^1]) continue;
                var screen=Evaluate(trial with {Paths=[left.Path,right.Path,trial.Paths[0],trial.Paths[1]],
                    ShortComparison=null,FollowUp=null},effect,true);
                if(screen.PrimaryEvidence is not {} stats)
                {
                    comparisons.Add(new(exposure,i,j,0,0,0,known.Count,screen.Reason,null));
                    continue;
                }
                int through=stats.OnsetField>0 ? stats.OnsetField : baseline.PrimaryEvidence.OnsetField;
                var bodies=IsolationBodies(trial,left.Path,right.Path,Math.Min(through,run.Field),known);
                var changed=new Dictionary<Interaction,(bool Left,int Field)>();
                List<IsolationMeasurement> measurements=[];
                int held=0,unknown=0;
                foreach(var edge in known)
                {
                    if(!bodies.TryGetValue(edge.A,out var a) || !bodies.TryGetValue(edge.B,out var b))
                    {
                        measurements.Add(new(edge.A,edge.B,null,null,"unbound"));
                        unknown++;
                        continue;
                    }
                    int start=Math.Max(a.Start,b.Start);
                    ContactObservation Observe(EncounterSample[] path)=>
                        Align(a,path,start) is {} first && Align(b,path,start) is {} second ?
                            ObserveContact(path,trial.Times,through,first,second) :
                            new(0,trial.Times[start-1],null);
                    var x=Observe(left.Path);
                    var y=Observe(right.Path);
                    static bool Clear(ContactObservation o)=>o.FirstMissingField==0 && o.MinimumGap>=1.25;
                    int previous=held;
                    if(x.FirstTouchField>0 && Clear(y)) changed.Add(edge,(true,x.FirstTouchField));
                    else if(y.FirstTouchField>0 && Clear(x)) changed.Add(edge,(false,y.FirstTouchField));
                    else if(Clear(x) && Clear(y) || x.FirstTouchField>0 && x.FirstTouchField==y.FirstTouchField &&
                        Unchanged(left.Path,right.Path,trial.Times,through,a,b)) held++;
                    else unknown++;
                    measurements.Add(new(edge.A,edge.B,x,y,changed.ContainsKey(edge) ? "changed" :
                        held>previous ? "constant" : x.FirstMissingField!=0 || y.FirstMissingField!=0 ?
                        "lost measurement" : "unmatched geometry"));
                }
                string Decide(out ContactCandidate? match)
                {
                    match=null;
                    if(unknown!=0) return "incomplete competitor evidence";
                    if(changed.Count==0) return "no changed contact";
                    bool linked=stats.Structure?.Relation==ContactRelation.SharedObject;
                    if(changed.Count!=1 && !(linked && changed.Count==2)) return "multiple changed contacts";
                    if(stats.OnsetField==0) return stats.Outcome;
                    if(stats.Unresolved.Count!=0 || screen.Original.Length!=changed.Count ||
                       screen.Original.Any(c=>!changed.TryGetValue(Interaction.Of(c),out var h) ||
                           h.Field!=c.ContactField)) return "uncontrolled contact";
                    var candidate=screen.Original[0];
                    var hit=changed[Interaction.Of(candidate)];
                    if(changed.Values.Any(c=>c!=hit)) return "different contact histories";
                    double end=left.Path[^1].Pace!.Value-right.Path[^1].Pace!.Value;
                    if(Math.Sign(candidate.Gain)*(hit.Left ? end : -end)<.015) return "transient response";
                    if(hit.Field<=CommonFields(left.Plan,right.Plan)) return "contact precedes change";
                    match=candidate;
                    matches.Add((exposure,hit.Left ? left : right,hit.Left ? right : left,candidate));
                    return "one interaction changed";
                }
                string why=Decide(out var match);
                comparisons.Add(new(exposure,i,j,through,changed.Count,held,unknown,why,match)
                    {Interactions=measurements.ToArray()});
            }
        }
        report=report with {Comparisons=comparisons.ToArray()};
        paired=paired with {ExperimentResult=report};
        if(matches.Count==0) return paired;
        var first=matches[0];
        if(matches.Select(m=>m.Candidate).Concat(report.Pairs.Select(p=>p.Match).OfType<ContactCandidate>())
           .Any(c=>c.TargetId!=first.Candidate.TargetId || c.ResponderId!=first.Candidate.ResponderId ||
               Math.Sign(c.Gain)!=Math.Sign(first.Candidate.Gain)))
            return paired with {Reason="conflicting isolated interactions"};
        var independent=matches.DistinctBy(m=>m.Exposure).ToArray();
        if(independent.Length<2) return paired with {Reason="unreplicated isolated interaction"};
        var second=independent[1];
        ContactProbe[] selected=[first.Hit,first.Clear,second.Hit,second.Clear];
        var confirmation=run with {Plans=selected.Select(s=>s.Plan).ToArray(),
            Paths=selected.Select(s=>s.Path).ToArray()};
        var result=EvaluateWindow(trial,effect,baseline,confirmation,confirmation.Plans,first.Candidate);
        return result with
        {
            Reason=result.Cause!=null ? "supported by isolated interactions" : result.ExperimentResult!.Reason,
            ExperimentResult=report with {Confirmation=result.ExperimentResult}
        };
    }
}
