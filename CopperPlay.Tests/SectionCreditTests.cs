namespace CopperPlay.Tests;

public sealed class SectionCreditTests
{
    // A timing edit shifts the observations. A first response produces a
    // lasting gain, but the next response gives an early boost then a loss.
    static SectionSearchResult Search(AdjustmentSession session,bool gaps=false)
    {
        InputSegment[] route=Enumerable.Range(0,40).Select(i=>new InputSegment(
            [i%2==0?"a":"b"],24,0,0)).ToArray();
        return SectionSearch.Explore(route,30,0,(plan,times,pilot)=>
        {
            int elapsed=0,edits=0;
            bool displaced=false;
            List<double[]> images=[];
            List<Indicator[]> bars=[];
            for(int i=0;i<plan.Length;i++)
            {
                pilot?.BeforeHold(plan,i,images,bars,(_,_)=>throw new Exception("short probe"));
                if(plan[i].Fields!=24) displaced=true;
                if(!DemonstrationPolicy.Same(plan[i],route[i])) edits++;
                elapsed+=plan[i].Fields;
                while(images.Count<times.Length && times[images.Count]<=elapsed)
                {
                    int j=images.Count;
                    int offset=!displaced || j>=29 ? 0 : edits==0 ? 1 : edits==1 ? -1 : 0;
                    images.Add([.02*(j+offset)]);
                    int bonus=!displaced || edits==0 ? 0 : edits==1 ? 8 : j<29 ? 10 : -16;
                    bars.Add(gaps && edits>0 && j>=29 ? [] :
                        [new("horizontal",5,15,100,5,50+j*7%16+bonus)]);
                }
            }
            Assert.Equal(960,elapsed);
            Assert.Equal(route[30..],plan[30..]);
            return images.Zip(bars,(a,b)=>new PaceObservation(a,b)).ToArray();
        },learning:session);
    }

    [Fact]
    public void IsolatesLongTermEffectsAndSelectsAnIntermediatePlan()
    {
        var memory=new AdjustmentMemory();
        var session=new AdjustmentSession("section",memory) {SectionWide=true};
        var result=Search(session);
        Assert.Equal("prefix",result.Winner!.Strategy);
        Assert.Single(result.Winner.Adjustments);
        Assert.Contains(result.Trials,t=>t.Adjustments.Length==2 && !t.Accepted);
        foreach(var trial in result.Trials.Where(t=>t.ComparedWith!=null))
            Assert.Equal(trial.Adjustments.Length-1,result.Trials[trial.ComparedWith!.Value].Adjustments.Length);
        Assert.Empty(memory.Lessons);
        foreach(var lesson in session.Pending) memory.Learn(lesson);
        Assert.Contains(memory.Lessons,l=>l.RemainingFields>l.Context.Duration && memory.Advice(l.Context)>0);
        Assert.Contains(memory.Lessons,l=>l.Exit<0 && memory.Advice(l.Context)<0);
        var warm=Search(new("section",memory) {SectionWide=true});
        Assert.Contains(warm.Trials,t=>t.Supported>0 && t.Avoided>0);
        Assert.NotNull(warm.Winner);
    }

    [Fact]
    public void MissingTailCannotEstablishLongTermGain()
    {
        var learning=new AdjustmentSession("section",new()) {SectionWide=true};
        Search(learning,true);
        Assert.Empty(learning.Pending);
    }
}
