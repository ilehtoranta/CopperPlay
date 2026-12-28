namespace CopperPlay.Tests;

public class PracticeRouteTests
{
    static string Id(int n)=>n.ToString("X64");
    static readonly PlanningBoundary Start=new(Id(1),2,80,Id(2));
    static PracticeJournal Book(int objective=3)=>new(Id(1),Id(objective),
        new(Id(2),80,0,null),10,10,new HashSet<string>{"a"});
    static RouteStep[] Steps()=>[new([new(["a"],5,0,0)],Id(4)),new([new([],8,0,0)],Id(5))];
    static RouteObservation Run(PlanningBoundary b,InputSegment[] input)
    {
        bool first=b.Fields==80;
        return new(b with {Fields=b.Fields+input[0].Fields,State=Id(first?4:5)},
            first?PracticeResult.Unknown:PracticeResult.Completed);
    }

    [Fact]
    public void ConfirmReloadAndStrengthenFromPrivateReplay()
    {
        var book=Book();
        var steps=Steps();
        Assert.True(book.ConfirmRoute(Start,steps,PracticeResult.Completed,Run));
        steps[0].Move[0].Held[0]="changed";
        string file=Path.GetTempFileName();
        try
        {
            book.Save(file);
            Assert.Throws<InvalidDataException>(()=>Book(4).Load(file));
            var other=Book();
            other.Load(file);
            Assert.Equal(1,other.RouteConfirmations);
            Assert.False(other.RecheckRoute(Start with {State=Id(9)},(_,_)=>throw new Exception()));
            Assert.True(other.RecheckRoute(Start,(b,m)=>{
                if(b.Fields==80) Assert.Equal("a",m[0].Held[0]);
                return Run(b,m);
            }));
            Assert.Equal(2,other.RouteConfirmations);
            Assert.False(other.RecheckRoute(Start,(b,m)=>Run(b,m) with {Result=PracticeResult.Unknown}));
            Assert.Equal(0,other.RouteConfirmations);
            Assert.True(other.RecheckRoute(Start,Run));
            Assert.Equal(1,other.RouteConfirmations);
        }
        finally { File.Delete(file); }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void DriftLossEarlyGoalAndModifiedInputAbortAtFirstStep(int fault)
    {
        var book=Book();
        int calls=0;
        Assert.False(book.ConfirmRoute(Start,Steps(),PracticeResult.Completed,(b,m)=>{
            calls++;
            var s=Run(b,m);
            if(fault==0)return s with {End=s.End with {State=Id(6)}};
            if(fault==1)return s with {Result=PracticeResult.Loss};
            if(fault==2)return s with {Result=PracticeResult.Completed};
            m[0].Held[0]="x";
            return s;
        }));
        Assert.Equal(1,calls);
        Assert.Equal(0,book.RouteConfirmations);
    }

    [Fact]
    public void MissingOrContradictoryEvidenceCannotCreateARecord()
    {
        var book=Book();
        foreach(bool signal in new[]{true,false})
        {
            var result=PracticeJournal.Classify(signal,signal);
            Assert.Equal(PracticeResult.Unknown,result);
            Assert.False(book.ConfirmRoute(Start,Steps(),result,(_,_)=>throw new Exception()));
        }
        Assert.Equal(0,book.LossCount);
        Assert.Equal(0,book.RouteConfirmations);
    }
    [Fact]
    public void AlternativeWinsSurviveReloadWithoutInflatingFirstRoute()
    {
        var book=Book();
        RouteObservation Replay(PlanningBoundary b,InputSegment[] m)=>
            new(b with {Fields=b.Fields+m[0].Fields,State=Id(m[0].Fields)},PracticeResult.Completed);
        for(int i=10;i<15;i++)
            Assert.True(book.ConfirmRoute(Start,[new([new(["a"],i,0,0)],Id(i))],PracticeResult.Completed,Replay));
        Assert.Equal(4,book.RouteCount);
        Assert.Equal(4,book.RouteConfirmations);
        string file=Path.GetTempFileName();
        try
        {
            book.Save(file);
            var other=Book();
            other.Load(file);
            Assert.True(other.RecheckRoute(Start,(b,m)=>{
                Assert.Equal(11,m[0].Fields);
                return Replay(b,m);
            },1));
            Assert.Equal(5,other.RouteConfirmations);
            Assert.False(other.RecheckRoute(Start,(b,m)=>new(b,PracticeResult.Loss),0));
            Assert.Equal(4,other.RouteConfirmations);
            Assert.True(other.RecheckRoute(Start,Replay,1));
            Assert.False(other.RecheckRoute(Start,Replay,4));
        }
        finally { File.Delete(file); }
    }
}
