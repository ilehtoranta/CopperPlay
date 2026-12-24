using System.Text.Json;

namespace CopperPlay.Tests;

public sealed class EncounterLandmarkTests
{
    static readonly InputSegment A=new(["a"],12,0,0),B=new(["b"],12,0,0);
    static byte[][] History(params int[] positions)=>positions.Select(x=>EncounterLandmarks.Describe(
        Enumerable.Range(0,96*64).Select(p=>p%96<x ? 0xeeeeee : 0x101010).ToArray(),96)).ToArray();
    static readonly byte[][] Original=History(8,24,32,48,64,80);
    static EncounterSample[] Samples(params double[] values)=>values.Select(v=>new EncounterSample([], [.2],v)).ToArray();
    static PlaceEffect? Evaluate(EncounterSample[] first)=>EncounterMemory.Evaluate("scope","source",
        Original,.5,0,A,B,EncounterProbe.Deadlines(12),first,Samples(.5,.5,.5,.5,.5,.5));

    [Fact]
    public void ReidentifiesChangingApproachesWithoutTreatingOneFrameAsAPlace()
    {
        var lesson=Evaluate(Samples(.4,.4,.4,.8,.8,.8))!;
        Assert.True(lesson.Immediate<0 && lesson.MeanGain>0);
        var memory=new EncounterMemory();
        Assert.True(memory.LearnPlace(lesson));
        Assert.False(memory.LearnPlace(lesson));
        memory=JsonSerializer.Deserialize<EncounterMemory>(JsonSerializer.Serialize(memory))!;
        var variable=History(8,24,24,48,64,80);
        Assert.Equal("b",memory.SuggestTrial("scope",variable,.5,0,A)!.Held.Single());
        Assert.Null(memory.SuggestTrial("scope",History(80,80,80,80,80,80),.5,0,A));
        Assert.Null(memory.SuggestTrial("scope",History(80,64,48,32,24,80),.5,0,A));
        var subtle=History(8,16,24,32,40,48);
        var reversed=subtle.Reverse().ToArray();
        Assert.True(double.IsPositiveInfinity(EncounterLandmarks.Error(subtle,reversed)));
        var loop=History(8,16,24,24,16,8);
        Assert.True(double.IsPositiveInfinity(EncounterLandmarks.Error(loop,loop)));
        Assert.Null(memory.SuggestTrial("other",variable,.5,0,A));
        Assert.Null(memory.SuggestTrial("scope",variable,.9,0,A));
        memory.LearnPlace(lesson with {Source="other",Second=new(["c"],12,0,0)});
        Assert.Null(memory.SuggestTrial("scope",variable,.5,0,A));
    }

    [Fact]
    public void RejectsSharedMovementSingleSpikesLateLossMissingPaceAndSceneChange()
    {
        Assert.Null(Evaluate(Samples(.5,.5,.5,.5,.5,.5)));
        Assert.Null(Evaluate(Samples(.5,.5,.5,.5,1,.5)));
        Assert.Null(Evaluate(Samples(.9,.9,.9,.9,.9,.2)));
        var s=Samples(.5,.5,.5,.8,.8,.8);
        s[^1]=s[^1] with {Scene=[.9]};
        Assert.Null(Evaluate(s));
        s[^1]=s[^1] with {Scene=[.2],Pace=null};
        Assert.Null(Evaluate(s));
        Assert.True(Evaluate(Samples(.5,.5,.5,.1,.1,.1))!.MeanGain<0);
    }

    [Fact]
    public void TimingEvidencePrioritizesOnlyAMatchedPracticeRetest()
    {
        var lesson=Evaluate(Samples(.5,.5,.5,.8,.8,.8))!;
        var memory=new EncounterMemory();
        var other=lesson with {Source="other",Second=new(["c"],12,0,0)};
        memory.LearnPlace(lesson);
        memory.LearnPlace(other);
        Assert.Null(memory.SuggestTrial("scope",Original,.5,0,A));
        var evidence=new ExposureEvidence(ExposureOutcome.LongerSupported,true,.1,0,.1,.15,.2,12,16);
        Assert.True(memory.LearnPlace(lesson with {Exposure=evidence}));
        memory=JsonSerializer.Deserialize<EncounterMemory>(JsonSerializer.Serialize(memory))!;
        Assert.Equal(2,memory.Places.Count);
        Assert.Equal("b",memory.SuggestTrial("scope",Original,.5,0,A)!.Held.Single());
        Assert.False(EncounterMemory.Valid(lesson with {Exposure=evidence with {AfterSwitchGain=-.1}}));
        Assert.False(EncounterMemory.Valid(lesson with {Exposure=evidence with {SwitchField=6}}));
        Assert.True(memory.LearnPlace(other with {Exposure=evidence}));
        Assert.Null(memory.SuggestTrial("scope",Original,.5,0,A));
    }

    [Fact]
    public void DetectsBetweenSamplePassOnlyWithContinuousIdentities()
    {
        var pair=new Encounter(1,2,1,2,new double[EncounterProbe.Features]);
        ObjectTrack Track(int id,int x)=>new(id,id,x,10,8,6,40);
        RouteEffect? Run(bool missing)=>EncounterProbe.Compare("scope","source",pair,A,B,120,(plan,t)=>
            t.Select((_,i)=>new EncounterSample(missing && i==0 ? [] :
                [Track(1,30),Track(2,plan[0]==A && i>0 ? 18 : 42)],[.2],plan[0]==A ? .8 : .3)).ToArray());
        Assert.True(Run(false)!.MeanGain>0);
        Assert.Null(Run(true));
    }
}
