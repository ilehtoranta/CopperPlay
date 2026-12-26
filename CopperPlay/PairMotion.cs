namespace CopperPlay;

// This relation is between the two participants in one candidate contact.
// ContactStructure instead relates two contacts sharing a participant.
public sealed record PairMotion(int FirstId,int SecondId,ContactRelation Relation,
    int Observations,int JointChanges,int DistinctCycles,int MotionApproaches,string Reason)
{
    public int[] FirstMissingFields {get;init;}=[];
    public int[] FirstOverlapFields {get;init;}=[];
    public int SustainedClosures {get;init;}
    public int ClearPrefixSamples {get;init;}
    public int PeakDivergenceAdvances {get;init;}
    public MotionDivergence? Divergence {get;init;}
    internal bool Matches(int a,int b)=>FirstId==Math.Min(a,b) && SecondId==Math.Max(a,b);
}

public static partial class ObjectAttribution
{
    // Use only pairs nominated by the contrast. AttributionTracks has already
    // mapped independently assigned path IDs to the common observation.
    static PairMotion[] Motions(AttributionTrial trial,AttributionTracks tracks,ContactBody[] bodies,
        IEnumerable<Contact> hits,IEnumerable<UnresolvedContact> hypotheses)
    {
        static (int,int) Key(int a,int b)=>(Math.Min(a,b),Math.Max(a,b));
        var pairs=hits.Select(c=>Key(c.Target.Id,c.Responder.Id))
            .Concat(hypotheses.Select(c=>Key(c.FirstId,c.SecondId))).Distinct();
        List<PairMotion> result=[];
        foreach(var (a,b) in pairs)
        {
            var first=bodies.FirstOrDefault(c=>c.Root.Id==a);
            var second=bodies.FirstOrDefault(c=>c.Root.Id==b);
            if(first is {Members.Length:1} && second is {Members.Length:1})
                result.Add(MeasureMotion(trial,tracks.Paths,first,second));
        }
        return result.ToArray();
    }

    readonly record struct Offset(int X,int Y,int Width,int Height)
    {
        public bool Touching=>2*Math.Abs(X)<=Width && 2*Math.Abs(Y)<=Height;
    }

    // Require progressive closure from clear space into the original
    // envelope as well as the current one. Repeated images add no votes.
    static bool ClosingRun(List<Offset> path,bool vertical)
    {
        var end=path[^1];
        int Distance(Offset p)=>Math.Abs(vertical ? p.Y : p.X);
        int changes=0;
        for(int i=path.Count-2;i>=0;i--)
        {
            var p=path[i];
            int extent=vertical ? p.Height : p.Width;
            int step=Distance(p)-Distance(path[i+1]);
            if(step<0 || 2*step>extent) break;
            if(step>0) changes++;
            if(changes>=4 && Distance(p)-Distance(end)>=Math.Max(6,extent*.25) &&
               2*Distance(p)>=1.25*extent && 2*Math.Abs(end.X)<=p.Width && 2*Math.Abs(end.Y)<=p.Height)
                return true;
        }
        return false;
    }

    static PairMotion MeasureMotion(AttributionTrial trial,EncounterSample[][] paths,ContactBody a,ContactBody b)
    {
        var times=trial.Times;
        int start=Math.Max(a.Start,b.Start);
        // The last common sample may itself be in the middle of a pose.
        // Recover only the contiguous shared prefix, never a late local ID.
        int begin=start-1;
        if(start>0 && start==SharedPrefix(trial))
        {
            while(begin>=0)
            {
                var old=begin==0 ? trial.Origin : trial.Paths[0][begin-1].Objects;
                if(!old.Any(o=>o.Continues(a.Root)) || !old.Any(o=>o.Continues(b.Root))) break;
                begin--;
            }
        }
        Dictionary<Appearance,(Appearance Partner,int X,int Y)> poses=[];
        Dictionary<Appearance,Appearance> inverse=[];
        HashSet<(int Enter,int Return)> cycles=[];
        int observations=0,joint=0,approaches=0,returning=0;
        bool locked=true,complete=true,diverged=false;
        Appearance?[] reference=new Appearance?[times.Length];
        List<(bool Vertical,Offset End)> arrivals=[];
        List<MeasuredPair>[] measured=[[],[],[],[]];
        int[] missing=new int[4],overlap=new int[4];
        for(int arm=0;arm<paths.Length;arm++)
        {
            var path=paths[arm];
            List<Offset> history=[];
            bool arrived=false;
            ObjectTrack? x=null,y=null;
            (ObjectTrack X,ObjectTrack Y)? separated=null;
            int entry=-1;
            bool returned=false,moved=false;
            for(int k=begin;k<times.Length;k++)
            {
                var objects=k<0 ? trial.Origin : k<start-1 ? trial.Paths[0][k].Objects : path[k].Objects;
                var p=objects.FirstOrDefault(o=>o.Continues(a.Root));
                var q=objects.FirstOrDefault(o=>o.Continues(b.Root));
                if(p==null || q==null)
                {
                    complete=false;
                    missing[arm]=k<0 ? -1 : times[k];
                    break;
                }
                observations++;
                var relative=new Offset(p.X-q.X,p.Y-q.Y,p.Width+q.Width,p.Height+q.Height);
                int field=k<0 ? 0 : times[k];
                if(relative.Touching && overlap[arm]==0) overlap[arm]=field==0 ? -1 : field;
                measured[arm].Add(new(field,p,q));
                if(!arrived && (history.Count==0 || history[^1]!=relative))
                {
                    history.Add(relative);
                    if(relative.Touching)
                    {
                        bool vertical=ClosingRun(history,true);
                        if(vertical || ClosingRun(history,false))
                        {
                            arrivals.Add((vertical,relative));
                            arrived=true;
                        }
                    }
                }
                var u=Appearance.Of(p);var v=Appearance.Of(q);
                var pose=(v,p.X-q.X,p.Y-q.Y);
                if(poses.TryGetValue(u,out var previous) && previous!=pose ||
                    inverse.TryGetValue(v,out var partner) && partner!=u) locked=false;
                poses[u]=pose;inverse[v]=u;
                if(k>=0)
                {
                    reference[k]??=u;
                    diverged|=reference[k]!=u;
                }
                bool changed=x!=null && Appearance.Of(x)!=u;
                bool other=y!=null && Appearance.Of(y)!=v;
                if(changed!=other) locked=false;
                if(changed && other) joint++;

                // Freeze the extents at the last clear pose. Relative travel
                // that closes the gap without any growth is evidence against
                // a silhouette-only overlap. Translation of the camera cancels.
                if(Gap(p,q)>=1.25)
                {
                    if(entry>=0 && separated is {} old && Appearance.Of(old.X)==u &&
                       Appearance.Of(old.Y)==v && SameGeometry([old.X],[old.Y],[p],[q]))
                    {
                        cycles.Add((entry,times[k]));
                        returned=true;
                    }
                    entry=-1;
                    separated=(p,q);
                }
                else if(Gap(p,q)<=1 && separated is {} prior && entry<0 && k>=0)
                {
                    var (left,right)=prior;
                    bool closes=Math.Abs(p.X-q.X)*2<=left.Width+right.Width &&
                        Math.Abs(p.Y-q.Y)*2<=left.Height+right.Height;
                    if(closes)
                    {
                        locked=false;
                        if(Appearance.Of(left)==u && Appearance.Of(right)==v &&
                           Math.Max(Math.Abs(p.X-q.X-left.X+right.X),Math.Abs(p.Y-q.Y-left.Y+right.Y))>=3)
                            moved=true;
                    }
                    else if(changed && other) entry=times[k];
                    else locked=false;
                }
                x=p;y=q;
            }
            if(returned) returning++;
            if(moved || arrived) approaches++;
        }
        var divergence=Divergence(measured,out int clearSamples,out int advances);
        PairMotion Result(ContactRelation relation,string reason)=>new(a.Root.Id,b.Root.Id,relation,
            observations,joint,cycles.Count,approaches,reason)
            {
                FirstMissingFields=missing,FirstOverlapFields=overlap,
                SustainedClosures=arrivals.Count,Divergence=divergence,
                ClearPrefixSamples=clearSamples,PeakDivergenceAdvances=advances
            };
        // Two different measured approaches can establish relative motion
        // before a later track loss. They cannot establish delayed clearance.
        if(arrivals.Any(l=>arrivals.Any(r=>l.Vertical==r.Vertical &&
           Math.Max(Math.Abs(l.End.X-r.End.X),Math.Abs(l.End.Y-r.End.Y))>=3)))
            return Result(ContactRelation.SeparateMotion,"distinct sustained approaches close the original gap");
        if(complete && locked && diverged && returning>=2 && cycles.Count>=2)
            return Result(ContactRelation.SharedObject,"reversible coupled animation changes the overlap");
        if(divergence!=null) return Result(ContactRelation.SeparateMotion,"sustained divergence while separated");
        if(!complete) return Result(ContactRelation.Unresolved,clearSamples<4
            ? "insufficient shared clearance before overlap or track loss"
            : advances<3 ? "no sustained relative divergence before track loss"
            : "inconclusive travel before track loss");
        if(approaches>=2 && poses.Count==1 && inverse.Count==1)
            return Result(ContactRelation.SeparateMotion,"relative movement closes a stable-size gap");
        return Result(ContactRelation.Unresolved,"insufficient independent movement or animation evidence");
    }
}