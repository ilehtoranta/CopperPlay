namespace CopperPlay.Tests;

public sealed class RouteAlignmentTests
{
    static byte[] Frame(int value)=>Enumerable.Repeat((byte)value,DemonstrationPolicy.Size).ToArray();
    static PerformanceMemory Route()=>new("start","objective","proof",
        Enumerable.Range(0,20).Select(i=>new DemonstrationStep(new([i==0?"a":i==1?"b":"c"],10,0,0),$"f{i}")).ToArray());

    static DemonstrationPolicy Policy()=>new("route",0,Enumerable.Range(0,20).Select(i=>Frame(10*i)).ToArray(),
        [new(4,0,1,Frame(42),.1,.02),new(4,1,0,Frame(38),.1,.02),
         new(7,0,1,Frame(72),.1,.02),new(7,1,0,Frame(68),.1,.02)]);

    static int Track(RouteAlignment alignment,PerformanceMemory route,DemonstrationPolicy policy,int lag)
    {
        for(int i=10;i<13;i++)
            Assert.Equal(i,alignment.Locate(route,policy,i,policy.Frames[i-1-lag]));
        return alignment.Locate(route,policy,13,policy.Frames[12-lag]);
    }

    [Fact]
    public void RecoversLagWithoutRepeatingAnUnboundedSection()
    {
        var alignment=new RouteAlignment();
        var route=Route();
        var policy=Policy();
        Assert.Equal(13,Track(alignment,route,policy,0));
        Assert.Equal(10,Track(alignment,route,policy,3));
        Assert.Equal(30,alignment.RecoveredFields);
        for(int i=0;i<20;i++) Track(alignment,route,policy,3);
        Assert.Equal(13,Track(alignment,route,policy,3));
        Assert.InRange(alignment.RecoveredFields,30,3*InputMacro.MaxDuration);
    }

    [Fact]
    public void RejectsStaleViewsUnlearnedInputsAndCrossingObjectives()
    {
        var route=Route();
        var policy=Policy();
        var alignment=new RouteAlignment();
        for(int i=9;i<=13;i++) Assert.Equal(i,alignment.Locate(route,policy,i,Frame(60)));
        Assert.Equal(13,Track(alignment,route with {Earlier=[new("prior","proof",9,"f8")]},policy,3));
        route.Steps[12]=new(new(["event"],10,0,0),"f12");
        Assert.Equal(13,Track(alignment,route,policy,3));
        route.Steps[12]=new(new(["c"],10,2,0),"f12");
        Assert.Equal(13,Track(alignment,route,policy,3));
        Assert.Equal(0,alignment.RecoveredFields);
    }

    [Fact]
    public void ShortenedInputRequiresIndependentReciprocalEvidence()
    {
        var route=Route();
        var policy=Policy();
        var last=route.Steps[0].Input with {Fields=5};
        int Choose(DemonstrationPolicy p)=>p.Decide(route,16,Frame(177),last)!.Donor;
        Assert.Equal(1,Choose(policy));
        Assert.Equal(16,Choose(policy with {Lessons=policy.Lessons[..3]}));
        Assert.Equal(16,Choose(policy with {Lessons=[..policy.Lessons[..2],..policy.Lessons[..2]]}));
        Assert.Null(policy.Decide(route,16,Frame(255),last));
    }
}
