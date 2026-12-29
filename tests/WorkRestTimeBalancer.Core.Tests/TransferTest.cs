using System.Text.Json.Nodes;
using WorkRestTimeBalancer.Core;
using Xunit;

namespace WorkRestTimeBalancer.Core.Tests;

public sealed class TransferTest
{
    /// <summary>Файловый порт в памяти: тесты не открывают системных диалогов.</summary>
    private sealed class FakeGateway : DocumentFileGateway
    {
        public FakeGateway(string? picked = null, bool saveSucceeds = true)
        {
            Picked = picked;
            SaveSucceeds = saveSucceeds;
        }

        /// <summary>Что вернёт выбор файла; null — пользователь отменил выбор.</summary>
        public string? Picked { get; set; }

        /// <summary>false — пользователь отменил сохранение.</summary>
        public bool SaveSucceeds { get; set; }

        public List<(string Contents, string Name)> Saved { get; } = new();

        public int Picks { get; private set; }

        public Task<bool> SaveAsync(string contents, string suggestedName)
        {
            Saved.Add((contents, suggestedName));
            return Task.FromResult(SaveSucceeds);
        }

        public Task<string?> PickAsync()
        {
            Picks++;
            return Task.FromResult(Picked);
        }
    }

    private static DateTime At(int hour, int minute = 0) =>
        new(2026, 3, 4, hour, minute, 0, DateTimeKind.Unspecified);

    /// <summary>
    /// Документ «из файла» с подменённым интервалом короткого отдыха: интерфейс
    /// таких значений не даёт, но подсунуть их в JSON можно.
    /// </summary>
    private static string DocumentWith(TimeSpan? shortRestInterval = null) =>
        new PersistedDocument(
            settings: RhythmSettings.Defaults with
            {
                ShortRestInterval = shortRestInterval ?? TimeSpan.FromMinutes(25),
            },
            journal: Array.Empty<WorkDayEvent>()).ToJsonString();

    [Fact]
    public async Task Export_WritesSettingsAndJournalAsOneVersionedDocument()
    {
        var engine = new WorkDayEngine();
        engine.StartWorkDay(At(9));
        var gateway = new FakeGateway();
        var transfer = new DocumentTransfer(engine, gateway);

        var outcome = await transfer.ExportAsync(At(9, 10));

        Assert.IsType<ExportSaved>(outcome);
        Assert.Single(gateway.Saved);
        Assert.EndsWith(".json", gateway.Saved.Single().Name, StringComparison.Ordinal);

        var json = JsonNode.Parse(gateway.Saved.Single().Contents)!.AsObject();
        Assert.Equal(PersistedDocument.FormatVersion, json["formatVersion"]!.GetValue<int>());
        Assert.False(json.ContainsKey("day"));

        var exported = PersistedDocument.FromJsonString(gateway.Saved.Single().Contents);
        Assert.Equal(RhythmSettings.Defaults, exported.Settings);
        Assert.Equal(new[] { WorkDayEvent.Started(At(9)) }, exported.Journal);
    }

    [Fact]
    public async Task Export_CancelledSaveDoesNotWriteExportEvent()
    {
        var engine = new WorkDayEngine();
        engine.StartWorkDay(At(9));
        var gateway = new FakeGateway(saveSucceeds: false);
        var transfer = new DocumentTransfer(engine, gateway);

        var outcome = await transfer.ExportAsync(At(9, 10));

        Assert.IsType<ExportCancelled>(outcome);
        Assert.Single(gateway.Saved);
        Assert.Equal(new[] { WorkDayEvent.Started(At(9)) }, engine.Snapshot(At(9, 10)).Events);
    }

    [Fact]
    public async Task Import_ReplacesSettingsAndJournal_FixingImportMoment()
    {
        var engine = new WorkDayEngine();
        engine.StartWorkDay(At(9));
        var imported = new PersistedDocument(
            settings: RhythmSettings.Defaults with
            {
                ShortRestInterval = TimeSpan.FromMinutes(30),
            },
            journal: new[]
            {
                WorkDayEvent.Started(At(8)),
                WorkDayEvent.Finished(At(12), WorkDayFinishReason.Manual),
            });
        var transfer = new DocumentTransfer(
            engine,
            new FakeGateway(picked: imported.ToJsonString()));

        var selection = await transfer.SelectImportAsync();

        Assert.IsType<ImportRead>(selection);
        Assert.Equal(RhythmSettings.Defaults, engine.Snapshot(At(9, 10)).Settings);

        transfer.ApplyImport(At(9, 10), ((ImportRead)selection).Document);

        var snapshot = engine.Snapshot(At(9, 10));
        Assert.Equal(TimeSpan.FromMinutes(30), snapshot.Settings.ShortRestInterval);
        Assert.Equal(
            imported.Journal.Concat(new[] { WorkDayEvent.DataImported(At(9, 10)) }),
            snapshot.Events);
    }

    [Fact]
    public async Task Import_DoesNotChangeRunningWorkDay()
    {
        var engine = new WorkDayEngine();
        engine.StartWorkDay(At(9));
        engine.Snapshot(At(9, 10));
        var before = engine.Snapshot(At(9, 10));
        var imported = new PersistedDocument(
            settings: RhythmSettings.Defaults with
            {
                ShortRestDuration = TimeSpan.FromMinutes(5),
            },
            journal: new[] { WorkDayEvent.Started(At(8)) });
        var transfer = new DocumentTransfer(engine, new FakeGateway());

        transfer.ApplyImport(At(9, 10), imported);

        var after = engine.Snapshot(At(9, 10));
        Assert.Equal(WorkDayPhase.Running, after.Phase);
        Assert.Equal(before.StartedAt, after.StartedAt);
        Assert.Equal(before.UntilNextRest, after.UntilNextRest);
        Assert.Equal(TimeSpan.FromMinutes(5), after.Settings.ShortRestDuration);
    }

    [Fact]
    public async Task Import_DoesNotChangeOfferedRestOrRunningRest()
    {
        var engine = new WorkDayEngine();
        engine.StartWorkDay(At(9));
        engine.Snapshot(At(9, 25));
        var offered = engine.Snapshot(At(9, 25));
        Assert.Equal(WorkDayPhase.RestOffered, offered.Phase);
        var imported = new PersistedDocument(
            settings: RhythmSettings.Defaults with
            {
                ShortRestInterval = TimeSpan.FromMinutes(20),
                ShortRestDuration = TimeSpan.FromMinutes(5),
            },
            journal: new[] { WorkDayEvent.Started(At(8)) });
        var transfer = new DocumentTransfer(engine, new FakeGateway());

        transfer.ApplyImport(At(9, 25), imported);

        var stillOffered = engine.Snapshot(At(9, 25));
        Assert.Equal(WorkDayPhase.RestOffered, stillOffered.Phase);
        Assert.Equal(offered.RestKind, stillOffered.RestKind);
        Assert.Equal(offered.RemainingPostponements, stillOffered.RemainingPostponements);

        engine.StartRest(At(9, 25));
        var resting = engine.Snapshot(At(9, 26));
        Assert.Equal(WorkDayPhase.Resting, resting.Phase);

        transfer.ApplyImport(At(9, 26), imported);

        var stillResting = engine.Snapshot(At(9, 26));
        Assert.Equal(WorkDayPhase.Resting, stillResting.Phase);
        Assert.Equal(resting.RestKind, stillResting.RestKind);
        Assert.Equal(resting.RemainingRest, stillResting.RemainingRest);
    }

    [Fact]
    public async Task Import_DoesNotTakeDayStateFromFile()
    {
        var other = new WorkDayEngine();
        other.StartWorkDay(At(9));
        other.Snapshot(At(9, 10));
        var imported = other.Document();
        Assert.NotNull(imported.Day);

        var engine = new WorkDayEngine();
        var transfer = new DocumentTransfer(engine, new FakeGateway());

        transfer.ApplyImport(At(9), imported);

        Assert.Equal(WorkDayPhase.NotStarted, engine.Snapshot(At(9)).Phase);
    }

    [Fact]
    public async Task Import_OtherVersionFileRejectedWithoutChangingData()
    {
        var engine = new WorkDayEngine();
        engine.StartWorkDay(At(9));
        engine.Snapshot(At(9, 10));
        var before = engine.Document();
        var gateway = new FakeGateway(
            picked: $"{{\"formatVersion\":{PersistedDocument.FormatVersion + 1},\"settings\":{{}},\"journal\":[]}}");
        var transfer = new DocumentTransfer(engine, gateway);

        var outcome = await transfer.SelectImportAsync();

        Assert.IsType<ImportRejected>(outcome);
        var rejected = (ImportRejected)outcome;
        Assert.Equal(DocumentRejection.UnsupportedVersion, rejected.Rejection);
        Assert.NotEmpty(rejected.Message);
        Assert.Equal(before, engine.Document());
    }

    [Fact]
    public async Task Import_SettingsOutOfRangeFileRejected()
    {
        var engine = new WorkDayEngine();
        engine.StartWorkDay(At(9));
        engine.Snapshot(At(9, 10));
        var before = engine.Document();
        var transfer = new DocumentTransfer(
            engine,
            new FakeGateway(picked: DocumentWith(shortRestInterval: TimeSpan.FromMinutes(10))));

        var outcome = await transfer.SelectImportAsync();

        Assert.IsType<ImportRejected>(outcome);
        var rejected = (ImportRejected)outcome;
        Assert.Equal(DocumentRejection.InvalidSettings, rejected.Rejection);
        // Сообщение называет правило, а не только факт отказа.
        Assert.Contains("20 до 30 минут", rejected.Message);
        Assert.Equal(before, engine.Document());
    }

    [Fact]
    public void Engine_RejectsImportWithSettingsOutOfRange()
    {
        var engine = new WorkDayEngine();
        engine.StartWorkDay(At(9));
        var before = engine.Document();
        var imported = new PersistedDocument(
            settings: RhythmSettings.Defaults with
            {
                ShortRestInterval = TimeSpan.FromMinutes(10),
            },
            journal: new[] { WorkDayEvent.Started(At(8)) });

        var result = engine.ApplyImportedDocument(At(9, 10), imported);

        Assert.IsType<WorkDayCommandRejected>(result);
        Assert.Equal(
            RejectionReason.ShortRestIntervalOutOfRange,
            ((WorkDayCommandRejected)result).Reason);
        // Отказ не трогает ни настройки, ни журнал, ни время наблюдения: иначе
        // подсунутый файл оставил бы приложение без возможности сохранять настройки.
        Assert.Equal(before, engine.Document());
    }

    [Fact]
    public async Task Import_CorruptFileRejectedWithoutChangingData()
    {
        foreach (var payload in new[]
        {
            "{\"formatVersion\":1,\"settings\":",
            "{\"formatVersion\":1,\"settings\":{\"workStart\":\"09:00\"},\"journal\":[]}",
            "{\"formatVersion\":1,\"settings\":{},\"journal\":[{\"type\":\"unknownEvent\",\"at\":\"2026-03-04T09:00:00.000\"}]}",
        })
        {
            var engine = new WorkDayEngine();
            engine.StartWorkDay(At(9));
            engine.Snapshot(At(9, 10));
            var before = engine.Document();
            var transfer = new DocumentTransfer(
                engine,
                new FakeGateway(picked: payload));

            var outcome = await transfer.SelectImportAsync();

            Assert.IsType<ImportRejected>(outcome);
            Assert.Equal(DocumentRejection.Malformed, ((ImportRejected)outcome).Rejection);
            Assert.NotEmpty(((ImportRejected)outcome).Message);
            Assert.Equal(before, engine.Document());
        }
    }

    [Fact]
    public async Task Import_CancelledFilePickChangesNothing()
    {
        var engine = new WorkDayEngine();
        engine.StartWorkDay(At(9));
        var before = engine.Document();
        var gateway = new FakeGateway();
        var transfer = new DocumentTransfer(engine, gateway);

        var outcome = await transfer.SelectImportAsync();

        Assert.IsType<ImportCancelled>(outcome);
        Assert.Equal(1, gateway.Picks);
        Assert.Equal(before, engine.Document());
    }

    [Fact]
    public void ExportAndImportEvents_SurviveWriteAndRead()
    {
        var source = new PersistedDocument(
            settings: RhythmSettings.Defaults,
            journal: new[]
            {
                WorkDayEvent.Started(At(9)),
                WorkDayEvent.DataExported(At(9, 30)),
                WorkDayEvent.DataImported(At(10)),
            });

        var restored = PersistedDocument.FromJsonString(source.ToJsonString());

        Assert.Equal(source.Journal, restored.Journal);
    }

    [Fact]
    public async Task ExportAndImport_TransferStrictModeAndStartCause()
    {
        var strictStart = WorkDayEvent.RestStarted(
            At(9),
            RestKind.Short,
            plannedDuration: TimeSpan.FromMinutes(3),
            restStartCause: RestStartCause.Strict);
        var imported = new PersistedDocument(
            settings: RhythmSettings.Defaults with { StrictMode = true },
            journal: new[] { strictStart });
        var engine = new WorkDayEngine();
        var gateway = new FakeGateway(picked: imported.ToJsonString());
        var transfer = new DocumentTransfer(engine, gateway);

        var selection = await transfer.SelectImportAsync();
        Assert.IsType<ImportRead>(selection);
        transfer.ApplyImport(At(9, 10), ((ImportRead)selection).Document);

        var afterImport = engine.Snapshot(At(9, 10));
        Assert.True(afterImport.Settings.StrictMode);
        Assert.True(afterImport.Settings.StrictModeActive);
        Assert.Contains(strictStart, afterImport.Events);

        var outcome = await transfer.ExportAsync(At(9, 11));
        Assert.IsType<ExportSaved>(outcome);

        var exported = PersistedDocument.FromJsonString(gateway.Saved.Single().Contents);
        Assert.True(exported.Settings.StrictMode);
        Assert.Equal(
            RestStartCause.Strict,
            exported.Journal.Single(message => message.Type == WorkDayEventType.RestStarted).RestStartCause);
    }

    [Fact]
    public async Task Import_OldDocumentWithoutNewFieldsKeepsBehavior()
    {
        var oldJson = new PersistedDocument(
            settings: RhythmSettings.Defaults,
            journal: new[]
            {
                WorkDayEvent.RestStarted(
                    At(9),
                    RestKind.Short,
                    plannedDuration: TimeSpan.FromMinutes(3)),
            }).ToJson();
        oldJson["settings"]!.AsObject().Remove("strictMode");
        var oldEvent = oldJson["journal"]!.AsArray().Single()!.AsObject();
        oldEvent.Remove("restStartCause");

        var engine = new WorkDayEngine();
        var transfer = new DocumentTransfer(
            engine,
            new FakeGateway(picked: oldJson.ToJsonString()));

        var selection = await transfer.SelectImportAsync();
        Assert.IsType<ImportRead>(selection);
        transfer.ApplyImport(At(8, 50), ((ImportRead)selection).Document);

        var snapshot = engine.Snapshot(At(8, 50));
        Assert.False(snapshot.Settings.StrictMode);
        Assert.False(snapshot.Settings.StrictModeActive);
        Assert.Equal(RestStartCause.Manual, snapshot.Events[0].RestStartCause);

        // Поведение прежнее: обычный ритм 25/3 и предложение в 09:25.
        engine.StartWorkDay(At(9));
        Assert.Equal(WorkDayPhase.RestOffered, engine.Snapshot(At(9, 25)).Phase);
    }
}
