namespace CopperPlay.Tests;

public sealed class AdaptiveContinuationTests
{
    static string Key(int id)=>GameMemoryScope.Fingerprint("horizon",BitConverter.GetBytes(id));
    static readonly PlanningBoundary Start=new(Key(0),3,200,Key(1));
    static HorizonPlan? Search(Func<PlanningBoundary,InputSegment[],HorizonSample> sample,
        int budget=100,CancellationToken cancel=default)=>
        AdaptiveContinuation.Plan(Start,new HashSet<string>{"a","b"},[["a"],["b"]],
            [10,8,6],2,budget,2,0,sample,cancel:cancel);

    static HorizonSample Result(PlanningBoundary p,InputSegment[] plan,int id,int value,
        bool stable=true,StrategicRisk risk=StrategicRisk.Safe)=>
        new(p,p with {Fields=p.Fields+plan.Sum(x=>x.Fields),State=Key(id)},risk,value,stable);

    [Fact]
    public void StableLeadSavesWork()
    {
        int n=0;
        var pick=Search((p,a)=>Result(p,a,++n,5*n))!;
        Assert.Equal("stable",pick.Stop);
        Assert.Equal(20,pick.SimulatedFields);
        Assert.Equal(2,n);
        Assert.Equal(1,pick.Depth);
    }

    [Theory]
    [InlineData(true,1)]
    [InlineData(false,20)]
    public void UncertaintyExtendsBothBranchesAndDelayedLossChangesTheDecision(bool stable,int lead)
    {
        int n=0;
        var suffixes=new List<InputSegment[]>();
        var pick=Search((p,a)=>{
            n++;
            if(n<=2)return Result(p,a,n+2,n==1?lead:0,stable);
            suffixes.Add(a);
            return Result(p,a,n+2,50,true,p.State==Key(3)?StrategicRisk.Loss:StrategicRisk.Safe);
        })!;
        Assert.Equal(0d,MacroDiversity.Distance(suffixes[0],suffixes[1]));
        Assert.Equal(2,pick.Depth);
        Assert.Equal(36,pick.SimulatedFields);
        Assert.Equal(Key(4),pick.Expected.State);
        Assert.Equal(210,pick.Expected.Fields);
        Assert.Equal(10,pick.First.Sum(x=>x.Fields));
    }

    [Theory]
    [InlineData(35,1,20,"budget")]
    [InlineData(36,2,36,"budget")]
    [InlineData(48,3,48,"limit")]
    public void EqualBudgetsNeverComparePartialWaves(int budget,int depth,int spent,string stop)
    {
        var pick=Search((p,a)=>Result(p,a,5,0),budget)!;
        Assert.Equal(depth,pick.Depth);
        Assert.Equal(spent,pick.SimulatedFields);
        Assert.Equal(stop,pick.Stop);
    }

    [Fact]
    public void NoGuessOnInsufficientEvidence()
    {
        Assert.Null(Search((_,_)=>throw new Exception(),19));
        Assert.Null(Search((p,a)=>Result(p,a,2,99,true,StrategicRisk.Unknown)));
        Assert.Null(Search((p,a)=>Result(p,a,2,99,false,p==Start?StrategicRisk.Safe:StrategicRisk.Loss)));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void RejectsMismatchedProbes(int fault)
    {
        Assert.Throws<InvalidDataException>(()=>Search((p,a)=>{
            var r=Result(p,a,3,0);
            if(fault==0)a[0]=a[0] with {Fields=9};
            return fault switch{
                1=>r with {Start=p with {State=Key(7)}},
                2=>r with {End=r.End with {Revision=0}},
                3=>r with {End=r.End with {Fields=p.Fields}},
                4=>r with {Value=double.NaN},
                _=>r
            };
        }));
    }

    [Fact]
    public void CancellationBeforeSelectionIsHonoured()
    {
        using var cts=new CancellationTokenSource();
        Assert.Throws<OperationCanceledException>(()=>Search((p,a)=>{
            cts.Cancel();
            return Result(p,a,2,2);
        },cancel:cts.Token));
    }
}
