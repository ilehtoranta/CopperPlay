namespace CopperPlay.Tests;

public sealed class RouteTimingTests
{
    static InputSegment Hold(string key,int fields=3)=>new([key],fields,0,0);
    static TimingStep[] Recording()=>[new("one",Hold("a")),new("two",Hold("b")),new("three",Hold("c"))];
    static string Stream(InputSegment[] plan)=>string.Concat(plan.SelectMany(p=>
        Enumerable.Repeat(p.Held.SingleOrDefault()??"-",p.Fields)));
    static TimingOutcome Result(string trace,int value)=>new(trace.Length,1,value,trace);
    static TimingOutcome Measure(InputSegment[] plan)
    {
        string trace=Stream(plan);
        return Result(trace,trace switch
        {
            "aaabbbccc"=>20,
            "aaaaabccc"=>24,
            "aaabbbddd"=>22,
            "aaaaabddd"=>12,
            _=>throw new InvalidOperationException(trace)
        });
    }

    [Fact]
    public void IndependentlyBetterChangesCanBeHarmfulTogether()
    {
        TimingEdit[] edits=[new(2,"three",[Hold("d")]),new(0,"one",[Hold("a",5)])];
        var review=RouteTiming.Search(Recording(),edits,Measure,Measure)!;
        Assert.True(review.Confirmed);
        Assert.Equal("aaaaabccc",Stream(review.Inputs));
        Assert.Equal(12,review.Trials[2].Outcome!.Progress);
        Assert.Equal(0,Assert.Single(review.Selected.Steps));
    }

    [Fact]
    public void RejectsStaleSourcesEquivalentHoldsDuplicateTrialsAndTruncation()
    {
        var route=Recording();
        route[1]=new("two",Hold("a"));
        TimingEdit[] edits=[new(0,"wrong",[Hold("d")]),new(0,"one",[Hold("a",6)]),
            new(2,"three",[Hold("d",4)]),new(2,"three",[Hold("d")]),
            new(2,"three",[Hold("d",1),Hold("d",2)])];
        var review=RouteTiming.Search(route,edits,p=>Result(Stream(p),0),_=>throw new Exception())!;
        Assert.Single(review.Trials);
        Assert.False(review.Confirmed);
        Assert.Equal("aaaaaaccc",Stream(review.Inputs));
    }

    [Fact]
    public void ConfirmationMustReproduceTheWholeOutcome()
    {
        var review=RouteTiming.Search(Recording(),[new(0,"one",[Hold("a",5)])],Measure,
            plan=>Measure(plan) with {Finish="different"})!;
        Assert.False(review.Confirmed);
        Assert.Same(review.Baseline,review.Selected);
        Assert.Equal("aaabbbccc",Stream(review.Inputs));
    }

    [Fact]
    public void CannotTradeVerifiedProgressForHigherScoresOrUsePartialResults()
    {
        TimingEdit[] edits=[new(0,"one",[Hold("d")]),new(1,"two",[Hold("d")]),new(2,"three",[Hold("d")])];
        var review=RouteTiming.Search(Recording(),edits,p=>Stream(p).IndexOf('d') switch
        {
            0=>new(9,0,900,"lost"),
            3=>new(8,1,100,"early"),
            6=>new(9,1,double.NaN,"missing"),
            _=>Measure(p)
        },_=>throw new Exception())!;
        Assert.False(review.Confirmed);
        Assert.Null(review.Trials[1].Outcome);
        Assert.Null(review.Trials[2].Outcome);
    }

    [Fact]
    public void CombinesAdjacentEditsAndKeepsNeutralGapsButNeverOverlaps()
    {
        TimingEdit[] edits=[new(0,"one",[Hold("x",4),new([],2,0,0)]),
            new(1,"two",[Hold("d")]),new(2,"three",[Hold("e",1)])];
        TimingOutcome Run(InputSegment[] p)
        {
            string s=Stream(p);
            return Result(s,s.Count(c=>c is 'd' or 'x' or 'e'));
        }
        var review=RouteTiming.Search(Recording(),edits,Run,Run)!;
        Assert.Equal("xxxx--ecc",Stream(review.Inputs));
        Assert.Equal(4,review.Trials.Length);
        Assert.True(review.Confirmed);
    }

    [Fact]
    public void ReplayCannotMutateTheRecordingOnCancellation()
    {
        var route=Recording();
        using var cancel=new CancellationTokenSource();
        Assert.Throws<OperationCanceledException>(()=>RouteTiming.Search(route,[],p=>
        {
            p[0].Held[0]="changed";
            cancel.Cancel();
            return null;
        },Measure,cancel.Token));
        Assert.Equal("a",route[0].Input.Held[0]);
    }

    [Fact]
    public void KeepsUnrelatedPointerImpulsesButNeverOverwritesOrRepeatsThem()
    {
        var route=Recording();
        route[1]=new("two",Hold("b") with {X=1,Y=-2});
        TimingEdit[] edits=[new(0,"one",[Hold("a",4)]),new(1,"two",[Hold("z")]),
            new(2,"three",[Hold("d") with {X=3}]),new(2,"three",[Hold("d")])];
        var review=RouteTiming.Search(route,edits,Measure,Measure)!;
        Assert.True(review.Confirmed);
        Assert.Single(review.Trials);
        var move=Assert.Single(review.Inputs,p=>p.X!=0);
        Assert.Equal((1,-2,3),(move.X,move.Y,move.Fields));
        Assert.Equal("aaabbbddd",Stream(review.Inputs));
    }
}
