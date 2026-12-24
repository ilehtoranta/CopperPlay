namespace CopperPlay;

// Identities are local to the last shared observation. After divergence
// never equate IDs allocated independently by different rollouts.
public sealed record ContactComponents(bool OnTarget,ObjectTrack[] Additional);
public sealed record ObjectCause(ObjectTrack Target,ObjectTrack Responder,int ContactField,int OnsetField,
    double ContactGain,double ReorderedGain,int ReorderedContactField,int ReorderedOnsetField)
{
    public ContactComponents? Components {get;init;}
}
public sealed record ContactCandidate(int TargetId,int ResponderId,int ContactField,int OnsetField,double Gain);
public sealed class ContrastDiagnostics
{
    public string Outcome {get;internal set;}="";
    public int OnsetField {get;internal set;}
    public int EligiblePairs {get;internal set;}
    public int ReacquiredPairs {get;internal set;}
    public int LostTrack {get;internal set;}
    public int SharedContact {get;internal set;}
    public int UnclearResponse {get;internal set;}
    public int UnclearBypass {get;internal set;}
    public int NoContact {get;internal set;}
}
public sealed record AttributionResult(ObjectCause? Cause,string Reason)
{
    public int LateTracks {get;init;}
    public int AnchorField {get;init;}
    public ContrastDiagnostics? PrimaryEvidence {get;init;}
    public ContrastDiagnostics? RepeatEvidence {get;init;}
    public ContactCandidate[] Original {get;init;}=[];
    public ContactCandidate[] Reordered {get;init;}=[];
}
public sealed record AttributionTrial(ObjectTrack[] Origin,int[] Times,EncounterSample[][] Paths)
{
    // Preserve the inconclusive short comparison when a longer one was run.
    public EncounterSample[][]? ShortComparison {get;init;}
}

public static partial class ObjectAttribution
{
    public static bool Valid(ObjectCause c,int horizon)
    {
        static bool Visible(ObjectTrack o)=>o is {Id:>0,Width:>0,Height:>0,Area:>0,Missing:0,Samples:>=2};
        bool Parts()
        {
            if(c.Components==null) return true;
            var body=c.Components.OnTarget ? c.Target : c.Responder;
            var parts=c.Components.Additional;
            return parts is {Length:>0} && parts.All(o=>Visible(o) && Nested(body,o) &&
                o.Id!=c.Target.Id && o.Id!=c.Responder.Id) &&
                parts.DistinctBy(o=>o.Id).Count()==parts.Length &&
                (long)body.Area+parts.Sum(o=>(long)o.Area)<=(long)body.Width*body.Height;
        }
        return Visible(c.Target) && Visible(c.Responder) && c.Target.Id!=c.Responder.Id &&
            Parts() &&
            c.ContactField>0 && c.ContactField<=c.OnsetField && c.OnsetField<horizon &&
            c.ReorderedContactField>0 && c.ReorderedContactField<=c.ReorderedOnsetField && c.ReorderedOnsetField<horizon &&
            Math.Abs(c.ContactGain) is >=.015 and <=1 && Math.Abs(c.ReorderedGain) is >=.015 and <=1 &&
            Math.Sign(c.ContactGain)==Math.Sign(c.ReorderedGain);
    }

    // Match duration and control exposure in the second contrast. All paths
    // share deadlines. Each pair gets the same release interval.
    public static AttributionTrial Experiment(PlaceEffect effect,ObjectTrack[] origin,
        Func<InputSegment[],int[],EncounterSample[]> sample,CancellationToken cancel=default)
    {
        if(!EncounterMemory.Valid(effect)) throw new ArgumentException("Invalid route contrast.");
        int n=effect.First.Fields;
        var marks=EncounterProbe.Deadlines(n);
        int[] times=marks.Concat(Enumerable.Range(1,marks[^1]/2).Select(i=>2*i)).Distinct().Order().ToArray();
        var release=new InputSegment([],marks[^1]-n,0,0);
        var a=effect.First with {Fields=n/2};
        var b=effect.Second with {Fields=n-n/2};
        InputSegment[][] plans=[[effect.First,release],[effect.Second,release],[a,b,release],[b,a,release]];
        var paths=plans.Select(plan=>
        {
            cancel.ThrowIfCancellationRequested();
            return sample(plan,[..times]);
        }).ToArray();
        cancel.ThrowIfCancellationRequested();
        var trial=new AttributionTrial(origin,times,paths);
        if(!NeedsLongerExposure(effect,times,paths[2],paths[3])) return trial;

        // A short pulse can fall below the system's response time. Keep
        // equal exposure, the original observation horizon and a free tail.
        var tail=release with {Fields=marks[^1]-2*n};
        var ab=sample([effect.First,effect.Second,tail],[..times]);
        cancel.ThrowIfCancellationRequested();
        var ba=sample([effect.Second,effect.First,tail],[..times]);
        cancel.ThrowIfCancellationRequested();
        return new(origin,times,[paths[0],paths[1],ab,ba]) {ShortComparison=[paths[2],paths[3]]};
    }

    static double Mean(PlaceEffect effect,int[] times,EncounterSample[] path)=>
        SustainedPace.Measure(effect.Entry,times,path.Select(s=>s.Pace!.Value).ToArray()).Mean;

    static bool NeedsLongerExposure(PlaceEffect effect,int[] times,EncounterSample[] a,EncounterSample[] b)
    {
        if(a.Length!=times.Length || b.Length!=times.Length ||
           !(Journey.Error(a[^1].Scene,b[^1].Scene)<=.065) ||
           a.Concat(b).Any(s=>s.Pace is not (>=0 and <=1))) return false;
        var delta=a.Zip(b,(l,r)=>l.Pace!.Value-r.Pace!.Value).ToArray();
        if(delta.All(d=>Math.Abs(d)<.025)) return true;
        // A brief measurable pulse can still carry too little sustained
        // signal to evaluate. Do not retry through a sign reversal.
        return (delta.All(d=>d>=0) || delta.All(d=>d<=0)) &&
            Math.Abs(Mean(effect,times,a)-Mean(effect,times,b))<.015;
    }

    private static double Gap(ObjectTrack a,ObjectTrack b)=>Math.Max(
        2d*Math.Abs(a.X-b.X)/(a.Width+b.Width),2d*Math.Abs(a.Y-b.Y)/(a.Height+b.Height));

    static bool StillApart(ObjectTrack p,ObjectTrack q,ObjectTrack a,ObjectTrack b)
    {
        static bool Clear(double oldGap,double newGap)=>oldGap>=1.25 && newGap>=1.25 ||
            oldGap<=-1.25 && newGap<=-1.25;
        return Clear(2d*(p.X-q.X)/(p.Width+q.Width),2d*(a.X-b.X)/(a.Width+b.Width)) ||
               Clear(2d*(p.Y-q.Y)/(p.Height+q.Height),2d*(a.Y-b.Y)/(a.Height+b.Height));
    }

    static double Interval(ObjectTrack p,ObjectTrack q,ObjectTrack a,ObjectTrack b)=>
        EncounterProbe.SweptGap(2d*(p.X-q.X)/(p.Width+q.Width),2d*(p.Y-q.Y)/(p.Height+q.Height),
            2d*(a.X-b.X)/(a.Width+b.Width),2d*(a.Y-b.Y)/(a.Height+b.Height));

    // Measure the movement caused by switching inputs after removing
    // common camera translation. Insufficient landmarks imply uncertainty.
    static Dictionary<int,double> Response(EncounterSample left,EncounterSample right,ObjectTrack[] origin)
    {
        var pairs=(from o in origin
                   join a in left.Objects on o.Id equals a.Id
                   where a.Continues(o)
                   join b in right.Objects.Where(t=>t.Missing==0) on a.Id equals b.Id
                   where b.Continues(o)
                   select (a.Id,X:a.X-b.X,Y:a.Y-b.Y)).ToArray();
        if(pairs.Length<3) return [];
        int dx=pairs.Select(p=>p.X).Order().ElementAt(pairs.Length/2);
        int dy=pairs.Select(p=>p.Y).Order().ElementAt(pairs.Length/2);
        if(pairs.Count(p=>Math.Abs(p.X-dx)<=1 && Math.Abs(p.Y-dy)<=1)*2<=pairs.Length) return [];
        return pairs.ToDictionary(p=>p.Id,p=>Math.Sqrt(Math.Pow(p.X-dx,2)+Math.Pow(p.Y-dy,2)));
    }

    sealed record Contact(ObjectTrack Target,ObjectTrack Responder,int Time,int Onset,double Gain);

    // A fork can have several fields of visual latency. During the exact
    // common prefix we can establish new tracks without guessing a match
    // across branches. Never resume the prefix after the first difference.
    static int SharedPrefix(AttributionTrial trial)
    {
        int length=0;
        var paths=trial.Paths;
        while(length<trial.Times.Length)
        {
            var first=paths[0][length];
            if(paths.Skip(1).Any(p=>p[length].Pace!=first.Pace ||
                !p[length].Objects.SequenceEqual(first.Objects))) break;
            length++;
        }
        return length;
    }

    static List<Contact> Contrast(AttributionTrial trial,int index,PlaceEffect effect,AttributionTracks tracks,
        ContrastDiagnostics stats,out string reason)
    {
        reason="divergent scenes";
        var x=tracks.Paths[index];var y=tracks.Paths[index+1];
        var times=trial.Times;
        if(!(Journey.Error(x[^1].Scene,y[^1].Scene)<=.065)) return [];
        reason="weak or reversed effect";
        var delta=x.Zip(y,(a,b)=>a.Pace!.Value-b.Pace!.Value).ToArray();
        double gain=Mean(effect,times,x)-Mean(effect,times,y);
        if(index==0 && Math.Sign(gain)!=Math.Sign(effect.MeanGain)) return [];
        if(Math.Abs(gain)<.015) {reason="weak sustained effect";return [];}
        if(Math.Sign(gain)*delta[^1]<-.015) {reason="late reversal";return [];}
        reason="unstable onset";
        int onset=Array.FindIndex(delta,d=>Math.Abs(d)>=.025);
        if(onset<0 || onset+1>=times.Length || delta[onset]*Math.Sign(gain)<.025 ||
            delta[onset+1]*Math.Sign(gain)<.025) return [];
        List<Contact> found=[];
        stats.OnsetField=times[onset];
        var origin=tracks.Bindings.Select(b=>b.Track).ToArray();
        var response=Enumerable.Range(0,onset+1).Select(i=>Response(x[i],y[i],origin)).ToArray();
        ObjectTrack? At(EncounterSample frame,ObjectTrack o)=>frame.Objects.FirstOrDefault(t=>
            t.Continues(o));
        for(int i=0;i<origin.Length;i++)
        for(int j=0;j<i;j++)
        {
            var a=origin[i];var b=origin[j];
            int start=Math.Max(tracks.Bindings[i].Start,tracks.Bindings[j].Start);
            if(start>onset) continue;
            var px=start==0 ? a : At(x[start-1],a);
            var qx=start==0 ? b : At(x[start-1],b);
            var py=start==0 ? a : At(y[start-1],a);
            var qy=start==0 ? b : At(y[start-1],b);
            if(px==null || qx==null || py==null || qy==null ||
               Gap(px,qx)<1.25 || Gap(py,qy)<1.25) continue;
            stats.EligiblePairs++;
            int gap=0;
            bool recovered=false;
            for(int k=start;k<=onset;k++)
            {
                var ax=At(x[k],a);var bx=At(x[k],b);var ay=At(y[k],a);var by=At(y[k],b);
                if(ax==null || bx==null || ay==null || by==null)
                {
                    // Neither a missing measurement nor a predicted position
                    // can prove contact or avoidance. Reject a visible near
                    // encounter on the other route while the pair is lost.
                    if(++gap>6 || k==onset ||
                       ax!=null && bx!=null && Gap(ax,bx)<1.25 ||
                       ay!=null && by!=null && Gap(ay,by)<1.25)
                    {stats.LostTrack++;break;}
                    continue;
                }
                if(gap!=0)
                {
                    // Re-arm only from new, separated measurements. Never
                    // score an intersection interpolated across a blind gap.
                    if(ax.Samples<=px.Samples || bx.Samples<=qx.Samples ||
                       ay.Samples<=py.Samples || by.Samples<=qy.Samples ||
                       !StillApart(px,qx,ax,bx) || !StillApart(py,qy,ay,by))
                    {stats.LostTrack++;break;}
                    if(!recovered) stats.ReacquiredPairs++;
                    recovered=true;
                    px=ax;qx=bx;py=ay;qy=by;
                    gap=0;
                    continue;
                }
                double left=Interval(px,qx,ax,bx),right=Interval(py,qy,ay,by);
                px=ax;qx=bx;py=ay;qy=by;
                if(Math.Min(left,right)>1) continue;
                if(Math.Max(left,right)<1.25) {stats.SharedContact++;break;}
                if(!response[k].TryGetValue(a.Id,out double ra) ||
                    !response[k].TryGetValue(b.Id,out double rb) || Math.Max(ra,rb)<2 ||
                    Math.Max(ra,rb)<2*Math.Min(ra,rb)) {stats.UnclearResponse++;break;}
                var bypass=left<right ? y : x;
                var priorA=left<right ? ay : ax;
                var priorB=left<right ? by : bx;
                bool clear=true;
                for(int l=k+1;l<=onset;l++)
                {
                    var p=At(bypass[l],a);var q=At(bypass[l],b);
                    if(p==null || q==null || Interval(priorA,priorB,p,q)<1.25) {clear=false;break;}
                    priorA=p;priorB=q;
                }
                if(!clear) stats.UnclearBypass++;
                else found.Add(new(ra>rb ? b : a,ra>rb ? a : b,times[k],times[onset],left<right ? gain : -gain));
                break;
            }
        }
        stats.NoContact=stats.EligiblePairs-stats.LostTrack-stats.SharedContact-stats.UnclearResponse-
            stats.UnclearBypass-found.Count;
        reason=found.Count==0 ? "no isolated contact" : "multiple plausible contacts";
        return found;
    }

    public static ObjectCause? Identify(AttributionTrial trial,PlaceEffect effect)=>Assess(trial,effect).Cause;

    public static AttributionResult Assess(AttributionTrial trial,PlaceEffect effect)
    {
        if(!EncounterMemory.Valid(effect) || trial.Paths.Length!=4 || trial.Times.Length<2 ||
           trial.Times[0]<=0 || trial.Times[^1]!=EncounterProbe.Deadlines(effect.First.Fields)[^1] ||
           trial.Times.Zip(trial.Times.Skip(1),(a,b)=>b<=a).Any(b=>b) ||
           trial.Paths.Any(p=>p.Length!=trial.Times.Length)) return new(null,"invalid trial");
        if(trial.ShortComparison is {} shortPair &&
            (shortPair.Length!=2 || shortPair.Any(p=>p.Length!=trial.Times.Length) ||
             !NeedsLongerExposure(effect,trial.Times,shortPair[0],shortPair[1]))) return new(null,"invalid short comparison");
        if(trial.Paths.Any(p=>p.Any(s=>s.Pace is not (>=0 and <=1)))) return new(null,"missing measurement");
        if(trial.Origin.DistinctBy(o=>o.Id).Count()!=trial.Origin.Length ||
            trial.Paths.Any(p=>p.Any(s=>s.Objects.DistinctBy(o=>o.Id).Count()!=s.Objects.Length)))
            return new(null,"duplicate identity");
        int start=SharedPrefix(trial);
        var tracks=new AttributionTracks(trial,start);
        var primary=new ContrastDiagnostics();
        var repeat=new ContrastDiagnostics();
        var original=Contrast(trial,0,effect,tracks,primary,out var reason);
        var reordered=Contrast(trial,2,effect,tracks,repeat,out var secondReason);
        primary.Outcome=original.Count==1 ? "single candidate" : reason;
        repeat.Outcome=reordered.Count==1 ? "single candidate" : secondReason;
        static ContactCandidate Candidate(Contact c)=>new(c.Target.Id,c.Responder.Id,c.Time,c.Onset,c.Gain);
        AttributionResult Result(ObjectCause? cause,string decision)=>new(cause,decision)
        {
            AnchorField=start==0 ? 0 : trial.Times[start-1],
            LateTracks=tracks.LateCount,
            PrimaryEvidence=primary,RepeatEvidence=repeat,
            Original=original.Select(Candidate).ToArray(),
            Reordered=reordered.Select(Candidate).ToArray()
        };
        bool compound=Consolidate(original,reordered,tracks,trial.Times);
        if(!compound && original.Count!=1) return Result(null,"original "+reason);
        if(!compound && reordered.Count!=1) return Result(null,"reordered "+secondReason);
        if(compound) primary.Outcome=repeat.Outcome="one compound contact";
        var a=original[0];var b=reordered[0];
        // Full-duration repeats have the same initial input as the primary
        // paths. A contact already made before the switch is not replication.
        if(trial.ShortComparison!=null && b.Time<=effect.First.Fields)
            return Result(null,"contact precedes changed exposure");
        if(trial.ShortComparison is {} shortPaths)
        {
            double repeatGain=Mean(effect,trial.Times,trial.Paths[2])-Mean(effect,trial.Times,trial.Paths[3]);
            if(shortPaths[0].Zip(shortPaths[1],(x,y)=>(x.Pace!.Value-y.Pace!.Value)*Math.Sign(repeatGain))
                .Any(d=>d<=-.025)) return Result(null,"conflicting short exposure");
        }
        if(a.Target.Id!=b.Target.Id || a.Responder.Id!=b.Responder.Id || Math.Sign(a.Gain)!=Math.Sign(b.Gain))
            return Result(null,"inconsistent attribution");
        var cause=new ObjectCause(a.Target,a.Responder,a.Time,a.Onset,a.Gain,b.Gain,b.Time,b.Onset);
        if(compound)
        {
            bool target=original[1].Target.Id!=a.Target.Id;
            cause=cause with {Components=new(target,original.Skip(1).Select(c=>target ? c.Target : c.Responder).ToArray())};
        }
        return Valid(cause,trial.Times[^1]) ? Result(cause,"supported") : Result(null,"invalid evidence");
    }
}
