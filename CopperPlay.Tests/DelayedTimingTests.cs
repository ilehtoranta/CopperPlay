namespace CopperPlay.Tests;

public sealed class DelayedTimingTests
{
    static readonly InputSegment First=new(["first"],18,0,0),Second=new(["second"],18,0,0);
    static readonly int[] Times=ObjectAttribution.ObservationFields(First.Fields);
    static InputSegment[] Change(int edge)=>[First with {Fields=edge},Second with {Fields=12-edge},new([],15,0,0)];
    static EncounterSample[] Trace(double value,int movement=0)=>Times.Select(t=>
        new EncounterSample([],[t==Times[0] ? 0d : movement],t<=24 ? .5 : value)).ToArray();

    static ContrastTransfer Study()
    {
        var history=Enumerable.Range(0,EncounterLandmarks.Window).Select(_=>new byte[EncounterLandmarks.Size]).ToArray();
        PlaceEffect place=new("section","source",history,.5,0,First,Second,.25,.25,.25);
        return new EncounterMemory().BeginContrastTransfer(place,Times,Trace(.625,1),Trace(.375,-1))!;
    }

    static TransitionPractice Run(ContrastTransfer study,int budget,Func<int,int,EncounterSample[]> measure,
        double earlier=.375,double later=.625,CancellationToken cancel=default)
    {
        var times=Times.TakeWhile(t=>t<=study.Confirmation).ToArray();
        EncounterSample[] Fresh(InputSegment[] plan,int[] deadlines)
        {
            int k=plan[0].Fields,shift=deadlines[^3]-study.Through;
            Assert.True(k==5 || k==7);
            Assert.InRange(shift,1,2);
            Assert.Equal(times.Select(t=>t<study.Through ? t : t+shift),deadlines);
            Assert.Equal(12,plan[0].Fields+plan[1].Fields);
            Assert.Empty(plan[2].Held);
            Assert.Equal(deadlines[^1],plan.Sum(s=>s.Fields));
            return measure(k,shift)[..deadlines.Length];
        }
        InputSegment[] target=[..Change(6),First with {Fields=4}];
        var result=study.PracticeAcrossHorizons(target,times[..^2],Trace(.5)[..(times.Length-2)],2,
            (plan,ts)=>Trace(plan[0].Fields==5 ? earlier : later)[..ts.Length],
            [Change(5),Change(7)],0,Fresh,budget,cancel)!;
        Assert.Equal(result.After,study.PredictLower(Change(6),Times,Trace(.5)));
        Assert.Equal(6,target[0].Fields);
        if(result.LaterHigher is bool laterPreferred)
        {
            Assert.NotNull(result.PreferredPlan);
            Assert.Equal(new[]{laterPreferred ? 7 : 5,laterPreferred ? 5 : 7,15,4},
                result.PreferredPlan.Select(p=>p.Fields));
            Assert.Empty(result.PreferredPlan[2].Held);
            Assert.NotSame(target[0].Held,result.PreferredPlan[0].Held);
        }
        else Assert.Null(result.PreferredPlan);
        return result;
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void SameClockComparisonSurvivesVisualMotionAndGaugeDrift(bool laterHigher)
    {
        var study=Study();
        var original=Run(study,0,(_,_)=>throw new InvalidOperationException());
        var result=Run(study,4,(k,shift)=>Trace(.1*shift+((k==7)==laterHigher ? .12 : 0)));
        Assert.Equal(4,result.ExtendedCount);
        Assert.Equal(laterHigher,result.LaterHigher);
        Assert.Equal(original.After,result.After);
        Assert.Null(result.Window);
        Assert.All(result.DelayedTiming,t=>Assert.Equal(6,t.Edge));
        Assert.All(result.Trials.Where(t=>t.ExtendedThrough!=null),t=>Assert.Null(t.Outcome.ActualLower));
        var repeat=Run(study,4,(_,_)=>throw new InvalidOperationException());
        Assert.Equal(result.DelayedTiming,repeat.DelayedTiming);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void FadingReversingOrMissingEvidenceCannotRecommendAnEdge(int mode)
    {
        var result=Run(Study(),4,(k,shift)=>
        {
            if(k==5) return Trace(.5);
            if(shift==1) return Trace(.75);
            return Trace(mode==0 ? .51 : mode==1 ? .25 : double.NaN);
        });
        Assert.Null(result.LaterHigher);
        Assert.Equal(mode==2 ? 1 : 2,result.DelayedTiming.Length);
    }

    [Fact]
    public void DoNotSpendOnAgreementOrStartAnUnaffordablePair()
    {
        EncounterSample[] None(int k,int shift)=>throw new InvalidOperationException();
        Assert.Empty(Run(Study(),6,None,.375,.375).DelayedTiming);
        var study=Study();
        Assert.Empty(Run(study,1,None).DelayedTiming);
        var first=Run(study,3,(k,_)=>Trace(k/10d));
        Assert.Single(first.DelayedTiming);
        Assert.Null(first.LaterHigher);
        var rest=Run(study,2,(k,shift)=>{Assert.Equal(2,shift);return Trace(k/10d);});
        Assert.Equal(2,rest.ExtendedCount);
        Assert.True(rest.LaterHigher);
    }
}
