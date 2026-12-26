namespace CopperPlay.Tests;

public class PracticeSessionTests
{
    static string Key(int id)=>id.ToString("X64");
    static readonly PracticePoint[] Route=Enumerable.Range(1,20)
        .Select(i=>new PracticePoint(Key(i),i,i,null)).ToArray();

    [Fact]
    public void ReplayedLossRewindsAndInvalidReplayNeverAdvances()
    {
        var scope=Key(0);
        var practice=new PracticeSession(scope,Route[0],1);
        var budget=new PracticeBudget(30,2);
        Assert.Null(practice.Begin(scope,new(1,2)));
        Assert.Equal(Route[0],practice.Begin(scope,budget)!.Point);
        Assert.Equal(new SearchEffort(2,1),practice.Effort(scope,Route[..2],0,0));
        Assert.Throws<InvalidOperationException>(()=>practice.Begin(scope,budget));
        var wrong=Route.ToArray();
        wrong[7]=wrong[7] with {Anchor=Key(100)};
        Assert.Throws<InvalidDataException>(()=>practice.Verify(scope,Route,wrong,2,true));
        practice.Cancel();
        Assert.Equal(Route[0],practice.Begin(scope,budget)!.Point);
        practice.Verify(scope,Route,Route.ToArray(),2,true);
        var restart=practice.Begin(scope,budget)!;
        Assert.Equal(1,restart.Episode);
        Assert.True(restart.Point.Field<18);
        var next=Route.ToArray();
        next[^1]=next[^1] with {Anchor=Key(101)};
        practice.Verify(scope,next,next.ToArray(),2,true);
        practice.Begin(scope,budget);
        Assert.Equal(new SearchEffort(8,4),practice.Effort(scope,next[..17],0,0,true));
    }

    [Fact]
    public void CannotReplaceHistoryEvenWhenTheNewReplayAgreesWithIt()
    {
        var scope=Key(0);
        var practice=new PracticeSession(scope,Route[0],1);
        var budget=new PracticeBudget(20,2);
        practice.Begin(scope,budget);
        var source=Route.ToArray();
        practice.Verify(scope,source,Route,2,false);
        // The previous attempt used its reserve, so the frontier backs off by two more ticks.
        Assert.Equal(Route[15],practice.Begin(scope,budget)!.Point);
        source[4]=source[4] with {Anchor=Key(101)};
        Assert.Throws<InvalidDataException>(()=>practice.Verify(scope,source,source.ToArray(),2,false));
        var late=Route.ToArray();
        late[^1]=late[^1] with {Field=21};
        Assert.Throws<InvalidDataException>(()=>practice.Verify(scope,late,late.ToArray(),2,false));
        practice.Verify(scope,Route,Route.ToArray(),2,false);
    }

    [Fact]
    public void AdviceCannotChangeBatchStateOrOverrideLoss()
    {
        var scope=Key(0);
        var anchor=Key(1);
        TrialEvidence[] trials=[new(anchor,0,true,99,null,0,0),new(anchor,1,false,7,null,0,0),
            new(anchor,2,false,6,null,0,0),new(anchor,3,false,5,null,0,0)];
        PracticeDecision Make()=>new(scope,anchor,10,5,trials);
        var decision=Make();
        Assert.Equal(new[]{1,2},decision.Candidates);
        Assert.Equal(2,decision.Choose(scope,anchor,15,2));
        Assert.Throws<InvalidOperationException>(()=>decision.Choose(scope,anchor,15));
        Assert.Equal(1,Make().Choose(scope,anchor,16,2));
        Assert.Equal(1,Make().Choose(scope,anchor,12,0));
        Assert.Equal(1,Make().Choose(scope,anchor,12,3));
        Assert.Null(Make().Choose(scope,Key(4),12,2));
        Assert.Null(Make().Choose(Key(4),anchor,12,2));
        Assert.Null(new PracticeDecision(scope,anchor,10,5,trials.Select(t=>t with {Loss=true}).ToArray())
            .Choose(scope,anchor,12,1));
    }
}
