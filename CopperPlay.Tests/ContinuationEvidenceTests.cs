namespace CopperPlay.Tests;

public sealed class ContinuationEvidenceTests
{
    static byte[] Frame(int value)=>Enumerable.Repeat((byte)value,24*16*3).ToArray();

    static PaceObservation[] Scenes(int count,bool playing,bool responsive,bool score=false,int factor=1)
    {
        return Enumerable.Range(0,count).Select(i=>
        {
            bool live=i<12 || playing;
            int value=live ? 25+i%5*25 : 0;
            Indicator[] bars=[new("horizontal",1,2,100,6,live?20+i%8:0)];
            if(score) bars=[..bars,new("number",3,4,50,8,factor*(long)i*i)];
            return new PaceObservation([.1],bars)
            {
                View=Frame(value),AlternateView=Frame(responsive ? 220 : value)
            };
        }).ToArray();
    }

    [Fact]
    public void SeparatesActivityControlAndObjective()
    {
        Assert.Equal(ContinuationState.LikelyFailure,ContinuationEvidence.Assess(Scenes(24,false,false),12).State);
        Assert.Equal(ContinuationState.Unknown,ContinuationEvidence.Assess(Scenes(24,true,false,true),12).State);
        Assert.Equal(ContinuationState.Playing,ContinuationEvidence.Assess(Scenes(24,true,true),12).State);
        Assert.Equal(ContinuationState.Advancing,ContinuationEvidence.Assess(Scenes(24,true,true,true),12).State);
        var missing=Scenes(24,false,false);
        missing[^1]=missing[^1] with {AlternateView=null};
        Assert.Equal(ContinuationState.Unknown,ContinuationEvidence.Assess(missing,12).State);
    }

    [Fact]
    public void ClocksAndOcrSpikesDoNotEarnProgress()
    {
        foreach(bool clock in new[]{true,false})
        {
            var samples=Scenes(24,true,true,true);
            for(int i=0;i<samples.Length;i++)
                if(clock || i==samples.Length-1)
                    samples[i].Bars[1]=samples[i].Bars[1] with {Value=clock?i:100000};
            Assert.Equal(ContinuationState.Playing,ContinuationEvidence.Assess(samples,12).State);
        }
    }

    [Theory]
    [InlineData(true,false,true)]
    [InlineData(false,false,false)]
    [InlineData(false,true,true)]
    public void RequiresRepeatedSurvivalOrCounterAdvantage(bool stopped,bool score,bool wins)
    {
        var plan=Enumerable.Range(0,24).Select(i=>new InputSegment([i%2==0?"a":"b"],30,0,0)).ToArray();
        var result=ExtendedSearch.Explore(plan,24,0,360,(p,t)=>
        {
            bool reference=p.Take(24).SequenceEqual(plan);
            bool active=!reference || !stopped;
            return Scenes(t.Length,active,active,score,reference?1:2);
        });
        Assert.Equal(wins,result.Winner!=null);
        Assert.Equal(!stopped,result.SurvivingReference!=null);
        Assert.DoesNotContain(result.Trials,t=>t.Parent==null && t.Accepted);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AnimatedExitRequiresAnExactFailedPeer(bool matches)
    {
        var plan=Enumerable.Range(0,24).Select(i=>new InputSegment([i%2==0?"a":"b"],30,0,0)).ToArray();
        int calls=0;
        var result=ExtendedSearch.Explore(plan,24,0,360,(p,t)=>
        {
            var samples=Scenes(t.Length,false,false);
            if(++calls==3)
                for(int i=1;i<=5;i++)
                {
                    var view=Frame(i==1 && matches ? 0 : 20*i);
                    samples[^i]=samples[^i] with {View=view,AlternateView=view};
                }
            return samples;
        });
        Assert.Equal(matches,result.Trials[1].Evidence!.Converged);
        Assert.Equal(matches?ContinuationState.LikelyFailure:ContinuationState.Unknown,result.Trials[1].Evidence!.State);
    }

    [Fact]
    public void FailureAtLongHorizonVetoesEarlySurvival()
    {
        var plan=Enumerable.Range(0,24).Select(i=>new InputSegment([i%2==0?"a":"b"],30,0,0)).ToArray();
        var result=ExtendedSearch.Explore(plan,24,0,360,(p,t)=>
        {
            bool active=!p.Take(24).SequenceEqual(plan) && t[^1]<1080;
            return Scenes(t.Length,active,active);
        });
        Assert.Null(result.Winner);
        Assert.Contains(result.Trials,t=>t.Evidence!.Active);
    }
}
