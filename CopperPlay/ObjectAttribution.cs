namespace CopperPlay;

// Identities are local to the last shared observation. After divergence
// never equate IDs allocated independently by different rollouts.
public sealed record ContactComponents(bool OnTarget,ObjectTrack[] Additional);
public sealed record GroupContact(ObjectTrack[] TargetParts,ObjectTrack[] ResponderParts,
    int TargetHit,int ResponderHit,int ReorderedTargetHit,int ReorderedResponderHit);
public sealed record ObjectCause(ObjectTrack Target,ObjectTrack Responder,int ContactField,int OnsetField,
    double ContactGain,double ReorderedGain,int ReorderedContactField,int ReorderedOnsetField)
{
    public GroupContact? Group {get;init;}
    public ContactComponents? Components {get;init;}
}
public sealed record ContactCandidate(int TargetId,int ResponderId,int ContactField,int OnsetField,double Gain);
// An observation for planning a follow-up, never a learned cause.
public sealed record UnresolvedContact(int FirstId,int SecondId,int ContactField,bool LeftContact,
    int BlockedField,string Reason)
{
    public bool IdentityConflict {get;init;}
}
public sealed class ContrastDiagnostics
{
    public string Outcome {get;internal set;}="";
    public int OnsetField {get;internal set;}
    public int ClearedByMembers {get;internal set;}
    public int ClearedAcrossGap {get;internal set;}
    public int GroupedLostTrack {get;internal set;}
    public int GroupedPairs {get;internal set;}
    public int EligiblePairs {get;internal set;}
    public int ReacquiredPairs {get;internal set;}
    public int LostTrack {get;internal set;}
    public int GapExpired {get;internal set;}
    public int MissingAtOnset {get;internal set;}
    public int PossibleContactDuringGap {get;internal set;}
    public int ConflictingIdentities {get;internal set;}
    public int UnsafeReturn {get;internal set;}
    public int SharedContact {get;internal set;}
    public int SeparatedAfterSharedContact {get;internal set;}
    public ContactStructure? Structure {get;internal set;}
    public int ResponseAcrossLayers {get;internal set;}
    public int BoundedCameraResponses {get;internal set;}
    internal List<UnresolvedContact> LayerContacts {get;}=[];
    // A newly resolved responder can still touch several objects. Retain
    // the original pair order for designing and replaying isolation tests.
    internal IEnumerable<UnresolvedContact> Hypotheses=>Unresolved
        .Where(c=>!c.IdentityConflict).Concat(LayerContacts).Concat(ProbeCandidates);
    internal List<UnresolvedContact> ProbeCandidates {get;}=[];
    public IReadOnlyList<UnresolvedContact> ExploratoryContacts=>ProbeCandidates;
    public int ExtendedClearance {get;internal set;}
    public int ResponseFromApproach {get;internal set;}
    public int MissingBypassMeasurement {get;internal set;}
    public int BypassApproached {get;internal set;}
    public int UnclearResponse {get;internal set;}
    public int UnclearBypass {get;internal set;}
    internal List<UnresolvedContact> BlockedContacts {get;}=[];
    public IReadOnlyList<UnresolvedContact> Unresolved=>BlockedContacts;
    public int NoContact {get;internal set;}
}
public sealed record AttributionResult(ObjectCause? Cause,string Reason)
{
    public PairMotion[] Motions {get;init;}=[];
    internal bool Animated(int a,int b)=>Motions.Any(m=>m.Relation==ContactRelation.SharedObject && m.Matches(a,b));
    public BypassEvidence? Bypass {get;init;}
    public VerifiedAvoidance? Avoidance {get;init;}
    public RegionAvoidance[] RegionAvoidances {get;init;}=[];
    public ContactPenalty[] Penalties {get;init;}=[];
    public InputLoss? InputLoss {get;init;}
    public ContactExperimentResult? ExperimentResult {get;init;}
    public ExposureEvidence? Exposure {get;init;}
    public int LateTracks {get;init;}
    public int AnchorField {get;init;}
    public ContrastDiagnostics? PrimaryEvidence {get;init;}
    public ContrastDiagnostics? RepeatEvidence {get;init;}
    public ContactCandidate[] Original {get;init;}=[];
    public ContactCandidate[] Reordered {get;init;}=[];
}
public sealed record AttributionTrial(ObjectTrack[] Origin,int[] Times,EncounterSample[][] Paths)
{
    public BypassAttempt[] Bypasses {get;init;}=[];
    public ContactExperiment? FollowUp {get;init;}
    public ObjectGroup[] OriginGroups {get;init;}=[];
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
            if(c.Group is {} g)
            {
                static bool Side(ObjectTrack root,ObjectTrack[] parts,int hit,int repeat)=>
                    parts is {Length:>=1 and <=6} && parts.All(Visible) && parts.Contains(root) &&
                    parts.Any(p=>p.Id==hit) && parts.Any(p=>p.Id==repeat);
                return c.Components==null && Side(c.Target,g.TargetParts,g.TargetHit,g.ReorderedTargetHit) &&
                    Side(c.Responder,g.ResponderParts,g.ResponderHit,g.ReorderedResponderHit) &&
                    g.TargetParts.Length+g.ResponderParts.Length>2 &&
                    g.TargetParts.Concat(g.ResponderParts).DistinctBy(p=>p.Id).Count()==
                        g.TargetParts.Length+g.ResponderParts.Length;
            }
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
    public static int[] ObservationFields(int duration)
    {
        var marks=EncounterProbe.Deadlines(duration);
        return marks.Concat(Enumerable.Range(1,marks[^1]/2).Select(i=>2*i)).Distinct().Order().ToArray();
    }

    static InputSegment[][] ComparisonPlans(PlaceEffect effect,int horizon,bool extended)
    {
        int n=effect.First.Fields;
        var release=new InputSegment([],horizon-n,0,0);
        var a=extended ? effect.First : effect.First with {Fields=n/2};
        var b=extended ? effect.Second : effect.Second with {Fields=n-n/2};
        var tail=extended ? release with {Fields=horizon-2*n} : release;
        return [[effect.First,release],[effect.Second,release],[a,b,tail],[b,a,tail]];
    }

    public static AttributionTrial Experiment(PlaceEffect effect,ObjectTrack[] origin,
        Func<InputSegment[],int[],EncounterSample[]> sample,CancellationToken cancel=default)
    {
        if(!EncounterMemory.Valid(effect)) throw new ArgumentException("Invalid route contrast.");
        var times=ObservationFields(effect.First.Fields);
        var plans=ComparisonPlans(effect,times[^1],false);
        var paths=plans.Select(plan=>
        {
            cancel.ThrowIfCancellationRequested();
            return sample(plan,[..times]);
        }).ToArray();
        cancel.ThrowIfCancellationRequested();
        var trial=new AttributionTrial(origin,times,paths);
        if(!NeedsLongerExposure(effect,times,paths[2],paths[3])) return Target(trial,effect,sample,cancel);

        // A short pulse can fall below the system's response time. Keep
        // equal exposure, the original observation horizon and a free tail.
        var longer=ComparisonPlans(effect,times[^1],true);
        var ab=sample(longer[2],[..times]);
        cancel.ThrowIfCancellationRequested();
        var ba=sample(longer[3],[..times]);
        cancel.ThrowIfCancellationRequested();
        trial=new(origin,times,[paths[0],paths[1],ab,ba]) {ShortComparison=[paths[2],paths[3]]};
        return Target(trial,effect,sample,cancel);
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

    static double Gap(ObjectTrack[] a,ObjectTrack[] b)
    {
        double min=double.PositiveInfinity;
        foreach(var x in a)
        foreach(var y in b) min=Math.Min(min,Gap(x,y));
        return min;
    }

    // Sweep each member against its own previous measurement. Sweeping
    // different nearest members at either end would invent a crossing.
    static double Interval(ObjectTrack[] p,ObjectTrack[] q,ObjectTrack[] a,ObjectTrack[] b,
        out (int A,int B) witness)
    {
        double min=double.PositiveInfinity;
        witness=default;
        for(int i=0;i<a.Length;i++)
        for(int j=0;j<b.Length;j++)
        {
            double gap=Interval(p[i],q[j],a[i],b[j]);
            if(gap>=min) continue;
            min=gap;
            witness=(a[i].Id,b[j].Id);
        }
        return min;
    }

    // Bound the search for already tracked identities. This limit never
    // extends a foreground track or creates a measurement.
    const int MaxPairGap=24;

    static bool Recovered(ObjectTrack[] p,ObjectTrack[] q,ObjectTrack[] a,ObjectTrack[] b)
    {
        for(int i=0;i<a.Length;i++)
        for(int j=0;j<b.Length;j++)
            if(a[i].Samples<=p[i].Samples || b[j].Samples<=q[j].Samples ||
               !StillApart(p[i],q[j],a[i],b[j])) return false;
        return true;
    }

    // A group label can disappear when the parts change shape. Clearance
    // still follows if every original member stays measured and every sweep
    // stays separated. A single-component pair can also have continuous
    // raw support while a foreground identity is temporarily absent.
    static bool ClearThrough(EncounterSample[] path,int start,int onset,ContactBody a,ContactBody b,
        ObjectTrack[] p,ObjectTrack[] q)
    {
        if(start>0)
        {
            var previous=path[start-1];
            if(a.Clearance(previous) is not {} first || b.Clearance(previous) is not {} second) return false;
            p=first;q=second;
        }
        for(int k=start;k<=onset;k++)
        {
            var frame=path[k];
            var left=a.Clearance(frame);
            var right=b.Clearance(frame);
            if(left==null || right==null)
                return p.Length==1 && q.Length==1 &&
                    SeparatedThrough(path,path,k,onset,p[0],q[0],out _);
            // SweptGap deliberately ignores large jumps for contact detection.
            // Its endpoint alone cannot prove clearance. Require a separating
            // axis with the same ordering at both ends of each interval.
            for(int i=0;i<left.Length;i++)
            for(int j=0;j<right.Length;j++)
                if(!StillApart(p[i],q[j],left[i],right[j])) return false;
            p=left;q=right;
        }
        return true;
    }

    // Compare every member in a coordinate system attached to the pair.
    // Equal minimum clearance alone could conceal different contact points.
    static bool SameGeometry(ObjectTrack[] a,ObjectTrack[] b,ObjectTrack[] c,ObjectTrack[] d,
        bool positionsOnly=false)
    {
        int dx=a[0].X-c[0].X,dy=a[0].Y-c[0].Y;
        bool Matches(ObjectTrack[] u,ObjectTrack[] v)
        {
            for(int i=0;i<u.Length;i++)
            {
                var x=u[i];var y=v[i];
                if(x.X-y.X!=dx || x.Y-y.Y!=dy) return false;
                if(!positionsOnly && (x.Color!=y.Color || x.Shape!=y.Shape ||
                    x.Area!=y.Area || x.Width!=y.Width || x.Height!=y.Height)) return false;
            }
            return true;
        }
        return Matches(a,c) && Matches(b,d);
    }

    // One vote per object for common camera translation.
    static Dictionary<int,double> Response(ObjectTrack[]?[] left,ObjectTrack[]?[] right,ContactBody[] bodies)
    {
        var pairs=new List<(int Id,double X,double Y)>();
        for(int i=0;i<bodies.Length;i++)
        {
            if(left[i] is not {} a || right[i] is not {} b) continue;
            double x=0,y=0;
            for(int j=0;j<a.Length;j++) {x+=a[j].X-b[j].X;y+=a[j].Y-b[j].Y;}
            pairs.Add((bodies[i].Root.Id,x/a.Length,y/a.Length));
        }
        if(pairs.Count<3) return [];
        double dx=pairs.Select(p=>p.X).Order().ElementAt(pairs.Count/2);
        double dy=pairs.Select(p=>p.Y).Order().ElementAt(pairs.Count/2);
        if(pairs.Count(p=>Math.Abs(p.X-dx)<=1 && Math.Abs(p.Y-dy)<=1)*2<=pairs.Count) return [];
        return pairs.ToDictionary(p=>p.Id,p=>Math.Sqrt(Math.Pow(p.X-dx,2)+Math.Pow(p.Y-dy,2)));
    }

    static int Leader(Dictionary<int,double> votes,int first,int second)
    {
        if(!votes.TryGetValue(first,out double a) || !votes.TryGetValue(second,out double b) ||
            Math.Max(a,b)<2 || Math.Max(a,b)<2*Math.Min(a,b)) return 0;
        return a>b ? 1 : -1;
    }

    sealed record Contact(ObjectTrack Target,ObjectTrack Responder,int Time,int Onset,double Gain,
        int TargetPart,int ResponderPart);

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

    static List<Contact> Contrast(AttributionTrial trial,int index,PlaceEffect effect,AttributionTracks tracks,ContactBody[] bodies,
        ContrastDiagnostics stats,out string reason,bool targeted)
    {
        reason="divergent scenes";
        var x=tracks.Paths[index];var y=tracks.Paths[index+1];
        var times=trial.Times;
        if(!(Journey.Error(x[^1].Scene,y[^1].Scene)<=.065)) return [];
        reason="weak or reversed effect";
        var delta=x.Zip(y,(a,b)=>a.Pace!.Value-b.Pace!.Value).ToArray();
        double gain=Mean(effect,times,x)-Mean(effect,times,y);
        if(!targeted && index==0 && Math.Sign(gain)!=Math.Sign(effect.MeanGain)) return [];
        if(Math.Abs(gain)<.015) {reason="weak sustained effect";return [];}
        if(Math.Sign(gain)*delta[^1]<-.015) {reason="late reversal";return [];}
        reason="unstable onset";
        int onset=Array.FindIndex(delta,d=>Math.Abs(d)>=.025);
        if(onset<0 || onset+1>=times.Length || delta[onset]*Math.Sign(gain)<.025 ||
            delta[onset+1]*Math.Sign(gain)<.025) return [];
        List<Contact> found=[];
        stats.OnsetField=times[onset];
        int Losses()=>stats.GapExpired+stats.MissingAtOnset+stats.PossibleContactDuringGap+stats.UnsafeReturn;
        var origin=bodies.Select(b=>b.Root).ToArray();
        var leftPath=x.Take(onset+1).Select(frame=>bodies.Select(b=>b.Read(frame)).ToArray()).ToArray();
        var rightPath=y.Take(onset+1).Select(frame=>bodies.Select(b=>b.Read(frame)).ToArray()).ToArray();
        var response=Enumerable.Range(0,onset+1).Select(i=>Response(leftPath[i],rightPath[i],bodies)).ToArray();
        for(int i=0;i<origin.Length;i++)
        for(int j=0;j<i;j++)
        {
            var a=origin[i];var b=origin[j];
            int start=Math.Max(bodies[i].Start,bodies[j].Start);
            if(start>onset) continue;
            var px=start==0 ? bodies[i].Members : bodies[i].Read(x[start-1],true);
            var qx=start==0 ? bodies[j].Members : bodies[j].Read(x[start-1],true);
            var py=start==0 ? bodies[i].Members : bodies[i].Read(y[start-1],true);
            var qy=start==0 ? bodies[j].Members : bodies[j].Read(y[start-1],true);
            if(px==null || qx==null || py==null || qy==null ||
               Gap(px,qx)<1.25 || Gap(py,qy)<1.25) continue;
            stats.EligiblePairs++;
            bool grouped=px.Length>1 || qx.Length>1;
            if(grouped) stats.GroupedPairs++;
            int before=Losses();
            int gap=0;
            bool recovered=false,shared=false;
            int approachStart=start;
            for(int k=start;k<=onset;k++)
            {
                var ax=leftPath[k][i];var bx=leftPath[k][j];var ay=rightPath[k][i];var by=rightPath[k][j];
                if(ax==null || bx==null || ay==null || by==null)
                {
                    if(shared) {stats.SharedContact++;break;}
                    if(grouped && gap==0 &&
                       ClearThrough(x,k,onset,bodies[i],bodies[j],px,qx) &&
                       ClearThrough(y,k,onset,bodies[i],bodies[j],py,qy))
                    {
                        stats.ClearedByMembers++;
                        break;
                    }
                    // Neither a missing measurement nor a predicted position
                    // can prove contact or avoidance. Reject a visible near
                    // encounter on the other route while the pair is lost.
                    gap++;
                    if(!grouped && !recovered && k==onset &&
                       SeparatedThrough(x,trial.Paths[index],k-gap+1,onset,px[0],qx[0],out _) &&
                       SeparatedThrough(y,trial.Paths[index+1],k-gap+1,onset,py[0],qy[0],out _))
                    {
                        stats.ClearedAcrossGap++;
                        break;
                    }
                    if(gap>MaxPairGap || gap>6 && k==onset)
                    {stats.GapExpired++;break;}
                    if(k==onset) {stats.MissingAtOnset++;break;}
                    bool Near(EncounterSample frame,ObjectTrack[]? first,ObjectTrack[]? second)
                    {
                        if(!grouped && (first==null || second==null)) return false;
                        return Gap(first??bodies[i].Visible(frame),second??bodies[j].Visible(frame))<1.25;
                    }
                    if(Near(x[k],ax,bx) || Near(y[k],ay,by))
                    {stats.PossibleContactDuringGap++;break;}
                    continue;
                }
                if(gap!=0)
                {
                    // Re-arm only from new, separated measurements. Never
                    // score an intersection interpolated across a blind gap.
                    if(!Recovered(px,qx,ax,bx) || !Recovered(py,qy,ay,by))
                    {stats.UnsafeReturn++;break;}
                    // After a long gap require two fresh, separated observations
                    // on both routes before considering another approach.
                    if(gap>6)
                    {
                        if(k==onset || leftPath[k+1][i] is not {} a1 || leftPath[k+1][j] is not {} b1 ||
                           rightPath[k+1][i] is not {} a2 || rightPath[k+1][j] is not {} b2 ||
                           !Recovered(ax,bx,a1,b1) || !Recovered(ay,by,a2,b2))
                        {stats.UnsafeReturn++;break;}
                        k++;
                        ax=a1;bx=b1;ay=a2;by=b2;
                    }
                    if(!recovered) stats.ReacquiredPairs++;
                    recovered=true;
                    px=ax;qx=bx;py=ay;qy=by;
                    gap=0;
                    approachStart=k;
                    continue;
                }
                double left=Interval(px,qx,ax,bx,out var first),right=Interval(py,qy,ay,by,out var second);
                if(shared || Math.Max(left,right)<=1)
                {
                    if(!SameGeometry(px,qx,py,qy) || !SameGeometry(ax,bx,ay,by))
                    {stats.SharedContact++;break;}
                    px=ax;qx=bx;py=ay;qy=by;
                    shared=Gap(ax,bx)<1.25 || Gap(ay,by)<1.25;
                    if(!shared)
                    {
                        stats.SeparatedAfterSharedContact++;
                        approachStart=k;
                    }
                    else if(k==onset) stats.SharedContact++;
                    continue;
                }
                var hit=left<right ? first : second;
                if(Math.Min(left,right)>1)
                {
                    px=ax;qx=bx;py=ay;qy=by;
                    continue;
                }
                if(Math.Max(left,right)<1.25) {stats.SharedContact++;break;}
                void Blocked(int field,string why)=>stats.BlockedContacts.Add(new(a.Id,b.Id,times[k],left<right,field,why));
                if(k>0 && !grouped && (left<right
                    ? ExistingOverlap(x,k,px[0],qx[0],ax[0],bx[0])
                    : ExistingOverlap(y,k,py[0],qy[0],ay[0],by[0])))
                {
                    stats.ConflictingIdentities++;
                    stats.BlockedContacts.Add(new(a.Id,b.Id,times[k],left<right,times[k],
                        "pre-existing overlap with competing identities") {IdentityConflict=true});
                    break;
                }
                // Camera consensus can disappear at overlap. Use two consecutive
                // camera-corrected observations only if the relative translation
                // remains unchanged through impact. Never override a current vote.
                int leader=Leader(response[k],a.Id,b.Id);
                bool layered=false;
                if(response[k].Count==0 && k>=approachStart+2)
                {
                    leader=CameraAgreement(leftPath,rightPath,k,i,j,out bool bounded);
                    if(bounded) stats.BoundedCameraResponses++;
                    if(leader!=0) {stats.ResponseAcrossLayers++;layered=true;}
                }
                if(leader==0 && !grouped && k>=approachStart+2 &&
                   leftPath[k].Zip(rightPath[k]).Count(pair=>pair.First!=null && pair.Second!=null)==2)
                {
                    (int X,int Y) Offset(int t)
                    {
                        var p=leftPath[t][i]![0];var q=leftPath[t][j]![0];
                        var r=rightPath[t][i]![0];var s=rightPath[t][j]![0];
                        return (p.X-q.X-r.X+s.X,p.Y-q.Y-r.Y+s.Y);
                    }
                    int prior=Leader(response[k-1],a.Id,b.Id);
                    if(prior!=0 && prior==Leader(response[k-2],a.Id,b.Id) &&
                        Offset(k-2)==Offset(k-1) && Offset(k-1)==Offset(k))
                    {
                        leader=prior;
                        stats.ResponseFromApproach++;
                    }
                }
                if(leader==0)
                {
                    stats.UnclearResponse++;
                    Blocked(times[k],response[k].Count==0 ? "no camera consensus" : "ambiguous response");
                    break;
                }
                var bypass=left<right ? rightPath : leftPath;
                var priorA=left<right ? ay : ax;
                var priorB=left<right ? by : bx;
                bool clear=true;
                for(int l=k+1;l<=onset;l++)
                {
                    var p=bypass[l][i];var q=bypass[l][j];
                    if(p==null || q==null)
                    {
                        if(l==onset && l>k+1 && !grouped && (p==null)!=(q==null))
                        {
                            var route=left<right ? y : x;
                            var raw=trial.Paths[index+(left<right ? 1 : 0)][l];
                            if(DelayedClearance(route,raw,l,p==null ? priorA[0] : priorB[0],
                                p==null ? priorB[0] : priorA[0],(p??q)![0]))
                            {
                                stats.ExtendedClearance++;
                                break;
                            }
                        }
                        if(!grouped && SeparatedThrough(left<right ? y : x,
                            trial.Paths[index+(left<right ? 1 : 0)],l,onset,priorA[0],priorB[0],out _))
                        {
                            stats.ExtendedClearance++;
                            break;
                        }
                        stats.MissingBypassMeasurement++;
                        Blocked(times[l],"missing bypass measurement");
                        clear=false;
                        break;
                    }
                    if(Interval(priorA,priorB,p,q,out _)<1.25)
                    {
                        stats.BypassApproached++;
                        Blocked(times[l],"bypass too close");
                        clear=false;
                        break;
                    }
                    priorA=p;priorB=q;
                }
                if(!clear) stats.UnclearBypass++;
                else
                {
                    if(layered) stats.LayerContacts.Add(new(a.Id,b.Id,times[k],left<right,times[k],"competing contact"));
                    found.Add(new(leader>0 ? b : a,leader>0 ? a : b,times[k],times[onset],left<right ? gain : -gain,
                        leader>0 ? hit.B : hit.A,leader>0 ? hit.A : hit.B));
                }
                break;
            }
            if(grouped) stats.GroupedLostTrack+=Losses()-before;
        }
        if(found.Count<2) stats.LayerContacts.Clear();
        else if(!found.Any(c=>bodies.Any(o=>o.Members.Length>1 &&
            (o.Root.Id==c.Target.Id || o.Root.Id==c.Responder.Id))))
            stats.Structure=Disambiguate(trial,tracks,index,found);
        stats.LostTrack=Losses();
        stats.NoContact=stats.EligiblePairs-stats.LostTrack-stats.SharedContact-stats.UnclearResponse-
            stats.UnclearBypass-stats.ConflictingIdentities-found.Count;
        reason=found.Count!=0 ? "multiple plausible contacts" :
            stats.ConflictingIdentities>0 && stats.ConflictingIdentities==stats.Unresolved.Count
                ? "conflicting contact identities" : "no isolated contact";
        return found;
    }

    static bool ChangedApproach(AttributionTrial trial,AttributionTracks tracks,ContactBody[] bodies,
        Contact contact,int change)
    {
        var a=bodies.Single(o=>o.Root.Id==contact.Target.Id);
        var b=bodies.Single(o=>o.Root.Id==contact.Responder.Id);
        for(int k=Math.Max(a.Start,b.Start);k<trial.Times.Length && trial.Times[k]<=contact.Time;k++)
        {
            if(trial.Times[k]<=change) continue;
            for(int p=0;p<2;p++)
            {
                var hold=tracks.Paths[p][k];
                var order=tracks.Paths[p+2][k];
                if(a.Read(hold) is {} x && b.Read(hold) is {} y &&
                   a.Read(order) is {} u && b.Read(order) is {} v &&
                   !SameGeometry(x,y,u,v,positionsOnly:true)) return true;
            }
        }
        return false;
    }

    public static ObjectCause? Identify(AttributionTrial trial,PlaceEffect effect)=>Assess(trial,effect).Cause;

    public static AttributionResult Assess(AttributionTrial trial,PlaceEffect effect)
    {
        var result=Evaluate(trial,effect,false);
        if(trial.FollowUp is {} follow && result.Cause==null)
            result=EvaluateExperiment(trial,effect,result,follow);
        if(trial.Bypasses.Length!=0) result=result with {Bypass=VerifyBypasses(trial,effect,result)};
        if(ConfirmAvoidance(trial,effect,result) is {} avoidance) result=result with {Avoidance=avoidance};
        return result with
        {
            Penalties=ScreenPenalties(trial,effect,result),
            InputLoss=FindInputLoss(trial,effect)
        };
    }

    static AttributionResult Evaluate(AttributionTrial trial,PlaceEffect effect,bool targeted)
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
            trial.Paths.Any(p=>p.Any(s=>s.Additional.Any(o=>o.Missing!=0) ||
               s.Objects.DistinctBy(o=>o.Id).Count()!=s.Objects.Length ||
               s.Additional.DistinctBy(o=>o.Id).Count()!=s.Additional.Length ||
               s.Additional.Any(a=>s.Objects.Any(o=>o.Id==a.Id && o.Missing==0)))))
            return new(null,"duplicate identity");
        var exposure=MeasureExposure(trial,effect);
        int start=SharedPrefix(trial);
        var tracks=new AttributionTracks(trial,start);
        var bodies=ContactBody.Bind(trial,tracks,start);
        var primary=new ContrastDiagnostics();
        var repeat=new ContrastDiagnostics();
        var original=Contrast(trial,0,effect,tracks,bodies,primary,out var reason,targeted);
        var reordered=Contrast(trial,2,effect,tracks,bodies,repeat,out var secondReason,targeted);
        primary.Outcome=original.Count==1 ? "single candidate" : reason;
        repeat.Outcome=reordered.Count==1 ? "single candidate" : secondReason;
        PairMotion[] motions=[];
        static ContactCandidate Candidate(Contact c)=>new(c.Target.Id,c.Responder.Id,c.Time,c.Onset,c.Gain);
        AttributionResult Result(ObjectCause? cause,string decision)=>new(cause,decision)
        {
            RegionAvoidances=targeted ? [] : RegionChecks(trial,effect,start,bodies),
            Motions=motions,Exposure=exposure,
            AnchorField=start==0 ? 0 : trial.Times[start-1],
            LateTracks=tracks.LateCount,
            PrimaryEvidence=primary,RepeatEvidence=repeat,
            Original=original.Select(Candidate).ToArray(),
            Reordered=reordered.Select(Candidate).ToArray()
        };
        if(!targeted && exposure.Supported && original.Count==0 && reordered.Count==0 &&
           primary.Unresolved.Count==0 && primary.OnsetField>0 && repeat.OnsetField>0)
            DiscoverProbes(trial,tracks,bodies,primary,repeat);
        motions=Motions(trial,tracks,bodies,original.Concat(reordered),primary.Hypotheses);
        bool Animated(Contact c)=>motions.Any(m=>m.Relation==ContactRelation.SharedObject &&
            m.Matches(c.Target.Id,c.Responder.Id));
        // Removing a component animation must not turn a simultaneous
        // alternative into an isolated cause.
        int rejected=original.RemoveAll(Animated)+reordered.RemoveAll(Animated);
        if(rejected>0)
        {
            if(primary.Outcome=="single candidate" && original.Count==0) primary.Outcome="component animation";
            if(repeat.Outcome=="single candidate" && reordered.Count==0) repeat.Outcome="component animation";
            return Result(null,"component animation");
        }
        bool Grouped(int id)=>bodies.Any(o=>o.Root.Id==id && o.Members.Length>1);
        bool compound=!original.Concat(reordered).Any(c=>Grouped(c.Target.Id) || Grouped(c.Responder.Id)) &&
            Consolidate(original,reordered,tracks,trial.Times,primary.Structure,repeat.Structure);
        if(!compound && original.Count!=1) return Result(null,"original "+reason);
        if(!compound && reordered.Count!=1) return Result(null,"reordered "+secondReason);
        // A missing camera vote or an obscured bypass for a simultaneous
        // alternative cannot turn the remaining candidate into a unique hit.
        static bool Competing(ContrastDiagnostics stats,List<Contact> contacts)=>stats.Unresolved.Any(u=>
            contacts.Any(c=>c.Time==u.ContactField && (c.Target.Id==u.FirstId || c.Target.Id==u.SecondId ||
                c.Responder.Id==u.FirstId || c.Responder.Id==u.SecondId)));
        if(Competing(primary,original) || Competing(repeat,reordered))
            return Result(null,"unresolved simultaneous contact");
        if(compound) primary.Outcome=repeat.Outcome="one compound contact";
        var a=original[0];var b=reordered[0];
        // Full-duration repeats have the same initial input as the primary
        // paths. A contact already made before the switch is not replication.
        if(trial.ShortComparison!=null && b.Time<=effect.First.Fields)
            return Result(null,"contact precedes changed exposure");
        // Input can be buffered. A later switch that has not changed either
        // relative trajectory yet would count the same encounter twice.
        if((targeted || trial.ShortComparison!=null) && a.Time==b.Time &&
            a.Target.Id==b.Target.Id && a.Responder.Id==b.Responder.Id &&
            !ChangedApproach(trial,tracks,bodies,b,targeted ? 0 : effect.First.Fields))
            return Result(null,"unchanged encounter after switch");
        if(ShortConflicts(trial,exposure.OrderGain)) return Result(null,"conflicting short exposure");
        if(a.Target.Id!=b.Target.Id || a.Responder.Id!=b.Responder.Id || Math.Sign(a.Gain)!=Math.Sign(b.Gain))
            return Result(null,"inconsistent attribution");
        var cause=new ObjectCause(a.Target,a.Responder,a.Time,a.Onset,a.Gain,b.Gain,b.Time,b.Onset);
        if(Grouped(a.Target.Id) || Grouped(a.Responder.Id))
            cause=cause with {Group=new(bodies.Single(o=>o.Root.Id==a.Target.Id).Members,
                bodies.Single(o=>o.Root.Id==a.Responder.Id).Members,a.TargetPart,a.ResponderPart,
                b.TargetPart,b.ResponderPart)};
        if(compound)
        {
            bool target=original[1].Target.Id!=a.Target.Id;
            cause=cause with {Components=new(target,original.Skip(1).Select(c=>target ? c.Target : c.Responder).ToArray())};
        }
        return Valid(cause,trial.Times[^1]) ? Result(cause,"supported") : Result(null,"invalid evidence");
    }
}
