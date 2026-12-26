namespace CopperPlay;

/// <summary>
/// A target and an actuator delay in host units. Momentum is the predicted
/// displacement per field if steering were released now, not a velocity
/// estimated from two pictures that may include camera or road motion.
/// </summary>
public readonly record struct PursuitTarget(int Position, int LookAheadFields, int Tolerance)
{
    /// <returns>−1, 0 or +1. Zero releases the directional control.</returns>
    public int Steer(int position, double momentum)
    {
        if (LookAheadFields < 0 || Tolerance < 0)
            throw new InvalidOperationException("Invalid pursuit target.");
        if (!double.IsFinite(momentum)) throw new ArgumentOutOfRangeException(nameof(momentum));

        double error = (long)Position - position - momentum * LookAheadFields;
        return error > Tolerance ? 1 : error < -Tolerance ? -1 : 0;
    }
}

/// <summary>
/// Hold a single step request through input latency, then release on
/// feedback. Releasing between requests allows edge-triggered controls.
/// Call once per field. Fork at the same instant as the simulator.
/// </summary>
public sealed class StepController
{
    private readonly int maxHold, release;
    private int pending, from, held, remaining;

    public StepController(int maxHoldFields, int releaseFields)
    {
        if (maxHoldFields < 1) throw new ArgumentOutOfRangeException(nameof(maxHoldFields));
        if (releaseFields < 1) throw new ArgumentOutOfRangeException(nameof(releaseFields));
        maxHold = maxHoldFields;
        release = releaseFields;
    }

    /// <summary>Copy any pending request, remaining hold and release delay for an independent trial.</summary>
    public StepController Fork() => (StepController)MemberwiseClone();

    /// <summary>
    /// Request is −1, 0 or +1. A pending request stays latched even if
    /// the demand changes. A level change in either direction acknowledges
    /// the request. An unacknowledged hold times out and releases too.
    /// </summary>
    public int Next(int level, int request)
    {
        if (request is < -1 or > 1) throw new ArgumentOutOfRangeException(nameof(request));
        if (pending != 0 && (level != from || held == maxHold))
        {
            pending = 0;
            held = 0;
            remaining = release;
        }
        if (remaining > 0)
        {
            remaining--;
            return 0;
        }
        if (pending == 0)
        {
            if (request == 0) return 0;
            from = level;
            pending = request;
        }
        held++;
        return pending;
    }
}
