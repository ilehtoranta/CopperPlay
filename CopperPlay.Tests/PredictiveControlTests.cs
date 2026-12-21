namespace CopperPlay.Tests;

public sealed class PredictiveControlTests
{
    private static int[] Frame(int offset)
    {
        var random=new Random(412);
        var image=new int[160*96];
        for(int y=15;y<70;y++)
        for(int x=32;x<90;x++)
            image[y*160+x+offset]=random.Next();
        return image;
    }

    [Fact]
    public void MeasuresSpeedAndReversalAgainstEqualTimeBaseline()
    {
        var steady=PredictiveControl.Measure(Frame(0),Frame(6),Frame(12),160,3);
        var reverse=PredictiveControl.Measure(Frame(0),Frame(6),Frame(0),160,3);
        Assert.True(steady.Reliable && reverse.Reliable);
        Assert.Equal(2,steady.Speed);
        Assert.Equal(2,steady.X);
        Assert.Equal(0,steady.Y);
        Assert.Equal(-2,reverse.X);
        Assert.True(steady.Stability>.99);
        Assert.True(reverse.Stability<.01);
        var correction=PredictiveControl.Evaluate("input","object",36,reverse,steady);
        Assert.Equal(12,correction.Feedback);
        Assert.True(correction.Advantage<0);
        Assert.Equal(0,PredictiveControl.Evaluate("input","object",36,steady,steady).Advantage);
    }

    [Fact]
    public void UnknownMovementDoesNotEarnProgress()
    {
        var unknown=PredictiveControl.Measure(Frame(0),Frame(0),Frame(0),160,3);
        Assert.False(unknown.Reliable);
        var preview=PredictiveControl.Evaluate("pad","button",36,unknown,unknown);
        Assert.Equal(0,preview.Advantage);
        Assert.Equal(12,preview.Feedback);
        Assert.Throws<ArgumentException>(()=>PredictiveControl.Measure([],[],[1],160,1));
    }

    [Fact]
    public void GoalDirectionCanFavorAStableTurnOverFasterMotion()
    {
        var idle=new MotionEstimate(1,1,0,1,12);
        var fast=new MotionEstimate(2,2,0,1,12);
        var turn=new MotionEstimate(1,0,1,1,12);
        PixelPoint goal=new(0,10);
        Assert.True(PredictiveControl.Evaluate("pad","b",36,turn,idle,goal).Advantage>
            PredictiveControl.Evaluate("pad","a",36,fast,idle,goal).Advantage);
    }

    [Fact]
    public void SearchChoosesShortFeedbackAfterUnstablePreviewAndChargesAllCopies()
    {
        var s=EpisodeSearch<int>.Start(new([],["end"],""));
        var n=s.Positions[0];
        Experiment<int> Input(int fields)=>new("pad","axis",fields.ToString(),[fields])
            {Hold=new(fields,["axis"])};
        n.Choices=[Input(36),Input(12)];
        var idle=new MotionEstimate(1,1,0,1,12);
        n.Previews=[new("wait","time",36,idle,0,36),
            PredictiveControl.Evaluate("pad","axis",36,new(1,-1,0,0,10),idle)];
        Assert.Equal(2,s.Transitions);
        Assert.Equal(0,s.Next(new(20,1000,10,5),out var decision));
        Assert.Equal(12,decision!.Action.Hold!.Fields);
        Assert.Equal(-1,s.Next(new(2,1000,10,5),out _));
    }
}
