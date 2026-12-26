namespace CopperPlay;

/// <summary>A private simulation outcome. Only the host can recognize failure or completion.</summary>
public sealed record Rollout<TState>(TState State, double Score, bool Terminal = false);

/// <summary>
/// Ordered, bounded lookahead with rollback. A good early result can avoid
/// simulating the rest of a menu. If it later fails, reconsider every
/// unchosen alternative, including lower-ranked early candidates.
/// </summary>
public sealed class RolloutSearch<TState>(TState start, int historyLimit)
{
    private sealed class Node(TState state)
    {
        public readonly TState State = state;
        public ulong Tried;
    }

    private readonly int limit = historyLimit >= 0 ? historyLimit :
        throw new ArgumentOutOfRangeException(nameof(historyLimit));
    private readonly LinkedList<Node> history = new();
    private Node current = new(start);
    public TState Current => current.State;
    public bool Terminal { get; private set; }
    public int Trials { get; private set; }
    public int Rewinds { get; private set; }

    /// <summary>
    /// Evaluate alternatives in order. Return null from simulate for an
    /// unsafe candidate. Menu indices must be stable for a given state.
    /// Returning false leaves the cursor in place for an explicit Rewind.
    /// </summary>
    public bool Advance(int count, Func<TState, int, Rollout<TState>?> simulate,
        Func<int, double, bool> sufficient, CancellationToken cancellation = default)
    {
        if (Terminal) throw new InvalidOperationException("The selected trajectory has ended.");
        if (count is < 1 or > 64) throw new ArgumentOutOfRangeException(nameof(count));
        ArgumentNullException.ThrowIfNull(simulate);
        ArgumentNullException.ThrowIfNull(sufficient);

        Rollout<TState>? best = null;
        int choice = -1, tested = 0;
        ulong rejected = 0;
        for (int i = 0; i < count; i++)
        {
            cancellation.ThrowIfCancellationRequested();
            if ((current.Tried & (1UL << i)) != 0) continue;
            Trials++;
            tested++;
            var result = simulate(Current, i);
            if (result == null)
            {
                rejected |= 1UL << i;
                continue;
            }
            if (!double.IsFinite(result.Score)) throw new InvalidDataException("Invalid rollout score.");
            if (best == null || result.Terminal || result.Score > best.Score)
            {
                best = result;
                choice = i;
            }
            if (best.Terminal || sufficient(tested, best.Score)) break;
        }
        cancellation.ThrowIfCancellationRequested();
        current.Tried |= rejected;
        if (best == null) return false;
        current.Tried |= 1UL << choice;
        if (limit > 0)
        {
            history.AddLast(current);
            if (history.Count > limit) history.RemoveFirst();
        }
        current = new(best.State);
        Terminal = best.Terminal;
        return true;
    }

    public bool Rewind()
    {
        if (history.Last == null) return false;
        current = history.Last.Value;
        history.RemoveLast();
        Rewinds++;
        Terminal = false;
        return true;
    }
}
