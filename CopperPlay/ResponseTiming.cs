namespace CopperPlay;

// Each contrast is measured at the first two sustained samples. Prefix
// and suffix refer to the original decision boundary, not a predicted hit.
public sealed record ResponseDelta(double First,double Next)
{
    internal bool Valid=>First is >=-1 and <=1 && Next is >=-1 and <=1;
    internal bool Strong(int sign)=>First*sign>=.025 && Next*sign>=.025;
    internal bool Quiet=>Math.Abs(First)<.025 && Math.Abs(Next)<.025;
}

public sealed record ResponseTiming(int Lead,int ProjectedContact,int Onset,int Confirmation,
    int OriginalRelease,int RetryRelease,ResponseDelta Observed,ResponseDelta PrefixA,
    ResponseDelta PrefixB,ResponseDelta SuffixA,ResponseDelta SuffixB,ResponseDelta OriginalDuration)
{
    public PhysicalResponse? Response {get;init;}

    public string Explanation
    {
        get
        {
            int sign=Math.Sign(Observed.First);
            if(!OriginalDuration.Strong(sign)) return "sensitive to release time";
            if(PrefixA.Strong(sign) && PrefixB.Strong(sign) && SuffixA.Quiet && SuffixB.Quiet)
                return "early input";
            if(SuffixA.Strong(sign) && SuffixB.Strong(sign) && PrefixA.Quiet && PrefixB.Quiet)
                return "later input";
            return "mixed or conditional response";
        }
    }

    internal bool Valid(int duration)=>Lead is >=1 and <=60 && OriginalRelease-Lead is >=3 and <=60 &&
        RetryRelease==duration && duration>=Lead && Onset>0 && Confirmation>Onset &&
        Confirmation<ProjectedContact && ProjectedContact<EncounterProbe.Deadlines(duration)[^1] &&
        Observed is {Valid:true} && Observed.Strong(Math.Sign(Observed.First)) &&
        PrefixA is {Valid:true} && PrefixB is {Valid:true} && SuffixA is {Valid:true} &&
        SuffixB is {Valid:true} && OriginalDuration is {Valid:true} &&
        (Response==null || Response.Valid(this));
}

public sealed record TimingStudy(string Status,int Branches,ResponseTiming? Evidence);

public static partial class ObjectAttribution
{
    // At most six private rollouts. Reuse the two diagonal paths already
    // observed in the retry. Never transfer local track IDs between forks.
    public static TimingStudy? StudyTiming(MotionRetry? retry,InputSegment previous,PlaceEffect original,
        AttributionTrial baseline,PlaceEffect earlier,AttributionTrial trial,
        Func<InputSegment[],int[],EncounterSample[]> sample,CancellationToken cancel=default)
    {
        int lead=previous.Fields,width=earlier.First.Fields;
        if(retry==null || lead is <1 or >60 || width<lead || !DemonstrationPolicy.Movable(previous) ||
           !DemonstrationPolicy.Same(original.First,earlier.First) ||
           !DemonstrationPolicy.Same(original.Second,earlier.Second) ||
           trial.Paths.Length!=4 || baseline.Paths.Length!=4 ||
           !trial.Times.SequenceEqual(ObservationFields(width)) ||
           !baseline.Times.SequenceEqual(ObservationFields(original.First.Fields))) return null;
        int contact=lead+retry.ContactField;
        int end=Array.IndexOf(baseline.Times,retry.OnsetField)+1;
        if(end<=0 || end>=baseline.Times.Length || contact>=trial.Times[^1]) return null;
        int sign=Math.Sign(earlier.MeanGain);
        int start=-1;
        for(int i=0;i<trial.Times.Length && trial.Times[i]<contact;i++)
        {
            if(trial.Paths[0][i].Pace is not double a || trial.Paths[1][i].Pace is not double b) return null;
            if((a-b)*sign<.025) {start=-1;continue;}
            if(start>=0) break;
            start=i;
        }
        if(start<0 || start+1>=trial.Times.Length || trial.Times[start+1]>=contact) return null;
        int onset=trial.Times[start],next=trial.Times[start+1];
        int release=lead+original.First.Fields;
        var marks=baseline.Times.Take(end+1).Select(t=>lead+t).Append(onset).Append(next).Distinct().Order().ToArray();
        int n=marks[^1];
        List<(InputSegment[] Plan,EncounterSample[] Path)> cache=[];
        EncounterSample[] Trace(InputSegment prefix,InputSegment suffix,int until)
        {
            List<InputSegment> plan=[prefix with {Fields=lead}];
            if(until>lead) plan.Add(suffix with {Fields=Math.Min(n,until)-lead});
            for(int left=n-until;left>0;left-=InputMacro.MaxDuration)
                plan.Add(new([],Math.Min(left,InputMacro.MaxDuration),0,0));
            var inputs=plan.ToArray();
            foreach(var saved in cache) if(SamePlan(saved.Plan,inputs)) return saved.Path;
            cancel.ThrowIfCancellationRequested();
            var path=sample(inputs,[..marks]);
            cancel.ThrowIfCancellationRequested();
            if(path.Length!=marks.Length) throw new InvalidDataException("Mismatched timing samples.");
            cache.Add((inputs,path));
            return path;
        }
        var first=earlier.First;var second=earlier.Second;
        // Exact replay controls distinguish a shifted response from an
        // inconsistent snapshot, gauge or sampling timeline.
        for(int j=0;j<2;j++)
        {
            var replay=Trace(previous,j==0 ? first : second,release);
            for(int k=0;k<=end;k++)
            {
                var old=baseline.Paths[j][k];
                var now=replay[Array.IndexOf(marks,lead+baseline.Times[k])];
                if(now.Pace==null || now.Pace!=old.Pace || !now.Scene.SequenceEqual(old.Scene))
                    return new("original replay mismatch",cache.Count,null);
            }
        }
        int u=Array.IndexOf(marks,onset),v=Array.IndexOf(marks,next);
        var ab=Trace(first,second,width);var ba=Trace(second,first,width);
        var aa=Trace(first,first,release);var bb=Trace(second,second,release);
        if(cache.Any(c=>c.Path[u].Pace is not (>=0 and <=1) || c.Path[v].Pace is not (>=0 and <=1)))
            return new("missing timing measurement",cache.Count,null);
        ResponseDelta Read(EncounterSample[] path,int i,int j)=>new(path[i].Pace!.Value,path[j].Pace!.Value);
        static ResponseDelta Diff(ResponseDelta x,ResponseDelta y)=>new(x.First-y.First,x.Next-y.Next);
        var a0=Read(trial.Paths[0],start,start+1);var b0=Read(trial.Paths[1],start,start+1);
        var a1=Read(ab,u,v);var b1=Read(ba,u,v);
        var evidence=new ResponseTiming(lead,contact,onset,next,release,width,Diff(a0,b0),
            Diff(a0,b1),Diff(a1,b0),Diff(a0,a1),Diff(b1,b0),Diff(Read(aa,u,v),Read(bb,u,v)));
        return new("verified",cache.Count,evidence);
    }
}