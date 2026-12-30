namespace CopperPlay.Survey;

public sealed record InteractionSequence(DependencyOption Option, InputSegment[] Inputs, int Trigger)
{
    // Omit the diagnostic movement. Replay the cheaper variant when the control crossed.
    public InputSegment[] Route(PassageAccess access)
    {
        var route = TransitionPlans.Copy(Inputs[..^1]);
        if (access == PassageAccess.WithoutActivation) route[Trigger] = new([], route[Trigger].Fields, 0, 0);
        return route;
    }
}

public sealed record SequenceTrial(InteractionSequence Sequence, string Origin, PassageResult Result);
public sealed record SequenceArchive(int Version, string Scope, SequenceTrial[] Trials);

/// <summary>Bounded search over approach, activation and follow-through. The host
/// supplies legal input fragments and independently observed checkpoint contexts.</summary>
public sealed class InteractionSequenceSearch
{
    readonly HashSet<string> controls;
    readonly List<SequenceTrial> history = [];
    public string Scope { get; }
    public long Fields { get; private set; }
    public IEnumerable<SequenceTrial> Trials => history.Select(Copy);

    public InteractionSequenceSearch(string scope, IEnumerable<string> controls)
    {
        this.controls = new(controls, StringComparer.Ordinal);
        if (!GameMemoryScope.Valid(scope) || this.controls.Any(string.IsNullOrWhiteSpace))
            throw new ArgumentException("Expected a scope and legal controls.");
        Scope = scope;
    }

    public static IEnumerable<InteractionSequence> Expand(DependencyOption option,
        InputSegment[][] approaches, InputSegment[] activations, InputSegment[][] entries, InputSegment challenge)
    {
        foreach (var approach in approaches)
        foreach (var entry in entries)
        foreach (var activation in activations)
            yield return new(option, TransitionPlans.Copy([..approach, activation, ..entry, challenge]), approach.Length);
    }

    static InteractionSequence Copy(InteractionSequence s) => new(s.Option with
        { Facts = s.Option.Facts.Order(StringComparer.Ordinal).ToArray() }, TransitionPlans.Copy(s.Inputs), s.Trigger);
    static SequenceTrial Copy(SequenceTrial trial) => trial with { Sequence = Copy(trial.Sequence) };
    static bool SameContext(DependencyOption a, DependencyOption b) =>
        a.Family == b.Family && a.Site == b.Site && a.Action == b.Action && a.Facts.SequenceEqual(b.Facts);
    static bool SamePlan(InteractionSequence a, InteractionSequence b) =>
        a.Trigger == b.Trigger && TransitionPlans.Unchanged(a.Inputs, b.Inputs);

    void Validate(InteractionSequence s)
    {
        var o = s.Option;
        if (o.Source < 0 || string.IsNullOrWhiteSpace(o.Site) || string.IsNullOrWhiteSpace(o.Family) ||
            string.IsNullOrWhiteSpace(o.Action) || o.Facts.Any(string.IsNullOrWhiteSpace) ||
            o.Facts.Distinct().Count() != o.Facts.Length ||
            !InputMacro.Valid(s.Inputs, controls, InputMacro.MaxSegments, int.MaxValue) ||
            s.Trigger < 0 || s.Trigger > s.Inputs.Length - 3 ||
            s.Inputs[s.Trigger] is { Held.Length: 0, X: 0, Y: 0 } ||
            s.Inputs[^1] is { Held.Length: 0, X: 0, Y: 0 })
            throw new ArgumentException("Invalid interaction sequence.");
    }

    // Transfer useful timings, never the conclusion that another site is open.
    int? Score(InteractionSequence s)
    {
        int local = 0, timing = 0, action = 0, approach = 0, bonus = 0;
        foreach (var t in history)
        {
            var old = t.Sequence;
            if (old.Option.Family != s.Option.Family || old.Option.Action != s.Option.Action) continue;
            bool same = SameContext(old.Option, s.Option);
            bool solved = t.Result.Response.State == MechanismState.Verified;
            if (same && solved) return null;
            bool exact = SamePlan(old, s);
            if (same && exact && (old.Option.Source == s.Option.Source || t.Result.Access == PassageAccess.Stayed))
                return null;
            bool similar = TransitionPlans.Unchanged(old.Inputs[old.Trigger..], s.Inputs[s.Trigger..]);
            if (solved && similar) bonus = Math.Max(bonus, 24);
            if (!same) continue;
            local++;
            if (similar) timing++;
            if (old.Inputs[old.Trigger].Held.SequenceEqual(s.Inputs[s.Trigger].Held)) action++;
            if (TransitionPlans.Unchanged(old.Inputs[..old.Trigger], s.Inputs[..s.Trigger])) approach++;
            if (similar && t.Result.Response.State is MechanismState.Responsive or
                MechanismState.Activated or MechanismState.TemporarilyActivated or MechanismState.Traversable)
                bonus = Math.Max(bonus, 8);
        }
        return bonus - local - 2 * timing - action - 2 * approach;
    }

    public InteractionSequence? Next(IEnumerable<InteractionSequence> menu, int fieldBudget, int candidateLimit = 256)
    {
        if (fieldBudget < 0 || candidateLimit < 1) throw new ArgumentOutOfRangeException();
        int best = int.MinValue;
        InteractionSequence? chosen = null;
        foreach (var candidate in menu.Take(candidateLimit))
        {
            Validate(candidate);
            if (candidate.Inputs.Sum(i => i.Fields) * 6 > fieldBudget) continue;
            var s = Copy(candidate);
            if (Score(s) is not int score || score <= best) continue;
            chosen = s;
            best = score;
        }
        return chosen;
    }

    public SequenceTrial? Probe(InteractionSequence sequence, string origin, int fieldBudget,
        Func<int, InputSegment[], PassageFrame[]> simulate, int minimumMovement = 2,
        CancellationToken cancel = default)
    {
        Validate(sequence);
        var s = Copy(sequence);
        if (Score(s) == null) return null;
        var result = PassageVerification.Test(s.Option.Source, origin, s.Inputs, s.Trigger, controls,
            fieldBudget, simulate, minimumMovement, cancel);
        if (result == null) return null;
        var trial = new SequenceTrial(s, origin, result);
        history.Add(trial);
        Fields += result.Fields;
        return Copy(trial);
    }

    public SequenceArchive Save() => new(1, Scope, Trials.ToArray());
    public static InteractionSequenceSearch Restore(string scope, IEnumerable<string> controls, SequenceArchive archive)
    {
        var search = new InteractionSequenceSearch(scope, controls);
        if (archive.Version != 1 || archive.Scope != scope) throw new InvalidDataException("Mismatched search.");
        foreach (var t in archive.Trials)
        {
            search.Validate(t.Sequence);
            var r = t.Result;
            int cost = t.Sequence.Inputs.Sum(i => i.Fields);
            bool verified = r.Access is PassageAccess.AfterActivation or PassageAccess.WithoutActivation;
            if (string.IsNullOrWhiteSpace(t.Origin) || !Enum.IsDefined(r.Access) || !Enum.IsDefined(r.Response.State) ||
                (r.Fields != 4 * cost && r.Fields != 6 * cost) || verified && r.Fields != 6 * cost ||
                verified != (r.Response.State == MechanismState.Verified) ||
                verified != !string.IsNullOrWhiteSpace(r.Destination) ||
                verified != !string.IsNullOrWhiteSpace(r.ArrivalPicture))
                throw new InvalidDataException("Inconsistent sequence evidence.");
            search.history.Add(Copy(t));
            search.Fields += r.Fields;
        }
        return search;
    }
}
