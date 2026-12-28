namespace CopperPlay.Tests;

public class AdaptiveDangerTests
{
    static string Id(int i)=>i.ToString("X64");
    static readonly PracticePoint Origin=new(Id(1),0,0,null);
    static PlanningBoundary At(PracticePoint p)=>new(Id(0),1,p.Field,p.Anchor);
    static PracticePoint[] Path(int n)=>[Origin,new(Id(n),10,1,null),new(Id(n+1),20,2,null),
        new(Id(n+2),30,0,null),new(Id(n+3),326,0,null)];
    static PracticeJournal Journal()=>new(Id(0),Id(3),Origin,20,10,new HashSet<string>{"a","b","c"});

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void WarningExtendsBeyondScheduleAndRejectsLateRisk(int fault)
    {
        var book=Journal();
        foreach(int n in new[]{10,20})
        {
            var p=Path(n);
            Assert.True(book.Observe(At(p[2]),new([new(["a"],10,0,0)],At(p[3]),1,1,10,"stable"),
                At(p[3]),[],p,StrategicRisk.Loss,false));
        }
        var path=Path(30)[..3];
        int spent=0;
        var result=book.PlanAdaptive(At(path[^1]),path,[],[["a"],["b"]],[10,10],2,612,1,0,(b,m)=>{
            int length=m.Sum(x=>x.Fields);
            spent+=length;
            bool high=b.Fields==20?m.Any(x=>x.Held.Length>0):b.State==Id(90);
            var end=b with {Fields=b.Fields+length,State=Id(high?90:91)};
            bool late=high && end.Fields==326;
            return new(b,end,late && fault!=2 ? (fault==0?StrategicRisk.Loss:StrategicRisk.Unknown):StrategicRisk.Safe,
                0,true){Progress=late && fault==2?null:high?100:1};
        });
        Assert.Equal(296,result.Advice.DangerLead);
        Assert.Equal(Id(91),result.Plan!.Expected.State);
        Assert.Equal(296,result.Plan.Progress!.ReleaseFields);
        Assert.Equal(612,spent);
        Assert.Equal(spent,result.Plan.SimulatedFields);
        Assert.Null(book.PlanAdaptive(At(path[^1]),path,[],[["a"]],[10],2,305,1,0,
            (_,_)=>throw new Exception()).Plan);
    }

    [Fact]
    public void EscapeMustEarnItsOwnSafetyCheck()
    {
        int count=0;
        var result=Journal().PlanAdaptive(At(Origin),[Origin],[],[["a"],["b"],["c"]],
            [10,10],2,60,1,0,(b,m)=>{
                count++;
                return new(b,b with {Fields=b.Fields+10,State=Id(100+count)},
                    count<=2?StrategicRisk.Loss:StrategicRisk.Safe,0,true){Progress=2};
            });
        Assert.Equal("escape",result.Plan!.Stop);
        Assert.NotEmpty(result.Plan.First[0].Held);
        Assert.Equal(60,result.Plan.SimulatedFields);
        Assert.Equal(6,count);
    }
}
