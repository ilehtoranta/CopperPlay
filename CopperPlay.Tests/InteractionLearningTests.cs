namespace CopperPlay.Tests;

public sealed class InteractionLearningTests
{
    private static readonly InputSegment A=new(["a"],5,0,0),B=new(["b"],7,0,0);
    private static readonly double[] Context=new double[SensoryInput.FeatureCount];
    private static readonly string Scope=new('A',64);

    private static InteractionEvidence Experiment(char id,int extra)
    {
        int calls=0;
        var trial=InteractionTrial.Run(A,B,sequence=>
        {
            calls++;
            Assert.Equal(new[]{5,7,24},sequence.Select(x=>x.Fields));
            Assert.Empty(sequence[2].Held);
            bool a=sequence[0].Held.Contains("a"),b=sequence[1].Held.Contains("b");
            // First intervention is initially invisible. The second incurs a
            // cost which the first may offset only after release.
            return [[0],[b ? -3 : 0],[(a ? 1 : 0)+(b ? -3 : 0)+(a && b ? extra : 0)]];
        });
        Assert.Equal(4,calls);
        Assert.Equal(new[]{5,12,36},trial.Fields);
        var values=trial.Sheet(1,1).Select(v=>(double)v).ToArray();
        Assert.True(trial.Consistent(values));
        return new(new string(id,64),Scope,Context,A,B,"balance",1,values);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(6)]
    [InlineData(-5)]
    public void SeparatesDelayedMainEffectFromConditionalEffect(int extra)
    {
        var e=Experiment('1',extra);
        Assert.Equal(new InteractionEffect(0,0,0,0),e.Effect(0));
        Assert.Equal(new InteractionEffect(0,-3,-3,0),e.Effect(1));
        Assert.Equal(new InteractionEffect(1,-3,extra-2,extra),e.Effect(2));
        Assert.Equal(-extra,(e with {Direction=-1}).Effect(2).Extra);
    }

    [Fact]
    public void ReconsiderAcrossIndependentTrialsAndSeparateOrderAndContext()
    {
        var memory=new InteractionMemory();
        var e=Experiment('1',6);
        memory.Learn(e);
        memory.Learn(e);
        memory.Learn(Experiment('2',-6));
        memory.Learn(e with {First=B,Second=A});
        var advice=memory.Recall(Scope,Context);
        Assert.Equal(2,advice.Length);
        Assert.Equal(2,advice[0].Samples);
        Assert.Equal(1,advice[0].Helped);
        Assert.Equal(1,advice[0].Hurt);
        Assert.Equal(1,advice[0].PositiveExtra);
        Assert.Equal(1,advice[0].NegativeExtra);
        Assert.Equal(0,advice[0].Delayed.Extra);
        Assert.Empty(memory.Recall("different",Context));
        Assert.Empty(memory.Recall(Scope,Context.Select(_=>.5).ToArray()));
    }

    [Fact]
    public void RejectsInconsistentReadingsAndBranchContamination()
    {
        var trial=InteractionTrial.Run(A,B,_=>[[1],[1],[1]]);
        var v=new double[12];
        v[11]=5;
        Assert.False(trial.Consistent(v));
        v[11]=double.NaN;
        Assert.False(trial.Consistent(v));
        Assert.False(trial.Consistent([]));
        int i=0;
        Assert.Throws<InvalidDataException>(()=>InteractionTrial.Run(A,B,_=>[[i++],[0],[0]]));
        Assert.Throws<OperationCanceledException>(()=>InteractionTrial.Run(A,B,_=>throw new Exception(),new(true)));
    }
}
