namespace CopperPlay.Tests;

public class PracticeShortcutTests
{
    static string Id(int i)=>i.ToString("X64");
    static readonly PlanningBoundary Start=new(Id(1),2,90,Id(2));
    static RouteObservation Run(PlanningBoundary b,InputSegment[] m)
    {
        int n=m.Single().Fields;
        int next=b.Fields+n;
        return new(b with {Fields=next,State=Id(next)},m[0].Held.Length==0 ?
            PracticeResult.Completed : PracticeResult.Unknown);
    }

    static PracticeJournal Seed()
    {
        var book=new PracticeJournal(Start.Scope,Id(3),new(Start.State,90,0,null),10,10,
            new HashSet<string>{"a","b"});
        foreach(int n in new[]{10,6})
        {
            RouteStep[] path=[new([new(["a"],10,0,0)],Id(100)),
                new([new([n==10?"a":"b"],n,0,0)],Id(100+n)),new([new([],8,0,0)],Id(108+n))];
            Assert.True(book.ConfirmRoute(Start,path,PracticeResult.Completed,Run));
        }
        return book;
    }

    [Theory]
    [InlineData(0,18)]
    [InlineData(1,24)]
    [InlineData(2,26)]
    public void RebuildsSuffixAndVerifiesFromOrigin(int kind,int expected)
    {
        var book=Seed();
        var edit=kind switch {0=>new PracticeEdit(0),1=>new PracticeEdit(0,Donor:1),_=>new PracticeEdit(0,Trim:2)};
        int probes=0,checks=0;
        var result=book.TryShortcut(Start,0,edit,(b,m)=>{
            if(probes++==0) Assert.Equal(Id(100),b.State);
            return Run(b,m);
        },(b,m)=>{
            if(checks++==0) Assert.Equal(Start,b);
            return Run(b,m);
        });
        Assert.Equal(expected,result!.Fields);
        Assert.Equal(28,result.OriginalFields);
        Assert.Equal(probes+1,checks);
        Assert.Equal(Id(90+expected),result.Steps.Last().End);
        if(kind==1) Assert.Equal("b",result.Steps[1].Move[0].Held[0]);
        result.Steps[0].Move[0].Held[0]="changed";
        Assert.True(book.RecheckRoute(Start,Run));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void FailedExperimentsNeverChangeParents(int fault)
    {
        var book=Seed();
        var result=book.TryShortcut(Start,0,new(0),(b,m)=>{
            var s=Run(b,m);
            if(fault==0)return s with {Result=PracticeResult.Loss};
            if(fault==1)return s with {End=s.End with {Revision=0}};
            if(fault==2)m[0]=m[0] with {Fields=4};
            if(fault==3)return s with {Result=PracticeResult.Unknown};
            return s;
        },(b,m)=>Run(b,m) with {End=b});
        Assert.Null(result);
        Assert.Equal(2,book.RouteConfirmations);
        Assert.Equal(2,book.RouteCount);
    }

    [Fact]
    public void WrongAnchorAndUnconfirmedDonorCannotStartAProbe()
    {
        var book=Seed();
        RouteObservation Never(PlanningBoundary b,InputSegment[] m)=>throw new Exception();
        Assert.Null(book.TryShortcut(Start with {State=Id(7)},0,new(0),Never,Never));
        Assert.False(book.RecheckRoute(Start,(b,m)=>new(b,PracticeResult.Loss),1));
        Assert.Null(book.TryShortcut(Start,0,new(0,Donor:1),Never,Never));
    }
    [Fact]
    public void TerminalObservationMayFallTwoFieldsIntoTheFinalMove()
    {
        var book=Seed();
        var result=book.TryShortcut(Start,0,new(0),
            (b,m)=>Run(b,[m[0] with {Fields=2}]),Run);
        Assert.Equal(12,result!.Fields);
        Assert.Equal(2,result.Steps.Last().Move.Single().Fields);
        Assert.True(book.RecheckRoute(Start,Run,2));
        Assert.False(book.ConfirmRoute(Start,[new([new(["a"],1,0,0)],Id(91)),
            new([new([],8,0,0)],Id(99))],PracticeResult.Completed,Run));
    }
}
