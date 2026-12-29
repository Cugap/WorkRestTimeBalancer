using WorkRestTimeBalancer.Core;
using Xunit;

namespace WorkRestTimeBalancer.Core.Tests;

public sealed class WorkDayEventTest
{
    private static DateTime At(int hour, int minute = 0) =>
        new(2026, 3, 4, hour, minute, 0, DateTimeKind.Unspecified);

    [Fact]
    public void RestStarted_ByDefault_IsManual()
    {
        var message = WorkDayEvent.RestStarted(At(9, 25), RestKind.Short);

        Assert.Equal(RestStartCause.Manual, message.RestStartCause);
    }

    [Fact]
    public void RestStartCause_ParticipatesInEqualityHashCodeAndToString()
    {
        var manual = WorkDayEvent.RestStarted(
            At(9, 25),
            RestKind.Short,
            plannedDuration: TimeSpan.FromMinutes(3));
        var strict = WorkDayEvent.RestStarted(
            At(9, 25),
            RestKind.Short,
            plannedDuration: TimeSpan.FromMinutes(3),
            restStartCause: RestStartCause.Strict);

        Assert.NotEqual(manual, strict);
        Assert.NotEqual(manual.GetHashCode(), strict.GetHashCode());
        Assert.Contains("RestStartCause.strict", strict.ToString());
        Assert.Contains("RestStartCause.manual", manual.ToString());
        Assert.Equal(
            manual,
            WorkDayEvent.RestStarted(
                At(9, 25),
                RestKind.Short,
                plannedDuration: TimeSpan.FromMinutes(3),
                restStartCause: RestStartCause.Manual));
    }

    [Fact]
    public void EventsOtherThanRestStarted_HaveNoRestStartCause()
    {
        Assert.Null(WorkDayEvent.RestOffered(At(9, 25), RestKind.Short).RestStartCause);
        Assert.Null(WorkDayEvent.RestSkipped(At(9, 25), RestKind.Short).RestStartCause);
        Assert.Null(WorkDayEvent.RestPostponed(At(9, 25), RestKind.Short).RestStartCause);
        Assert.Null(WorkDayEvent.RestFinished(At(9, 28), RestKind.Short).RestStartCause);
        Assert.Null(WorkDayEvent.Started(At(9)).RestStartCause);
    }
}
