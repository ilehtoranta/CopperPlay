namespace CopperPlay.Survey;

public enum MechanismState
{
    Unknown, Unresponsive, Responsive, Rejected, TemporarilyActivated, Activated, Traversable, Verified
}

[Flags]
public enum MechanismCue
{
    None = 0, Visual = 1, Sound = 2, Inventory = 4, Interface = 8, Movement = 16
}

// Compare only target-local, registered readings. Null means unobserved, not absent.
// Enabled and Rejected require independent evidence (e.g. a latch or a refusal message).
public sealed record MechanismReading(bool Reliable, bool? Enabled = null, bool Rejected = false,
    string? Visual = null, string? Sound = null, string? Inventory = null,
    string? Interface = null, string? Movement = null);

public sealed record MechanismResponse(MechanismState State, MechanismCue Cues, int? FirstResponse);

/// <summary>Track differential responses over time, including effects gone by the endpoint.</summary>
public sealed class MechanismStateTracker
{
    int observations, enabled;
    int? first;
    bool rejected, expired, comparable;
    MechanismCue cues;

    public void Observe(MechanismReading active, MechanismReading control)
    {
        int index = observations++;
        if (!active.Reliable || !control.Reliable)
        {
            enabled = 0;
            comparable = false;
            return;
        }
        bool comparableCue = false;
        void Compare(string? a, string? b, MechanismCue cue)
        {
            if (a == null || b == null) return;
            comparableCue = true;
            if (a != b) cues |= cue;
        }
        Compare(active.Visual, control.Visual, MechanismCue.Visual);
        Compare(active.Sound, control.Sound, MechanismCue.Sound);
        Compare(active.Inventory, control.Inventory, MechanismCue.Inventory);
        Compare(active.Interface, control.Interface, MechanismCue.Interface);
        Compare(active.Movement, control.Movement, MechanismCue.Movement);
        comparable = comparableCue || (active.Enabled.HasValue && control.Enabled.HasValue);
        rejected |= active.Rejected && !control.Rejected;
        if (active.Enabled == true && control.Enabled == false) enabled++;
        else
        {
            if (enabled > 0 && active.Enabled == false && control.Enabled == false) expired = true;
            enabled = 0;
        }
        if (cues != MechanismCue.None || rejected || enabled > 0) first ??= index;
    }

    public MechanismResponse Response => new(
        enabled >= 2 ? MechanismState.Activated :
        expired ? MechanismState.TemporarilyActivated :
        rejected ? MechanismState.Rejected :
        first.HasValue ? MechanismState.Responsive :
        comparable && observations >= 2 ? MechanismState.Unresponsive : MechanismState.Unknown,
        cues, first);
}
