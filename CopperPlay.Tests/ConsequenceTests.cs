using System.Text.Json;

namespace CopperPlay.Tests;

public sealed class ConsequenceTests
{
    private static readonly EpisodeLimits Limits=new(500,10000,100,30);
    private static Experiment<int> Input(string target)=>new("button",target,"tap",[1]);
    private static TrialResult Result(bool response=true)=>new(
        new(response ? ["motion"] : [],[],""),[],[],["image"],10,20,2);
    private static ControlPreview Preview(string target,int width,int sign)=>new("button",target,10,
        new(1,0,1,1,8),0,10)
        { Indicators=[new("number",10,5,50+sign*width,50)] };

    private static EpisodeSearch<int> Sequence(int sign,bool weak=true)
    {
        var s=EpisodeSearch<int>.Start(new([],[],""));
        for(int i=0;i<6;i++)
        {
            if(i!=0) s.Observe(new(i-1,Input(i%2==0 ? "a" : "b"),"test"),Result());
            var n=s.Positions[i];
            n.Visual=new([new("number",10,5,8,7,50+sign*Math.Min(2,i)*10,6,3)],[],1);
            int spread=i<3 || !weak ? 20 : 2;
            n.Previews=[Preview("a",spread,sign),Preview("b",spread/2,sign)];
            n.Choices=[Input("a"),Input("b")];
        }
        return s;
    }

    [Fact]
    public void RecoveryRespectsReducedDepthAfterResume()
    {
        var s=Sequence(1);
        int parent=s.Next(Limits with {Depth=2},out var retry);
        Assert.NotNull(retry);
        Assert.True(s.Positions[parent].Depth<2);
        Assert.Equal("recover at earlier fork",retry.Reason);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(-1)]
    public void RewindsToResponsiveForkAndTestsUnusedInputAcrossSave(int sign)
    {
        var original=Sequence(sign);
        var s=JsonSerializer.Deserialize<EpisodeSearch<int>>(JsonSerializer.Serialize(original))!;
        var loss=Assert.Single(s.Consequences());
        Assert.Equal((2,3,5,-1),(loss.Fork,loss.Event,loss.Observed,loss.Direction));
        Assert.Equal(2,s.Next(Limits,out var retry));
        Assert.Equal("a",retry!.Action.Target);
        Assert.Equal("recover at earlier fork",retry.Reason);
        Assert.False(s.Candidate(5));
        int id=s.Observe(retry,Result());
        Assert.Single(s.Consequences());
        Assert.Equal(id,s.Next(Limits,out var survey));
        Assert.Null(survey);
        s.Positions[id].Visual=s.Positions[2].Visual;
        s.Positions[id].Previews=[Preview("a",18,sign),Preview("b",12,sign)];
        s.Positions[id].Choices=[Input("a"),Input("b")];
        Assert.Equal(1,s.Consequences().Last().Direction);
        Assert.Equal(id,s.Next(Limits,out _));
        Assert.Equal(2,s.Positions[^1].Parent);
        Assert.Equal(6,original.Positions.Count);
    }

    [Fact]
    public void DelayedSurveyCanRecoverOnceAfterAnotherBranchAdvanced()
    {
        var s=Sequence(1);
        var previews=s.Positions[5].Previews;
        s.Positions[5].Previews=[];
        s.Observe(new(0,Input("other"),"probe"),Result());
        Assert.Empty(s.Consequences());
        s.Positions[5].Previews=previews;
        s.Next(Limits,out var retry);
        Assert.Equal(2,retry!.Parent);
        s.Observe(retry,Result());
        s.Next(Limits,out var next);
        Assert.NotEqual(retry.Reason,next?.Reason);
    }

    [Fact]
    public void RepeatedRegressionsChangeFutureChoicesWithoutARewind()
    {
        var s=EpisodeSearch<int>.Start(new([],[],""));
        for(int i=0;i<2;i++)
        {
            s.Positions[i].Routes=[new("m","a",new(0,0),new(0,0),new(0,0),new(40,0),null,[new(40,0)])];
            s.Positions[i].Choices=[];
            s.Observe(new(i,Input("a"),"test"),Result() with
                {Change=new(new(10,0),new(20,0),null)});
        }
        s.Positions[2].Choices=[];
        s.Observe(new(2,Input("other"),"probe"),Result());
        s.Positions[3].Choices=[Input("a"),Input("b")];
        s.Next(Limits,out var learned);
        Assert.Equal("b",learned!.Action.Target);
        s.Positions[0].Routes=[];
        s.Next(Limits,out var sparse);
        Assert.Equal("a",sparse!.Action.Target);
    }

    [Fact]
    public void StableReadingsAloneAndSceneBoundariesDoNotImplyFailure()
    {
        Assert.Empty(Sequence(1,false).Consequences());
        var s=Sequence(1);
        s.Positions[3]=s.Positions[3] with {Result=Result() with {SceneChange=true}};
        Assert.Empty(s.Consequences());
        var other=Sequence(1);
        other.Positions[5].Previews=[];
        Assert.Empty(other.Consequences());
    }

    [Fact]
    public void RestorationIsLocalToDescendantsAndCanChangeTheOutcome()
    {
        var s=Sequence(1);
        int next=s.Observe(new(5,Input("c"),"test"),Result());
        s.Positions[next].Visual=s.Positions[5].Visual;
        s.Positions[next].Previews=[Preview("a",18,1),Preview("b",12,1)];
        var recovery=s.Consequences().Last();
        Assert.Equal((next,1),(recovery.Event,recovery.Direction));
        s.Positions.RemoveAt(next);
        Assert.Single(s.Consequences());
    }

    [Fact]
    public void RepeatedRepairWithNoWorldEffectsTriggersOneAlternative()
    {
        var s=EpisodeSearch<int>.Start(new([],[],""));
        s.Positions[0].Choices=[Input("a"),Input("b")];
        for(int i=0;i<6;i++)
            s.Observe(new(i,Input("a") with {RestoresControl=i is 1 or 3},"test"),Result(false));
        Assert.Equal(0,s.Next(Limits,out var retry));
        Assert.Equal("b",retry!.Action.Target);
        Assert.Single(s.Consequences());
        Assert.Equal(-1,s.Next(Limits with {Nodes=7},out _));
    }
}
