using System.Text.Json;

namespace CopperPlay.Tests;

public sealed class WorldModelTests
{
    private static readonly Observation Empty=new([],["verified"],"day");
    private static readonly SpatialPlan East=new("room","object",new(0,0),new(60,40),new(1,0),
        new(120,40),new(98,40),[new(100,40),new(120,40)]);
    private static Experiment<int> Input(string control)=>new(control,"object","now",[1]);

    private static int Trial(EpisodeSearch<int> search,int parent,string button,WorldChange? change,int input=1)
    {
        string[] observed=change==null ? [] : ["motion"];
        return search.Observe(new(parent,Input(button) with {Inputs=[input]},"test"),
            new(Empty with {Visible=observed},[],["flash"],["image"],1,2,2){ Change=change });
    }

    [Fact]
    public void SeparatesWorldEditFromDisplacementAndRejectsAmbiguousOmissions()
    {
        var regions=new ChangeRegions();
        for(int i=0;i<16;i++)
        {
            regions.Add(20+i,10,0,0,1,0,0);
            regions.Add(40+i,10,0,0,0,0,1);
            regions.Add(30+i,20,0,2,2,0,0);
        }
        var c=regions.Read(true,true);
        Assert.Equal(new WorldChange(new(27,10),new(47,10),new(37,20)),c);
        Assert.True(c.Paired);
        regions.Add(120,30,0,0,1,0,0);
        Assert.Null(regions.Read(true,true).Omitted);
        Assert.Equal(c,regions.Read(true,true,new(25,10)));
        regions.Intersect(new());
        Assert.Null(regions.Read(true,true).Actual);
        Assert.Equal(new WorldChange(null,null,null),regions.Read(false,false));
    }

    [Fact]
    public void ReplansAroundBarrierAndRetainsDestinationAcrossCameraShift()
    {
        int[] pixels=new int[160*96];
        for(int y=16;y<96;y++) Array.Fill(pixels,1,y*160+80,8);
        var map=RouteMap.Observe(160,96,pixels,pixels,pixels)!;
        ObjectiveCandidate goal=new("object",new(130,52),new(126,52),40);
        var plan=map.Synthesize(new("A",new(0,0),[]),"a",new(40,52),new(1,0),[goal])!;
        Assert.NotNull(plan.Barrier);
        Assert.True(plan.Stages.Length>=3);
        Assert.True(plan.Stages[0].Y<16);
        Assert.Equal(goal.Position,plan.Stages.Last());
        Assert.True(plan.Gain(new(null,null,plan.Barrier))>0);
        ObjectiveCandidate rival=new("other",new(10,52),new(14,52),5);
        var shifted=goal with { Position=new(106,52),Approach=new(102,52) };
        var next=map.Synthesize(new("A",new(24,0),[]),"b",new(16,52),new(-1,0),[rival,shifted],plan)!;
        Assert.Equal(shifted.Position,next.Goal);
        Assert.Equal(rival.Position,map.Synthesize(new("B",new(24,0),[]),"b",new(32,52),
            new(-1,0),[rival,shifted],plan)!.Goal);
    }

    [Fact]
    public void LearnsDirectionAndRescoresTheSameActionAgainstAnotherStage()
    {
        var s=EpisodeSearch<int>.Start(Empty);
        s.Positions[0].Routes=[East];
        int right=Trial(s,0,"u",new(new(76,40),new(60,40),null));
        int left=Trial(s,0,"v",new(new(44,40),new(60,40),null));
        Assert.True(s.Progress(right)>0 && s.Progress(left)<0);
        foreach(var p in s.Positions) p.Choices=[];
        s.Positions[right].Routes=[East with {Stages=[new(12,40)]}];
        s.Positions[right].Choices=[Input("u"),Input("v")];
        s=JsonSerializer.Deserialize<EpisodeSearch<int>>(JsonSerializer.Serialize(s))!;
        Assert.True(s.Forecast(right,Input("u")).ExpectedGain<0);
        Assert.Equal(right,s.Next(new(40,80,40,12),out var request));
        Assert.Equal("v",request!.Action.Control);
        Assert.Equal("advance toward waypoint",request.Reason);
        s.Positions[right].Routes=[East with {Map="unrelated"}];
        Assert.Equal(0,s.Forecast(right,Input("u")).Trials);
    }

    [Fact]
    public void RemappedControlsNavigateUnseenTurnsAfterMatchedProbes()
    {
        for(int seed=120;seed<144;seed++)
        {
            var random=new Random(seed);
            PixelPoint[] offsets=[new(12,0),new(-12,0),new(0,12),new(0,-12)];
            random.Shuffle(offsets);
            var options=Enumerable.Range(0,4).Select(i=>Input("button"+i) with {Inputs=[i]}).ToArray();
            var s=EpisodeSearch<int>.Start(Empty);
            var start=East.Origin;
            PixelPoint Move(PixelPoint p,int i)=>new(p.X+offsets[i].X,p.Y+offsets[i].Y);
            s.Positions[0].Routes=[East];
            // Sample each remapped input at the same origin. Only the
            // resulting displacements are observable to the planner.
            foreach(var input in options)
                Trial(s,0,input.Control,new(Move(start,input.Inputs.Single()),start,null),input.Inputs.Single());
            int current=Trial(s,0,"reset",null);
            foreach(var p in s.Positions) p.Choices=[];
            int x=random.Next(2)==0 ? -12 : 12,y=random.Next(2)==0 ? -12 : 12;
            PixelPoint[] stages=[new(start.X+x,start.Y),new(start.X+x,start.Y+y),
                new(start.X+x*2,start.Y+y),new(start.X+x*2,start.Y+2*y)];
            var at=start;
            for(int j=0;j<stages.Length;j++)
            {
                var p=s.Positions[current];
                p.Routes=[East with {Origin=at,Goal=stages[^1],Stages=stages[j..],Barrier=null}];
                p.Choices=options;
                Assert.Equal(current,s.Next(new(40,100,30,10),out var request));
                var next=Move(at,request!.Action.Inputs.Single());
                Assert.Equal(stages[j],next);
                p.Choices=[];
                current=Trial(s,current,request.Action.Control,new(next,at,null),request.Action.Inputs.Single());
                Assert.True(s.Positions[current].PriorForecast!.ExpectedGain>0);
                at=next;
            }
            Assert.Equal(stages[^1],at);
            Assert.Equal(at,s.Route(current).Skip(1).Aggregate(start,(p,n)=>Move(p,n.Action!.Inputs.Single())));
            Assert.False(s.Candidate(current));
        }
    }

    [Fact]
    public void RepeatedSelectionPairsLoseToANewExperimentWithoutAMap()
    {
        var s=EpisodeSearch<int>.Start(Empty);
        int p=0;
        foreach(var b in new[]{"a","b","a"}) p=Trial(s,p,b,null);
        foreach(var n in s.Positions) n.Choices=[];
        s.Positions[p].Choices=[Input("b"),Input("c")];
        Assert.Equal(3,s.Forecast(p,Input("b")).RepeatPenalty);
        Assert.Equal(0,s.Forecast(p,Input("b") with {Target="another"}).RepeatPenalty);
        Assert.Equal(p,s.Next(new(40,100,30,10),out var request));
        Assert.Equal("c",request!.Action.Control);
    }

    [Fact]
    public void PenalizesRepeatedSilentPairsButLeavesNovelTimingAndSiblingAvailable()
    {
        var s=EpisodeSearch<int>.Start(Empty);
        int p=0;
        foreach(string control in new[]{"a","b","a"})
        {
            s.Positions[p].Routes=[East];
            p=Trial(s,p,control,null);
        }
        s.Positions[p].Routes=[East];
        Assert.True(s.Forecast(p,Input("b")).RepeatPenalty>=3);
        Assert.Equal(0,s.Forecast(p,Input("b") with {Timing="later"}).RepeatPenalty);
        Assert.Equal(0,s.Forecast(0,Input("b")).RepeatPenalty);
        Assert.False(s.Candidate(p));
    }
}
