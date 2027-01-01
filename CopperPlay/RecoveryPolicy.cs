namespace CopperPlay;

public enum RecoveryFault
{
    Unknown, UnusableResponse, OutputLimit, Connection, RateLimit, ServiceUnavailable,
    Quota, Authentication, InvalidRequest, InvalidCheckpoint
}

public enum ChargeState { Unknown, NotCharged, Settled }
public enum RecoveryAction { Review, Stop, Retry, RetryConcise }

public sealed record RecoveryIncident(RecoveryFault Fault, ChargeState Charge, int Retries,
    bool CanAffordAttempt, bool Stopped = false, TimeSpan? RetryAfter = null);

public sealed record RecoveryDecision(RecoveryAction Action, TimeSpan Delay)
{
    public bool CanRetry => Action is RecoveryAction.Retry or RecoveryAction.RetryConcise;
}

/// <summary>Decides whether to repeat one operation. Hosts own accounting, waiting,
/// cancellation and dispatch. Count retries for the original operation, not per fault.</summary>
public sealed class RecoveryPolicy
{
    public int MaxRetries { get; }
    public TimeSpan InitialDelay { get; }
    public TimeSpan MaxDelay { get; }

    public RecoveryPolicy(int maxRetries = 2, TimeSpan? initialDelay = null, TimeSpan? maxDelay = null)
    {
        MaxRetries = maxRetries;
        InitialDelay = initialDelay ?? TimeSpan.FromSeconds(5);
        MaxDelay = maxDelay ?? TimeSpan.FromMinutes(5);
        if (maxRetries < 0 || InitialDelay <= TimeSpan.Zero || MaxDelay < InitialDelay)
            throw new ArgumentOutOfRangeException();
    }

    public RecoveryDecision Decide(RecoveryIncident incident)
    {
        if (incident.Retries < 0 || incident.RetryAfter < TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(incident));
        if (incident.Stopped || !incident.CanAffordAttempt)
            return new(RecoveryAction.Stop, TimeSpan.Zero);
        if (incident.Charge is not (ChargeState.NotCharged or ChargeState.Settled) ||
            incident.Retries >= MaxRetries || incident.RetryAfter > MaxDelay)
            return new(RecoveryAction.Review, TimeSpan.Zero);
        var action = incident.Fault switch
        {
            RecoveryFault.UnusableResponse or RecoveryFault.OutputLimit => RecoveryAction.RetryConcise,
            RecoveryFault.Connection or RecoveryFault.RateLimit or RecoveryFault.ServiceUnavailable
                => RecoveryAction.Retry,
            _ => RecoveryAction.Review
        };
        if (action == RecoveryAction.Review) return new(action, TimeSpan.Zero);
        long ticks = InitialDelay.Ticks;
        for (int i = 0; i < incident.Retries && ticks < MaxDelay.Ticks; i++)
            ticks = ticks > MaxDelay.Ticks / 2 ? MaxDelay.Ticks : ticks * 2;
        return new(action, TimeSpan.FromTicks(Math.Max(ticks, incident.RetryAfter?.Ticks ?? 0)));
    }
}
