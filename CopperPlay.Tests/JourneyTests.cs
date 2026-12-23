namespace CopperPlay.Tests;

public sealed class JourneyTests
{
    static PaceRun Run(string id,int duration)=>new(id,"scope",
        Enumerable.Range(0,12).Select(i=>new PaceAnchor(i*duration,[i*.1],new([id],duration,0,0))).ToArray());

    [Fact]
    public void ComparesLocationsNotStepCountsAndLeavesRoomForNewActions()
    {
        var fast=Run("fast",30);
        var slow=Run("slow",50);
        var path=Journey.Best([slow,fast],"scope",[0])!;
        Assert.Equal("fast",path.Source);
        Assert.Equal(140,path.Lead);
        Assert.Equal(270,path.Fields);
        Assert.True(path.Path.Length<fast.Anchors.Length-1);
        Assert.Null(Journey.Best([slow,fast],"other",[0]));
        Assert.Null(Journey.Best([slow,fast],"scope",[.2]));
        Assert.Null(Journey.Best([slow,slow],"scope",[0]));
        var sampled=fast with {Anchors=fast.Anchors.Where((_,i)=>i!=4).ToArray()};
        Assert.Null(Journey.Best([slow,sampled],"scope",[0]));
    }

    [Fact]
    public void RejectsRepeatsReversalsAndDifferentFinalApproaches()
    {
        var a=Run("fast",30);
        var b=Run("slow",60);
        var loop=b with {Anchors=b.Anchors.Select((p,i)=>p with {Picture=[.1*(i%3)]}).ToArray()};
        Assert.Null(Journey.Best([a,loop],"scope",[0]));
        var reverse=b with {Anchors=b.Anchors.Select((p,i)=>p with {Picture=[i==0?0:1.2-.1*i]}).ToArray()};
        Assert.Null(Journey.Best([a,reverse],"scope",[0]));
        var images=a.Anchors.Skip(1).Select(p=>p.Picture).ToArray();
        Assert.True(Journey.Tracks(a.Anchors,images));
        images[^2]=[.95];
        Assert.False(Journey.Tracks(a.Anchors,images));
    }

    [Fact]
    public void ProtectsStrongestPairAcrossUnrelatedFailures()
    {
        var progress=new PartialProgress();
        progress.Runs.AddRange([Run("a",30),Run("b",60)]);
        for(int i=0;i<20;i++)
            progress.Learn(i.ToString(),"other",Enumerable.Range(0,8)
                .Select(j=>new ControlTransition([0,0],new([],10,0,0),[0])).ToArray());
        Assert.Equal(PartialProgress.Limit,progress.Runs.Count);
        Assert.Equal("a",Journey.Best(progress.Runs,"scope",[0])!.Source);
    }

    [Fact]
    public void PenalizesRepeatedLossAcrossTheHandoffWithoutCountingCameraPan()
    {
        MotionEstimate stable=new(2,2,0,1,6);
        var slow=stable with {Speed=1};
        var pan=slow with {Scrolling=true};
        Assert.Equal(.5,Journey.MomentumLoss([stable,stable],[slow,slow]));
        Assert.Equal(0,Journey.MomentumLoss([stable,stable],[slow,pan]));
        Assert.Equal(1,Journey.MomentumLoss([stable,stable],[stable with {X=-2},stable with {X=-2}]));
    }

    [Fact]
    public void PracticeRotatesEditsAndPreservesExitAndPointerImpulses()
    {
        var plan=Run("a",30).Anchors.Select(a=>a.Input).ToArray();
        var one=Journey.Experiments(plan,0).First();
        var two=Journey.Experiments(plan,1).First();
        Assert.False(one.SequenceEqual(two));
        Assert.Equal(plan[^2..],one[^2..]);
        Assert.True(one.Sum(p=>p.Fields)<plan.Sum(p=>p.Fields));
        plan[0]=plan[0] with {X=1};
        Assert.Empty(Journey.Experiments(plan,0));
    }
}
