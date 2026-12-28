namespace CopperPlay.Tests;

public sealed class ContinuationPracticeTests
{
    static string Key(int id) => GameMemoryScope.Fingerprint("practice", BitConverter.GetBytes(id));
    static readonly PlanningBoundary Start = new(Key(0),3,100,Key(1));
    static readonly string[] Actions = [Key(2),Key(3)];
    static readonly string[] Tails = [Key(4),Key(5)];
    static ContinuationTrial Trial(string a,string t) => new(Start,a,t,
        Start with { Fields=110, State=a }, Start with { Fields=130, State=t },
        StrategicRisk.Safe,a==Actions[1] || t==Tails[1]);

    [Fact]
    public void DelayedSuccessCreditsTheEarlierDecisionAndSurvivesAnotherRound()
    {
        var study=new ContinuationPractice(Start,10,20);
        Assert.Equal(0,study.Reconsider(Start,Actions,Tails,1,Trial));
        Assert.Equal(2,study.Reconsider(Start,Actions,Tails,2,Trial));
        var best=study.Rank(Start,Actions,Tails)[0];
        Assert.Equal(Actions[1],best.Action);
        Assert.Equal(1,best.Wins);
        Assert.Equal(1,best.Unknown);
        Assert.Equal(2,study.Reconsider(Start,Actions,Tails,4,Trial));
        Assert.Equal(0,study.Reconsider(Start,Actions,Tails,4,Trial));
        Assert.Equal(2,study.Rank(Start,Actions,Tails)[0].Advances);
    }

    [Fact]
    public void UnknownDoesNotVoteAndLossDoesNotEraseASuccessOnAnotherTail()
    {
        var study=new ContinuationPractice(Start,10,20);
        study.Reconsider(Start,Actions,Tails,4,(a,t)=>t==Tails[0] ? Trial(a,t) with
        { Risk=a==Actions[0]?StrategicRisk.Loss:StrategicRisk.Unknown,Advanced=null } : Trial(a,t));
        var rank=study.Rank(Start,Actions,Tails);
        Assert.All(rank,x=>{Assert.Equal(0,x.Wins);Assert.Equal(1,x.Advances);});
        Assert.Equal(1,rank[1].Losses);
        Assert.Equal(1,study.Reconsider(Start,Actions,Tails,4,Trial));
        Assert.Equal(1,study.Rank(Start,Actions,Tails)[0].Wins);
    }

    [Fact]
    public void NoCreditAcrossDifferentSuffixes()
    {
        var study=new ContinuationPractice(Start,10,20);
        study.Reconsider(Start,[Actions[0]],[Tails[0]],1,Trial);
        study.Reconsider(Start,[Actions[1]],[Tails[1]],1,Trial);
        Assert.All(study.Rank(Start,Actions,Tails),x=>Assert.Equal(0,x.Wins+x.Defeats));
    }

    [Fact]
    public void RejectsStaleAnchorsAndDuplicateInputs()
    {
        var study=new ContinuationPractice(Start,10,20);
        foreach(var stale in new[]{Start with {Scope=Key(7)},Start with {Revision=4},
            Start with {State=Key(8)},Start with {Fields=99}})
            Assert.Throws<InvalidOperationException>(()=>study.Reconsider(stale,Actions,Tails,4,Trial));
        Assert.Throws<ArgumentException>(()=>study.Rank(Start,Actions,[Key(1),Key(1)]));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void RejectsInvalidReplayAtomically(int defect)
    {
        var study=new ContinuationPractice(Start,10,20);
        Assert.Throws<InvalidDataException>(()=>study.Reconsider(Start,Actions,Tails,4,(a,t)=>{
            var x=Trial(a,t);
            if(t==Tails[0]) return x;
            return defect switch {
                0=>x with {Join=x.Join with {State=Key(99)}},
                1=>x with {End=x.End with {Fields=129}},
                2=>x with {Tail=Key(99)},
                3=>x with {Risk=StrategicRisk.Loss},
                _=>x with {Start=Start with {Revision=2}}
            };
        }));
        Assert.Equal(0,study.Count);
    }

    [Fact]
    public void CancellationDoesNotCommitPartialComparisons()
    {
        using var cts=new CancellationTokenSource();
        var study=new ContinuationPractice(Start,10,20);
        Assert.Throws<OperationCanceledException>(()=>study.Reconsider(Start,Actions,Tails,4,
            (a,t)=>{cts.Cancel();return Trial(a,t);},cts.Token));
        Assert.Equal(0,study.Count);
    }
}
