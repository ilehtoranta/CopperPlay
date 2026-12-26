namespace CopperPlay;

// Outcome is optional normalized objective progress, oriented so higher is
// better. The host must measure it independently of the pace indicator.
public sealed record PenaltyTrace(double?[] Pace,string? Objective=null,double?[]? Outcome=null);

public enum PenaltyVerdict
{
    Inconclusive, EarlierDifference, NeedsFollowUp, NoSustainedLoss, UnreplicatedLoss,
    ReplicatedPaceLoss, SupportedPenalty
}

public sealed record LossWindow(int ContactField,int FirstDifference,int NewLossField,int ThroughField,
    double AdditionalLoss,bool Complete);

public sealed record ContactPenalty(int SubjectId,int? OtherId,int? RegionColor,PenaltyVerdict Verdict,
    LossWindow First,LossWindow Second)
{
    public string? Objective {get;init;}
    public LossWindow[] ObjectiveWindows {get;init;}=[];
}

public static partial class ObjectAttribution
{
    const int PenaltyHorizon=12;
    const double MaterialLoss=.025;
    readonly record struct PenaltyPair(int Hit,int Clear,int Field);
    sealed record PenaltyDesign(int Subject,int? Other,int? Color,PenaltyPair First,PenaltyPair Second);

    static IEnumerable<PenaltyDesign> Designs(AttributionResult result)
    {
        foreach(var r in result.RegionAvoidances)
            yield return new(r.SubjectId,null,r.Color,new(r.ContactPath,1-r.ContactPath,r.ContactField),
                new(r.ContactPath,r.ReorderedPath,r.ContactField));

        if(result.Cause==null && result.Avoidance is {ReorderedPath:int clear} a)
            yield return new(a.TargetId,a.ResponderId,null,new(a.ContactPath,1-a.ContactPath,a.ContactField),
                new(a.ContactPath,clear,a.ContactField));

        // Targeted follow-ups have their own schedules. Do not assign their
        // causes to the initial four arms, or reuse a bypass as another hit.
        if(result.Cause is not {} c || result.Reason!="supported" ||
           result.Original.Length!=1 || result.Reordered.Length!=1 ||
           result.Exposure is not {} e || e.HoldGain==0 || e.OrderGain==0) yield break;
        int hit=Math.Sign(c.ContactGain)==Math.Sign(e.HoldGain) ? 0 : 1;
        int repeat=Math.Sign(c.ReorderedGain)==Math.Sign(e.OrderGain) ? 2 : 3;
        yield return new(c.Target.Id,c.Responder.Id,null,new(hit,1-hit,c.ContactField),
            new(repeat,5-repeat,c.ReorderedContactField));
    }

    static ContactPenalty[] ScreenPenalties(AttributionTrial trial,PlaceEffect effect,AttributionResult result)
    {
        var designs=Designs(result).ToArray();
        if(designs.Length==0) return [];
        var traces=trial.Paths.Select(path=>new PenaltyTrace(path.Select(s=>s.Pace).ToArray())).ToArray();
        return designs.Select(d=>DecidePenalty(d,trial.Times,traces,false)).ToArray();
    }

    // Rerun from the same private state on each call. Replay all four arms
    // through the original horizon before accepting any new observations.
    public static ContactPenalty[] StudyPenalties(AttributionTrial trial,PlaceEffect effect,
        Func<InputSegment[],int[],PenaltyTrace> sample,CancellationToken cancel=default)
    {
        cancel.ThrowIfCancellationRequested();
        var designs=Designs(Assess(trial,effect)).ToArray();
        if(designs.Length==0) return [];
        int end=Math.Max(trial.Times[^1],designs.Max(d=>Math.Max(d.First.Field,d.Second.Field))+PenaltyHorizon);
        var times=Enumerable.Range(1,end).ToArray();
        var plans=ComparisonPlans(effect,trial.Times[^1],trial.ShortComparison!=null);
        if(end>trial.Times[^1])
            for(int i=0;i<plans.Length;i++)
                plans[i]=[..plans[i],new([],end-trial.Times[^1],0,0)];
        var traces=new PenaltyTrace[4];
        for(int i=0;i<4;i++)
        {
            cancel.ThrowIfCancellationRequested();
            var replay=sample(plans[i].Select(a=>a with {Held=[..a.Held]}).ToArray(),[..times]);
            cancel.ThrowIfCancellationRequested();
            bool Valid(double?[]? values)=>values?.Length==end && values.All(v=>v is >=0 and <=1);
            if(replay==null || !Valid(replay.Pace) ||
               trial.Times.Where((t,k)=>replay.Pace[t-1]!=trial.Paths[i][k].Pace).Any())
                throw new InvalidDataException("Penalty replay disagrees with the recorded gauge.");
            if(replay.Objective==null ? replay.Outcome!=null :
               string.IsNullOrWhiteSpace(replay.Objective) || !Valid(replay.Outcome))
                throw new InvalidDataException("Invalid independent objective measurement.");
            for(int j=0;j<i;j++)
            {
                int n=CommonFields(plans[i],plans[j]);
                if(replay.Objective!=traces[j].Objective ||
                   !replay.Pace.Take(n).SequenceEqual(traces[j].Pace.Take(n)) ||
                   replay.Outcome is {} outcome && !outcome.Take(n).SequenceEqual(traces[j].Outcome!.Take(n)))
                    throw new InvalidDataException("Incompatible penalty observations.");
            }
            traces[i]=new([..replay.Pace],replay.Objective,replay.Outcome?.ToArray());
        }
        if(traces[0].Outcome!=null && CopiesGauge(traces))
            throw new InvalidDataException("A duplicate gauge cannot verify a gameplay objective.");
        return designs.Select(d=>DecidePenalty(d,times,traces,Matched(d))).ToArray();

        bool Matched(PenaltyDesign d)
        {
            // Both impacts must occur during the common release. Verify
            // that the alternatives stay clear through the outcome window.
            if(d.Other==null || d.Second.Hit<2 ||
               d.First.Field<=effect.First.Fields ||
               d.Second.Field<=plans[d.Second.Hit].TakeWhile(s=>s.Held.Length!=0).Sum(s=>s.Fields) ||
               trial.Times[^1]<Math.Max(d.First.Field,d.Second.Field)+PenaltyHorizon) return false;
            for(int i=0;i<2;i++)
            {
                int common=CommonFields(plans[i],plans[i+2]);
                for(int k=0;k<trial.Times.Length && trial.Times[k]<=common;k++)
                {
                    var hold=trial.Paths[i][k];
                    var order=trial.Paths[i+2][k];
                    if(!hold.Objects.SequenceEqual(order.Objects) || !hold.Scene.SequenceEqual(order.Scene))
                        return false;
                }
            }
            int start=SharedPrefix(trial);
            var tracks=new AttributionTracks(trial,start);
            var bodies=ContactBody.Bind(trial,tracks,start);
            var a=bodies.SingleOrDefault(b=>b.Root.Id==d.Subject);
            var b=bodies.SingleOrDefault(b=>b.Root.Id==d.Other);
            if(a==null || b==null || a.Start!=start || b.Start!=start) return false;
            foreach(var pair in new[]{d.First,d.Second})
            {
                int last=Array.FindIndex(trial.Times,t=>t>=pair.Field+PenaltyHorizon);
                if(!ClearThrough(tracks.Paths[pair.Clear],start,last,a,b,a.Members,b.Members)) return false;
            }
            return true;
        }
    }

    // Re-labelling, scaling or inverting one gauge supplies no independent
    // outcome evidence. The observer remains responsible for its meaning.
    static bool CopiesGauge(PenaltyTrace[] paths)
    {
        double x=paths[0].Pace[0]!.Value,y=paths[0].Outcome![0]!.Value;
        double? scale=null;
        foreach(var path in paths)
        for(int i=0;i<path.Pace.Length;i++)
        {
            double dx=path.Pace[i]!.Value-x,dy=path.Outcome![i]!.Value-y;
            if(Math.Abs(dx)>1e-9) scale??=dy/dx;
            if(Math.Abs(dy-dx*(scale??0))>1e-9) return false;
        }
        return scale is >1e-9 or < -1e-9;
    }

    static ContactPenalty DecidePenalty(PenaltyDesign design,int[] times,PenaltyTrace[] paths,bool matched)
    {
        LossWindow Measure(PenaltyPair pair,bool objective)
        {
            double Value(int arm,int i)=>(objective ? paths[arm].Outcome! : paths[arm].Pace)[i]!.Value;
            double Hit(int i)=>Value(pair.Hit,i);
            double Gap(int i)=>Value(pair.Clear,i)-Hit(i);
            int touch=Array.IndexOf(times,pair.Field);
            int end=Array.FindLastIndex(times,t=>t<=pair.Field+PenaltyHorizon);
            int first=0,onset=0;
            double additional=0;
            bool complete=touch>=2 && times[end]>=pair.Field+PenaltyHorizon-1;
            for(int i=0;i<=end;i++)
            {
                if(i>0 && times[i]-times[i-1]>2) complete=false;
                if(first==0 && Math.Abs(Gap(i))>=MaterialLoss) first=times[i];
                if(i<=touch) continue;
                // Require a fall on the contact path AND an excess decline
                // relative to the clear path. Subtract the gap at impact.
                double loss=Math.Min(Hit(touch)-Hit(i),Gap(i)-Gap(touch));
                if(loss>=MaterialLoss)
                {
                    if(onset==0) {onset=times[i];additional=loss;}
                    else additional=Math.Min(additional,loss);
                }
                else {onset=0;additional=0;}
            }
            if(onset!=0 && times[end]-onset<4) {onset=0;additional=0;}
            return new(pair.Field,first,onset,times[end],additional,complete);
        }
        var a=Measure(design.First,false);
        var b=Measure(design.Second,false);
        LossWindow[] outcomes=paths[0].Outcome==null ? [] :
            [Measure(design.First,true),Measure(design.Second,true)];
        static bool Earlier(LossWindow w)=>w.FirstDifference>0 && w.FirstDifference<=w.ContactField;
        static bool Aligned(LossWindow x,LossWindow y)=>x.NewLossField>0 && y.NewLossField>0 &&
            x.FirstDifference==x.NewLossField && y.FirstDifference==y.NewLossField &&
            x.NewLossField!=y.NewLossField &&
            Math.Abs((x.NewLossField-x.ContactField)-(y.NewLossField-y.ContactField))<=1;
        PenaltyVerdict Verdict()
        {
            if(Earlier(a) || Earlier(b)) return PenaltyVerdict.EarlierDifference;
            if(!a.Complete || !b.Complete) return PenaltyVerdict.NeedsFollowUp;
            if(a.NewLossField==0 && b.NewLossField==0) return PenaltyVerdict.NoSustainedLoss;
            if(!matched || !Aligned(a,b) || Math.Abs(a.ContactField-b.ContactField)<2)
                return PenaltyVerdict.UnreplicatedLoss;
            if(outcomes.Length==0) return PenaltyVerdict.ReplicatedPaceLoss;
            return Aligned(outcomes[0],outcomes[1]) ? PenaltyVerdict.SupportedPenalty :
                PenaltyVerdict.Inconclusive;
        }
        return new(design.Subject,design.Other,design.Color,Verdict(),a,b)
            {Objective=paths[0].Objective,ObjectiveWindows=outcomes};
    }
}
