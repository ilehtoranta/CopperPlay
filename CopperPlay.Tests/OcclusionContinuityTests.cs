namespace CopperPlay.Tests;

public sealed class OcclusionContinuityTests
{
    static ObjectTrack Part(int x,int id=0,int samples=1)=>new(id,5,x,12,8,8,56,0,0,samples){Shape=0x77ff};
    static EncounterSample Sample(params ObjectTrack[] parts)=>new(parts,[.2],.4);

    static EncounterSample[] Trace(ObjectTrack[] visible,ObjectTrack? owner=null,int returned=1)
    {
        EncounterSample[] path=[Sample(Part(12,1,3)),Sample(Part(16,1,4)),Sample(),
            owner==null ? Sample() : Sample(owner),Sample(Part(32,returned,5)),Sample(Part(36,returned,6))];
        TrackContinuity.Extend(path,[[],[],[Part(20) with {Width=30,Area=210}],visible,[],[]],[2,4,6,9,12,14]);
        return path;
    }

    [Fact]
    public void ReidentifiesMeasuredExitButLeavesMergedFrameBlind()
    {
        foreach(var options in new[]{new[]{Part(24),Part(26)},new[]{Part(26),Part(24)}})
        {
            var path=Trace(options);
            Assert.Empty(path[2].Additional);
            var recovered=Assert.Single(path[3].Additional);
            Assert.Equal((1,26,0),(recovered.Id,recovered.X,recovered.Dx));
            Assert.Empty(path[3].Objects);
        }
    }

    [Fact]
    public void RejectsTiesMissingReturnsAndOwnedMeasurements()
    {
        foreach(var path in new[]{Trace([Part(25),Part(27)]),Trace([Part(26)],returned:2),
            Trace([Part(26)],Part(26,3)),Trace([Part(26) with {Detached=true}]),Trace([])})
            Assert.All(path,s=>Assert.Empty(s.Additional));
    }

    [Fact]
    public void ReturnRejectsAParallelStripThatFollowedTheOldVelocity()
    {
        ObjectTrack Strip(int x,int y,int n)=>new(n==1 ? 0 : 7,5,x,y,60,4,240,0,0,n){Shape=65535};
        EncounterSample[] path=[Sample(Strip(30,40,3)),Sample(Strip(32,43,4)),Sample(Strip(34,46,5)),
            Sample(),Sample(),Sample(Strip(40,46,6)),Sample(Strip(42,46,7))];
        ObjectTrack[][] raw=[[],[],[],[Strip(36,48,1)],[Strip(38,48,1)],[],[]];
        int[] times=[2,4,6,8,10,12,14];
        var prefix=path[..5];
        TrackContinuity.Extend(prefix,raw[..5],times[..5]);
        Assert.Single(prefix[3].Additional);
        TrackContinuity.Extend(path,raw,times);
        Assert.All(path,s=>Assert.Empty(s.Additional));
    }

    [Fact]
    public void StationarySilhouetteSurvivesPassingScenery()
    {
        var fixedPart=Part(20) with {Width=40,Area=210};
        var other=fixedPart with {X=25,Y=18,Width=44,Shape=303};
        EncounterSample Seen(int n)=>Sample(fixedPart with {Id=8,Samples=n});
        EncounterSample[] path=[Seen(3),Seen(4),Sample(),Sample(),Seen(5),Seen(6)];
        TrackContinuity.Extend(path,[[],[],[fixedPart,other],[fixedPart,other],[],[]],[2,4,6,8,10,12]);
        Assert.Equal(8,Assert.Single(path[2].Additional).Id);
        Assert.Equal(8,Assert.Single(path[3].Additional).Id);
    }

    [Fact]
    public void CrossingTracksCannotBothClaimTheSameExit()
    {
        EncounterSample[] path=[Sample(Part(12,1,3),Part(40,2,3)),Sample(Part(16,1,4),Part(36,2,4)),
            Sample(),Sample(),Sample(Part(32,1,5),Part(20,2,5)),Sample(Part(36,1,6),Part(16,2,6))];
        TrackContinuity.Extend(path,[[],[],[],[Part(26)],[],[]],[2,4,6,9,12,14]);
        Assert.Empty(path[3].Additional);
    }

    [Fact]
    public void RejectedStripCannotSupplyVelocityToTheNextMeasurement()
    {
        ObjectTrack Strip(int x,int y,int n)=>new(n==1 ? 0 : 7,5,x,y,60,4,240,0,0,n){Shape=65535};
        EncounterSample[] path=[Sample(Strip(30,40,3)),Sample(Strip(32,43,4)),Sample(Strip(34,46,5)),
            Sample(),Sample(),Sample(Strip(40,46,6)),Sample(Strip(42,46,7))];
        ObjectTrack[][] raw=[[],[],[],[Strip(36,48,1)],[Strip(38,46,1)],[],[]];
        TrackContinuity.Extend(path,raw,[2,4,6,8,10,12,14]);
        Assert.Empty(path[3].Additional);
        var recovered=Assert.Single(path[4].Additional);
        Assert.Equal((0,0),(recovered.Dx,recovered.Dy));
    }

    [Theory]
    [InlineData(42,true)]
    [InlineData(53,false)]
    public void VerticalReturnChecksBothAnchorsAgainstTheRival(int length,bool recover)
    {
        ObjectTrack Strip(int y,int samples,int height=60)=>new(samples==1 ? 0 : 7,5,40,y,
            4,height,4*height,0,2,samples){Shape=65535};
        EncounterSample[] path=[Sample(Strip(40,3)),Sample(Strip(42,4)),Sample(),
            Sample(),Sample(Strip(48,5,66)),Sample(Strip(50,6,66))];
        var rival=Strip(46,1,length) with {X=46};
        TrackContinuity.Extend(path,[[],[],[],[Strip(46,1),rival],[],[]],[2,4,6,8,10,12]);
        Assert.Empty(path[2].Additional);
        if(recover) Assert.Equal(7,Assert.Single(path[3].Additional).Id);
        else Assert.Empty(path[3].Additional);
    }
}
