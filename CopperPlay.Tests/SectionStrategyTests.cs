namespace CopperPlay.Tests;

public sealed class SectionStrategyTests
{
    static InputSegment[] Route()=>Enumerable.Range(0,40).Select(i=>
        new InputSegment([i%2==0?"one":"two","shared"],24,0,0)).ToArray();

    static PaceObservation[] Sample(int[] times,int gain,bool drift=false)=>times.Select((time,i)=>
        new PaceObservation([drift && i>=30?.6:.2],
            [new("horizontal",5,15,100,5,45+i*7%23+(i>=30?gain:0))])).ToArray();

    [Fact]
    public void ReplaysCombinedChangesAndPreservesSuffixControlsAndTime()
    {
        var route=Route();
        var result=SectionSearch.Optimize(route,32,0,(plan,times)=>
        {
            Assert.Equal(960,plan.Sum(a=>a.Fields));
            Assert.Equal(route[32..],plan[32..]);
            Assert.All(plan,a=>Assert.Contains(route,b=>DemonstrationPolicy.Same(a,b)));
            int edits=plan.Zip(route).Count(p=>!DemonstrationPolicy.Same(p.First,p.Second));
            return Sample(times,edits==6?12:Math.Min(3,edits));
        });
        Assert.Equal("combined",result.Winner!.Strategy);
        Assert.Equal(6,result.Winner.ChangedControls.Length);
        Assert.Equal(2,result.Trials.Count(t=>t.Strategy=="sequence"));
        Assert.True(result.Winner.GainFields>0);
        Assert.Equal(Route().Select(a=>a.Held[0]),route.Select(a=>a.Held[0]));
    }

    [Fact]
    public void RejectsDivergentCombinationsAndRetainsBestIndividual()
    {
        var route=Route();
        var result=SectionSearch.Optimize(route,32,0,(plan,times)=>
        {
            int edits=plan.Zip(route).Count(p=>!DemonstrationPolicy.Same(p.First,p.Second));
            return Sample(times,edits*2,edits>3);
        });
        Assert.Equal("sequence",result.Winner!.Strategy);
        Assert.Contains(result.Trials,t=>t.Strategy=="combined" && !t.Accepted);
    }

    [Fact]
    public void TestsRecurringInterruptionsAcrossTheEditableSection()
    {
        var route=Route();
        var result=SectionSearch.Optimize(route,32,0,(plan,times)=>
        {
            Assert.Equal(route[32..],plan[32..]);
            int edits=plan.Zip(route).Count(p=>!DemonstrationPolicy.Same(p.First,p.Second));
            return Sample(times,edits>10?8:0);
        });
        Assert.Equal("sustain",result.Winner!.Strategy);
        Assert.True(result.Winner.ChangedControls.Last()-result.Winner.ChangedControls.First()>24);
    }

    [Fact]
    public void DoesNotCopyAnUnrelatedSceneOrAnAmbiguousGauge()
    {
        var route=Route();
        var result=SectionSearch.Optimize(route,32,1,(_,times)=>Sample(times,0)
            .Select((s,i)=>s with {Picture=[i*.1]}).ToArray());
        Assert.DoesNotContain(result.Trials,t=>t.Strategy=="sequence");
        Assert.Empty(SectionSearch.Optimize(route,32,0,(_,times)=>Sample(times,0)
            .Select(s=>s with {Bars=[s.Bars[0],s.Bars[0] with {X=300}]}).ToArray()).Trials);
    }
}
