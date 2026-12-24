using System.Text.Json;

namespace CopperPlay.Tests;

public sealed class AdjustmentMemoryTests
{
    static readonly AdjustmentContext Query=new("scope","controls",24,-5,40,.6,.01,[.2,.3],[.03,.01]);
    static readonly PaceTrace Gauge=new(new("horizontal",1,2,100,4,50),[50]);
    static readonly InputSegment[] Inputs=[new(["a"],20,0,0),new(["b"],20,0,0),new(["c"],20,0,0)];

    [Theory]
    [InlineData(70,65,1)]
    [InlineData(35,40,-1)]
    [InlineData(80,40,-1)]
    [InlineData(50,50,0)]
    public void PairedEffectsRemainPendingAndSurviveReload(int early,int late,int advice)
    {
        var memory=new AdjustmentMemory();
        var session=new AdjustmentSession("scope",memory);
        var adjusted=Inputs.ToArray();
        adjusted[0]=Inputs[0] with {Fields=15};
        adjusted[1]=Inputs[1] with {Fields=25};
        int calls=0;
        session.Compare(Query,Gauge,Inputs,adjusted,(plan,times)=>
        {
            calls++;
            Assert.Equal(new[]{20,40,60},times);
            Assert.Equal(Inputs[2],plan[2]);
            return times.Select(t=>new PaceObservation([.2],
                [Gauge.Gauge with {Value=plan==Inputs?50:t==60?late:early}])).ToArray();
        });
        Assert.Equal(2,calls);
        Assert.Equal(0,session.Advice(Query));
        var lesson=Assert.Single(session.Pending);
        Assert.True(memory.Learn(lesson));
        Assert.False(memory.Learn(lesson));
        var copy=JsonSerializer.Deserialize<AdjustmentMemory>(JsonSerializer.Serialize(memory))!;
        Assert.True(copy.Valid());
        Assert.Equal(advice,copy.Advice(Query));
        Assert.Equal(0,copy.Advice(Query with {Section="other"}));
        Assert.Equal(0,copy.Advice(Query with {Offset=-24}));
    }

    [Fact]
    public void TransferRequiresAgreementInSimilarConditions()
    {
        var memory=new AdjustmentMemory();
        memory.Learn(new(Query with {Level=.61},.05,.02,0));
        Assert.Equal(0,memory.Advice(Query));
        memory.Learn(new(Query with {Level=.62},.04,.01,0));
        Assert.Equal(1,memory.Advice(Query));
        Assert.Equal(0,memory.Advice(Query with {Trend=-.1}));
        Assert.Equal(0,memory.Advice(Query with {Controls="different"}));
        Assert.Equal(0,memory.Advice(Query with {Motion=[.4,.4]}));
        memory.Learn(new(Query with {Level=.63},-.07,-.04,0));
        Assert.Equal(0,memory.Advice(Query));
    }

    [Fact]
    public void RejectsMissingOrDivergentMeasurementsAndBoundsStorage()
    {
        var memory=new AdjustmentMemory();
        var session=new AdjustmentSession("scope",memory);
        session.Compare(Query,Gauge,Inputs,Inputs,(_,times)=>times.Select(_=>new PaceObservation([.2],[])).ToArray());
        var altered=Inputs.ToArray();
        session.Compare(Query,Gauge,Inputs,altered,(plan,times)=>times.Select(_=>
            new PaceObservation([plan==Inputs?.2:.8],[Gauge.Gauge])).ToArray());
        Assert.Empty(session.Pending);
        Assert.False(memory.Learn(new(Query,double.NaN,0,0)));
        for(int i=0;i<300;i++) Assert.True(memory.Learn(new(Query with {Section=$"s{i}"},.1,.1,0)));
        Assert.Equal(AdjustmentMemory.Limit,memory.Lessons.Count);
        Assert.True(memory.Valid());
        Assert.True(JsonSerializer.Deserialize<TrajectoryControl>("{}")!.Adjustments.Valid());
    }
}
