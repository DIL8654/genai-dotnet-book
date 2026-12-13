namespace AgentDesk.Tests;

public class RetryPolicyTests
{
    private readonly RetryPolicy _policy = new(5, 100, 1000);

    [Theory]
    [InlineData(0)]
    [InlineData(408)]
    [InlineData(429)]
    [InlineData(500)]
    [InlineData(503)]
    [InlineData(599)]
    public void FailuresThatCanGoAwayAreTransient(int status) => Assert.True(RetryPolicy.IsTransient(status));

    [Theory]
    [InlineData(400)]
    [InlineData(401)]
    [InlineData(403)]
    [InlineData(404)]
    [InlineData(422)]
    [InlineData(499)]
    [InlineData(600)]
    [InlineData(200)]
    [InlineData(-1)]
    public void AMistakeOfOursOrAnUnknownFailureWillRepeat(int status) => Assert.False(RetryPolicy.IsTransient(status));

    [Fact]
    public void TheWaitDoublesEachTime()
    {
        Assert.Equal(100, _policy.DelayMillis(1));
        Assert.Equal(200, _policy.DelayMillis(2));
        Assert.Equal(400, _policy.DelayMillis(3));
        Assert.Equal(800, _policy.DelayMillis(4));
    }

    [Fact]
    public void TheWaitNeverGoesAboveTheCap()
    {
        Assert.Equal(1000, _policy.DelayMillis(5));
        Assert.Equal(1000, _policy.DelayMillis(6));
    }

    [Fact]
    public void AHugeAttemptNumberDoesNotOverflow()
    {
        Assert.Equal(1000, _policy.DelayMillis(100));
        Assert.Equal(1000, _policy.DelayMillis(int.MaxValue));
    }

    [Fact]
    public void ACapBelowTheBaseWins() => Assert.Equal(200, new RetryPolicy(3, 500, 200).DelayMillis(1));

    [Fact]
    public void ThereIsNoWaitBeforeTheFirstCall()
    {
        Assert.Equal(0, _policy.DelayMillis(0));
        Assert.Equal(0, _policy.DelayMillis(-3));
    }
}
