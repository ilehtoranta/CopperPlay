namespace CopperPlay.Tests;

public sealed class BeamSearchTests
{
    private static string[] Choices(string prefix) => prefix switch
    {
        "" => ["shortcut", "prepare"],
        "shortcut" => ["blocked"],
        "prepare" => ["stage"],
        "prepare/stage" => ["finish"],
        _ => []
    };

    private static SearchResult<string,string> Plan(int width, int depth=3, int budget=10) =>
        BeamSearch.Run("", Choices, (prefix, action, _) => prefix.Length==0 ? action : prefix+"/"+action,
            state => state switch
            {
                "shortcut" => new(10),
                "shortcut/blocked" => new(500, BranchStatus.DeadEnd),
                "prepare" => new(-1),
                "prepare/stage" => new(-2),
                "prepare/stage/finish" => new(0, BranchStatus.Goal),
                _ => new(0)
            }, new(depth,width,budget));

    [Fact]
    public void KeepsAnUnpromisingSetupAndReconstructsTheWinningBranch()
    {
        Assert.Equal(SearchStop.Exhausted,Plan(1).Stop);
        var found=Plan(2);
        Assert.True(found.Found);
        Assert.Equal(5,found.Simulations);
        Assert.Equal(["prepare","stage","finish"],found.Candidate!.Actions);
        Assert.Equal("prepare/stage/finish",found.Candidate.State);
    }

    [Fact]
    public void TruncatedSearchNeverCallsAPromisingPrefixASolution()
    {
        var result=Plan(2,depth:2);
        Assert.False(result.Found);
        Assert.Equal(SearchStop.DepthLimit,result.Stop);
        Assert.Equal("shortcut",result.Candidate!.State);
        Assert.Equal(SearchStop.SimulationLimit,Plan(2,budget:4).Stop);
        Assert.True(Plan(2,budget:5).Found);
    }

    [Fact]
    public void LimitsEvenAnInfiniteGeneratorWithoutReadingOneMoreAction()
    {
        int generated=0;
        IEnumerable<int> Generate(int state)
        {
            while (true) yield return ++generated;
        }
        var result=BeamSearch.Run(0,Generate,(_,a,_) => a,_ => new(1),new(2,2,7));
        Assert.Equal(7,generated);
        Assert.Equal(7,result.Simulations);
        Assert.Equal(1,result.Candidate!.State);
    }

    [Fact]
    public void DeduplicatesEquivalentStatesAndCyclesWhilePreservingStableTies()
    {
        var expanded=new List<int>();
        int[] Actions(int state)
        {
            expanded.Add(state);
            return state==0 ? [0,1,1,2,3] : [0];
        }
        var result=BeamSearch.Run(0,Actions,(_,a,_) => a,_ => new(0),new(5,2,20),s => s.ToString());
        Assert.Equal([0,1,2],expanded);
        Assert.Equal(SearchStop.Exhausted,result.Stop);
        Assert.Equal(1,result.Candidate!.State);
    }

    [Fact]
    public void PrunedStatesCanReenterThroughAnotherPath()
    {
        var result=BeamSearch.Run<int,int>(0,x => x==0 ? [1,2] : [x-1], (_,a,_) => a,
            x => new(x),new(3,1,8),s => s.ToString());
        Assert.Equal(4,result.Simulations);
        Assert.Equal(SearchStop.Exhausted,result.Stop);
    }

    [Theory]
    [InlineData(BranchStatus.Goal,true)]
    [InlineData(BranchStatus.DeadEnd,false)]
    public void TerminalStartNeedsNoTransition(BranchStatus status,bool found)
    {
        var result=BeamSearch.Run<int,int>(0,_ => throw new Exception(),(_,_,_) => throw new Exception(),
            _ => new(0,status),new(1,1,1));
        Assert.Equal(found,result.Found);
        Assert.Equal(0,result.Simulations);
        if (found) Assert.Empty(result.Candidate!.Actions);
        else Assert.Null(result.Candidate);
    }

    [Fact]
    public void HonorsCancellationDuringSimulation()
    {
        using var cts=new CancellationTokenSource();
        Assert.Throws<OperationCanceledException>(() =>
            BeamSearch.Run<int,int>(0,_ => [1],(_,a,token) =>
            {
                Assert.Equal(cts.Token,token);
                cts.Cancel();
                return a;
            },_ => new(0),new(1,1,1),cancellationToken:cts.Token));
    }

    [Fact]
    public void RejectsBadBoundsAndScores()
    {
        SearchResult<int,int> Run(SearchLimits limits,double score) =>
            BeamSearch.Run<int,int>(0,_ => [1],(_,a,_) => a,_ => new(score),limits);
        Assert.Throws<ArgumentOutOfRangeException>(() => Run(new(1,0,1),0));
        Assert.Throws<ArgumentOutOfRangeException>(() => Run(new(0,1,1),0));
        Assert.Throws<ArgumentOutOfRangeException>(() => Run(new(1,1,0),0));
        Assert.Throws<InvalidOperationException>(() => Run(new(1,1,1),double.NaN));
    }
}
