namespace CopperPlay.Tests;

public sealed class ContinuousSpeedTests
{
    static string Id(int i)=>i.ToString("X64");
    static readonly PlanningBoundary Start=new(Id(1),2,90,Id(2));
    static PracticeJournal Empty()=>new(Start.Scope,Id(3),new(Start.State,90,0,null),
        10,10,new HashSet<string>{"a"});

    static RouteObservation Run(PlanningBoundary b,InputSegment[] m)
    {
        int end=b.Fields+m.Single().Fields;
        return new(b with {Fields=end,State=Id(end)},m[0].Held.Length==0 ?
            PracticeResult.Completed : PracticeResult.Unknown);
    }

    static PracticeJournal Seed()
    {
        var book=Empty();
        for(int i=13;i>=10;i--)
        {
            RouteStep[] path=[new([new(["a"],i,0,0)],Id(90+i)),
                new([new(["a"],10,0,0)],Id(100+i)),new([new([],8,0,0)],Id(108+i))];
            Assert.True(book.ConfirmRoute(Start,path,PracticeResult.Completed,Run));
        }
        return book;
    }

    static PracticeJournal Reload(PracticeJournal book)
    {
        string file=Path.GetTempFileName();
        try
        {
            book.Save(file);
            var fresh=Empty();
            fresh.Load(file);
            return fresh;
        }
        finally { File.Delete(file); }
    }

    [Fact]
    public void TwoSuccessiveRecordsKeepAllParentsAndStopAtExhaustion()
    {
        var book=Seed();
        Assert.Equal(new SpeedBatch(28,8,2,2,true),book.OptimizeSpeed(Start,8,Run,Run));
        book=Reload(book);
        Assert.Equal(4,book.RouteCount);
        Assert.Equal(4,book.RouteConfirmations);
        Assert.Equal(new SpeedBatch(8,8,0,0,true),book.OptimizeSpeed(Start,8,Run,Run));
        Assert.Single(book.SpeedRecord()!);
        for(int i=0;i<4;i++) Assert.True(book.RecheckRoute(Start,Run,i));
    }

    [Fact]
    public void ResumeSkipsRejectedEditAndRestartsOnGain()
    {
        var book=Seed();
        Assert.Equal(new SpeedBatch(28,28,1,0,false),book.OptimizeSpeed(Start,1,
            (b,m)=>new(b,PracticeResult.Loss),Run));
        book=Reload(book);
        var copy=book.SpeedRecord()!;
        copy[0].Move[0].Held[0]="changed";
        bool first=true;
        var batch=book.OptimizeSpeed(Start,1,(b,m)=>{
            if(first) Assert.Equal(Start,b);
            first=false;
            return Run(b,m);
        },Run);
        Assert.False(first);
        Assert.Equal(new SpeedBatch(28,18,1,1,false),batch);
        Assert.Equal(new SpeedBatch(18,8,1,1,true),Reload(book).OptimizeSpeed(Start,1,Run,Run));
    }

    [Fact]
    public void CancelledCandidateDoesNotConsumeCursorOrInvalidatePreviousRecord()
    {
        var book=Seed();
        using var c=new CancellationTokenSource();
        int probes=0;
        Assert.Throws<OperationCanceledException>(()=>book.OptimizeSpeed(Start,4,(b,m)=>{
            if(++probes==2)c.Cancel();
            return Run(b,m);
        },Run,c.Token));
        Assert.Equal(2,book.SpeedRecord()!.Length);
        Assert.Equal(8,Reload(book).OptimizeSpeed(Start,1,Run,Run)!.BestFields);
    }

    [Fact]
    public void WrongOriginOrBadReplayCannotInitiateSearch()
    {
        var book=Seed();
        RouteObservation Never(PlanningBoundary b,InputSegment[] m)=>throw new Exception();
        Assert.Null(Empty().OptimizeSpeed(Start,1,Never,Never));
        Assert.Null(book.OptimizeSpeed(Start with {State=Id(9)},1,Never,Never));
        Assert.Null(book.OptimizeSpeed(Start,1,Never,(b,m)=>new(b,PracticeResult.Loss)));
        Assert.Null(book.SpeedRecord());
        Assert.Throws<ArgumentOutOfRangeException>(()=>book.OptimizeSpeed(Start,257,Never,Never));
    }
}
