namespace CopperPlay.Tests;

using System.Text.Json;

public sealed class TimingMemoryTests
{
    static InputSegment A(int n)=>new(["a"],n,0,0);
    static InputSegment B(int n)=>new(["b"],n,0,0);
    static DemonstrationStep[] Trace()=>[new(A(4),"same"),new(B(4),"end")];
    static TimingMemory Load(TimingMemory m)=>JsonSerializer.Deserialize<TimingMemory>(JsonSerializer.Serialize(m))!;
    static TimingReview Review(int gain)
    {
        TimingOutcome? Score(InputSegment[] plan)
        {
            int value=plan[0].Fields==4 ? 1 : gain;
            return new(8,0,value,"finish"+value);
        }
        return RouteTiming.Search([new("start",A(4)),new("same",B(4))],
            [new(0,"start",[A(5)])],Score,Score)!;
    }

    [Fact]
    public void MatchingPixelsDoNotIdentifyTheInputHistory()
    {
        var memory=new TimingMemory{Scope="test"};
        var plan=new TimingEdit(1,"same",[A(3)]);
        memory.Remember("left",plan);
        memory.Remember("left",plan);
        memory.Remember("right",plan);
        plan.Plan[0].Held[0]="changed";
        memory=Load(memory);
        var attempt=memory.Begin("start",Trace(),_=>"left");
        Assert.Equal("a",Assert.Single(attempt.Edits).Plan[0].Held[0]);
        Assert.Equal("right",Assert.Single(memory.Proposals).Prefix);
        Assert.Equal(attempt.Id,Load(memory).Pending!.Id);
    }

    [Fact]
    public void RestartsRetainOnlyProvenGainsAndDoNotRegressTheReference()
    {
        var memory=new TimingMemory{Scope="test"};
        TimingAttempt Begin()=>memory.Begin("start",Trace(),_=>"key");
        var old=Begin();
        var current=Begin();
        Assert.False(memory.Complete(old.Id,Review(5)));
        Assert.True(memory.Complete(current.Id,Review(4)));
        memory=Load(memory);
        Assert.True(memory.Best!.Reproduced(Review(4)));
        Assert.False(memory.Best.Reproduced(Review(3)));
        Assert.Equal(5,Assert.Single(memory.Best.Attempt.Edits).Plan[0].Fields);
        Assert.True(memory.Complete(Begin().Id,Review(3)));
        Assert.True(memory.Complete(Begin().Id,Review(6) with {Confirmed=false}));
        Assert.True(memory.Complete(Begin().Id,null));
        Assert.Equal(4,memory.Best.Improved.Progress);
        Assert.Null(memory.Pending);
        Assert.True(memory.Complete(Begin().Id,Review(7)));
        Assert.Equal(7,Load(memory).Best!.Improved.Progress);
    }

    [Fact]
    public void BoundedSuggestionsAreConsumedInBatches()
    {
        var memory=new TimingMemory{Scope="test"};
        for(int i=1;i<=80;i++) memory.Remember("key",new(0,"start",[A(i)]));
        Assert.Equal(TimingMemory.Limit,memory.Proposals.Count);
        var pending=memory.Begin("start",Trace(),_=>"key");
        Assert.Equal(TimingMemory.Batch,pending.Edits.Length);
        Assert.Equal(80,pending.Edits[0].Plan[0].Fields);
        Assert.Equal(TimingMemory.Limit-TimingMemory.Batch,Load(memory).Proposals.Count);
    }
}
