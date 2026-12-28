namespace CopperPlay.Tests;

public sealed partial class ResponseStateTests
{
    // Independent simulator. Both inputs have minimum exposure. The
    // second can accumulate fields across a gap or lose them on release.
    static TransitionPractice RunDurationStudy(ContrastTransfer study,bool reverse,bool continuous,
        int extra,Func<int,string, bool?,bool?>? change=null,CancellationToken cancel=default,int fault=0)
    {
        var first=reverse ? A : B;
        var second=reverse ? B : A;
        InputSegment[] Switch(int k)=>[first with {Fields=k},second with {Fields=24-k},Idle(3)];
        string Code(InputSegment[] plan,int end)=>string.Concat(plan.SelectMany(x=>
            Enumerable.Repeat(x.Held.Length==0 ? '-' : x.Held.SequenceEqual(first.Held) ? 'a' : 'b',x.Fields)).Take(end));
        var target=Switch(14);
        var blind=Trace(0,null);
        HashSet<string> sampled=[];
        EncounterSample[] Play(InputSegment[] plan,int[] times)
        {
            int end=times[^3];
            string code=Code(plan,end);
            Assert.InRange(end,24,26);
            Assert.Equal(times[^1],plan.Sum(x=>x.Fields));
            Assert.Equal(Marks.TakeWhile(t=>t<=study.Confirmation)
                .Select(t=>t<study.Through ? t : t+end-study.Through),times);
            Assert.False(code.StartsWith(Code(target,24),StringComparison.Ordinal));
            Assert.True(sampled.Add(code));
            int firstHeld=code.TakeWhile(c=>c=='a').Count();
            int follow=continuous ? code.Split('a','-').Max(r=>r.Length) : code.Count(c=>c=='b');
            bool response=firstHeld>=14 && (!code.Contains('b') || follow>=10);
            bool? lower=response ? reverse : !reverse;
            if(change!=null) lower=change(end,code,lower);
            if(end>study.Through && fault==1) times[0]=-1;
            if(end>study.Through && fault==2) plan[0].Held[0]="changed";
            return Trace(0,lower)[..times.Length];
        }
        var result=study.PracticeAcrossHorizons(target,Marks,blind,1,Play,[Switch(2)],3,Play,extra,cancel)!;
        Assert.InRange(result.ExtendedCount,0,extra);
        Assert.InRange(result.FreshCount-result.ExtendedCount,0,3);
        Assert.Equal(result.After,study.PredictLower(target,Marks,blind));
        Assert.All(result.Trials,t=>Assert.DoesNotContain("changed",t.Plan[0].Held));
        return result;
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void RewrittenExtensionIsUnknownAndCanBeRetried(int fault)
    {
        var study=Paired();
        var result=RunDurationStudy(study,false,true,6,fault:fault);
        Assert.Equal(1,result.ExtendedCount);
        Assert.Equal("unknown",result.Trials[^1].Outcome.Status);
        Assert.Null(result.Window);
        Assert.True(RunDurationStudy(study,false,true,6).Window?.FromExtendedPractice);
    }
    [Theory]
    [InlineData(true,true)]
    [InlineData(false,true)]
    [InlineData(true,false)]
    [InlineData(false,false)]
    public void LongerComparisonsDistinguishCumulativeAndUninterruptedHolds(bool reverse,bool continuous)
    {
        var study=Paired();
        var result=RunDurationStudy(study,reverse,continuous,6);
        Assert.Equal(6,result.ExtendedCount);
        Assert.Equal(reverse,result.After);
        Assert.True(result.Window is {FromExtendedPractice:true,FirstSupported:14,LastSupported:14});
        Assert.Equal(!continuous,result.Window?.InterruptionTolerated);
        var again=RunDurationStudy(study,reverse,continuous,6);
        Assert.Empty(again.Trials);
        Assert.Equal(result.Window,again.Window);
        InputSegment[] target=[(reverse ? A : B) with {Fields=14},(reverse ? B : A) with {Fields=10},Idle(3)];
        var actual=study.Observe(target,Marks,Trace(0,reverse));
        Assert.Equal("measured",actual.Status);
        Assert.Equal(reverse,actual.PredictedLower);
    }

    [Fact]
    public void IncompleteDurationEvidenceCanResumeWithoutRepeatingMeasuredTrials()
    {
        var study=Paired();
        var fixedOnly=RunDurationStudy(study,false,true,0);
        Assert.True(fixedOnly.After);
        Assert.Equal(0,fixedOnly.ExtendedCount);
        var partial=RunDurationStudy(study,false,true,3);
        Assert.Equal(3,partial.ExtendedCount);
        Assert.Null(partial.Window);
        Assert.True(partial.After);
        var supported=RunDurationStudy(study,false,true,1);
        Assert.Equal(1,supported.ExtendedCount);
        Assert.False(supported.After);
        Assert.Null(supported.Window?.InterruptionTolerated);
        var confirmed=RunDurationStudy(study,false,true,2);
        Assert.Equal(2,confirmed.ExtendedCount);
        Assert.False(confirmed.Window?.InterruptionTolerated);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    public void ContradictoryOrUnreadableDurationTrialsCannotEstablishOverlap(int at)
    {
        int count=0;
        var result=RunDurationStudy(Paired(),false,true,6,(end,code,y)=>
            end==24 || ++count!=at ? y : at==3 ? null : !y);
        Assert.Equal(at,result.ExtendedCount);
        Assert.True(result.After);
        Assert.Null(result.Window);
    }

    [Fact]
    public void CancellationBeforeRecordingALongerTrialLeavesThePreviousForecastIntact()
    {
        var study=Paired();
        using var cancel=new CancellationTokenSource();
        Assert.Throws<OperationCanceledException>(()=>RunDurationStudy(study,false,true,6,(end,code,y)=>
        {
            if(end>24) cancel.Cancel();
            return y;
        },cancel.Token));
        Assert.Equal(6,RunDurationStudy(study,false,true,6).ExtendedCount);
    }
}
