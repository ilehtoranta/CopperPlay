using CopperPlay.Survey;

namespace CopperPlay.Tests;

public class ExplorationRecoveryTests
{
    [Fact]
    public void RepetitionIsBoundedByWindowAndVerifiedProgress()
    {
        var old = Enumerable.Repeat(new ExplorationAttempt("old", false), 64);
        var recent = Enumerable.Range(0, 32).Select(i => new ExplorationAttempt(i % 2 == 0 ? "a" : "b", false));
        var history = old.Concat(recent);
        var p = ExplorationRecovery.Assess(history);
        Assert.True(p.Active);
        Assert.Equal(32, p.WithoutProgress);
        Assert.Equal(["a", "b"], p.Overused);
        var reset = ExplorationRecovery.Assess(history.Append(new("a", true)).Concat(recent.Take(15)));
        Assert.False(reset.Active);
        Assert.Equal(15, reset.WithoutProgress);
        Assert.False(ExplorationRecovery.Assess(recent.Select((_, i) => new ExplorationAttempt(i.ToString(), false))).Active);
        Assert.Throws<ArgumentOutOfRangeException>(() => ExplorationRecovery.Assess(history, minimumShare: double.NaN));
    }

    [Fact]
    public void InventoryChangeReopensASiteButAnotherSaveOfTheSameStateDoesNot()
    {
        SiteAttempt[] history = [new("west", "empty", false), new("west", "empty", false)];
        SiteOpportunity[] menu = [
            new(20, "west", "empty", 1, true), new(21, "west", "full", 0, false),
            new(22, "west", "full", 3, true), new(23, "west", "full", 2, true),
            new(24, "east", "empty", 5, true), new(25, "west", "other", 7, true)];
        var ranked = ExplorationRecovery.Rank(menu, history, 2);
        Assert.Equal([23, 24, 25], ranked.Select(p => p.Opportunity.Source));
        Assert.Equal(SitePriority.InventoryComparison, ranked[0].Priority);
        Assert.Equal(SitePriority.NewSite, ranked[1].Priority);
        Assert.Equal(ranked, ExplorationRecovery.Rank(menu.Reverse(), history, 2));
        var solved = history.Append(new("west", "full", true));
        Assert.Equal("east", Assert.Single(ExplorationRecovery.Rank(menu, solved)).Opportunity.Site);
    }

    [Fact]
    public void OneProposalAtATimeStillRotatesNewAndPreviouslyTestedSites()
    {
        SiteOpportunity[] options = [new(1, "a", "x", 1, true), new(2, "b", "y", 1, true)];
        SiteAttempt[] history = [new("a", "y", false)];
        var first = Assert.Single(ExplorationRecovery.Rank(options, history, limit: 1));
        Assert.Equal(SitePriority.NewSite, first.Priority);
        var next = ExplorationRecovery.Rank(options, history.Append(new("b", "y", false)), limit: 1);
        Assert.Equal(SitePriority.InventoryComparison, Assert.Single(next).Priority);
        var retried = ExplorationRecovery.Rank(options, [new("a", "x", false), new("b", "y", false)]);
        Assert.All(retried, p => Assert.Equal(SitePriority.FurtherTrial, p.Priority));
    }

    [Fact]
    public void TranslatedPatchReportsTheInteractionPointAndPrefersStrongMatches()
    {
        int[] pixels = [1, 2, 3, 4];
        var template = new InteractionSitePattern(pixels, 2, 1, 2);
        pixels[0] = 0;
        int[] frame = [
            1, 2, 0, 1, 2,
            3, 0, 0, 3, 4,
            0, 0, 0, 0, 0];
        var hits = template.Find(frame, 5, -4, -4, 9, 9, 75);
        Assert.Equal([new SiteMatch(4, 2, 100), new SiteMatch(1, 2, 75)], hits);
        Assert.Equal(hits[0], Assert.Single(template.Find(frame, 5, 0, 0, 4, 2, 75, 1)));
        Assert.Empty(template.Find(frame, 5, 0, 0, 3, 2));
        Assert.Empty(template.Find(frame, 5, 0, 0, 4, 1));
        Assert.Throws<ArgumentException>(() => new InteractionSitePattern([2, 2], 2, 0, 0));
        Assert.Throws<ArgumentException>(() => template.Find(frame, 4, 0, 0, 1, 1));
    }
}
