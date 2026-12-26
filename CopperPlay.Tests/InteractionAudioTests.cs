using System.Text.Json;

namespace CopperPlay.Tests;

public sealed class InteractionAudioTests
{
    static readonly InputSegment A=new(["a"],12,0,0),B=new(["b"],12,0,0);
    static readonly ResponseDelta delta=new(.125,.125),zero=new(0,0);
    static readonly ResponseTiming timing=new(4,17,9,11,16,12,delta,delta,delta,zero,zero,delta);

    // Independent stereo channels. A steady background, a two-field
    // change in one band, and a distractor in another.
    static short[] Field(bool effect=false,int scale=1,bool distract=false)
    {
        short[] pcm=new short[512];
        for(int i=0;i<256;i++)
        {
            pcm[2*i]=(short)(scale*((i%2==0 ? 1 : -1)*(effect ? 4200 : 360)));
            pcm[2*i+1]=(short)(scale*((i%4<2 ? 1 : -1)*(distract ? 4100 : 480)));
        }
        return pcm;
    }

    static PhysicalResponse Run(string mode="")
    {
        PhysicalResponseProbe Observe(InputSegment[] plan,int[] marks)
        {
            bool lower=plan[0].Held.Contains("b");
            bool suffix=plan[1].Held.Contains("b");
            var p=new PhysicalResponseProbe([],8);
            foreach(int i in marks)
            {
                bool source=mode=="gain" ? !lower : lower;
                int start=mode=="late" ? 8 : mode=="shared" && !lower ? 4 : suffix ? 6 : 5;
                bool active=(source || mode=="shared") && (mode!="single" || suffix) &&
                    i>=start && i<start+(mode=="noise" ? 1 : 2);
                var pcm=mode=="missing" && i==4 && !lower ? Array.Empty<short>() :
                    Field(active,suffix ? 2 : 1,mode=="ambiguous" && !lower && i is 5 or 6);
                p.Add(lower && i>=9 ? .375 : .5,new int[64],pcm);
            }
            return p;
        }
        return ObjectAttribution.StudyResponse(timing,A,B,Observe)!;
    }

    [Theory]
    [InlineData("",true)]
    [InlineData("gain",false)]
    public void LearnsEitherSideAndRecognizesWithoutAnyFutureSamples(string mode,bool lower)
    {
        var audio=Assert.IsType<InteractionAudio>(Run(mode).Audio);
        Assert.Equal(lower,audio.Lower);
        Assert.Null(audio.Trials);
        var listener=audio.Listen();
        for(int i=0;i<12;i++) Assert.Null(listener.Add(Field()));
        Assert.Null(listener.Add(Field(true,3)));
        var hit=Assert.IsType<AudioRecognition>(listener.Add(Field(true,3)));
        Assert.Equal((13,14,lower),(hit.Onset,hit.Recognized,hit.Lower));
        Assert.Equal(audio.Signature,hit.Signature);
        Assert.Null(listener.Add(Field(true,3)));
    }

    [Theory]
    [InlineData("shared")]
    [InlineData("single")]
    [InlineData("noise")]
    [InlineData("missing")]
    [InlineData("ambiguous")]
    [InlineData("late")]
    public void RequiresRepeatedExclusiveEvidenceBeforeFirstGap(string mode)=>Assert.Null(Run(mode).Audio);

    [Fact]
    public void RejectsGainChangesDifferentBandsAndInterruptedAudio()
    {
        var listener=Run().Audio!.Listen();
        for(int i=0;i<5;i++) Assert.Null(listener.Add(Field()));
        for(int i=0;i<4;i++) Assert.Null(listener.Add(Field(scale:4)));
        for(int i=0;i<6;i++) Assert.Null(listener.Add(Field(distract:true)));
        Assert.Null(listener.Add(Field(true)));
        Assert.Null(listener.Add([]));
        Assert.Null(listener.Add(Field(true)));
        Assert.Null(listener.Add(Field(true)));
        Assert.Throws<ArgumentException>(()=>listener.Add(new short[3]));
    }

    static short[] Rising(int strength,int other)
    {
        var samples=Field();
        for(int i=0;i<samples.Length;i+=2)
        {
            samples[i]=(short)(Math.Sign(samples[i])*strength);
            samples[i+1]=(short)(Math.Sign(samples[i+1])*other);
        }
        return samples;
    }

    [Fact]
    public void RecoversPartialAttackOnlyAfterTwoCompleteObservations()
    {
        var listener=Run().Audio!.Listen();
        for(int i=0;i<3;i++) Assert.Null(listener.Add(Field()));
        Assert.Null(listener.Add(Rising(1350,950)));
        Assert.Null(listener.Add(Field(true)));
        Assert.Equal(6,listener.Add(Field(true))!.Recognized);
        Assert.Null(listener.Add(Field(true)));
    }

    [Fact]
    public void OverlappingMatchesCountOnceButTheNextEventIsSeparate()
    {
        var listener=Run().Audio!.Listen();
        for(int i=0;i<3;i++) Assert.Null(listener.Add(Field()));
        Assert.Null(listener.Add(Rising(1350,480)));
        Assert.Equal(5,listener.Add(Field(true))!.Recognized);
        Assert.Null(listener.Add(Field(true)));
        for(int i=0;i<3;i++) Assert.Null(listener.Add(Field()));
        Assert.Null(listener.Add(Field(true)));
        Assert.Equal(11,listener.Add(Field(true))!.Recognized);
    }

    [Fact]
    public void DoesNotIgnoreUnrelatedBackgroundOrMissingAudio()
    {
        foreach(var prior in new[]{Rising(1350,3000),Array.Empty<short>()})
        {
            var listener=Run().Audio!.Listen();
            for(int i=0;i<3;i++) Assert.Null(listener.Add(Field()));
            Assert.Null(listener.Add(prior));
            Assert.Null(listener.Add(Field(true)));
            Assert.Null(listener.Add(Field(true)));
        }
    }

    [Fact]
    public void SeparatesDifferentWaveformsWithIdenticalBandEnergy()
    {
        var audio=Run().Audio!;
        Assert.NotNull(audio.Texture);
        var legacy=(audio with {Texture=null}).Listen();
        var listener=audio.Listen();
        for(int i=0;i<3;i++)
        {
            legacy.Add(Field());
            listener.Add(Field());
        }
        // Reverse the sign of alternating Haar pairs. Their energy and
        // pair means stay identical, but the waveform has a different period.
        var other=Field(true);
        for(int i=4;i<other.Length;i+=8)
        {
            other[i]=(short)-other[i];
            other[i+2]=(short)-other[i+2];
        }
        Assert.Null(legacy.Add(other));
        Assert.NotNull(legacy.Add(other));
        Assert.Null(listener.Add(other));
        Assert.Null(listener.Add(other));
    }

    [Fact]
    public void AcceptsSwappedChannelsWithoutRetainingCallerBuffers()
    {
        var listener=Run().Audio!.Listen();
        var buffer=new short[512];
        for(int i=1;i<=5;i++)
        {
            var samples=Field(i>=4);
            for(int j=0;j<samples.Length;j++) buffer[j]=samples[j^1];
            Assert.Equal(i==5,listener.Add(buffer)!=null);
            Array.Clear(buffer);
        }
    }

    [Fact]
    public void UpgradesSamePlaceOnlyAndRoundTripsAudio()
    {
        var response=Run();
        var place=new PlaceEffect("area","point",Enumerable.Range(0,6).Select(_=>new byte[216]).ToArray(),
            .5,0,A,B,.125,.125,.125);
        PlaceEffect With(InteractionAudio? audio)=>place with {Timing=timing with {Response=response with {Audio=audio}}};
        var memory=new EncounterMemory();
        var audio=response.Audio! with {Trials=new(2,1,1,2,1,1,3)};
        Assert.True(memory.LearnPlace(With(null)));
        Assert.False(memory.LearnPlace(With(audio) with {Entry=.51}));
        Assert.True(memory.LearnPlace(With(audio with {Texture=null})));
        Assert.False(memory.LearnPlace(With(audio with {Lower=!audio.Lower})));
        Assert.True(memory.LearnPlace(With(audio)));
        Assert.False(memory.LearnPlace(With(audio with {Texture=null})));
        Assert.False(EncounterMemory.Valid(With(audio with {Texture="1234"})));
        Assert.False(EncounterMemory.Valid(With(audio with {Texture=new string('0',32)})));
        Assert.False(memory.LearnPlace(With(null)));
        var saved=JsonSerializer.Deserialize<EncounterMemory>(JsonSerializer.Serialize(memory))!;
        var lesson=Assert.Single(saved.Places);
        Assert.Equal(audio,lesson.Timing!.Response!.Audio);
        Assert.Null(lesson.Cause);
        Assert.False(EncounterMemory.Valid(With(audio with {Signature=new string('0',32)})));
        Assert.False(EncounterMemory.Valid(With(audio with {Onset=8})));
        Assert.False(EncounterMemory.Valid(With(audio with {Trials=audio.Trials! with {MinimumLead=0}})));
    }
}