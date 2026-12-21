using CopperPlay;

namespace CopperPlay.Tests;

public sealed class RouteMapTests
{
    private static int[] Scene() => new int[640*400];
    private static void Paint(int[] scene,int x,int y,int width,int height,int color=7)
    {
        for (int row=y;row<y+height;row++) Array.Fill(scene,color,row*640+x,width);
    }

    private static RouteMap Map(int[] scene) => RouteMap.Observe(640,400,scene,scene,scene)!;

    [Fact]
    public void SeparatesSupportedStageFromOpenSpaceAndTracesSuccessiveRises()
    {
        var scene=Scene();
        Paint(scene,0,220,640,180);
        Paint(scene,192,208,80,12);
        Paint(scene,204,180,64,28);
        var route=Map(scene).Plan(new(110,214),new(246,170))!;
        var surface=Assert.IsType<SurfaceRoute>(route.Surface);
        Assert.Equal(new PixelPoint(190,218),surface.Staging);
        Assert.Equal(new PixelPoint(194,206),surface.Right[0].NextSurface);
        Assert.Equal(new PixelPoint(206,178),surface.Right[1].NextSurface);
        Assert.True(route.Open!.TargetCellReached);
        Assert.Equal(80,route.ClearPixels.Right);
        Assert.Equal("edge",surface.Left[0].Limit);
    }

    [Fact]
    public void ReportsDisconnectedAreaInsteadOfRoutingThroughWall()
    {
        var scene=Scene();
        Paint(scene,240,0,12,400);
        var open=Map(scene).Plan(new(130,98),new(310,98))!.Open!;
        Assert.False(open.TargetCellReached);
        Assert.Equal(new PixelPoint(238,98),open.Closest);
        Assert.Equal(new PixelPoint(242,98),open.DirectObstruction);
        Assert.Equal(open.Closest,Assert.Single(open.Waypoints));
    }

    [Fact]
    public void FindsDetourAndDoesNotCutDiagonalCorners()
    {
        var scene=Scene();
        Paint(scene,240,0,12,200);
        var route=Map(scene).Plan(new(130,98),new(310,98))!.Open!;
        Assert.True(route.TargetCellReached);
        Assert.Contains(route.Waypoints,p => p.Y>200);
        Assert.Equal(new PixelPoint(310,98),route.Waypoints[^1]);
        Paint(scene,0,200,240,200);
        var closed=Map(scene).Plan(new(130,98),new(310,310))!.Open!;
        Assert.False(closed.TargetCellReached);
    }

    [Fact]
    public void DiscontinuousSupportRequiresSeparateTransition()
    {
        var scene=Scene();
        Paint(scene,0,120,160,40);
        Paint(scene,188,120,200,40);
        var route=Map(scene).Plan(new(98,114),new(226,118))!;
        var gap=route.Surface!.Right[0];
        Assert.Equal("support ends",gap.Limit);
        Assert.Equal(new PixelPoint(158,118),gap.At);
        Assert.Equal(new PixelPoint(190,118),gap.NextSurface);
        Assert.Equal(gap.At,route.Surface.Staging);
        Assert.Null(route.Open!.DirectObstruction);
    }

    [Fact]
    public void LowCeilingDoesNotCreateAnImaginaryLanding()
    {
        var scene=Scene();
        Paint(scene,0,200,640,80);
        Paint(scene,200,140,80,60);
        Paint(scene,180,160,20,12);
        var limit=Map(scene).Plan(new(114,194),null)!.Surface!.Right[0];
        Assert.Equal("blocked",limit.Limit);
        Assert.Null(limit.NextSurface);
    }

    [Fact]
    public void IgnoresTemporaryOcclusionAndAbstainsOnCutsOrTexture()
    {
        var frame=Scene();
        Array.Fill(frame,23);
        var transient=frame.ToArray();
        Paint(transient,140,30,12,80);
        var route=RouteMap.Observe(640,400,transient,frame,frame)!.Plan(new(110,70),new(210,70))!;
        Assert.Null(route.Open!.DirectObstruction);
        Assert.Equal(new PixelPoint(210,70),Assert.Single(route.Open.Waypoints));
        Assert.Null(RouteMap.Observe(640,400,Scene(),frame,frame));
        Assert.Null(Map(Enumerable.Range(0,frame.Length).ToArray()).Plan(new(120,50),null));
        Assert.Null(Map(frame).Plan(new(-1,30),null));
    }

    [Fact]
    public void AcceptsNonDesktopRastersAndDoesNotRetainCallerBuffers()
    {
        int[] scene=new int[80*48];
        var map=RouteMap.Observe(80,48,scene,scene,scene)!;
        Array.Fill(scene,7);
        Assert.Equal(72,map.Plan(new(6,6))!.ClearPixels.Right);
        Assert.Null(map.Plan(new(80,6)));
        Assert.Throws<ArgumentOutOfRangeException>(() => RouteMap.Observe(79,48,scene,scene,scene));
        Assert.Throws<ArgumentException>(() => RouteMap.Observe(80,48,scene,scene,[]));
    }
}
