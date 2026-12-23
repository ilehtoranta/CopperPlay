namespace CopperPlay.Tests;

public sealed class ConnectedRouteTests
{
    static PerformanceMemory Route()=>new("start","objective","proof",
        Enumerable.Range(0,10).Select(i=>new DemonstrationStep(new([i%2==0?"a":"b"],40,0,0),i.ToString())).ToArray());

    static PaceSample[] Pace(double first,double second,bool scroll=false)=>Enumerable.Range(0,8)
        .Select(i=>new PaceSample(new(i<4?first:second,1,0,1,10){Scrolling=scroll})).ToArray();

    [Fact]
    public void PrefersJointSteeringThatMaintainsMotionOverEarlyBurst()
    {
        var route=Route();
        PaceSample[] WithExit(double a,double b)=>[..Pace(a,b),..Pace(1,1).Take(2)];
        var reference=new RouteTrial(new("ref",0,0,0),0,WithExit(1,1));
        int calls=0;
        var chosen=RouteRefinement.SearchConnected(route,"key",0,reference,plan=>
        {
            calls++;
            int edits=plan.Donors.Where((d,i)=>d!=i).Count();
            return reference with { Pace=edits==2 ? WithExit(1.1,1.1) : WithExit(2,.6) };
        });
        Assert.InRange(calls,3,10);
        Assert.NotNull(chosen);
        Assert.Contains(Enumerable.Range(0,4),i=>chosen.Donors![i]!=i);
        Assert.Contains(Enumerable.Range(4,4),i=>chosen.Donors![i]!=i);
        Assert.True(chosen.Durations.Sum()<320);
        Assert.Null(RouteRefinement.SearchConnected(route,"key",0,reference,_=>reference with { FirstError=.3 }));
        Assert.Null(RouteRefinement.SearchConnected(route,"key",0,reference,_=>reference with { Pace=WithExit(.3,.4) }));
        var cautious=RouteRefinement.SearchConnected(route,"key",0,reference,p=>
            reference with {Pace=[..Pace(2,2),..Pace(1,1,true).Take(2)]});
        Assert.Equal(Enumerable.Range(0,8),cautious!.Donors);
    }

    [Fact]
    public void IgnoresScrollingAndUsesRepeatedIndicatorReadings()
    {
        int[] fields=Enumerable.Repeat(30,8).ToArray();
        var a=Pace(1,1);
        var b=Pace(2,2,true);
        Assert.Equal(0,RouteRefinement.Sustained(a,b,fields));
        for(int i=0;i<8;i++)
        {
            a[i]=a[i] with {Gauge=100};
            b[i]=b[i] with {Gauge=110};
        }
        Assert.Equal(.1,RouteRefinement.Sustained(a,b,fields),6);
        Assert.True(RouteRefinement.Sustained([..a,a[0],a[1]],
            [..b,b[0],b[1] with {Gauge=60}],[..fields,30,30])<-.12);
    }

    [Fact]
    public void SmallNewSignalCannotDisappearIntoGlobalImageError()
    {
        int[] empty=new int[256*160];
        var finish=empty.ToArray();
        for(int x=20;x<60;x++) finish[16*256+x]=0xffffff;
        Assert.True(RouteRefinement.Error(finish,empty)<.01);
        Assert.False(RouteRefinement.PreservesDetail(empty,empty,finish,empty,256));
        Assert.True(RouteRefinement.PreservesDetail(empty,empty,finish,finish,256));
        Assert.True(RouteRefinement.PreservesDetail(empty,finish,finish,empty,256));
    }

    [Fact]
    public void RefusesToCrossProtectedOrPointerSection()
    {
        var route=Route();
        Assert.True(RouteRefinement.Connected(route,RouteRefinement.Windows(route,0),0));
        Assert.False(RouteRefinement.Connected(route,RouteRefinement.Windows(route,1),0));
        route.Steps[4]=new(new([],4,2,0),"4");
        Assert.False(RouteRefinement.Connected(route,RouteRefinement.Windows(route,0),0));
    }
}
