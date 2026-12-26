namespace CopperPlay.Tests;

public sealed partial class ResponseStateTests
{
    static EncounterSample[] Movement(Func<int,double> along,Func<int,double> across,bool? lower)
    {
        var path=Trace(0,lower);
        var times=Marks;
        for(int i=0;i<times.Length;i++)
            path[i]=path[i] with {Scene=[along(times[i]),across(times[i])]};
        return path;
    }

    [Fact]
    public void PairedMotionIgnoresChangesUnrelatedToTheReferenceDifference()
    {
        var times=Marks;
        double Axis(int t)=>(t-times[0])/32d;
        var study=Saved(true).BeginContrastTransfer(Target(),times,
            Movement(_=>0,_=>0,true),Movement(Axis,_=>0,false))!;
        InputSegment[] plan=[A with {Fields=9},B];
        var quiet=Movement(t=>.25*Axis(t),_=>0,null);
        var noisy=Movement(t=>.25*Axis(t),t=>t==times[0] ? 0 : Math.Sin(t),null);
        var expected=Assert.Single(study.Project(plan,times,quiet));
        Assert.Equal(.25,expected.Direct.MotionSimilarity,10);
        Assert.Equal(expected,Assert.Single(study.Project(plan,times,noisy)));
        Assert.Equal(study.LocalAverage(plan,times,quiet),study.LocalAverage(plan,times,noisy));
    }

    [Fact]
    public void ExtrapolatedMotionIsNotAnExactVisualMatch()
    {
        var times=Marks;
        var study=Saved(true).BeginContrastTransfer(Target(),times,Trace(0,true),Trace(1,false))!;
        InputSegment[] plan=[B,A];
        var match=Assert.Single(study.Project(plan,times,Trace(0,null)));
        Assert.Equal(0,match.Alternatives);
        var beyond=Trace(-.1,false);
        var projection=Assert.Single(study.Project(plan,times,beyond));
        Assert.Equal(match.Direct.MotionSimilarity,projection.Direct.MotionSimilarity);
        Assert.True(projection.Alternatives>0);
        var average=study.LocalAverage(plan,times,beyond)!.Value;
        Assert.Equal(average.HigherFraction,projection.HigherFraction);
        Assert.Equal(average.Lower,study.PredictLower(plan,times,beyond));
        Assert.Equal(average.Lower,study.Observe(plan,times,beyond).PredictedLower);
    }

    [Fact]
    public void RecentChangeCanDistinguishPathsWithTheSameEndpoints()
    {
        var times=Marks;
        int start=times[0];
        double Axis(int t)=>(t-start)/32d;
        var study=Saved(true).BeginContrastTransfer(Target(),times,
            Movement(_=>0,_=>0,true),Movement(Axis,_=>0,false))!;
        var early=Movement(t=>Math.Min(11,t-start)/32d,_=>0,null);
        var late=Movement(t=>Math.Max(0,t-start-11)/32d,_=>0,null);
        InputSegment[] plan=[B,A];
        double Read(EncounterSample[] path)=>Assert.Single(study.Project(plan,times,path)).Direct.MotionSimilarity;
        Assert.True(Read(early)<.5);
        Assert.True(Read(late)>.5);
        Assert.Equal(1,Read(early)+Read(late),10);
    }

    [Fact]
    public void AMeasuredReversalCanSupportNewTimingButCannotForceAVerdict()
    {
        var study=Paired();
        var times=Marks;
        var blind=Trace(0,null);
        study.Observe([A with {Fields=9},B with {Fields=9},Idle(6)],times,Trace(0,true));
        study.Observe([B with {Fields=9},A with {Fields=9},Idle(6)],times,Trace(0,false));
        study.Observe([A,B],times,Trace(0,false));
        InputSegment[] next=[A with {Fields=20},B];
        Assert.Null(study.PredictLower(next,times,blind));
        Assert.Equal("unknown",study.Observe([B,A],times,blind).Status);
        Assert.Null(study.PredictLower(next,times,blind));
        study.Observe([B,A],times,Trace(0,false));
        Assert.False(study.PredictLower(next,times,blind));
        Assert.Null(study.PredictLower([A with {Fields=11},B with {Fields=11},Idle(2)],times,blind));
        Assert.Null(study.PredictLower([A with {Fields=20},Idle(4)],times,blind));
        var measured=study.Observe(next,times,Trace(0,false));
        Assert.True(measured.Timing is {SwitchModels:>0});
        Assert.Equal(measured.ActualLower,measured.PredictedLower);
    }
}
