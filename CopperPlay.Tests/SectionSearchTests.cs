namespace CopperPlay.Tests;

public sealed class SectionSearchTests
{
    static InputSegment[] Route()=>Enumerable.Range(0,20).Select(i=>new InputSegment([i%2==0?"a":"b"],24,0,0)).ToArray();
    static Indicator Bar(int value)=>new("horizontal",5,15,100,5,value);
    static PaceObservation[] Sample(int[] times,Func<int,int> delta)=>times.Select((time,i)=>
        new PaceObservation([.2],[Bar(50+(i*7)%23+delta(i))])).ToArray();

    [Fact]
    public void SearchesAcrossEntireContinuationButOnlyEditsSupportedPrefix()
    {
        var route=Route();
        int calls=0;
        var result=SectionSearch.Optimize(route,10,0,(plan,times)=>
        {
            Assert.Equal(480,times[^1]);
            Assert.Equal(480,plan.Sum(a=>a.Fields));
            Assert.Equal(route[10..],plan[10..]);
            int trial=calls++;
            bool same=plan.Zip(route).All(pair=>DemonstrationPolicy.Same(pair.First,pair.Second));
            return Sample(times,i=>i<10 || !same?0:trial);
        });
        Assert.Equal(4,result.Trials.Count(t=>t.Strategy=="timing"));
        Assert.InRange(calls,5,10);
        Assert.NotNull(result.Winner);
        Assert.Same(result.Trials.Last(t=>t.Strategy=="timing"),result.Winner);
        Assert.Equal(2,result.Plan.Zip(route).Count(p=>p.First.Fields!=p.Second.Fields));
        Assert.All(route,p=>Assert.Equal(24,p.Fields));
    }

    [Theory]
    [InlineData("late")]
    [InlineData("drift")]
    [InlineData("missing")]
    [InlineData("brief")]
    public void RejectsUnreliableOrTransientGains(string mode)
    {
        var route=Route();
        var result=SectionSearch.Optimize(route,route.Length,0,(plan,times)=>
        {
            if(plan==route) return Sample(times,_=>0);
            var samples=Sample(times,i=>mode=="brief"? (i==19?1:0) : mode=="late" && i>=15 ? -3:5);
            if(mode=="drift") samples[^1]=samples[^1] with {Picture=[.6]};
            if(mode=="missing") for(int i=6;i<12;i++) samples[i]=samples[i] with {Bars=[]};
            return samples;
        });
        Assert.NotEmpty(result.Trials);
        Assert.Null(result.Winner);
        Assert.Same(route,result.Plan);
    }

    [Theory]
    [InlineData(1,true)]
    [InlineData(5,false)]
    public void AllowsSmallOrderedTimingDifferencesButRejectsSkippedLandmarks(int advance,bool accepted)
    {
        var route=Route();
        var result=SectionSearch.Optimize(route,10,0,(plan,times)=>
        {
            bool edit=plan!=route;
            return Sample(times,i=>edit && i>=10?6:0).Select((o,i)=>
            {
                int j=edit && i>=10 ? Math.Min(i+advance,times.Length-1):i;
                return o with {Picture=[.05*j]};
            }).ToArray();
        });
        Assert.Equal(accepted,result.Winner!=null);
    }

    [Fact]
    public void CancelsBeforeSamplingAndSkipsPointerMotion()
    {
        var route=Route();
        PaceObservation[] Fail(InputSegment[] a,int[] b)=>throw new InvalidOperationException();
        Assert.Throws<OperationCanceledException>(()=>SectionSearch.Optimize(route,15,0,Fail,new(true)));
        route[3]=route[3] with {X=1};
        Assert.Empty(SectionSearch.Optimize(route,15,0,Fail).Trials);
    }
}
