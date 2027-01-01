namespace CopperPlay.Survey;

public sealed record TopologyCell(int Id, int Area, int X, int Y, int Inventory, int Visits);
public sealed record TopologyLink(int From, int To, int Source, int Destination, string Input, int Observations);
public sealed record ExplorationSaturation(int Attempts, int Discoveries, int Stagnant, int Unsafe)
{
    public bool Saturated => Stagnant >= 4;
    internal ExplorationSaturation Next(bool novel, bool unsafeStep) =>
        new(Attempts + 1, Discoveries + (novel ? 1 : 0), novel ? 0 : Stagnant + 1, Unsafe + (unsafeStep ? 1 : 0));
}

/// <summary>Snapshot of occupied grid cells in local map coordinates, split by visible inventory.
/// Paths are directed hypotheses. Each link has its own exact checkpoint witnesses.</summary>
public sealed class WorldTopology
{
    readonly Dictionary<int, int> locations = [];
    readonly Dictionary<int, TopologyCell> cells = [];
    readonly Dictionary<int, Dictionary<int, TopologyLink>> links = [];
    readonly Dictionary<int, ExplorationSaturation> activity = [];
    readonly Dictionary<int, int> components = [];
    readonly Dictionary<(int,string), ExplorationSaturation> patterns = [];
    static readonly ExplorationSaturation Empty = new(0,0,0,0);
    public IEnumerable<TopologyCell> Cells => cells.Values;
    public IEnumerable<TopologyLink> Links => links.Values.SelectMany(group => group.Values);
    public int CellCount => cells.Count;
    public int LinkCount { get; private set; }
    public int ComponentCount { get; private set; }
    public int SaturatedCount => activity.Values.Count(s => s.Saturated);
    public TopologyCell? At(int checkpoint) => locations.TryGetValue(checkpoint, out int id) ? cells[id] : null;
    public IEnumerable<TopologyLink> Outgoing(int cell) => links.TryGetValue(cell, out var group) ? group.Values : [];
    public int Component(int cell) => components[cell];
    public ExplorationSaturation Activity(int cell) => activity.GetValueOrDefault(cell, Empty);
    public ExplorationSaturation Pattern(int inventory, string key) => patterns.GetValueOrDefault((inventory,key), Empty);

    internal WorldTopology(CheckpointExplorer survey, WorldGraph world, ObservableState state)
    {
        var index = new Dictionary<(int,int,int,int),int>();
        var inventories = new Dictionary<string,int>(StringComparer.Ordinal);
        int Bin(long x) => checked((int)Math.Floor((double)x / survey.Adapter.Grid));
        // Sort by checkpoint ID, including when restoring an out-of-order observation journal.
        var samples = world.Locations.Keys.Order().Select(id => survey.Nodes[id]).ToArray();
        foreach (var n in samples)
        {
            if (!n.Safe || n.Actor is not {} a) continue;
            var context = state.Context(n.Id);
            inventories.TryAdd(context, inventories.Count);
            int inventory = inventories[context], x = Bin((long)n.X+a.X), y = Bin((long)n.Y+a.Y);
            var key = (n.Area,x,y,inventory);
            if (index.TryAdd(key,n.Id))
                cells[n.Id] = new(n.Id,n.Area,x,y,inventory,0);
            var cell = cells[index[key]];
            locations[n.Id] = cell.Id;
            cells[cell.Id] = cell with { Visits = cell.Visits + 1 };
        }

        // Union only witnessed safe steps for weak components. Never infer reverse travel.
        var roots = cells.Keys.ToDictionary(k => k);
        int Root(int id)
        {
            while (roots[id] != id) id = roots[id] = roots[roots[id]];
            return id;
        }
        foreach (var child in samples)
        {
            if (At(child.Parent) is not {} from) continue;
            var parent = survey.Nodes[child.Parent];
            var to = At(child.Id);
            bool novel = false;
            if (to != null && from.Id != to.Id)
            {
                if (!links.TryGetValue(from.Id, out var group)) links[from.Id] = group = [];
                if (group.TryGetValue(to.Id, out var link))
                    group[to.Id] = link with { Observations = link.Observations + 1 };
                else
                {
                    group[to.Id] = new(from.Id,to.Id,parent.Id,child.Id,child.Input,1);
                    LinkCount++;
                    novel = true;
                    int a = Root(from.Id), b = Root(to.Id);
                    roots[Math.Max(a,b)] = Math.Min(a,b);
                }
            }
            // Missing actor detection is ambiguous. Explicit unsafe outcomes still cost an attempt.
            if (child.Safe && to == null) continue;
            activity[from.Id] = Activity(from.Id).Next(novel, !child.Safe);
            var matches = parent.Exits.Where(e => survey.Adapter.Tried(parent,e,child))
                .Select(e => e.Key).Distinct().Take(2).ToArray();
            if (matches.Length == 1)
                patterns[(from.Inventory,matches[0])] = Pattern(from.Inventory,matches[0]).Next(novel,!child.Safe);
        }
        foreach (int id in cells.Keys) components[id] = Root(id);
        ComponentCount = components.Values.Distinct().Count();
    }

    public TopologyLink[]? Route(int start, int end)
    {
        if (!cells.ContainsKey(start) || !cells.ContainsKey(end)) return null;
        if (start == end) return [];
        var previous = new Dictionary<int,TopologyLink>();
        var queue = new Queue<int>();
        queue.Enqueue(start);
        while (queue.TryDequeue(out int id))
            foreach (var link in Outgoing(id))
            {
                if (link.To == start || !previous.TryAdd(link.To,link)) continue;
                if (link.To != end) { queue.Enqueue(link.To); continue; }
                var path = new List<TopologyLink>();
                for (int step = end; step != start; step = previous[step].From) path.Add(previous[step]);
                path.Reverse();
                return path.ToArray();
            }
        return null;
    }
}

public sealed partial class InteractionExplorer
{
    public WorldTopology Topology() => new(survey, World, State);
}
