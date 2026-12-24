namespace CopperPlay.Tests;

public class ColdProgressTests
{
    private static OutcomeFrame Frame(long value)=>new([],new(){["field"]=value});
    private static OutcomeWindow Trial(long start,long end,long later,long omit)=>
        new(Frame(start),Frame(end),Frame(later),[Frame(omit)]);

    [Fact]
    public void DelayedGainsRequireContinuationAndStayOnTheirBranch()
    {
        var o=new ColdOutcomes();
        var first=o.Observe(1,0,Trial(0,4,8,0));
        Assert.True(first.Promising);
        Assert.Equal(0,first.Progress);
        Assert.Equal(0,o.Observe(2,1,Trial(4,8,8,8)).Progress);
        Assert.Equal(OutcomeKind.Progress,o.Observe(3,2,Trial(8,9,9,8)).Kind);
        Assert.Equal(0,o.Observe(4,1,Trial(4,4,4,4)).Progress);
        Assert.Equal(0,o.Observe(5,4,Trial(4,9,9,4)).Progress);
        Assert.False(o.Observe(6,0,Trial(0,4,4,4)).Promising);
    }

    [Fact]
    public void FollowsRenewedForecastsOnlyOnTheObservedBranch()
    {
        var o=new ColdOutcomes();
        o.Observe(1,0,Trial(50,55,55,50));
        o.Observe(2,1,Trial(55,55,75,55));
        var waiting=o.Observe(3,2,Trial(55,60,75,60) with {Omitted=[Frame(60),Frame(75)]});
        Assert.True(waiting.Promising);
        Assert.Empty(waiting.Credits);
        var confirmed=o.Observe(4,3,Trial(60,75,75,75));
        Assert.Equal(new RewardCredit("field",2,20m),Assert.Single(confirmed.Credits));
        Assert.Equal(25m,confirmed.Rewards["field"]);
        Assert.Empty(o.Observe(5,4,Trial(75,75,75,75)).Credits);
        Assert.Empty(o.Observe(6,2,Trial(55,55,55,55)).Credits);
        Assert.Empty(o.Observe(7,6,Trial(55,75,75,75)).Credits);
    }

    [Fact]
    public void SplitsAnEarlierPayoffFromAnIsolatedAdditionalGain()
    {
        var o=new ColdOutcomes();
        o.Observe(1,0,Trial(10,12,16,10));
        var both=o.Observe(2,1,Trial(12,21,21,16) with {Omitted=[Frame(16),Frame(16)]});
        Assert.Equal(new[]{new RewardCredit("field",1,6),new RewardCredit("field",2,5)},both.Credits);
        Assert.Equal(11m,both.Rewards["field"]);
        Assert.Equal(1,both.Progress);
        Assert.Single(both.Advances);
        var drift=o.Observe(3,1,Trial(12,21,21,21));
        Assert.Equal(new RewardCredit("field",1,6),Assert.Single(drift.Credits));
        Assert.Empty(drift.Rewards);
    }

    [Fact]
    public void MissingContradictedAndExpiredForecastsCannotClaimFutureDrift()
    {
        var o=new ColdOutcomes();
        o.Observe(1,0,Trial(0,0,10,0));
        o.Observe(2,1,Trial(0,0,10,0) with { End=new([],new()) });
        Assert.Empty(o.Observe(3,2,Trial(0,10,10,10)).Credits);
        Assert.Empty(o.Observe(4,1,Trial(0,10,0,10)).Credits);
        var delayed=Trial(0,0,10,0) with {Omitted=[Frame(0),Frame(10)]};
        for(int i=5;i<=7;i++) o.Observe(i,i==5?1:i-1,delayed);
        Assert.Empty(o.Observe(8,7,Trial(0,10,10,10)).Credits);
    }

    [Fact]
    public void ChainedForecastsRetainSeparateSources()
    {
        var o=new ColdOutcomes();
        o.Observe(1,0,Trial(0,0,10,0));
        var next=o.Observe(2,1,Trial(0,12,16,10));
        Assert.Equal(new RewardCredit("field",1,10),Assert.Single(next.Credits));
        var confirmed=o.Observe(3,2,Trial(12,16,16,16));
        Assert.Equal(new RewardCredit("field",2,6),Assert.Single(confirmed.Credits));
        Assert.Equal(16m,confirmed.Rewards["field"]);
    }

    [Fact]
    public void RewardsExcludeBaselinesPassiveDriftAndUnconfirmedForecasts()
    {
        var o=new ColdOutcomes();
        Assert.Empty(o.Observe(1,0,Trial(100,104,104,100)).Rewards);
        Assert.Empty(o.Observe(2,1,Trial(104,200,200,200)).Rewards);
        Assert.Empty(o.Observe(3,2,Trial(200,201,206,200)).Rewards);
        Assert.Equal(10m,o.Observe(4,3,Trial(201,210,210,210)).Rewards["field"]);
        Assert.Empty(o.Observe(5,3,Trial(201,201,201,201)).Rewards);
        Assert.Empty(o.Observe(6,4,Trial(210,209,209,210)).Rewards);
    }

    [Fact]
    public void PrefersLargerConfirmedReturnThenMoreFrequentGains()
    {
        var tree=EpisodeSearch<int>.Start(new([],[],""));
        var plan=new ColdSearch<int>(tree,new("root"));
        var o=new ColdOutcomes();
        int Route(params int[] gains)
        {
            int parent=0,total=0;
            foreach(int gain in gains)
            {
                int next=tree.Positions.Count;
                var id=tree.Observe(new(parent,new(next.ToString(),"","",[next]),"try"),
                    new(new(["change"],[],""),[],[],[next.ToString()],1,1,1));
                var reading=o.Observe(id,parent,Trial(total,total+gain,total+gain,total));
                plan.Record(id,plan.Interpret(id,reading));
                parent=id;
                total+=gain;
            }
            return parent;
        }
        Route(1,1,1,1);
        Route(1000);
        Assert.Equal(Route(6,6),plan.Best);
        Assert.Equal(Route(4,4,4),plan.Best);
    }

    [Fact]
    public void NormalizesIndependentCountersAndReconsidersEarlierRoutes()
    {
        var tree=EpisodeSearch<int>.Start(new([],[],""));
        var plan=new ColdSearch<int>(tree,new("root"));
        int Add(decimal a,decimal b,string? failure=null,bool goal=false)
        {
            string key=tree.Positions.Count.ToString();
            int id=tree.Observe(new(0,new(key,"","",[tree.Positions.Count]),"try"),
                new(new([],[],""),[],[],[key],1,1,1));
            plan.Record(id,new(key,1,failure,goal)
                {Rewards=new Dictionary<string,decimal>{{"a",a},{"b",b}}});
            return id;
        }
        int first=Add(10000,4);
        int second=Add(2000,10);
        Assert.Equal(first,plan.Best);
        Add(50000,0.1m,"failure");
        Assert.Equal(first,plan.Best);
        Add(50000,0.1m);
        Assert.Equal(second,plan.Best);
        Assert.Equal(Add(1,1,goal:true),plan.Best);
    }

    [Fact]
    public void ReversalAndSiblingPathsDoNotAccumulateTerritory()
    {
        var o=new ColdOutcomes();
        OutcomeReading Visit(int id,int parent,int shift,byte appearance)=>
            o.Observe(id,parent,Trial(0,0,0,0) with {Place=new(shift,0,Enumerable.Repeat(appearance,216).ToArray())});
        Assert.Equal(1,Visit(1,0,60,10).Territory);
        Assert.Equal(2,Visit(2,1,60,20).Territory);
        Assert.Equal(2,Visit(3,2,-60,10).Territory);
        Assert.Equal(2,Visit(4,3,-60,0).Territory);
        Assert.Equal(0,Visit(5,0,0,10).Territory);
        Assert.Equal(1,Visit(6,0,60,10).Territory);
    }

    [Fact]
    public void ExtendsEvidenceButHonoursDepthAndBudget()
    {
        EpisodeSearch<int> tree=EpisodeSearch<int>.Start(new([],[],""));
        var plan=new ColdSearch<int>(tree,new("root"));
        Experiment<int>[] Menu(int i)=>[new("a","","",[1]),new("b","","",[2])];
        var limits=new EpisodeLimits(6,6,7,2);
        var req=plan.Next(limits,Menu)!;
        int id=tree.Observe(req,new(new([],[],""),[],[],["one"],1,1,1));
        plan.Record(id,new("root"){Promising=true});
        Assert.Equal(id,plan.Next(limits,Menu)!.Parent);
        Assert.Equal(0,plan.Next(limits with {Depth=1},Menu)!.Parent);
        Assert.Null(plan.Next(limits with {Fields=1},Menu));
    }
}
