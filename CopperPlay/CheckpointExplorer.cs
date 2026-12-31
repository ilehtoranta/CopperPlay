namespace CopperPlay.Survey;

public record Target(string Kind, int X, int Y, string Move, double Weight);
public record Scene(int Id, int Parent, int[] Pixels, PixelPoint? Actor, bool Safe, string State, string Input, Target[] Targets);
public record Exit(string Key, Target Goal);
public record Sample(int Id, int Parent, int Area, int X, int Y, PixelPoint? Actor, bool Safe, string State, string Input, Exit[] Exits);
public record Ticket(int Id, string Key, string Aim, int Episode, int LastId);
public record Choice(Sample Source, Exit Exit, double Score);

public interface ISurveyAdapter
{
    int Width { get; }
    int Height { get; }
    int Grid { get; }
    string Scope { get; }
    string? HorizontalMove(int direction);
    string Guide(Sample s, Exit e, int attempt);
    bool Tried(Sample s, Exit e, Sample child);
}

public record SurveyArchive(int Version, string Scope, int Width, int Height, int Grid,
    CheckpointExplorer.Pattern[] Patterns, Sample[] Samples, Ticket[] Orders);

/// <summary>Maps checkpoint chains and schedules exploratory actions. Single writer per scope.</summary>
public sealed class CheckpointExplorer(ISurveyAdapter game, int segmentLength = 32, int streamLimit = 6)
{
    internal ISurveyAdapter Adapter => game;
    public IReadOnlyDictionary<int, Sample> Nodes => nodes;
    public IReadOnlyList<Ticket> Orders => orders;
    public IReadOnlyCollection<WorldCoverage> Maps => worlds.Values;
    public int PatternCount => patchCount;
    public int AttemptedPatterns => history.Count;
    readonly Dictionary<int, Sample> nodes = new();
    readonly List<Ticket> orders = [];
    readonly Dictionary<string, int> used = new(), history = new();
    readonly Dictionary<int, List<Sample>> children = new();
    readonly Dictionary<int, WorldCoverage> worlds = new();
    readonly Dictionary<string, List<(int id, byte[] patch)>> index = new();
    int patchCount;
    readonly Dictionary<(int, string, string), List<(int X, int Y, string Key)>> nearby = [];
    int W => game.Width;
    int H => game.Height;
    // A visual match is a scheduling hint only. Checkpoints always keep their own state.
    string Match(int[] pixels, Target site)
    {
        var p = new byte[21 * 13];
        int k = 0;
        for (int y = -48; y <= 48; y += 8)
        for (int x = -90; x <= 90; x += 9)
        {
            int a = site.X + x, b = site.Y + y;
            if (a < 0 || b < 0 || a >= W || b >= H)
            {
                p[k++] = 255;
                continue;
            }
            int c = pixels[a + b * W];
            p[k++] = (byte)(((c >> 17) & 112) | ((c >> 10) & 12) | ((c >> 6) & 3));
        }
        string group = site.Kind + site.Move;
        if (!index.TryGetValue(group, out var list)) index[group] = list = [];
        foreach (var (id, other) in list)
        {
            int common = 0, miss = 0;
            for (int i = 0; i < k && miss <= 44; i++)
            {
                if (p[i] == 255 || other[i] == 255) continue;
                common++;
                if (p[i] != other[i]) miss++;
            }
            if (common >= 96 && miss <= common * .18) return group + "-" + id;
        }
        list.Add((++patchCount, p));
        return group + "-" + patchCount;
    }
    readonly Dictionary<int, (AutoMapper Atlas, int Root, int Frames, long Stamp)> streams = [];
    long sequence;

    public SurveyArchive Save() => new(1, game.Scope, W, H, game.Grid, Patterns.ToArray(), nodes.Values.ToArray(), orders.ToArray());

    public static CheckpointExplorer Restore(ISurveyAdapter adapter, SurveyArchive archive)
    {
        if (archive.Version != 1 || archive.Scope != adapter.Scope || archive.Width != adapter.Width ||
            archive.Height != adapter.Height || archive.Grid != adapter.Grid)
            throw new ArgumentException("Incompatible survey archive.");
        var explorer = new CheckpointExplorer(adapter);
        explorer.ImportPatterns(archive.Patterns);
        foreach (var sample in archive.Samples) explorer.Add(sample);
        foreach (var ticket in archive.Orders) explorer.Record(ticket);
        return explorer;
    }

    // Only extend a live parent stream. Forks, cuts and restored samples start independent maps.
    public Sample Map(Scene s)
    {
        if (segmentLength < 1) throw new ArgumentOutOfRangeException(nameof(segmentLength));
        if (streamLimit < 1) throw new ArgumentOutOfRangeException(nameof(streamLimit));
        if (nodes.ContainsKey(s.Id)) throw new ArgumentException("Duplicate checkpoint.");
        if (s.Id < 0 || s.Parent == s.Id || s.Targets.Any(t => (uint)t.X >= W || (uint)t.Y >= H || !double.IsFinite(t.Weight)))
            throw new ArgumentException("Invalid checkpoint or target.");
        streams.Remove(s.Parent, out var prior);
        AutoMapper? atlas = prior.Atlas;
        int root = prior.Root, frames = prior.Frames;
        if (atlas == null || frames >= segmentLength)
        {
            atlas = new(game.Scope, W, H, game.Grid); root = s.Id; frames = 0;
        }
        frames++;
        var frame = atlas.Capture(s.Pixels, s.Safe ? s.Actor : null);
        if (frame == null || frame.Area != 0)
        {
            atlas = new(game.Scope, W, H, game.Grid); root = s.Id; frames = 1;
            frame = atlas.Capture(s.Pixels, s.Safe ? s.Actor : null);
        }
        if (frame == null) throw new ArgumentException("No mappable scene.");
        PixelPoint cam = frame.Camera;
        List<Target> targets = [.. s.Targets];
        if (s.Safe && s.Actor is { } a)
        {
            var pd = new PassageDiscovery(game.Scope, root.ToString(), W, H, []);
            var motion = Nodes.TryGetValue(s.Parent, out var prev) && prev.Area == root ? new PixelPoint(cam.X - prev.X, cam.Y - prev.Y) : new(0, 0);
            foreach (var site in pd.Scan(ExplorationMode.Spatial, s.Id.ToString(), cam, s.Pixels, a, motion))
                if (game.HorizontalMove(Math.Sign(site.Direction)) is { } move)
                    targets.Add(new(site.Clue.ToString(), site.Point.X - cam.X, site.Point.Y - cam.Y, move, 3));
        }
        if (s.Safe && s.Actor is { } foot)
        {
            foreach (var f in atlas.Current!.Frontiers().Where(f => f.Visible))
            {
                int x = f.Toward.X * game.Grid + game.Grid / 2 - cam.X, y = f.Toward.Y * game.Grid + game.Grid / 2 - cam.Y;
                if (x < 15 || x >= W - 15 || y < 8 || y >= H - 8 || Math.Abs(x - foot.X) > game.Grid * 2 || Math.Abs(y - foot.Y) > game.Grid || f.Toward.Y != f.From.Y) continue;
                if (game.HorizontalMove(x < foot.X ? -1 : 1) is { } move) targets.Add(new("Frontier", x, y, move, 1));
            }
        }
        string Identify(Target t)
        {
            if (nearby.TryGetValue((root, t.Kind, t.Move), out var points))
            {
                foreach (var z in points) if (Math.Abs(z.X - cam.X - t.X) < 22 && Math.Abs(z.Y - cam.Y - t.Y) < 32) return z.Key;
            }
            return Match(s.Pixels, t);
        }
        var result = new Sample(s.Id, s.Parent, root, cam.X, cam.Y, s.Actor, s.Safe, s.State, s.Input,
            targets.Select(t => new Exit(Identify(t), t)).ToArray());
        streams[s.Id] = (atlas, root, frames, ++sequence);
        if (streams.Count > streamLimit) streams.Remove(streams.MinBy(p => p.Value.Stamp).Key);
        Add(result);
        return result;
    }

    public void Add(Sample n)
    {
        if (nodes.ContainsKey(n.Id)) throw new ArgumentException("Duplicate checkpoint.");
        if (!worlds.TryGetValue(n.Area, out var w)) w = new(game.Scope, n.Area.ToString(), W, H, game.Grid);
        w.Observe(game.Scope, n.Id, n.Id == n.Area ? null : n.Parent, n.Id.ToString(), new(w.Map, new(n.X, n.Y), []), n.Safe ? n.Actor : null);
        worlds[n.Area] = w;
        nodes.Add(n.Id, n);
        foreach (var e in n.Exits)
        {
            var k = (n.Area, e.Goal.Kind, e.Goal.Move);
            if (!nearby.TryGetValue(k, out var points)) nearby[k] = points = [];
            points.Add((n.X + e.Goal.X, n.Y + e.Goal.Y, e.Key));
        }
        if (children.TryGetValue(n.Id, out var waiting))
            foreach (var child in waiting) CountAttempts(n, child);
        if (!children.TryGetValue(n.Parent, out var links)) children[n.Parent] = links = [];
        links.Add(n);
        if (Nodes.TryGetValue(n.Parent, out var parent)) CountAttempts(parent, n);
    }

    void CountAttempts(Sample parent, Sample child)
    {
        foreach (var e in parent.Exits)
            if (game.Tried(parent, e, child)) history[e.Key] = history.GetValueOrDefault(e.Key) + 1;
    }

    public void Record(Ticket t)
    {
        orders.Add(t);
        used[t.Key] = used.GetValueOrDefault(t.Key) + 1;
    }

    public IEnumerable<Choice> Rank() => Rank(false);

    internal IEnumerable<Choice> Rank(bool includeVisited, Func<int,string,string>? identify = null)
    {
        var recentAreas = Orders.TakeLast(12).Select(t => Nodes.GetValueOrDefault(t.Id)?.Area).ToHashSet();
        string Key(Ticket t) => identify?.Invoke(t.Id, t.Key) ?? t.Key;
        var counts = identify == null ? used : Orders.GroupBy(Key).ToDictionary(g => g.Key, g => g.Count());
        var recent = Orders.TakeLast(30).Select(Key).ToHashSet();
        var origins = Orders.TakeLast(25).Select(t => t.Id).ToHashSet();
        foreach (var n in Nodes.Values)
        {
            if (!n.Safe || n.Actor == null || origins.Contains(n.Id)) continue;
            foreach (var e in n.Exits)
            {
                var g = e.Goal;
                string key = identify?.Invoke(n.Id, e.Key) ?? e.Key;
                int count = counts.GetValueOrDefault(key);
                if (count >= 3 || recent.Contains(key)) continue;
                if (children.TryGetValue(n.Id, out var kids) && kids.Any(c => game.Tried(n, e, c))) continue;
                var cell = worlds[n.Area].At(n.Id, new(g.X, g.Y));
                if (!includeVisited && cell.Visits > 0) continue;
                double value = g.Weight + 1 + 1.0 / (1 + cell.Views)
                    - (recentAreas.Contains(n.Area) ? 2 : 0) - count * 4
                    - 2 * Math.Log(1 + history.GetValueOrDefault(e.Key));
                value -= Math.Abs(g.X - n.Actor.X) / (double)W;
                yield return new(n, e, value);
            }
        }
    }

    public record Pattern(string Name, int Id, byte[] Patch);
    public IEnumerable<Pattern> Patterns => index.SelectMany(k => k.Value.Select(z => new Pattern(k.Key, z.id, (byte[])z.patch.Clone())));
    public void ImportPatterns(IEnumerable<Pattern> patterns)
    {
        foreach (var p in patterns)
        {
            if (p.Patch.Length != 273 || p.Id <= 0) throw new ArgumentException("Invalid visual pattern.");
            if (!index.TryGetValue(p.Name, out var l)) index[p.Name] = l = [];
            l.Add((p.Id, (byte[])p.Patch.Clone()));
            patchCount = Math.Max(patchCount, p.Id);
        }
    }

    public Ticket? Pick(int episode, int latest)
    {
        var q = Rank().MaxBy(x => x.Score + (Orders.Count % 4 == 2 && x.Exit.Goal.Kind is ("Wall" or "Frontier" or "Gap") ? 8 : 0));
        return q == null ? null : new(q.Source.Id, q.Exit.Key, game.Guide(q.Source, q.Exit, used.GetValueOrDefault(q.Exit.Key)), episode, latest);
    }
}
