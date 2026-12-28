namespace CopperPlay;

public sealed record TransitionTrial(InputSegment[] Plan,StateTrial Outcome)
{
    public bool Fresh {get;init;}
    public int? ExtendedThrough {get;init;}
}
public sealed record TransitionPractice(bool? Before,bool? After,string Stop,TransitionTrial[] Trials)
{
    public string? ArchiveStop {get;init;}
    public bool? AfterArchive {get;init;}
    public string? FreshReason {get;init;}
    public SwitchWindow? Window {get;init;}
    public TimingContrast[] DelayedTiming {get;init;}=[];
    public InputSegment[]? PreferredPlan {get;init;}
    public TimingSelection? Selection {get;init;}
    public bool? LaterHigher=>DelayedTiming is [var first,var second] && first.LaterHigher==second.LaterHigher
        ? first.LaterHigher : null;
    public int FreshCount=>Trials.Count(t=>t.Fresh);
    public int ExtendedCount=>Trials.Count(t=>t.ExtendedThrough!=null);
}

// The host runs each sample from the same private checkpoint. Only the
// target prefix is read, and neither its outcome nor a duplicate can be
// requested as practice, even with a different continuation.
public sealed partial class ContrastTransfer
{
    public TransitionPractice? PracticeTransitions(InputSegment[] target,int[] times,EncounterSample[] prefix,
        int budget,Func<InputSegment[],int[],EncounterSample[]> sample,
        InputSegment[][]? available=null,CancellationToken cancel=default)=>
        PracticeTransitions(target,times,prefix,budget,sample,available,0,null,cancel);

    public TransitionPractice? PracticeTransitions(InputSegment[] target,int[] times,EncounterSample[] prefix,
        int budget,Func<InputSegment[],int[],EncounterSample[]> sample,InputSegment[][]? available,
        int freshBudget,Func<InputSegment[],int[],EncounterSample[]>? freshSample,CancellationToken cancel=default)
    {
        if(Read(target,times,prefix) is not {} p) return null;
        StateTrial Run(InputSegment[] plan,bool fresh)
        {
            var request=TransitionPlans.Copy(plan);
            int[] requestedMarks=[..marks];
            var path=(fresh ? freshSample! : sample)(request,requestedMarks);
            cancel.ThrowIfCancellationRequested();
            if(path==null || !marks.AsSpan().SequenceEqual(requestedMarks) ||
                !TransitionPlans.Unchanged(plan,request)) return new("unknown");
            return Observe(plan,marks,path);
        }
        return models.Practice(p.Code,p.Motion,p.Extrapolated,high,low,Confirmation,true,budget,available,
            freshBudget,freshSample!=null,()=>Frames(prefix),Run,cancel);
    }
}

public sealed partial class StateTransfer
{
    public TransitionPractice? PracticeTransitions(PhysicalResponseProbe prefix,InputSegment[] target,
        int budget,Func<InputSegment[],int[],PhysicalResponseProbe> sample,
        InputSegment[][]? available=null,CancellationToken cancel=default)=>
        PracticeTransitions(prefix,target,budget,sample,available,0,null,cancel);

    public TransitionPractice? PracticeTransitions(PhysicalResponseProbe prefix,InputSegment[] target,
        int budget,Func<InputSegment[],int[],PhysicalResponseProbe> sample,InputSegment[][]? available,
        int freshBudget,Func<InputSegment[],int[],PhysicalResponseProbe>? freshSample,CancellationToken cancel=default)
    {
        StateTrial Run(InputSegment[] plan,int fields,bool fresh)
        {
            var request=TransitionPlans.Copy(plan);
            var requestedMarks=Enumerable.Range(1,fields).ToArray();
            var probe=(fresh ? freshSample! : sample)(request,requestedMarks);
            cancel.ThrowIfCancellationRequested();
            if(probe==null || !requestedMarks.SequenceEqual(Enumerable.Range(1,fields)) ||
                !TransitionPlans.Unchanged(plan,request)) return new("unknown");
            return Observe(probe,plan);
        }
        return check.Practice(prefix,target,budget,available,freshBudget,freshSample!=null,Run,cancel);
    }
}

public sealed partial class PhysicalResponseProbe
{
    internal sealed partial class StateCheck
    {
        internal TransitionPractice? Practice(PhysicalResponseProbe prefix,InputSegment[] target,int budget,
            InputSegment[][]? available,int freshBudget,bool canSample,
            Func<InputSegment[],int,bool,StateTrial> observe,CancellationToken cancel)
        {
            if(models.Inconsistent || Read(prefix,target) is not {} p) return null;
            int fields=timing.ProjectedContact-1;
            return models.Practice(p.Code,p.Motion,false,high,low,fields,false,budget,available,
                freshBudget,canSample,()=>prefix.fingerprints.Take(end).Select(f=>f.Frame).ToArray(),
                (plan,fresh)=>observe(plan,fields,fresh),cancel);
        }
    }
}

internal static class TransitionPlans
{
    internal static InputSegment[] Copy(InputSegment[] plan)=>
        plan.Select(s=>s with {Held=[..s.Held]}).ToArray();

    // A sampler receives private copies. If it rewrites them, the returned
    // measurements cannot be attributed to the requested experiment.
    internal static bool Unchanged(InputSegment[] expected,InputSegment[] actual)=>
        expected.Length==actual.Length && expected.Zip(actual).All(pair=>
            pair.Second is {Held:not null} && pair.First.Fields==pair.Second.Fields &&
            pair.First.X==pair.Second.X && pair.First.Y==pair.Second.Y &&
            pair.First.Held.SequenceEqual(pair.Second.Held));

    // Shift just one edge at a time. Include offsets on both sides, plus
    // a control reversal with exactly the same active and neutral times.
    internal static IEnumerable<string> Neighbours(string code)
    {
        for(int i=1;i<code.Length;i++)
        {
            if(code[i]==code[i-1]) continue;
            // A one-field pulse cannot get any shorter without disappearing.
            // Either neighbour can absorb it. Keep these controls in reserve
            // for the opposite side of a measured one-field extension.
            if(i+1<code.Length && code[i]!='-' && code[i]!=code[i+1] && code[i-1]!=code[i+1])
            {
                yield return code[..i]+code[i-1]+code[(i+1)..];
                yield return code[..i]+code[i+1]+code[(i+1)..];
            }
            for(int step=1;step<code.Length;step*=2)
            {
                if(i>step && code.AsSpan(i-step-1,step+1).IndexOfAnyExcept(code[i-1])<0)
                    yield return code[..(i-step)]+new string(code[i],step)+code[i..];
                if(i+step<code.Length && code.AsSpan(i,step+1).IndexOfAnyExcept(code[i])<0)
                    yield return code[..i]+new string(code[i-1],step)+code[(i+step)..];
            }
        }
        yield return new string(code.Select(c=>c=='-' ? '-' : c=='0' ? '1' : '0').ToArray());
    }

    // Moving either edge of a one-field pulse changes its duration or
    // removes it. Move both edges together to isolate the effect of timing.
    // Require room on both sides without erasing any neighbouring phase.
    internal static (string Earlier,string Later)? PulseTiming(string code)
    {
        for(int i=2;i+2<code.Length;i++)
        {
            char left=code[i-1],pulse=code[i],right=code[i+1];
            if(pulse=='-' || left==pulse || right==pulse || code[i-2]!=left || code[i+2]!=right)
                continue;
            return (code[..(i-1)]+pulse+right+code[(i+1)..],
                code[..i]+left+pulse+code[(i+2)..]);
        }
        return null;
    }

    internal static InputSegment[] Plan(string code,InputSegment high,InputSegment low)
    {
        List<InputSegment> result=[];
        for(int i=0;i<code.Length;)
        {
            int end=i+1;
            while(end<code.Length && code[end]==code[i] && end-i<InputMacro.MaxDuration) end++;
            string[] held=code[i] switch {'1'=>high.Held,'0'=>low.Held,_=>[]};
            result.Add(new([..held],end-i,0,0));
            i=end;
        }
        return result.ToArray();
    }

    internal static string? Encode(InputSegment[] plan,InputSegment high,InputSegment low,int fields)
    {
        char[] result=new char[fields];
        int i=0;
        foreach(var part in plan)
        {
            if(part is not {Fields:>0,Held:not null} || !DemonstrationPolicy.Movable(part)) return null;
            char c=part.Held.Length==0 ? '-' : DemonstrationPolicy.Same(part,high) ? '1' :
                DemonstrationPolicy.Same(part,low) ? '0' : '?';
            if(c=='?') return null;
            int n=Math.Min(fields-i,part.Fields);
            Array.Fill(result,c,i,n);
            i+=n;
            if(i==fields) return new(result);
        }
        return null;
    }
}

internal sealed partial class StateModels
{
    static string Sequence(string code)=>
        new(code.Where((c,i)=>i==0 || c!=code[i-1]).ToArray());

    static int RunEnd(string code,int start)
    {
        int i=start+1;
        while(i<code.Length && code[i]==code[start]) i++;
        return i;
    }

    // Same sequence and horizon, but the actions may happen in entirely
    // different intervals. Prefer a majority of each phase in common,
    // including neutral spans. A single field is indivisible.
    bool Nearby(string target,string candidate)
    {
        if(Math.Abs(Offset(target,candidate).Shift)==1) return true;
        bool local=true;
        int a=0,b=0;
        while(a<target.Length)
        {
            int x=RunEnd(target,a),y=RunEnd(candidate,b);
            int overlap=Math.Min(x,y)-Math.Max(a,b);
            if(overlap<=0) return false;
            if(2*overlap<=Math.Max(x-a,y-b)) local=false;
            a=x;
            b=y;
        }
        // Even a partial overlap can complete a controlled comparison
        // when we already measured the opposite inputs at those times.
        return local || samples.Any(s=>Reversed(candidate,s.Code));
    }

    // In a sparse library one recording can end a phase earlier than
    // another. Match the shared approach before using that last change.
    // A common released tail must not inflate the amount of agreement.
    static bool SharedApproach(string a,string b)
    {
        int end=a.Length;
        if(a[^1]=='-' && b[^1]=='-')
        {
            end=a.AsSpan().TrimEnd('-').Length;
            if(end!=b.AsSpan().TrimEnd('-').Length) return false;
        }
        int same=0;
        for(int i=0;i<end;i++) if(a[i]==b[i]) same++;
        if(a[0]=='-' || same*2<=end) return false;

        int x=0,y=0,moved=0;
        while(true)
        {
            if(a[x]!=b[y]) return false;
            int u=RunEnd(a,x),v=RunEnd(b,y);
            int overlap=Math.Min(u,v)-Math.Max(x,y);
            if(u==end || v==end)
            {
                // At least one shared transition and exactly one extra
                // terminal phase. Its onset truncates the previous phase.
                if(x==0 || u==v || 2*overlap<Math.Min(u-x,v-y)) return false;
                return u==end ? RunEnd(b,v)==end : RunEnd(a,u)==end;
            }
            if(2*overlap<Math.Max(u-x,v-y)) return false;
            if(u!=v && ++moved>1) return false;
            x=u;
            y=v;
        }
    }

    // A wider change can still bracket the target with a measured plan.
    // All transition times must interpolate at the same fraction. Checking
    // each time independently would accept unrelated changes in duration.
    static bool Brackets(string target,string candidate,string measured)
    {
        int a=0,b=0,c=0,left=0,right=0;
        while(a<target.Length)
        {
            a=RunEnd(target,a);
            b=RunEnd(candidate,b);
            c=RunEnd(measured,c);
            if(a==b && a==c) continue;
            if(Math.Sign(b-a)!=Math.Sign(a-c)) return false;
            if(left==0) (left,right)=(b-a,a-c);
            else if((b-a)*right!=(a-c)*left) return false;
        }
        return left!=0;
    }

    // Keep every transition time fixed and change one held set. A
    // replacement must not erase a transition or introduce a new one.
    static bool OneReplacement(string target,string code)
    {
        int changes=0;
        for(int i=0;i<target.Length;i++)
        {
            bool edge=i==0 || target[i]!=target[i-1];
            if(edge!=(i==0 || code[i]!=code[i-1])) return false;
            if(edge && target[i]!=code[i] && ++changes>1) return false;
        }
        return changes==1;
    }

    // Signed displacement when exactly one transition moved. Zero means
    // the two prefixes do not form a single-edge timing comparison.
    static (int Edge,int Shift) Offset(string target,string candidate,bool allowRemoval=false)
    {
        int a=0,b=target.Length;
        while(a<b && target[a]==candidate[a]) a++;
        while(b>a && target[b-1]==candidate[b-1]) b--;
        if(a==0 || a==b || b==target.Length ||
            target.AsSpan(a,b-a).IndexOfAnyExcept(target[a])>=0 ||
            candidate.AsSpan(a,b-a).IndexOfAnyExcept(candidate[a])>=0) return default;
        if(target[a-1]==candidate[a] && target[b]==target[a]) return (a,b-a);
        if(target[a-1]==target[a] && target[b]==candidate[a]) return (b,a-b);
        // A single active field between distinct neighbours can disappear
        // into either one. Only the matching extension tells us which edge
        // to test. This is not a same-sequence timing measurement.
        if(allowRemoval && b==a+1 && target[a]!='-' && target[a-1]!=target[b] &&
            target[a-1]!=target[a] && target[b]!=target[a])
        {
            if(candidate[a]==target[a-1]) return (a,1);
            if(candidate[a]==target[b]) return (b,-1);
        }
        return default;
    }

    // A wider shift cannot narrow a one-field bracket. Test a different
    // exposure while preserving the switch time.
    string? BoundaryProbe(string target,Sample[] matched,bool challenge,bool allowLead,
        Func<string,bool> eligible,CancellationToken cancel)
    {
        int edge=RunEnd(target,0);
        if(edge<2 || edge+1>=target.Length) return null;
        bool? earlier=null,later=null;
        foreach(var sample in matched)
        {
            switch(Offset(target,sample.Code).Shift)
            {
                case -1: earlier=sample.Lower; break;
                case 1: later=sample.Lower; break;
            }
        }
        if(earlier==null || later==null) return null;
        bool unanimous=earlier==later;
        if(unanimous && (target[^1]=='-' || edge+2>=target.Length ||
            matched.Any(s=>s.Lower!=earlier))) return null;
        if(!unanimous && target[^1]!='-')
        {
            var (left,right)=Interval(0,0);
            double travel=ResponseState.Estimate(target,0,0,0,0).Travel;
            if(right-left>1e-9 && Math.Abs(2*travel-left-right)<=1e-9)
                return target[..^1]+"-";
        }
        // A reversal on both sides can place the target in an unresolved
        // margin even if the prior and the point estimate agree.
        bool margin=target[^1]!='-' && Window(target) is {Lower:null};
        if(!challenge && !margin || visual || Remaining!=0) return null;

        // Ask both possible results in isolation. No invented measurements
        // enter the study, even if a probe fails or the caller cancels.
        var scratch=new StateModels(false);
        scratch.samples.AddRange(samples);
        bool Separates(string probe)
        {
            bool? Predict(bool lower)
            {
                scratch.samples.Add(new(probe,.5,lower,[]));
                var prediction=scratch.Decide(target,.5).PredictedLower;
                scratch.samples.RemoveAt(scratch.samples.Count-1);
                return prediction;
            }
            return Predict(false) is bool a && Predict(true) is bool b && a!=b;
        }
        if(unanimous)
        {
            // Both neighbouring timings can miss a short overlap. Keep
            // the initial hold, onset and final input. One idle field
            // inside the second hold changes its dose but not its age.
            string gap=target[..^2]+"-"+target[^1];
            return eligible(gap) && Separates(gap) ? gap : null;
        }
        if(target[^1]!='-')
        {
            // If switching earlier favoured the first control, shortening
            // the second hold could itself explain the reversal. Preserve
            // that entire hold and the switch time by delaying the start.
            string shorter=earlier==(target[0]=='0') ? "-"+target[1..] : target[..^1]+"-";
            return Separates(shorter) ? shorter : null;
        }
        // Keep the entire first hold and the release. Change one idle
        // field, preferring the longest possible unchanged approach.
        char alternate=target[0]=='1' ? '0' : '1';
        for(int i=target.Length-1;i>edge;i--)
        {
            cancel.ThrowIfCancellationRequested();
            string pulse=target[..i]+alternate+target[(i+1)..];
            if(eligible(pulse) && Separates(pulse)) return pulse;
        }
        // A single example on one side cannot establish timing. Check
        // whether a lead-in could enable a discriminating second trial.
        if(!allowLead || samples.Count(s=>s.Lower==later)!=1) return null;
        string lead=alternate+target[..^1];
        string tail=target[..^1]+alternate;
        if(!eligible(lead) || !eligible(tail)) return null;
        scratch.samples.Add(new(lead,.5,later.Value,[]));
        return Separates(tail) ? lead : null;
    }

    // A plausible prediction is not necessarily a tested transition.
    // Only prefix pictures and completed measurements can justify a probe.
    string? EvidenceGap(string target,string sequence,double motion,StateTrial forecast,int initial,
        Func<byte[][]> frames)
    {
        if(forecast.PredictedLower is not bool lower) return "undecided";
        var same=samples.Where(s=>Sequence(s.Code)==sequence).ToArray();
        if(same.Any(s=>s.Lower==lower) && same.Any(s=>s.Lower!=lower)) return "split outcomes";
        if(samples.Count==initial)
        {
            // A steady input has normalized travel zero or one at every
            // release time. Confidence from the input alone says nothing
            // about how long it has to be held.
            if(sequence.Length==2 && sequence[1]=='-' && same.Length<2) return "untested duration";
            var average=Fit(target,motion).Average;
            bool strong=average is {} a && a.Lower==lower && a.HigherFraction is <.25 or >.75;
            return strong || forecast.Timing?.Lower==lower ? null : "no measurement";
        }
        if(samples.Skip(initial).Any(s=>Sequence(s.Code)==sequence && s.Lower==lower)) return null;
        var prefix=frames();
        if(samples.Skip(initial).All(s=>SameFrames(s,prefix))) return "indistinguishable motion";
        return null;
    }

    internal TransitionPractice Practice(string target,double motion,bool extrapolated,InputSegment high,
        InputSegment low,int fields,bool neutral,int budget,InputSegment[][]? available,
        int freshBudget,bool canSample,Func<byte[][]> frames,Func<InputSegment[],bool,StateTrial> observe,
        CancellationToken cancel)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(budget);
        ArgumentOutOfRangeException.ThrowIfNegative(freshBudget);
        if(freshBudget>0 && (available==null || !canSample))
            throw new ArgumentException("Fresh practice requires a recording library and a checkpoint sampler.");
        cancel.ThrowIfCancellationRequested();
        List<TransitionTrial> trials=[];
        var forecast=Decide(target,motion,extrapolated);
        var before=forecast.PredictedLower;
        bool generating=available==null;
        int archived=0;
        string? archiveStop=null,request=null;
        bool? afterArchive=null;
        TransitionPractice Finish(string reason)=>new(before,forecast.PredictedLower,reason,trials.ToArray())
        {
            ArchiveStop=generating ? archiveStop : reason,
            AfterArchive=generating ? afterArchive : forecast.PredictedLower,
            FreshReason=request,
            Window=forecast.Window
        };
        if(samples.Any(s=>s.Code==target)) return Finish("already measured");
        string sequence=Sequence(target);
        if(sequence.Length==1) return Finish("no transition");
        int end=target.Length;
        // A switch followed by a release leaves two explanations for
        // a delayed effect. Keep the release and remove just the switch.
        // A different release time needs its own measured switched arm.
        bool separate=before==null && sequence.Length==3 && sequence[2]=='-' && sequence[0]!='-';
        static int Release(string code)=>code.IndexOf('-');
        bool Control(string code)=>separate && code[0]==target[0] && code[^1]=='-' &&
            Sequence(code).Length==2;
        Dictionary<string,string> pool=new();
        Dictionary<string,string> shorter=new();
        HashSet<string>? recorded=available!=null && freshBudget>0 ? new() : null;
        // Sparse paired recordings can leave a new study with only its
        // two calibration holds. Once we have any local measurement,
        // do not extrapolate across different endings.
        Dictionary<string,string>? alternatives=available!=null && neutral && samples.Count==2 ? new() : null;
        void Offer(string code)
        {
            string key=code[..end];
            if(generating && recorded?.Contains(key)==true) return;
            if(key==target || key.All(c=>c=='-') || !neutral && key.Contains('-') ||
                samples.Any(s=>s.Code==key)) return;
            if(Sequence(key)!=sequence && !Reversed(target,key) && !OneReplacement(target,key))
            {
                if(Offset(target,key,allowRemoval:true).Shift!=0) shorter.TryAdd(key,code);
                if(!Control(key))
                {
                    if(alternatives!=null && !shorter.ContainsKey(key) && SharedApproach(target,key))
                        alternatives.TryAdd(key,code);
                    return;
                }
            }
            pool.TryAdd(key,code);
        }
        string Extend(string key)
        {
            // Full-rate studies continue holding until the original
            // release. Paired probes release at the forecast boundary.
            int held=neutral ? end : Math.Min(high.Fields,fields);
            return key.PadRight(held,key[^1]).PadRight(fields,'-');
        }
        void Generate()
        {
            if(separate) Offer(new string(target[0],Release(target)).PadRight(fields,'-'));
            foreach(string key in TransitionPlans.Neighbours(target)) Offer(Extend(key));
        }
        if(budget==0 && freshBudget==0) return Finish("budget");
        if(available==null) Generate();
        else foreach(var plan in available)
        {
            cancel.ThrowIfCancellationRequested();
            if(plan!=null && TransitionPlans.Encode(plan,high,low,fields) is {} code)
            {
                recorded?.Add(code[..end]);
                Offer(code);
            }
        }

        int initial=samples.Count;
        (string Earlier,string Later)? pulse=null;
        bool StartFresh(string reason)
        {
            if(generating) return false;
            request=EvidenceGap(target,sequence,motion,forecast,initial,frames);
            if(request==null || freshBudget==0) return false;
            cancel.ThrowIfCancellationRequested();
            archiveStop=reason;
            afterArchive=forecast.PredictedLower;
            archived=trials.Count;
            generating=true;
            budget=freshBudget;
            pool.Clear();
            shorter.Clear();
            alternatives=null;
            Generate();
            if(samples.Count==initial && freshBudget>=2 && TransitionPlans.PulseTiming(target) is {} pair &&
                !recorded!.Contains(pair.Earlier) && !recorded.Contains(pair.Later) &&
                !samples.Any(s=>s.Code==pair.Earlier || s.Code==pair.Later))
            {
                pulse=pair;
                Offer(Extend(pair.Earlier));
                Offer(Extend(pair.Later));
            }
            return true;
        }

        (int Edge,int Shift) pending=default;
        HashSet<int> inconclusive=[];
        bool triedBoundary=false,measuredLead=false;
        bool Eligible(string code)=>!recorded!.Contains(code) && !samples.Any(s=>s.Code==code);
        while(true)
        {
            cancel.ThrowIfCancellationRequested();
            var matched=samples.Where(s=>Sequence(s.Code)==sequence).ToArray();
            // Finish a one-field bracket even if the first side just
            // changed a split decision into apparent agreement.
            string? other=pending.Shift==0 ? null : pool.Keys.FirstOrDefault(c=>
                Offset(target,c)==(pending.Edge,-pending.Shift));
            if(other==null && pending.Shift!=0)
            {
                other=shorter.Keys.FirstOrDefault(c=>
                    Offset(target,c,allowRemoval:true)==(pending.Edge,-pending.Shift));
                if(other!=null) pool.TryAdd(other,shorter[other]);
            }
            if(pulse is {} pair)
            {
                if(pool.ContainsKey(pair.Earlier)) other=pair.Earlier;
                else if(pool.ContainsKey(pair.Later)) other=pair.Later;
            }
            // A bounded response can have only one example inside.
            // Waiting for two identical labels wastes the remaining
            // budget once both limits already settle this query.
            if(other==null && forecast.Window?.Lower!=null) return Finish("supported");
            string? boundary=null;
            int remaining=budget-(trials.Count-archived);
            if(other==null && archiveStop!=null && neutral && !triedBoundary && remaining>0 &&
                sequence.Length==2 && sequence[0]!='-' && matched.Length>=2 &&
                BoundaryProbe(target,matched,measuredLead || afterArchive!=null && forecast.PredictedLower!=afterArchive,
                    !measuredLead && remaining>=2,Eligible,cancel) is {} probe && Eligible(probe))
            {
                boundary=probe;
                pool.Add(probe,Extend(probe));
                other=probe;
            }
            // A strong estimate based only on the two reference holds
            // cannot settle an untried switch, release or resumption.
            if(other==null && forecast.PredictedLower is bool lower && matched.Count(s=>s.Lower==lower)>=2)
            {
                var average=Fit(target,motion).Average;
                bool strong=average is {} a && a.Lower==lower && a.HigherFraction is <.25 or >.75;
                if(strong || forecast.Timing?.Lower==lower) return Finish("supported");
            }
            if(trials.Count-archived==budget)
            {
                if(StartFresh("budget")) continue;
                return Finish("budget");
            }

            // Complete a bracket before adding more examples on one side.
            // Use a reversal at identical timing before changing several
            // durations together in a sparse recording library.
            var offsets=matched.Select(s=>Offset(target,s.Code)).Where(x=>x.Shift!=0).ToArray();
            // Timing needs two examples of each outcome. If both sides
            // of a release agree but only one example supports the other
            // outcome, probe just beyond that example before collecting
            // more evidence on the already well sampled side.
            int scarce=0;
            // A measured lead-in provides the extra observation without
            // belonging to the original release sequence.
            if(forecast.PredictedLower==null && sequence.Length==2 && sequence[1]=='-' &&
                (matched.Length>=3 || measuredLead))
            {
                int lowerCount=samples.Count(s=>s.Lower);
                bool rareLower=lowerCount==1;
                if(rareLower || samples.Count-lowerCount==1)
                {
                    int release=Release(target);
                    bool Supports(int time)=>matched.Any(s=>s.Lower!=rareLower && Release(s.Code)==time);
                    if(measuredLead || Supports(release-1) && Supports(release+1))
                        foreach(var s in matched)
                            if(s.Lower==rareLower) scarce=Release(s.Code)-release;
                }
            }
            int Rank(string code)
            {
                var (edge,shift)=Offset(target,code);
                if(shift!=0)
                {
                    if(scarce<0 && shift<scarce || scarce>0 && shift>scarce) return -1;
                    // A missing measurement supplies no side of a bracket.
                    // Try other nearby edges before widening this one.
                    if(Math.Abs(shift)>1 && inconclusive.Contains(edge)) return 2;
                    if(offsets.Any(x=>x.Edge==edge && Math.Sign(x.Shift)==Math.Sign(shift))) return 2;
                    return offsets.Any(x=>x.Edge==edge) ? 0 : 1;
                }
                if(Control(code)) return 2;
                if(Reversed(target,code)) return 3;
                return Sequence(code)==sequence ? 4 : 5;
            }
            int Distance(string code)
            {
                int distance=0;
                for(int i=0;i<end;i++) if(code[i]!=target[i]) distance++;
                return distance;
            }
            // For equally local edge changes, test the competing branch
            // first. The fraction of active fields on the high control is
            // available without any observations of the proposed trial.
            double Challenge(string code)
            {
                if(forecast.PredictedLower is not bool lower || Offset(target,code).Shift==0) return 0;
                var travel=ResponseState.Estimate(code,0,0,0,0).Travel;
                return lower ? travel : 1-travel;
            }
            // Protect an existing forecast from extrapolation across
            // multiple interacting transitions. With no initial verdict,
            // keep exploring. A lone transition has no other edge whose
            // timing can confound it. Reversals preserve all event times.
            // Reversing a switch at an untested release time changes both
            // input order and exposure relative to the reference holds.
            // Require a measurement at this release or in the target order
            // before letting a reversal overturn an existing forecast.
            bool Comparable(string code)
            {
                if(Control(code))
                    return forecast.PredictedLower==null && (Release(code)==Release(target) ||
                        matched.Any(s=>Release(s.Code)==Release(code)));
                if(before==null || sequence.Length==2) return true;
                if(matched.Length==0 && sequence.Length==3 && sequence[2]=='-' && Reversed(target,code))
                    return samples.Any(s=>Release(s.Code)==Release(target) && s.Code.AsSpan(Release(target)).IndexOfAnyExcept('-')<0);
                return Sequence(code)!=sequence || Nearby(target,code) ||
                    matched.Any(s=>Brackets(target,code,s.Code));
            }
            string? next=other ?? pool.Keys.Where(Comparable).OrderBy(Rank).ThenBy(Distance)
                .ThenByDescending(Challenge).ThenBy(c=>c,StringComparer.Ordinal).FirstOrDefault();
            // A different ending is only a fallback for an untested
            // sequence. Stop using it as soon as we have a measurement.
            if(next==null && alternatives is {Count:>0} && samples.Count==2 && matched.Length==0)
            {
                next=alternatives.Keys.OrderBy(Distance).ThenBy(c=>c,StringComparer.Ordinal).First();
                pool.Add(next,alternatives[next]);
                alternatives.Remove(next);
            }
            if(next==null)
            {
                var reason=pool.Count==0 ? "exhausted" : "no comparable timing";
                if(StartFresh(reason)) continue;
                return Finish(reason);
            }
            // A substitution between release and active input changes
            // the type of transition. Prefer the direct switch evidence
            // when the same order and the exact reversal already agree.
            if(other==null && sequence.Length==2 && !sequence.Contains('-') &&
                next.Contains('-') && OneReplacement(target,next) &&
                forecast.PredictedLower is bool direction && matched.Length>0 &&
                matched.All(s=>s.Lower==direction) &&
                samples.Any(s=>s.Lower==direction && Reversed(target,s.Code))) return Finish("supported");
            var plan=TransitionPlans.Plan(pool[next],high,low);
            pool.Remove(next);
            shorter.Remove(next);
            var outcome=observe(plan,archiveStop!=null);
            trials.Add(new(plan,outcome){Fresh=generating});
            cancel.ThrowIfCancellationRequested();
            if(Inconsistent) return new(before,null,"conflict",trials.ToArray());
            if(next==boundary)
            {
                if(target[^1]=='-' && next[0]!=target[0] && outcome.Status=="measured")
                    measuredLead=true;
                else triedBoundary=true;
            }
            pending=default;
            var offset=Offset(target,next);
            if(outcome.Status=="unknown" && offset.Shift!=0) inconclusive.Add(offset.Edge);
            if(outcome.Status=="measured")
            {
                if(Math.Abs(offset.Shift)==1) pending=offset;
                forecast=Decide(target,motion,extrapolated);
            }
        }
    }
}
