namespace CopperPlay.Tests;

public sealed class TrajectoryControlTests
{
    private static ControlTransition Step(string input,int fields=5,double start=0,double end=.1)=>
        new([start,0],new([input],fields,0,0),[end]);

    [Fact]
    public void RepeatedInputsAndReplayCannotMultiplyVotes()
    {
        var memory=new TrajectoryControl();
        Assert.True(memory.Learn("a",true,[Step("x"),Step("x")]));
        Assert.False(memory.Learn("a",false,[Step("x")]));
        var p=Assert.Single(memory.Predict([0,0]));
        Assert.Equal(1,p.Successes);
        Assert.Equal(.05,p.ExpectedChange[0],6);
        Assert.Empty(memory.Predict([1,0]));
    }

    [Fact]
    public void WeakOrUnrelatedEvidenceDoesNotInterrupt()
    {
        var m=new TrajectoryControl();
        m.Learn("a",false,[Step("x")]);
        var p=m.Predict([0,0]);
        Assert.False(TrajectoryControl.NeedsFeedback(p,Step("x").Input));
        Assert.False(TrajectoryControl.NeedsFeedback(p,Step("y",20).Input));
        Assert.True(TrajectoryControl.NeedsFeedback(p,Step("x",20).Input));
        m.Learn("b",false,[Step("x")]);
        Assert.True(TrajectoryControl.NeedsFeedback(m.Predict([0,0]),Step("x").Input));
    }

    [Fact]
    public void OpposingMovementsAndRemoteHistoryAreSeparated()
    {
        var m=new TrajectoryControl();
        m.Learn("a",true,[Step("outside"),..Enumerable.Repeat(Step("near",120),5)]);
        m.Learn("b",false,[Step("near") with {State=[0,1]}]);
        Assert.Equal(1,Assert.Single(m.Predict([0,0])).Successes);
        Assert.Equal(1,Assert.Single(m.Predict([0,1])).Failures);
    }

    [Fact]
    public void OutcomeRankingReversesWhenObservationsReverse()
    {
        foreach(bool wins in new[]{true,false})
        {
            var m=new TrajectoryControl();
            m.Learn("first",wins,[Step("a")]);
            m.Learn("second",!wins,[Step("b")]);
            var p=m.Predict([0,0]);
            Assert.Equal(wins?"a":"b",p[0].Input.Held[0]);
            Assert.True(TrajectoryControl.NeedsFeedback(p,p[1].Input));
        }
    }
}