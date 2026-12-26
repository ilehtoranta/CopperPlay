namespace CopperPlay;

/// <summary>Exact host identity at a decision boundary, not a screenshot hash.
/// Revision changes on reset, rollback, intervention, or goal/control change.
/// Scope identifies the game edition and configuration; State identifies all
/// emulator state relevant to the next actions, including input and timing.</summary>
public sealed record PlanningBoundary(string Scope,long Revision,int Fields,string State)
{
    internal bool Valid()=>GameMemoryScope.Valid(Scope)&&Revision>=0&&Fields>=0&&GameMemoryScope.Valid(State);
}

public sealed record PredictedBoundary<T>(string State,T Context);
public enum AheadStatus { Idle, BeforeBoundary, Pending, Ready, Stale, Invalid, Failed, Cancelled, Unavailable }
public sealed record AheadResult(AheadStatus Status,InputSegment[]? Actions=null);

/// <summary>One speculative planning job per game session. Call the public
/// methods serially from the host's decision loop. Worker callbacks must use
/// private snapshots and must not mutate the authoritative game or memory.
/// This class never executes input, spends money, or retries a request.</summary>
public sealed class AheadPlanning<T> : IDisposable
{
    private sealed record WorkResult(AheadStatus Status,string? State=null,InputSegment[]? Actions=null);
    private sealed record Work(PlanningBoundary Start,int End,CancellationTokenSource Stop,Task<WorkResult> Task);
    private Work? work;
    private bool disposed;

    public Task Completion=>work?.Task??Task.CompletedTask;
    private static InputSegment[] Copy(InputSegment[] plan)=>plan.Select(p=>p with {Held=p.Held.ToArray()}).ToArray();

    /// <summary>Start predicting the end of the already committed macro and
    /// planning from that predicted observation while the host executes it.
    /// Capture the independent simulator snapshot BEFORE invoking this method.
    /// The caller owns model reservations, settlement, and payload privacy.</summary>
    public bool TryStart(PlanningBoundary current,InputSegment[] executing,IReadOnlySet<string> controls,
        int remainingFields,Func<InputSegment[],CancellationToken,Task<PredictedBoundary<T>?>> predict,
        Func<T,CancellationToken,Task<InputSegment[]?>> plan,CancellationToken cancel=default)
    {
        ObjectDisposedException.ThrowIf(disposed,this);
        ArgumentNullException.ThrowIfNull(predict);
        ArgumentNullException.ThrowIfNull(plan);
        if(work is {} prior)
        {
            // A cancelled, slow provider must finish before another starts.
            if(!prior.Stop.IsCancellationRequested||!prior.Task.IsCompleted)return false;
            Clear();
        }
        if(current==null||!current.Valid()||controls==null||remainingFields<1||
            !InputMacro.Valid(executing,controls,InputMacro.MaxSegments,remainingFields))
            throw new InvalidDataException("Invalid ahead-planning origin or macro.");
        int length=executing.Sum(p=>p.Fields);
        if(length==remainingFields)return false;
        int end=checked(current.Fields+length);
        var macro=Copy(executing);
        var allowed=new HashSet<string>(controls,StringComparer.Ordinal);
        var stop=CancellationTokenSource.CreateLinkedTokenSource(cancel);
        var token=stop.Token;
        var task=Task.Run(async ()=>
        {
            try
            {
                token.ThrowIfCancellationRequested();
                var future=await predict(macro,token).ConfigureAwait(false);
                token.ThrowIfCancellationRequested();
                if(future==null)return new WorkResult(AheadStatus.Unavailable);
                if(!GameMemoryScope.Valid(future.State))return new WorkResult(AheadStatus.Invalid);
                var actions=await plan(future.Context,token).ConfigureAwait(false);
                token.ThrowIfCancellationRequested();
                if(actions==null)return new WorkResult(AheadStatus.Unavailable);
                if(!InputMacro.Valid(actions,allowed,InputMacro.MaxSegments,remainingFields-length))
                    return new WorkResult(AheadStatus.Invalid);
                return new WorkResult(AheadStatus.Ready,future.State,Copy(actions));
            }
            catch(OperationCanceledException) when(token.IsCancellationRequested)
            { return new WorkResult(AheadStatus.Cancelled); }
            catch(Exception)
            { return new WorkResult(AheadStatus.Failed); }
        });
        work=new(current,end,stop,task);
        return true;
    }

    /// <summary>Only the exact predicted endpoint may consume the result, once.
    /// A slow result can be awaited at that boundary, or invalidated before
    /// fallback. A result cannot affect any earlier or later field.</summary>
    public AheadResult Poll(PlanningBoundary actual,IReadOnlySet<string> controls,int remainingFields)
    {
        ObjectDisposedException.ThrowIf(disposed,this);
        if(work is not {} job)return new(AheadStatus.Idle);
        if(actual==null||!actual.Valid()||actual.Scope!=job.Start.Scope||
            actual.Revision!=job.Start.Revision||actual.Fields<job.Start.Fields||actual.Fields>job.End||
            actual.Fields==job.Start.Fields&&actual.State!=job.Start.State)
        {
            Invalidate();
            return new(AheadStatus.Stale);
        }
        if(job.Stop.IsCancellationRequested)
        {
            if(job.Task.IsCompleted)Clear();
            return new(AheadStatus.Cancelled);
        }
        if(actual.Fields<job.End)return new(AheadStatus.BeforeBoundary);
        if(!job.Task.IsCompleted)return new(AheadStatus.Pending);
        var result=job.Task.GetAwaiter().GetResult();
        Clear();
        if(result.Status!=AheadStatus.Ready)return new(result.Status);
        if(actual.State!=result.State)return new(AheadStatus.Stale);
        if(controls==null||!InputMacro.Valid(result.Actions,controls,InputMacro.MaxSegments,remainingFields))
            return new(AheadStatus.Invalid);
        return new(AheadStatus.Ready,Copy(result.Actions!));
    }

    public void Invalidate()
    {
        if(work is not {} job)return;
        job.Stop.Cancel();
        if(job.Task.IsCompleted)Clear();
    }

    private void Clear()
    {
        work!.Stop.Dispose();
        work=null;
    }

    public void Dispose()
    {
        if(disposed)return;
        disposed=true;
        if(work is not {} job)return;
        work=null;
        job.Stop.Cancel();
        // An uncooperative provider may still return (and settle its own
        // usage). Observe its completion before releasing cancellation state.
        _=job.Task.ContinueWith(_=>job.Stop.Dispose(),CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously,TaskScheduler.Default);
    }
}
