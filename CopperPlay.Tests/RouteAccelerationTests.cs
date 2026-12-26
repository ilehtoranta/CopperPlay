namespace CopperPlay.Tests;

public class RouteAccelerationTests
{
    static string Key(int id)=>id.ToString("X64");
    [Fact]
    public void SkipsDetoursButRequiresIndependentConfirmation()
    {
        PracticePoint[] points=[new(Key(1),0,1,null),new(Key(2),3,0,null),
            new(Key(3),8,2,null),new(Key(4),11,1,null)];
        var optimizer=new RouteAcceleration(Key(0),points,4);
        var delay=Assert.Single(optimizer.Delays);
        Assert.Equal(8,delay.Cost);
        InputSegment[] actions=Enumerable.Range(0,8).Select(i=>new InputSegment(["go"],1,0,0)).ToArray();
        HashSet<string> allowed=["go"];
        var cuts=optimizer.Cuts(Key(0),points[0],delay,actions,3,allowed);
        Assert.All(cuts,a=>Assert.Equal(3,a.Length));
        Assert.Throws<ArgumentException>(()=>optimizer.Cuts(Key(1),points[0],delay,actions,3,allowed));
        Assert.Throws<ArgumentException>(()=>optimizer.Cuts(Key(0),points[1],delay,actions,3,allowed));
        var end=new PracticePoint(Key(7),3,2,null);
        int calls=0;
        var winner=optimizer.Optimize(Key(0),delay,actions,3,allowed,(start,plan)=>
            (start,++calls==2?end with {Anchor=Key(9)}:end,true));
        Assert.Equal(4,calls);
        Assert.Equal(5,winner!.Value.Saved);
        Assert.Null(optimizer.Optimize(Key(0),delay,actions,3,allowed,(start,plan)=>(start,end,false)));
        Assert.Null(optimizer.Saving(Key(0),delay,points[0],end,end.Anchor,false));
        Assert.Throws<ArgumentException>(()=>optimizer.Saving(Key(0),delay,points[0],end,Key(3),true));
        Assert.Equal(5,optimizer.Saving(Key(0),delay,points[0],end,end.Anchor,true));
    }
}
