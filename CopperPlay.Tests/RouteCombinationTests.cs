namespace CopperPlay.Tests;

public sealed class RouteCombinationTests
{
    private static InputSegment Move(string name,int fields)=>new([name],fields,0,0);
    private static PaceRun Run(string id,int first,int second)=>new(id,"goal",
        [new(0,[0],Move(id+"1",first)),new(first,[.1],Move(id+"2",second)),
            new(first+second,[.2],Move("unused",10))]);

    private static PartialProgress Training()=>new() { Runs=[Run("a",30,60),Run("b",60,30)] };

    [Fact]
    public void EarlierArrivalRequiresBothDonorsAndTheRealJoin()
    {
        var route=Training().Combine("goal",[0])!;
        Assert.Equal("a",route.First);
        Assert.Equal("b",route.Second);
        Assert.Equal(30,route.Saving);
        Assert.Equal(30,route.Switch);
        Assert.Equal(60,route.Fields);
        Assert.Equal(new[]{"a1","b2"},route.Plan.Select(i=>i.Held.Single()));
        int calls=0;
        double[][] Simulate(InputSegment[] plan,int[] times)
        {
            calls++;
            Assert.Equal(new[]{30,60},times);
            Assert.Equal(60,plan.Sum(i=>i.Fields));
            bool joined=plan[0].Held.Single()=="a1" && plan[^1].Held.Single()=="b2";
            return [[.1],[joined?.2:.12]];
        }
        Assert.True(PartialProgress.Check(route,[Move("c",10)],Simulate));
        Assert.Equal(4,calls);
        Assert.False(PartialProgress.Check(route,[Move("c",10)],(_,_)=>[[.4],[.2]]));
        Assert.False(PartialProgress.Check(route,[Move("c",10)],(_,_)=>[[.1],[.2]]));
        Assert.False(PartialProgress.Check(route,route.Plan,Simulate));
        Assert.Throws<OperationCanceledException>(()=>PartialProgress.Check(route,[Move("c",10)],Simulate,new(true)));
    }

    [Fact]
    public void RefineAdjustsTheSwitchButPreservesTimeAndTheArchivedInputs()
    {
        var route=Training().Combine("goal",[0])!;
        var chosen=PartialProgress.Refine(route,[Move("c",60)],(plan,times)=>
        {
            Assert.Equal(60,plan.Sum(s=>s.Fields));
            if(plan[0].Held.Single()=="a1" && plan[0].Fields==20 && plan[^1].Held.Single()=="b2")
            {
                Assert.Equal(20,times[0]);
                return [[.1],[.2]];
            }
            return [[0],[0]];
        });
        Assert.Equal(20,chosen!.Switch);
        Assert.Equal(40,chosen.Plan[1].Fields);
        Assert.Equal(30,route.Plan[0].Fields);
        Assert.Null(PartialProgress.Refine(route,[Move("c",30)],(_,_)=>[[0],[0]]));
    }

    [Fact]
    public void NoBorrowingAcrossSectionsGapsOrUnfamiliarPictures()
    {
        var memory=Training();
        Assert.Null(memory.Combine("goal",[.6]));
        memory.Runs[1]=Run("b",60,30) with {Section="other"};
        Assert.Null(memory.Combine("goal",[0]));
        memory=Training();
        memory.Runs[0].Anchors[0]=new(0,[0],Move("a1",10));
        Assert.Null(memory.Combine("goal",[0]));
        memory.Runs[0].Anchors[0]=new(0,[0],Move("a1",30) with {Y=1});
        Assert.Null(memory.Combine("goal",[0]));
        memory.Runs[0]=Run("a",30,30);
        Assert.Null(memory.Combine("goal",[0]));
    }

    [Fact]
    public void RepeatedSceneOrExaggeratedSavingsAreRejected()
    {
        var memory=Training();
        memory.Runs[1]=Run("b",120,30);
        Assert.Null(memory.Combine("goal",[0]));
        memory=Training();
        var run=memory.Runs[0];
        memory.Runs[0]=run with {Anchors=[..run.Anchors,new(180,[0],Move("a",20))]};
        Assert.Null(memory.Combine("goal",[0]));
    }
}
