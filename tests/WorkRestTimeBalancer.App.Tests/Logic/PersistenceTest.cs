using WorkRestTimeBalancer.App.Session;
using WorkRestTimeBalancer.App.Tests.Support;
using WorkRestTimeBalancer.Core;
using Xunit;

namespace WorkRestTimeBalancer.App.Tests.Logic;

public sealed class PersistenceTest
{
    private static DateTime At(int hour, int minute = 0) => new(2026, 3, 4, hour, minute, 0);

    [Fact]
    public async Task RestoresEngineFromSavedDocument()
    {
        var store = new FakeDocumentStore();
        var first = await WorkDaySession.RestoreAsync(store);
        first.Engine.StartWorkDay(At(9));
        await first.SaveAsync();

        var second = await WorkDaySession.RestoreAsync(store);

        Assert.False(second.PersistenceBlocked);
        var snapshot = second.Engine.Snapshot(At(9, 10));
        Assert.Equal(WorkDayPhase.Running, snapshot.Phase);
        Assert.Equal(TimeSpan.FromMinutes(15), snapshot.UntilNextRest);
        Assert.Equal(RhythmSettings.Defaults, snapshot.Settings);
    }

    [Fact]
    public async Task SettingsChangedInSessionSurviveRestart()
    {
        var store = new FakeDocumentStore();
        var first = await WorkDaySession.RestoreAsync(store);
        first.Engine.UpdateSettings(
            At(9),
            RhythmSettings.Defaults with { ShortRestInterval = TimeSpan.FromMinutes(30) });
        await first.SaveAsync();

        var second = await WorkDaySession.RestoreAsync(store);

        Assert.Equal(
            TimeSpan.FromMinutes(30),
            second.Engine.Snapshot(At(9, 1)).Settings.ShortRestInterval);
    }

    [Fact]
    public async Task EmptyStoreGivesNewDayWithoutWritesUntilSaved()
    {
        var store = new FakeDocumentStore();
        var session = await WorkDaySession.RestoreAsync(store);

        Assert.False(session.PersistenceBlocked);
        Assert.Equal(WorkDayPhase.NotStarted, session.Engine.Snapshot(At(9)).Phase);
        Assert.Equal(0, store.Writes);
        await session.SaveAsync();
        Assert.Equal(1, store.Writes);
    }

    [Fact]
    public async Task CorruptDocumentIsNotAppliedOrOverwritten()
    {
        var store = new FakeDocumentStore("{это не документ");
        var session = await WorkDaySession.RestoreAsync(store);

        Assert.True(session.PersistenceBlocked);
        Assert.Equal(WorkDayPhase.NotStarted, session.Engine.Snapshot(At(9)).Phase);

        session.Engine.StartWorkDay(At(9));
        await session.SaveAsync();

        Assert.Equal("{это не документ", store.Document);
        Assert.Equal(0, store.Writes);
    }

    [Fact]
    public async Task ForeignVersionDocumentIsNotAppliedOrOverwritten()
    {
        const string payload = "{\"formatVersion\":99,\"settings\":{},\"journal\":[]}";
        var store = new FakeDocumentStore(payload);
        var session = await WorkDaySession.RestoreAsync(store);

        Assert.True(session.PersistenceBlocked);
        await session.SaveAsync();
        Assert.Equal(payload, store.Document);
    }

    [Fact]
    public async Task SaveWritesStateAfterEachChange()
    {
        var store = new FakeDocumentStore();
        var session = await WorkDaySession.RestoreAsync(store);

        session.Engine.StartWorkDay(At(9));
        await session.SaveAsync();
        session.Engine.Pause(At(9, 10));
        await session.SaveAsync();

        var saved = PersistedDocument.FromJsonString(store.Document!);
        Assert.Equal(
            [WorkDayEventType.WorkDayStarted, WorkDayEventType.WorkDayPaused],
            saved.Journal.Select(message => message.Type));
        Assert.Equal(WorkDayPhase.Paused, saved.Day?.Phase);
    }
}
