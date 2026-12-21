using System.Text.Json;

namespace CopperPlay.Tests;

public sealed class ContinuousTests
{
    static readonly Observation Empty=new([],["end"],"");
    [Fact]
    public void ShortenedHoldRespectsReducedDeviceLimit()
    {
        var s=EpisodeSearch<int>.Start(Empty);
        int i=Apply(s,0,"a",100,false);
        Assert.Equal(new ControlWindow(35,-1,"shorten"),s.Window(i,"pad","a",["a"],10,35));
    }

    static int Apply(EpisodeSearch<int> s,int parent,string name,int fields,bool moved=true,bool scene=false)
    {
        var input=new Experiment<int>("pad",name,fields.ToString(),[fields]){ Hold=new(fields,name.Split('+')) };
        return s.Observe(new(parent,input,"test"),new(Empty with {Visible=moved?["motion"]:[]},
            [],["selection"],["frame"],fields+1,2*(fields+1),2,scene));
    }

    [Fact]
    public void FeedbackControlsHoldDurationAcrossRestore()
    {
        var s=EpisodeSearch<int>.Start(Empty);
        int a=Apply(s,0,"a",10);
        int b=Apply(s,a,"a",20);
        int c=Apply(s,b,"a",40,false);
        int cut=Apply(s,0,"b",10,true,true);
        s=JsonSerializer.Deserialize<EpisodeSearch<int>>(JsonSerializer.Serialize(s))!;
        ControlWindow At(int i)=>s.Window(i,"pad","a",["a"],10,35);
        Assert.Equal(20,At(a).Duration);
        Assert.Equal(35,At(b).Duration);
        Assert.Equal(20,At(c).Duration);
        Assert.Equal("shorten",At(c).Mode);
        Assert.Equal(10,At(cut).Duration);
        Assert.Equal(30,At(0).Duration);
        Assert.False(s.Candidate(c));
    }

    [Fact]
    public void SustainsThenOffersCorrectionWithSharedChannel()
    {
        var s=EpisodeSearch<int>.Start(Empty);
        int p=0;
        foreach(int duration in new[]{10,20,40}) p=Apply(s,p,"a",duration);
        foreach(var n in s.Positions) n.Choices=[];
        Experiment<int> Make(string name)
        {
            var channels=name.Split('+');
            var w=s.Window(p,"pad",name,channels,10,100);
            return new("pad",name,w.Duration.ToString(),[w.Duration]){Hold=new(w.Duration,channels),Window=w};
        }
        s.Positions[p].Choices=[Make("b"),Make("a"),Make("a+c")];
        Assert.Equal(p,s.Next(new(100,10000,100,20),out var decision));
        Assert.Equal("a+c",decision!.Action.Target);
        Assert.Equal("adjust control",decision.Reason);
        Assert.Equal(20,decision.Action.Hold!.Fields);
        Assert.Equal(3,s.Positions[p].Depth);
    }
}
