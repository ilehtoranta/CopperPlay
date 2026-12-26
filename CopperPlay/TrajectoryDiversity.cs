namespace CopperPlay;

// The independent verifier sees only the active subgoal. Root objective and
// its final completion criterion are deliberately absent.
public sealed record MilestoneCriterion(int Revision,string Milestone,string AcceptanceCriterion);
public enum MilestoneStatus { Uncertain, Rejected, Confirmed }
public sealed record MilestoneVerdict(MilestoneCriterion Criterion,PlanningBoundary Actual,
    MilestoneStatus Status,string Observation);

/// <summary>Evidence from a separate neutral continuation, not a committed
/// action. A confirmed loss during the action excludes it. A later loss under
/// neutral controls is a hazard, not proof that the action itself is fatal.
/// Missing survival evidence never becomes a safe rating.</summary>
public sealed record NeutralContinuationEvidence(StrategicRisk MidRisk,StrategicRisk EndRisk,
    bool CriterionAtMid,bool CriterionAtEnd,string Observation)
{
    public StrategicTrial Assess(StrategicTrial immediate)
    {
        if(immediate==null||!immediate.Valid()||!Enum.IsDefined(MidRisk)||!Enum.IsDefined(EndRisk)||
            !SequenceGoal.ValidText(Observation,300))
            throw new InvalidDataException("Invalid continuation evidence.");
        bool stable=MidRisk==StrategicRisk.Safe&&EndRisk==StrategicRisk.Safe;
        var risk=immediate.Risk==StrategicRisk.Loss?StrategicRisk.Loss:
            immediate.Risk==StrategicRisk.Safe&&stable?StrategicRisk.Safe:StrategicRisk.Unknown;
        bool milestone=immediate.Milestone&&risk==StrategicRisk.Safe&&CriterionAtMid&&CriterionAtEnd;
        var evidence=immediate.Observation+" | Continuation: "+Observation;
        return immediate with {Risk=risk,Milestone=milestone,
            Progress=milestone?immediate.Progress:Math.Min(1,immediate.Progress),
            Observation=evidence[..Math.Min(300,evidence.Length)]};
    }

    public bool DelayedLoss=>MidRisk==StrategicRisk.Loss||EndRisk==StrategicRisk.Loss;
}

/// <summary>Group identical observed trajectories for review, not emulator
/// state equivalence. Preserve every candidate and full endpoint identity.
/// For identical visible outcomes, review once; favor neutral on an exact
/// observational tie. Different control actions may yield the same behavior.</summary>
public sealed record ObservedTrajectory(int Id,string EndState,string[] Samples,bool Neutral);
public sealed record TrajectoryGroup(int Representative,int[] Members);
public static class TrajectoryDiversity
{
    public static TrajectoryGroup[] Group(IReadOnlyList<ObservedTrajectory> candidates)
    {
        if(candidates==null||candidates.Count is <1 or >8||
            candidates.Any(c=>c==null||c.Id<0||!GameMemoryScope.Valid(c.EndState)||
                c.Samples is not {Length:>=2 and <=8}||c.Samples.Any(s=>!GameMemoryScope.Valid(s)))||
            candidates.Select(c=>c.Id).Distinct().Count()!=candidates.Count||
            candidates.Any(c=>c.Samples.Length!=candidates[0].Samples.Length))
            throw new InvalidDataException("Invalid observed trajectories.");
        return candidates.GroupBy(c=>string.Join("\0",c.Samples),StringComparer.Ordinal)
            .Select(g=>new TrajectoryGroup(g.OrderByDescending(c=>c.Neutral).ThenBy(c=>c.Id).First().Id,
                g.Select(c=>c.Id).Order().ToArray())).OrderBy(g=>g.Representative).ToArray();
    }
}
