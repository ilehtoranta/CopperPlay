namespace CopperPlay.Tests;

public class LandmarkForecastTests
{
    [Fact]
    public void SkipsTiesAndNeedsConsistentObservationsPerVisit()
    {
        var f = new LandmarkForecast([new(1, 8, "bridge", "bridge"), new(10, 14, "hill", "up")], 14);
        Assert.Null(f.Observe(new("suggestion", 1)));
        Assert.Null(f.Observe(new("ambiguous", 2)));
        Assert.Null(f.Observe(new("suggestion", 3)));
        Assert.Equal("hill", f.Observe(new("suggestion", 4))?.Next.Id);
        Assert.Null(f.Observe(new("suggestion", 5)));
        Assert.Throws<ArgumentException>(() => new LandmarkForecast([new(1, 4, "a", "L"), new(4, 7, "b", "R")], 7));
    }

    [Fact]
    public void AmbiguousMotionRunsRequireMoreHistoryAndNoGuessPastEnd()
    {
        MotionRun[] map = [new(0, 1, 60), new(10, -1, 60), new(20, -1, 90),
            new(30, 1, 60), new(40, -1, 60)];
        var right = new MotionRun(99, -1, 7);
        Assert.Null(MotionRunMap.Locate(map, [map[0]], right, false));
        Assert.Equal(-1, MotionRunMap.Locate(map, [map[0]], right, true)?.NextDirection);
        Assert.Equal(1, MotionRunMap.Locate(map, [map[0], map[1]], right, false)?.NextDirection);
        Assert.Null(MotionRunMap.Locate(map, map[..4], right, false)!.NextDirection);
        Assert.Null(MotionRunMap.Locate(map, [new(12, 1, 12)], right, true));
    }

    [Theory]
    [InlineData(2, 30)]
    [InlineData(4, 15)]
    public void SweepIndependentOfSpeed(int displacement, int frames)
    {
        var d = new MotionRunDetector();
        for (int i = 0; i < frames; i++)
            Assert.Equal(i == 3, d.Observe(i, displacement) != null);
        for (int i = 0; i < 3; i++) d.Observe(i + frames, 0);
        Assert.Equal(60, Assert.Single(d.Completed).Sweep);
    }

}
