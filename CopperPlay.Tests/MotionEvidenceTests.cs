namespace CopperPlay.Tests;

public sealed class MotionEvidenceTests
{
    static int[] Frame(int pan,int x,int y,int seed=72)
    {
        const int w=160,h=96;
        var pixels=new int[w*h];
        var bg=new Random(31);
        for(int j=0;j<h;j++)
        for(int i=0;i<w;i++) pixels[j*w+(i+pan)%w]=bg.Next();
        if(x<0) return pixels;
        var sprite=new Random(seed);
        for(int j=0;j<20;j++)
        for(int i=0;i<24;i++) pixels[(j+y)*w+i+x+pan]=sprite.Next();
        return pixels;
    }

    static MotionEstimate Track(int dx,int dy,int pan=0,int seed=72)=>
        PredictiveControl.Measure(Frame(0,40,40,seed),Frame(pan,40+dx,40+dy,seed),
            Frame(pan*2,40+dx*2,40+dy*2,seed),160,2);

    [Fact]
    public void ScrollingAloneIsNotProgress()
    {
        var scene=PredictiveControl.Measure(Frame(0,-1,0),Frame(4,-1,0),Frame(8,-1,0),160,2);
        Assert.True(scene.Scrolling);
        Assert.False(scene.Reliable);
        var p=PredictiveControl.Evaluate("input","t",36,scene,Track(2,0));
        Assert.Equal("scroll only",p.Assessment);
        Assert.Equal(0,p.Advantage);
    }

    [Fact]
    public void ThinScrollingStripCannotEarnAcceleration()
    {
        int[] Strip(int dx)
        {
            var image=Frame(dx,-1,0);
            Array.Clear(image,160*14,image.Length-160*14);
            return image;
        }
        var m=PredictiveControl.Measure(Strip(0),Strip(3),Strip(6),160,2);
        Assert.True(m.Scrolling);
        Assert.Equal(0,PredictiveControl.Evaluate("pad","a",36,m,Track(1,0)).Advantage);
    }

    [Fact]
    public void SeparatesAccelerationFromBackdropDriftAndReversal()
    {
        var idle=Track(2,0,3);
        ControlPreview Check(MotionEstimate m)=>PredictiveControl.Evaluate("input","t",36,m,idle);
        var faster=Check(Track(5,0,4));
        Assert.Equal("aligned gain",faster.Assessment);
        Assert.True(faster.Advantage>0 && faster.Matched>=4);
        Assert.Equal(0,Check(Track(2,0,6)).Advantage,6);
        foreach(var m in new[]{Track(-5,0,2),Track(1,6,3)})
        {
            var p=Check(m);
            Assert.Equal("unstable",p.Assessment);
            Assert.True(p.Advantage<0);
            Assert.Equal(12,p.Feedback);
        }
        Assert.Equal("unmatched",Check(Track(6,0,2,42)).Assessment);
        var sparse=Check(Track(-5,0,2) with { Tracks=100000 });
        Assert.Equal("unmatched",sparse.Assessment);
        Assert.Equal(0,sparse.Advantage);
    }
}
