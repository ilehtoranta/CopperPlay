namespace CopperPlay.Tests;

public sealed class PracticeContrastTests
{
    static string Key(int id)=>id.ToString("X64");
    static readonly PracticePoint Origin=new(Key(1),0,0,null);
    static PracticePoint[] PathTo(int n)=>[Origin,new(Key(n),10,1,null)];
    static PlanningBoundary Start(int n)=>new(Key(0),0,10,Key(n));
    static PracticeJournal Journal()=>new(Key(0),Key(2),Origin,10,20,new HashSet<string>{"a","b"});
    static CourseFrame[] Views()=>Enumerable.Range(0,3).Select(i=>new CourseFrame(
        Enumerable.Range(0,6144).Select(k=>(i*10+(k%96<48?60:0))*0x10101).ToArray())).ToArray();
    static PracticeArm Arm(int n,string key,StrategicRisk risk,int suffix=7)
    {
        int id=key=="a"?100:200;
        var start=Start(n);
        return new(start,[new([key],10,0,0)],start with {Fields=20,State=Key(n+id)},
            Key(suffix),start with {Fields=40,State=Key(n+id+suffix)},risk);
    }
    static bool Pair(PracticeJournal book,int n)=>book.Compare(PathTo(n),Views(),
        Arm(n,"a",StrategicRisk.Loss),Arm(n,"b",StrategicRisk.Safe));
    static SkillAdvice Advice(PracticeJournal book,int n)=>book.Recall(Start(n),PathTo(n),Views(),10,[["a"],["b"]]);

    [Fact]
    public void TransferNeedsDistinctStartsAndAlwaysRequiresSimulation()
    {
        var book=Journal();
        Assert.True(Pair(book,3));
        Assert.False(Pair(book,3));
        Assert.Equal(1,Advice(book,3).ContrastSupport);
        Assert.Null(Advice(book,4).Suggestion);
        Assert.True(Pair(book,5));
        var advice=Advice(book,4);
        Assert.False(advice.Exact);
        Assert.Equal(2,advice.ContrastSupport);
        Assert.Equal("b",advice.Suggestion![0].Held[0]);
        Assert.Null(book.Recall(Start(4),PathTo(4),Views(),10,[["a"]]).Suggestion);
        var decision=book.Plan(Start(4),PathTo(4),Views(),[["a"],["b"]],[10],2,20,1,1,
            (b,m)=>new(b,b with {Fields=20,State=Key(81)},m[0].Held.Contains("b")
                ?StrategicRisk.Loss:StrategicRisk.Safe,0,true));
        Assert.All(decision.Plan!.First,p=>Assert.Empty(p.Held));
    }

    [Fact]
    public void OpposingContinuationRetractsPreferenceAndPreservesEarlierSection()
    {
        var book=Journal();
        var a=Arm(3,"a",StrategicRisk.Safe);
        PracticePoint[] path=[..PathTo(3),new(a.Join.State,20,3,null),new(Key(44),40,5,null)];
        Assert.True(book.Observe(a.Start,new(a.Move,a.Join,1,1,10,"stable"),a.Join,Views(),path,
            StrategicRisk.Safe,true));
        Assert.True(Pair(book,3));
        Assert.Equal("b",Advice(book,3).Suggestion![0].Held[0]);
        Assert.True(book.Compare(PathTo(3),Views(),Arm(3,"b",StrategicRisk.Loss,8),
            Arm(3,"a",StrategicRisk.Safe,8)));
        Assert.Null(Advice(book,3).Suggestion);
        Assert.Equal(1,book.SkillCount);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void RejectsMismatchedInterventions(int fault)
    {
        var book=Journal();
        var a=Arm(3,"a",StrategicRisk.Loss);
        var b=Arm(3,"b",StrategicRisk.Safe);
        b=fault switch{
            0=>b with {Start=Start(5)},
            1=>b with {Suffix=Key(99)},
            2=>b with {End=b.End with {Fields=41}},
            3=>b with {Join=a.Join},
            _=>b with {Move=[new(["a"],4,0,0),new(["a"],6,0,0)]}
        };
        Assert.Throws<InvalidDataException>(()=>book.Compare(PathTo(3),Views(),a,b));
        Assert.Equal(0,book.ContrastCount);
    }

    [Fact]
    public void UnknownAndTiedResultsDoNotTeach()
    {
        var book=Journal();
        foreach(var risk in new[]{StrategicRisk.Safe,StrategicRisk.Unknown})
            Assert.False(book.Compare(PathTo(3),Views(),Arm(3,"a",risk),Arm(3,"b",StrategicRisk.Safe)));
        Assert.Equal(0,book.ContrastCount);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void OlderJournalLoadsAndPairedEvidenceSurvivesUpgrade(int version)
    {
        var book=Journal();
        var file=System.IO.Path.GetTempFileName();
        try
        {
            book.Save(file);
            var old=System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(file))!.AsObject();
            old.Remove("Routes");
            if(version==1) old.Remove("Pairs");
            old["Version"]=version;
            File.WriteAllText(file,old.ToJsonString());
            book.Load(file);
            Assert.True(Pair(book,3));
            book.Save(file);
            var copy=Journal();
            copy.Load(file);
            Assert.Equal(1,Advice(copy,3).ContrastSupport);
            Assert.False(Pair(copy,3));
        }
        finally { File.Delete(file); }
    }
}
