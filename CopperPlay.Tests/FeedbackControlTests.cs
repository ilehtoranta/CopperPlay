namespace CopperPlay.Tests;

public sealed class FeedbackControlTests
{
    [Theory]
    [InlineData(-64, 0, 0)]
    [InlineData(-52, 0, 0)]
    [InlineData(-76, 0, 0)]
    [InlineData(-77, 0, 1)]
    [InlineData(-51, 0, -1)]
    [InlineData(-12, -4, 0)]
    [InlineData(-42, -4, 1)]
    [InlineData(-86, 4, -1)]
    public void ReleasesAndCountersteersBeforeOvershoot(int position, double momentum, int expected)
    {
        var target = new PursuitTarget(-64, 14, 12);
        Assert.Equal(expected, target.Steer(position, momentum));
    }

    [Fact]
    public void RejectsInvalidObservationsAndAvoidsWrapping()
    {
        var target = new PursuitTarget(int.MaxValue, 0, 0);
        Assert.Equal(1, target.Steer(int.MinValue, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => target.Steer(0, double.NaN));
        Assert.Throws<InvalidOperationException>(() => new PursuitTarget(0, -1, 0).Steer(0, 0));
        Assert.Throws<InvalidOperationException>(() => new PursuitTarget(0, 1, -1).Steer(0, 0));
    }

    [Fact]
    public void HoldsUntilLevelChangesAndReleasesForExactInterval()
    {
        var control = new StepController(8, 3);
        int[] levels = [1, 1, 1, 2, 2, 2, 2, 1];
        int[] requests = [1, 0, -1, -1, -1, -1, -1, -1];
        Assert.Equal(new[] { 1, 1, 1, 0, 0, 0, -1, 0 }, levels.Zip(requests, control.Next));
    }

    [Fact]
    public void ForkPreservesPendingInputAndCooldownWithoutSharingThem()
    {
        var original = new StepController(3, 2);
        Assert.Equal(1, original.Next(0, 1));
        var pending = original.Fork();
        Assert.Equal(0, original.Next(1, -1));
        var releasing = original.Fork();
        Assert.Equal(0, original.Next(1, -1));
        Assert.Equal(-1, original.Next(1, -1));
        Assert.Equal(new[] { 1, 1, 0, 0, -1 }, Enumerable.Range(0, 5).Select(_ => pending.Next(0, -1)));
        Assert.Equal(new[] { 0, 1 }, Enumerable.Range(0, 2).Select(_ => releasing.Next(1, 1)));
        Assert.Equal(-1, original.Next(1, 1));
    }

    [Fact]
    public void MissingAcknowledgementCannotJamTheButton()
    {
        var control = new StepController(2, 1);
        Assert.Equal(new[] { 1, 1, 0, 1, 1, 0 }, Enumerable.Range(0, 6).Select(_ => control.Next(0, 1)));
        Assert.Throws<ArgumentOutOfRangeException>(() => control.Next(0, 2));
        Assert.Throws<ArgumentOutOfRangeException>(() => new StepController(0, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new StepController(1, 0));
    }
}
