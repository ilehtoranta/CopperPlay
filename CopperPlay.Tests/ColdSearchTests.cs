namespace CopperPlay.Tests;

public class ColdSearchTests
{
    private static Experiment<int> Input(int action) => new(action.ToString(),"","",[action]);
    private static EpisodeSearch<int> Start() => EpisodeSearch<int>.Start(new([],[],""));
    private static int Add(EpisodeSearch<int> tree,ExperimentRequest<int> request,string picture,params string[] effects) =>
        tree.Observe(request,new(new(effects,[],""),[],[],[picture],1,1,1));

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void RewindsPastFalseProgressAndVerifiesContinuousRoute(int swap)
    {
        var tree=Start();
        var plan=new ColdSearch<int>(tree,new("origin"));
        EpisodeLimits limits=new(32,32,32,4);
        int surveys=0;
        Experiment<int>[] Menu(int i)
        {
            surveys++;
            return tree.Positions[i].Depth==0 ? [Input(swap),Input(1-swap)] : [Input(2),Input(3)];
        }
        // Identical-looking forks have different hidden resources. The profitable
        // prefix is a trap. The useful prefix incurs a short-term penalty.
        while(plan.Next(limits,Menu) is {} next)
        {
            var id=Add(tree,next,next.Parent==0 ? "fork" : "end");
            bool trap=tree.Route(id).First().Action!.Inputs[0]==swap;
            plan.Record(id,next.Parent==0 ? new("fork",trap ? 10 : -1) :
                trap ? new("blocked",0,"depleted") : new("exit",2,Goal:true));
        }
        Assert.Equal(3,surveys);
        Assert.Equal(new[]{1-swap,2},plan.Route(plan.Best).Select(x=>x.Input));
        var failure=Assert.Single(plan.Archive());
        Assert.Equal(2,failure.Count);
        Assert.Equal(0,failure.Rewind);
        Assert.Contains(4,failure.Alternatives);
        Assert.Equal(new[]{swap,2},failure.Reproduction.Select(s=>s.Input));
        Assert.Equal(0,tree.Positions[4].Parent);
        Assert.Equal("investigate failure",tree.Positions[4].Reason);
        IEnumerable<string> Run(int[] actions)
        {
            Assert.Equal(new[]{1-swap,2},actions);
            return ["fork","end"];
        }
        Assert.True(plan.Verify(plan.Best,Run,()=>true).Completed);
        Assert.False(plan.Verify(plan.Best,Run,()=>false).Completed);
        Assert.Equal(new ColdReplay(1,false,false),plan.Verify(plan.Best,_=>["fork","wrong"],()=>throw new Exception()));
        Assert.False(plan.Verify(plan.Best,_=>["fork"],()=>true).Exact);
        Assert.False(plan.Verify(plan.Best,_=>["fork","end","extra"],()=>true).Exact);
    }

    [Fact]
    public void RepeatedMotionWithoutNewEffectsDiversifiesControls()
    {
        var tree=Start();
        var plan=new ColdSearch<int>(tree,new("origin"));
        var limits=new EpisodeLimits(12,12,8,7);
        while(plan.Next(limits,_=>[Input(1),Input(2)]) is {} request)
            plan.Observe(Add(tree,request,tree.Positions.Count.ToString(),"motion"));
        Assert.Contains(tree.Positions,p=>p.Action?.Control=="2");
        Assert.Equal(1,plan.Best);
    }

    [Fact]
    public void SuspectedStallCanStillLeadToDelayedEffect()
    {
        var tree=Start();
        var plan=new ColdSearch<int>(tree,new("a"));
        var limits=new EpisodeLimits(10,10,4,3);
        while(plan.Next(limits,_=>[Input(1)]) is {} request)
        {
            int id=Add(tree,request,"a",request.Parent==2 ? ["change"] : []);
            plan.Observe(id);
        }
        Assert.Equal(3,plan.Best);
        Assert.Equal("possible stall",Assert.Single(plan.Archive()).Kind);
        Assert.False(plan.Verify(3,_=>["a","a","a"],()=>true).Completed);
    }

    [Fact]
    public void NoSurveyAfterBudgetAndNoRepeatedIntents()
    {
        var tree=Start();
        var plan=new ColdSearch<int>(tree,new("origin"));
        var limits=new EpisodeLimits(10,10,10,1);
        Assert.Null(plan.Next(limits with { Fields=0 },_=>throw new Exception()));
        var request=plan.Next(limits,_=>[Input(2),Input(2)])!;
        plan.Observe(Add(tree,request,"b"));
        Assert.Null(plan.Next(limits,_=>throw new Exception()));
    }
}
