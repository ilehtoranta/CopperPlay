namespace CopperPlay.Tests;

public sealed class MotionModelTests
{
    private static InputSegment Hold(string name,int fields=15)=>new([name],fields,0,0);
    private static PaceRun Example(string id,int sign,bool useButton)
    {
        // The last two pictures and next input are identical across cases.
        // Earlier motion or a recently released button determines the result.
        string key=useButton && sign>0 ? "alt" : "base";
        double from=useButton ? 0 : -.12*sign;
        return new(id,"scope",[
            new(0,[from],Hold(key)),new(15,[0],Hold("base")),
            new(30,[0],Hold("probe")),new(45,[.1*sign],Hold("end")),
            new(60,[.1*sign],Hold("end"))]);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void LearnsHiddenHistoryFromMatchingPictures(bool useButton)
    {
        var runs=Enumerable.Range(0,12).Select(i=>Example(i.ToString(),i%2==0?1:-1,useButton)).ToArray();
        var model=new MotionModel(runs,1);
        var a=MotionTrace.Before(runs[0].Anchors,2);
        var b=MotionTrace.Before(runs[1].Anchors,2);
        Assert.True(model.Predict([0],a,Hold("probe"))![0]>0);
        Assert.True(model.Predict([0],b,Hold("probe"))![0]<0);
        Assert.True(model.Difference([0],a,b,Hold("probe"))>.01);
        Assert.Equal(0,new MotionModel(runs,1,false).Difference([0],a,b,Hold("probe")));
        Assert.Null(model.Predict([0],a,Hold("unknown")));
        Assert.Null(model.Predict([0],a,Hold("probe") with {X=1}));
        Assert.Null(model.Predict([0],new MotionTrace(1),Hold("probe")));
    }

    [Fact]
    public void MissingIntervalsResetStateAndFuturePicturesCannotLeak()
    {
        var run=Example("a",1,false);
        var model=new MotionModel(Enumerable.Range(0,12).Select(i=>Example(i.ToString(),i%2==0?1:-1,false)),1);
        var before=MotionTrace.Before(run.Anchors,2);
        run.Anchors[3]=run.Anchors[3] with {Picture=[-.9]};
        Assert.Equal(0,model.Difference([0],before,MotionTrace.Before(run.Anchors,2),Hold("probe")));
        run.Anchors[1]=run.Anchors[1] with {Input=Hold("base",3)};
        Assert.Equal(0,MotionTrace.Before(run.Anchors,2).Fields);
        Assert.Null(new MotionModel([run],1).Predict([0],before,Hold("probe")));
    }

    [Fact]
    public void RebuildingTraceMatchesIncrementalUpdates()
    {
        var runs=Enumerable.Range(0,12).Select(i=>Example(i.ToString(),i%2==0?1:-1,true)).ToArray();
        var model=new MotionModel(runs,1);
        ControlTransition[] history=[new([0,0],Hold("alt"),[0]),new([0,0],Hold("base"),[0])];
        var trace=MotionTrace.From(history,1);
        Assert.Equal(30,trace.Fields);
        Assert.Equal(0,model.Difference([0],MotionTrace.Before(runs[0].Anchors,2),trace,Hold("probe")));
        var predictor=new TrajectoryControl();
        predictor.Learn("test",true,[new([0,0],Hold("probe"),[.1])]);
        Assert.True(Assert.Single(predictor.Predict([0,0],model,trace)).MotionAdjusted);
    }
}
