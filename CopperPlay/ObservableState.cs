namespace CopperPlay.Survey;

public enum ChannelKind { Appearance, Slot, Meter }
public sealed record HudReading(string Name, ChannelKind Kind, string Appearance, int? Level = null)
{
    public static HudReading Slot(string name, int[] pixels, int width) =>
        new(name, ChannelKind.Slot, ObjectDiscovery.Slot(pixels, width));

    public static HudReading Meter(string name, int[] pixels, int width, Func<int, bool> filled) =>
        new(name, ChannelKind.Meter, ObjectDiscovery.Slot(pixels, width), pixels.Count(filled));

    // Unlabelled regions can be subdivided without knowing any symbols or their meanings.
    public static IEnumerable<HudReading> Tiles(string name, int[] pixels, int width, int size = 8)
    {
        if (width <= 0 || pixels.Length == 0 || pixels.Length % width != 0 || size <= 0)
            throw new ArgumentException("Invalid HUD geometry.");
        int height = pixels.Length / width;
        for (int y = 0; y < height; y += size)
        for (int x = 0; x < width; x += size)
        {
            int w = Math.Min(size, width - x), h = Math.Min(size, height - y);
            int[] tile = new int[w * h];
            for (int i = 0; i < h; i++) Array.Copy(pixels, (y + i) * width + x, tile, i * w, w);
            yield return new($"{name}/{x}/{y}", ChannelKind.Appearance, ObjectDiscovery.Slot(tile, w));
        }
    }
}

public sealed record StateChange(int Before, int After, int Witness, HudReading From, HudReading To);

/// <summary>Learn anonymous visual states from parent-child chains. A second observation
/// establishes persistence on that branch, never the meaning or cause of a change.</summary>
public sealed class ObservableState
{
    readonly Dictionary<int, Dictionary<string, HudReading>> frames = [];
    readonly Dictionary<int, int> parents = [];
    readonly Dictionary<int, List<int>> children = [];
    readonly Dictionary<int, string> contexts = [];
    readonly List<StateChange> changes = [];
    readonly HashSet<(int, string)> witnessed = [];
    public IReadOnlyList<StateChange> Changes => changes;
    public string Context(int id) => contexts[id];
    public IEnumerable<HudReading> Readings(int id) => frames[id].Values;

    public void Observe(int id, int parent, HudReading[] readings)
    {
        if (id < 0 || id == parent || frames.ContainsKey(id) ||
            readings.Any(r => string.IsNullOrWhiteSpace(r.Name) || string.IsNullOrWhiteSpace(r.Appearance) ||
                !Enum.IsDefined(r.Kind) || (r.Kind == ChannelKind.Meter) != r.Level.HasValue))
            throw new ArgumentException("Invalid observable state.");
        var frame = readings.ToDictionary(r => r.Name, StringComparer.Ordinal);
        frames.Add(id, frame);
        parents[id] = parent;
        // Meter noise, clocks and unknown tiles must not create new inventory contexts.
        contexts[id] = string.Concat(readings.Where(r => r.Kind == ChannelKind.Slot)
            .OrderBy(r => r.Name, StringComparer.Ordinal)
            .Select(r => $"{r.Name.Length}:{r.Name}{r.Appearance.Length}:{r.Appearance}"));
        if (!children.TryGetValue(parent, out var siblings)) children[parent] = siblings = [];
        siblings.Add(id);
        Check(id);
        if (!children.TryGetValue(id, out var next)) return;
        foreach (var child in next)
        {
            Check(child);
            if (children.TryGetValue(child, out var third))
                foreach (var witness in third) Check(witness);
        }
    }

    static bool Same(HudReading a, HudReading b) =>
        a.Kind == ChannelKind.Meter ? a.Level == b.Level : a.Appearance == b.Appearance;

    void Check(int witness)
    {
        int after = parents[witness];
        if (!parents.TryGetValue(after, out int before) || !frames.TryGetValue(before, out var source)) return;
        foreach (var (name, a) in source)
            if (frames[after].TryGetValue(name, out var b) && frames[witness].TryGetValue(name, out var c) &&
                a.Kind == b.Kind && b.Kind == c.Kind && !Same(a, b) && Same(b, c) && witnessed.Add((after, name)))
                changes.Add(new(before, after, witness, a, b));
    }
}
