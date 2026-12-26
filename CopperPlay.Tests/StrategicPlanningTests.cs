namespace CopperPlay.Tests;
public sealed class StrategicPlanningTests
{
    private static string Key(int n)=>GameMemoryScope.Fingerprint("strategic",BitConverter.GetBytes(n));
    private static PlanningBoundary Start=>new(Key(0),0,100,Key(1));
    private static GoalHierarchy Plan=>GoalHierarchy.Start(Key(0),"Complete the objective","Visible completion")
        .Revise(new("Reach the next safe landmark","At landmark with control intact","Approach via a stable path"),0);
    private static StrategicTrial Trial(int id,StrategicRisk risk,bool milestone,int progress)=>new(id,1,Start,48,Key(id+2),risk,milestone,progress,"Compared visible outcome");
    [Fact]
    public void DurableMilestoneAndSafetyOverrideImmediateProgress()
    {
        var safe=Trial(0,StrategicRisk.Safe,true,0);
        var attractive=Trial(1,StrategicRisk.Safe,false,2);
        var loss=Trial(2,StrategicRisk.Loss,false,2);
        Assert.Equal(safe,StrategicPlanning.Select(Plan,Start,[attractive,loss,safe]));
        Assert.Null(StrategicPlanning.Select(Plan,Start,[loss,Trial(3,StrategicRisk.Unknown,false,2)]));
    }
    [Fact]
    public void SpeculationCannotCommitAStaleStateOrClaimAnUnverifiedMilestone()
    {
        var p=Plan;var t=Trial(0,StrategicRisk.Safe,true,1);
        Assert.Throws<InvalidDataException>(()=>p.Commit(t,Start with {Fields=148,State=Key(99)},true));
        var actual=Start with {Fields=148,State=t.EndState};
        var notProven=p.Commit(t,actual,false);
        Assert.Equal(0,notProven.Completed);Assert.False(notProven.ReviewRequired);
        Assert.Throws<InvalidDataException>(()=>notProven.Commit(t,actual,false));
        var proven=p.Commit(t,actual,true);
        Assert.Equal(1,proven.Completed);Assert.True(proven.ReviewRequired);
        Assert.Equal(p.Objective,proven.Revise(new("Next landmark","Visible arrival","Explore a new approach"),p.Revision).Objective);
    }
    [Fact]
    public void StrategyPersistsThroughSerializationAndReplansAfterThreeStalls()
    {
        var p=Plan;var t=Trial(0,StrategicRisk.Safe,false,0);
        for(int i=0;i<3;i++)
        {
            var nextStart=Start with {Fields=Start.Fields+i*48,State=i==0?Start.State:t.EndState};
            t=t with {Start=nextStart};var actual=nextStart with {Fields=nextStart.Fields+48,State=t.EndState};
            p=p.Commit(t,actual,false);
            p=System.Text.Json.JsonSerializer.Deserialize<GoalHierarchy>(System.Text.Json.JsonSerializer.Serialize(p))!;
        }
        Assert.Equal(3,p.Attempts);Assert.True(p.ReviewRequired);Assert.Equal("Reach the next safe landmark",p.Strategy!.Milestone);
        Assert.Throws<InvalidDataException>(()=>p.Revise(new("New","Evidence","Intent"),0));
    }
    [Fact]
    public void ComparisonRejectsDifferentHorizonAndUnrelatedRevision()
    {
        var t=Trial(0,StrategicRisk.Safe,false,1);
        Assert.Throws<InvalidDataException>(()=>StrategicPlanning.Select(Plan,Start,[t,t with {Id=2,Fields=49}]));
        Assert.Throws<InvalidDataException>(()=>StrategicPlanning.Select(Plan,Start,[t with {Revision=2}]));
    }
    [Fact]
    public void NoveltyBreaksTiesButDoesNotOverrideSafetyOrProgress()
    {
        var repeat=Trial(0,StrategicRisk.Safe,false,1);
        var novel=Trial(1,StrategicRisk.Safe,false,1);
        var dangerous=Trial(2,StrategicRisk.Loss,false,2);
        var better=Trial(3,StrategicRisk.Safe,true,2);
        var novelty=new Dictionary<int,double>{{0,0},{1,.8},{2,1}};
        Assert.Equal(novel,StrategicPlanning.Select(Plan,Start,[repeat,novel,dangerous],novelty:novelty));
        novelty.Add(3,0);
        Assert.Equal(better,StrategicPlanning.Select(Plan,Start,[repeat,novel,dangerous,better],novelty:novelty));
    }}
