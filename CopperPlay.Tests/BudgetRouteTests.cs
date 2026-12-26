namespace CopperPlay.Tests;

public sealed class BudgetRouteTests
{
    static string Id(int n)=>n.ToString("X64");
    static PracticePoint Point(int tick,int progress)=>new(Id(tick),tick,progress,null);

    [Fact]
    public void RepeatedLateFailuresMoveEarlierEvenOnTurnBasedPaths()
    {
        PracticePoint[] points=[Point(10,0),Point(14,1),Point(16,2),Point(18,3),Point(19,4)];
        var f=new PracticeFrontier(Id(1),points[0]);
        var limit=new PracticeBudget(20,2);
        f.Observe(Id(1),1,points,20,1,limit);
        Assert.Equal(16,f.Next(Id(1),limit)!.Point.Field);
        f.Observe(Id(1),2,points,20,1,limit);
        Assert.Equal(14,f.Next(Id(1),limit)!.Point.Field);
        Assert.Null(f.Next(Id(1),new(11,2)));
        Assert.Throws<ArgumentException>(()=>f.Next(Id(1),new(15,-1)));
        Assert.Equal(19,f.Next(Id(1)).Point.Field);
    }

    [Fact]
    public void PreserveShorterPrefixAcrossPruningAndNeverMergeEqualProgress()
    {
        var path=Enumerable.Range(1,500).Select(t=>Point(t,t)).ToArray();
        var f=new PracticeFrontier(Id(0),path[0]);
        f.Observe(Id(0),1,path,501,1);
        var chosen=f.Next(Id(0),new(70,10))!;
        Assert.InRange(chosen.Point.Field,2,60);
        var a=Point(510,600);
        var b=Point(550,600);
        f.Observe(Id(0),2,[path[0],a,b],555,1);
        Assert.Equal(a,f.Next(Id(0),new(600,10))!.Point);
        Assert.Equal(b,f.Next(Id(0),new(600,10))!.Point);
    }

    [Fact]
    public void IndependentVerifiedRoutesSurviveRoundTrip()
    {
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
