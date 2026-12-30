namespace CopperPlay.Survey;

public readonly record struct VisualAnchor(ulong Key, int X, int Y);
public sealed record WorldLocation(int Place, int X, int Y, int Support);
public sealed record WorldEdge(int Source, int Destination, int From, int To, string Input, bool Safe);
public sealed record MapOverlap(int From, int To, int X, int Y, int Witnesses);

/// <summary>Visual places are scheduling hints, never substitutes for exact checkpoint IDs.
/// Links retain direction and the actual checkpoint pair, including unsafe outcomes.</summary>
public sealed class WorldGraph
{
    readonly Dictionary<int, WorldLocation> locations = [];
    readonly Dictionary<int, Sample> samples = [];
    readonly Dictionary<int, List<Sample>> waiting = [];
    readonly Dictionary<ulong, List<(int Place, int X, int Y)>> index = [];
    readonly List<WorldEdge> edges = [];
    readonly HashSet<(int Place, int X, int Y, string State)> arrivals = [];
    readonly HashSet<(int Area, int X, int Y, string State)> local = [];
    readonly Dictionary<(int From, int To), (int X, int Y, HashSet<int> Views)> alignments = [];
    readonly Dictionary<int, Dictionary<int, MapOverlap>> overlaps = [];
    public IEnumerable<MapOverlap> Overlaps => overlaps.Values.SelectMany(m => m.Values).Where(o => o.From < o.To);
    readonly int width, height, grid;
    public int Width => width;
    public int Height => height;
    public IReadOnlyDictionary<int, WorldLocation> Locations => locations;
    public IReadOnlyList<WorldEdge> Edges => edges;
    public int Places { get; private set; }

    public WorldGraph(int width, int height, int grid)
    {
        if (width < 32 || height < 32 || (long)width * height > int.MaxValue || grid < 1)
            throw new ArgumentException("Invalid graph geometry.");
        (this.width, this.height, this.grid) = (width, height, grid);
    }

    // Content-selected corners instead of a fixed sampling lattice. Keep the lowest
    // hash per sector so small scrolls retain most landmarks. Ignore repeated tiles.
    public VisualAnchor[] Describe(int[] pixels)
    {
        if (pixels.Length != width * height) throw new ArgumentException("Wrong scene size.");
        var best = new VisualAnchor[8 * 6];
        for (int y = 6; y < height - 6; y++)
        for (int x = 7; x < width - 7; x++)
        {
            int i = y * width + x;
            if (pixels[i] == pixels[i + 1] || pixels[i] == pixels[i + width]) continue;
            ulong hash = 14695981039346656037UL;
            for (int dy = -6; dy <= 6; dy += 3)
            for (int dx = -7; dx <= 7; dx += 2)
                hash = unchecked((hash ^ (uint)pixels[i + dy * width + dx]) * 1099511628211UL);
            int sector = y * 6 / height * 8 + x * 8 / width;
            if (best[sector].Key == 0 || hash < best[sector].Key) best[sector] = new(hash, x, y);
        }
        return best.Where(a => a.Key != 0).GroupBy(a => a.Key)
            .Where(g => g.Count() == 1).Select(g => g.First()).ToArray();
    }

    WorldLocation Locate(int id, VisualAnchor[] anchors)
    {
        var votes = new Dictionary<(int Place, int X, int Y), (int Count, int Sectors)>();
        foreach (var a in anchors)
        {
            // Ubiquitous decorations provide little evidence.
            if (!index.TryGetValue(a.Key, out var matches) || matches.Count > 64) continue;
            int sector = (a.Y < height / 2 ? 0 : 2) + (a.X < width / 2 ? 0 : 1);
            foreach (var m in matches)
            {
                var key = (m.Place, m.X - a.X, m.Y - a.Y);
                var v = votes.GetValueOrDefault(key);
                votes[key] = (v.Count + 1, v.Sectors | (1 << sector));
            }
        }
        var top = votes.OrderByDescending(x => x.Value.Count).Take(2).ToArray();
        if (top.Length > 0)
        {
            var (key, v) = top[0];
            if (v.Count >= Math.Max(5, (anchors.Length + 3) / 4) &&
                System.Numerics.BitOperations.PopCount((uint)v.Sectors) >= 3 &&
                (top.Length == 1 || v.Count >= 2 * top[1].Value.Count))
                return new(key.Place, key.X, key.Y, v.Count);
        }
        // Never chain approximate matches. A new anchor set becomes a fixed reference.
        foreach (var a in anchors)
        {
            if (!index.TryGetValue(a.Key, out var matches)) index[a.Key] = matches = [];
            if (matches.Count <= 64) matches.Add((id, a.X, a.Y));
        }
        Places++;
        return new(id, 0, 0, 0);
    }

    int Cell(int x) => (int)Math.Floor(x / (double)grid);

    // Two distinct reference views must agree on a single translation. Withdraw
    // the link on any conflict. Do not propagate guesses through chains of maps.
    void Align(Sample sample, WorldLocation p)
    {
        var reference = samples[p.Place];
        int from = sample.Area, to = reference.Area;
        if (from == to) return;
        int dx = reference.X + p.X - sample.X, dy = reference.Y + p.Y - sample.Y;
        if (from > to) (from, to, dx, dy) = (to, from, -dx, -dy);
        if (!alignments.TryGetValue((from, to), out var a))
            alignments[(from, to)] = a = (dx, dy, []);
        if (dx != a.X || dy != a.Y)
        {
            a.Views.Add(-1);
            overlaps.GetValueOrDefault(from)?.Remove(to);
            overlaps.GetValueOrDefault(to)?.Remove(from);
        }
        if (a.Views.Contains(-1) || !a.Views.Add(p.Place) || a.Views.Count < 2) return;
        if (!overlaps.ContainsKey(from)) overlaps[from] = [];
        if (!overlaps.ContainsKey(to)) overlaps[to] = [];
        overlaps[from][to] = new(from, to, dx, dy, a.Views.Count);
        overlaps[to][from] = new(to, from, -dx, -dy, a.Views.Count);
    }

    public bool Visited(int id, int x, int y, string state)
    {
        var p = locations[id];
        if (arrivals.Contains((p.Place, Cell(p.X + x), Cell(p.Y + y), state))) return true;
        var n = samples[id];
        x += n.X;
        y += n.Y;
        if (local.Contains((n.Area, Cell(x), Cell(y), state))) return true;
        if (overlaps.TryGetValue(n.Area, out var adjacent))
            foreach (var m in adjacent.Values)
                if (local.Contains((m.To, Cell(x + m.X), Cell(y + m.Y), state))) return true;
        return false;
    }

    void Connect(Sample a, Sample b) => edges.Add(new(a.Id, b.Id, locations[a.Id].Place,
        locations[b.Id].Place, b.Input, a.Safe && b.Safe && a.Actor != null && b.Actor != null));

    internal void Validate(Sample sample, VisualAnchor[] anchors)
    {
        if (sample.Id < 0 || sample.Parent == sample.Id || samples.ContainsKey(sample.Id) ||
            anchors.Length > 48 || anchors.Any(a => a.Key == 0 || (uint)a.X >= width || (uint)a.Y >= height) ||
            anchors.DistinctBy(a => a.Key).Count() != anchors.Length)
            throw new ArgumentException("Invalid checkpoint or landmarks.");
    }

    public WorldLocation Observe(Sample sample, VisualAnchor[] anchors, string state)
    {
        Validate(sample, anchors);
        var p = Locate(sample.Id, anchors);
        locations.Add(sample.Id, p);
        samples.Add(sample.Id, sample);
        Align(sample, p);
        if (sample.Safe && sample.Actor is {} a)
        {
            arrivals.Add((p.Place, Cell(p.X + a.X), Cell(p.Y + a.Y), state));
            local.Add((sample.Area, Cell(sample.X + a.X), Cell(sample.Y + a.Y), state));
        }
        if (samples.TryGetValue(sample.Parent, out var parent)) Connect(parent, sample);
        else if (sample.Parent >= 0)
        {
            if (!waiting.TryGetValue(sample.Parent, out var list)) waiting[sample.Parent] = list = [];
            list.Add(sample);
        }
        if (waiting.Remove(sample.Id, out var pending))
            foreach (var child in pending) Connect(sample, child);
        return p;
    }
}
