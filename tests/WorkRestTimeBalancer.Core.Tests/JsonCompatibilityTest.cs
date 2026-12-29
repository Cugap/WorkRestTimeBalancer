using WorkRestTimeBalancer.Core;
using Xunit;

namespace WorkRestTimeBalancer.Core.Tests;

/// <summary>
/// Совместимость JSON документа с Dart-версией 1.4.0: точные имена полей,
/// порядок ключей, формат моментов и неэкранированная кириллица.
/// </summary>
public sealed class JsonCompatibilityTest
{
    private static DateTime At(int hour, int minute = 0, int second = 0) =>
        new(2026, 3, 4, hour, minute, second, DateTimeKind.Unspecified);

    private const string DocumentWithoutDayDartJson =
        """{"formatVersion":1,"settings":{"workStart":"09:00","workEnd":"18:00","shortRestIntervalMs":1500000,"shortRestDurationMs":180000,"longRestIntervalMs":5400000,"longRestDurationMs":600000,"mealStart":"13:00","mealDurationMs":3600000,"notificationsEnabled":true,"soundEnabled":true,"strictMode":false,"minimizeToTray":false,"launchAtStartup":false},"journal":[{"type":"workDayStarted","at":"2026-03-04T09:00:00.000"},{"type":"restOffered","at":"2026-03-04T09:25:00.000","restKind":"short","plannedDurationMs":180000},{"type":"restStarted","at":"2026-03-04T09:25:00.000","restKind":"short","restStartCause":"strict","plannedDurationMs":180000}]}""";

    private const string RunningDayDartJson =
        """{"formatVersion":1,"settings":{"workStart":"09:00","workEnd":"18:00","shortRestIntervalMs":43200000,"shortRestDurationMs":180000,"longRestIntervalMs":43200000,"longRestDurationMs":600000,"mealStart":"13:00","mealDurationMs":3600000,"notificationsEnabled":true,"soundEnabled":true,"strictMode":false,"minimizeToTray":false,"launchAtStartup":false},"journal":[{"type":"workDayStarted","at":"2026-03-04T09:00:00.000"}],"day":{"lastObservedAt":"2026-03-04T09:30:00.000","phase":"running","startedAt":"2026-03-04T09:00:00.000","finishedAt":null,"runningSince":"2026-03-04T09:00:00.000","pausedAt":null,"workWindowEndsAt":"2026-03-04T18:00:00.000","nextShortRestAt":"2026-03-04T21:00:00.000","nextLongRestAt":"2026-03-04T21:00:00.000","nextMealAt":"2026-03-04T13:00:00.000","mealTaken":false,"nextRestAt":"2026-03-04T13:00:00.000","offerKind":"meal","currentRestKind":null,"restOffered":false,"restEndsAt":null,"restStartedAt":null,"restPlannedDurationMs":null,"workIntervalStartedAt":"2026-03-04T09:00:00.000","postponesUsed":0,"restExercises":[],"nextExerciseIndex":0,"restExerciseStartIndex":null}}""";

    private const string RestingDayWithExerciseDartJson =
        """{"formatVersion":1,"settings":{"workStart":"09:00","workEnd":"18:00","shortRestIntervalMs":1500000,"shortRestDurationMs":180000,"longRestIntervalMs":5400000,"longRestDurationMs":600000,"mealStart":"13:00","mealDurationMs":3600000,"notificationsEnabled":true,"soundEnabled":true,"strictMode":false,"minimizeToTray":false,"launchAtStartup":false},"journal":[],"day":{"lastObservedAt":"2026-03-04T09:25:00.000","phase":"resting","startedAt":"2026-03-04T09:00:00.000","finishedAt":null,"runningSince":null,"pausedAt":null,"workWindowEndsAt":"2026-03-04T18:00:00.000","nextShortRestAt":"2026-03-04T09:25:00.000","nextLongRestAt":"2026-03-04T10:30:00.000","nextMealAt":"2026-03-04T13:00:00.000","mealTaken":false,"nextRestAt":null,"offerKind":null,"currentRestKind":"short","restOffered":false,"restEndsAt":"2026-03-04T09:28:00.000","restStartedAt":"2026-03-04T09:25:00.000","restPlannedDurationMs":180000,"workIntervalStartedAt":null,"postponesUsed":0,"restExercises":[{"id":"eyes-palming","name":"Пальминг","description":"Закройте глаза и накройте их ладонями без давления. Посидите в темноте, пока глаза не расслабятся.","durationMs":30000,"category":"eyes"}],"nextExerciseIndex":1,"restExerciseStartIndex":0}}""";

    [Fact]
    public void DocumentWithoutDay_MatchesDartJsonExactly()
    {
        var source = new PersistedDocument(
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
            });

        Assert.Equal(DocumentWithoutDayDartJson, source.ToJsonString());

        var restored = PersistedDocument.FromJsonString(DocumentWithoutDayDartJson);
        Assert.Equal(source, restored);
    }

    [Fact]
    public void RunningDay_MatchesDartJsonExactly()
    {
        var engine = new WorkDayEngine(
            settings: new RhythmSettings(
                shortRestInterval: TimeSpan.FromHours(12),
                longRestInterval: TimeSpan.FromHours(12)));
        engine.StartWorkDay(At(9));
        engine.Snapshot(At(9, 30));

        var document = engine.Document();

        Assert.Equal(RunningDayDartJson, document.ToJsonString());
        Assert.Equal(document, PersistedDocument.FromJsonString(RunningDayDartJson));
    }

    [Fact]
    public void RestingDayWithExercise_MatchesDartJsonExactlyWithRawCyrillic()
    {
        var exercise = new Exercise(
            id: "eyes-palming",
            name: "Пальминг",
            description: "Закройте глаза и накройте их ладонями без давления. Посидите в темноте, пока глаза не расслабятся.",
            duration: TimeSpan.FromSeconds(30),
            category: ExerciseCategory.Eyes);
        var state = new WorkDayState(
            lastObservedAt: At(9, 25),
            phase: WorkDayPhase.Resting,
            startedAt: At(9),
            workWindowEndsAt: At(18),
            nextShortRestAt: At(9, 25),
            nextLongRestAt: At(10, 30),
            nextMealAt: At(13),
            currentRestKind: RestKind.Short,
            restEndsAt: At(9, 28),
            restStartedAt: At(9, 25),
            restPlannedDuration: TimeSpan.FromMinutes(3),
            restExercises: new[] { exercise },
            nextExerciseIndex: 1,
            restExerciseStartIndex: 0);
        var source = new PersistedDocument(
            settings: RhythmSettings.Defaults,
            journal: Array.Empty<WorkDayEvent>(),
            day: state);

        var json = source.ToJsonString();

        Assert.Equal(RestingDayWithExerciseDartJson, json);
        Assert.Contains("\"name\":\"Пальминг\"", json);
        Assert.Equal(source, PersistedDocument.FromJsonString(RestingDayWithExerciseDartJson));
    }

    [Fact]
    public void FractionalFormatVersion_RejectedAsMalformed()
    {
        var payload = DocumentWithoutDayDartJson.Replace(
            "\"formatVersion\":1,",
            "\"formatVersion\":1.0,",
            StringComparison.Ordinal);

        var error = Assert.Throws<DocumentFormatException>(
            () => PersistedDocument.FromJsonString(payload));

        Assert.Equal(DocumentRejection.Malformed, error.Reason);
    }

    [Fact]
    public void UtcMomentInDartDocument_PreservesSameInstant()
    {
        var payload = DocumentWithoutDayDartJson.Replace(
            "2026-03-04T09:00:00.000",
            "2026-03-04T09:00:00.000Z",
            StringComparison.Ordinal);

        var restored = PersistedDocument.FromJsonString(payload);

        Assert.Equal(
            new DateTime(2026, 3, 4, 9, 0, 0, DateTimeKind.Utc),
            restored.Journal[0].At.ToUniversalTime());
    }

    [Fact]
    public void OffsetMomentInDartDocument_PreservesSameInstant()
    {
        var payload = DocumentWithoutDayDartJson.Replace(
            "2026-03-04T09:00:00.000",
            "2026-03-04T12:00:00.000+03:00",
            StringComparison.Ordinal);

        var restored = PersistedDocument.FromJsonString(payload);

        Assert.Equal(
            new DateTime(2026, 3, 4, 9, 0, 0, DateTimeKind.Utc),
            restored.Journal[0].At.ToUniversalTime());
    }
}
