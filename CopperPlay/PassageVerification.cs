namespace CopperPlay.Survey;

// One initial frame followed by one frame per segment. Zone identifies a side
// of a boundary or a destination, never just a fresh camera registration.
public sealed record PassageFrame(string Picture, string? Zone, PixelPoint? Actor,
    bool Safe, bool Aligned, MechanismReading Reading);

public enum PassageAccess { Unknown, Stayed, AfterActivation, WithoutActivation }
public sealed record PassageResult(MechanismResponse Response, PassageAccess Access, string? Destination,
    int Fields, string? ArrivalPicture);

/// <summary>Contrast entry with and without activation, then independently test
/// player control in a stable destination. The last segment is a movement challenge.</summary>
public static class PassageVerification
{
    public static PassageResult? Test(int source, string origin, InputSegment[] inputs, int trigger,
        IReadOnlySet<string> controls, int fieldBudget, Func<int, InputSegment[], PassageFrame[]> simulate,
        int minimumMovement = 2, CancellationToken cancel = default)
    {
        if (source < 0 || string.IsNullOrWhiteSpace(origin) || minimumMovement < 1 ||
            !InputMacro.Valid(inputs, controls, InputMacro.MaxSegments, int.MaxValue) ||
            trigger < 0 || trigger > inputs.Length - 3 || Idle(inputs[trigger]) || Idle(inputs[^1]))
            throw new ArgumentException("Expected activation, observation and a movement challenge.");
        int cost = inputs.Sum(i => i.Fields);
        if (6 * cost > fieldBudget) return null;
        int spent = 0;
        static bool Idle(InputSegment part) => part is { Held.Length: 0, X: 0, Y: 0 };
        static InputSegment[] Omit(InputSegment[] plan, int index)
        {
            var copy = TransitionPlans.Copy(plan);
            copy[index] = new([], plan[index].Fields, 0, 0);
            return copy;
        }
        PassageFrame[] Run(InputSegment[] plan)
        {
            cancel.ThrowIfCancellationRequested();
            var copy = TransitionPlans.Copy(plan);
            var trace = simulate(source, copy);
            cancel.ThrowIfCancellationRequested();
            if (!TransitionPlans.Unchanged(plan, copy) || trace == null || trace.Length != plan.Length + 1 ||
                trace.Any(f => f?.Reading == null || string.IsNullOrWhiteSpace(f.Picture) ||
                    f.Zone != null && string.IsNullOrWhiteSpace(f.Zone)) || trace[0].Picture != origin)
                throw new InvalidDataException("Invalid passage trace or checkpoint.");
            spent += cost;
            return [..trace];
        }
        var plan = TransitionPlans.Copy(inputs);
        var omitted = Omit(plan, trigger);
        var active = Run(plan);
        var control = Run(omitted);
        if (!active.Take(trigger + 1).SequenceEqual(control.Take(trigger + 1)) ||
            !active.SequenceEqual(Run(plan)) || !control.SequenceEqual(Run(omitted)))
            throw new InvalidDataException("Divergent replay or shared prefix.");

        var tracker = new MechanismStateTracker();
        PassageResult Unclear()
        {
            var r = tracker.Response;
            if (r.State == MechanismState.Unresponsive) r = r with { State = MechanismState.Unknown };
            return new(r, PassageAccess.Unknown, null, spent, null);
        }
        var start = active[trigger];
        if (!start.Aligned || start.Zone == null ||
            active.Take(trigger + 1).Any(f => !f.Safe || f.Zone != start.Zone))
            return Unclear();
        // Exclude the movement challenge from mechanism learning.
        for (int i = trigger + 1; i < plan.Length; i++)
        {
            if (!active[i].Safe || !control[i].Safe ||
                active[i].Picture == control[i].Picture && active[i].Zone != control[i].Zone)
                return Unclear();
            tracker.Observe(active[i].Reading, control[i].Reading);
        }
        static string? Stable(PassageFrame[] trace) =>
            trace[^3].Zone == trace[^2].Zone ? trace[^2].Zone : null;
        string? a = Stable(active), b = Stable(control);
        if (a == null || b == null || active[^2].Actor == null || control[^2].Actor == null)
            return Unclear();
        if (a == start.Zone && b == start.Zone)
            return new(tracker.Response, PassageAccess.Stayed, null, spent, null);

        // Prefer a crossing that also works with the activation omitted.
        bool independent = b != start.Zone;
        var candidate = independent ? control : active;
        string destination = independent ? b : a;
        var response = tracker.Response with { State = MechanismState.Traversable };
        PassageResult Unverified() => new(response, PassageAccess.Unknown, null, spent, null);
        if (!candidate[^1].Safe || candidate[^1].Zone != destination ||
            candidate[^1].Actor is not {} moved || candidate[^2].Actor is not {} before)
            return Unverified();
        var passive = Omit(independent ? omitted : plan, plan.Length - 1);
        var idle = Run(passive);
        if (!idle.Take(plan.Length).SequenceEqual(candidate.Take(plan.Length)) ||
            !idle.SequenceEqual(Run(passive)))
            throw new InvalidDataException("Divergent movement comparison.");
        static long Distance(PixelPoint x, PixelPoint y) =>
            Math.Max(Math.Abs((long)x.X - y.X), Math.Abs((long)x.Y - y.Y));
        if (!idle[^1].Safe || idle[^1].Zone != destination || idle[^1].Actor is not {} still ||
            idle[^1].Picture == candidate[^1].Picture || Distance(moved, still) < minimumMovement ||
            Distance(moved, before) < minimumMovement)
            return Unverified();
        return new(response with { State = MechanismState.Verified },
            independent ? PassageAccess.WithoutActivation : PassageAccess.AfterActivation,
            destination, spent, candidate[^2].Picture);
    }
}
