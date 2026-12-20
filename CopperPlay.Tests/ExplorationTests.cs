namespace CopperPlay.Tests;

public sealed class ExplorationTests
{
    [Fact]
    public void RepetitionDependsOnMethodAndRegion()
    {
        StrategyAttempt first=new("inspect",new(10,30));
        StrategyAttempt nearby=new("inspect",new(13,27));
        Assert.Null(Exploration.Stalled([first,nearby],2));
        Assert.Null(Exploration.Stalled([first,nearby with { Method="bypass" }],3));
        Assert.Equal(nearby,Exploration.Stalled([first,nearby],3));
        Assert.Throws<ArgumentOutOfRangeException>(() => Exploration.Stalled([], -1));
    }

    [Fact]
    public void DiscoversPersistentFeaturesAndAvoidsStalledTargets()
    {
        int[] pixels=new int[160*96];
        for (int y=24;y<36;y++) Array.Fill(pixels,5,y*160+100,12);
        var map=RouteMap.Observe(160,96,pixels,pixels,pixels)!;
        var origin=new PixelPoint(42,46);
        var candidates=map.Discover(origin,[],12);
        Assert.Equal(candidates,map.Discover(origin,[],12));
        var feature=Assert.Single(candidates,c => c.Evidence=="isolated feature");
        Assert.Equal(new PixelPoint(106,30),feature.Position);
        Assert.True(feature.GridSteps>0);
        Assert.DoesNotContain(map.Discover(origin,[],12,p => p==feature.Position),c => c==feature);
        StrategyAttempt failed=new("approach",feature.Position);
        var revised=map.Discover(origin,[failed,failed],12);
        Assert.NotEmpty(revised);
        Assert.DoesNotContain(revised,c => Exploration.Nearby(c.Position,feature.Position,12));
        var clear=new int[pixels.Length];
        Assert.DoesNotContain(RouteMap.Observe(160,96,pixels,clear,clear)!.Discover(origin,[],12),
            c => c.Evidence=="isolated feature");
    }

    [Fact]
    public void UnconnectedObjectsAreExcluded()
    {
        int[] pixels=new int[160*96];
        for (int y=0;y<96;y++) Array.Fill(pixels,1,y*160+76,8);
        var candidates=RouteMap.Observe(160,96,pixels,pixels,pixels)!.Discover(new(30,40),[],10);
        Assert.NotEmpty(candidates);
        Assert.All(candidates,c => Assert.True(c.Approach.X<76));
    }
}
