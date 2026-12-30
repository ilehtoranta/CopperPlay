namespace CopperPlay.Survey;

// Site identifies one location. Family groups similar mechanisms for prioritization only.
// Facts are the relevant capabilities visible at this exact checkpoint.
public sealed record DependencyOption(int Source, string Site, string Family, string Action, string[] Facts);
public enum DependencyResult { Observed, Inconclusive, NoEffect, Effect }
public sealed record DependencyTrial(DependencyOption Option, DependencyResult Result, string[] Added,
    string[] Removed, string Evidence, int? Destination = null);
public sealed record DependencyArchive(int Version, string Scope, DependencyTrial[] Trials);
public sealed record DependencyTrace(string Origin, string[] Pictures, string[] Early, string[] Late, bool Reliable);
public sealed record DependencyLead(DependencyOption Option, int Score, string[] Predictions, bool Retry);
public sealed record DependencyLink(DependencyTrial Trial, string[] Candidates, string[] Contrasted);

/// <summary>Scoped evidence graph. A controlled effect supports the action in its original
/// context. The individual prerequisites remain hypotheses, even after a contrast.</summary>
public sealed class DependencyGraph
{
    readonly List<DependencyTrial> trials = [];
    readonly Dictionary<(string Site, string Family, string Action), List<DependencyTrial>> sites = [];
    readonly HashSet<(int, string)> evidence = [];
    public string Scope { get; }
    public IEnumerable<DependencyTrial> Trials => trials.Select(Copy);

    public DependencyGraph(string scope)
    {
        if (!GameMemoryScope.Valid(scope)) throw new ArgumentException("Invalid graph scope.");
        Scope = scope;
    }

    static string[] Set(string[] facts)
    {
        if (facts == null || facts.Any(string.IsNullOrWhiteSpace) || facts.Distinct().Count() != facts.Length)
            throw new InvalidDataException("Expected distinct nonempty facts.");
        return facts.Order(StringComparer.Ordinal).ToArray();
    }

    static DependencyOption Normalize(DependencyOption o)
    {
        if (o == null || o.Source < 0 || string.IsNullOrWhiteSpace(o.Site) ||
            string.IsNullOrWhiteSpace(o.Family) || string.IsNullOrWhiteSpace(o.Action))
            throw new InvalidDataException("Invalid dependency option.");
        return o with { Facts = Set(o.Facts) };
    }

    static DependencyTrial Copy(DependencyTrial t) => t with
    {
        Option = t.Option with { Facts = [..t.Option.Facts] }, Added = [..t.Added], Removed = [..t.Removed]
    };

    static (string, string, string) Key(DependencyOption o) => (o.Site, o.Family, o.Action);

    DependencyTrial Add(DependencyTrial t)
    {
        var o = Normalize(t.Option);
        var added = Set(t.Added);
        var removed = Set(t.Removed);
        if (!Enum.IsDefined(t.Result) || string.IsNullOrWhiteSpace(t.Evidence) ||
            (t.Result == DependencyResult.Observed) != t.Destination.HasValue ||
            t.Destination < 0 || t.Destination == o.Source ||
            (t.Result is DependencyResult.Effect or DependencyResult.Observed) != (added.Length + removed.Length > 0) ||
            added.Intersect(o.Facts).Any() || removed.Except(o.Facts).Any() ||
            !evidence.Add((o.Source, t.Evidence)))
            throw new InvalidDataException("Inconsistent or duplicate dependency evidence.");
        t = t with { Option = o, Added = added, Removed = removed };
        trials.Add(t);
        if (!sites.TryGetValue(Key(o), out var list)) sites[Key(o)] = list = [];
        list.Add(t);
        return Copy(t);
    }

    // Only ingest independently witnessed changes. Such observations can locate a
    // potential producer but never constitute a controlled action/effect experiment.
    public DependencyTrial Observe(DependencyOption source, int destination, string[] after, string reference)
    {
        source = Normalize(source);
        var facts = Set(after);
        return Add(new(source, DependencyResult.Observed, facts.Except(source.Facts).ToArray(),
            source.Facts.Except(facts).ToArray(), reference, destination));
    }

    /// <summary>Run active/control twice each, resetting to the exact source each time.
    /// The host returns stable, comparable facts, including any independently measured
    /// progression signals. Mark unreliable when the outcome is obscured or unsafe.</summary>
    public DependencyTrial? Probe(DependencyOption source, string origin, string reference,
        InputSegment[] inputs, int trigger, IReadOnlySet<string> controls, int fieldBudget,
        Func<int, InputSegment[], DependencyTrace> simulate, CancellationToken cancel = default)
    {
        source = Normalize(source);
        if (string.IsNullOrWhiteSpace(origin) || string.IsNullOrWhiteSpace(reference) ||
            evidence.Contains((source.Source, reference)) ||
            !InputMacro.Valid(inputs, controls, InputMacro.MaxSegments, int.MaxValue) ||
            trigger < 0 || trigger >= inputs.Length - 1 ||
            inputs[trigger] is { Held.Length: 0, X: 0, Y: 0 })
            throw new ArgumentException("Invalid dependency experiment.");
        if (4 * inputs.Sum(i => i.Fields) > fieldBudget) return null;
        var active = TransitionPlans.Copy(inputs);
        var control = TransitionPlans.Copy(active);
        control[trigger] = new([], active[trigger].Fields, 0, 0);

        DependencyTrace Run(InputSegment[] plan)
        {
            cancel.ThrowIfCancellationRequested();
            var copy = TransitionPlans.Copy(plan);
            var result = simulate(source.Source, copy);
            cancel.ThrowIfCancellationRequested();
            if (!TransitionPlans.Unchanged(plan, copy) || result == null || result.Origin != origin ||
                result.Pictures == null || result.Pictures.Length != plan.Length ||
                result.Pictures.Any(string.IsNullOrWhiteSpace))
                throw new InvalidDataException("Wrong source or invalid trace.");
            return result with { Pictures = [..result.Pictures], Early = Set(result.Early), Late = Set(result.Late) };
        }
        static bool Same(DependencyTrace a, DependencyTrace b) => a.Reliable == b.Reliable &&
            a.Pictures.SequenceEqual(b.Pictures) && a.Early.SequenceEqual(b.Early) && a.Late.SequenceEqual(b.Late);
        var a = Run(active);
        var b = Run(control);
        if (!a.Pictures.Take(trigger).SequenceEqual(b.Pictures.Take(trigger)) ||
            !Same(a, Run(active)) || !Same(b, Run(control)))
            throw new InvalidDataException("Divergent replay or shared prefix.");

        if (!a.Reliable || !b.Reliable || !a.Early.SequenceEqual(a.Late) || !b.Early.SequenceEqual(b.Late) ||
            !b.Late.SequenceEqual(source.Facts) ||
            (a.Pictures[^1] == b.Pictures[^1] && !a.Late.SequenceEqual(b.Late)))
            return Add(new(source, DependencyResult.Inconclusive, [], [], reference));
        var added = a.Late.Except(b.Late).ToArray();
        var removed = b.Late.Except(a.Late).ToArray();
        var outcome = added.Length + removed.Length == 0 ? DependencyResult.NoEffect : DependencyResult.Effect;
        return Add(new(source, outcome, added, removed, reference));
    }

    // Compare successes with misses only at the same site and action. A successful
    // alternative without a fact rules out calling it a universal prerequisite.
    public IEnumerable<DependencyLink> Producers(string fact)
    {
        foreach (var t in trials.Where(t => t.Added.Contains(fact)))
        {
            var peers = sites[Key(t.Option)];
            var hits = peers.Where(p => p.Result == DependencyResult.Effect && p.Added.Contains(fact)).ToArray();
            var misses = peers.Where(p => p.Result == DependencyResult.NoEffect).ToArray();
            var common = t.Option.Facts.Where(f => hits.All(p => p.Option.Facts.Contains(f))).ToArray();
            var contrasted = common.Where(f => hits.Any(hit => misses.Any(miss =>
                hit.Option.Facts.Where(x => x != f).SequenceEqual(miss.Option.Facts)))).ToArray();
            yield return new(Copy(t), common, contrasted);
        }
    }

    /// <summary>Walk backwards from a goal through potential suppliers. Results are
    /// leads for investigation, not a joined replay or a guarantee of reachability.</summary>
    public IEnumerable<DependencyLink> Explain(string goal, int depth = 8)
    {
        var queue = new Queue<(string Fact, int Depth)>();
        var seen = new HashSet<string>();
        var emitted = new HashSet<(int, string)>();
        queue.Enqueue((goal, 0));
        while (queue.TryDequeue(out var next))
        {
            if (next.Depth >= depth || !seen.Add(next.Fact)) continue;
            foreach (var link in Producers(next.Fact))
            {
                if (emitted.Add((link.Trial.Option.Source, link.Trial.Evidence))) yield return link;
                foreach (var prerequisite in link.Candidates) queue.Enqueue((prerequisite, next.Depth + 1));
            }
        }
    }

    // Misses suppress the tested context only. A different inventory reopens the
    // location. A family match can prioritize a test, never credit a remote effect.
    public IEnumerable<DependencyLead> Rank(IEnumerable<DependencyOption> options)
    {
        var successes = trials.Where(t => t.Result == DependencyResult.Effect && t.Added.Length != 0)
            .ToLookup(t => (t.Option.Family, t.Option.Action));
        var costs = trials.Where(t => t.Result == DependencyResult.Effect)
            .SelectMany(t => t.Removed.Select(f => (t.Option.Action, f))).ToHashSet();
        foreach (var option in options)
        {
            var o = Normalize(option);
            var peers = sites.GetValueOrDefault(Key(o)) ?? [];
            var same = peers.Where(p => p.Option.Facts.SequenceEqual(o.Facts)).ToArray();
            if (same.Any(p => p.Result is DependencyResult.NoEffect or DependencyResult.Effect ||
                p.Option.Source == o.Source)) continue;
            bool retry = peers.Any(p => p.Result == DependencyResult.NoEffect && o.Facts.Except(p.Option.Facts).Any());
            var predictions = successes[(o.Family, o.Action)]
                .Where(t => !t.Option.Facts.Except(o.Facts).Any())
                .SelectMany(t => t.Added).Except(o.Facts).Order(StringComparer.Ordinal).ToArray();
            bool atRisk = predictions.Length == 0 && o.Facts.Any(f => costs.Contains((o.Action, f)));
            int score = (retry ? 6 : 0) + (predictions.Length > 0 ? 4 : 0)
                - (atRisk ? 3 : 0) - 2 * same.Length;
            yield return new(o, score, predictions, retry);
        }
    }

    public DependencyArchive Save() => new(1, Scope, Trials.ToArray());

    public static DependencyGraph Restore(string scope, DependencyArchive archive)
    {
        if (archive is not { Version: 1, Trials: not null } || archive.Scope != scope)
            throw new InvalidDataException("Incompatible dependency graph.");
        var graph = new DependencyGraph(scope);
        foreach (var trial in archive.Trials) graph.Add(trial);
        return graph;
    }
}
