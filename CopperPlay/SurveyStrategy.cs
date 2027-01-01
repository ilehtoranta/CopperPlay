using System.Text.Json;

namespace CopperPlay.Survey;

/// <summary>A bounded, diverse menu of real survey choices. Keep this object on the host.
/// A model can prioritize an experiment but cannot invent an input or award progress.</summary>
public sealed class SurveyStrategy
{
    readonly InteractionExplorer owner;
    readonly Choice[] choices;
    readonly string scope, revision;
    readonly int observations;
    readonly byte[] serialized;
    public WorldTopology Map { get; }
    public SurveyBrief Brief => JsonSerializer.Deserialize<SurveyBrief>(serialized)!;

    internal SurveyStrategy(InteractionExplorer owner, string scope, IEnumerable<Choice> candidates, int limit)
    {
        if (limit is < 1 or > 32) throw new ArgumentOutOfRangeException(nameof(limit));
        this.owner = owner;
        this.scope = scope;
        observations = owner.Count;
        Map = owner.Topology();
        var ranked = new List<(Choice Choice, TopologyCell Cell, bool Saturated, bool Seen)>();
        foreach (var choice in candidates)
        {
            if (Map.At(choice.Source.Id) is not {} cell) continue;
            var target = choice.Exit.Goal;
            var local = Map.Activity(cell.Id);
            var pattern = Map.Pattern(cell.Inventory, choice.Exit.Key);
            bool seen = owner.World.Visited(choice.Source.Id,target.X,target.Y,owner.State.Context(choice.Source.Id));
            bool stale = local.Saturated || pattern.Saturated;
            double score = choice.Score + (seen ? 0 : 2) + 1.0 / cell.Visits
                - Math.Min(8, local.Stagnant + pattern.Stagnant) - (stale ? 5 : 0)
                - 2.0 * local.Unsafe / Math.Max(1,local.Attempts);
            ranked.Add((choice with { Score = score },cell,stale,seen));
        }

        var categories = ranked.GroupBy(r => r.Choice.Exit.Goal.Kind)
            .Select(g => new SurveyCategory(g.Key,g.Count(),g.Count(r => r.Saturated),g.Count(r => !r.Seen)))
            .OrderByDescending(c => c.Available).ThenBy(c => c.Kind,StringComparer.Ordinal).Take(32).ToArray();

        // Prefer different action families and regions. Exhaust fresh options before stale ones.
        var options = new List<SurveyOption>();
        var selected = new List<Choice>();
        var sites = new HashSet<(int,string)>();
        var families = new HashSet<(string,string)>();
        var regions = new HashSet<int>();
        var sorted = ranked.OrderByDescending(r => r.Choice.Score).ThenBy(r => r.Choice.Source.Id)
            .ThenBy(r => r.Choice.Exit.Key,StringComparer.Ordinal).ToArray();
        foreach (bool stale in new[]{false,true})
        for (int pass = 0; pass < 3 && options.Count < limit; pass++)
        foreach (var r in sorted)
        {
            if (options.Count == limit) break;
            if (r.Saturated != stale) continue;
            var c = r.Choice;
            var g = c.Exit.Goal;
            var cell = r.Cell;
            int region = Map.Component(cell.Id);
            if (pass == 0 && families.Contains((g.Kind,g.Move)) || pass < 2 && regions.Contains(region)) continue;
            if (!sites.Add((cell.Inventory,c.Exit.Key))) continue;
            families.Add((g.Kind,g.Move));
            regions.Add(region);
            var activity = Map.Activity(cell.Id);
            options.Add(new(options.Count+1,c.Source.Id,c.Exit.Key,g.Kind,g.Move,g.X,g.Y,cell.Id,region,
                cell.Inventory,cell.Visits,Map.Outgoing(cell.Id).Select(x => x.To).Take(6).ToArray(),
                activity.Attempts,activity.Stagnant,stale,r.Seen,Math.Round(c.Score,3)));
            selected.Add(c);
        }
        choices = selected.ToArray();
        var connections = options.SelectMany(o => Map.Outgoing(o.Cell).Take(2))
            .Distinct().Select(l => new SurveyConnection(l.From,l.To,l.Source,l.Destination,
                l.Input.Length <= 80 ? l.Input : l.Input[..80],l.Observations,
                Map.Outgoing(l.To).Any(back => back.To == l.From),
                Map.At(l.Source)!.Inventory != Map.At(l.Destination)!.Inventory)).ToArray();
        var brief = new SurveyBrief(scope,"",observations,Map.CellCount,Map.LinkCount,Map.ComponentCount,
            Map.SaturatedCount,owner.State.Changes.Count(x => x.To.Kind == ChannelKind.Slot),
            owner.Evidence.Count(),owner.Evidence.Count(e => e.GainedFact != null),categories,options.ToArray(),connections);
        revision = GameMemoryScope.Fingerprint(scope,JsonSerializer.SerializeToUtf8Bytes(brief));
        serialized = JsonSerializer.SerializeToUtf8Bytes(brief with { Revision = revision });
    }

    /// <summary>Recheck current eligibility, including new orders and host exclusions.
    /// Empty, malformed or mismatched answers produce no selection.</summary>
    public Choice? Resolve(SurveyDecision? answer, Func<Choice,bool>? eligible = null)
    {
        if (answer == null || answer.Scope != scope || answer.Revision != revision ||
            answer.Ranking is not {Length: > 0} order || order.Length > choices.Length ||
            order.Any(i => i < 1 || i > choices.Length) || order.Distinct().Count() != order.Length) return null;
        var wanted = choices.Select(c => (c.Source.Id,c.Exit)).ToHashSet();
        var available = owner.Movement().Concat(owner.Investigations())
            .Where(c => wanted.Contains((c.Source.Id,c.Exit)) && (eligible?.Invoke(c) ?? true))
            .Select(c => (c.Source.Id,c.Exit)).ToHashSet();
        var latest = observations == owner.Count ? Map : owner.Topology();
        foreach (int i in order)
        {
            var c = choices[i-1];
            if (!available.Contains((c.Source.Id,c.Exit))) continue;
            var before = Map.At(c.Source.Id)!;
            var now = latest.At(c.Source.Id)!;
            if (!Map.Activity(before.Id).Saturated && latest.Activity(now.Id).Saturated) continue;
            if (!Map.Pattern(before.Inventory,c.Exit.Key).Saturated &&
                latest.Pattern(now.Inventory,c.Exit.Key).Saturated) continue;
            return c;
        }
        return null;
    }

    public async Task<Choice?> ConsultAsync(ISurveyAdvisor advisor, Func<Choice,bool>? eligible = null,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (choices.Length == 0) return null;
        var answer = await advisor.RankAsync(Brief,cancellationToken).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
        return Resolve(answer,eligible);
    }

    /// <summary>Local fallback when a provider abstains or an experiment fails.
    /// Prefer fresh options from action families absent from recent orders.</summary>
    public Choice? Recommend(Func<Choice,bool>? eligible = null)
    {
        var brief = Brief;
        var recent = owner.RecentFamilies();
        var order = brief.Options.OrderBy(o => o.Saturated)
            .ThenBy(o => o.Visited)
            .ThenBy(o => recent.GetValueOrDefault((o.Kind,o.Move)))
            .ThenBy(o => o.Number)
            .Select(o => o.Number).ToArray();
        return Resolve(new(scope,revision,order),eligible);
    }
}

public sealed partial class InteractionExplorer
{
    internal Dictionary<(string,string),int> RecentFamilies()
    {
        var counts = new Dictionary<(string,string),int>();
        foreach (var t in survey.Orders.TakeLast(12))
        {
            if (!survey.Nodes.TryGetValue(t.Id, out var source)) continue;
            var goal = source.Exits.FirstOrDefault(e => e.Key == t.Key)?.Goal ??
                candidates.GetValueOrDefault(t.Id)?.FirstOrDefault(c => c.Exit.Key == t.Key)?.Exit.Goal;
            if (goal != null) counts[(goal.Kind,goal.Move)] = counts.GetValueOrDefault((goal.Kind,goal.Move)) + 1;
        }
        return counts;
    }

    public SurveyStrategy Strategy(int limit = 8, Func<Choice,bool>? eligible = null) =>
        new(this,adapter.Scope,Movement().Concat(Investigations()).Where(c => eligible?.Invoke(c) ?? true),limit);
}
