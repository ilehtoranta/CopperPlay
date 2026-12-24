namespace CopperPlay.Tests;

public sealed class TrackContinuityTests
{
    static ObjectTrack Part(int x)=>new(0,7,x,60,6,6,36);
    static EncounterSample Sample(params ObjectTrack[] tracks)=>new(tracks,[.2],.4);
    static ObjectTrack[] Crowd(params ObjectTrack[] tail)=>
        [..Enumerable.Range(0,64).Select(i=>new ObjectTrack(0,100+i,20+i,20,10,10,100)),..tail];
    static readonly ObjectTrack Moving=Part(20) with {Id=5,Dx=2,Samples=4};

    [Fact]
    public void RecoversOnlyMeasuredContinuationsBelowTheCutoff()
    {
        EncounterSample[] path=[Sample(Moving),Sample(),Sample(),Sample()];
        TrackContinuity.Extend(path,[[],Crowd(Part(22)),Crowd(Part(26)),Crowd()],[2,4,8,10]);
        Assert.Equal(5,Assert.Single(path[1].Additional).Id);
        Assert.Equal(26,Assert.Single(path[2].Additional).X);
        Assert.Equal(4,path[2].Additional[0].Dx);
        Assert.Empty(path[2].Objects);
        Assert.Empty(path[3].Additional);
    }

    [Fact]
    public void CannotOverwriteOrStealAnAssignedDetection()
    {
        foreach(var measured in new[]{Moving with {X=25},Part(22) with {Id=8}})
        {
            EncounterSample[] path=[Sample(Moving),Sample(measured),Sample(Moving with {X=24})];
            TrackContinuity.Extend(path,[[],Crowd(Part(22)),[]],[2,4,6]);
            Assert.Empty(path[1].Additional);
            Assert.Equal(measured,Assert.Single(path[1].Objects));
        }
    }

    [Fact]
    public void RejectsUnconfirmedAmbiguousAndInconsistentFragments()
    {
        foreach(var parts in new[]{Crowd(Part(22)),Crowd(Part(22),Part(22)),
            Crowd(Part(22),Part(20)),Crowd(Part(22) with {Color=8}),Crowd(Part(90))})
        {
            EncounterSample[] path=[Sample(Moving),Sample(),Sample(Moving with {X=80})];
            TrackContinuity.Extend(path,[[],parts,[]],[2,4,6]);
            Assert.Empty(path[1].Additional);
        }
        EncounterSample[] conflict=[Sample(Moving,Moving with {Id=6,X=24,Dx=-2}),Sample(),Sample(Moving with {X=24})];
        TrackContinuity.Extend(conflict,[[],Crowd(Part(22)),[]],[2,4,6]);
        Assert.Empty(conflict[1].Additional);
    }

    [Fact]
    public void RecoversRepeatedStationaryDetectionsAfterMotionStops()
    {
        var prior=Moving with {Dx=18};
        EncounterSample[] path=[Sample(prior),Sample(),Sample(),Sample()];
        TrackContinuity.Extend(path,[[],[Part(20)],[Part(20)],[Part(20)]],[2,4,6,8]);
        Assert.All(path.Skip(1),frame=>
        {
            var part=Assert.Single(frame.Additional);
            Assert.Equal(5,part.Id);
            Assert.Equal(0,part.Dx);
            Assert.Empty(frame.Objects);
        });
    }

    [Fact]
    public void TracksAcrossRankCutoffWithMeasuredReturn()
    {
        EncounterSample[] path=[Sample(Moving),Sample(),Sample(),Sample(Moving with {X=26,Samples=5})];
        TrackContinuity.Extend(path,[[],Crowd(Part(22)),[Part(24)],[]],[2,4,6,8]);
        Assert.Equal(22,Assert.Single(path[1].Additional).X);
        Assert.Equal(24,Assert.Single(path[2].Additional).X);
    }

    [Fact]
    public void HighRankRecoveryRejectsAmbiguousAndUnobservedCandidates()
    {
        foreach(ObjectTrack[] parts in new ObjectTrack[][] {[],[Part(22),Part(22)],[Part(20),Part(22)]})
        {
            EncounterSample[] path=[Sample(Moving),Sample(),Sample(Moving with {X=24,Samples=5})];
            TrackContinuity.Extend(path,[[],parts,[]],[2,4,6]);
            Assert.Empty(path[1].Additional);
        }
    }

    [Fact]
    public void ParallelStripOfDifferentThicknessCannotFillOneFrame()
    {
        var stripe=Moving with {Width=30,Height=4,Area=120};
        EncounterSample[] path=[Sample(stripe),Sample(),Sample(stripe with {X=24,Samples=5})];
        var thin=stripe with {Id=0,X=22,Height=3,Area=90,Samples=1};
        TrackContinuity.Extend(path,[[],Crowd(thin),[]],[2,4,6]);
        Assert.Empty(path[1].Additional);
    }

    [Fact]
    public void DoesNotBridgeMissingFramesOrReviveTopRankedAmbiguity()
    {
        EncounterSample[] path=[Sample(Moving),Sample(),Sample(),Sample(Moving with {X=26})];
        TrackContinuity.Extend(path,[[],[Part(22)],Crowd(Part(24)),[]],[2,4,6,8]);
        Assert.All(path,s=>Assert.Empty(s.Additional));
    }
}