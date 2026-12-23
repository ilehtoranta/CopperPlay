namespace CopperPlay.Tests;

public sealed class ProgressMeasurementTests
{
    private static readonly InputSegment Input=new(["x"],10,0,0);
    private static readonly InteractionTrial Trial=new(Input,Input,[10,20,44],
        [[[0],[1],[2]],[[3],[4],[5]],[[0],[7],[8]],[[3],[10],[11]]]);
    private static readonly ProgressMeasurement Constant=new("constant",1,new double[12],true,true);
    private static readonly ProgressMeasurement Shared=new("drift",-1,[8,5,1,8,5,1,8,5,1,8,5,1],true,true);
    private static readonly ProgressMeasurement Persistent=new("resource",-1,[4,4,4,4,3,2,4,4,4,4,3,2],false,true);
    private static readonly ProgressMeasurement Late=new("endpoint",1,[0,0,0,0,0,0,0,0,0,0,0,1],true,false);

    [Fact]
    public void SeparatesBranchesInsteadOfTimeAndRespectsObjectiveAndDirection()
    {
        Assert.Null(ProgressMeasurement.Select(Trial,[Constant,Shared]));
        Assert.Same(Persistent,ProgressMeasurement.Select(Trial,[Constant,Shared,Persistent]));
        Assert.Same(Late,ProgressMeasurement.Select(Trial,[Persistent,Late]));
        var spike=Late with {Direct=false,Values=Late.Values.Select(x=>x*1e10).ToArray()};
        Assert.Same(Persistent,ProgressMeasurement.Select(Trial,[spike,Persistent]));
        Assert.Same(Persistent,ProgressMeasurement.Select(Trial,[Persistent,spike]));
        Assert.Null(ProgressMeasurement.Select(Trial,[Persistent,Persistent with {Direction=1}]));
    }

    [Fact]
    public void RejectsBrokenReadingsAndDisagreementOnIdenticalImages()
    {
        var same=Trial with {Frames=Enumerable.Range(0,4).Select(_=>Trial.Frames[0]).ToArray()};
        Assert.Null(ProgressMeasurement.Select(same,[Persistent,Late]));
        Assert.Null(ProgressMeasurement.Select(Trial,[Persistent with {Direction=0},
            Late with {Values=[1]},Late with {Values=[..Late.Values[..11],double.NaN]}]));
    }

    [Fact]
    public void LegacyNullEffectsDoNotConsumeRecallOrEvictUsefulTrials()
    {
        var context=new double[SensoryInput.FeatureCount];
        var scope=new string('a',64);
        var old=new InteractionEvidence(scope,scope,context,Input,Input,Shared.Metric,1,Shared.Values);
        var memory=new InteractionMemory {Trials=[old]};
        Assert.True(InteractionMemory.Valid(old));
        Assert.Empty(memory.Recall(scope,context));
        memory.Learn(old with {Metric=Late.Metric,Values=Late.Values});
        for(int i=0;i<20;i++) memory.Learn(old with {Source=i.ToString("X64")});
        Assert.Single(memory.Trials);
        Assert.Equal(1,Assert.Single(memory.Recall(scope,context)).Delayed.Extra);
    }
}
