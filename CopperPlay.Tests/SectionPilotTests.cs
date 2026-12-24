namespace CopperPlay.Tests;

public sealed class SectionPilotTests
{
    static InputSegment[] Route()=>Enumerable.Range(0,40)
        .Select(i=>new InputSegment([i%2==0?"a":"b"],24,0,0)).ToArray();

    // A changed transition moves the sequence of observations ahead or
    // behind. The branch can realign only after a real feedback edit.
    static SectionSearchResult Run(InputSegment[] route,int offset,int gain,bool missing=false,bool ambiguous=false,bool reverse=false,
        AdjustmentSession? learning=null,int localGain=0)
    {
        return SectionSearch.Explore(route,32,0,(plan,times,pilot)=>
        {
            var seed=plan.ToArray();
            int first=Array.FindIndex(Enumerable.Range(0,32).ToArray(),i=>seed[i]!=route[i]);
            List<double[]> images=[];
            List<Indicator[]> bars=[];
            int elapsed=0;
            for(int i=0;i<plan.Length;i++)
            {
                var prefix=plan[..i];
                int comparisons=0;
                pilot?.BeforeHold(plan,i,images,bars,(_,deadlines)=>
                {
                    int value=50+(comparisons++==0?0:localGain);
                    return deadlines.Select(_=>new PaceObservation([.2],
                        [new("horizontal",5,15,100,5,value)])).ToArray();
                });
                Assert.Equal(prefix,plan[..i]);
                Assert.Equal(route[32..],plan[32..]);
                elapsed+=plan[i].Fields;
                while(images.Count<times.Length && times[images.Count]<=elapsed)
                {
                    int j=images.Count;
                    bool moved=first>=0 && i>=first;
                    bool corrected=pilot?.Changes.Count>0;
                    int delta=reverse && pilot?.Changes.Count==1 ? -offset : corrected ? 0 : offset;
                    int at=moved ? Math.Clamp(j+delta,0,times.Length-1) : j;
                    images.Add([ambiguous ? .02*(at%2) : .02*at]);
                    bars.Add(moved && missing ? [] :
                        [new("horizontal",5,15,100,5,50+j*7%16+(corrected?gain:0))]);
                }
            }
            Assert.Equal(960,elapsed);
            Assert.All(plan,p=>Assert.InRange(p.Fields,1,InputMacro.MaxDuration));
            return images.Zip(bars,(a,b)=>new PaceObservation(a,b)).ToArray();
        },learning:learning);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(-1)]
    public void ReplansAfterEditThenStopsWhenAligned(int offset)
    {
        var route=Route();
        var result=Run(route,offset,10);
        Assert.NotNull(result.Winner);
        var edit=Assert.Single(result.Winner.Adjustments);
        Assert.Equal(offset*24,edit.OffsetFields);
        Assert.True(edit.Index>result.Winner.Boundary);
        Assert.InRange(edit.Index,1,30);
        Assert.True(edit.Observations>=3);
        Assert.NotNull(result.Winner.ParentTrial);
        Assert.False(result.Trials[result.Winner.ParentTrial.Value].Accepted);
        Assert.InRange(result.Trials.Count(t=>t.ParentTrial!=null),1,2);
        Assert.All(route,s=>Assert.Equal(24,s.Fields));
    }

    [Theory]
    [InlineData(-8)]
    [InlineData(8)]
    public void NextSessionUsesIsolatedEffectsEvenWhenTheBranchFails(int localGain)
    {
        var route=Route();
        var memory=new AdjustmentMemory();
        var first=new AdjustmentSession("scope",memory);
        var cold=Run(route,1,-10,learning:first,localGain:localGain);
        Assert.Null(cold.Winner);
        Assert.NotEmpty(first.Pending);
        Assert.Empty(memory.Lessons);
        foreach(var lesson in first.Pending) memory.Learn(lesson);
        var second=new AdjustmentSession("scope",memory);
        var warm=Run(route,1,-10,learning:second);
        if(localGain>0) Assert.Contains(warm.Trials,t=>t.Supported>0);
        else
        {
            foreach(var t in cold.Trials.Where(t=>t.ParentTrial!=null))
                Assert.DoesNotContain(warm.Trials,w=>w.ParentTrial==t.ParentTrial &&
                    w.Adjustments.Any(a=>a.Index==t.Adjustments[0].Index));
        }
    }

    [Fact]
    public void RespondsToReversalOnlyVisibleInTheNewBranch()
    {
        var result=Run(Route(),1,10,reverse:true);
        Assert.Contains(result.Trials,t=>t.Adjustments.Length==2 &&
            t.Adjustments[0].OffsetFields==24 && t.Adjustments[1].OffsetFields==-24 &&
            t.Adjustments[1].Observations>=t.Adjustments[0].Observations+3);
    }

    [Fact]
    public void KeepsOriginalWhenFeedbackCostsProgress()
    {
        var route=Route();
        var result=Run(route,1,-10);
        Assert.Contains(result.Trials,t=>t.Adjustments.Length>0);
        Assert.Same(route,result.Plan);
        Assert.Null(result.Winner);
    }

    [Fact]
    public void SkipsUnchangedMissingOrAmbiguousObservations()
    {
        Assert.All(Run(Route(),0,10).Trials,t=>Assert.Null(t.ParentTrial));
        Assert.All(Run(Route(),1,10,missing:true).Trials,t=>Assert.Null(t.ParentTrial));
        Assert.All(Run(Route(),1,10,ambiguous:true).Trials,t=>Assert.Null(t.ParentTrial));
    }
}
