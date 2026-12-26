namespace CopperPlay;

// Field numbers are relative to the private fork. A late identity is local
// to the reference path, never a global ID across different simulations.
public sealed record CollisionSearch(int Initial,int Lost,int Late,int Direct,int BoundField)
{
    internal bool Valid(int gap)=>Initial>=0 && Lost>=0 && Lost<=Initial && Late>=0 &&
        Direct>=0 && Direct<=Initial+Late && BoundField>=0 && BoundField<gap &&
        (BoundField==0 || Late>0 && Direct==1);
}

// A fresh hold length between two different measured responses.
// Distances use the same poses and deadline as the discovery paths.
public sealed record PassageBoundary(int Short,int Long,int Pulse,double EarlyDistance,double LateDistance,
    bool? EarlyLoss,bool? LateLoss,bool EarlyNovel,bool LateNovel)
{
    internal bool Valid(int span)=>Short>0 && Short<Pulse && Pulse<Long && Long<span &&
        Pulse==(Short+Long)/2 && EarlyDistance>=0 && double.IsFinite(EarlyDistance) &&
        LateDistance>=0 && double.IsFinite(LateDistance);
}

// Move just the deciding field later, leaving total holds and release fixed.
// A missing measurement is unknown, never evidence of a clear path.
public sealed record PulseShift(int Field,bool? Loss,bool? Cue,double? Distance,string Path);

// A controlled counterexample to prediction from the component alone.
// Zero means equal fingerprints through confirmation, null means no audio.
public sealed record PassageContrast(int Earlier,int Later,int FirstImage,int? FirstSound);

public sealed record PassageTiming(int Decision,int Through,int FirstDifference,
    double ShortDistance,double LongDistance,double ShortBoxGap,double LongBoxGap,
    bool? CueContrast,PulseShift Next,PulseShift? Middle,PulseShift? Last)
{
    public PulseShift? Refinement {get;init;}
    public PulseShift? Further {get;init;}
    public PassageContrast? Contrast {get;init;}

    // Only bisect adjacent measured trials. Do not bridge missing data
    // or assume that two paths labelled "other" match one another.
    internal static (int Earlier,int Later)? Bracket(IEnumerable<PulseShift> trials)
    {
        var sorted=trials.OrderBy(p=>p.Field).ToArray();
        foreach(var (a,b) in sorted.Zip(sorted.Skip(1)).OrderBy(pair=>pair.Second.Field-pair.First.Field))
            if(a.Path is "short" or "long" or "both" && a.Path==b.Path &&
                a.Loss!=null && b.Loss!=null && a.Loss!=b.Loss) return (a.Field,b.Field);
        return null;
    }

    internal static int[] Schedule(int decision,int end)=>
        new[]{decision+1,(decision+end+1)/2,end}.Where(i=>i>decision && i<=end).Distinct().ToArray();

    internal bool Valid(PassageBoundary b,int start,PhysicalResponse r,ResponseTiming t)
    {
        bool cue=r.LowerCue!=null && r.LowerCue.Field<r.FirstGap;
        if(!b.EarlyNovel || b.EarlyLoss==null ||
            (b.EarlyLoss.Value ? b.Pulse+1!=Decision || b.Long!=Decision :
                b.Short+1!=Decision || b.Pulse!=Decision) ||
            Through!=(cue ? r.LowerCue!.Field : r.FirstGap)-1 || Through<=start ||
            (FirstDifference!=0 && (FirstDifference<=start || FirstDifference>Through)) ||
            Next==null || cue!=(CueContrast!=null) ||
            !new[]{ShortDistance,LongDistance,ShortBoxGap,LongBoxGap}.All(x=>x>=0 && double.IsFinite(x)) ||
            ShortBoxGap>ShortDistance || LongBoxGap>LongDistance ||
            FirstDifference==0 && (ShortDistance!=LongDistance || ShortBoxGap!=LongBoxGap)) return false;
        int[] fields=Schedule(Decision,Math.Min(Through,t.RetryRelease));
        var measured=new List<PulseShift>();
        PulseShift?[] trials=[Next,Middle,Last,Refinement,Further];
        for(int i=0;i<trials.Length;i++)
        {
            int expected=i<3 ? fields.ElementAtOrDefault(i) :
                Bracket(measured) is {} pair && pair.Later>pair.Earlier+1 ? (pair.Earlier+pair.Later)/2 : 0;
            if(expected==0) {if(trials[i]!=null) return false;continue;}
            if(trials[i] is not {} p || p.Field!=expected || cue!=(p.Cue!=null) ||
                (p.Distance is double d && (!double.IsFinite(d) || d<0)) ||
                !(p.Path switch
                {
                    "unknown"=>p.Distance==null,
                    "both"=>FirstDifference==0 && p.Distance==ShortDistance,
                    "short"=>FirstDifference>0 && p.Distance==ShortDistance,
                    "long"=>FirstDifference>0 && p.Distance==LongDistance,
                    "other"=>p.Distance!=null,
                    _=>false
                })) return false;
            measured.Add(p);
        }
        if(Bracket(measured) is not {} final) return Contrast==null;
        return Contrast is {} c && c.Earlier==final.Earlier && c.Later==final.Later &&
            c.FirstImage>=0 && c.FirstImage<=t.Confirmation &&
            (c.FirstSound==null || c.FirstSound>=0 && c.FirstSound<=t.Confirmation);
    }
}

// Box clearance from the centre of the screen reference, in pixels.
// This tests association with a pass, never physical contact.
public sealed record PassageEvidence(int Field,int Through,int Colour,int X,int Y,
    double NearMax,double FarMin,int Supported,int Opposed,int Unresolved)
{
    public int RepeatedPaths {get;init;}
    public PassageBoundary? Boundary {get;init;}
    public PassageTiming? Timing {get;init;}
    internal bool Valid(PhysicalResponse r,ResponseTiming timing)=>
        (Timing==null || Boundary!=null && Timing.Valid(Boundary,Field,r,timing)) &&
        (Boundary==null || Boundary.Valid(Math.Min(timing.RetryRelease,Math.Min(2*timing.Lead,timing.ProjectedContact-1)))) &&
        RepeatedPaths>=0 && RepeatedPaths<=2*(Supported+Opposed+Unresolved) &&Field>=2 && Field<Through && Through==r.FirstGap &&
        X>=0 && Y>=0 && NearMax>=0 && double.IsFinite(FarMin) && NearMax<FarMin &&
        Supported is >=0 and <=3 && Opposed is >=0 and <=3 && Unresolved is >=0 and <=3 &&
        Supported+Opposed+Unresolved<=3;
}

public sealed partial class PhysicalResponseProbe
{
    readonly List<ObjectTrack[]> detections=[];

    sealed record Arrival(int Field,ObjectTrack Before,ObjectTrack Current)
    {
        static ObjectTrack? Unique(ObjectTrack[] frame,ObjectTrack expected)
        {
            ObjectTrack? hit=null;
            foreach(var o in frame)
            {
                if(!AttributionTracks.Same(o,expected) || o.Shape!=expected.Shape || o.Detached) continue;
                if(hit!=null) return null;
                hit=o;
            }
            return hit;
        }

        public bool Seen(PhysicalResponseProbe p)=>Unique(p.detections[Field-2],Before)!=null &&
            Unique(p.detections[Field-1],Current)!=null;

        public ObjectTrack? Bind(PhysicalResponseProbe p)
        {
            var prev=Unique(p.observations[Field-2],Before);
            var now=Unique(p.observations[Field-1],Current);
            return prev!=null && now!=null && now.Continues(prev) ? now : null;
        }

        // Local motion is only a way to follow a visible measurement.
        // Ties, merges and missing measurements end the observation.
        public static ObjectTrack? Match(ObjectTrack current,ObjectTrack[] frame,int dx=0,int dy=0)
        {
            double best=double.PositiveInfinity,second=best;
            ObjectTrack? chosen=null;
            foreach(var o in frame)
            {
                if(o.Detached || o.RecoveryOnly || o.Color!=current.Color ||
                    o.Width*2<current.Width || o.Height*2<current.Height ||
                    o.Width>current.Width*2 || o.Height>current.Height*2 ||
                    Math.Max(o.Area,current.Area)>3L*Math.Min(o.Area,current.Area)) continue;
                double x=(o.X-current.X-dx)/(double)current.Width;
                double y=(o.Y-current.Y-dy)/(double)current.Height;
                double cost=x*x+y*y;
                if(cost>1) continue;
                if(cost<best) {second=best;best=cost;chosen=o;}
                else second=Math.Min(second,cost);
            }
            return chosen!=null && second-best>.08 ? chosen : null;
        }

        public double? Clearance(PhysicalResponseProbe p,ObjectTrack a,int through,List<ObjectTrack>? path=null,
            bool requireExpansion=true)
        {
            if(!Seen(p)) return null;
            var prior=Before;
            var current=Current;
            double Distance(ObjectTrack o)
            {
                double x=Math.Max(0,Math.Abs(a.X-o.X)-o.Width*.5);
                double y=Math.Max(0,Math.Abs(a.Y-o.Y)-o.Height*.5);
                return Math.Sqrt(x*x+y*y);
            }
            double min=Distance(current);
            for(int i=Field;i<through;i++)
            {
                if(p.surround.Broad(i)==null) return null;
                var frame=p.detections[i];
                if(Unique(frame,current)!=null) {path?.Add(current);continue;}
                int dx=current.X-prior.X,dy=current.Y-prior.Y;
                var next=Match(current,frame,dx,dy);
                if(next==null || !Compact(a,next) ||
                    Match(next,p.detections[i-1],-dx,-dy)!=current) return null;
                prior=current;
                current=next;
                path?.Add(current);
                min=Math.Min(min,Distance(current));
            }
            return !requireExpansion || current.Area>=2L*Current.Area && min<Distance(Current) ? min : null;
        }
    }

    static IEnumerable<Arrival> Arrivals(PhysicalResponseProbe[] arms,ObjectTrack a,int gap,bool allowStationary=false)
    {
        // Use the last two distinct common poses before a response.
        // Raw observations include parts too small for the active track set.
        for(int i=gap-2;i>0;i--)
        {
            var p=arms[0];
            foreach(var now in p.detections[i])
            {
                if(now.RecoveryOnly || !Compact(a,now) || Separation(a,now)<1.25) continue;
                var before=Arrival.Match(now,p.detections[i-1]);
                if(before==null || !Compact(a,before) || Separation(a,before)<1.25 ||
                    !allowStationary && before.X==now.X && before.Y==now.Y || Arrival.Match(before,p.detections[i])!=now) continue;
                var seed=new Arrival(i+1,before,now);
                if(arms.All(b=>seed.Seen(b) && b.surround.Broad(i)!=null && b.surround.Broad(i-1)!=null))
                    yield return seed;
            }
        }
    }

    static (Arrival? Seed,PassageEvidence? Evidence) Passage(PhysicalResponseProbe[] arms,ObjectTrack a,
        IEnumerable<Arrival> arrivals,int gap)
    {
        double radius=.5*Math.Sqrt((double)a.Width*a.Width+(double)a.Height*a.Height);
        // Select by geometry across all arms before examining the loss order.
        var candidates=new List<(Arrival Seed,double[] Distances)>();
        foreach(var seed in arrivals)
        {
            var distances=arms.Select(p=>seed.Clearance(p,a,gap)??double.PositiveInfinity).ToArray();
            if(distances.Max()>radius || candidates.Any(c=>c.Distances.SequenceEqual(distances))) continue;
            candidates.Add((seed,distances));
        }
        var sorted=candidates.OrderBy(c=>c.Distances.Average()).ToArray();
        if(sorted.Length==0 || sorted.Length>1 &&
            sorted[1].Distances.Average()-sorted[0].Distances.Average()<radius*.1) return default;
        var (s,d)=sorted[0];
        double far=Math.Min(d[0],d[1]),near=Math.Max(d[2],d[3]);
        if(far-near<Math.Max(1,radius*.1)) return default;
        return (s,new(s.Field,gap,s.Current.Color,s.Current.X,s.Current.Y,near,far,0,0,0));
    }

    static PassageEvidence TestPassage(Arrival seed,PassageEvidence evidence,ResponseTiming timing,
        ObjectTrack a,PhysicalResponseProbe[] arms,Func<int,bool,int,PhysicalResponseProbe> trace,
        PhysicalResponse response,Func<int,int,PhysicalResponseProbe> shift)
    {
        int held=Math.Min(timing.RetryRelease,timing.ProjectedContact-1);
        // Swap within the approach. A late pulse after the response
        // would only reproduce the unchanged reference path.
        int span=Math.Min(held,2*timing.Lead);
        int support=0,opposed=0,unknown=0,repeated=0;
        var seen=new List<List<ObjectTrack>>();
        double? Read(PhysicalResponseProbe p,out bool novel)
        {
            List<ObjectTrack> path=[];
            double? d=p.surround.Anchor==a ? seed.Clearance(p,a,evidence.Through,path) : null;
            novel=d!=null && !seen.Any(previous=>previous.SequenceEqual(path));
            if(novel) seen.Add(path);
            return d;
        }
        bool Valid(PhysicalResponseProbe p)=>p.surround.Anchor==a && p.pace[0]==arms[0].pace[0] &&
            p.pace.All(v=>v is >=0 and <=1);
        bool? Loss(PhysicalResponseProbe p)
        {
            bool Matches(int start)
            {
                foreach(int i in new[]{timing.Onset-1,timing.Confirmation-1})
                    if(Math.Abs(p.pace[i]-arms[start].pace[i])>=.025 ||
                       Math.Abs(p.pace[i]-arms[start+1].pace[i])>=.025) return false;
                return true;
            }
            bool high=Matches(0),low=Matches(2);
            return high==low ? null : low;
        }
                PassageTiming? Retest(int decision,PhysicalResponseProbe shorter,PhysicalResponseProbe longer)
        {
            // Freeze the deadline from the discovery arms. Later motion may
            // already be a consequence even while the gauge is unchanged.
            int cue=response.LowerCue?.Field??int.MaxValue;
            int through=Math.Min(cue,response.FirstGap)-1;
            var schedule=PassageTiming.Schedule(decision,Math.Min(held,through));
            if(schedule.Length==0 || through<=seed.Field) return null;
            bool? AtCue(PhysicalResponseProbe p)=>cue>=response.FirstGap ? null :
                p.sound.Compare(arms[0].sound,arms[1].sound).Any(c=>!c.Shared && c.Field==cue);

            // Require agreement from the first observed change, not just
            // endpoints. A shifted or transient loss is inconclusive.
            bool? Outcome(PhysicalResponseProbe p)
            {
                if(!Valid(p) || Loss(p) is not bool low) return null;
                int index=low ? 2 : 0;
                for(int i=0;i<timing.Confirmation;i++)
                    if(Math.Abs(p.pace[i]-arms[index].pace[i])>=.025 ||
                        Math.Abs(p.pace[i]-arms[index+1].pace[i])>=.025) return null;
                return low;
            }
            List<ObjectTrack> left=[],right=[];
            if(Outcome(shorter)!=true || Outcome(longer)!=false ||
                seed.Clearance(shorter,a,through,left) is not double d1 ||
                seed.Clearance(longer,a,through,right) is not double d2) return null;
            static bool Same(ObjectTrack x,ObjectTrack y)=>AttributionTracks.Same(x,y) && x.Shape==y.Shape;
            int first=0;
            for(int i=0;i<left.Count;i++)
                if(!Same(left[i],right[i])) {first=seed.Field+i+1;break;}
            double BoxGap(ObjectTrack o)
            {
                double x=Math.Max(0,Math.Abs(a.X-o.X)-(a.Width+o.Width)*.5);
                double y=Math.Max(0,Math.Abs(a.Y-o.Y)-(a.Height+o.Height)*.5);
                return Math.Sqrt(x*x+y*y);
            }
            var probes=new Dictionary<int,PhysicalResponseProbe>();
            PulseShift Test(int field)
            {
                var p=shift(decision,field);
                probes.Add(field,p);
                List<ObjectTrack> path=[];
                var distance=p.surround.Anchor==a ? seed.Clearance(p,a,through,path) : null;
                bool Matches(List<ObjectTrack> reference)=>path.Zip(reference,Same).All(x=>x);
                string match=distance==null ? "unknown" :
                    Matches(left) ? (Matches(right) ? "both" : "short") : Matches(right) ? "long" : "other";
                return new(field,Outcome(p),AtCue(p),distance,match);
            }
            var trials=schedule.Select(Test).ToList();
            var result=new PassageTiming(decision,through,first,d1,d2,left.Min(BoxGap),right.Min(BoxGap),
                cue>=response.FirstGap ? null : AtCue(shorter)==true && AtCue(longer)==false,
                trials[0],trials.ElementAtOrDefault(1),trials.ElementAtOrDefault(2));
            for(int i=0;i<2;i++)
            {
                if(PassageTiming.Bracket(trials) is not {} b || b.Later==b.Earlier+1) break;
                var trial=Test((b.Earlier+b.Later)/2);
                trials.Add(trial);
                result=i==0 ? result with {Refinement=trial} : result with {Further=trial};
            }
            if(PassageTiming.Bracket(trials) is not {} pair) return result;
            var x=probes[pair.Earlier];
            var y=probes[pair.Later];
            int image=0;
            int? audio=0;
            for(int i=0;i<timing.Confirmation;i++)
            {
                var l=x.fingerprints[i];
                var r=y.fingerprints[i];
                if(image==0 && !l.Frame.AsSpan().SequenceEqual(r.Frame)) image=i+1;
                if(audio!=0) continue;
                if(l.Sound==null || r.Sound==null) audio=null;
                else if(!l.Sound.AsSpan().SequenceEqual(r.Sound)) audio=i+1;
            }
            return result with {Contrast=new(pair.Earlier,pair.Later,image,audio)};
        }
        foreach(var p in arms) Read(p,out _);
        var samples=new List<(int Pulse,bool Loss,double Distance,PhysicalResponseProbe Probe)>();
        foreach(int length in new[]{timing.Lead/2,timing.Lead-1,timing.Lead+1}.Distinct())
        {
            if(length<1 || length>=span || span-length==timing.Lead) continue;
            var x=trace(length,false,span);
            var y=trace(length,true,span);
            var dx=Read(x,out bool freshX);
            var dy=Read(y,out bool freshY);
            if(freshY && dy is double distance && Valid(y) && Loss(y) is bool loss)
                samples.Add((length,loss,distance,y));
            if(dx!=null && !freshX) repeated++;
            if(dy!=null && !freshY) repeated++;
            if(!Valid(x) || !Valid(y) || !freshX && !freshY ||
                dx is not double left || dy is not double right)
            {unknown++;continue;}
            if(left>right) { (left,right)=(right,left); (x,y)=(y,x); }
            // No fitting on retry outcomes. Require both the original spatial
            // separation and a sustained contrast at the original deadlines.
            if(left>evidence.NearMax || right<evidence.FarMin) {unknown++;continue;}
            double Diff(int field)=>y.pace[field-1]-x.pace[field-1];
            var delta=new ResponseDelta(Diff(timing.Onset),Diff(timing.Confirmation));
            if(delta.Strong(1)) support++;
            else if(delta.Strong(-1) || delta.Quiet) opposed++;
            else unknown++;
        }
        // One independent midpoint test. Never move the original
        // thresholds to fit these observations or count it as contact.
        PassageBoundary? boundary=null;
        PassageTiming? retest=null;
        foreach(var (s,l) in samples.Zip(samples.Skip(1)))
        {
            if(!s.Loss || l.Loss || s.Distance>=l.Distance || l.Pulse-s.Pulse<2) continue;
            int pulse=(s.Pulse+l.Pulse)/2;
            if(pulse==timing.Lead || span-pulse==timing.Lead) continue;
            var early=trace(pulse,true,span);
            var late=trace(pulse,false,span);
            if(Valid(early) && Valid(late) && Read(early,out bool freshEarly) is double d1 &&
                Read(late,out bool freshLate) is double d2)
            {
                boundary=new(s.Pulse,l.Pulse,pulse,d1,d2,Loss(early),Loss(late),freshEarly,freshLate);
                if(freshEarly && boundary.EarlyLoss is bool low)
                {
                    if(low && pulse+1==l.Pulse) retest=Retest(l.Pulse,early,l.Probe);
                    if(!low && s.Pulse+1==pulse) retest=Retest(pulse,s.Probe,early);
                }
            }
            break;
        }
        return evidence with {Supported=support,Opposed=opposed,Unresolved=unknown,
            RepeatedPaths=repeated,Boundary=boundary,Timing=retest};
    }
}
