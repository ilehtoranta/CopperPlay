namespace CopperPlay.Tests;

public sealed class PhysicalResponseTests
{
    static readonly InputSegment A=new(["a"],12,0,0),B=new(["b"],12,0,0);
    static readonly ResponseDelta Zero=new(0,0);
    static ResponseTiming Timing(double gap)
    {
        ResponseDelta delta=new(gap,gap);
        return new(4,17,8,10,16,12,delta,delta,delta,Zero,Zero,delta);
    }

    [Theory]
    [InlineData(0,"abrupt loss")]
    [InlineData(1,"progressive loss")]
    [InlineData(2,"gain")]
    [InlineData(3,"abrupt loss")]
    [InlineData(4,null)]
    [InlineData(5,null)]
    [InlineData(6,null)]
    [InlineData(7,null)]
    public void ComparesBothContinuationsAndRejectsUnverifiedTraces(int mode,string? expected)
    {
        var timing=Timing(mode==3 ? -.125 : .125);
        if(mode==7) timing=timing with {SuffixA=timing.Observed};
        int calls=0;
        PhysicalResponseProbe Sample(InputSegment[] plan,int[] marks)
        {
            calls++;
            Assert.Equal(new[]{4,8,4},plan.Select(p=>p.Fields));
            Assert.Empty(plan[^1].Held);
            Assert.Equal(Enumerable.Range(1,16),marks);
            bool high=plan[0].Held.Contains(mode==3 ? "b" : "a");
            var probe=new PhysicalResponseProbe([],8);
            foreach(int i in marks)
            {
                double d=mode==1 ? i switch {<6=>0,<8=>.015625,<11=>.125,<14=>.1875,_=>.25} :
                    i<8 ? 0 : .125;
                double? value=.5+(mode==2 ? high ? d : 0 : high ? 0 : -d);
                if(mode==4 && i==6) value=null;
                if(mode==5 && calls==2 && i==10) value=.4;
                if(mode==6 && i==9) value=.5;
                probe.Add(value,new int[64],[]);
            }
            return probe;
        }
        var result=ObjectAttribution.StudyResponse(timing,A,B,Sample);
        Assert.Equal(expected,result?.Pattern);
        Assert.Equal(mode==7 ? 0 : 4,calls);
        if(result==null) return;
        Assert.Equal(mode==1 ? 6 : 8,result.FirstGap);
        Assert.Equal(mode==1 ? 4 : mode==2 ? 0 : 1,result.LossSteps);
        Assert.Equal(16,result.Through);
        Assert.Throws<OperationCanceledException>(()=>ObjectAttribution.StudyResponse(timing,A,B,Sample,new(true)));
    }

    [Theory]
    [InlineData(0, true, true)]
    [InlineData(1, false, false)]
    [InlineData(2, false, false)]
    [InlineData(3, false, true)]
    [InlineData(4, true, true)]
    public void ChecksLocalEvidenceAcrossContinuationsAndRejectsSharedCues(int mode,bool local,bool sound)
    {
        PhysicalResponseProbe Observe(InputSegment[] plan,int[] marks)
        {
            bool low=plan[0].Held.Contains("b");
            bool suffix=plan[1].Held.Contains("b");
            var probe=new PhysicalResponseProbe([new(9,0xffffff,24,24,12,12,144,Samples:20)],48);
            foreach(int i in marks)
            {
                bool eventArm=mode switch {1=>true,2=>low && suffix,_=>low};
                var image=new int[48*48];
                if(mode!=3 || i!=8)
                    for(int y=18;y<30;y++) Array.Fill(image,0xffffff,48*y+18,12);
                if(i>=6 && (eventArm || mode==4 && suffix && i>=8))
                    for(int y=18;y<30;y++) Array.Fill(image,0x9900bb,48*y+30,10);
                var pcm=new short[512];
                if(i==7 && eventArm) Array.Fill(pcm,(short)12000);
                probe.Add(low && i>=8 ? .375 : .5,image,pcm);
            }
            return probe;
        }
        var timing=Timing(.125);
        var response=Assert.IsType<PhysicalResponse>(ObjectAttribution.StudyResponse(timing,A,B,Observe));
        Assert.Equal(sound,response.LowerCue!=null);
        Assert.Equal(local,response.Surround!=null);
        if(!local) return;
        var region=response.Surround!;
        Assert.Equal("right",region.Side);
        Assert.Equal(6,region.Start);
        Assert.Equal(mode==4 ? 7 : 16,region.ExclusiveThrough);
        var place=new PlaceEffect("area","same",Enumerable.Range(0,6).Select(_=>new byte[216]).ToArray(),
            .5,0,A,B,.125,.125,.125){Timing=timing};
        var memory=new EncounterMemory();
        Assert.True(memory.LearnPlace(place));
        Assert.False(memory.LearnPlace(place with {Timing=timing with {OriginalRelease=15,Response=response}}));
        Assert.True(memory.LearnPlace(place with {Timing=timing with {Response=response}}));
        Assert.Null(Assert.Single(memory.Places).Cause);
        Assert.False(EncounterMemory.Valid(place with {Timing=timing with
            {Response=response with {Surround=region with {Last=18}}}}));
    }
}
