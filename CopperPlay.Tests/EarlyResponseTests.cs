namespace CopperPlay.Tests;

public sealed class EarlyResponseTests
{
    private static InputSegment Hold(string input)=>new([input],30,0,0);
    private static ResponseTrial Trial(string id,double x,double early=.8)=>
        new(id,[x,0,0],Hold("a"),Hold("b"),.1,early,.2);

    [Fact]
    public void TransferRequiresCorroborationAndRespectsCloserContradiction()
    {
        var memory=new ResponseMemory();
        Assert.True(memory.Learn(Trial("1",.01)));
        Assert.False(memory.Learn(Trial("1",.01)));
        Assert.False(memory.Recall([0,0,0],Hold("a"))!.Act);
        memory.Learn(Trial("2",.02));
        var advice=memory.Recall([0,0,0],Hold("a"))!;
        Assert.True(advice.Act);
        Assert.Equal("b",ResponseMemory.Select(Hold("a"),[Hold("a")],[],advice)!.Held.Single());
        Assert.Null(ResponseMemory.Select(Hold("a"),[Hold("a"),Hold("c")],[],advice));
        Assert.Null(ResponseMemory.Select(Hold("a"),[Hold("a") with {X=1}],[],advice));
        Assert.Null(ResponseMemory.Select(Hold("a"),[Hold("a")],[Trial("3",0,.1)],advice));
        Assert.Null(memory.Recall([0,0,0],Hold("c")));
        Assert.Null(memory.Recall([1,0,0],Hold("a")));
        memory.Learn(Trial("3",0,.1));
        Assert.False(memory.Recall([0,0,0],Hold("a"))!.Act);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void SameShiftRequiresEarlyActionOnlyWhenWaitingCostsValue(bool urgent)
    {
        var model=new TrajectoryControl();
        model.Learn("success",true,[new([0,0],Hold("b"),[.08])]);
        model.Learn("failure",false,[new([0,0],Hold("a"),[0])]);
        int calls=0;
        var result=TrajectoryOptimizer.CompareTiming(model,"test",[0,0,0],Hold("a"),[Hold("a"),Hold("b")],
            (plan,times)=>
            {
                calls++;
                Assert.Equal(new[]{90,120},times);
                Assert.Equal(120,plan.Sum(p=>p.Fields));
                bool timely=plan[0].Held.Single()=="b";
                return !urgent || timely ? [[.08],[.08]] : [[0],[0]];
            });
        Assert.Equal(3,calls);
        Assert.Equal(urgent,Assert.Single(result).Advantage>.025);
        Assert.Equal(urgent,ResponseMemory.Select(Hold("a"),[Hold("a")],result,null)!=null);
    }

    [Fact]
    public void DelayedResponseAsGoodAsEarlyDoesNotTrigger()
    {
        var trial=Trial("x",0) with {Delayed=.8};
        Assert.Null(ResponseMemory.Select(Hold("a"),[Hold("a")],[trial],null));
    }
}
