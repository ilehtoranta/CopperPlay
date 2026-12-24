namespace CopperPlay;

public sealed record CrossingFrame(int Field,string[] Lines,string? Digest=null);
public sealed record CrossingReplay(DemonstrationStep[] Steps,CrossingFrame[] Frames);
public sealed record CheckpointCrossing(int BoundaryFields,int FirstSeen,int Confirmed,int Cleared);
public sealed record LearnedCrossing(CheckpointCrossing Crossing,DemonstrationStep[] Steps);

public static class CrossingLearning
{
    // Match whole announcements. Menu commands, fragments and a persistent
    // label at the original boundary are not evidence of a new crossing.
    static bool Announcement(string line)=>string.Join(' ',line.ToUpperInvariant()
        .Split(' ',StringSplitOptions.RemoveEmptyEntries)).TrimEnd('!','.') is
        "CHECKPOINT" or "CHECKPOINT REACHED" or "CHECKPOINT PASSED" or "CHECKPOINT CLEARED";

    public static CheckpointCrossing? Detect(CrossingFrame[] frames,int boundary)
    {
        if(boundary<=0 || frames.Length<8 || frames[0].Field<0 ||
           frames.Zip(frames.Skip(1)).Any(p=>p.First.Field>=p.Second.Field)) return null;
        int start=Array.FindIndex(frames,f=>f.Field==boundary);
        if(start<2 || frames.Skip(start-2).Take(3).Any(f=>f.Lines.Any(Announcement))) return null;
        int first=-1,confirmed=-1,clear=0;
        for(int i=start+1;i<frames.Length;i++)
        {
            if(frames[i].Lines.Any(Announcement))
            {
                if(first<0 || confirmed<0 && i-first>4) first=i;
                else if(confirmed<0) confirmed=i;
                clear=0;
            }
            else if(confirmed>=0 && ++clear>=4)
                return new(boundary,frames[first].Field,frames[confirmed].Field,frames[i].Field);
        }
        return null;
    }

    // Only consider a continuous path supported at both extension horizons.
    // Ask the adapter to start from the same private state on each call.
    public static LearnedCrossing? Learn(ExtendedResult result,int boundary,
        Func<InputSegment[],CrossingReplay> replay,CancellationToken cancel=default)
    {
        LearnedCrossing? best=null;
        foreach(var plan in Candidates())
        {
            if(plan.Length is <4 or >PartialProgress.Samples ||
               plan.Any(a=>a.Fields is <1 or >InputMacro.MaxDuration || !DemonstrationPolicy.Movable(a)) ||
               plan.Sum(a=>a.Fields)<=boundary) continue;
            cancel.ThrowIfCancellationRequested();
            var a=replay(plan);
            var crossing=Detect(a.Frames,boundary);
            if(crossing==null || crossing.Cleared>plan.Sum(s=>s.Fields) ||
               best!=null && best.Crossing.Confirmed<=crossing.Confirmed || !Matches(a,plan)) continue;
            cancel.ThrowIfCancellationRequested();
            var b=replay(plan);
            if(!Matches(b,plan) || Detect(b.Frames,boundary)!=crossing ||
               !a.Steps.Select(s=>s.Outcome).SequenceEqual(b.Steps.Select(s=>s.Outcome))) continue;
            // Keep the banner visible on recall. The rest of both replays
            // proves clearance and survival but is not part of this skill.
            var digest=a.Frames.Single(f=>f.Field==crossing.Confirmed).Digest;
            if(string.IsNullOrWhiteSpace(digest) ||
               digest!=b.Frames.Single(f=>f.Field==crossing.Confirmed).Digest) continue;
            int end=0,count=0;
            while(end<crossing.Confirmed) end+=plan[count++].Fields;
            var steps=a.Steps[..count];
            var last=steps[^1].Input;
            if(end==crossing.Confirmed && steps[^1].Outcome!=digest) continue;
            steps[^1]=new(last with {Fields=last.Fields-(end-crossing.Confirmed)},digest);
            best=new(crossing,steps);
        }
        return best;

        static bool Matches(CrossingReplay r,InputSegment[] p)=>r.Steps.Length==p.Length &&
            r.Steps.Zip(p).All(x=>!string.IsNullOrWhiteSpace(x.First.Outcome) &&
                x.First.Input.Fields==x.Second.Fields && x.First.Input.X==x.Second.X &&
                x.First.Input.Y==x.Second.Y && x.First.Input.Held.SequenceEqual(x.Second.Held));

        IEnumerable<InputSegment[]> Candidates()
        {
            if(result.SurvivingReference is {} reference && result.ReferenceEvidence.Length==2 &&
               result.ReferenceEvidence.All(e=>e.Active)) yield return reference;
            foreach(var trial in result.Trials)
                if(trial.Evidence?.Active==true && trial.Parent is int i && i>=0 && i<result.Trials.Length &&
                   result.Trials[i].Evidence?.Active==true && result.Trials[i].ExtraFields<trial.ExtraFields &&
                   trial.Plan.Take(result.Trials[i].Plan.Length).Zip(result.Trials[i].Plan).All(p=>
                       p.First.Fields==p.Second.Fields && DemonstrationPolicy.Same(p.First,p.Second)) &&
                   trial.Plan.Length>result.Trials[i].Plan.Length) yield return trial.Plan;
        }
    }
}
