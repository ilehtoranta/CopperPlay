using System.Text.Json;

namespace CopperPlay.Tests;

public sealed class ResponseTimingTests
{
    static readonly MotionRetry Retry=new(1,2,8,14,16,2,0,ExposureOutcome.LongerSupported,null);
    static readonly PlaceEffect Original=new("area","original",
        Enumerable.Range(0,6).Select(_=>new byte[216]).ToArray(),.5,0,
        new(["a"],12,0,0),new(["b"],12,0,0),.2,.2,.16);
    static readonly PlaceEffect Earlier=Original with {Source="earlier",
        First=Original.First with {Fields=8},Second=Original.Second with {Fields=8}};

    [Theory]
    [InlineData(0,"early input")]
    [InlineData(1,"later input")]
    [InlineData(2,"mixed or conditional response")]
    [InlineData(3,"sensitive to release time")]
    [InlineData(4,"original replay mismatch")]
    [InlineData(5,"missing timing measurement")]
    [InlineData(6,"no study")]
    [InlineData(7,"no study")]
    public void SeparatesOnsetFromReleaseAndChecksTheOriginalTimeline(int mode,string expected)
    {
        InputSegment prior=new(["p"],4,0,0);
        EncounterSample Sample(bool a,bool b,int release,int field)
        {
            bool high=mode switch {1=>b,2=>a && b,3=>a && release==8,_=>a};
            if(mode==6) high&=field==10;
            return new([],[(double)field],high && field>=(mode==7 ? 17 : 10) ? .7 : .5);
        }
        var times=ObjectAttribution.ObservationFields(12);
        var marks=ObjectAttribution.ObservationFields(8);
        var baseline=new AttributionTrial([],times,Enumerable.Range(0,4)
            .Select(i=>times.Select(t=>Sample(false,i==0,16,t+4)).ToArray()).ToArray());
        var earlier=new AttributionTrial([],marks,Enumerable.Range(0,4)
            .Select(i=>marks.Select(t=>Sample(i==0,i==0,8,t)).ToArray()).ToArray());
        int calls=0;
        EncounterSample[] Trace(InputSegment[] plan,int[] sampleTimes)
        {
            calls++;
            Assert.Equal(sampleTimes[^1],plan.Sum(s=>s.Fields));
            Assert.All(plan,s=>Assert.InRange(s.Fields,1,InputMacro.MaxDuration));
            bool a=plan[0].Held.Contains("a"),b=plan[1].Held.Contains("a");
            int release=plan[0].Fields+plan[1].Fields;
            var samples=sampleTimes.Select(t=>Sample(a,b,release,t)).ToArray();
            if(mode==4) samples[^1]=samples[^1] with {Scene=[0]};
            if(mode==5 && calls==3)
                samples[Array.IndexOf(sampleTimes,10)]=new([],[],null);
            return samples;
        }
        var result=ObjectAttribution.StudyTiming(Retry,prior,Original,baseline,Earlier,earlier,Trace);
        Assert.Equal(expected,result?.Evidence?.Explanation??result?.Status??"no study");
        Assert.Equal(calls,result?.Branches??0);
        if(mode>=6) Assert.Equal(0,calls);
        if(mode>=4) return;
        var evidence=Assert.IsType<ResponseTiming>(result!.Evidence);
        Assert.Equal(10,evidence.Onset);
        Assert.Equal(12,evidence.Confirmation);
        Assert.Equal(18,evidence.ProjectedContact);
        Assert.InRange(calls,2,6);
        var memory=new EncounterMemory();
        Assert.True(memory.LearnPlace(Earlier));
        Assert.True(memory.LearnPlace(Earlier with {Timing=evidence}));
        var saved=JsonSerializer.Deserialize<EncounterMemory>(JsonSerializer.Serialize(memory))!;
        Assert.Equal(evidence,Assert.Single(saved.Places).Timing);
        Assert.False(EncounterMemory.Valid(Earlier with {Timing=evidence with {Confirmation=18}}));
        Assert.Throws<OperationCanceledException>(()=>ObjectAttribution.StudyTiming(Retry,prior,Original,
            baseline,Earlier,earlier,Trace,new CancellationToken(true)));
    }
}