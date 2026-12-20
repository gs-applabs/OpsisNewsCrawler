using OpsisNewsCrawler.Core;
using Xunit;

namespace OpsisNewsCrawler.Core.Tests;

public sealed class FeedRetryPolicyTests
{
    [Theory]
    [InlineData(int.MinValue, 30)]
    [InlineData(0, 30)]
    [InlineData(1, 30)]
    [InlineData(2, 60)]
    [InlineData(7, 1800)]
    [InlineData(int.MaxValue, 1800)]
    public void DelayIsBoundedForEntireIntegerRange(int failures, int seconds)
        => Assert.Equal(TimeSpan.FromSeconds(seconds), FeedRetryPolicy.Delay(failures));

    [Fact]
    public void RetryAfterCannotExceedCap()
        => Assert.Equal(TimeSpan.FromMinutes(30), FeedRetryPolicy.Delay(1, TimeSpan.FromDays(1)));
}
