namespace CopperPlay;

/// <summary>One replay from an exact decision point, including its delayed outcome.
/// Action and continuation IDs must fingerprint all inputs and their timing.</summary>
public sealed record ContinuationTrial(PlanningBoundary Start, string Action, string Tail,
    PlanningBoundary Join, PlanningBoundary End, StrategicRisk Risk, bool? Advanced);

public sealed record ContinuationChoice(string Action, int Advances, int Safe, int Losses,
    int Unknown, int Wins, int Defeats);

/// <summary>Session-local, bounded comparisons for one checkpoint and objective.
/// Only compare interventions followed by the same continuation for the same time.</summary>
public sealed class ContinuationPractice
{
    readonly PlanningBoundary start;
    readonly int split, finish;
    readonly Dictionary<(string Action, string Tail), ContinuationTrial> memory = new();

    public ContinuationPractice(PlanningBoundary start, int actionFields, int tailFields)
    {
        if (start == null || !start.Valid()) throw new ArgumentException(nameof(start));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(actionFields);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(tailFields);
        this.start = start;
        split = checked(start.Fields + actionFields);
        finish = checked(split + tailFields);
    }

    public int Count => memory.Count;

    // Replay the recorded decision and alternatives at an earlier checkpoint.
    // Unknown evidence can be retried. A cancelled batch publishes nothing.
    public int Reconsider(PlanningBoundary current, IReadOnlyList<string> actions,
        IReadOnlyList<string> tails, int budget, Func<string,string,ContinuationTrial> replay,
        CancellationToken cancel = default)
    {
        Check(current);
        var menu = Keys(actions);
        var probes = Keys(tails);
        ArgumentNullException.ThrowIfNull(replay);
        ArgumentOutOfRangeException.ThrowIfNegative(budget);
        var staged = new Dictionary<(string,string),ContinuationTrial>();
        foreach (var tail in probes)
        {
            var pending = menu.Where(a => !memory.TryGetValue((a,tail), out var prior) ||
                prior.Risk == StrategicRisk.Unknown ||
                prior.Risk == StrategicRisk.Safe && prior.Advanced == null).ToArray();
            if (pending.Length > budget - staged.Count) break;
            foreach (var action in pending)
            {
                cancel.ThrowIfCancellationRequested();
                var t = replay(action,tail);
                bool Valid(PlanningBoundary b, int fields) => b != null && b.Valid() &&
                    b.Scope == start.Scope && b.Revision == start.Revision && b.Fields == fields;
                if (t == null || t.Start != start || t.Action != action || t.Tail != tail ||
                    !Valid(t.Join,split) || !Valid(t.End,finish) || !Enum.IsDefined(t.Risk) ||
                    t.Risk != StrategicRisk.Safe && t.Advanced != null ||
                    memory.Values.Concat(staged.Values).Any(p => p.Action == action && p.Join != t.Join) ||
                    memory.TryGetValue((action,tail),out var old) && (old.End != t.End ||
                        old.Risk == StrategicRisk.Safe && t.Risk != old.Risk))
                    throw new InvalidDataException("Mismatched or inconsistent continuation.");
                staged.Add((action,tail),t);
            }
        }
        cancel.ThrowIfCancellationRequested();
        if (memory.Count + staged.Keys.Count(k => !memory.ContainsKey(k)) > 256)
            throw new InvalidOperationException("Checkpoint trial limit reached.");
        foreach (var pair in staged) memory[pair.Key] = pair.Value;
        return staged.Count;
    }

    // Work backwards from the observed outcome. Attribute a win only when
    // changing the decision improves the result under an identical suffix.
    public ContinuationChoice[] Rank(PlanningBoundary current, IReadOnlyList<string> preference,
        IReadOnlyList<string> tails)
    {
        Check(current);
        var menu = Keys(preference);
        var probes = Keys(tails);
        int? Value(string a,string t) => memory.GetValueOrDefault((a,t)) switch
        {
            {Risk: StrategicRisk.Loss} => -1,
            {Risk: StrategicRisk.Safe, Advanced: bool advanced} => advanced ? 1 : 0,
            _ => null
        };
        ContinuationChoice Credit(string action)
        {
            int wins=0, defeats=0, advances=0, safe=0, losses=0, unknown=0;
            foreach (var tail in probes)
            {
                if (Value(action,tail) is not int score) { unknown++; continue; }
                if (score < 0) losses++;
                else { safe++; if (score > 0) advances++; }
                foreach (var other in menu)
                {
                    if (Value(other,tail) is not int alt) continue;
                    if (score > alt) wins++;
                    if (score < alt) defeats++;
                }
            }
            return new(action, advances, safe, losses, unknown, wins, defeats);
        }
        return menu.Select(Credit).OrderByDescending(c => c.Safe)
            .ThenBy(c => c.Losses).ThenByDescending(c => c.Wins - c.Defeats)
            .ThenByDescending(c => c.Advances).ToArray();
    }

    void Check(PlanningBoundary current)
    {
        if (current != start) throw new InvalidOperationException("Stale practice checkpoint.");
    }

    static string[] Keys(IReadOnlyList<string> list)
    {
        if (list == null || list.Count is < 1 or > 16) throw new ArgumentException(nameof(list));
        var keys = list.ToArray();
        if (keys.Any(k => !GameMemoryScope.Valid(k)) || keys.Distinct().Count() != keys.Length)
            throw new ArgumentException("Expected unique input fingerprints.");
        return keys;
    }
}
