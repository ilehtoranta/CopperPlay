namespace CopperPlay.Survey;

public enum DefenseKind { Evade, Counter }
public enum ThreatStatus { Unknown, Present, Clear, Disabled }
public enum DefenseOutcome { Inconclusive, Damaged, Displaced, ResourceLoss, NoBenefit, Avoided, Neutralized }

// Ready means the actor can operate the intended mechanism. Disabled requires
// positive evidence. An absent sprite in a visible region is at most Clear.
// Resources identifies all protected items, excluding any declared expenditure.
public sealed record ThreatFrame(string Picture, ThreatStatus Threat, int? Vitality, bool Safe,
    bool Ready, string? Resources);

// The control replaces only [First, First + Count) with equal-duration waits.
// Window is the first segment whose endpoint must be ready for interaction.
public sealed record DefensePlan(DependencyOption Option, DefenseKind Kind, InputSegment[] Inputs,
    int First, int Count, int Window, int Cost = 0);

public sealed record DefenseTrial(DefensePlan Plan, string Origin, DefenseOutcome Outcome,
    int Fields, string Endpoint, int? ControlLoss)
{
    public bool Protected => Outcome is DefenseOutcome.Avoided or DefenseOutcome.Neutralized;
}

public sealed record DefenseArchive(int Version, string Scope, DefenseTrial[] Trials);

/// <summary>Learn safe approaches to guarded interactions through matched replay.
/// The host supplies threat identity, legal tactics, visibility and resource evidence.</summary>
public sealed class ThreatResponseSearch
{
    readonly HashSet<string> controls;
    readonly List<DefenseTrial> history = [];
    public string Scope { get; }
    public long Fields { get; private set; }
    public IEnumerable<DefenseTrial> Trials => history.Select(Copy);

    public ThreatResponseSearch(string scope, IEnumerable<string> controls)
    {
        this.controls = new(controls, StringComparer.Ordinal);
        if (!GameMemoryScope.Valid(scope) || this.controls.Any(string.IsNullOrWhiteSpace))
            throw new ArgumentException("Expected a scope and legal controls.");
        Scope = scope;
    }

    static DefensePlan Copy(DefensePlan p) => p with
    {
        Inputs = TransitionPlans.Copy(p.Inputs),
        Option = p.Option with { Facts = p.Option.Facts.Order(StringComparer.Ordinal).ToArray() }
    };
    static DefenseTrial Copy(DefenseTrial t) => t with { Plan = Copy(t.Plan) };

    void Validate(DefensePlan p)
    {
        var o = p.Option;
        if (o.Source < 0 || string.IsNullOrWhiteSpace(o.Site) || string.IsNullOrWhiteSpace(o.Family) ||
            string.IsNullOrWhiteSpace(o.Action) || o.Facts.Any(string.IsNullOrWhiteSpace) ||
            o.Facts.Distinct().Count() != o.Facts.Length || p.Cost < 0 || !Enum.IsDefined(p.Kind) ||
            !InputMacro.Valid(p.Inputs, controls, InputMacro.MaxSegments, int.MaxValue) ||
            p.First < 0 || p.Count < 1 || p.Window > p.Inputs.Length - 2 || p.Window < 1 ||
            p.First > p.Window || p.Count > p.Window - p.First ||
            p.Inputs.Skip(p.First).Take(p.Count).All(i => i is { Held.Length: 0, X: 0, Y: 0 }))
            throw new ArgumentException("Expected a defense followed by at least two readiness observations.");
    }

    static bool Same(DefensePlan a, DefensePlan b) =>
        a.Option.Source == b.Option.Source && a.Option.Site == b.Option.Site &&
        a.Option.Family == b.Option.Family && a.Option.Facts.SequenceEqual(b.Option.Facts) &&
        a.First == b.First && a.Count == b.Count && a.Window == b.Window &&
        TransitionPlans.Unchanged(a.Inputs, b.Inputs);

    int? Rank(DefensePlan p)
    {
        int failures = 0, priority = 0;
        foreach (var t in history)
        {
            var old = t.Plan;
            if (Same(old, p)) return null;
            if (old.Option.Family != p.Option.Family || old.Kind != p.Kind ||
                old.Option.Action != p.Option.Action) continue;
            if (t.Protected)
            {
                bool sameTiming = TransitionPlans.Unchanged(old.Inputs[old.First..old.Window],
                    p.Inputs[p.First..p.Window]);
                priority = Math.Max(priority, sameTiming ? 8 : 3);
            }
            else if (old.Option.Site == p.Option.Site && old.Option.Facts.SequenceEqual(p.Option.Facts))
                failures++;
        }
        return priority - failures;
    }

    // Prefer preserving resources. A successful timing elsewhere only changes priority.
    public DefensePlan? Next(IEnumerable<DefensePlan> menu, int fieldBudget, int maxCost = 0,
        int candidateLimit = 256)
    {
        if (fieldBudget < 0 || maxCost < 0 || candidateLimit < 1) throw new ArgumentOutOfRangeException();
        DefensePlan? best = null;
        int score = int.MinValue;
        foreach (var item in menu.Take(candidateLimit))
        {
            Validate(item);
            if (item.Cost > maxCost || item.Inputs.Sum(i => i.Fields) * 4 > fieldBudget) continue;
            var p = Copy(item);
            if (Rank(p) is not int rank || best != null &&
                (best.Cost < p.Cost || best.Cost == p.Cost && rank <= score)) continue;
            best = p;
            score = rank;
        }
        return best;
    }

    public DefenseTrial? Probe(DefensePlan candidate, string origin, int fieldBudget,
        Func<int, InputSegment[], ThreatFrame[]> simulate, int maxCost = 0, CancellationToken cancel = default)
    {
        if (string.IsNullOrWhiteSpace(origin)) throw new ArgumentException(nameof(origin));
        var p = Next([candidate], fieldBudget, maxCost);
        if (p == null) return null;
        var control = TransitionPlans.Copy(p.Inputs);
        for (int i = p.First; i < p.First + p.Count; i++)
            control[i] = new([], control[i].Fields, 0, 0);
        ThreatFrame[] Run(InputSegment[] plan)
        {
            cancel.ThrowIfCancellationRequested();
            var copy = TransitionPlans.Copy(plan);
            var frames = simulate(p.Option.Source, copy);
            cancel.ThrowIfCancellationRequested();
            if (!TransitionPlans.Unchanged(plan, copy) || frames == null || frames.Length != plan.Length + 1 ||
                frames.Any(f => f == null || string.IsNullOrWhiteSpace(f.Picture) ||
                    !Enum.IsDefined(f.Threat) || f.Vitality < 0) || frames[0].Picture != origin)
                throw new InvalidDataException("Invalid threat replay.");
            return [..frames];
        }
        var active = Run(p.Inputs);
        var idle = Run(control);
        if (!active.Take(p.First + 1).SequenceEqual(idle.Take(p.First + 1)) ||
            !active.SequenceEqual(Run(p.Inputs)) || !idle.SequenceEqual(Run(control)))
            throw new InvalidDataException("Divergent defense replay or shared prefix.");

        int? loss = idle[0].Vitality - idle.Min(f => f.Vitality);
        var outcome = Evaluate(p, active, idle, loss);
        var trial = new DefenseTrial(p, origin, outcome, 4 * p.Inputs.Sum(i => i.Fields), active[^1].Picture, loss);
        history.Add(trial);
        Fields += trial.Fields;
        return Copy(trial);
    }

    static DefenseOutcome Evaluate(DefensePlan p, ThreatFrame[] active, ThreatFrame[] idle, int? loss)
    {
        var start = active[0];
        if (!start.Safe || start.Vitality is not > 0 || active[p.First].Threat != ThreatStatus.Present ||
            active.Any(f => f.Vitality == null) || idle.Any(f => f.Vitality == null))
            return DefenseOutcome.Inconclusive;
        if (active.Any(f => !f.Safe || f.Vitality < start.Vitality)) return DefenseOutcome.Damaged;
        if (start.Resources == null || active.Any(f => f.Resources != start.Resources))
            return DefenseOutcome.ResourceLoss;
        var window = active.Skip(p.Window + 1).ToArray();
        if (window.Any(f => !f.Ready)) return DefenseOutcome.Displaced;
        if (window.Any(f => f.Threat == ThreatStatus.Unknown)) return DefenseOutcome.Inconclusive;
        if (active.Zip(idle).Any(pair => pair.First.Picture == pair.Second.Picture &&
            pair.First.Threat != pair.Second.Threat)) return DefenseOutcome.Inconclusive;
        bool disabled = p.Kind == DefenseKind.Counter && window.All(f => f.Threat == ThreatStatus.Disabled) &&
            idle.Skip(p.Window + 1).All(f => f.Threat == ThreatStatus.Present);
        if (disabled) return DefenseOutcome.Neutralized;
        return loss > 0 ? DefenseOutcome.Avoided : DefenseOutcome.NoBenefit;
    }

    public DefenseArchive Save() => new(1, Scope, Trials.ToArray());
    public static ThreatResponseSearch Restore(string scope, IEnumerable<string> controls, DefenseArchive archive)
    {
        var search = new ThreatResponseSearch(scope, controls);
        if (archive.Version != 1 || archive.Scope != scope) throw new InvalidDataException("Wrong defense scope.");
        foreach (var item in archive.Trials)
        {
            search.Validate(item.Plan);
            var t = Copy(item);
            if (string.IsNullOrWhiteSpace(t.Origin) || string.IsNullOrWhiteSpace(t.Endpoint) ||
                !Enum.IsDefined(t.Outcome) || t.Fields != 4 * t.Plan.Inputs.Sum(i => i.Fields) ||
                t.ControlLoss < 0 || t.Outcome == DefenseOutcome.Avoided && t.ControlLoss is not > 0 ||
                t.Outcome == DefenseOutcome.Neutralized && t.Plan.Kind != DefenseKind.Counter ||
                search.history.Any(prior => Same(prior.Plan, t.Plan)))
                throw new InvalidDataException("Inconsistent defense trial.");
            search.history.Add(t);
            search.Fields += t.Fields;
        }
        return search;
    }
}
