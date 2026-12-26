using System.Text.Json;

namespace CopperPlay.Tests;

public sealed class AudioSourceTests
{
    static readonly InputSegment A=new(["a"],18,0,0),B=new(["b"],18,0,0);
    static readonly ResponseDelta gap=new(.125,.125),zero=new(0,0);
    static readonly ResponseTiming timing=new(8,24,12,14,20,18,gap,gap,gap,zero,zero,gap);

    static PhysicalResponse Run(string mode="")
    {
        int calls=0;
        PhysicalResponseProbe Observe(InputSegment[] plan,int[] marks)
        {
            int trial=calls++-4;
            bool loss=plan[0].Held.Contains("b");
            bool active=mode=="gain" ? !loss : loss;
            bool close=mode=="conflict" && trial>=0 ? true : active;
            var anchor=new ObjectTrack(1,0x990066,80,48,12,12,144,Samples:20);
            var other=new ObjectTrack(2,0xeeaa00,49,47,8,8,64,Samples:10);
            var probe=new PhysicalResponseProbe([anchor,other],160);
            int onset=mode=="shift" && plan[1].Held.Contains("b") ? 8 : 9;
            foreach(int i in marks)
            {
                var image=new int[160*96];
                for(int y=42;y<54;y++) Array.Fill(image,anchor.Color,160*y+74,12);
                int step=Math.Clamp(i-2,0,5);
                int x=50+(close ? 4 : 2)*step+(step==5 && close ? 2 : 0);
                if(trial>=0 && mode!="conflict" && mode!="repeat" && i==5) x+=trial/2+1;
                if(mode=="late" && i<onset) x=50;
                if(mode=="late" && i>=onset) x=close ? 70 : 60;
                for(int y=44;y<52;y++)
                {
                    if(!(mode=="missing" && i==6 && !active))
                        Array.Fill(image,other.Color,160*y+x-4,8);
                    int mirror=mode=="both" || mode=="later competitor" && i>=onset ? 160-x : 110;
                    Array.Fill(image,0x22aaff,160*y+mirror-4,8);
                }
                short[] pcm=new short[512];
                for(int j=0;j<256;j++)
                {
                    pcm[2*j]=(short)((j%2==0 ? 1 : -1)*(active && i>=onset && i<onset+2 ? 4200 : 360));
                    pcm[2*j+1]=(short)((j%4<2 ? 1 : -1)*480);
                }
                probe.Add(loss && i>=11 ? .375 : .5,image,pcm);
            }
            return probe;
        }
        return ObjectAttribution.StudyResponse(timing,A,B,Observe)!;
    }

    [Theory]
    [InlineData("",8)]
    [InlineData("shift",7)]
    [InlineData("later competitor",8)]
    [InlineData("gain",8)]
    public void UsesOnlyTheCommonPreSoundWindow(string mode,int through)
    {
        var result=Run(mode);
        Assert.Equal(mode!="gain",result.Audio!.Lower);
        var source=Assert.IsType<AudioSourceEvidence>(result.AudioSource);
        Assert.Equal((1,0xeeaa00,through),(source.Anchor,source.Colour,source.Through));
        Assert.True(source.NearMax<source.FarMin);
    }

    [Theory]
    [InlineData("late")]
    [InlineData("both")]
    [InlineData("missing")]
    public void CannotChooseBetweenTiedMissingOrLateObjects(string mode)
    {
        var result=Run(mode);
        Assert.NotNull(result.Audio);
        Assert.Null(result.AudioSource);
    }

    [Fact]
    public void NeedsFreshMotionOnBothSidesAndRejectsConflictingReplays()
    {
        var source=Run().AudioSource!;
        Assert.True(source.Supported,source.ToString());
        Assert.Equal(2,source.ContactId);
        var repeated=Run("repeat").AudioSource!;
        Assert.False(repeated.Supported);
        Assert.Equal(6,repeated.Repeated);
        var conflict=Run("conflict").AudioSource!;
        Assert.True(conflict.ConflictingPath);
        Assert.False(conflict.Supported);
    }

    [Fact]
    public void RetestCanFillOnlyMissingEvidenceForTheSameStudy()
    {
        var response=Run();
        var source=response.AudioSource!;
        PlaceEffect Lesson(AudioSourceEvidence? s)=>new("area","point",
            Enumerable.Range(0,6).Select(_=>new byte[216]).ToArray(),.5,0,A,B,.125,.125,.125)
            {Timing=timing with {Response=response with {AudioSource=s}}};
        var memory=new EncounterMemory();
        Assert.True(memory.LearnPlace(Lesson(null)));
        Assert.True(memory.LearnPlace(Lesson(source)));
        Assert.False(memory.LearnPlace(Lesson(source with {X=source.X+1})));
        Assert.False(memory.LearnPlace(Lesson(null)));
        Assert.False(EncounterMemory.Valid(Lesson(source with {Through=response.Audio!.Onset})));
        Assert.False(EncounterMemory.Valid(Lesson(source with {NearEvents=14})));
        Assert.False(EncounterMemory.Valid(Lesson(source with {FarMin=double.PositiveInfinity})));
        var copy=JsonSerializer.Deserialize<EncounterMemory>(JsonSerializer.Serialize(memory))!;
        var place=Assert.Single(copy.Places);
        Assert.Equal(source,place.Timing!.Response!.AudioSource);
        Assert.Null(place.Cause);
    }
}
