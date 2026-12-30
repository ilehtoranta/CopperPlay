using CopperPlay.Survey;
using System.Text.Json;

namespace CopperPlay.Tests;

public class CheckpointExplorerTests
{
    sealed class Adapter(char scope = 'A') : ISurveyAdapter
    {
        public int Width => 192;
        public int Height => 112;
        public int Grid => 16;
        public string Scope => new(scope, 64);
        public string HorizontalMove(int direction) => direction < 0 ? "west" : "east";
        public string Guide(Sample s, Exit e, int attempt) => $"{s.State}/{e.Goal.Move}/{attempt}";
        public bool Tried(Sample s, Exit e, Sample child) => child.Input == e.Goal.Move;
    }

    static Scene Room(int id, int parent = -1)
    {
        var random = new Random(12);
        return new(id, parent, Enumerable.Range(0, 192 * 112).Select(_ => random.Next(0xffffff)).ToArray(),
            new(80, 56), true, "open", "", [new("Door", 128, 56, "enter", 100)]);
    }

    [Fact]
    public void CameraOnlyObservationsDoNotClaimArrivalsOrIssueOrders()
    {
        var explorer = new CheckpointExplorer(new Adapter());
        explorer.Map(Room(1) with { Safe = false });
        explorer.Map(Room(2, 1) with { Actor = null });
        Assert.Null(explorer.Pick(1, 2));
        Assert.All(explorer.Maps.SelectMany(m => m.Cells), c => Assert.Equal(0, c.Visits));
        Assert.Throws<ArgumentException>(() => explorer.Map(Room(3) with { Pixels = new int[192 * 112] }));
        Assert.Equal(2, explorer.Nodes.Count);
    }

    [Fact]
    public void TracksContiguousFramesAndIsolatesForks()
    {
        var explorer = new CheckpointExplorer(new Adapter());
        var first = explorer.Map(Room(1));
        Assert.Contains(first.Exits, e => e.Goal.Kind == "Frontier" && e.Goal.Move == "east");
        Assert.Equal(1, explorer.Map(Room(2, 1) with { Actor = new(128, 56) }).Area);
        Assert.DoesNotContain(explorer.Rank(), c => c.Exit.Goal.Kind == "Door");
        Assert.Equal(3, explorer.Map(Room(3, 1)).Area);
        Assert.Equal(3, explorer.Pick(1, 3)!.Id);
        Assert.Throws<ArgumentException>(() => explorer.Map(Room(3)));
    }

    [Fact]
    public void MatchedViewsKeepIndependentAttemptsAndRoundTrip()
    {
        var explorer = new CheckpointExplorer(new Adapter());
        explorer.Map(Room(1));
        explorer.Map(Room(2, 1) with { Input = "enter", Safe = false });
        explorer.Map(Room(3) with { State = "alternate" });
        Assert.Equal(explorer.Nodes[1].Exits[0].Key, explorer.Nodes[3].Exits[0].Key);
        Assert.DoesNotContain(explorer.Rank(), c => c.Source.Id == 1 && c.Exit.Goal.Kind == "Door");
        var ticket = explorer.Pick(2, 3)!;
        Assert.Equal("alternate/enter/0", ticket.Aim);
        explorer.Record(ticket);
        var archive = JsonSerializer.Deserialize<SurveyArchive>(JsonSerializer.Serialize(explorer.Save()))!;
        var restored = CheckpointExplorer.Restore(new Adapter(), archive);
        Assert.Equal(ticket, Assert.Single(restored.Orders));
        Assert.Equal(explorer.Pick(3, 4), restored.Pick(3, 4));
        Assert.DoesNotContain(restored.Rank(), c => c.Source.Id == 3);
        Assert.Throws<ArgumentException>(() => CheckpointExplorer.Restore(new Adapter('B'), archive));
    }
}
