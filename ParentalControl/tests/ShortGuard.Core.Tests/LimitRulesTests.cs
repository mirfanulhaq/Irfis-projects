using ShortGuard.Core.Detection;
using ShortGuard.Core.Policy;

namespace ShortGuard.Core.Tests;

public class LimitRulesTests
{
    private static readonly Platform P = Platform.YouTubeShorts;
    private static TimeSpan Min(double m) => TimeSpan.FromMinutes(m);

    [Fact]
    public void No_rule_means_unlimited()
    {
        var s = LimitRules.Evaluate(null, Min(500), TimeSpan.Zero);
        Assert.Equal(AccessState.Unlimited, s.State);
    }

    [Fact]
    public void Allowed_without_minutes_means_unlimited()
    {
        var s = LimitRules.Evaluate(PlatformLimit.Unlimited(P), Min(500), TimeSpan.Zero);
        Assert.Equal(AccessState.Unlimited, s.State);
    }

    [Fact]
    public void Not_allowed_is_always_blocked()
    {
        var s = LimitRules.Evaluate(PlatformLimit.Blocked(P), TimeSpan.Zero, Min(60));
        Assert.True(s.IsBlocked);
    }

    [Fact]
    public void Time_left_is_allowed_with_remaining()
    {
        var s = LimitRules.Evaluate(PlatformLimit.Minutes(P, 30), Min(10), TimeSpan.Zero);
        Assert.Equal(AccessState.Allowed, s.State);
        Assert.Equal(Min(20), s.Remaining);
    }

    [Theory]
    [InlineData(30)]   // exactly used up
    [InlineData(31)]   // over
    public void Used_up_is_blocked(double used)
    {
        var s = LimitRules.Evaluate(PlatformLimit.Minutes(P, 30), Min(used), TimeSpan.Zero);
        Assert.True(s.IsBlocked);
    }

    [Fact]
    public void Bonus_extends_the_limit()
    {
        var s = LimitRules.Evaluate(PlatformLimit.Minutes(P, 30), Min(35), Min(15));
        Assert.Equal(AccessState.Allowed, s.State);
        Assert.Equal(Min(10), s.Remaining);
    }

    [Fact]
    public void Zero_minutes_is_blocked()
    {
        Assert.True(LimitRules.Evaluate(PlatformLimit.Minutes(P, 0), TimeSpan.Zero, TimeSpan.Zero).IsBlocked);
    }

    [Theory]
    [InlineData(5.5, 4.9, 5)]   // crossed 5-minute point
    [InlineData(1.2, 0.9, 1)]   // crossed 1-minute point
    [InlineData(6.0, 0.5, 1)]   // jumped past both: most urgent wins
    [InlineData(4.0, 3.0, null)] // already below 5, not yet 1
    [InlineData(10, 9, null)]
    [InlineData(0.5, 0, null)]  // ran out: that is "blocked", not a warning
    public void Warnings_fire_once_when_crossing(double before, double after, int? expected)
    {
        Assert.Equal(expected, LimitRules.CrossedWarning(Min(before), Min(after)));
    }

    [Fact]
    public void Usage_day_changes_at_midnight()
    {
        var beforeMidnight = new DateTimeOffset(2026, 12, 11, 23, 59, 59, TimeSpan.FromHours(5));
        var afterMidnight = beforeMidnight.AddSeconds(2);
        Assert.Equal(new DateOnly(2026, 12, 11), LimitRules.UsageDay(beforeMidnight));
        Assert.Equal(new DateOnly(2026, 12, 12), LimitRules.UsageDay(afterMidnight));
    }
}
