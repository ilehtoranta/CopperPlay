namespace CopperPlay.Tests;

public sealed class DemonstrationPolicyTests
{
    static byte[] Frame(byte value)=>Enumerable.Repeat(value,DemonstrationPolicy.Size).ToArray();
    static PerformanceMemory Route()=>new("o","goal","proof",
        Enumerable.Range(0,20).Select(i=>new DemonstrationStep(new([i==0?"a":i==1?"b":"c"],10,0,0),"image")).ToArray());

    [Fact]
    public void LearnsCorrectionFromDifferentLocationAndRejectsUnsupportedActions()
    {
        var route=Route();
        var policy=new DemonstrationPolicy("key",0,Enumerable.Range(0,20).Select(_=>Frame(100)).ToArray(),
            [new(4,0,1,Frame(110),.1,.02)]);
        var choice=policy.Decide(route,13,Frame(111),route.Steps[0].Input);
        Assert.True(choice!.Correcting);
        Assert.Equal(1,choice.Donor);
        Assert.False(policy.Decide(route,13,Frame(111),route.Steps[12].Input)!.Correcting);
        Assert.Null(policy.Decide(route,13,Frame(240),route.Steps[0].Input));
        Assert.Null(policy.Decide(route,13,Frame(110),new([],10,1,0)));
        var weak=policy with {Lessons=[policy.Lessons[0] with {Corrected=.099}]};
        Assert.False(weak.Decide(route,13,Frame(111),route.Steps[0].Input)!.Correcting);
    }

    [Fact]
    public void JointObservationSeparatesIdenticalFramesAndUnknownScenes()
    {
        var policy=new DemonstrationPolicy("key",4,[Frame(10),Frame(120),Frame(210),Frame(120),Frame(0)],[]);
        Assert.Equal(6,policy.Imitate(Frame(10),Frame(120)));
        Assert.Equal(8,policy.Imitate(Frame(210),Frame(120)));
        Assert.Null(policy.Imitate(Frame(255),Frame(255)));
        Assert.Null(policy.Imitate(Frame(10),Frame(120),5));
    }

    [Fact]
    public void TrainingSkipsPointerWindowsAndReservesUnseenStates()
    {
        var route=Route();
        route.Steps[9]=new(new([],4,1,0),"picture");
        var sites=DemonstrationPolicy.Sites(route,0);
        Assert.DoesNotContain(sites,i=>i<=9 && i+3>=9);
        var train=DemonstrationPolicy.TrainingSites(sites);
        Assert.NotEmpty(train);
        Assert.NotEmpty(sites.Except(train));
        Assert.True(DemonstrationPolicy.TrainingSites(Enumerable.Range(0,500).ToArray()).Length<=12);
        Assert.Empty(DemonstrationPolicy.Sites(route,10));
    }

    [Fact]
    public void RequiresTwoConsistentViewsForShortTimingOffset()
    {
        var route=Route();
        var frames=Enumerable.Range(0,20).Select(_=>Frame(0)).ToArray();
        frames[8]=Frame(90);
        frames[9]=Frame(180);
        var policy=new DemonstrationPolicy("key",0,frames,[]);
        Assert.Null(policy.Decide(route,12,Frame(180),route.Steps[11].Input,Frame(220)));
        Assert.NotNull(policy.Decide(route,12,Frame(180),route.Steps[11].Input,Frame(90)));
        Assert.Null(policy.Decide(route,18,Frame(180),route.Steps[17].Input,Frame(90)));
    }

    [Fact]
    public void StableEndingCanContinueOnlyUntilSignalOrLimit()
    {
        int[] empty=new int[DemonstrationPolicy.FinishWidth*DemonstrationPolicy.FinishHeight];
        int[] end=empty.ToArray();
        for(int i=30;i<95;i++) end[i]=0xffffff;
        var policy=new DemonstrationPolicy("route",0,[],[],[empty,empty,end]);
        var route=Route();
        Assert.Equal(10,policy.FollowThrough(route,empty,0)!.Fields);
        Assert.Equal(1,policy.FollowThrough(route,empty,InputMacro.MaxDuration-1)!.Fields);
        Assert.Null(policy.FollowThrough(route,empty,InputMacro.MaxDuration));
        Assert.Null(policy.FollowThrough(route,end,0));
        Assert.Null((policy with {Finish=[empty,empty,empty]}).FollowThrough(route,empty,0));
        route.Steps[^2]=route.Steps[0];
        Assert.Null(policy.FollowThrough(route,empty,0));
    }

    [Theory]
    [InlineData(true,1)]
    [InlineData(false,1)]
    [InlineData(true,-1)]
    [InlineData(false,-1)]
    public void TransfersResidualDirectionAcrossScenesWithoutRehearsal(bool horizontal,int sign)
    {
        byte[] Scene(int origin,double shift)=>Enumerable.Range(0,DemonstrationPolicy.Size)
            .Select(i=>(byte)(120+40*Math.Sin(((horizontal ? i%32 : i/32)-origin-shift)*.6))).ToArray();
        var route=Route();
        route.Steps[13]=new(new(["a"],3,0,0),"image");
        var frames=Enumerable.Range(0,20).Select(i=>Scene(i,0)).ToArray();
        var policy=new DemonstrationPolicy("key",0,frames,
            [new(4,0,1,Scene(4,.2*sign),.1,.02),new(4,1,0,Scene(4,-.2*sign),.1,.02)]);
        var current=Scene(12,.3*sign);
        var previous=Scene(11,.25*sign);
        int Choose(DemonstrationPolicy p,byte[] before)=>p.Decide(route,13,current,route.Steps[12].Input,before)!.Donor;
        Assert.Equal(4,Choose(policy,previous));
        Assert.Equal(13,Choose(policy,frames[11]));
        Assert.Equal(13,Choose(policy,Scene(11,-.25*sign)));
        Assert.Equal(13,Choose(policy with {Lessons=[policy.Lessons[0]]},previous));
        Assert.Equal(13,Choose(policy with {Lessons=[policy.Lessons[0],policy.Lessons[1] with
            {Observed=policy.Lessons[0].Observed}]},previous));
        route.Steps[13]=route.Steps[0];
        Assert.Equal(13,Choose(policy,previous));
    }

    [Fact]
    public void ObservationUsesAllSpatialBlocks()
    {
        var raster=Enumerable.Repeat(0xffffff,320*200).ToArray();
        Assert.Equal(Frame(255),DemonstrationPolicy.Encode(raster,320,200));
        Assert.Equal(1,DemonstrationPolicy.Distance(Frame(255),Frame(0)));
        Assert.Throws<ArgumentException>(()=>DemonstrationPolicy.Encode(raster,320,100));
    }
}
