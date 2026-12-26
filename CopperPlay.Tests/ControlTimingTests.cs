namespace CopperPlay.Tests;

public sealed partial class ResponseStateTests
{
    // Same picture throughout. The only evidence before the two later
    // readings is the sequence of held controls and neutral intervals.
    static ContrastTransfer Paired()=>
        new EncounterMemory().BeginContrastTransfer(Target() with {Timing=null},Marks,
            Trace(0,true),Trace(0,false))!;

    static InputSegment Idle(int fields)=>new([],fields,0,0);

    [Fact]
    public void LearnsReleaseDurationWhenNormalizedTravelIsIdentical()
    {
        var study=Paired();
        var times=Marks;
        InputSegment[] Hold(int n)=>[B with {Fields=n},Idle(24-n)];
        var blind=Trace(0,null);
        Assert.False(study.PredictLower(Hold(8),times,blind));
        study.Observe(Hold(6),times,Trace(0,true));
        // With only one supporting upper path, wait for more evidence.
        Assert.Null(study.PredictLower(Hold(8),times,blind));
        study.Observe(Hold(15),times,Trace(0,false));
        Assert.Null(study.LocalAverage(Hold(8),times,blind));
        Assert.True(study.PredictLower(Hold(8),times,blind));
        Assert.False(study.PredictLower(Hold(17),times,blind));
        Assert.Null(study.PredictLower(Hold(12),times,blind));
        var trial=study.Observe(Hold(12),times,Trace(0,true));
        Assert.Null(trial.PredictedLower);
        Assert.True(trial.Timing is {ReleaseModels:>0,NeutralModels:>0});
        Assert.True(study.PredictLower(Hold(10),times,blind));
        Assert.Equal("repeated",study.Observe([B with {Fields=3},B with {Fields=3},Idle(18)],
            times,Trace(0,true)).Status);
        Assert.Equal("conflict",study.Observe(Hold(6),times,Trace(0,false)).Status);
        Assert.Null(study.PredictLower(Hold(8),times,blind));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void LearnsEitherSignOfARecentSwitch(bool penalty)
    {
        var study=Paired();
        var times=Marks;
        InputSegment initial=penalty ? B : A,next=penalty ? A : B;
        InputSegment[] Switch(int n)=>[initial with {Fields=n},next with {Fields=24-n}];
        study.Observe(Switch(20),times,Trace(0,penalty));
        study.Observe(Switch(14),times,Trace(0,!penalty));
        int count=times.Count(t=>t<=study.Through);
        var blind=Trace(0,null)[..count];
        Assert.Equal(penalty,study.PredictLower(Switch(21),times[..count],blind));
        Assert.Equal(!penalty,study.PredictLower(Switch(16),times[..count],blind));
        // The continuation may refute the forecast. Only the next
        // prediction may use it.
        var trial=study.Observe(Switch(21),times,Trace(0,!penalty));
        Assert.True(trial.Timing is {SwitchModels:>0});
        Assert.Equal(penalty,trial.PredictedLower);
        Assert.NotEqual(trial.ActualLower,trial.PredictedLower);
        Assert.Null(study.PredictLower(Switch(19),times[..count],blind));
    }

    [Fact]
    public void SwitchExamplesAloneCannotJustifyNewReleaseTiming()
    {
        var study=Paired();
        var times=Marks;
        var blind=Trace(0,null);
        study.Observe([B with {Fields=20},A],times,Trace(0,true));
        study.Observe([B with {Fields=14},A],times,Trace(0,false));
        InputSegment[] query=[B with {Fields=15},Idle(9)];
        Assert.Null(study.PredictLower(query,times,blind));
        Assert.Equal("unknown",study.Observe([B with {Fields=12},Idle(12)],times,blind).Status);
        Assert.Null(study.PredictLower(query,times,blind));
        study.Observe([B with {Fields=12},Idle(12)],times,Trace(0,false));
        Assert.False(study.PredictLower(query,times,blind));
    }

    [Fact]
    public void DistinguishesEqualExposureWithDifferentResumptionTimes()
    {
        var study=Paired();
        var times=Marks;
        InputSegment[] Gap(int n)=>[B with {Fields=n},Idle(6),B with {Fields=18-n}];
        study.Observe(Gap(14),times,Trace(0,true));
        study.Observe(Gap(8),times,Trace(0,false));
        var blind=Trace(0,null);
        Assert.False(study.PredictLower(Gap(7),times,blind));
        Assert.True(study.PredictLower(Gap(16),times,blind));
        Assert.Equal("unknown",study.Observe(Gap(16),times,blind).Status);
        Assert.True(study.PredictLower(Gap(16),times,Trace(0,false)));
        var trial=study.Observe(Gap(16),times,Trace(0,true));
        Assert.True(trial.Timing is {ResumeModels:>0});
        Assert.True(trial.PredictedLower);
        Assert.Null(trial.LocalLower);
        Assert.Null(trial.BorrowedLower);
    }
}
