namespace CopperPlay.Tests;

public sealed partial class ResponseStateTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void FreshPracticeFindsAnIsolatedSwitchWithoutRunningTheTarget(bool reverse)
    {
        var study=Paired();
        var first=reverse ? A : B;
        var second=reverse ? B : A;
        InputSegment[] Switch(int k)=>[first with {Fields=k},second with {Fields=24-k},Idle(3)];
        var target=Switch(14);
        var blind=Trace(0,null);
        var result=study.PracticeTransitions(target,Marks,blind,1,
            (plan,times)=>Trace(0,!reverse),[Switch(2)],3,(plan,times)=>
            {
                int held=plan[0].Fields;
                if(held==14)
                {
                    Assert.Equal(5,plan.Length);
                    Assert.Equal(first.Held,plan[0].Held);
                    Assert.Equal(second.Held,plan[1].Held);
                    Assert.Empty(plan[2].Held);
                    Assert.Equal(1,plan[2].Fields);
                    Assert.Equal(second.Held,plan[3].Held);
                    Assert.Equal(3,plan[4].Fields);
                    Assert.Equal(!reverse,study.PredictLower(target,Marks,blind));
                }
                bool overlap=held>=14 && study.Through-held>=10;
                return Trace(0,overlap ? reverse : !reverse);
            })!;
        Assert.Equal(3,result.FreshCount);
        Assert.Equal("supported",result.Stop);
        Assert.Equal(result.Window?.Lower,result.After);
        Assert.Equal(reverse,result.After);
        Assert.Equal(reverse,study.PredictLower(target,Marks,blind));
        Assert.Equal(!reverse,study.PredictLower(Switch(12),Marks,blind));
        Assert.Equal(!reverse,study.PredictLower(Switch(16),Marks,blind));
        var measured=study.Observe(target,Marks,Trace(0,reverse));
        Assert.Equal("measured",measured.Status);
        Assert.Equal(result.Window,measured.Window);
        Assert.Equal(result.After,measured.PredictedLower);
        Assert.True(measured.Window is {EarliestPossible:14,FirstSupported:14,LastSupported:14,
            LatestPossible:14,FitsElapsed:true,FitsHeld:false});
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void FollowThroughCanRequireActiveFieldsRatherThanElapsedTime(bool needsHold)
    {
        var study=Paired();
        InputSegment[] Switch(int k)=>[B with {Fields=k},A with {Fields=24-k},Idle(3)];
        study.Observe(Switch(9),Marks,Trace(0,true));
        study.Observe(Switch(10),Marks,Trace(0,false));
        study.Observe(Switch(13),Marks,Trace(0,false));
        study.Observe(Switch(14),Marks,Trace(0,true));
        InputSegment[] gap=[B with {Fields=13},A with {Fields=7},Idle(2),A with {Fields=2},Idle(3)];
        study.Observe(gap,Marks,Trace(0,needsHold));
        var trial=study.Observe(Switch(12),Marks,Trace(0,false));
        var window=Assert.IsType<SwitchWindow>(trial.Window);
        Assert.Equal(needsHold,window.FitsHeld);
        Assert.NotEqual(needsHold,window.FitsElapsed);
        Assert.Equal(10,window.FirstSupported);
        Assert.Equal(13,window.LastSupported);
        Assert.False(trial.PredictedLower);
    }

    [Fact]
    public void KnownWindowCanAnswerAnUnmeasuredSwitchWithoutSpendingMoreTrials()
    {
        var study=Paired();
        InputSegment[] Switch(int k)=>[B with {Fields=k},A with {Fields=24-k},Idle(3)];
        foreach(int k in new[]{8,9,13,14})
            study.Observe(Switch(k),Marks,Trace(0,k<9 || k>13));
        var result=study.PracticeTransitions(Switch(11),Marks,Trace(0,null),3,
            (plan,times)=>throw new InvalidOperationException(),[Switch(10)],3,
            (plan,times)=>throw new InvalidOperationException())!;
        Assert.Empty(result.Trials);
        Assert.False(result.After);
        Assert.True(result.Window is {FirstSupported:9,LastSupported:13,FitsElapsed:true,FitsHeld:true});
    }

    [Fact]
    public void PartialWindowBoundsLeaveAnUnknownMarginAndContradictionsRetireTheWindow()
    {
        var study=Paired();
        InputSegment[] Switch(int k)=>[B with {Fields=k},A with {Fields=24-k},Idle(3)];
        study.Observe(Switch(6),Marks,Trace(0,true));
        study.Observe(Switch(10),Marks,Trace(0,false));
        var oneSide=study.Observe(Switch(14),Marks,Trace(0,false));
        Assert.Null(oneSide.Window);
        study.Observe(Switch(17),Marks,Trace(0,true));
        var margin=study.Observe(Switch(8),Marks,Trace(0,true));
        var window=Assert.IsType<SwitchWindow>(margin.Window);
        Assert.Equal((7,10,14,16),(window.EarliestPossible,window.FirstSupported,
            window.LastSupported,window.LatestPossible));
        Assert.Null(window.Lower);
        var surprise=study.Observe(Switch(12),Marks,Trace(0,true));
        Assert.False(surprise.PredictedLower);
        Assert.Null(study.Observe(Switch(13),Marks,Trace(0,false)).Window);
    }
}
