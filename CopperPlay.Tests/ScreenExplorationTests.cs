using CopperPlay;
namespace CopperPlay.Tests;

public class ScreenExplorationTests
{
    [Fact]
    public void RepeatedReturnToSameSceneTemporarilyRemovesInput()
    {
        var g=new RepetitionGuard();
        int[] a=new int[6144], b=Enumerable.Repeat(0x77bb33,6144).ToArray();
        for(int i=0;i<3;i++)
        {
            g.Observe("up",a);
            g.Observe("down",b);
        }
        Assert.Equal(new[]{"down"},g.Candidates(a,["up","down"]));
        Assert.Equal(new[]{"up"},g.Candidates(b,["up","down"]));
        Assert.Equal(new[]{"up"},g.Candidates(a,["up"]));
        for(int i=0;i<24;i++) g.Observe("down",b);
        Assert.Contains("up",g.Candidates(a,["up","down"]));
    }

    [Fact]
    public void DistinctScenesRetainDirectionAndEqualCountsNeverEmptyMenu()
    {
        var g=new RepetitionGuard();
        for(int i=0;i<10;i++)
        {
            var a=Enumerable.Repeat(i*0x101010,6144).ToArray();
            Assert.Contains("forward",g.Candidates(a,["forward","turn"]));
            g.Observe("forward",a);
        }
        int[] flat=new int[6144];
        for(int i=0;i<6;i++) g.Observe(i%2==0?"a":"b",flat);
        Assert.NotEmpty(g.Candidates(flat,["a","b"]));
    }

    [Fact]
    public void FindsOffGridButton()
    {
        int[] rgb=new int[6144];
        Assert.Empty(ScreenTargets.Find(rgb,96,64));
        for(int y=16;y<22;y++) Array.Fill(rgb,0xffffff,y*96+56,13);
        var p=Assert.Single(ScreenTargets.Find(rgb,96,64));
        Assert.InRange(p.X,60,64);
        Assert.InRange(p.Y,17,20);
    }
}
