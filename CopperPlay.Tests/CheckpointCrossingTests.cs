namespace CopperPlay.Tests;

public sealed class CheckpointCrossingTests
{
    static CrossingFrame[] Frames(params int[] seen)=>Enumerable.Range(0,12)
        .Select(i=>new CrossingFrame(80+i*10,seen.Contains(i)?["Checkpoint reached!"]:[],"banner")).ToArray();

    [Fact]
    public void RequiresFreshRepeatedAnnouncementAndClearance()
    {
        Assert.Equal(new CheckpointCrossing(100,110,140,180),CrossingLearning.Detect(Frames(3,6),100));
        Assert.Null(CrossingLearning.Detect(Frames(1,3,6),100));
        Assert.Null(CrossingLearning.Detect(Frames(3),100));
        Assert.Null(CrossingLearning.Detect(Frames(3,9),100));
        Assert.Null(CrossingLearning.Detect(Frames(3,4,6,8,10),100));
        var menu=Frames();
        menu[3]=new(110,["Load checkpoint"]);
        menu[4]=new(120,["Load checkpoint"]);
        Assert.Null(CrossingLearning.Detect(menu,100));
        Assert.Null(CrossingLearning.Detect(Frames(3,4).Reverse().ToArray(),100));
    }

    static ExtendedResult Reference(bool active)
    {
        var running=new ContinuationEvidence(ContinuationState.Playing,5,5,5);
        var stopped=new ContinuationEvidence(ContinuationState.LikelyFailure,0,0,0);
        return new([],null)
        {
            ReferenceEvidence=[running,active?running:stopped],
            SurvivingReference=Enumerable.Repeat(new InputSegment(["a"],40,0,0),7).ToArray()
        };
    }

    [Fact]
    public void StoresVisibleBannerOnlyAfterReplayingThroughClearance()
    {
        int calls=0;
        var learned=CrossingLearning.Learn(Reference(true),100,p=>
        {
            calls++;
            return new(p.Select((a,i)=>new DemonstrationStep(a,i.ToString())).ToArray(),Frames(3,6));
        });
        Assert.Equal(2,calls);
        Assert.Equal(4,learned!.Steps.Length);
        Assert.Equal(140,learned.Steps.Sum(s=>s.Input.Fields));
        Assert.Equal("banner",learned.Steps[^1].Outcome);
        Assert.Equal(180,learned.Crossing.Cleared);
        Assert.Null(CrossingLearning.Learn(Reference(false),100,_=>throw new Exception()));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void DivergenceOrUnrepeatableBannerRejectsRoute(bool divergence)
    {
        int calls=0;
        var result=CrossingLearning.Learn(Reference(true),100,p=>
        {
            calls++;
            var steps=p.Select((a,i)=>new DemonstrationStep(a,i.ToString())).ToArray();
            if(calls==2 && divergence) steps[^1]=steps[^1] with {Outcome="changed"};
            return new(steps,calls==2 && !divergence?Frames():Frames(3,6));
        });
        Assert.Null(result);
    }

    [Fact]
    public void ValidatesParentBeforeLearningDetour()
    {
        var r=Reference(true);
        var plan=r.SurvivingReference!;
        var parent=new ExtendedTrial(plan[..5],null,100,20,new(0,0,false),0,false)
            {Evidence=r.ReferenceEvidence[0]};
        var child=parent with {Plan=plan,ExtraFields=180,Parent=0};
        var branches=new ExtendedResult([parent,child],null);
        Assert.NotNull(CrossingLearning.Learn(branches,100,p=>
            new(p.Select(a=>new DemonstrationStep(a,"same")).ToArray(),Frames(3,6))));
        var changed=plan.ToArray();
        changed[0]=new(["b"],40,0,0);
        branches.Trials[1]=child with {Plan=changed};
        Assert.Null(CrossingLearning.Learn(branches,100,_=>throw new Exception()));
    }
}
