using System.Text.Json;
using Avalonia.Headless.XUnit;
using WorkRestTimeBalancer.App.Session;
using WorkRestTimeBalancer.App.Tests.Support;
using WorkRestTimeBalancer.App.ViewModels;
using WorkRestTimeBalancer.Core;
using Xunit;

namespace WorkRestTimeBalancer.App.Tests.Views;

public sealed class TransferTest
{
    private FakeClock _clock = new(new DateTime(2026, 3, 4, 9, 0, 0));
    private FakeDocumentStore _store = new();
    private WorkDaySession _session = null!;
    private FakeFileGateway _gateway = null!;
    private ManualTimerFactory _timers = new();
    private ShellViewModel _shell = null!;
    private ShellHarness _harness = null!;

    private static DateTime At(int hour, int minute = 0) =>
        new(2026, 3, 4, hour, minute, 0);

    private static PersistedDocument ForeignDocument() => new(
        settings: RhythmSettings.Defaults with
        {
            ShortRestInterval = TimeSpan.FromMinutes(30),
            NotificationsEnabled = false,
        },
        journal:
        [
            WorkDayEvent.Started(At(8)),
            WorkDayEvent.Finished(At(12), WorkDayFinishReason.Manual),
        ]);

    private static string OutOfRangeDocument() => new PersistedDocument(
        settings: RhythmSettings.Defaults with
        {
            ShortRestInterval = TimeSpan.FromMinutes(10),
        },
        journal: Array.Empty<WorkDayEvent>()).ToJsonString();

    private async Task<ShellHarness> PumpAppAsync(string? picked = null)
    {
        _clock = new FakeClock(At(9));
        _store = new FakeDocumentStore();
        _session = await WorkDaySession.RestoreAsync(_store);
        _gateway = new FakeFileGateway(picked: picked);
        _timers = new ManualTimerFactory();
        _shell = new ShellViewModel(
            _session,
            clock: _clock,
            timers: _timers,
            fileGateway: _gateway);
        _harness = await ShellHarness.OpenAsync(_shell, _timers);
        return _harness;
    }

    private async Task TapAsync(string key)
    {
        await _harness.TapAsync(key);
        await _harness.PumpAsync(TimeSpan.FromMilliseconds(400));
        await _harness.PumpAsync(TimeSpan.FromSeconds(1));
    }

    private async Task OpenSettingsAsync() => await TapAsync("open-settings-screen");

    [AvaloniaFact]
    public async Task ExportSavesDocumentAndRecordsItInJournal()
    {
        using var h = await PumpAppAsync();
        await TapAsync("command-start");
        await OpenSettingsAsync();

        await TapAsync("settings-export");

        Assert.Single(_gateway.Saved);
        var exported = PersistedDocument.FromJsonString(_gateway.Saved.Single());
        Assert.Equal(RhythmSettings.Defaults, exported.Settings);
        Assert.Equal([WorkDayEvent.Started(At(9))], exported.Journal);
        Assert.Null(exported.Day);

        Assert.NotNull(_store.Document);
        Assert.Equal(
            [WorkDayEvent.Started(At(9)), WorkDayEvent.DataExported(At(9))],
            PersistedDocument.FromJsonString(_store.Document!).Journal);
    }

    [AvaloniaFact]
    public async Task ImportAfterConfirmationReplacesSettingsAndJournal()
    {
        var foreign = ForeignDocument();
        using var h = await PumpAppAsync(picked: foreign.ToJsonString());
        await TapAsync("command-start");
        _clock.Advance(TimeSpan.FromMinutes(25));
        await h.PumpAsync(TimeSpan.FromSeconds(1));
        var offered = _session.Engine.Snapshot(_clock.Now());
        Assert.Equal(WorkDayPhase.RestOffered, offered.Phase);

        await OpenSettingsAsync();
        await TapAsync("settings-import");

        Assert.True(h.IsVisible("import-confirmation"));
        Assert.Equal(1, _gateway.Picks);

        await TapAsync("import-confirm");

        var snapshot = _session.Engine.Snapshot(_clock.Now());
        Assert.Equal(foreign.Settings, snapshot.Settings);
        Assert.Equal(
            foreign.Journal.Append(WorkDayEvent.DataImported(At(9, 25))),
            snapshot.Events);
        Assert.Equal(WorkDayPhase.RestOffered, snapshot.Phase);
        Assert.Equal(offered.RestKind, snapshot.RestKind);
        Assert.Equal(offered.StartedAt, snapshot.StartedAt);

        Assert.NotNull(_store.Document);
        var stored = PersistedDocument.FromJsonString(_store.Document!);
        Assert.Equal(foreign.Settings, stored.Settings);
        Assert.Equal(snapshot.Events, stored.Journal);
        Assert.NotNull(stored.Day);
    }

    [AvaloniaFact]
    public async Task CancellingConfirmationChangesNothing()
    {
        using var h = await PumpAppAsync(picked: ForeignDocument().ToJsonString());
        await TapAsync("command-start");
        await OpenSettingsAsync();
        var before = _session.Engine.Document();
        var storedBefore = _store.Document;

        await TapAsync("settings-import");
        await TapAsync("import-cancel");

        Assert.Equal(before, _session.Engine.Document());
        Assert.Equal(storedBefore, _store.Document);
    }

    [AvaloniaFact]
    public async Task CorruptFileShowsReasonAndChangesNothing()
    {
        using var h = await PumpAppAsync(picked: "{\"formatVersion\":1,\"settings\":");
        await TapAsync("command-start");
        await OpenSettingsAsync();
        var before = _session.Engine.Document();
        var storedBefore = _store.Document;

        await TapAsync("settings-import");

        Assert.True(h.IsVisible("settings-transfer-error"));
        Assert.False(h.IsVisible("import-confirmation"));
        Assert.Equal(before, _session.Engine.Document());
        Assert.Equal(storedBefore, _store.Document);
    }

    [AvaloniaFact]
    public async Task OutOfRangeSettingsInFileAreRejectedWithoutDataLoss()
    {
        using var h = await PumpAppAsync(picked: OutOfRangeDocument());
        await TapAsync("command-start");
        await OpenSettingsAsync();
        var before = _session.Engine.Document();
        var storedBefore = _store.Document;

        await TapAsync("settings-import");

        Assert.True(h.IsVisible("settings-transfer-error"));
        Assert.False(h.IsVisible("import-confirmation"));
        Assert.Equal(before, _session.Engine.Document());
        Assert.Equal(storedBefore, _store.Document);
    }

    [AvaloniaFact]
    public async Task ForeignVersionFileIsRejectedWithoutDataLoss()
    {
        var payload = JsonSerializer.Serialize(new
        {
            formatVersion = PersistedDocument.FormatVersion + 1,
            settings = new Dictionary<string, object?>(),
            journal = Array.Empty<object?>(),
        });
        using var h = await PumpAppAsync(picked: payload);
        await TapAsync("command-start");
        await OpenSettingsAsync();
        var before = _session.Engine.Document();
        var storedBefore = _store.Document;

        await TapAsync("settings-import");

        Assert.True(h.IsVisible("settings-transfer-error"));
        Assert.Equal(before, _session.Engine.Document());
        Assert.Equal(storedBefore, _store.Document);
    }

    [AvaloniaFact]
    public async Task CancellingFilePickChangesNothing()
    {
        using var h = await PumpAppAsync();
        await TapAsync("command-start");
        await OpenSettingsAsync();
        var before = _session.Engine.Document();

        await TapAsync("settings-import");

        Assert.Equal(1, _gateway.Picks);
        Assert.False(h.IsVisible("import-confirmation"));
        Assert.False(h.IsVisible("settings-transfer-error"));
        Assert.Equal(before, _session.Engine.Document());
    }
}
