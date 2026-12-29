using WorkRestTimeBalancer.App.Tests.Support;
using Xunit;

namespace WorkRestTimeBalancer.App.Tests.Logic;

public sealed class ClockTest
{
    [Fact]
    public void MovesWithWallClockWithoutSleep()
    {
        var clock = new SuspendingClock(new DateTime(2026, 3, 4, 9, 0, 0));
        Assert.Equal(new DateTime(2026, 3, 4, 9, 0, 0), clock.Now());
        clock.Advance(TimeSpan.FromMinutes(25));
        Assert.Equal(new DateTime(2026, 3, 4, 9, 25, 0), clock.Now());
    }

    [Fact]
    public void CatchesUpTimePassedWhileScreenLocked()
    {
        var clock = new SuspendingClock(new DateTime(2026, 3, 4, 9, 0, 0));
        clock.Sleep(TimeSpan.FromHours(2));
        Assert.Equal(new DateTime(2026, 3, 4, 11, 0, 0), clock.Now());
    }

    [Fact]
    public void WallClockRollbackDoesNotRewindRhythm()
    {
        var clock = new SuspendingClock(new DateTime(2026, 3, 4, 12, 0, 0));
        clock.Advance(TimeSpan.FromMinutes(5));
        clock.SetWallBack(TimeSpan.FromHours(2));
        Assert.Equal(new DateTime(2026, 3, 4, 12, 5, 0), clock.Now());
    }

    [Fact]
    public void RollbackAfterSleepDoesNotRewindReading()
    {
        var clock = new SuspendingClock(new DateTime(2026, 3, 4, 9, 0, 0));
        clock.Sleep(TimeSpan.FromHours(2));
        Assert.Equal(new DateTime(2026, 3, 4, 11, 0, 0), clock.Now());
        clock.SetWallBack(TimeSpan.FromHours(1));
        Assert.Equal(new DateTime(2026, 3, 4, 11, 0, 0), clock.Now());
    }
}
