namespace CopperPlay;

public sealed record PracticeAttempt(int Fields,string Outcome,InputSegment[] LastInputs);
public sealed record CheckpointSkill(string Prerequisite,int Boundary,PracticeAttempt[] Attempts)
{
    public CheckpointSkill Retry(DemonstrationStep[] section)
    {
        if(section.Length==0) throw new InvalidOperationException("No section to retry.");
        var attempt=new PracticeAttempt(section.Sum(s=>s.Input.Fields),section[^1].Outcome,
            section.TakeLast(4).Select(s=>s.Input).ToArray());
        return this with {Attempts=[..Attempts.TakeLast(3),attempt]};
    }

    public PerformanceMemory Extend(PerformanceMemory parent,string origin,string objective,
        DemonstrationStep[] path,string evidence)
    {
        if(!parent.ValidChain() || Boundary<=0 || Boundary!=parent.Steps.Length || path.Length<=Boundary ||
            string.IsNullOrWhiteSpace(objective) || objective==Prerequisite ||
            string.IsNullOrWhiteSpace(evidence) || !parent.Matches(origin,Prerequisite,path[..Boundary]))
            throw new InvalidOperationException("Unverified or empty continuation.");
        var result=new PerformanceMemory(origin,objective,evidence,[..parent.Steps,..path[Boundary..]],
            [..parent.Earlier??[],parent.Final()]);
        if(!result.ValidChain()) throw new InvalidOperationException("Checkpoint objective already verified.");
        return result;
    }
}