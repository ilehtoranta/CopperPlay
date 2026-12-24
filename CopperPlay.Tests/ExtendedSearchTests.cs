namespace CopperPlay.Tests;

public sealed class ExtendedSearchTests
{
    static InputSegment[] Plan(int n=24)=>Enumerable.Range(0,n)
        .Select(i=>new InputSegment([i%2==0?"a":"b"],30,0,0)).ToArray();

    [Fact]
    public void DelayedShortcutSurvivesAnInitiallyWorseRoute()
    {
        var plan=Plan();
        int calls=0;
        var result=ExtendedSearch.Explore(plan,18,0,360,(p,t)=>
        {
            calls++;
            Assert.Equal(t[^1],p.Sum(a=>a.Fields));
            Assert.True(t.Zip(t.Skip(1)).All(x=>x.First<x.Second));
            Assert.Equal(plan.Skip(18),p[18..24]);
            Assert.All(p,s=>Assert.InRange(s.Fields,1,InputMacro.MaxDuration));
            bool detour=p[0].Held[0]=="b" && p[5].Held[0]=="a";
            // The detour initially moves away and only pays off late.
            return t.Select(time=>new PaceObservation([detour ? .8 : .1],[])
                {GoalDistance=detour ? time>930 ? 10 : 80 : 50}).ToArray();
        });
        Assert.InRange(calls,6,9);
        var winner=Assert.IsType<ExtendedTrial>(result.Winner);
        Assert.Equal(360,winner.ExtraFields);
        Assert.Equal(180,winner.ChangedFields);
        var parent=result.Trials[winner.Parent!.Value];
        Assert.False(parent.Accepted);
        Assert.Equal(parent.Plan,winner.Plan[..parent.Plan.Length]);
        Assert.Equal(40d,winner.Progress.DistanceGain);
    }

    [Fact]
    public void ExtraTimeAndNoveltyAloneCannotWin()
    {
        var result=ExtendedSearch.Explore(Plan(),24,1,355,(p,t)=>
            t.Select(time=>new PaceObservation([p[0].Held[0]=="a" ? .1 : .9],[])
                {GoalDistance=2000-time}).ToArray());
        Assert.Null(result.Winner);
        Assert.Contains(result.Trials,x=>x.Novelty>0);
        Assert.All(result.Trials,x=>Assert.False(x.Accepted));
    }

    [Fact]
    public void VisualAdvanceMustOccurBeyondTheRecording()
    {
        static byte[] Frame(int index)
        {
            var bytes=new byte[24*16*3];
            new Random(index).NextBytes(bytes);
            return bytes;
        }
        ExtendedResult Run(bool frozen)=>ExtendedSearch.Explore(Plan(),24,0,360,(p,t)=>
        {
            bool different=p[0].Held[0]=="b";
            return t.Select((time,i)=>new PaceObservation([.1],[])
                {View=Frame(frozen && time>720 ? 100 : Math.Min(t.Length-1,i+(different?1:0)))}).ToArray();
        });
        Assert.Null(Run(true).Winner);
        Assert.True(Run(false).Winner!.Progress.FrontierFields>720);
    }

    [Fact]
    public void RespectsSlotAndTimeBudgetsAndCancellation()
    {
        var plan=Plan(126);
        var result=ExtendedSearch.Explore(plan,126,0,500,(p,t)=>
        {
            Assert.True(p.Length<=PartialProgress.Samples);
            return t.Select(_=>new PaceObservation([0],[]){GoalDistance=5}).ToArray();
        });
        Assert.Equal(240,result.Trials.Max(t=>t.ExtraFields));
        Assert.Empty(ExtendedSearch.Explore(plan,126,0,120,(_,_)=>throw new Exception()).Trials);
        Assert.Throws<OperationCanceledException>(()=>ExtendedSearch.Explore(plan,126,0,240,
            (_,_)=>throw new Exception(),new CancellationToken(true)));
    }
}
