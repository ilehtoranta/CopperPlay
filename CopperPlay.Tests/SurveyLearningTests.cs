using CopperPlay.Survey;
using System.Text.Json;

namespace CopperPlay.Tests;

public class SurveyLearningTests
{
    const int W = 128, H = 80;
    static readonly string Scope = new('A', 64);
    static Sample Node(int id, int parent = -1) =>
        new(id, parent, id, 0, 0, new(18, 30), true, "", "go", []);

    static int[] Picture(int offset = 0, bool item = true, int seed = 41)
    {
        var random = new Random(seed);
        var world = Enumerable.Range(0, 160 * H).Select(_ => random.Next(16)).ToArray();
        if (item)
            for (int y = 22; y < 28; y++)
            for (int x = 26; x < 32; x++) world[y * 160 + x] = (x + y) % 2 + 80;
        return Enumerable.Range(0, W * H).Select(i => world[i / W * 160 + i % W + offset]).ToArray();
    }

    sealed class Adapter : IInteractionAdapter
    {
        public int Width => W;
        public int Height => H;
        public int Grid => 16;
        public string Scope => SurveyLearningTests.Scope;
        public string? HorizontalMove(int direction) => null;
        public string Guide(Sample s, Exit e, int attempt) => e.Goal.Move;
        public bool Tried(Sample s, Exit e, Sample child) => child.Input == e.Goal.Move;
        public IEnumerable<InteractionAction> Actions(Sample n, ObjectPatch p, IReadOnlyList<HudReading> hud)
            => [new("touch", 3)];
    }

    [Fact]
    public void ReidentifiesShiftedCropsButKeepsDistinctStatesAndObservedDirections()
    {
        var g = new WorldGraph(W, H, 16);
        g.Observe(Node(1), g.Describe(Picture()), "first");
        var p = g.Observe(Node(2, 1) with { Safe = false }, g.Describe(Picture(4)), "second");
        Assert.Equal(1, p.Place);
        Assert.Equal(4, p.X);
        Assert.True(g.Visited(2, 14, 30, "first"));
        Assert.False(g.Visited(2, 14, 30, "second"));
        Assert.False(Assert.Single(g.Edges).Safe);
        Assert.Equal(3, g.Observe(Node(3, 2), g.Describe(Picture(seed: 9)), "first").Place);
        Assert.DoesNotContain(g.Edges, e => e.From == 3 && e.To == 1);
    }

    [Fact]
    public void BlankAndAmbiguousViewsDoNotBridgeBranches()
    {
        var g = new WorldGraph(W, H, 16);
        var empty = g.Describe(new int[W * H]);
        g.Observe(Node(2, 1), empty, "");
        g.Observe(Node(1), empty, "");
        Assert.Equal(2, g.Places);
        Assert.Equal(2, Assert.Single(g.Edges).Destination);
        VisualAnchor[] Marks(int k) => Enumerable.Range(0, 6)
            .Select(i => new VisualAnchor((ulong)(k + i), 8 + i % 3 * 44, 8 + i / 3 * 50)).ToArray();
        g.Observe(Node(3), Marks(1), "");
        g.Observe(Node(4), Marks(21), "");
        Assert.Equal(5, g.Observe(Node(5), [..Marks(1), ..Marks(21)], "").Place);
    }

    [Fact]
    public void OverlapsRequireTwoDistinctConsistentViewsAndWithdrawOnConflict()
    {
        var g = new WorldGraph(W, H, 16);
        for (int i = 1; i <= 3; i++)
            g.Observe(Node(i) with { Area = 1, X = 16 * i }, g.Describe(Picture(seed: i)), "state");
        g.Observe(Node(4) with { X = 0 }, g.Describe(Picture(seed: 1)), "other");
        g.Observe(Node(5) with { Area = 4, X = 0 }, g.Describe(Picture(seed: 1)), "other");
        Assert.Empty(g.Overlaps);
        g.Observe(Node(6) with { Area = 4, X = 16 }, g.Describe(Picture(seed: 2)), "other");
        Assert.Equal(new MapOverlap(1, 4, -16, 0, 2), Assert.Single(g.Overlaps));
        Assert.True(g.Visited(4, 50, 30, "state"));
        g.Observe(Node(7) with { Area = 4, X = 22 }, g.Describe(Picture(seed: 3)), "other");
        Assert.Empty(g.Overlaps);
        Assert.False(g.Visited(4, 50, 30, "state"));
    }

    [Fact]
    public void RequiresPersistenceOnSameBranchEvenWhenImportedInReverseOrder()
    {
        var state = new ObservableState();
        HudReading[] Read(int slot, int level) =>
            [HudReading.Slot("hand", [slot], 1), HudReading.Meter("bar", [level], 1, x => x > 0)];
        state.Observe(3, 2, Read(1, 1));
        state.Observe(2, 1, Read(1, 1));
        state.Observe(4, 1, Read(2, 0));
        Assert.Empty(state.Changes);
        state.Observe(1, -1, Read(1, 0));
        var change = Assert.Single(state.Changes);
        Assert.Equal(ChannelKind.Meter, change.To.Kind);
        Assert.Equal(state.Context(1), state.Context(2));
        state.Observe(5, 4, Read(1, 0));
        Assert.Single(state.Changes);
        state.Observe(6, 4, Read(2, 0));
        Assert.Equal(4, state.Changes.Last().After);
        Assert.Equal(4, HudReading.Tiles("panel", new int[9], 3, 2).Count());
    }

    [Fact]
    public void RestrictsDetectionToAlignedOverlap()
    {
        var g = new WorldGraph(W, H, 16);
        var sample = Node(2, 1) with { Area = 1, X = 4 };
        var obs = SurveyObservation.Capture(g, sample, Picture(4), W, [], Node(1), Picture());
        Assert.Equal(24, Assert.Single(obs.Objects).Position.X);
        Assert.Empty(SurveyObservation.Capture(g, sample, Picture(4), W, [], Node(1), Picture(item: false)).Objects);
        Assert.Empty(SurveyObservation.Capture(g, Node(2, 1), Picture(), W, [], Node(1), Picture()).Objects);
        Assert.Throws<ArgumentException>(() => SurveyObservation.Capture(g, sample, Picture(), W, [], Node(7), Picture()));
    }

    [Fact]
    public void ReplaysControlledExperimentAndRestoresContextSpecificChoices()
    {
        var survey = new CheckpointExplorer(new Adapter());
        var learner = new InteractionExplorer(survey);
        var scene = Picture();
        survey.Add(Node(0));
        for (int i = 1; i <= 3; i++)
        {
            var n = Node(i, 0) with { Area = 0 };
            survey.Add(n);
            learner.Observe(SurveyObservation.Capture(learner.World, n, scene, W,
                [HudReading.Slot("hand", [i == 3 ? 1 : 0], 1)], Node(0), scene));
        }
        var first = learner.Select()!;
        Assert.Equal(1, first.Source.Id);
        var study = new ObjectStudy(Scope, "map", W, H, ["touch"], 3);
        study.Observe(Scope, new(1, "origin", new("map", ["empty"]), 0, 0), new("map", new(0, 0), []), scene, Picture());
        ObjectProbe probe = new(new("touch", [], [new(["touch"], 4, 0, 0), new([], 3, 0, 0)]), 0);
        var runs = new List<bool>();
        ObjectTrace Simulate(int id, InputSegment[] inputs)
        {
            bool touch = inputs[0].Held.Length > 0;
            runs.Add(touch);
            var view = new CheckpointView("map", [touch ? "item" : "empty"]);
            var pixels = Picture(item: !touch);
            return new(new("origin", [touch ? "a" : "b", touch ? "c" : "d"], view, view), pixels, pixels);
        }
        var result = learner.Probe(first, study, scene, new(4, 100, 4, 1), [probe], Simulate);
        Assert.Equal(ObjectEffect.Linked, result!.Effect);
        Assert.Equal([true, false, true, false], runs);
        survey.Record(learner.TicketFor(first, 1, 3));
        var archive = JsonSerializer.Deserialize<LearningArchive>(JsonSerializer.Serialize(learner.Save()))!;
        var restored = InteractionExplorer.Restore(survey, archive);
        Assert.Equal(3, restored.Pick(2, 3)!.Id);
        Assert.Equal(ObjectEffect.Linked, Assert.Single(restored.Evidence).Effect);
        Assert.Throws<InvalidDataException>(() => InteractionExplorer.Restore(survey, archive with { Scope = new('B', 64) }));
    }
}
