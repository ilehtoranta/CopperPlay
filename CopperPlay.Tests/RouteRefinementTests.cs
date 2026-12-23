namespace CopperPlay.Tests;

public sealed class RouteRefinementTests
{
    private static PerformanceMemory Route()=>new("start","end","proof",
        Enumerable.Range(0,18).Select(i=>new DemonstrationStep(new(["a"],40,0,0),i.ToString())).ToArray(),
        [new("prior","proof",5,"4")]);

    [Fact]
    public void ProtectsSetupEarlierCheckpointPointerAndFollowThrough()
    {
        var route=Route();
        Assert.Equal(new[]{12,8},RouteRefinement.Windows(route,0));
        Assert.Equal(new[]{12},RouteRefinement.Windows(route,9));
        route.Steps[14]=new(new([],40,1,0),"14");
        Assert.Equal(new[]{8},RouteRefinement.Windows(route,0));
        Assert.Empty(RouteRefinement.Windows(route,9));
    }

    [Fact]
    public void RejectsDriftAtEachHorizonAndKeepsOriginal()
    {
        var route=Route();
        int calls=0;
        var winner=RouteRefinement.Search(route,"id",12,d=>++calls switch
        {
            1=>new("join",.5,0,0),
            2=>new("later",0,.5,0),
            3=>new("valid",0,0,0),
            4=>new("invalid",double.NaN,0,0),
            5=>new("fast",0,0,.4),
            _=>new("slower",0,0,0)
        });
        Assert.Equal("valid",winner!.Finish);
        Assert.Equal(new[]{40,40,30,40},winner.Durations);
        Assert.Equal(720,route.Duration());
        Assert.Null(RouteRefinement.Search(route,"id",12,d=>new("bad",0,0,1)));
        Assert.Throws<OperationCanceledException>(()=>RouteRefinement.Search(route,"id",12,
            d=>throw new Exception(),new CancellationToken(true)));
    }

    [Fact]
    public void MeasuresRgbWithoutAlpha()
    {
        Assert.Equal(0,RouteRefinement.Error([0],[unchecked((int)0xff000000)]));
        Assert.Equal(.5,RouteRefinement.Error([0,0],[0xffffff,0]));
        Assert.Throws<ArgumentException>(()=>RouteRefinement.Error([1],[]));
    }
}
