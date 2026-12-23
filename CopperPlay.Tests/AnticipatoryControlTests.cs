namespace CopperPlay.Tests;

public sealed class AnticipatoryControlTests
{
    private static InputSegment Hold(string name,int fields=30)=>new([name],fields,0,0);
    private static ControlTransition[] Trace(string key,params double[] points)=>
        points.Zip(points.Skip(1),(a,b)=>new ControlTransition([a,0],Hold(key),[b])).ToArray();

    [Fact]
    public void SameCurrentPictureDifferentApproachPredictsDifferentFuture()
    {
        var memory=new TrajectoryControl();
        for(int i=0;i<2;i++)
        {
            memory.Learn("change"+i,i==0,Trace("x",-.2,-.1,0,0,.2,.2,.2));
            memory.Learn("stable"+i,false,Trace("y",.2,.1,0,0,0,0,0));
        }
        var learner=new AnticipatoryControl(memory);
        var warning=learner.Predict(Trace("unknown",-.2,-.1,0))!;
        Assert.True(warning.Warn);
        Assert.Equal(2,warning.Sources);
        Assert.Equal(1,warning.FailedExamples);
        Assert.Equal("x",warning.SuccessfulExample!.Held.Single());
        Assert.False(learner.Predict(Trace("unknown",.2,.1,0))!.Warn);
        Assert.Null(learner.Predict(Trace("x",-.1,0)));
        Assert.Null(learner.Predict(Trace("x",.8,.9,1)));
        Assert.False(learner.ObservedShift(Trace("x",-.2,-.1,0,0,.2,0,0),2));
        Assert.Null(learner.ObservedShift(Trace("x",-.2,-.1,0,0,.2),2));
    }

    [Fact]
    public void OneRunCannotCorroborateItself()
    {
        var memory=new TrajectoryControl();
        memory.Learn("only",true,Trace("x",0,0,0,0,0,0,0,0,0,0));
        Assert.Null(new AnticipatoryControl(memory).Predict(Trace("x",0,0,0)));
    }

    [Fact]
    public void WarningExtendsPrivateHorizonAndBoundsLiveFeedback()
    {
        var warning=new ChangeForecast(.9,3,60,Hold("x"),1);
        var memory=new TrajectoryControl();
        memory.Learn("win",true,Trace("x",0,.1));
        memory.Learn("loss",false,Trace("y",0,0));
        var result=TrajectoryOptimizer.Search(memory,[Hold("y",10)],[Hold("x")],null,200,
            (plan,times)=>
            {
                Assert.Equal(new[]{40,80,120},times);
                return plan[0].Held[0]=="x" ? [[0],[.1],[.1]] : [[0],[0],[0]];
            },forecast:warning)!;
        Assert.True(result.Improved);
        Assert.Equal(30,result.Split(warning.LeadFields/2).First.Fields);
        Assert.Equal(new[]{10,20},warning.Feedback([Hold("y",10),Hold("x",60)]).Select(p=>p.Fields));
        InputSegment[] pointer=[Hold("x",90) with {X=5}];
        Assert.Same(pointer,warning.Feedback(pointer));
    }
}
