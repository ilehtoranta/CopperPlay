namespace CopperPlay;

// Each pair uses the same amount of each control and the same release.
// Positive fields are one-based. Zero means no measured exposure or loss.
public sealed record MechanismPair(int Pulse,int Entry,int OtherEntry,int Exposure,int OtherExposure,
    int Loss,int OtherLoss,double EndGap,string Outcome)
{
    static bool Span(int start,int count,int n,bool terrain)=>start==0 ? count==0 :
        start>0 && start<=n && count<=n-start+1 && (terrain ? count>=3 : count==1);
    internal bool Valid(int held,int n,bool terrain)=>Pulse>0 && Pulse<held &&
        (Pulse==held/4 || Pulse==held/3 || Pulse==held/2) &&
        Span(Entry,Exposure,n,terrain) && Span(OtherEntry,OtherExposure,n,terrain) &&
        Loss>=0 && Loss<n && OtherLoss>=0 && OtherLoss<n && EndGap is >=-1 and <=1 &&
        (Outcome switch
        {
            "supports"=>Entry>0 && Loss>=Entry && Loss<n && Exposure>OtherExposure && EndGap>=.025 &&
                (OtherEntry==0 ? OtherLoss==0 : OtherEntry>Entry && OtherLoss>=OtherEntry && OtherLoss>Loss),
            "opposes" or "unresolved"=>true,
            _=>false
        });
}

public sealed record MechanismStudy(string Hypothesis,int Anchor,int? ObjectId,
    MechanismPair? First=null,MechanismPair? Second=null,MechanismPair? Third=null)
{
    public string? Blocker {get;init;}
    public CollisionSearch? Search {get;init;}
    public PassageEvidence? Passage {get;init;}
    IEnumerable<MechanismPair> Pairs=>new[]{First,Second,Third}.OfType<MechanismPair>();
    public bool Verified=>Blocker==null && Pairs.Count(p=>p.Outcome=="supports")>=2 &&
        Pairs.All(p=>p.Outcome!="opposes") &&
        (ObjectId!=null || Pairs.Any(p=>p.Outcome=="supports" && p.OtherEntry>0));

    internal bool Valid(PhysicalResponse r,ResponseTiming t)=>
        (Search==null || Hypothesis=="object collision" && Search.Valid(r.FirstGap)) &&
        (Passage==null || Search is {Direct:0} && ObjectId==null && Blocker!=null && Passage.Valid(r,t)) &&
        Anchor>0 && (Blocker==null || !Pairs.Any() && Blocker.Length is >0 and <=96) &&
        (Hypothesis=="object collision" ? (ObjectId is >0 && ObjectId!=Anchor || ObjectId==null && Blocker!=null) && r.Pattern=="abrupt loss" :
            ObjectId==null && Hypothesis=="terrain" && r.Pattern=="progressive loss" && r.Surround?.Anchor==Anchor) &&
        Pairs.All(p=>p.Valid(Math.Min(t.RetryRelease,t.ProjectedContact-1),t.ProjectedContact-1,ObjectId==null)) &&
        Pairs.DistinctBy(p=>p.Pulse).Count()==Pairs.Count();
}

public sealed partial class PhysicalResponseProbe
{
    // Reject a local patch unless it covers both adjacent strips. Require
    // a distinct opposite side to exclude a uniform change of scene.
    static int Broad(int[] s,int side)=>s[side]>=0 && s[side]==s[side+4] && s[side]!=s[side^1] ? s[side] : -1;
    static readonly string[] sides=["left","right","above","below"];

    readonly record struct Visit(int Entry,int Duration);
    Visit? Surface(int side,int colour,int n)
    {
        int start=0,count=0;
        for(int i=0;i<n;i++)
        {
            if(surround.Broad(i) is not {} s) return null;
            if(Broad(s,side)!=colour) continue;
            if(start==0) start=i+1;
            if(i+1!=start+count) return null; // interrupted or multiple entries
            count++;
        }
        if(start==1 || count is 1 or 2) return null;
        return new(start,count);
    }

    // Require measured separation at the fork or shared arrival.
    // A missing candidate never establishes a bypass.
    static double Separation(ObjectTrack a,ObjectTrack b)=>Math.Max(
        2d*Math.Abs(a.X-b.X)/(a.Width+b.Width),2d*Math.Abs(a.Y-b.Y)/(a.Height+b.Height));
    static bool Compact(ObjectTrack a,ObjectTrack b)=>b.Id!=a.Id && b.Missing==0 && !b.Detached &&
        b.Width>=4 && b.Height>=4 && Math.Max(b.Width,b.Height)<=4*Math.Min(b.Width,b.Height) &&
        b.Area>=.2*b.Width*b.Height && b.Area<=4*a.Width*a.Height;

    Visit? Contact(ObjectTrack a,ObjectTrack b,int n,Arrival? seed=null)
    {
        if(seed!=null)
        {
            if(seed.Bind(this) is not {} local) return null;
            b=local;
        }
        double closest=Separation(a,b);
        int hit=0;
        var last=b;
        for(int i=seed?.Field??0;i<n;i++)
        {
            var next=observations[i].FirstOrDefault(o=>o.Id==b.Id && o.Continues(last));
            if(next==null || !Compact(a,next) || surround.Broad(i)==null) return null;
            double x=2d*(last.X-a.X)/(a.Width+last.Width),y=2d*(last.Y-a.Y)/(a.Height+last.Height);
            double u=2d*(next.X-a.X)/(a.Width+next.Width),v=2d*(next.Y-a.Y)/(a.Height+next.Height);
            if(Math.Abs(u-x)>2 || Math.Abs(v-y)>2) return null;
            closest=Math.Min(closest,EncounterProbe.SweptGap(x,y,u,v));
            if(hit==0 && Separation(a,next)<=1) hit=i+1;
            last=next;
        }
        if(hit==0 && closest<1.25) return null;
        return new(hit,hit==0 ? 0 : 1);
    }

    bool CompetingContact(ObjectTrack a,int? target,int n)
    {
        // The exempt target is bound locally. Other arrivals can veto it.
        var separate=origin.Where(o=>Separation(a,o)>=1.25).Select(o=>o.Id).ToHashSet();
        foreach(var frame in observations.Take(n))
        foreach(var o in frame)
        {
            if(o.Id==target || !Compact(a,o)) continue;
            double d=Separation(a,o);
            if(d>=1.25) separate.Add(o.Id);
            if(d<=1 && separate.Contains(o.Id)) return true;
        }
        return false;
    }

    internal static MechanismStudy? Verify(PhysicalResponse r,ResponseTiming t,PhysicalResponseProbe[] arms,
        InputSegment[] inputs,Func<InputSegment[],int[],PhysicalResponseProbe> sample,CancellationToken cancel)
    {
        if(arms[0].surround.Anchor is not {} a || arms.Any(p=>p.surround.Anchor!=a)) return null;
        int n=t.ProjectedContact-1,held=Math.Min(n,t.RetryRelease);
        bool terrain=r.Pattern=="progressive loss";
        if(!terrain && r.Pattern!="abrupt loss") return null;
        int better=t.Observed.First>0 ? 0 : 1;
        CollisionSearch? search=null;
        Arrival? arrival=null;
        ObjectTrack? target=null;
        int side=-1,colour=-1;
        if(terrain)
        {
            if(r.Surround is not {} region || region.Last<r.FirstGap+2)
                return new("terrain",a.Id,null){Blocker="no sustained region"};
            side=Array.IndexOf(sides,region.Side);
            colour=((region.Colour>>21&7)<<6)|((region.Colour>>13&7)<<3)|(region.Colour>>5&7);
        }
        else
        {
            var initial=arms[0].origin.Where(o=>Compact(a,o) && o.Samples>=2 && Separation(a,o)>=1.25).ToArray();
            var seeds=Arrivals(arms,a,r.FirstGap).ToArray();
            var late=new Dictionary<int,(ObjectTrack Track,Arrival Seed)>();
            foreach(var seed in seeds)
            {
                if(seed.Bind(arms[0]) is not {} local || arms[0].origin.Any(o=>o.Id==local.Id) ||
                    arms.Any(p=>seed.Bind(p)==null)) continue;
                late.TryAdd(local.Id,(local,seed));
            }
            int lost=0,matches=0;
            void Check(ObjectTrack o,Arrival? seed)
            {
                var visits=arms.Select(p=>p.Contact(a,o,t.Confirmation,seed)).ToArray();
                if(visits.Any(v=>v==null))
                {
                    if(seed==null) lost++;
                    return;
                }
                if(visits.Take(2).Any(v=>v!.Value.Entry!=0) ||
                    visits.Skip(2).Any(v=>v!.Value.Entry==0 || v.Value.Entry>r.FirstGap)) return;
                matches++;
                target=o;
                arrival=seed;
            }
            foreach(var o in initial) Check(o,null);
            foreach(var (track,seed) in late.Values) Check(track,seed);
            search=new(initial.Length,lost,late.Count,matches,matches==1 ? arrival?.Field??0 : 0);
            if(matches!=1)
            {
                var blocked=new MechanismStudy("object collision",a.Id,null)
                {
                    Search=search,
                    Blocker=matches==0 ? "no isolated tracked contact and clear bypass" : "multiple candidate contacts"
                };
                if(matches==0 && Passage(arms,a,seeds,r.FirstGap) is ({} seed,{} evidence))
                    return blocked with {Passage=TestPassage(seed,evidence,t,a,arms,Trace,r,Shift)};
                return blocked;
            }
        }
        var study=new MechanismStudy(terrain ? "terrain" : "object collision",a.Id,target?.Id){Search=search};
        Visit? Measure(PhysicalResponseProbe p,int end)=>terrain ? p.Surface(side,colour,end) : p.Contact(a,target!,end,arrival);
        bool Isolated(PhysicalResponseProbe x,PhysicalResponseProbe y,int end)
        {
            int? Local(PhysicalResponseProbe p)=>arrival==null ? target?.Id : arrival.Bind(p)?.Id;
            if(x.CompetingContact(a,Local(x),end) || y.CompetingContact(a,Local(y),end)) return false;
            for(int i=0;i<end;i++)
            {
                if(x.surround.Broad(i) is not {} left || y.surround.Broad(i) is not {} right) return false;
                for(int s=0;s<4;s++)
                {
                    if(s==side) continue;
                    if(terrain)
                    {
                        if((Broad(left,s)==colour)!=(Broad(right,s)==colour)) return false;
                    }
                    else
                    {
                        // Compare absolute colours. On a uniform background
                        // the opposite-side test can hide a one-sided change.
                        int c=target!.Color;
                        int body=((c>>21&7)<<6)|((c>>13&7)<<3)|(c>>5&7);
                        int l=left[s],h=right[s];
                        if(l>=0 && h>=0 && l==left[s+4] && h==right[s+4] &&
                            l!=h && l!=body && h!=body) return false;
                    }
                }
            }
            return true;
        }
        // Baseline must show exposure on both lower paths but neither
        // alternative. Match by suffix after the sign normalization.
        for(int i=0;i<2;i++)
        {
            int end=terrain ? r.Through : t.Confirmation;
            if(Measure(arms[i],end) is not {Entry:0} || Measure(arms[i+2],end) is not {Entry:>0} v ||
                v.Entry>r.FirstGap) return study with {Blocker="exposure or bypass not reproduced"};
            if(!Isolated(arms[i],arms[i+2],end)) return study with {Blocker="competing contact or surroundings"};
        }

        PhysicalResponseProbe Trace(int pulse,bool early,int span)
        {
            List<InputSegment> plan=[inputs[1-better] with {Fields=span-pulse},inputs[better] with {Fields=pulse}];
            if(early) plan.Reverse();
            if(span<held) plan.Add(inputs[1-better] with {Fields=held-span});
            return Run(plan);
        }
        PhysicalResponseProbe Shift(int decision,int field)
        {
            // Exchange one field with a later one before the response.
            List<InputSegment> plan=[inputs[better] with {Fields=decision-1},
                inputs[1-better] with {Fields=field-decision},inputs[better] with {Fields=1}];
            if(field<held) plan.Add(inputs[1-better] with {Fields=held-field});
            return Run(plan);
        }
        PhysicalResponseProbe Run(List<InputSegment> plan)
        {
            for(int left=n-held;left>0;left-=InputMacro.MaxDuration)
                plan.Add(new([],Math.Min(left,InputMacro.MaxDuration),0,0));
            cancel.ThrowIfCancellationRequested();
            var path=sample(plan.ToArray(),Enumerable.Range(1,n).ToArray());
            cancel.ThrowIfCancellationRequested();
            if(path.Count!=n) throw new InvalidDataException("Mismatched mechanism samples.");
            return path;
        }
        int Loss(PhysicalResponseProbe p)
        {
            double Gap(int i)=>Math.Min(arms[0].pace[i],arms[1].pace[i])-p.pace[i];
            for(int i=1;i<n-1;i++)
                if(Gap(i)>0 && Gap(i+1)>0 && p.pace[i]<p.pace[i-1]) return i+1;
            return 0;
        }
        MechanismPair Compare(int pulse,PhysicalResponseProbe x,PhysicalResponseProbe y)
        {
            var unknown=new MechanismPair(pulse,0,0,0,0,0,0,0,"unresolved");
            if(x.surround.Anchor!=a || y.surround.Anchor!=a ||
                x.pace.Concat(y.pace).Any(v=>v is not (>=0 and <=1)) ||
                x.pace[0]!=arms[0].pace[0] || y.pace[0]!=arms[0].pace[0] ||
                Measure(x,n) is not {} left || Measure(y,n) is not {} right) return unknown;
            if(left.Duration<right.Duration) { (left,right)=(right,left); (x,y)=(y,x); }
            int onset=Loss(x),other=Loss(y);
            double gap=y.pace[^1]-x.pace[^1];
            var pair=new MechanismPair(pulse,left.Entry,right.Entry,left.Duration,right.Duration,onset,other,gap,"unresolved");
            if(left.Duration<=right.Duration || !Isolated(x,y,n)) return pair;
            if(gap<=-.025 || onset>0 && onset<left.Entry || other>0 && (right.Entry==0 || other<right.Entry))
                return pair with {Outcome="opposes"};
            if(onset==0 || gap<.025 || y.pace[^2]-x.pace[^2]<.025 ||
                right.Entry!=0 && (right.Entry<=left.Entry || other<=onset)) return pair;
            int latency=r.FirstGap-(terrain ? r.Surround!.Start : Measure(arms[2],t.Confirmation)!.Value.Entry);
            if(Math.Abs(onset-left.Entry-latency)>Math.Max(3,latency) ||
                other>0 && Math.Abs(other-right.Entry-latency)>Math.Max(3,latency)) return pair;
            return pair with {Outcome="supports"};
        }
        var pairs=new List<MechanismPair>();
        foreach(int pulse in new[]{held/4,held/3,held/2}.Distinct().Where(p=>p>0 && p<held))
            pairs.Add(Compare(pulse,Trace(pulse,false,held),Trace(pulse,true,held)));
        return study with {First=pairs.ElementAtOrDefault(0),Second=pairs.ElementAtOrDefault(1),Third=pairs.ElementAtOrDefault(2)};
    }
}
