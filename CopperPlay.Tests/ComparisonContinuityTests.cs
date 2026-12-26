namespace CopperPlay.Tests;

public sealed class ComparisonContinuityTests
{
    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void RejoiningComponentDoesNotJumpOntoAnExistingNeighbour(bool vertical,bool reverse)
    {
        ObjectTrack Part(int x,int y,int w,int h,int area)=>vertical ?
            new(0,7,y,x,h,w,area) : new(0,7,x,y,w,h,area);
        var root=Part(80,50,60,20,620) with {Id=1,Samples=4};
        var rival=Part(42,38,48,32,850);
        var shrinking=Part(70,50,40,20,400);
        var expanded=Part(85,50,64,20,600);
        var competing=Part(83,50,66,20,630);
        ObjectTrack[] Frame(params ObjectTrack[] parts)=>reverse ? parts.Reverse().ToArray() : parts;
        var frames=new[]
        {
            new[]{Frame(rival,shrinking),Frame(rival,expanded)},
            new[]{Frame(rival,shrinking),Frame(rival,expanded,competing)},
            new[]{Frame(shrinking),Frame(rival,expanded)},
            new[]{Frame(rival,shrinking),Frame(rival)}
        };
        var view=new VisualMemory([],[root],2);
        EncounterSample[] samples=[new([],[.2],.6),new([],[.3],.5)];
        var input=new AttributionTrial(view.Objects,[2,4],[samples,samples,samples,samples]);
        var trial=new DetectionReplay(view,2,frames).Reobserve(input);
        ObjectTrack? Seen(int path)=>trial.Paths[path][1].Objects.SingleOrDefault(o=>o.Id==1 && o.Missing==0);
        Assert.Equal(expanded.Width,Seen(0)!.Width);
        Assert.Equal(expanded.Height,Seen(0)!.Height);
        Assert.Null(Seen(1));
        // History cannot leak from another fork. With no prior rival or
        // no aligned alternative the regular motion match remains in force.
        Assert.Equal(rival.X,Seen(2)!.X);
        Assert.Equal(rival.Y,Seen(3)!.Y);
    }
}
