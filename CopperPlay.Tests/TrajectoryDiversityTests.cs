namespace CopperPlay.Tests;
public sealed class TrajectoryDiversityTests
{
    private static string Key(int n)=>GameMemoryScope.Fingerprint("trajectory",BitConverter.GetBytes(n));
    private static PlanningBoundary Start=>new(Key(0),0,100,Key(1));
    private static GoalHierarchy Plan=>GoalHierarchy.Start(Key(0),"Complete game","Final completion screen")
        .Revise(new("Reach ledge","Standing on ledge with control intact","Approach","At lower ledge"),0);
    private static StrategicTrial Trial(int id,bool milestone=false,int progress=0)=>new(id,1,Start,96,Key(id+2),StrategicRisk.Safe,milestone,progress,"Endpoint observation");
    [Fact]
    public void VerificationUsesOnlyTheMilestoneAndRecordsTheDisagreement()
    {
        var p=Plan;var criterion=p.VerificationCriterion();
        var serialized=System.Text.Json.JsonSerializer.Serialize(criterion);
        Assert.DoesNotContain("Final completion",serialized);
        Assert.DoesNotContain("At lower ledge",serialized);
        Assert.Contains("Standing on ledge",serialized);
        var t=Trial(0,true,2);var actual=Start with {Fields=196,State=t.EndState};
        var rejected=p.CommitVerified(t,actual,new(criterion,actual,MilestoneStatus.Rejected,"Not standing yet"));
        Assert.Equal(0,rejected.Completed);Assert.Contains(rejected.History!,s=>s.Contains("Not standing yet"));
        var confirmed=p.CommitVerified(t,actual,new(criterion,actual,MilestoneStatus.Confirmed,"Stable standing"));
        Assert.Equal(1,confirmed.Completed);
        Assert.Throws<InvalidDataException>(()=>p.CommitVerified(t,actual,new(criterion with {Revision=2},actual,MilestoneStatus.Confirmed,"Stale")));
    }
    [Fact]
    public void DelayedNeutralLossDoesNotWinAgainstAConfirmedSurvivor()
    {
        var high=new NeutralContinuationEvidence(StrategicRisk.Safe,StrategicRisk.Loss,true,false,"Later hit")
            .Assess(Trial(0,true,2));
        var low=new NeutralContinuationEvidence(StrategicRisk.Safe,StrategicRisk.Safe,false,false,"Stable lower route")
            .Assess(Trial(1,false,-1));
        Assert.Equal(StrategicRisk.Unknown,high.Risk);
        Assert.False(high.Milestone);
        Assert.Equal(low,StrategicPlanning.Select(Plan,Start,[high,low],true));
        Assert.Equal(96,high.Fields);
        Assert.Equal(Trial(0).EndState,high.EndState);
    }
    [Fact]
    public void StableCriterionRequiresBothContinuationSamplesAndImmediateSurvival()
    {
        var immediate=Trial(0,true,2);
        Assert.True(new NeutralContinuationEvidence(StrategicRisk.Safe,StrategicRisk.Safe,true,true,"Stable").Assess(immediate).Milestone);
        Assert.False(new NeutralContinuationEvidence(StrategicRisk.Safe,StrategicRisk.Safe,true,false,"Transient").Assess(immediate).Milestone);
        Assert.Equal(StrategicRisk.Unknown,new NeutralContinuationEvidence(StrategicRisk.Unknown,StrategicRisk.Safe,true,true,"Unclear").Assess(immediate).Risk);
        var dead=immediate with{Risk=StrategicRisk.Loss,Milestone=false};
        Assert.Equal(StrategicRisk.Loss,new NeutralContinuationEvidence(StrategicRisk.Safe,StrategicRisk.Safe,true,true,"Respawn").Assess(dead).Risk);
    }
    [Fact]
    public void VisualGroupsDoNotEraseCandidateIdentityOrConfuseDifferentTemporalPaths()
    {
        var a=new ObservedTrajectory(0,Key(20),[Key(4),Key(5),Key(6),Key(7)],false);
        var b=a with{Id=1,EndState=Key(21),Neutral=true};
        var c=a with{Id=2,Samples=[Key(9),Key(5),Key(6),Key(7)]};
        var groups=TrajectoryDiversity.Group([a,b,c]);
        Assert.Equal(2,groups.Length);
        Assert.Equal(1,groups[0].Representative);
        Assert.Equal(new[]{0,1},groups[0].Members);
        Assert.Equal(new[]{2},groups[1].Members);
    }
}
