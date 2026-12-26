namespace CopperPlay.Tests;

public sealed class BendProfileTests
{
    [Fact]
    public void ReachesTheSameBendAtDifferentPacesAndKeepsSubunitProgress()
    {
        var route = new BendProfile([(123, 0), (126, 12), (132, -12)]);
        Assert.Equal(0, route.Ahead(123.25, 0, 40));
        Assert.Null(route.Ahead(123.25, .0625, 43));
        Assert.Equal(12, route.Ahead(123.25, .0625, 44));
        Assert.Equal(12, route.Ahead(123.25, .125, 22));
        Assert.Equal(-12, route.Ahead(126, .125, 48));
        Assert.Null(route.Ahead(132, 1, 1));
    }

    [Fact]
    public void OnlyMajoritiesSurviveAndRetriesCannotChangeOldAdvice()
    {
        var fields = new List<(int, int)>
        {
            (1, 8), (1, 0), (1, 8), (2, 8), (2, 0),
            (3, -8), (3, -8), (3, 0), (3, 4), (4, 0)
        };
        var route = new BendProfile(fields);
        var reversed = new BendProfile(fields.AsEnumerable().Reverse());
        fields.Clear();
        foreach (var profile in new[] { route, reversed })
        {
            Assert.Equal(8, profile.Ahead(1, 0, 0));
            Assert.Null(profile.Ahead(2, 0, 0));
            Assert.Null(profile.Ahead(3, 0, 0));
            Assert.Equal(0, profile.Ahead(4, 0, 0));
        }
    }

    [Fact]
    public void EmptyAndOutOfCoursePreviewsNeverWrapToTheStart()
    {
        Assert.Null(new BendProfile([]).Ahead(0, 0, 0));
        var profile = new BendProfile([(0, 4), (int.MaxValue, -6)]);
        Assert.Equal(-6, profile.Ahead(int.MaxValue, .5, 1));
        Assert.Null(profile.Ahead(int.MaxValue, 1, 1));
        Assert.Null(profile.Ahead(0, double.MaxValue, 2));
    }

    [Fact]
    public void RejectsMalformedInputs()
    {
        Assert.Throws<ArgumentNullException>(() => new BendProfile(null!));
        Assert.Throws<ArgumentOutOfRangeException>(() => new BendProfile([(-1, 1)]));
        var course = new BendProfile([]);
        Assert.Throws<ArgumentOutOfRangeException>(() => course.Ahead(-.1, 0, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => course.Ahead(double.NaN, 0, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => course.Ahead(0, double.PositiveInfinity, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => course.Ahead(0, -.01, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => course.Ahead(0, 1, -1));
    }
}
