using System.Text.Json.Nodes;
using WorkRestTimeBalancer.Core;
using Xunit;

namespace WorkRestTimeBalancer.Core.Tests;

public sealed class PersistenceTest
{
    /// <summary>Порт хранения в памяти: тесты не трогают ни файлы, ни настройки платформы.</summary>
    private sealed class FakeStore : LocalDocumentStore
    {
        public FakeStore(string? document = null) => Document = document;

        public string? Document { get; set; }

        public int Writes { get; private set; }

        public Task<string?> ReadAsync() => Task.FromResult(Document);

        public Task WriteAsync(string document)
        {
            Writes++;
            Document = document;
            return Task.CompletedTask;
        }
    }

    private static DateTime At(int hour, int minute = 0) =>
        new(2026, 3, 4, hour, minute, 0, DateTimeKind.Unspecified);

    /// <summary>
    /// Настройки без обеденного предложения: формат документа проверяется
    /// отдельно от ритма.
    /// </summary>
    private static readonly RhythmSettings QuietSettings = new(
        shortRestInterval: TimeSpan.FromHours(12),
        longRestInterval: TimeSpan.FromHours(12));

    private static PersistedDocument SampleDocument()
    {
        var engine = new WorkDayEngine(settings: QuietSettings);
        engine.StartWorkDay(At(9));
        engine.Snapshot(At(9, 30));
        return engine.Document();
    }

    [Fact]
    public void SettingsAndJournal_SurviveWriteAndRead()
    {
        var source = new PersistedDocument(
            settings: RhythmSettings.Defaults with
            {
                ShortRestInterval = TimeSpan.FromMinutes(30),
                NotificationsEnabled = false,
            },
            journal: new[]
            {
                WorkDayEvent.Started(At(9)),
                WorkDayEvent.Paused(At(10)),
                WorkDayEvent.Resumed(At(10, 5)),
                WorkDayEvent.RestOffered(
                    At(10, 30),
                    RestKind.Long,
                    plannedDuration: TimeSpan.FromMinutes(10)),
                WorkDayEvent.RestStarted(
                    At(10, 30),
                    RestKind.Long,
                    plannedDuration: TimeSpan.FromMinutes(10)),
                WorkDayEvent.RestFinished(
                    At(10, 37),
                    RestKind.Long,
                    restFinishReason: RestFinishReason.Early,
                    plannedDuration: TimeSpan.FromMinutes(10),
                    actualDuration: TimeSpan.FromMinutes(7)),
                WorkDayEvent.SettingsChanged(At(11)),
                WorkDayEvent.Finished(At(18), WorkDayFinishReason.WorkWindowEnded),
            },
            day: null);

        var restored = PersistedDocument.FromJsonString(source.ToJsonString());

        Assert.Equal(source.Settings, restored.Settings);
        Assert.Equal(source.Journal, restored.Journal);
        Assert.Null(restored.Day);
        Assert.Equal(source, restored);
    }

    [Fact]
    public void TrayAndAutostartSettings_SurviveWriteAndRead()
    {
        var source = new PersistedDocument(
            settings: RhythmSettings.Defaults with
            {
                MinimizeToTray = false,
                LaunchAtStartup = true,
            },
            journal: Array.Empty<WorkDayEvent>(),
            day: null);

        var restored = PersistedDocument.FromJsonString(source.ToJsonString());

        Assert.False(restored.Settings.MinimizeToTray);
        Assert.True(restored.Settings.LaunchAtStartup);
    }

    [Fact]
    public void DocumentWithoutTraySettings_ReadsWithDefaults()
    {
        var json = SampleDocument().ToJson();
        var settings = json["settings"]!.AsObject();
        settings.Remove("minimizeToTray");
        settings.Remove("launchAtStartup");

        var restored = PersistedDocument.FromJsonString(json.ToJsonString());

        Assert.False(restored.Settings.MinimizeToTray);
        Assert.False(restored.Settings.LaunchAtStartup);
    }

    [Fact]
    public void DayState_SurvivesWriteAndReadLosslessly()
    {
        var source = SampleDocument();
        Assert.NotNull(source.Day);

        var restored = PersistedDocument.FromJsonString(source.ToJsonString());

        Assert.Equal(source.Day, restored.Day);
        Assert.Equal(At(9, 30), restored.Day!.LastObservedAt);
        Assert.Equal(WorkDayPhase.Running, restored.Day!.Phase);
        Assert.Equal(source.Journal, restored.Journal);
    }

    [Fact]
    public void DocumentWithWorkedMs_ReadsAndFieldIgnored()
    {
        // Документы, записанные до удаления показателя, содержат workedMs.
        // Парсер обязан их прочитать, а новый документ — не писать это поле.
        var json = SampleDocument().ToJson();
        var day = json["day"]!.AsObject();
        day["workedMs"] = (long)TimeSpan.FromMinutes(30).TotalMilliseconds;

        var restored = PersistedDocument.FromJsonString(json.ToJsonString());

        Assert.Equal(WorkDayPhase.Running, restored.Day!.Phase);
        Assert.Equal(At(9, 30), restored.Day!.LastObservedAt);
        Assert.False(restored.ToJson()["day"]!.AsObject().ContainsKey("workedMs"));

        var engine = WorkDayEngine.Restore(restored);
        Assert.Equal(WorkDayPhase.Running, engine.Snapshot(At(9, 35)).Phase);
    }

    [Fact]
    public void Document_HasExplicitFormatVersion()
    {
        var json = SampleDocument().ToJson();

        Assert.Equal(1, json["formatVersion"]!.GetValue<int>());
        Assert.Equal(1, PersistedDocument.FormatVersion);
    }

    [Fact]
    public void SettingsAndJournal_SelectedSeparatelyFromDayState()
    {
        var source = SampleDocument();
        var withoutDay = source.WithDay(null);

        Assert.Equal(source.Settings, withoutDay.Settings);
        Assert.Equal(source.Journal, withoutDay.Journal);
        Assert.Null(withoutDay.Day);

        var withOtherJournal = source.WithSettingsAndJournal(
            RhythmSettings.Defaults,
            new[] { WorkDayEvent.Started(new DateTime(2026, 3, 5, 9, 0, 0, DateTimeKind.Unspecified)) });
        Assert.Equal(RhythmSettings.Defaults, withOtherJournal.Settings);
        Assert.Single(withOtherJournal.Journal);
        Assert.Equal(source.Day, withOtherJournal.Day);
    }

    [Fact]
    public void UnknownVersion_RejectedWithoutChangingData()
    {
        var json = SampleDocument().ToJson();
        json["formatVersion"] = 99;

        var error = Assert.Throws<DocumentFormatException>(
            () => PersistedDocument.FromJsonString(json.ToJsonString()));

        Assert.Equal(DocumentRejection.UnsupportedVersion, error.Reason);
    }

    [Fact]
    public void CorruptJson_Rejected()
    {
        var error = Assert.Throws<DocumentFormatException>(
            () => PersistedDocument.FromJsonString("{не json"));

        Assert.Equal(DocumentRejection.Malformed, error.Reason);
    }

    [Fact]
    public void DocumentWithoutRequiredFields_Rejected()
    {
        foreach (var source in new[]
        {
            "{}",
            "[]",
            "{\"formatVersion\":1}",
            "{\"formatVersion\":1,\"settings\":{},\"journal\":[]}",
        })
        {
            var error = Assert.Throws<DocumentFormatException>(
                () => PersistedDocument.FromJsonString(source));

            Assert.Equal(DocumentRejection.Malformed, error.Reason);
        }
    }

    [Fact]
    public void UnknownEventType_Rejected()
    {
        var json = SampleDocument().ToJson();
        var journal = json["journal"]!.AsArray();
        journal[0] = new JsonObject
        {
            ["type"] = "что-то новое",
            ["at"] = "2026-03-04T09:00:00.000",
        };

        Assert.Throws<DocumentFormatException>(
            () => PersistedDocument.FromJsonString(json.ToJsonString()));
    }

    [Fact]
    public void UnknownDayPhase_Rejected()
    {
        var json = SampleDocument().ToJson();
        json["day"]!.AsObject()["phase"] = "телепорт";

        Assert.Throws<DocumentFormatException>(
            () => PersistedDocument.FromJsonString(json.ToJsonString()));
    }

    [Fact]
    public void SettingsUnusableForEngine_Rejected()
    {
        var json = SampleDocument().ToJson();
        var settings = json["settings"]!.AsObject();
        settings["workStart"] = "18:00";
        settings["workEnd"] = "09:00";

        var error = Assert.Throws<DocumentFormatException>(
            () => PersistedDocument.FromJsonString(json.ToJsonString()));

        Assert.Equal(DocumentRejection.Malformed, error.Reason);
    }

    [Fact]
    public void StrictMode_SurvivesWriteAndRead()
    {
        var source = new PersistedDocument(
            settings: RhythmSettings.Defaults with { StrictMode = true },
            journal: Array.Empty<WorkDayEvent>());

        var json = source.ToJson();
        var settingsJson = json["settings"]!.AsObject();
        Assert.True(settingsJson["strictMode"]!.GetValue<bool>());
        Assert.Equal(1, json["formatVersion"]!.GetValue<int>());

        var restored = PersistedDocument.FromJsonString(json.ToJsonString());

        Assert.True(restored.Settings.StrictMode);
        Assert.True(restored.Settings.StrictModeActive);
        Assert.Equal(source.Settings, restored.Settings);
    }

    [Fact]
    public void DisabledNotifications_DoNotPreventStoringStrictMode()
    {
        var source = new PersistedDocument(
            settings: RhythmSettings.Defaults with
            {
                StrictMode = true,
                NotificationsEnabled = false,
            },
            journal: Array.Empty<WorkDayEvent>());

        var restored = PersistedDocument.FromJsonString(source.ToJsonString());

        Assert.True(restored.Settings.StrictMode);
        Assert.False(restored.Settings.StrictModeActive);
    }

    [Fact]
    public void DocumentWithoutStrictMode_ReadsStrictOff()
    {
        var json = SampleDocument().ToJson();
        var settings = json["settings"]!.AsObject();
        settings.Remove("strictMode");

        var restored = PersistedDocument.FromJsonString(json.ToJsonString());

        Assert.False(restored.Settings.StrictMode);
        Assert.False(restored.Settings.StrictModeActive);
        Assert.True(restored.Settings.NotificationsEnabled);
    }

    [Fact]
    public void RestStartCause_SurvivesWriteAndRead()
    {
        var strict = WorkDayEvent.RestStarted(
            At(9, 25),
            RestKind.Short,
            plannedDuration: TimeSpan.FromMinutes(3),
            restStartCause: RestStartCause.Strict);
        var manual = WorkDayEvent.RestStarted(
            At(9, 50),
            RestKind.Short,
            plannedDuration: TimeSpan.FromMinutes(3));
        var source = new PersistedDocument(
            settings: RhythmSettings.Defaults,
            journal: new[] { strict, manual });

        var restored = PersistedDocument.FromJsonString(source.ToJsonString());

        Assert.Equal(new[] { strict, manual }, restored.Journal);
        Assert.Equal(RestStartCause.Strict, restored.Journal[0].RestStartCause);
        Assert.Equal(RestStartCause.Manual, restored.Journal[1].RestStartCause);
    }

    [Fact]
    public void OldDocumentWithoutRestStartCause_ReadsAsManual()
    {
        var json = new PersistedDocument(
            settings: RhythmSettings.Defaults,
            journal: new[]
            {
                WorkDayEvent.RestStarted(
                    At(9, 25),
                    RestKind.Short,
                    plannedDuration: TimeSpan.FromMinutes(3)),
            }).ToJson();
        var message = json["journal"]!.AsArray()[0]!.AsObject();
        message.Remove("restStartCause");

        var restored = PersistedDocument.FromJsonString(json.ToJsonString());

        Assert.Equal(RestStartCause.Manual, restored.Journal[0].RestStartCause);
        Assert.Equal(
            WorkDayEvent.RestStarted(
                At(9, 25),
                RestKind.Short,
                plannedDuration: TimeSpan.FromMinutes(3)),
            restored.Journal[0]);
    }

    [Fact]
    public void RestStartCauseField_WrittenOnlyForRestStartedEvent()
    {
        var json = new PersistedDocument(
            settings: RhythmSettings.Defaults,
            journal: new[]
            {
                WorkDayEvent.Started(At(9)),
                WorkDayEvent.RestOffered(
                    At(9, 25),
                    RestKind.Short,
                    plannedDuration: TimeSpan.FromMinutes(3)),
                WorkDayEvent.RestStarted(
                    At(9, 25),
                    RestKind.Short,
                    plannedDuration: TimeSpan.FromMinutes(3),
                    restStartCause: RestStartCause.Strict),
                WorkDayEvent.RestFinished(
                    At(9, 28),
                    RestKind.Short,
                    plannedDuration: TimeSpan.FromMinutes(3),
                    actualDuration: TimeSpan.FromMinutes(3)),
            }).ToJson();

        foreach (var item in json["journal"]!.AsArray())
        {
            var eventJson = item!.AsObject();
            if (eventJson["type"]?.GetValue<string>() == "restStarted")
            {
                Assert.Equal("strict", eventJson["restStartCause"]!.GetValue<string>());
            }
            else
            {
                Assert.False(eventJson.ContainsKey("restStartCause"));
            }
        }
    }

    private static WorkDayEngine RestingEngine()
    {
        var engine = new WorkDayEngine(
            settings: new RhythmSettings(
                shortRestInterval: TimeSpan.FromMinutes(25),
                longRestInterval: TimeSpan.FromHours(12)));
        engine.StartWorkDay(At(9));
        engine.Snapshot(At(9, 25));
        engine.StartRest(At(9, 25));
        return engine;
    }

    [Fact]
    public void RestExerciseStartIndex_SurvivesWriteAndRead()
    {
        var source = RestingEngine().Document();
        Assert.Equal(0, source.Day!.RestExerciseStartIndex);

        var json = source.ToJson();
        Assert.Equal(
            0,
            json["day"]!.AsObject()["restExerciseStartIndex"]!.GetValue<int>());

        var restored = PersistedDocument.FromJsonString(json.ToJsonString());

        Assert.Equal(source.Day, restored.Day);
        Assert.Equal(0, restored.Day!.RestExerciseStartIndex);
    }

    [Fact]
    public void DocumentWithoutRestExerciseStartIndex_ReadsNull()
    {
        var json = RestingEngine().Document().ToJson();
        var day = json["day"]!.AsObject();
        day.Remove("restExerciseStartIndex");
        day["nextExerciseIndex"] = 5;

        var restored = PersistedDocument.FromJsonString(json.ToJsonString());

        Assert.Null(restored.Day!.RestExerciseStartIndex);
        Assert.Equal(5, restored.Day!.NextExerciseIndex);
    }

    [Fact]
    public void StatesWithDifferentRestExerciseStartIndex_AreNotEqual()
    {
        WorkDayState StateWith(int? startIndex) => new(
            lastObservedAt: At(9, 25),
            phase: WorkDayPhase.Resting,
            restExerciseStartIndex: startIndex,
            nextExerciseIndex: 3);

        Assert.Equal(StateWith(0), StateWith(0));
        Assert.Equal(StateWith(0).GetHashCode(), StateWith(0).GetHashCode());
        Assert.NotEqual(StateWith(0), StateWith(null));
        Assert.NotEqual(StateWith(0), StateWith(1));
    }

    [Fact]
    public void RestEnd_ResetsRestExerciseStartIndex()
    {
        var engine = RestingEngine();
        engine.FinishRest(At(9, 26));

        Assert.Null(engine.Document().Day!.RestExerciseStartIndex);
    }

    [Fact]
    public async Task FakeStorePort_ReturnsWrittenDocument()
    {
        var store = new FakeStore();
        Assert.Null(await store.ReadAsync());

        var document = SampleDocument().ToJsonString();
        await store.WriteAsync(document);

        Assert.Equal(document, await store.ReadAsync());
        Assert.Equal(1, store.Writes);
        Assert.Equal(
            SampleDocument().Journal,
            PersistedDocument.FromJsonString((await store.ReadAsync())!).Journal);
    }

    [Fact]
    public void Journal_HasAllWorkDayRestAndMealEvents()
    {
        var engine = new WorkDayEngine(
            settings: new RhythmSettings(
                shortRestInterval: TimeSpan.FromMinutes(25),
                longRestInterval: TimeSpan.FromMinutes(50)));
        engine.StartWorkDay(At(9));
        engine.Snapshot(At(9, 25));
        engine.PostponeRest(At(9, 25));
        engine.StartRest(At(9, 30));
        engine.FinishRest(At(9, 32));
        engine.Pause(At(9, 40));
        engine.Resume(At(9, 45));
        engine.Snapshot(At(10, 15));
        engine.SkipRest(At(10, 15));
        engine.StartMeal(At(11));
        engine.FinishRest(At(11, 30));
        engine.UpdateSettings(
            At(11, 35),
            new RhythmSettings(
                shortRestInterval: TimeSpan.FromMinutes(30),
                longRestInterval: TimeSpan.FromMinutes(60)));
        engine.FinishWorkDay(At(12));
        engine.RecordExport(At(12, 5));
        // Импорт собственного документа заменяет настройки и журнал теми же
        // данными и дописывает событие импорта: так в журнале оказываются все
        // виды событий, включая перенос.
        engine.ApplyImportedDocument(At(12, 10), engine.Document());

        var events = engine.Document().Journal;
        var types = events.Select(message => message.Type).ToHashSet();
        Assert.Equal(Enum.GetValues<WorkDayEventType>().ToHashSet(), types);

        foreach (var message in events)
        {
            Assert.NotEqual(default, message.At);
        }

        var nonRestTypes = new HashSet<WorkDayEventType>
        {
            WorkDayEventType.WorkDayStarted,
            WorkDayEventType.WorkDayPaused,
            WorkDayEventType.WorkDayResumed,
            WorkDayEventType.WorkDayFinished,
            WorkDayEventType.SettingsChanged,
            WorkDayEventType.DataExported,
            WorkDayEventType.DataImported,
        };
        foreach (var message in events.Where(message => !nonRestTypes.Contains(message.Type)))
        {
            Assert.NotNull(message.RestKind);
            Assert.NotNull(message.PlannedDuration);
        }

        var finished = events.First(message => message.Type == WorkDayEventType.RestFinished);
        Assert.Equal(RestFinishReason.Early, finished.RestFinishReason);
        Assert.Equal(TimeSpan.FromMinutes(2), finished.ActualDuration);
        var dayFinished = Assert.Single(
            events,
            message => message.Type == WorkDayEventType.WorkDayFinished);
        Assert.Equal(WorkDayFinishReason.Manual, dayFinished.FinishReason);
    }
}
