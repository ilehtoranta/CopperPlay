namespace CopperPlay;

// The host owns the recording, storage and deterministic prefix keys.
// Keep hypotheses, an interrupted review and confirmed changes distinct.
public sealed record TimingProposal(string Prefix,TimingEdit Edit);
public sealed record TimingAttempt(Guid Id,int Round,DemonstrationStep[] Recording,TimingEdit[] Edits);
public sealed record TimingImprovement(TimingAttempt Attempt,TimingOutcome Baseline,TimingOutcome Improved)
{
    public bool Reproduced(TimingReview? review)=>review is {Confirmed:true} &&
        review.Baseline.Outcome==Baseline && review.Selected.Outcome==Improved;
}

public sealed class TimingMemory
{
    public const int Limit=64, Batch=12;
    public int Version {get;init;}=1;
    public required string Scope {get;init;}
    public int Round {get;set;}
    public List<TimingProposal> Proposals {get;init;}=[];
    public TimingAttempt? Pending {get;set;}
    public TimingImprovement? Best {get;set;}

    public void Remember(string prefix,TimingEdit edit)
    {
        if(string.IsNullOrWhiteSpace(prefix) || edit.Step<0 || string.IsNullOrWhiteSpace(edit.Source) ||
           edit.Plan.Length is 0 or >InputMacro.MaxSegments)
            throw new ArgumentException("Expected a scoped timing proposal.");
        Proposals.RemoveAll(p=>p.Prefix==prefix && p.Edit.Step==edit.Step &&
            p.Edit.Source==edit.Source && Equal(p.Edit.Plan,edit.Plan));
        Proposals.Add(new(prefix,edit with {Plan=TransitionPlans.Copy(edit.Plan)}));
        if(Proposals.Count>Limit) Proposals.RemoveRange(0,Proposals.Count-Limit);
    }

    static bool Equal(InputSegment[] a,InputSegment[] b)=>a.Length==b.Length &&
        a.Zip(b).All(pair=>pair.First.Fields==pair.Second.Fields && pair.First.X==pair.Second.X &&
            pair.First.Y==pair.Second.Y && DemonstrationPolicy.Same(pair.First,pair.Second));

    // Move matching proposals into the durable review before retiring them
    // from the queue. An identical picture alone need not imply the same state.
    public TimingAttempt Begin(string source,DemonstrationStep[] recording,Func<int,string> prefix)
    {
        if(recording.Length==0) throw new ArgumentException("Missing practice recording.");
        List<TimingEdit> edits=[];
        Dictionary<int,string> keys=[];
        for(int i=Proposals.Count-1;i>=0 && edits.Count<Batch;i--)
        {
            var p=Proposals[i];
            int index=p.Edit.Step;
            if((uint)index>=recording.Length ||
               p.Edit.Source!=(index==0 ? source : recording[index-1].Outcome)) continue;
            if(!keys.TryGetValue(index,out string? key)) keys[index]=key=prefix(index);
            if(p.Prefix!=key) continue;
            edits.Add(p.Edit);
            Proposals.RemoveAt(i);
        }
        Pending=new(Guid.NewGuid(),Round,recording,edits.ToArray());
        Round=(Round+1)%1000000;
        return Pending;
    }

    // Only the owner of the current review can finish it. A weaker result
    // on an identical baseline must never displace a confirmed improvement.
    public bool Complete(Guid id,TimingReview? review)
    {
        if(Pending is not {} attempt || attempt.Id!=id) return false;
        Pending=null;
        if(review is not {Confirmed:true,Accepted.Length:>0} ||
           review.Baseline.Outcome is not {} original || review.Selected.Outcome is not {} candidate ||
           original.Fields!=candidate.Fields || !Beats(candidate,original)) return true;
        if(Best is {} best && best.Baseline==original && !Beats(candidate,best.Improved)) return true;
        Best=new(attempt with {Edits=review.Accepted},original,candidate);
        return true;
    }

    static bool Beats(TimingOutcome a,TimingOutcome b)=>a.Milestones>b.Milestones ||
        (a.Milestones==b.Milestones && a.Progress>b.Progress);
}
