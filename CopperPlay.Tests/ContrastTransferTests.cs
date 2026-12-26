namespace CopperPlay.Tests;

public sealed partial class ResponseStateTests
{
    static int[] Marks=>ObjectAttribution.ObservationFields(A.Fields);
    static EncounterSample[] Trace(double shift,bool? lower)=>Marks.Select(t=>
        new EncounterSample([], [t<=Marks[0] ? 0 : shift],lower==null ? null : lower==true && t>=26 ? .5 : .75)).ToArray();

    [Fact]
    public void PairedStudyUsesOnlyTheRecordedPrefixAndCanForecastAfterRelease()
    {
        var marks=Marks;
        var target=Target() with {Timing=null};
        var a=Trace(0,true);
        var b=Trace(1,false);
        var session=Saved().BeginContrastTransfer(target,marks,a,b)!;
        Assert.Equal(1,session.InitialRules);
        Assert.Equal(24,session.Through);
        Assert.Equal(27,session.Confirmation);
        InputSegment[] plan=[B with {Fields=13},new([],5,0,0),A];
        var path=Trace(.85,null);
        int n=marks.TakeWhile(t=>t<=session.Through).Count();
        var verdict=session.PredictLower(plan,marks[..n],path[..n]);
        Assert.False(verdict);
        Assert.Equal(verdict,session.PredictLower(plan,marks,Trace(.85,true)));
        Assert.Null(session.PredictLower(plan,marks,path[..(n-1)]));
        Assert.Null(session.PredictLower(plan,marks.Select(t=>t+1).ToArray(),path));
        Assert.Null(session.PredictLower([new([],30,0,0)],marks,path));
        Assert.Null(session.PredictLower([new(["z"],30,0,0)],marks,path));
        Assert.Null(session.PredictLower([B],marks,path));
        Assert.Equal("unknown",session.Observe(plan,marks,path).Status);
        var mixed=Trace(.85,false);
        mixed[n]=mixed[n] with {Pace=.5};
        Assert.Equal("unknown",session.Observe(plan,marks,mixed).Status);
        var trial=session.Observe(plan,marks,Trace(.85,false));
        Assert.Equal("measured",trial.Status);
        Assert.Equal(verdict,trial.PredictedLower);
        Assert.Equal(verdict,trial.ActualLower);
        Assert.Equal("repeated",session.Observe(plan,marks,Trace(.85,false)).Status);
        Assert.Equal("conflict",session.Observe(plan,marks,Trace(.85,true)).Status);
        Assert.Null(session.PredictLower(plan,marks,path));
    }

    [Fact]
    public void InputCutoffIsUncertainAcrossAReleaseButStillDirectForUninterruptedHolds()
    {
        var marks=Marks;
        var session=Saved().BeginContrastTransfer(Target(),marks,Trace(0,true),Trace(1,false))!;
        InputSegment[] released=[B with {Fields=7},A with {Fields=11},new([],6,0,0)];
        var blind=Trace(0,null);
        var projection=Assert.Single(session.Project(released,marks,blind));
        Assert.False(projection.Direct.Lower);
        Assert.True(projection.Lower);
        Assert.True(projection.Alternatives>0);
        Assert.Equal(session.LocalAverage(released,marks,blind)!.Value.Lower,projection.Lower);
        Assert.Equal(0,Assert.Single(session.Project([B,A],marks,blind)).Alternatives);
        Assert.True(session.Observe(released,marks,Trace(0,true)).PredictedLower);
        Assert.Equal(0,session.RemainingRules);
    }

    [Fact]
    public void PairedStudyRejectsAnUnstableOnsetOrMismatchedFork()
    {
        var marks=Marks;
        var memory=Saved();
        var a=Trace(0,true);
        var b=Trace(1,false);
        Assert.Null(memory.BeginContrastTransfer(Target(),marks,a,a));
        Assert.Null(memory.BeginContrastTransfer(Target(),marks[..^1],a,b));
        b[4]=b[4] with {Pace=.25};
        Assert.Null(memory.BeginContrastTransfer(Target(),marks,a,b));
        b=Trace(1,false);
        b[0].Scene[0]=1;
        Assert.Null(memory.BeginContrastTransfer(Target(),marks,a,b));
    }

    [Fact]
    public void PairedStudyKeepsLocalComparisonWhenSourceIsIncompatible()
    {
        var marks=Marks;
        var memory=Saved();
        var target=Target() with {Section="unrelated"};
        var session=memory.BeginContrastTransfer(target,marks,Trace(0,false),Trace(1,true))!;
        Assert.Equal(0,session.InitialRules);
        InputSegment[] plan=[B,new([],20,0,0)];
        var blind=Trace(1,null);
        Assert.True(session.PredictLower(plan,marks,blind));
        Assert.Equal(13,session.LocalAverage(plan,marks,blind)!.Value.Models);
        blind[0].Scene[0]=1;
        Assert.Null(session.PredictLower(plan,marks,blind));
    }
}
