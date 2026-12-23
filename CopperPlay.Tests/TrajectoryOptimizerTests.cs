namespace CopperPlay.Tests;

public sealed class TrajectoryOptimizerTests
{
    private static InputSegment Hold(string name,int fields=20)=>new([name],fields,0,0);
    private static TrajectoryControl Memory()
    {
        var model=new TrajectoryControl();
        model.Learn("a",true,[new([0,0],Hold("a"),[.08])]);
        model.Learn("b",false,[new([0,0],Hold("b"),[0])]);
        return model;
    }

    [Fact]
    public void DelayedGainAndSwitchTimingBeatGreedyHold()
    {
        int calls=0;
        double[][] Simulate(InputSegment[] plan,int[] times)
        {
            calls++;
            Assert.Equal(new[]{20,40,60},times);
            Assert.Equal(60,plan.Sum(p=>p.Fields));
            if(plan[0].Held[0]=="b") return [[.08],[0],[0]];
            if(plan.Length==1) return [[0],[0],[0]];
            return [[0],[.08],[plan[0].Fields==10 ? .08 : .04]];
        }
        var result=TrajectoryOptimizer.Search(Memory(),[Hold("b")],[Hold("a"),Hold("a")],null,100,Simulate)!;
        Assert.True(result.Improved);
        Assert.Equal(10,result.Plan[0].Fields);
        Assert.Equal("a",result.Plan[0].Held.Single());
        Assert.Equal("b",result.Plan[1].Held.Single());
        Assert.InRange(calls,3,TrajectoryOptimizer.Limit);
        Assert.Equal(calls,result.Trials);
    }

    [Fact]
    public void LongWinnerIsReconsideredAtFirstObservation()
    {
        var result=TrajectoryOptimizer.Search(Memory(),[Hold("b")],[Hold("a")],null,100,
            (plan,_)=>plan.Length==1 && plan[0].Held[0]=="a" ? [[.08],[.08],[.08]] : [[0],[0],[0]])!;
        var (first,tail)=result.Split();
        Assert.Equal(20,first.Fields);
        Assert.Equal(40,Assert.Single(tail!).Fields);
    }

    [Fact]
    public void RechecksTailAndKeepsProposalOnTie()
    {
        bool sawTail=false;
        var result=TrajectoryOptimizer.Search(Memory(),[Hold("b")],[],[Hold("a")],25,(plan,_)=>
        {
            sawTail|=plan[0].Held[0]=="a";
            Assert.Equal(25,plan.Sum(p=>p.Fields));
            return [[0],[0],[0]];
        })!;
        Assert.True(sawTail);
        Assert.False(result.Improved);
        Assert.Equal("b",result.Plan[0].Held.Single());
    }

    [Fact]
    public void SkipsUntrainedAndRelativeMotionAndHonoursCancellation()
    {
        double[][] Fail(InputSegment[] _,int[] times)=>throw new InvalidOperationException();
        Assert.Null(TrajectoryOptimizer.Search(new(),[Hold("a")],[Hold("b")],null,50,Fail));
        Assert.Null(TrajectoryOptimizer.Search(Memory(),[Hold("a") with {X=1}],[Hold("b")],null,50,Fail));
        Assert.Throws<OperationCanceledException>(()=>
            TrajectoryOptimizer.Search(Memory(),[Hold("a")],[Hold("b")],null,50,Fail,new(true)));
    }
}
