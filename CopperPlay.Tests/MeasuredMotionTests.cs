namespace CopperPlay.Tests;

public sealed class MeasuredMotionTests
{
    static ObjectTrack Part(int x,int y,int width=80,int height=4)=>
        new(0,7,x,y,width,height,width*height) {Shape=65535,RecoveryOnly=true};

    static EncounterSample Sample(params ObjectTrack[] tracks)=>new(tracks,[.2],.4);

    static EncounterSample[] Trace(ObjectTrack[] first,ObjectTrack[] second,ObjectTrack? owner=null,
        ObjectTrack? back=null)
    {
        var a=Part(70,50) with {Id=8,Samples=4,RecoveryOnly=false};
        var b=a with {X=80,Y=55,Samples=5,Dx=10,Dy=5};
        EncounterSample[] path=[Sample(a),Sample(b),Sample(b with {Samples=6,Dx=0,Dy=0}),
            owner==null ? Sample() : Sample(owner),Sample(),back==null ? Sample() : Sample(back)];
        TrackContinuity.Extend(path,[[],[],[],first,second,[]],[2,4,5,7,9,11]);
        return path;
    }

    [Fact]
    public void FollowsMeasuredMotionAfterRepeatedDisplayAndSizeChange()
    {
        var p=Trace([Part(90,60,85)],[Part(98,65,90,6)]);
        var first=Assert.Single(p[3].Additional);
        Assert.Equal((8,90,60,85,4),(first.Id,first.X,first.Y,first.Width,first.Height));
        var last=Assert.Single(p[4].Additional);
        Assert.Equal((8,98,65,90,6),(last.Id,last.X,last.Y,last.Width,last.Height));
        Assert.False(last.RecoveryOnly);
        Assert.Empty(p[5].Additional);
    }

    [Fact]
    public void NeverFillsGapsOrBorrowsFromAnotherTrack()
    {
        var x=Part(90,60);
        var y=Part(100,65);
        foreach(var path in new[]{
            Trace([x],[]),Trace([],[y]),Trace([x],[x]),Trace([x,x],[y]),
            Trace([x,Part(79,50)],[y]),Trace([x],[y with {Detached=true}]),
            Trace([x],[y],x with {Id=3}),Trace([x],[y],back:y with {Id=8,X=200})})
            Assert.All(path,s=>Assert.Empty(s.Additional));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SeparateShorterStripDoesNotVetoMeasuredMotion(bool reverse)
    {
        var match=Part(90,60);
        var fragment=Part(82,55,56,2);
        var path=Trace(reverse ? [fragment,match] : [match,fragment],[Part(100,65)]);
        Assert.Equal(90,Assert.Single(path[3].Additional).X);
        Assert.Equal(8,Assert.Single(path[4].Additional).Id);
    }

    [Fact]
    public void SimilarLengthOrOverlappingStripsRemainAmbiguous()
    {
        foreach(var rival in new[]{Part(82,55,64,2),Part(82,60,56,2)})
            Assert.All(Trace([Part(90,60),rival],[Part(100,65)]),s=>Assert.Empty(s.Additional));
    }
}
