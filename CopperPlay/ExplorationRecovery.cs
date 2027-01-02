namespace CopperPlay.Survey;

public sealed record ExplorationAttempt(string Strategy, bool Progress);
public sealed record ExplorationPlateau(int WithoutProgress, string[] Overused)
{
    public bool Active => Overused.Length > 0;
}

public sealed record SiteOpportunity(int Source, string Site, string Inventory, int Distance, bool Safe);
public sealed record SiteAttempt(string Site, string Inventory, bool Verified);
public enum SitePriority { InventoryComparison, NewSite, FurtherTrial }
public sealed record SiteProposal(SiteOpportunity Opportunity, SitePriority Priority, int Attempts);

/// <summary>Decisions from one campaign's chronological evidence. Supply stable
/// site identities and inventory signatures, independent of checkpoint numbers.</summary>
public static class ExplorationRecovery
{
    /// <summary>Find strategies dominating an unproductive tail. A verified
    /// advance starts a new window. Different timings can share one strategy.</summary>
    public static ExplorationPlateau Assess(IEnumerable<ExplorationAttempt> history,
        int window = 32, int minimumAttempts = 16, double minimumShare = 0.3)
    {
        if (minimumAttempts < 1 || window < minimumAttempts ||
            !double.IsFinite(minimumShare) || minimumShare <= 0 || minimumShare > 1)
            throw new ArgumentOutOfRangeException();
        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        int size = 0;
        foreach (var item in history.TakeLast(window))
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(item.Strategy);
            if (item.Progress)
            {
                counts.Clear();
                size = 0;
                continue;
            }
            size++;
            counts[item.Strategy] = counts.GetValueOrDefault(item.Strategy) + 1;
        }
        return new(size, size < minimumAttempts ? [] : counts
            .Where(p => p.Value >= size * minimumShare)
            .OrderByDescending(p => p.Value).ThenBy(p => p.Key, StringComparer.Ordinal)
            .Select(p => p.Key).ToArray());
    }

    /// <summary>Share a trial allowance across every save of the same site
    /// and inventory. Interleave new sites with changed-inventory comparisons.</summary>
    public static SiteProposal[] Rank(IEnumerable<SiteOpportunity> candidates,
        IEnumerable<SiteAttempt> history, int attemptsPerContext = 4, int limit = 8)
    {
        if (attemptsPerContext < 1 || limit < 1) throw new ArgumentOutOfRangeException();
        var solved = new HashSet<string>(StringComparer.Ordinal);
        var totals = new Dictionary<string, int>(StringComparer.Ordinal);
        var attempts = new Dictionary<(string, string), int>();
        foreach (var trial in history)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(trial.Site);
            ArgumentException.ThrowIfNullOrWhiteSpace(trial.Inventory);
            if (trial.Verified) solved.Add(trial.Site);
            totals[trial.Site] = totals.GetValueOrDefault(trial.Site) + 1;
            var key = (trial.Site, trial.Inventory);
            attempts[key] = attempts.GetValueOrDefault(key) + 1;
        }
        var best = new Dictionary<(string, string), SiteProposal>();
        foreach (var c in candidates)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(c.Site);
            ArgumentException.ThrowIfNullOrWhiteSpace(c.Inventory);
            if (c.Source < 0 || c.Distance < 0) throw new ArgumentOutOfRangeException(nameof(candidates));
            if (!c.Safe || solved.Contains(c.Site)) continue;
            var key = (c.Site, c.Inventory);
            int count = attempts.GetValueOrDefault(key);
            if (count >= attemptsPerContext) continue;
            if (best.TryGetValue(key, out var previous) &&
                (previous.Opportunity.Distance, previous.Opportunity.Source).CompareTo((c.Distance, c.Source)) <= 0)
                continue;
            var priority = count > 0 ? SitePriority.FurtherTrial :
                totals.ContainsKey(c.Site) ? SitePriority.InventoryComparison : SitePriority.NewSite;
            best[key] = new(c, priority, count);
        }
        // Give each site one turn before considering another loadout there.
        // Alternate the leading class even when the host only requests one proposal.
        var first = totals.Values.Sum() % 2 == 0 ? SitePriority.InventoryComparison : SitePriority.NewSite;
        return best.Values.OrderBy(p => p.Attempts)
            .ThenBy(p => totals.GetValueOrDefault(p.Opportunity.Site))
            .ThenBy(p => p.Opportunity.Distance).ThenBy(p => p.Opportunity.Source)
            .ThenBy(p => p.Opportunity.Site, StringComparer.Ordinal)
            .ThenBy(p => p.Opportunity.Inventory, StringComparer.Ordinal)
            .GroupBy(p => p.Opportunity.Site)
            .SelectMany(group => group.Select((p, index) => (p, index)))
            .OrderBy(x => x.index).ThenBy(x => x.p.Attempts)
            .ThenBy(x => x.p.Priority == first ? 0 : 1)
            .Select(x => x.p).Take(limit).ToArray();
    }
}
