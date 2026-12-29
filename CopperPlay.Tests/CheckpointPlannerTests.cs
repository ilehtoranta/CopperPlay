using System.Text.Json;

namespace CopperPlay.Tests;

public class CheckpointPlannerTests
{
    static readonly string Scope=new('A',64);
    static readonly string[] Controls=["walk","take","use","jump"];
    static readonly EpisodeLimits Limit=new(50,1000,30,5);
    static readonly CheckpointView Start=new("hall",[]);
    static readonly CheckpointView Equipped=new("hall",["tool","badge"]);
    static readonly CheckpointView Exit=new("exit",[]);
    static CheckpointPlanner Search()=>new(Scope,Controls,Start,"origin",
        [new("collect",null,["badge"]),new("leave","exit",[])],3);
    static CheckpointMove Move(string name,string key,int duration=5,params string[] requires)=>
        new(name,requires,[new([key],duration,0,0),new([],3,0,0)]);
    static CheckpointTrace Seen(CheckpointView? view,string origin="origin",string end="end")=>
        new(origin,["action",end],view,view);
    static CheckpointPlanner Resume(CheckpointPlanner p)=>CheckpointPlanner.Restore(Scope,Controls,"origin",
        JsonSerializer.Deserialize<CheckpointArchive>(JsonSerializer.Serialize(p.Save()))!);

    [Fact]
    public void RetainsPrerequisitesAndExactReplayAcrossRestart()
    {
        var p=Search();
        CheckpointMove[] menu=[Move("leave","use",5,"badge"),Move("collect","take")];
        Assert.True(p.Step(Limit,_=>menu,(id,plan)=>
        {
            Assert.Equal(0,id);
            Assert.Equal("take",plan[0].Held.Single());
            return Seen(Equipped) with {BeforeTail=new("hall",["badge","tool"])};
        }));
        p=Resume(p);
        Assert.Null(p.Solution);
        Assert.Equal(1,p.Map.Last().Stage);
        Assert.True(p.Step(Limit,_=>menu,(id,plan)=>
        {
            Assert.Equal(1,id);
            Assert.Equal("use",plan[0].Held.Single());
            return Seen(Exit,"end","outside");
        }));
        var restored=Resume(p);
        Assert.Equal(2,restored.Solution);
        Assert.Empty(restored.Map.Last().View.Facts);
        Assert.Equal(["action","end","action","outside"],restored.Route(2).Select(s=>s.Picture));
        Assert.Equal(4,restored.Simulations);
        Assert.Equal(32,restored.Fields);
        Assert.False(restored.Step(Limit,_=>menu,(_,_)=>throw new Exception()));
    }

    [Fact]
    public void RejectsTransientAndUnchangedSignalsAndRemembersMisses()
    {
        var p=Search();
        var seed=Move("collect","walk",4);
        IEnumerable<CheckpointMove> Menu(CheckpointNode _)=>CheckpointTiming.Sweep(seed,0,2);
        CheckpointTrace Run(int id,InputSegment[] plan)=>plan[0].Fields switch
        {
            4=>Seen(null) with {BeforeTail=Equipped},
            3=>Seen(Equipped) with {BeforeTail=Start},
            5=>Seen(Start),
            2=>Seen(null),
            6=>Seen(Equipped),
            _=>throw new Exception()
        };
        for(int i=0;i<4;i++) Assert.True(p.Step(Limit,Menu,Run));
        Assert.Single(p.Map);
        Assert.Equal(4,p.Simulations);
        p=Resume(p);
        Assert.True(p.Step(Limit,Menu,Run));
        Assert.Equal(6,p.Simulations);
        Assert.Equal(6,p.Route(5)[0].Input.Fields);
        Assert.Throws<ArgumentOutOfRangeException>(()=>p.Route(2));
    }

    [Fact]
    public void ReservesReplayAndHonorsAllLimitsBeforeSimulating()
    {
        var p=Search();
        bool Step(EpisodeLimits limits)=>p.Step(limits,_=>[Move("collect","take")],(_,_)=>Seen(Equipped));
        Assert.False(Step(Limit with {Nodes=1}));
        Assert.False(Step(Limit with {Depth=0}));
        Assert.False(Step(Limit with {Transitions=1}));
        Assert.False(Step(Limit with {Fields=15}));
        Assert.Equal(0,p.Count);
        Assert.True(Step(new(2,16,2,1)));
        Assert.False(Step(Limit with {Fields=31}));
        Assert.Equal(16,p.Fields);
    }

    [Fact]
    public void RechecksEquivalentPlacesWithoutConflatingBranches()
    {
        var p=Search();
        var take=Move("collect","take");
        var use=Move("leave","use",5,"badge");
        Assert.True(p.Step(Limit,_=>[take],(_,_)=>Seen(Equipped)));
        Assert.True(p.Step(Limit,n=>n.Id==1 ? [use] : [],(_,_)=>Seen(new("locked",[]),"end","locked")));
        Assert.True(p.Step(Limit,n=>n.Id==0 ? [Move("collect","jump")] : [],(_,_)=>Seen(Equipped)));
        Assert.Empty(p.Suggestions(0));
        Assert.Empty(p.Suggestions(1));
        Assert.Single(p.Suggestions(3));
        Assert.True(p.Step(Limit,n=>p.Suggestions(n.Id),(id,_)=>
        {
            Assert.Equal(3,id);
            return Seen(Exit,"end","outside");
        }));
        Assert.Equal("jump",p.Route(4)[0].Input.Held[0]);
    }

    [Fact]
    public void FailedInteractionLosesPriorityAndEquivalentInputsAreSkipped()
    {
        var p=Search();
        var failed=Move("collect","walk") with {Inputs=[new(["walk","jump"],5,0,0),new([],3,0,0)]};
        Assert.True(p.Step(Limit,_=>[failed],(_,_)=>Seen(null)));
        p=Resume(p);
        var alias=failed with {Target="alias",Inputs=[new(["jump","walk"],3,0,0),
            new(["walk","jump"],2,0,0),new([],3,0,0)]};
        Assert.True(p.Step(Limit,_=>[alias,Move("collect","take"),Move("different","jump")],
            (_,plan)=>
            {
                Assert.Equal("jump",plan[0].Held.Single());
                return Seen(null);
            }));
        Assert.False(p.Step(Limit,_=>[alias],(_,_)=>throw new Exception()));
    }

    [Fact]
    public void RejectsDivergenceWrongOriginAndMutatedInputWithoutPoisoningSearch()
    {
        var p=Search();
        var move=Move("collect","take");
        int calls=0;
        Assert.Throws<InvalidDataException>(()=>p.Step(Limit,_=>[move],(_,_)=>Seen(Equipped,"wrong")));
        Assert.Throws<InvalidDataException>(()=>p.Step(Limit,_=>[move],(_,_)=>Seen(Equipped) with
            {Pictures=[(++calls).ToString(),"end"]}));
        Assert.Throws<InvalidDataException>(()=>p.Step(Limit,_=>[move],(_,plan)=>
        {
            plan[0].Held[0]="use";
            return Seen(Equipped);
        }));
        Assert.Equal(0,p.Count);
        Assert.True(p.Step(Limit,_=>[move],(_,_)=>Seen(Equipped)));
        var copy=p.Save();
        copy.Attempts[0].Replay!.Pictures[0]="diverged";
        Assert.Throws<InvalidDataException>(()=>CheckpointPlanner.Restore(Scope,Controls,"origin",copy));
        Assert.Throws<InvalidDataException>(()=>CheckpointPlanner.Restore(new('B',64),Controls,"origin",p.Save()));
        Assert.Throws<InvalidDataException>(()=>CheckpointPlanner.Restore(Scope,Controls,"other",p.Save()));
        p.Map.Last().View.Facts[0]="lost";
        move.Inputs[0].Held[0]="use";
        Assert.Equal("take",Resume(p).Route(1)[0].Input.Held[0]);
    }

    [Fact]
    public void RepeatedClaimsCannotTurnAnUnchangedPictureIntoAPickup()
    {
        var p=Search();
        Assert.True(p.Step(Limit,_=>[Move("collect","take")],(_,_)=>Seen(Equipped,"origin","origin")));
        Assert.Single(p.Map);
        Assert.Equal(1,p.Simulations);
        Assert.Null(p.Save().Attempts[0].Replay);
    }

    [Fact]
    public void EarlierForkGetsAnotherChanceWhenTheAdvancedBranchStalls()
    {
        var p=Search();
        Assert.True(p.Step(Limit,_=>[Move("collect","take")],(_,_)=>Seen(Equipped)));
        for(int i=1;i<=3;i++)
            Assert.True(p.Step(Limit,n=>[Move("leave","walk",i)],(id,_)=>
            {
                Assert.Equal(1,id);
                return Seen(null,"end");
            }));
        p=Resume(p);
        Assert.True(p.Step(Limit,_=>[Move("leave","walk",4)],(id,_)=>
        {
            Assert.Equal(0,id);
            return Seen(Exit);
        }));
        Assert.Null(p.Solution); // This branch skipped the first milestone.
    }

    [Fact]
    public void InvalidMenusCancellationAndSweepBounds()
    {
        var p=Search();
        var move=Move("collect","walk");
        Assert.False(p.Step(Limit,_=>[Move("test","unknown"),Move("test","walk",121),
            move with {Inputs=[new(["walk"],1,0,0),new([],2,0,0)]},
            move with {Inputs=[new(["walk"],1,0,0),new(["jump"],3,0,0)]}],(_,_)=>throw new Exception()));
        using var cts=new CancellationTokenSource();
        Assert.Throws<OperationCanceledException>(()=>p.Step(Limit,_=>[move],(_,_)=>
        {
            cts.Cancel();
            return Seen(Equipped);
        },cts.Token));
        Assert.Equal(0,p.Count);
        Assert.Equal([119,118,120,117],CheckpointTiming.Sweep(Move("test","walk",119),0,2)
            .Select(m=>m.Inputs[0].Fields));
        Assert.Throws<ArgumentOutOfRangeException>(()=>CheckpointTiming.Sweep(move,1,1).ToArray());
    }
}
