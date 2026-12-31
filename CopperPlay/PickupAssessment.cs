namespace CopperPlay.Survey;

public interface IPickupAdapter : IInteractionAdapter
{
    PickupSlot? Pickup(string move);
}

// Checkpoint facts for these probes must be exactly the displayed name/appearance pairs.
public sealed record PickupSlot(string Name, string Empty)
{
    internal bool Matches(IEnumerable<HudReading> hud, string[] facts)
    {
        var slots = hud.Where(h => h.Kind == ChannelKind.Slot).Select(h => h.Name + "/" + h.Appearance).ToArray();
        return slots.Contains(Name + "/" + Empty) && slots.Order(StringComparer.Ordinal)
            .SequenceEqual(facts.Order(StringComparer.Ordinal));
    }

    internal bool Occupied(string? fact) => fact != null && fact.StartsWith(Name + "/", StringComparison.Ordinal)
        && fact != Name + "/" + Empty && GameMemoryScope.Valid(fact[(Name.Length + 1)..]);

    public string? Gain(ObjectTrial trial) =>
        trial.Effect is ObjectEffect.InventoryChange or ObjectEffect.Linked &&
        trial.Removed is [var old] && old == Name + "/" + Empty &&
        trial.Added is [var next] && Occupied(next) ? next : null;
}

public enum PickupStatus { NotApplicable, Candidate, Moving, RepeatedPattern, NoGain, InventoryOnly, LinkedPickup }

public sealed partial class InteractionExplorer
{
    PickupSlot? Slot(string move) => (adapter as IPickupAdapter)?.Pickup(move);
    bool Strong(SurveyEvidence e) => e.Effect == ObjectEffect.Linked &&
        (Slot(e.Move) is not {} slot || slot.Occupied(e.GainedFact));

    public PickupStatus Assess(Choice c)
    {
        var n = c.Source;
        if (TargetAt(n.Id, c.Exit.Key) is not {} patch || Slot(c.Exit.Goal.Move) == null)
            return PickupStatus.NotApplicable;
        if (evidence.TryGetValue((n.Id, c.Exit.Key), out var e))
        {
            if (Strong(e)) return PickupStatus.LinkedPickup;
            if (e.GainedFact != null) return PickupStatus.InventoryOnly;
            return PickupStatus.NoGain;
        }

        // Match only unique silhouettes in registered views. Duplicated tiles are
        // weak candidates, never a reason to blacklist the shape across the game.
        if (frames[n.Id].Objects.Count(p => p.Shape == patch.Shape) > 1) return PickupStatus.RepeatedPattern;
        var here = World.Locations[n.Id];
        foreach (int id in Neighbors(n))
        {
            if (!World.Locations.TryGetValue(id, out var there) || here.Place != there.Place) continue;
            var matches = frames[id].Objects.Where(p => p.Shape == patch.Shape).Take(2).ToArray();
            if (matches.Length != 1) continue;
            var other = matches[0].Position;
            int dx = Math.Abs(here.X + patch.Position.X - there.X - other.X);
            int dy = Math.Abs(here.Y + patch.Position.Y - there.Y - other.Y);
            if (Math.Max(dx, dy) > 2 && Math.Max(dx, dy) <= adapter.Grid * 2) return PickupStatus.Moving;
        }
        return PickupStatus.Candidate;
    }

    readonly Dictionary<int,List<int>> descendants = [];
    readonly HashSet<string> crossed = [];
    public int TraversedPassages => crossed.Count;
    readonly Dictionary<(int,string),string> passageKeys = [];

    IEnumerable<int> Neighbors(Sample n)
    {
        yield return n.Parent;
        if (descendants.TryGetValue(n.Id, out var children))
            foreach (int child in children) yield return child;
    }

    string PassageKey(int id, string key)
    {
        if (passageKeys.TryGetValue((id, key), out var known)) return known;
        if (!World.Locations.TryGetValue(id, out var p) ||
            survey.Nodes[id].Exits.FirstOrDefault(e => e.Key == key) is not {} exit) return key;
        var g = exit.Goal;
        int cell = Math.Max(1, adapter.Grid / 2);
        int Bin(int x) => (int)Math.Floor((double)x / cell);
        return passageKeys[(id, key)] = System.Text.Json.JsonSerializer.Serialize(new { p.Place, g.Kind, g.Move,
            X = Bin(p.X + g.X), Y = Bin(p.Y + g.Y), State = State.Context(id) });
    }

    public bool Traversed(Choice c) => crossed.Contains(PassageKey(c.Source.Id, c.Exit.Key));

    void IndexTransitions(Sample n)
    {
        if (!descendants.TryGetValue(n.Parent, out var list)) descendants[n.Parent] = list = [];
        list.Add(n.Id);
        if (frames.ContainsKey(n.Parent)) IndexCrossing(survey.Nodes[n.Parent], n);
        if (descendants.TryGetValue(n.Id, out var children))
            foreach (int child in children) IndexCrossing(n, survey.Nodes[child]);
    }

    void IndexCrossing(Sample source, Sample child)
    {
        if (!source.Safe || !child.Safe || source.Actor is not {} a || child.Actor is not {} b) return;
        var start = World.Locations[source.Id];
        var end = World.Locations[child.Id];
        if (start.Place != end.Place || State.Context(source.Id) != State.Context(child.Id)) return;
        int r = Math.Max(2, adapter.Grid / 3);
        foreach (var e in source.Exits)
        {
            var g = e.Goal;
            if (!adapter.Tried(source, e, child)) continue;
            if (Math.Max(Math.Abs(g.X - a.X), Math.Abs(g.Y - a.Y)) <= r) continue;
            if (Math.Abs(end.X + b.X - start.X - g.X) <= r &&
                Math.Abs(end.Y + b.Y - start.Y - g.Y) <= r)
                crossed.Add(PassageKey(source.Id, e.Key));
        }
    }
}
