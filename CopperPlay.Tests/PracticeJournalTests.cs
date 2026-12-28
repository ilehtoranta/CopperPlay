namespace CopperPlay.Tests;

public sealed class PracticeJournalTests
{
    static string Id(int n)=>n.ToString("X64");
    static readonly string[][] Legal=[["a"],["b"]];
    static readonly PracticePoint Origin=new(Id(1),0,0,null);
    static PracticePoint[] Route(int n)=>Enumerable.Range(0,21)
        .Select(i=>i==0?Origin:new PracticePoint(Id(n*100+i),i*10,Math.Min(6,i),null)).ToArray();
    static PlanningBoundary At(PracticePoint p)=>new(Id(0),3,p.Field,p.Anchor);
    static PracticeJournal Create(int game=0,int objective=2)=>
        new(Id(game),Id(objective),Origin,10,20,new HashSet<string>{"a","b"});
    static CourseFrame[] Views(int delta=0)=>Enumerable.Range(0,3).Select(i=>
        new CourseFrame(Enumerable.Range(0,96*64).Select(k=>
            (20+i*10+delta+(k%96<48?50:0))*0x10101).ToArray())).ToArray();
    static HorizonPlan Choice(PracticePoint[] path,string input="a")=>
        new([new([input],5,0,0),new([],5,0,0)],At(path[12]),1,2,20,"stable");
    static bool Learn(PracticeJournal book,int n,StrategicRisk risk=StrategicRisk.Safe,string input="a")
    {
        var path=Route(n);
        return book.Observe(At(path[11]),Choice(path,input),At(path[12]),Views(),path,risk,true);
    }
    static SkillAdvice Ask(PracticeJournal book,int n,int delta=0)=>
        book.Recall(At(Route(n)[11]),Route(n)[..12],Views(delta),10,Legal);

    [Theory]
    [InlineData(StrategicRisk.Loss)]
    [InlineData(StrategicRisk.Unknown)]
    public void AmbiguousSkillsCompeteAndRequireFreshConfirmation(StrategicRisk risk)
    {
        var book=Create();
        Assert.True(Learn(book,1));
        Assert.True(Learn(book,2,input:"b"));
        Assert.Null(Ask(book,3).Suggestion);
        var path=Route(3)[..12];
        int spent=0;
        var decision=book.PlanAdaptive(At(path[^1]),path,Views(),Legal,[10],3,90,1,0,(b,m)=>{
            int n=m.Sum(x=>x.Fields);
            spent+=n;
            bool first=b==At(path[^1]);
            string state=first ? Id(m.Length==2 && m[0].Held.Contains("a")?90:
                m.Length==2 && m[0].Held.Contains("b")?91:92) : b.State;
            var end=b with {Fields=b.Fields+n,State=state};
            return new(b,end,!first && state==Id(90)?risk:StrategicRisk.Safe,
                0,true){Progress=state==Id(90)?100:state==Id(91)?50:0};
        });
        Assert.Equal(2,decision.SkillProbes);
        Assert.Equal(1,decision.SkillVerified);
        Assert.Equal("skill",decision.Plan!.Stop);
        Assert.Equal(Id(91),decision.Plan.Expected.State);
        Assert.InRange(spent,60,90);
        Assert.Equal(spent,decision.Plan.SimulatedFields);
    }

    [Fact]
    public void IllegalNeighbourIsNeverProbed()
    {
        var book=Create();
        Assert.True(Learn(book,1));
        var path=Route(2)[..12];
        var decision=book.PlanAdaptive(At(path[^1]),path,Views(),[["b"]],[10,10],2,120,1,0,(b,m)=>{
            Assert.DoesNotContain(m,x=>x.Held.Contains("a"));
            return new(b,b with {Fields=b.Fields+m.Sum(x=>x.Fields),State=Id(90)},
                StrategicRisk.Safe,0,true){Progress=10};
        });
        Assert.Equal(0,decision.SkillProbes);
    }

    [Fact]
    public void DelayedConfirmationAndExactJoinAreRequired()
    {
        var book=Create();
        var p=Route(1);
        Assert.False(Learn(book,1,StrategicRisk.Unknown));
        Assert.False(book.Observe(At(p[11]),Choice(p),At(p[12]),Views(),p[..14],StrategicRisk.Safe,true));
        Assert.Throws<InvalidDataException>(()=>book.Observe(At(p[11]),Choice(p),At(p[13]),Views(),p,StrategicRisk.Safe,true));
        Assert.Equal(0,book.SkillCount);
        Assert.True(Learn(book,1));
        Assert.True(Ask(book,1).Exact);
        var hint=Ask(book,2,2);
        Assert.False(hint.Exact);
        Assert.Equal("a",hint.Suggestion![0].Held[0]);
        hint.Suggestion[0].Held[0]="b";
        Assert.Equal("a",Ask(book,1).Suggestion![0].Held[0]);
        Assert.Null(Ask(book,2,40).Suggestion);
        Assert.Null(book.Recall(At(p[11]),p[..12],Views(),10,[["b"]]).Suggestion);
        Assert.True(Learn(book,2,input:"b"));
        Assert.Null(Ask(book,3).Suggestion);
    }

    [Fact]
    public void ADelayedLossWithdrawsTheExposedSkill()
    {
        var p=Route(1);
        var book=Create();
        Assert.True(Learn(book,1));
        Assert.True(book.Observe(At(p[11]),Choice(p),At(p[12]),Views(),p[..16],StrategicRisk.Loss,false));
        Assert.Null(Ask(book,1).Suggestion);
        Assert.False(Learn(book,1));
    }

    [Fact]
    public void RecalledActionMustWinFreshSimulation()
    {
        var book=Create();
        Learn(book,1);
        var p=Route(2);
        int trials=0;
        var decision=book.Plan(At(p[11]),p[..12],Views(2),Legal,[10],2,20,1,0,(start,move)=>{
            trials++;
            bool loss=move.Any(m=>m.Held.Contains("a"));
            return new(start,start with {Fields=120,State=Id(500+trials)},
                loss?StrategicRisk.Loss:StrategicRisk.Safe,loss?100:0,true);
        });
        Assert.NotNull(decision.Advice.Suggestion);
        Assert.Equal(2,trials);
        Assert.All(decision.Plan!.First,m=>Assert.Empty(m.Held));
    }

    [Fact]
    public void ReloadedWarningsForceLookaheadEvenWhenAStableLeaderExists()
    {
        var book=Create();
        Assert.True(Learn(book,1,StrategicRisk.Loss));
        Assert.False(Learn(book,1,StrategicRisk.Loss));
        Assert.Null(Ask(book,3).DangerLead);
        Assert.True(Learn(book,2,StrategicRisk.Loss));
        var file=Path.GetTempFileName();
        try
        {
            book.Save(file);
            var reloaded=Create();
            reloaded.Load(file);
            Assert.Equal(2,reloaded.LossCount);
            Assert.Equal(10,Ask(reloaded,3).DangerLead);
            Assert.NotNull(Ask(reloaded,3).RestartIndex);
            var p=Route(3);
            int calls=0;
            HorizonSample Sample(PlanningBoundary b,InputSegment[] m)=>
                new(b,b with {Fields=b.Fields+10,State=Id(900+(++calls))},StrategicRisk.Safe,calls*3,true);
            PracticedDecision Decide(int budget)=>reloaded.Plan(At(p[11]),p[..12],Views(),
                Legal,[10,10,10],2,budget,1,0,Sample);
            Assert.Null(Decide(40).Plan);
            Assert.Equal(3,Decide(60).Plan!.Depth);
        }
        finally { File.Delete(file); }
    }

    [Fact]
    public void BoundedAtomicRoundTripRejectsIncompatibleAndTruncatedFiles()
    {
        string file=Path.GetTempFileName();
        try
        {
            var book=Create();
            for(int i=1;i<=130;i++) Learn(book,i);
            Assert.Equal(128,book.SkillCount);
            book.Save(file);
            book.Save(file);
            var other=Create();
            other.Load(file);
            Assert.True(Ask(other,130).Exact);
            Assert.False(Ask(other,1).Exact);
            Assert.Throws<InvalidDataException>(()=>Create(game:4).Load(file));
            Assert.Throws<InvalidDataException>(()=>Create(objective:5).Load(file));
            File.WriteAllText(file,"{");
            Assert.Throws<InvalidDataException>(()=>other.Load(file));
            Assert.True(Ask(other,130).Exact);
        }
        finally { File.Delete(file); }
    }
}
