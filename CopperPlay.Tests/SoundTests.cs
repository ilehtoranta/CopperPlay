using System.Text.Json;

namespace CopperPlay.Tests;

public sealed class SoundTests
{
    private static SoundProbe Render(int volume=0,int start=4,int length=3,int period=8)
    {
        var probe=new SoundProbe();
        for(int t=0;t<32;t++)
        {
            var samples=new short[1920];
            for(int i=0;i<960;i++)
            {
                int bed=i%64<32 ? 600 : -600;
                int cue=t>=start && t<start+length ? (i%period<period/2 ? volume : -volume) : 0;
                samples[2*i]=(short)(bed+cue);
                samples[2*i+1]=(short)(bed-cue);
            }
            probe.Add(samples);
        }
        return probe;
    }

    [Fact]
    public void SeparatesTransientFromBackgroundAndCommonEvents()
    {
        var bed=Render();
        Assert.Empty(bed.Compare(bed));
        Assert.Empty(Render(5000,0,32).Compare(bed));
        var dip=new SoundProbe();
        for(int t=0;t<32;t++)
        {
            var samples=new short[1920];
            if(t is <8 or >10)
                for(int i=0;i<960;i++)
                    samples[2*i]=samples[2*i+1]=(short)(i%64<32 ? 600 : -600);
            dip.Add(samples);
        }
        Assert.Empty(bed.Compare(dip));
        var pulse=Render(8000);
        var cue=Assert.Single(pulse.Compare(bed));
        Assert.False(cue.Shared);
        Assert.Equal(5,cue.Field);
        Assert.True(Assert.Single(pulse.Compare(pulse)).Shared);
        Assert.DoesNotContain(pulse.Compare(bed,pulse),c=>!c.Shared);
        Assert.NotEqual(cue.Signature,Assert.Single(Render(8000,period:16).Compare(bed)).Signature);
        Assert.Throws<ArgumentException>(()=>pulse.Compare(new SoundProbe()));
    }

    private static EpisodeSearch<int> Train(params int[] outcomes)
    {
        var s=EpisodeSearch<int>.Start(new([],[],""));
        for(int i=0;i<outcomes.Length;i++)
        {
            s.Positions[i].Routes=[new("map","x",new(0,0),new(0,0),new(0,0),new(50,0),null,[new(50,0)])];
            s.Positions[i].Choices=[];
            s.Observe(new(i,new("move","x","short",[1]),"test"),
                new(new(["motion"],[],""),[],[],["digest"],12,24,2)
                {
                    Sounds=Render(8000-i*500).Compare(Render()),
                    Change=new(new(20+outcomes[i]*10,0),new(20,0),null)
                });
        }
        return s;
    }

    [Fact]
    public void RebuildsEvidenceAndIgnoresUnconfirmedOrSharedSounds()
    {
        var cue=Assert.Single(Render(4000).Compare(Render()));
        Assert.Equal(0,Train(-1).Sounds().Bias([cue],12));
        Assert.Equal(0,Train(-1,1).Sounds().Bias([cue],12));
        var s=Train(1,1);
        var restored=JsonSerializer.Deserialize<EpisodeSearch<int>>(JsonSerializer.Serialize(s))!;
        var memory=restored.Sounds();
        Assert.Equal(2,Assert.Single(memory.Evidence()).Advance);
        Assert.Equal(1,memory.Bias([cue],12));
        Assert.Equal(0,memory.Bias([cue],2));
        Assert.Equal(0,memory.Bias([cue with {Shared=true}],12));
        Assert.Equal(0,memory.Bias(Render(4000,period:16).Compare(Render()),12));
    }

    [Fact]
    public void RepeatedForkAndDelayedObservationsCannotTrainASetback()
    {
        var s=Train(-1);
        var original=s.Positions[1];
        var other=original.Action! with {Timing="later"};
        s.Observe(new(0,other,"sibling"),original.Result);
        var group=Assert.Single(s.Sounds().Evidence());
        Assert.Equal(1,group.Parents);
        Assert.Equal(0,group.Weight);
        var delayed=Train(-1,-1);
        foreach(var n in delayed.Positions.Skip(1))
            n.Result.Sounds[0]=n.Result.Sounds[0] with {Field=15};
        Assert.Equal(0,Assert.Single(delayed.Sounds().Evidence()).Setback);
    }

    [Fact]
    public void MatchedTrajectoryOnlyTrainsOnThePlayedDuration()
    {
        var s=Train(0,0);
        for(int i=1;i<=2;i++)
        {
            var n=s.Positions[i];
            s.Positions[i]=n with {Action=n.Action! with {Hold=new(11,["move"])}};
            s.Positions[i-1].Previews=[new("move","x",11,new(0,0,0,0,0),-1,4)
                {Assessment="unstable",Sounds=n.Result.Sounds}];
        }
        Assert.Equal(-1,Assert.Single(s.Sounds().Evidence()).Weight);
        s.Positions[0].Previews[0]=s.Positions[0].Previews[0] with {Fields=36};
        Assert.Equal(0,Assert.Single(s.Sounds().Evidence()).Weight);
    }

    [Fact]
    public void LearnedSetbackChangesTheOtherwiseTiedPreviewChoice()
    {
        var s=Train(-1,-1);
        var tip=s.Positions[^1];
        Experiment<int> Option(string t)=>new("button",t,"tap",[2]){Hold=new(12,[t])};
        tip.Choices=[Option("a"),Option("b")];
        var limits=new EpisodeLimits(100,1000,30,10);
        s.Next(limits,out var first);
        Assert.Equal("a",first!.Action.Target);
        tip.Previews=[new("button","a",12,new(0,0,0,0,0),0,12){Sounds=Render(8000).Compare(Render())}];
        s.Next(limits,out var second);
        Assert.Equal("b",second!.Action.Target);
    }
}
