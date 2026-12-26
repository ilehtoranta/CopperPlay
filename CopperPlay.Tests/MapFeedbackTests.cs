namespace CopperPlay.Tests;

public class MapFeedbackTests
{
    static readonly string Scope=new('A',64);
    static CourseFrame Frame(int seed)
    {
        var rng=new Random(seed);
        var colors=Enumerable.Range(0,96).Select(i=>rng.Next(1<<24)).ToArray();
        return new(Enumerable.Range(0,6144).Select(i=>colors[i/768*12+i%96/8]).ToArray());
    }
    static CourseFrame[] Route()=>Enumerable.Range(0,48).Select(i=>Frame(i%6+i/24*6)).ToArray();

    [Fact]
    public void RepeatedViewsAreOnePlaceAndProgressRequiresConsensus()
    {
        var path=Route();
        var map=new MapFeedback(Scope,path,[0,24]);
        PlaceProgress? last=null;
        for(int i=0;i<36;i++) last=map.Observe(Scope,i*8,path[i%6]);
        Assert.True(last!.Stuck);
        Assert.Equal(0,last.Best);
        Assert.Equal(0,map.Observe(Scope,288,path[24]).Best);
        for(int i=1;i<15;i++) last=map.Observe(Scope,288+i*8,path[24+i]);
        Assert.Equal(24,last!.Best);
        Assert.False(last.Stuck);
        for(int i=0;i<28;i++) last=map.Observe(Scope,408+i*8,path[i%6]);
        Assert.Equal(0,last!.At);
        Assert.Equal(24,last.Best);
        Assert.True(last.Stuck);
        Assert.False(map.Observe(Scope,900,path[0]).Stuck);
        Assert.Throws<ArgumentException>(()=>map.Observe(new string('F',64),908,path[1]));
    }

    [Fact]
    public void AmbiguousLocationsNeverTriggerRecovery()
    {
        var path=Route();
        Array.Copy(path,0,path,24,24);
        var map=new MapFeedback(Scope,path,[0,24]);
        for(int i=0;i<60;i++)
        {
            var reading=map.Observe(Scope,i*8,path[i%6]);
            Assert.False(reading.Stuck);
            Assert.Null(reading.At);
        }
        Assert.Throws<ArgumentException>(()=>new MapFeedback(Scope,path,[0,24,24]));
    }

    [Fact]
    public void ANewPlaceImmediatelyReleasesTheOverride()
    {
        var origin=new PracticePoint(Scope,0,0,null);
        var pilot=new PracticeSession(Scope,origin,8);
        pilot.Begin(Scope,new(400,10));
        var stall=new PlaceProgress("tracked",0,0,180,true);
        var next=new PlaceProgress("tracked",24,24,0,false);
        Assert.Equal(new SearchEffort(6,3),pilot.Effort(Scope,[origin],0,0,location:stall));
        Assert.Equal(new SearchEffort(2,1),pilot.Effort(Scope,[origin],0,0,location:next));
    }
}
