using WorkRestTimeBalancer.App.Diagnostics;
using WorkRestTimeBalancer.App.Tests.Support;
using Xunit;

namespace WorkRestTimeBalancer.App.Tests.Logic;

public sealed class DiagnosticsLogTest
{
    [Fact]
    public async Task LogPersistsAndSurvivesRestart()
    {
        var store = new FakeDiagnosticsStore();
        var log = new DiagnosticsLog(store, now: () => new DateTime(2026, 3, 4, 9, 0, 0));

        log.Record("старт");
        log.Record("пауза");
        await log.FlushAsync();

        Assert.Equal(["старт", "пауза"], store.Entries.Select(entry => entry.Message));

        var restored = new DiagnosticsLog(store);
        await restored.LoadAsync();
        Assert.Equal(["старт", "пауза"], restored.Entries.Select(entry => entry.Message));
    }

    [Fact]
    public async Task LogKeepsOnlyLastEntries()
    {
        var store = new FakeDiagnosticsStore();
        var log = new DiagnosticsLog(store, limit: 2, now: () => new DateTime(2026, 3, 4, 9, 0, 0));

        log.Record("1");
        log.Record("2");
        log.Record("3");
        await log.FlushAsync();

        Assert.Equal(["2", "3"], log.Entries.Select(entry => entry.Message));
        Assert.Equal(["2", "3"], store.Entries.Select(entry => entry.Message));
    }

    [Fact]
    public async Task ClearPersists()
    {
        var store = new FakeDiagnosticsStore
        {
            Entries = [new DiagnosticsEntry(new DateTime(2026, 3, 4), "старое")],
        };
        var log = new DiagnosticsLog(store);
        await log.LoadAsync();

        await log.ClearAsync();

        Assert.Empty(log.Entries);
        Assert.Empty(store.Entries);
    }
}
