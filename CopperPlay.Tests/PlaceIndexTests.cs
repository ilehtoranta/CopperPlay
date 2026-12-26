namespace CopperPlay.Tests;

public class PlaceIndexTests
{
    private static readonly string Key = new('A', 64);
    private static CourseFrame Scene(int seed)
    {
        var random = new Random(seed);
        var tiles = Enumerable.Range(0, 96).Select(_ => random.Next(1 << 24)).ToArray();
        return new(Enumerable.Range(0, 6144).Select(i => tiles[i / 768 * 12 + i % 96 / 8]).ToArray());
    }
    private static CourseFrame[] Road() => Enumerable.Range(0, 60).Select(Scene).ToArray();

    [Fact]
    public void VariableSpeedWithOcclusionAndChangedHud()
    {
        var index = new PlaceIndex(Key, Road());
        var query = new[] { 11, 12, 12, 15, 20, 22 }.Select(Scene).ToArray();
        foreach (var frame in query)
        {
            Array.Fill(frame.Pixels, 0, 0, 768);
            Array.Fill(frame.Pixels, 0xffffff, 96 * 32, 96 * 3);
        }
        var result = index.Locate(Key, query);
        Assert.Equal("suggestion", result.Status);
        Assert.Equal(22, result.Candidate);
    }

    [Fact]
    public void IdenticalBendsNeedDistinctApproaches()
    {
        var road = Road();
        Array.Copy(road, 15, road, 45, 2);
        var query = road[11..17];
        Assert.Equal(16, new PlaceIndex(Key, road).Locate(Key, query).Candidate);
        Array.Copy(road, 11, road, 41, 6);
        Assert.Equal("ambiguous", new PlaceIndex(Key, road).Locate(Key, query).Status);
    }

    [Fact]
    public void RejectsWrongScopeStationaryAndNovelScenes()
    {
        var road = Road();
        var index = new PlaceIndex(Key, road);
        Assert.Null(index.Locate(new string('B', 64), road).Candidate);
        Assert.Equal("short", index.Locate(Key, road[..4]).Status);
        Assert.Equal("weak", index.Locate(Key, Enumerable.Repeat(road[1], 6).ToArray()).Status);
        Assert.Equal("distant", index.Locate(Key, Enumerable.Range(100, 6).Select(Scene).ToArray()).Status);
    }
}
