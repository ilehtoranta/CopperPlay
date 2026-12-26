using System.Text.Json;

namespace CopperPlay.Tests;

public sealed partial class ResponseStateTests
{
    static readonly InputSegment A=new(["a","x"],18,0,0),B=new(["b","x"],18,0,0);
    static readonly ObjectTrack anchor=new(1,0x990066,80,48,12,12,144,Samples:20);
    static readonly ObjectTrack other=new(2,0xeeaa00,49,47,8,8,64,Samples:10);

    // Every approach ends with the same image on field 11. The
    // consequence and the visible contact only arrive on field 12.
    static PhysicalResponseProbe Roll(int fields,bool lower,bool movement=false,bool blind=false,bool different=false)
    {
        var probe=new PhysicalResponseProbe([anchor,other],160);
        int[] pixels=new int[160*96];
        for(int i=1;i<=fields;i++)
        {
            Array.Clear(pixels);
            for(int y=42;y<54;y++) Array.Fill(pixels,anchor.Color,y*160+74,12);
            int x=50+Math.Clamp(i-8,0,3)*5;
            if(lower && i>=12) x=72;
            for(int y=44;y<52;y++) Array.Fill(pixels,other.Color,y*160+x-4,8);
            if(movement && lower && i is >1 and <11)
                for(int y=12;y<32;y++) Array.Fill(pixels,0xffddaa,y*160+10+i*3,20);
            if(different && i==1) pixels[0]=1;
            probe.Add(blind ? null : lower && i>=12 ? .375 : .5,pixels,[]);
        }
        return probe;
    }

    static PlaceEffect Train(bool reverse=false,bool movement=false,bool conflict=false)
    {
        var gap=reverse ? new ResponseDelta(-.125,-.125) : new ResponseDelta(.125,.125);
        var zero=new ResponseDelta(0,0);
        var timing=new ResponseTiming(8,24,13,15,20,18,gap,gap,gap,zero,zero,gap);
        var first=reverse ? B : A;
        var second=reverse ? A : B;
        PhysicalResponseProbe Sample(InputSegment[] plan,int[] marks)
        {
            int speed=0,position=0;
            foreach(var s in plan.SelectMany(s=>Enumerable.Repeat(s,s.Fields)).Take(11))
            {
                if(s.Held.Contains("a")) speed++;
                position+=speed;
            }
            bool lower=position<22;
            if(conflict && plan[0].Fields==14) lower=!lower;
            return Roll(marks.Length,lower,movement);
        }
        var result=ObjectAttribution.StudyResponse(timing,first,second,Sample)!;
        return new("scene","fork",Enumerable.Range(0,6).Select(_=>new byte[216]).ToArray(),
            .5,0,first,second,gap.First,gap.First,gap.First){Timing=timing with {Response=result}};
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void SeparatesNewEqualDosePrefixesOnIdenticalImages(bool reverse)
    {
        var place=Train(reverse);
        var state=Assert.IsType<ResponseState>(place.Timing!.Response!.State);
        Assert.Equal(11,state.Through);
        Assert.True(state.Aliases>0);
        Assert.Equal(2,state.Repeated);
        Assert.Equal(1,state.Retention);
        var probe=Roll(11,false,blind:true);
        // Neither sequence was used in fitting. Swapping the order of
        // controls within one held set and splitting a hold are equivalent.
        InputSegment[] early=[new(["x","a"],2,0,0),B with {Fields=1},A with {Fields=1},B];
        InputSegment[] late=[B with {Fields=7},A with {Fields=3},B];
        Assert.False(probe.PredictLower(place,early));
        Assert.True(probe.PredictLower(place,late));
        var a=probe.EstimateState(place,early)!.Value;
        var b=probe.EstimateState(place,late)!.Value;
        Assert.Equal(a.Momentum,b.Momentum);
        Assert.Equal(a.MotionSimilarity,b.MotionSimilarity);
        Assert.True(a.Travel>b.Travel && a.Score>a.Threshold && b.Score<b.Threshold);
        Assert.False(Roll(23,true).PredictLower(place,early));
        Assert.True(Roll(23,false).PredictLower(place,late));
        Assert.Null(Roll(10,false).PredictLower(place,early));
        Assert.Null(Roll(11,false,different:true).PredictLower(place,early));
        Assert.Null(probe.PredictLower(place,[A with {Fields=10}]));
        Assert.Null(probe.PredictLower(place,[A with {X=1}]));
        Assert.Null(probe.PredictLower(place,[new(["unknown"],11,0,0)]));
    }

    [Fact]
    public void EarlierMotionHelpsEvenWithTheSameFinalPictureAndInputs()
    {
        var place=Train(movement:true);
        var state=Assert.IsType<ResponseState>(place.Timing!.Response!.State);
        Assert.Equal(1,state.MotionWeight);
        Assert.False(Roll(11,false,true,true).PredictLower(place,[A]));
        Assert.True(Roll(11,true,true,true).PredictLower(place,[A]));
    }

    [Fact]
    public void SamePrefixWithOpposingOutcomesPreventsLearning()=>
        Assert.Null(Train(conflict:true).Timing!.Response!.State);

    [Fact]
    public void UpgradeAndReloadOnlyMatchingEvidence()
    {
        var place=Train();
        var timing=place.Timing!;
        var response=timing.Response!;
        var state=Assert.IsType<ResponseState>(response.State);
        PlaceEffect With(ResponseState? model)=>place with {Timing=timing with {Response=response with {State=model}}};
        var memory=new EncounterMemory();
        Assert.True(memory.LearnPlace(With(null)));
        Assert.False(memory.LearnPlace(place with {Entry=.55}));
        Assert.True(memory.LearnPlace(place));
        Assert.False(memory.LearnPlace(With(null)));
        Assert.False(memory.LearnPlace(With(state with {Threshold=.7})));
        Assert.False(EncounterMemory.Valid(With(state with {Through=12})));
        Assert.False(EncounterMemory.Valid(With(state with {LowerMotion="00"})));
        Assert.False(EncounterMemory.Valid(With(state with {Recovered=int.MaxValue})));
        Assert.False(EncounterMemory.Valid(With(state with {MotionWeight=double.NaN})));
        var saved=JsonSerializer.Deserialize<EncounterMemory>(JsonSerializer.Serialize(memory))!;
        var copy=Assert.Single(saved.Places);
        Assert.Equal(state,copy.Timing!.Response!.State);
        Assert.True(Roll(11,true).PredictLower(copy,[B]));
        Assert.Null(copy.Cause);
    }
}
