namespace CopperPlay.Tests;

public sealed class AheadPlanningTests
{
    private static string Key(int n)=>GameMemoryScope.Fingerprint("ahead-test",BitConverter.GetBytes(n));
    private static PlanningBoundary At(int f,int state=0,long revision=1)=>new(Key(99),revision,f,Key(state));
    private static readonly HashSet<string> Controls=["right","jump"];
    private static InputSegment[] Macro(int n=10)=>[new(["right"],n,0,0)];
    private static Task<PredictedBoundary<int>?> Forecast(InputSegment[] p,CancellationToken c)=>
        Task.FromResult<PredictedBoundary<int>?>(new(Key(p.Sum(x=>x.Fields)),p.Sum(x=>x.Fields)));
    private static Task<InputSegment[]?> Next(int _ ,CancellationToken c)=>Task.FromResult<InputSegment[]?>([new(["jump"],3,0,0)]);

    [Fact]
    public async Task PlanningOverlapsLiveExecutionAndNeverChangesInputBeforeExactBoundary()
    {
        using var ahead=new AheadPlanning<int>();
        var entered=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        int live=0;
        var macro=Macro();
        Assert.True(ahead.TryStart(At(0),macro,Controls,100,Forecast,async (future,token)=>
        {
            Assert.Equal(10,future);
            entered.SetResult();
            await release.Task.WaitAsync(token);
            return await Next(future,token);
        }));
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.False(ahead.TryStart(At(0),macro,Controls,100,Forecast,Next));
        live+=5;
        Assert.Equal(AheadStatus.BeforeBoundary,ahead.Poll(At(live,live),Controls,95).Status);
        release.SetResult();
        await ahead.Completion.WaitAsync(TimeSpan.FromSeconds(5));
        // Planning has completed while the first macro is still executing.
        Assert.Equal(AheadStatus.BeforeBoundary,ahead.Poll(At(live,live),Controls,95).Status);
        live+=5;
        var ready=ahead.Poll(At(live,live),Controls,90);
        Assert.Equal(AheadStatus.Ready,ready.Status);
        Assert.Equal("jump",Assert.Single(Assert.Single(ready.Actions!).Held));
        Assert.Equal(AheadStatus.Idle,ahead.Poll(At(live,live),Controls,90).Status);
    }

    [Theory]
    [InlineData(10,11,1)]
    [InlineData(11,10,1)]
    [InlineData(10,10,2)]
    public async Task DivergenceLateOrNewRevisionCannotCommit(int field,int state,int revision)
    {
        using var ahead=new AheadPlanning<int>();
        Assert.True(ahead.TryStart(At(0),Macro(),Controls,100,Forecast,Next));
        await ahead.Completion;
        Assert.Equal(AheadStatus.Stale,ahead.Poll(At(field,state,revision),Controls,90).Status);
        Assert.Equal(AheadStatus.Idle,ahead.Poll(At(10,10),Controls,90).Status);
    }

    [Fact]
    public async Task LateUncooperativePlannerCannotOverlapAfterInvalidation()
    {
        using var ahead=new AheadPlanning<int>();
        var entered=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Assert.True(ahead.TryStart(At(0),Macro(),Controls,100,Forecast,async (future,token)=>
        {
            entered.SetResult();
            await release.Task;
            return await Next(future,token);
        }));
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(AheadStatus.Pending,ahead.Poll(At(10,10),Controls,90).Status);
        ahead.Invalidate();
        Assert.False(ahead.TryStart(At(10,10),Macro(),Controls,90,Forecast,Next));
        release.SetResult();
        await ahead.Completion.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(AheadStatus.Cancelled,ahead.Poll(At(10,10),Controls,90).Status);
        Assert.True(ahead.TryStart(At(10,10),Macro(),Controls,90,Forecast,Next));
        await ahead.Completion;
    }

    [Fact]
    public async Task InvalidPlanAndChangedControlBudgetAreRejected()
    {
        using var ahead=new AheadPlanning<int>();
        Assert.False(ahead.TryStart(At(0),Macro(),Controls,10,Forecast,Next));
        Assert.True(ahead.TryStart(At(0),Macro(),Controls,12,Forecast,Next));
        await ahead.Completion;
        Assert.Equal(AheadStatus.Invalid,ahead.Poll(At(10,10),Controls,2).Status);
        Assert.True(ahead.TryStart(At(0),Macro(),Controls,100,Forecast,Next));
        await ahead.Completion;
        Assert.Equal(AheadStatus.Invalid,ahead.Poll(At(10,10),new HashSet<string>(["right"]),90).Status);
    }

    [Fact]
    public async Task SpeculativeActionsAndMacroAreCopied()
    {
        using var ahead=new AheadPlanning<int>();
        var macro=Macro();
        var output=Macro(3);
        var gate=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Assert.True(ahead.TryStart(At(0),macro,Controls,100,async (p,t)=>
        {
            await gate.Task;
            Assert.Equal("right",p[0].Held[0]);
            return await Forecast(p,t);
        },(_,_)=>Task.FromResult<InputSegment[]?>(output)));
        macro[0].Held[0]="jump";
        gate.SetResult();
        await ahead.Completion;
        output[0].Held[0]="jump";
        Assert.Equal("right",ahead.Poll(At(10,10),Controls,90).Actions![0].Held[0]);
    }

    [Fact]
    public async Task FailedWorkerIsNotRetried()
    {
        using var ahead=new AheadPlanning<int>();
        int calls=0;
        Assert.True(ahead.TryStart(At(0),Macro(),Controls,100,Forecast,(_,_)=>
        {
            calls++;
            throw new InvalidOperationException();
        }));
        await ahead.Completion;
        Assert.Equal(AheadStatus.Failed,ahead.Poll(At(10,10),Controls,90).Status);
        Assert.Equal(1,calls);
    }

    [Fact]
    public async Task RepeatedHandoffsMatchBlockingReplayWithoutExtraFieldsOrReleases()
    {
        using var ahead=new AheadPlanning<Simulation>();
        var live=new Simulation(0,0,0);
        var reference=live;
        InputSegment[] current=[new(["right"],10,0,0)];
        for(int i=0;i<5;i++)
        {
            var snapshot=live;
            // Host takes the immutable snapshot on its own thread; worker
            // advances a private value instead of sharing the running game.
            PlanningBoundary Boundary(Simulation s)=>new(Key(99),1,s.Frame,s.Digest);
            Assert.True(ahead.TryStart(Boundary(live),current,Controls,100-live.Frame,
                (macro,_)=>Task.FromResult<PredictedBoundary<Simulation>?>(new(
                    snapshot.Apply(macro).Digest,snapshot.Apply(macro))),
                (future,_)=>Task.FromResult<InputSegment[]?>(Choose(future))));
            live=live.Apply(current);
            reference=reference.Apply(current);
            await ahead.Completion;
            var result=ahead.Poll(Boundary(live),Controls,100-live.Frame);
            Assert.Equal(AheadStatus.Ready,result.Status);
            var expected=Choose(reference);
            Assert.Equal(expected.Select(p=>p.Fields),result.Actions!.Select(p=>p.Fields));
            Assert.Equal(expected.SelectMany(p=>p.Held),result.Actions!.SelectMany(p=>p.Held));
            Assert.Equal(reference,live);
            current=result.Actions!;
        }
        Assert.Equal(30,live.Frame);
        // No release or input tick was inserted between macros.
        Assert.Equal(30,reference.Frame);
    }

    private static InputSegment[] Choose(Simulation s)=>s.Held==1
        ?[new(["right","jump"],5,0,0)]:[new(["right"],5,0,0)];
    private sealed record Simulation(int Frame,int Position,int Held)
    {
        public string Digest=>GameMemoryScope.Fingerprint("ahead-simulation",System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(
            new {Frame,Position,Held}));
        public Simulation Apply(InputSegment[] plan)
        {
            var s=this;
            foreach(var segment in plan)
            {
                int mask=(segment.Held.Contains("right")?1:0)|(segment.Held.Contains("jump")?2:0);
                for(int f=0;f<segment.Fields;f++)
                    s=new(s.Frame+1,s.Position+mask,mask);
            }
            return s;
        }
    }
}
