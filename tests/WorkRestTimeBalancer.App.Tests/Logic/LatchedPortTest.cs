using WorkRestTimeBalancer.App.Ports;
using Xunit;

namespace WorkRestTimeBalancer.App.Tests.Logic;

public sealed class LatchedPortTest
{
    [Fact]
    public async Task CallsPortOnlyWhenDecisionChanges()
    {
        var calls = new List<bool>();
        var latch = new LatchedPort(
            enabled => { calls.Add(enabled); return Task.CompletedTask; },
            (_, _) => { });

        await latch.SetAsync(false);
        await latch.SetAsync(false);
        await latch.SetAsync(true);
        await latch.SetAsync(true);

        Assert.Equal([false, true], calls);
    }

    [Fact]
    public async Task ForceRepeatsSameDecision()
    {
        var calls = new List<bool>();
        var latch = new LatchedPort(
            enabled => { calls.Add(enabled); return Task.CompletedTask; },
            (_, _) => { });

        await latch.SetAsync(true);
        await latch.SetAsync(true, force: true);

        Assert.Equal([true, true], calls);
    }

    [Fact]
    public async Task ReleaseDisablesOnlyEnabledPort()
    {
        var calls = new List<bool>();
        var latch = new LatchedPort(
            enabled => { calls.Add(enabled); return Task.CompletedTask; },
            (_, _) => { });

        await latch.ReleaseAsync();
        await latch.SetAsync(true);
        await latch.ReleaseAsync();
        await latch.ReleaseAsync();

        Assert.Equal([true, false], calls);
    }

    [Fact]
    public async Task InitialFalseIsNotSent()
    {
        var calls = new List<bool>();
        var latch = new LatchedPort(
            enabled => { calls.Add(enabled); return Task.CompletedTask; },
            (_, _) => { },
            initial: false);

        await latch.SetAsync(false);
        await latch.ReleaseAsync();

        Assert.Empty(calls);
    }

    [Fact]
    public async Task InitialUnknownAppliesFirstSnapshot()
    {
        var calls = new List<bool>();
        var latch = new LatchedPort(
            enabled => { calls.Add(enabled); return Task.CompletedTask; },
            (_, _) => { });

        await latch.SetAsync(false);

        Assert.Equal([false], calls);
    }

    [Fact]
    public async Task PortErrorDoesNotThrowOrRollbackLatch()
    {
        var errors = new List<Exception>();
        var calls = new List<bool>();
        var latch = new LatchedPort(
            enabled =>
            {
                calls.Add(enabled);
                throw new InvalidOperationException("нет канала");
            },
            (_, error) => errors.Add(error));

        await latch.SetAsync(true);
        await latch.SetAsync(true);

        Assert.Equal([true], calls);
        Assert.Single(errors);
        Assert.True(latch.State);
    }
}
