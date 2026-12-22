namespace CopperPlay.Tests;

public sealed class VisualExperimentTests
{
    [Fact]
    public void RowsMatchEachOmissionAtSameTime()
    {
        var grid=VisualExperiment.Compare([new(["a"],8,0,0)],2,1,
            (a,t)=>t.Select(i=>new[]{i,a.Held.Length==0 || i==1 ? i : 0}).ToArray());
        Assert.Equal(new[]{1,4,8},grid.Fields);
        Assert.Equal(new double[]{0,0,0},grid.Rows[0].Difference);
        Assert.Equal(new double[]{0,.5,.5},grid.Rows[1].Difference);
        Assert.Equal(new[]{1,1,4,4,8,8,1,1,4,0,8,0},grid.Pixels);
    }

    [Fact]
    public void RejectsMismatchedDurationsBeforeExperiment()
    {
        Assert.Throws<ArgumentException>(()=>VisualExperiment.Compare([new(["x"],2,0,0),new(["y"],3,0,0)],
            1,1,(_,_)=>throw new InvalidOperationException()));
    }

    [Fact]
    public void RetestCanContradictWithoutCountingReplays()
    {
        var memory=new SemanticMemory();
        var e=new SemanticEvidence("a","claim","seen",true,new(["a"],2,0,0),[.25]);
        memory.Remember(e);
        memory.Remember(e);
        Assert.Equal(1,Assert.Single(memory.Recall()).Support);
        memory.Remember(e with {Source="b",Supports=false});
        var belief=Assert.Single(memory.Recall());
        Assert.Equal(.5,belief.Confidence);
        Assert.Equal(1,belief.Contradictions);
        Assert.False(belief.Latest.Supports);
    }
}