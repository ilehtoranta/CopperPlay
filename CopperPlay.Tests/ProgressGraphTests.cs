using CopperPlay;

public sealed class ProgressGraphTests
{
    static readonly HashSet<string> Controls=["fire"];
    static string Key(char c)=>new(c,64);
    static ProgressEdge Edge(char from,char to,int fields,int score,int lives,int bonuses,
        ProgressResult result=ProgressResult.Milestone)=>new(Key(from),Key(to),"Finish","Reached marker",result,
        [new(new(["fire"],fields,0,0),Key('F'))],new(score,true),new(lives,true),new(bonuses,true));

    static ProgressGraph Routes()=>ProgressGraph.Empty(Key('A'))
        .Remember(Edge('0','1',60,5500,2,1),Controls)
        .Remember(Edge('0','2',90,7500,1,3),Controls)
        .Remember(Edge('0','3',40,2500,3,0),Controls);

    [Theory]
    [InlineData("",'1')]
    [InlineData(" [route: fast]",'3')]
    [InlineData(" [route: normal]",'1')]
    [InlineData(" [route: fast score>=5000]",'1')]
    [InlineData(" [route: score]",'2')]
    [InlineData(" [route: bonuses]",'2')]
    [InlineData(" [route: lives]",'3')]
    [InlineData(" [route: score lives>=2]",'1')]
    public void PreferenceSurvivesReload(string suffix,char target)
    {
        var graph=ProgressGraph.Open(Routes().Encode(Controls),Key('A'),Controls);
        Assert.Equal(Key(target),Assert.Single(graph.Plan(Key('A'),Key('0'),"Finish"+suffix,100)).To);
    }

    [Fact]
    public void UnknownAndTentativeAreNotZero()
    {
        var g=ProgressGraph.Empty(Key('A')).Remember(Edge('0','1',2,1,1,1) with
            {Score=new(9000,false),Lives=null,Bonuses=null},Controls);
        foreach(var aim in new[]{"score","lives","bonuses","fast score>=0","normal lives>=0"})
            Assert.Empty(g.Plan(Key('A'),Key('0'),"Finish [route: "+aim+"]",100));
        Assert.Single(g.Plan(Key('A'),Key('0'),"Finish",100));
    }

    [Fact]
    public void OnlyExactStatesConnectAndDeathDoesNotEraseMilestones()
    {
        var g=Routes().Remember(Edge('3','4',1,10000,0,3,ProgressResult.Failed),Controls)
            .Remember(Edge('3','5',2,11000,1,1,ProgressResult.Uncertain),Controls)
            .Remember(Edge('2','6',10,10000,1,1,ProgressResult.Complete),Controls);
        Assert.Equal(6,g.Edges.Length);
        Assert.Empty(g.Plan(Key('A'),Key('3'),"Finish",100));
        Assert.Equal(Key('3'),Assert.Single(g.Plan(Key('A'),Key('0'),"Finish [route: fast]",99)).To);
        var path=g.Plan(Key('A'),Key('0'),"Finish [route: fast score>=10000]",100);
        Assert.Equal(2,path.Length);
        Assert.Equal(Key('2'),path[0].To);
        Assert.Equal(path[0].To,path[1].From);
        Assert.Empty(g.Plan(Key('B'),Key('0'),"Finish",100));
        Assert.Empty(g.Plan(Key('A'),Key('0'),"Different",100));
    }

    [Fact]
    public void RejectsDamageScopeMismatchAndBadInputs()
    {
        var bytes=Routes().Encode(Controls);
        Assert.Throws<InvalidDataException>(()=>ProgressGraph.Open(bytes,Key('B'),Controls));
        Assert.Throws<InvalidDataException>(()=>ProgressGraph.Open(bytes,Key('A'),new HashSet<string>()));
        bytes[^2]^=1;
        Assert.Throws<InvalidDataException>(()=>ProgressGraph.Open(bytes,Key('A'),Controls));
        Assert.Throws<InvalidDataException>(()=>RoutePreference.Parse("Finish [route: fast score>=x]"));
    }

    [Fact]
    public void FailedAttemptsCannotCrowdOutAllVerifiedPaths()
    {
        var g=Routes();
        for(int i=0;i<270;i++)
            g=g.Remember(Edge('0','4',1,0,0,0,ProgressResult.Failed) with {To=(1000+i).ToString("X64")},Controls);
        Assert.Equal(256,g.Edges.Length);
        Assert.Equal(3,g.Edges.Count(e=>e.Verified()));
    }
    [Fact]
    public void IndependentVerifiedRoutesSurviveRoundTrip()
    {
        static string Id(int n)=>n.ToString("X64");
        HashSet<string> controls=["select"];
        ProgressEdge Edge(int from,int to,int ticks,int score,RouteReading? risk,bool done=true)=>
            new ProgressEdge(Id(from),Id(to),"Solve","checked",done?ProgressResult.Complete:ProgressResult.Milestone,
                [new(new(["select"],ticks,0,0),Id(99))],new(score,true)){Risk=risk};
        var graph=ProgressGraph.Empty(Id(0))
            .Remember(Edge(1,2,1,20,null),controls)
            .Remember(Edge(1,3,2,40,new(0,false)),controls)
            .Remember(Edge(1,4,3,100,new(9,true),false),controls)
            .Remember(Edge(4,5,3,100,new(0,true)),controls)
            .Remember(Edge(1,6,5,50,new(3,true)),controls);
        var saved=ProgressGraph.Open(graph.Encode(controls),Id(0),controls);
        ProgressEdge[] Plan(string aim,int ticks=20)=>saved.Plan(Id(0),Id(1),"Solve [route: "+aim+"]",ticks);
        Assert.Equal(Id(2),Plan("fast")[^1].To);
        Assert.Equal(Id(5),Plan("score")[^1].To);
        Assert.Equal(Id(6),Plan("safe")[^1].To);
        Assert.Equal(Id(5),Plan("safe score>=70")[^1].To);
        Assert.Empty(Plan("safe",2));
        Assert.Empty(Plan("safe score>=101"));
    }
}
