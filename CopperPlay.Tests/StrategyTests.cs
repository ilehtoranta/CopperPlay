using System.Text.Json;

namespace CopperPlay.Tests;

public sealed class StrategyTests
{
    private static readonly Observation Initial=new([],["finish"],"start");
    private static readonly EpisodeLimits Limits=new(120,500,60,20);

    private static int Step(EpisodeSearch<int> search,int parent,Experiment<int> input,params string[] effects) =>
        search.Observe(new(parent,input,"test"),new(Initial with { Visible=effects },[],[],["image"],1,2,2));

    [Fact]
    public void SubgoalSurvivesSetupAndRestoreButCannotLeakBetweenRoutes()
    {
        var search=EpisodeSearch<int>.Start(Initial);
        Experiment<int> press=new("key","lamp","early",[1]);
        search.Positions[0].Advice=[new("key","lamp","lit","try","early","check power")];
        int first=Step(search,0,press);
        int sibling=Step(search,0,new("other","lamp","early",[2]),"lit");
        int setup=Step(search,first,new("wait","clock","now",[3]));
        var late=press with {Timing="late"};
        foreach(var p in search.Positions) p.Choices=[];
        search.Positions[setup].Choices=[new("other","lamp","later",[4]),late];
        search=JsonSerializer.Deserialize<EpisodeSearch<int>>(JsonSerializer.Serialize(search))!;
        Assert.Equal("check power",search.Plan(setup).Pending?.Claim);
        Assert.Null(search.Plan(sibling).Pending);
        Assert.Null(search.Plan(sibling).Milestone?.Claim);
        Assert.Equal(setup,search.Next(Limits,out var action));
        Assert.Equal("pursue route subgoal",action!.Reason);
        int lit=Step(search,setup,late,"lit");
        Assert.Equal(lit,search.Plan(lit).Milestone?.Reached);
        Assert.Null(search.Plan(lit).Pending);
        Assert.False(search.Candidate(lit));
        int failed=Step(search,first,late);
        Assert.Null(search.Plan(failed).Pending);
        Assert.Null(search.Plan(failed).Milestone);
    }

    [Fact]
    public void FollowsDelayedSequenceDespiteCompetingHighlightsAndReplaysIt()
    {
        // A randomized chain with a persistent signal at the first step,
        // then several visually neutral decisions. Wrong inputs end a route.
        for(int seed=10;seed<22;seed++)
        {
            var random=new Random(seed);
            int[] code=Enumerable.Range(0,6).Select(_=>random.Next(2)).ToArray();
            var states=new List<int>{0};
            var search=EpisodeSearch<int>.Start(Initial);
            int winner=-1;
            while(search.Limit(Limits)==null)
            {
                int i=search.Next(Limits,out var request);
                if(i<0) break;
                if(request==null)
                {
                    search.Positions[i].Choices=states[i]<0 ? [] :
                        [new("button","A","now",[0]),new("button","B","now",[1])];
                    continue;
                }
                int stage=states[i];
                int next=request.Action.Inputs[0]==code[stage] ? stage+1 : -1;
                states.Add(next);
                string[] effect=next==1 ? ["powered"] : next==code.Length ? ["finish"] : [];
                int id=search.Observe(request,new(Initial with {Visible=effect},[],["flash "+i],["frame"],1,2,2));
                if(search.Candidate(id)){winner=id;break;}
            }
            Assert.True(winner>0);
            Assert.Equal(code,search.Route(winner).Select(n=>n.Action!.Inputs.Single()));
            Assert.Equal(2,search.Plan(winner).Advances);
            foreach(int depth in Enumerable.Range(2,code.Length-1))
                Assert.Contains(search.Positions,n=>n.Depth==depth && n.Reason=="extend promising sequence");
        }
    }

    [Theory]
    [InlineData(13,-6)]
    [InlineData(-7,9)]
    public void ScrollCompensationKeepsAnIndependentEdit(int dx,int dy)
    {
        const int w=160,h=96;
        var rng=new Random(31);
        var reference=Enumerable.Range(0,w*h).Select(_=>rng.Next(100000)).ToArray();
        int[] current=new int[w*h];
        for(int y=0;y<h;y++)
        for(int x=0;x<w;x++)
            if((uint)(x+dx)<w && (uint)(y+dy)<h) current[(y+dy)*w+x+dx]=reference[y*w+x];
        var motion=CameraMotion.Detect(reference,current,w,h);
        Assert.Equal(new CameraMotion(dx,dy),motion);
        Assert.Equal(reference,motion.Compensate(reference,current,w));
        current[(50+dy)*w+90+dx]=-1;
        Assert.Equal(-1,motion.Compensate(reference,current,w)[50*w+90]);
        Assert.Equal(default,CameraMotion.Detect(reference,reference,w,h));
        Assert.Equal(default,CameraMotion.Detect(reference,new int[w*h],w,h));
    }

    [Fact]
    public void LocalMovingObjectIsNotACamera()
    {
        const int w=200,h=120;
        var a=new int[w*h];
        var b=new int[w*h];
        var rng=new Random(44);
        for(int y=10;y<28;y++)
        for(int x=45;x<72;x++) a[y*w+x]=b[y*w+x+30]=rng.Next();
        Assert.Equal(default,CameraMotion.Detect(a,b,w,h));
    }
}
