namespace CopperPlay;

public enum StrategicRisk { Unknown, Safe, Loss }

internal static class SearchSafety
{
    internal static bool Eligible(StrategicRisk risk, bool exploreUnknown, bool completion) =>
        risk == StrategicRisk.Safe || (risk == StrategicRisk.Unknown && exploreUnknown && !completion);
}
public sealed record TacticalObjective(string Milestone,string AcceptanceCriterion,string Intention,string CurrentObservation="")
{
    internal bool Valid()=>SequenceGoal.ValidText(Milestone,300)&&SequenceGoal.ValidText(AcceptanceCriterion,300)&&SequenceGoal.ValidText(Intention,300)&&CurrentObservation!=null&&(CurrentObservation.Length==0||SequenceGoal.ValidText(CurrentObservation,300));
}

// Root objective is fixed by the user. Replan only after explicit review.
public sealed record GoalHierarchy(string Scope,string Objective,string Success,TacticalObjective? Strategy=null,
    int Revision=0,int Attempts=0,int Stagnant=0,int Completed=0,bool ReviewRequired=true,string[]? History=null,PlanningBoundary? Boundary=null)
{
    public static GoalHierarchy Start(string scope,string objective,string success)
    {
        if(!GameMemoryScope.Valid(scope)||!SequenceGoal.ValidText(objective,700)||!SequenceGoal.ValidText(success,300))
            throw new InvalidDataException("Invalid strategic objective.");
        return new(scope,objective,success,History:[]);
    }
    public bool Valid()=>GameMemoryScope.Valid(Scope)&&SequenceGoal.ValidText(Objective,700)&&
        SequenceGoal.ValidText(Success,300)&&(Strategy==null?ReviewRequired:Strategy.Valid())&&
        Revision>=0&&Attempts>=0&&Stagnant>=0&&Stagnant<=Attempts&&Completed>=0&&History is {Length:<=16}&&
        History.All(s=>SequenceGoal.ValidText(s,300))&&(Boundary==null||Boundary.Valid()&&Boundary.Scope==Scope);
    public GoalHierarchy Revise(TacticalObjective next,int expectedRevision)
    {
        if(!Valid()||!ReviewRequired||expectedRevision!=Revision||next==null||!next.Valid())
            throw new InvalidDataException("Missing, stale or premature strategy review.");
        return this with {Strategy=next,Revision=checked(Revision+1),Attempts=0,Stagnant=0,ReviewRequired=false};
    }
    public MilestoneCriterion VerificationCriterion()=>Valid()&&!ReviewRequired&&Strategy!=null ? new(Revision,Strategy.Milestone,Strategy.AcceptanceCriterion) : throw new InvalidDataException("No active milestone.");
    public GoalHierarchy Reconsider(PlanningBoundary current,string evidence)
    {
        if(!Valid()||current==null||!current.Valid()||current.Scope!=Scope||Boundary!=null&&Boundary!=current||!SequenceGoal.ValidText(evidence,300))
            throw new InvalidDataException("Invalid strategy reconsideration.");
        return this with {ReviewRequired=true,Boundary=current,History=History!.Append(evidence).TakeLast(16).ToArray()};
    }
    // Keep independently observed evidence and disagreements, not only a Boolean.
    public GoalHierarchy CommitVerified(StrategicTrial trial,PlanningBoundary actual,MilestoneVerdict verdict)
    {
        if(verdict==null||verdict.Criterion!=VerificationCriterion()||verdict.Actual!=actual||
            !SequenceGoal.ValidText(verdict.Observation,300)||!Enum.IsDefined(verdict.Status))
            throw new InvalidDataException("Stale or invalid milestone verdict.");
        var committed=Commit(trial,actual,verdict.Status==MilestoneStatus.Confirmed);
        return committed with {History=committed.History!.Append(("Milestone "+verdict.Status+": "+verdict.Observation)[..Math.Min(300,("Milestone "+verdict.Status+": "+verdict.Observation).Length)]).TakeLast(16).ToArray()};
    }
    // Only the actual committed trajectory contributes to learning. Independent
    // milestone verification is supplied by the host, not inferred from a score.
    public GoalHierarchy Commit(StrategicTrial trial,PlanningBoundary actual,bool independentMilestoneProof)
    {
        if(!Valid()||ReviewRequired||Strategy==null||trial==null||!trial.Valid()||actual==null||!actual.Valid()||
            trial.Revision!=Revision||trial.Start.Scope!=Scope||actual.Scope!=Scope||Boundary!=null&&trial.Start!=Boundary||
            actual.Revision!=trial.Start.Revision||actual.Fields!=trial.Start.Fields+trial.Fields||actual.State!=trial.EndState)
            throw new InvalidDataException("Speculative result does not match the live boundary.");
        if(independentMilestoneProof && (!trial.Milestone||trial.Risk!=StrategicRisk.Safe))
            throw new InvalidDataException("Inconsistent milestone evidence.");
        bool loss=trial.Risk==StrategicRisk.Loss;
        int stagnant=trial.Progress>0 && trial.Risk==StrategicRisk.Safe?0:checked(Stagnant+1);
        int attempts=checked(Attempts+1);
        return this with {Attempts=attempts,Stagnant=stagnant,Completed=checked(Completed+(independentMilestoneProof?1:0)),
            ReviewRequired=independentMilestoneProof||loss||stagnant>=3||attempts>=8,
            Boundary=actual,History=History!.Append(trial.Observation).TakeLast(16).ToArray()};
    }
}
public sealed record StrategicTrial(int Id,int Revision,PlanningBoundary Start,int Fields,string EndState,
    StrategicRisk Risk,bool Milestone,int Progress,string Observation)
{
    internal bool Valid()=>Id>=0&&Revision>0&&Start!=null&&Start.Valid()&&Fields is >0 and <=960&&
        Start.Fields<=int.MaxValue-Fields&&GameMemoryScope.Valid(EndState)&&Enum.IsDefined(Risk)&&
        Progress is >=-2 and <=2&&(!Milestone||Risk==StrategicRisk.Safe)&&SequenceGoal.ValidText(Observation,300);
}
public static class StrategicPlanning
{
    // Same starting snapshot and equal elapsed guest fields. Prefer a safe route
    // toward the explicit milestone; image differences alone cannot prove progress.
    public static StrategicTrial? Select(GoalHierarchy hierarchy,PlanningBoundary start,
        IReadOnlyList<StrategicTrial> trials,bool exploreUnknown=false,IReadOnlyDictionary<int,double>? novelty=null)
    {
        if(hierarchy==null||!hierarchy.Valid()||hierarchy.ReviewRequired||start==null||!start.Valid()||
            start.Scope!=hierarchy.Scope||hierarchy.Boundary!=null&&start!=hierarchy.Boundary||trials==null||trials.Count is <1 or >8||
            trials.Any(t=>t==null||!t.Valid()||t.Revision!=hierarchy.Revision||t.Start!=start||t.Fields!=trials[0].Fields)||
            trials.Select(t=>t.Id).Distinct().Count()!=trials.Count||novelty!=null&&novelty.Any(n=>!trials.Any(t=>t.Id==n.Key)||!double.IsFinite(n.Value)||n.Value<0||n.Value>1))
            throw new InvalidDataException("Invalid strategy comparison.");
        return trials.Where(t=>SearchSafety.Eligible(t.Risk, exploreUnknown, t.Milestone))
            .OrderBy(t=>t.Risk==StrategicRisk.Safe?0:1).ThenByDescending(t=>t.Milestone)
            .ThenByDescending(t=>t.Progress).ThenByDescending(t=>novelty?.GetValueOrDefault(t.Id)??0).ThenBy(t=>t.Id).FirstOrDefault();
    }
}
