namespace CopperPlay;

/// <summary>Hard bounds on path length, retained alternatives per depth and total transitions.</summary>
public sealed record SearchLimits(int MaxDepth, int BeamWidth, int MaxSimulations);

public enum BranchStatus { Continue, DeadEnd, Goal }
public enum SearchStop { Goal, Exhausted, DepthLimit, SimulationLimit }

/// <summary>Higher scores have priority within a depth. Only Goal ends the search successfully.</summary>
public readonly record struct Evaluation(double Score, BranchStatus Status = BranchStatus.Continue);

public sealed record SearchPath<TState, TAction>(TState State, IReadOnlyList<TAction> Actions, double Score);

/// <summary>Candidate is the first goal, or the best nonterminal successor for inspection on failure.</summary>
public sealed record SearchResult<TState, TAction>(
    SearchStop Stop, int Simulations, SearchPath<TState, TAction>? Candidate)
{
    public bool Found => Stop == SearchStop.Goal;
}

/// <summary>Deterministic, single-threaded beam search over independent host-provided states.</summary>
public static class BeamSearch
{
    // Keep parent actions, never a chain of parent snapshots.
    private sealed record Trail<TAction>(TAction Action, Trail<TAction>? Previous);

    private sealed record Node<TState, TAction>(
        TState State, double Score, Trail<TAction>? Trail, string? Key);

    /// <summary>
    /// Supply finite ordered actions, a transition that leaves the parent untouched,
    /// and an evaluator of the complete state. The search does not dispose states.
    /// Optional keys must identify equivalent futures including any relevant history.
    /// </summary>
    public static SearchResult<TState, TAction> Run<TState, TAction>(
        TState start,
        Func<TState, IEnumerable<TAction>> actions,
        Func<TState, TAction, CancellationToken, TState> advance,
        Func<TState, Evaluation> evaluate,
        SearchLimits limits,
        Func<TState, string>? stateKey = null,
        CancellationToken cancellationToken = default) where TState : notnull
    {
        ArgumentNullException.ThrowIfNull(start);
        ArgumentNullException.ThrowIfNull(actions);
        ArgumentNullException.ThrowIfNull(advance);
        ArgumentNullException.ThrowIfNull(evaluate);
        ArgumentNullException.ThrowIfNull(limits);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(limits.MaxDepth);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(limits.BeamWidth);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(limits.MaxSimulations);
        cancellationToken.ThrowIfCancellationRequested();

        int simulations = 0;
        Node<TState, TAction>? best = null;
        HashSet<string>? visited = stateKey == null ? null : new(StringComparer.Ordinal);

        Evaluation Read(TState state)
        {
            ArgumentNullException.ThrowIfNull(state);
            var outcome = evaluate(state);
            cancellationToken.ThrowIfCancellationRequested();
            if (!double.IsFinite(outcome.Score) || !Enum.IsDefined(outcome.Status))
                throw new InvalidOperationException("Expected a finite score and a valid branch status.");
            return outcome;
        }

        string? Key(TState state) => stateKey == null ? null :
            stateKey(state) ?? throw new InvalidOperationException("The state key was null.");

        SearchResult<TState, TAction> Finish(SearchStop stop, Node<TState, TAction>? node)
        {
            if (node == null) return new(stop, simulations, null);
            var path = new List<TAction>();
            for (var edge = node.Trail; edge != null; edge = edge.Previous) path.Add(edge.Action);
            path.Reverse();
            return new(stop, simulations, new(node.State, path.AsReadOnly(), node.Score));
        }

        var initial = Read(start);
        if (initial.Status == BranchStatus.DeadEnd) return Finish(SearchStop.Exhausted, null);
        var root = new Node<TState, TAction>(start, initial.Score, null, Key(start));
        if (initial.Status == BranchStatus.Goal) return Finish(SearchStop.Goal, root);
        List<Node<TState, TAction>> frontier = [root];
        for (int depth = 0; depth < limits.MaxDepth; depth++)
        {
            var next = new List<Node<TState, TAction>>();
            // Mark only retained states. A pruned state may become useful later.
            if (visited != null)
                foreach (var node in frontier) visited.Add(node.Key!);
            foreach (var parent in frontier)
            {
                cancellationToken.ThrowIfCancellationRequested();
                foreach (var action in actions(parent.State))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var child = advance(parent.State, action, cancellationToken);
                    simulations++;
                    cancellationToken.ThrowIfCancellationRequested();
                    var outcome = Read(child);
                    if (outcome.Status != BranchStatus.DeadEnd)
                    {
                        var key = Key(child);
                        var node = new Node<TState, TAction>(child, outcome.Score, new(action, parent.Trail), key);
                        if (outcome.Status == BranchStatus.Goal) return Finish(SearchStop.Goal, node);
                        if (key == null || !visited!.Contains(key) && !next.Any(n => n.Key == key))
                        {
                            if (best == null || node.Score > best.Score) best = node;
                            // Stable ties follow host order. Never compare a setup's
                            // score to its parent's when deciding whether to expand.
                            int index = next.FindIndex(n => n.Score < node.Score);
                            if (index < 0) index = next.Count;
                            if (index < limits.BeamWidth)
                            {
                                next.Insert(index, node);
                                if (next.Count > limits.BeamWidth) next.RemoveAt(next.Count - 1);
                            }
                        }
                    }
                    if (simulations == limits.MaxSimulations) return Finish(SearchStop.SimulationLimit, best);
                }
            }
            if (next.Count == 0) return Finish(SearchStop.Exhausted, best);
            frontier = next;
        }
        return Finish(SearchStop.DepthLimit, best);
    }
}
