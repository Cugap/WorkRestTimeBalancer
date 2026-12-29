using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace WorkRestTimeBalancer.Core;

/// <summary>
/// Почему документ не принят. Отказ не меняет ни одного значения: вызывающий
/// обязан сохранить прежние данные как есть.
/// </summary>
public enum DocumentRejection
{
    /// <summary>Версия формата не поддерживается этой сборкой.</summary>
    UnsupportedVersion,

    /// <summary>Документ повреждён: не JSON, нет обязательного поля или значение неизвестно.</summary>
    Malformed,

    /// <summary>
    /// Настройки файла нарушают пользовательские правила (те же, что проверяет
    /// ввод на экране настроек). Такой отказ возможен только при импорте:
    /// документ, записанный этим приложением, всегда им соответствует.
    /// </summary>
    InvalidSettings,
}

/// <summary>
/// Отказ разобрать документ. Документ с таким отказом никогда не применяется
/// и не перезаписывается: данные пользователя не сбрасываются молча.
/// </summary>
public sealed class DocumentFormatException : Exception
{
    public DocumentFormatException(DocumentRejection reason, string message)
        : base(message)
    {
        Reason = reason;
    }

    public DocumentRejection Reason { get; }

    public override string ToString() => $"DocumentFormatException({Reason}: {Message})";
}

/// <summary>
/// Состояние текущего рабочего дня: всё, что нужно движку, чтобы продолжить
/// день после перезапуска ровно с того места, где он остановился.
/// </summary>
/// <remarks>
/// Журнал сюда не входит: он лежит рядом в <see cref="PersistedDocument"/> и
/// переносится отдельно от дня.
/// </remarks>
public sealed class WorkDayState : IEquatable<WorkDayState>
{
    public WorkDayState(
        DateTime? lastObservedAt,
        WorkDayPhase phase,
        DateTime? startedAt = null,
        DateTime? finishedAt = null,
        DateTime? runningSince = null,
        DateTime? pausedAt = null,
        DateTime? workWindowEndsAt = null,
        DateTime? nextShortRestAt = null,
        DateTime? nextLongRestAt = null,
        DateTime? nextMealAt = null,
        bool mealTaken = false,
        DateTime? nextRestAt = null,
        RestKind? offerKind = null,
        RestKind? currentRestKind = null,
        bool restOffered = false,
        DateTime? restEndsAt = null,
        DateTime? restStartedAt = null,
        TimeSpan? restPlannedDuration = null,
        DateTime? workIntervalStartedAt = null,
        int postponesUsed = 0,
        IReadOnlyList<Exercise>? restExercises = null,
        int nextExerciseIndex = 0,
        int? restExerciseStartIndex = null)
    {
        LastObservedAt = lastObservedAt;
        Phase = phase;
        StartedAt = startedAt;
        FinishedAt = finishedAt;
        RunningSince = runningSince;
        PausedAt = pausedAt;
        WorkWindowEndsAt = workWindowEndsAt;
        NextShortRestAt = nextShortRestAt;
        NextLongRestAt = nextLongRestAt;
        NextMealAt = nextMealAt;
        MealTaken = mealTaken;
        NextRestAt = nextRestAt;
        OfferKind = offerKind;
        CurrentRestKind = currentRestKind;
        RestOffered = restOffered;
        RestEndsAt = restEndsAt;
        RestStartedAt = restStartedAt;
        RestPlannedDuration = restPlannedDuration;
        WorkIntervalStartedAt = workIntervalStartedAt;
        PostponesUsed = postponesUsed;
        RestExercises = restExercises is null
            ? Array.Empty<Exercise>()
            : Array.AsReadOnly(restExercises.ToArray());
        NextExerciseIndex = nextExerciseIndex;
        RestExerciseStartIndex = restExerciseStartIndex;
    }

    /// <summary>
    /// Последний момент, который движок уже видел. После восстановления он
    /// задаёт нижнюю границу времени: перевод системных часов назад не отматывает
    /// ритм.
    /// </summary>
    public DateTime? LastObservedAt { get; }

    public WorkDayPhase Phase { get; }

    public DateTime? StartedAt { get; }

    public DateTime? FinishedAt { get; }

    public DateTime? RunningSince { get; }

    public DateTime? PausedAt { get; }

    public DateTime? WorkWindowEndsAt { get; }

    public DateTime? NextShortRestAt { get; }

    public DateTime? NextLongRestAt { get; }

    public DateTime? NextMealAt { get; }

    public bool MealTaken { get; }

    public DateTime? NextRestAt { get; }

    public RestKind? OfferKind { get; }

    public RestKind? CurrentRestKind { get; }

    public bool RestOffered { get; }

    public DateTime? RestEndsAt { get; }

    public DateTime? RestStartedAt { get; }

    public TimeSpan? RestPlannedDuration { get; }

    public DateTime? WorkIntervalStartedAt { get; }

    public int PostponesUsed { get; }

    public IReadOnlyList<Exercise> RestExercises { get; }

    public int NextExerciseIndex { get; }

    /// <summary>
    /// Курсор на первое упражнение плана идущего отдыха; null — отдых не идёт
    /// или план не фиксировался этим выпуском (старый документ). По нему при
    /// досрочном конце отдыха видно, с какого упражнения начать следующий.
    /// </summary>
    public int? RestExerciseStartIndex { get; }

    public JsonObject ToJson()
    {
        var exercises = new JsonArray();
        foreach (var exercise in RestExercises)
        {
            exercises.Add(DocumentJson.ExerciseToJson(exercise));
        }

        return new JsonObject
        {
            ["lastObservedAt"] = DocumentJson.MomentNode(LastObservedAt),
            ["phase"] = WireNames.Name(Phase),
            ["startedAt"] = DocumentJson.MomentNode(StartedAt),
            ["finishedAt"] = DocumentJson.MomentNode(FinishedAt),
            ["runningSince"] = DocumentJson.MomentNode(RunningSince),
            ["pausedAt"] = DocumentJson.MomentNode(PausedAt),
            ["workWindowEndsAt"] = DocumentJson.MomentNode(WorkWindowEndsAt),
            ["nextShortRestAt"] = DocumentJson.MomentNode(NextShortRestAt),
            ["nextLongRestAt"] = DocumentJson.MomentNode(NextLongRestAt),
            ["nextMealAt"] = DocumentJson.MomentNode(NextMealAt),
            ["mealTaken"] = MealTaken,
            ["nextRestAt"] = DocumentJson.MomentNode(NextRestAt),
            ["offerKind"] = DocumentJson.RestKindNode(OfferKind),
            ["currentRestKind"] = DocumentJson.RestKindNode(CurrentRestKind),
            ["restOffered"] = RestOffered,
            ["restEndsAt"] = DocumentJson.MomentNode(RestEndsAt),
            ["restStartedAt"] = DocumentJson.MomentNode(RestStartedAt),
            ["restPlannedDurationMs"] = DocumentJson.MillisecondsNode(RestPlannedDuration),
            ["workIntervalStartedAt"] = DocumentJson.MomentNode(WorkIntervalStartedAt),
            ["postponesUsed"] = PostponesUsed,
            ["restExercises"] = exercises,
            ["nextExerciseIndex"] = NextExerciseIndex,
            ["restExerciseStartIndex"] = DocumentJson.IntNode(RestExerciseStartIndex),
        };
    }

    public static WorkDayState FromJson(JsonObject json)
    {
        ArgumentNullException.ThrowIfNull(json);
        try
        {
            return FromJsonElement(JsonSerializer.SerializeToElement(json));
        }
        catch (JsonException error)
        {
            throw DocumentJson.Malformed($"не удалось разобрать JSON: {error.Message}");
        }
    }

    internal static WorkDayState FromJsonElement(JsonElement json) => new(
        lastObservedAt: DocumentJson.MomentOrNull(json, "lastObservedAt"),
        phase: DocumentJson.ParseEnum<WorkDayPhase>(json, "phase", value => WireNames.Name(value)),
        startedAt: DocumentJson.MomentOrNull(json, "startedAt"),
        finishedAt: DocumentJson.MomentOrNull(json, "finishedAt"),
        runningSince: DocumentJson.MomentOrNull(json, "runningSince"),
        pausedAt: DocumentJson.MomentOrNull(json, "pausedAt"),
        workWindowEndsAt: DocumentJson.MomentOrNull(json, "workWindowEndsAt"),
        nextShortRestAt: DocumentJson.MomentOrNull(json, "nextShortRestAt"),
        nextLongRestAt: DocumentJson.MomentOrNull(json, "nextLongRestAt"),
        nextMealAt: DocumentJson.MomentOrNull(json, "nextMealAt"),
        mealTaken: DocumentJson.BoolOrNull(json, "mealTaken") ?? false,
        nextRestAt: DocumentJson.MomentOrNull(json, "nextRestAt"),
        offerKind: DocumentJson.RestKindOrNull(json, "offerKind"),
        currentRestKind: DocumentJson.RestKindOrNull(json, "currentRestKind"),
        restOffered: DocumentJson.BoolOrNull(json, "restOffered") ?? false,
        restEndsAt: DocumentJson.MomentOrNull(json, "restEndsAt"),
        restStartedAt: DocumentJson.MomentOrNull(json, "restStartedAt"),
        restPlannedDuration: DocumentJson.DurationOrNull(json, "restPlannedDurationMs"),
        workIntervalStartedAt: DocumentJson.MomentOrNull(json, "workIntervalStartedAt"),
        postponesUsed: DocumentJson.IntOrDefault(json, "postponesUsed"),
        restExercises: DocumentJson.ExercisesFromJson(json, "restExercises"),
        nextExerciseIndex: DocumentJson.IntOrDefault(json, "nextExerciseIndex"),
        restExerciseStartIndex: DocumentJson.IntOrNull(json, "restExerciseStartIndex"));

    public bool Equals(WorkDayState? other)
    {
        if (other is null)
        {
            return false;
        }

        if (ReferenceEquals(this, other))
        {
            return true;
        }

        return LastObservedAt == other.LastObservedAt
            && Phase == other.Phase
            && StartedAt == other.StartedAt
            && FinishedAt == other.FinishedAt
            && RunningSince == other.RunningSince
            && PausedAt == other.PausedAt
            && WorkWindowEndsAt == other.WorkWindowEndsAt
            && NextShortRestAt == other.NextShortRestAt
            && NextLongRestAt == other.NextLongRestAt
            && NextMealAt == other.NextMealAt
            && MealTaken == other.MealTaken
            && NextRestAt == other.NextRestAt
            && OfferKind == other.OfferKind
            && CurrentRestKind == other.CurrentRestKind
            && RestOffered == other.RestOffered
            && RestEndsAt == other.RestEndsAt
            && RestStartedAt == other.RestStartedAt
            && RestPlannedDuration == other.RestPlannedDuration
            && WorkIntervalStartedAt == other.WorkIntervalStartedAt
            && PostponesUsed == other.PostponesUsed
            && RestExercises.SequenceEqual(other.RestExercises)
            && NextExerciseIndex == other.NextExerciseIndex
            && RestExerciseStartIndex == other.RestExerciseStartIndex;
    }

    public override bool Equals(object? obj) => Equals(obj as WorkDayState);

    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(LastObservedAt);
        hash.Add(Phase);
        hash.Add(StartedAt);
        hash.Add(FinishedAt);
        hash.Add(RunningSince);
        hash.Add(PausedAt);
        hash.Add(WorkWindowEndsAt);
        hash.Add(NextShortRestAt);
        hash.Add(NextLongRestAt);
        hash.Add(NextMealAt);
        hash.Add(MealTaken);
        hash.Add(NextRestAt);
        hash.Add(OfferKind);
        hash.Add(CurrentRestKind);
        hash.Add(RestOffered);
        hash.Add(RestEndsAt);
        hash.Add(RestStartedAt);
        hash.Add(RestPlannedDuration);
        hash.Add(WorkIntervalStartedAt);
        hash.Add(PostponesUsed);
        hash.Add(RestExercises.Count);
        hash.Add(NextExerciseIndex);
        hash.Add(RestExerciseStartIndex);
        return hash.ToHashCode();
    }

    public static bool operator ==(WorkDayState? left, WorkDayState? right) =>
        left is null ? right is null : left.Equals(right);

    public static bool operator !=(WorkDayState? left, WorkDayState? right) => !(left == right);
}

/// <summary>
/// Версионированный документ приложения: настройки, журнал событий и состояние
/// текущего рабочего дня. Единственный источник правды и для локального
/// хранения, и для экспорта/импорта.
/// </summary>
public sealed class PersistedDocument : IEquatable<PersistedDocument>
{
    /// <summary>
    /// Версия формата. Несовпадение — отказ <see cref="DocumentRejection.UnsupportedVersion"/>,
    /// а не молчаливый сброс данных.
    /// </summary>
    public const int FormatVersion = 1;

    public PersistedDocument(
        RhythmSettings settings,
        IReadOnlyList<WorkDayEvent> journal,
        WorkDayState? day = null)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(journal);
        Settings = settings;
        Journal = Array.AsReadOnly(journal.ToArray());
        Day = day;
    }

    public RhythmSettings Settings { get; }

    public IReadOnlyList<WorkDayEvent> Journal { get; }

    /// <summary>Состояние текущего рабочего дня; null — дня нет (он ещё не начат).</summary>
    public WorkDayState? Day { get; }

    /// <summary>
    /// Тот же документ с другим состоянием дня: так импорт меняет только
    /// настройки и журнал и не трогает идущий день.
    /// </summary>
    public PersistedDocument WithDay(WorkDayState? day) =>
        new(Settings, Journal, day);

    /// <summary>Тот же документ с другими настройками и журналом, но прежним днём.</summary>
    public PersistedDocument WithSettingsAndJournal(
        RhythmSettings settings,
        IReadOnlyList<WorkDayEvent> journal) =>
        new(settings, journal, Day);

    public JsonObject ToJson()
    {
        var journal = new JsonArray();
        foreach (var message in Journal)
        {
            journal.Add(DocumentJson.EventToJson(message));
        }

        var json = new JsonObject
        {
            ["formatVersion"] = FormatVersion,
            ["settings"] = DocumentJson.SettingsToJson(Settings),
            ["journal"] = journal,
        };
        if (Day is not null)
        {
            json["day"] = Day.ToJson();
        }

        return json;
    }

    /// <summary>
    /// Разобрать документ. Любая ошибка — <see cref="DocumentFormatException"/>;
    /// документ при отказе не применяется.
    /// </summary>
    public static PersistedDocument FromJsonString(string source)
    {
        ArgumentNullException.ThrowIfNull(source);
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(source);
        }
        catch (JsonException error)
        {
            throw DocumentJson.Malformed($"не удалось разобрать JSON: {error.Message}");
        }

        using (document)
        {
            var root = DocumentJson.RequireObject(document.RootElement, "документ");
            return FromJsonElement(root);
        }
    }

    public static PersistedDocument FromJson(JsonObject json)
    {
        ArgumentNullException.ThrowIfNull(json);
        try
        {
            return FromJsonElement(JsonSerializer.SerializeToElement(json));
        }
        catch (JsonException error)
        {
            throw DocumentJson.Malformed($"не удалось разобрать JSON: {error.Message}");
        }
    }

    public string ToJsonString() => ToJson().ToJsonString(DocumentJson.JsonOptions);

    public bool Equals(PersistedDocument? other)
    {
        if (other is null)
        {
            return false;
        }

        if (ReferenceEquals(this, other))
        {
            return true;
        }

        return Settings == other.Settings
            && Day == other.Day
            && Journal.SequenceEqual(other.Journal);
    }

    public override bool Equals(object? obj) => Equals(obj as PersistedDocument);

    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(Settings);
        hash.Add(Day);
        hash.Add(Journal.Count);
        return hash.ToHashCode();
    }

    public static bool operator ==(PersistedDocument? left, PersistedDocument? right) =>
        left is null ? right is null : left.Equals(right);

    public static bool operator !=(PersistedDocument? left, PersistedDocument? right) => !(left == right);

    public override string ToString() =>
        $"PersistedDocument(v{FormatVersion}, {Journal.Count} событий, " +
        $"{(Day is null ? "без дня" : "день " + WireNames.Name(Day.Phase))})";

    private static PersistedDocument FromJsonElement(JsonElement root)
    {
        var versionElement = DocumentJson.Property(root, "formatVersion");
        if (versionElement.ValueKind != JsonValueKind.Number || !versionElement.TryGetInt64(out var version))
        {
            throw DocumentJson.Malformed("поле «formatVersion» должно быть целым числом");
        }

        if (version != FormatVersion)
        {
            throw new DocumentFormatException(
                DocumentRejection.UnsupportedVersion,
                $"версия документа {version} не поддерживается, ожидается {FormatVersion}");
        }

        var settings = DocumentJson.SettingsFromJson(
            DocumentJson.RequireObject(DocumentJson.Property(root, "settings"), "settings"));
        var violation = DocumentJson.DocumentViolation(settings);
        if (violation is not null)
        {
            throw DocumentJson.Malformed($"настройки в документе непригодны: {violation}");
        }

        var journal = new List<WorkDayEvent>();
        var journalArray = DocumentJson.RequireArray(DocumentJson.Property(root, "journal"), "journal");
        foreach (var item in journalArray.EnumerateArray())
        {
            journal.Add(DocumentJson.EventFromJson(DocumentJson.RequireObject(item, "journal[]")));
        }

        var dayElement = DocumentJson.Property(root, "day");
        var day = dayElement.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined
            ? null
            : WorkDayState.FromJsonElement(DocumentJson.RequireObject(dayElement, "day"));
        return new PersistedDocument(settings, journal, day);
    }
}

/// <summary>Разбор и запись JSON документа в формате Dart-версии (<c>formatVersion: 1</c>).</summary>
internal static class DocumentJson
{
    public static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = false,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private static readonly Regex ClockTimePattern = new(
        "^([0-9]{1,2}):([0-9]{2})$",
        RegexOptions.CultureInvariant | RegexOptions.Compiled);

    private static readonly Regex MomentPattern = new(
        "^[0-9]{4}-[0-9]{2}-[0-9]{2}(?:[ T][0-9]{2}(?::[0-9]{2}(?::[0-9]{2}(?:\\.[0-9]+)?)?)?(?: ?[zZ]| ?[+-][0-9]{2}(?::?[0-9]{2})?)?)?$",
        RegexOptions.CultureInvariant | RegexOptions.Compiled);

    private static readonly Regex LongFractionPattern = new(
        "(\\.[0-9]{7})[0-9]+",
        RegexOptions.CultureInvariant | RegexOptions.Compiled);

    public static DocumentFormatException Malformed(string detail) =>
        new(DocumentRejection.Malformed, detail);

    public static JsonElement Property(JsonElement obj, string name) =>
        obj.TryGetProperty(name, out var value) ? value : default;

    public static JsonElement RequireObject(JsonElement value, string field)
    {
        if (value.ValueKind == JsonValueKind.Object)
        {
            return value;
        }

        throw Malformed($"поле «{field}» должно быть объектом");
    }

    public static JsonElement RequireArray(JsonElement value, string field)
    {
        if (value.ValueKind == JsonValueKind.Array)
        {
            return value;
        }

        throw Malformed($"поле «{field}» должно быть массивом");
    }

    public static string RequireString(JsonElement json, string field)
    {
        var value = Property(json, field);
        if (value.ValueKind == JsonValueKind.String)
        {
            return value.GetString()!;
        }

        throw Malformed($"поле «{field}» должно быть строкой");
    }

    public static long RequireLong(JsonElement json, string field)
    {
        var value = Property(json, field);
        if (value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out var result))
        {
            return result;
        }

        throw Malformed($"поле «{field}» должно быть целым числом");
    }

    public static long? LongOrNull(JsonElement json, string field)
    {
        var value = Property(json, field);
        if (value.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined)
        {
            return null;
        }

        if (value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out var result))
        {
            return result;
        }

        throw Malformed($"поле «{field}» должно быть целым числом");
    }

    public static int? IntOrNull(JsonElement json, string field)
    {
        var value = LongOrNull(json, field);
        if (value is null)
        {
            return null;
        }

        try
        {
            return checked((int)value.Value);
        }
        catch (OverflowException)
        {
            throw Malformed($"поле «{field}» вне допустимого диапазона");
        }
    }

    public static int IntOrDefault(JsonElement json, string field) =>
        IntOrNull(json, field) ?? 0;

    public static bool Bool(JsonElement json, string field)
    {
        var value = Property(json, field);
        if (value.ValueKind == JsonValueKind.True)
        {
            return true;
        }

        if (value.ValueKind == JsonValueKind.False)
        {
            return false;
        }

        throw Malformed($"поле «{field}» должно быть да/нет");
    }

    public static bool? BoolOrNull(JsonElement json, string field)
    {
        var value = Property(json, field);
        if (value.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined)
        {
            return null;
        }

        if (value.ValueKind == JsonValueKind.True)
        {
            return true;
        }

        if (value.ValueKind == JsonValueKind.False)
        {
            return false;
        }

        throw Malformed($"поле «{field}» должно быть да/нет");
    }

    public static DateTime Moment(JsonElement json, string field) =>
        MomentOrNull(json, field) ?? throw Malformed($"поле «{field}» обязательно");

    public static DateTime? MomentOrNull(JsonElement json, string field)
    {
        var value = Property(json, field);
        if (value.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined)
        {
            return null;
        }

        var parsed = value.ValueKind == JsonValueKind.String ? ParseIsoMoment(value.GetString()!) : null;
        if (parsed is null)
        {
            throw Malformed($"поле «{field}» должно быть моментом времени");
        }

        return parsed;
    }

    public static TimeSpan Duration(JsonElement json, string field) =>
        DurationFromMilliseconds(RequireLong(json, field), field);

    public static TimeSpan? DurationOrNull(JsonElement json, string field)
    {
        var value = LongOrNull(json, field);
        return value is null ? null : DurationFromMilliseconds(value.Value, field);
    }

    public static long Milliseconds(TimeSpan duration) =>
        duration.Ticks / TimeSpan.TicksPerMillisecond;

    public static T ParseEnum<T>(JsonElement json, string field, Func<T, string> nameOf)
        where T : struct, Enum =>
        ParseEnumValue(Property(json, field), field, nameOf);

    public static T ParseEnumValue<T>(JsonElement value, string field, Func<T, string> nameOf)
        where T : struct, Enum
    {
        if (value.ValueKind != JsonValueKind.String)
        {
            throw Malformed($"поле «{field}» должно быть строкой");
        }

        var text = value.GetString()!;
        foreach (var candidate in Enum.GetValues<T>())
        {
            if (string.Equals(nameOf(candidate), text, StringComparison.Ordinal))
            {
                return candidate;
            }
        }

        throw Malformed($"неизвестное значение «{text}» в поле «{field}»");
    }

    public static RestKind RestKindRequired(JsonElement json, string field) =>
        RestKindOrNull(json, field) ?? throw Malformed($"поле «{field}» обязательно");

    public static RestKind? RestKindOrNull(JsonElement json, string field)
    {
        var value = Property(json, field);
        if (value.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined)
        {
            return null;
        }

        return ParseEnumValue<RestKind>(value, field, item => WireNames.Name(item));
    }

    public static JsonNode? MomentNode(DateTime? value) =>
        value is null ? null : JsonValue.Create(WireNames.FormatMoment(value.Value));

    public static JsonNode? RestKindNode(RestKind? value) =>
        value is null ? null : JsonValue.Create(WireNames.Name(value.Value));

    public static JsonNode? MillisecondsNode(TimeSpan? value) =>
        value is null ? null : JsonValue.Create(Milliseconds(value.Value));

    public static JsonNode? IntNode(int? value) =>
        value is null ? null : JsonValue.Create(value.Value);

    public static JsonObject SettingsToJson(RhythmSettings settings) => new()
    {
        ["workStart"] = settings.WorkStart.ToString(),
        ["workEnd"] = settings.WorkEnd.ToString(),
        ["shortRestIntervalMs"] = Milliseconds(settings.ShortRestInterval),
        ["shortRestDurationMs"] = Milliseconds(settings.ShortRestDuration),
        ["longRestIntervalMs"] = Milliseconds(settings.LongRestInterval),
        ["longRestDurationMs"] = Milliseconds(settings.LongRestDuration),
        ["mealStart"] = settings.MealStart.ToString(),
        ["mealDurationMs"] = Milliseconds(settings.MealDuration),
        ["notificationsEnabled"] = settings.NotificationsEnabled,
        ["soundEnabled"] = settings.SoundEnabled,
        ["strictMode"] = settings.StrictMode,
        ["minimizeToTray"] = settings.MinimizeToTray,
        ["launchAtStartup"] = settings.LaunchAtStartup,
    };

    public static RhythmSettings SettingsFromJson(JsonElement json) => new(
        workStart: ClockTimeFromJson(json, "workStart"),
        workEnd: ClockTimeFromJson(json, "workEnd"),
        shortRestInterval: Duration(json, "shortRestIntervalMs"),
        shortRestDuration: Duration(json, "shortRestDurationMs"),
        longRestInterval: Duration(json, "longRestIntervalMs"),
        longRestDuration: Duration(json, "longRestDurationMs"),
        mealStart: ClockTimeFromJson(json, "mealStart"),
        mealDuration: Duration(json, "mealDurationMs"),
        notificationsEnabled: Bool(json, "notificationsEnabled"),
        soundEnabled: Bool(json, "soundEnabled"),
        strictMode: BoolOrNull(json, "strictMode") ?? RhythmSettings.Defaults.StrictMode,
        minimizeToTray: BoolOrNull(json, "minimizeToTray") ?? RhythmSettings.Defaults.MinimizeToTray,
        launchAtStartup: BoolOrNull(json, "launchAtStartup") ?? RhythmSettings.Defaults.LaunchAtStartup);

    public static string? DocumentViolation(RhythmSettings settings)
    {
        if (settings.WorkWindow is null)
        {
            return "начало рабочего окна не раньше его конца";
        }

        var durations = new (string Key, TimeSpan Value)[]
        {
            ("shortRestInterval", settings.ShortRestInterval),
            ("shortRestDuration", settings.ShortRestDuration),
            ("longRestInterval", settings.LongRestInterval),
            ("longRestDuration", settings.LongRestDuration),
            ("mealDuration", settings.MealDuration),
        };
        foreach (var (key, value) in durations)
        {
            if (value <= TimeSpan.Zero)
            {
                return $"{key} должен быть положительным";
            }
        }

        return null;
    }

    public static JsonObject EventToJson(WorkDayEvent message)
    {
        var json = new JsonObject
        {
            ["type"] = WireNames.Name(message.Type),
            ["at"] = WireNames.FormatMoment(message.At),
        };
        if (message.FinishReason is not null)
        {
            json["finishReason"] = WireNames.Name(message.FinishReason.Value);
        }

        if (message.RestKind is not null)
        {
            json["restKind"] = WireNames.Name(message.RestKind.Value);
        }

        // Причина пишется только у начала отдыха: остальные события её не несут.
        if (message.Type == WorkDayEventType.RestStarted)
        {
            json["restStartCause"] = WireNames.Name(message.RestStartCause!.Value);
        }

        if (message.RestFinishReason is not null)
        {
            json["restFinishReason"] = WireNames.Name(message.RestFinishReason.Value);
        }

        if (message.PlannedDuration is not null)
        {
            json["plannedDurationMs"] = Milliseconds(message.PlannedDuration.Value);
        }

        if (message.ActualDuration is not null)
        {
            json["actualDurationMs"] = Milliseconds(message.ActualDuration.Value);
        }

        return json;
    }

    public static WorkDayEvent EventFromJson(JsonElement json)
    {
        var at = Moment(json, "at");
        var plannedDuration = DurationOrNull(json, "plannedDurationMs");
        var type = ParseEnum<WorkDayEventType>(json, "type", value => WireNames.Name(value));
        return type switch
        {
            WorkDayEventType.WorkDayStarted => WorkDayEvent.Started(at),
            WorkDayEventType.WorkDayPaused => WorkDayEvent.Paused(at),
            WorkDayEventType.WorkDayResumed => WorkDayEvent.Resumed(at),
            WorkDayEventType.WorkDayFinished => WorkDayEvent.Finished(
                at,
                ParseEnum<WorkDayFinishReason>(json, "finishReason", value => WireNames.Name(value))),
            WorkDayEventType.RestOffered => WorkDayEvent.RestOffered(
                at,
                RestKindRequired(json, "restKind"),
                plannedDuration: plannedDuration),
            WorkDayEventType.RestStarted => WorkDayEvent.RestStarted(
                at,
                RestKindRequired(json, "restKind"),
                plannedDuration: plannedDuration,
                restStartCause: RestStartCauseOrDefault(json)),
            WorkDayEventType.RestSkipped => WorkDayEvent.RestSkipped(
                at,
                RestKindRequired(json, "restKind"),
                plannedDuration: plannedDuration),
            WorkDayEventType.RestPostponed => WorkDayEvent.RestPostponed(
                at,
                RestKindRequired(json, "restKind"),
                plannedDuration: plannedDuration),
            WorkDayEventType.RestFinished => WorkDayEvent.RestFinished(
                at,
                RestKindRequired(json, "restKind"),
                restFinishReason: ParseEnum<RestFinishReason>(
                    json,
                    "restFinishReason",
                    value => WireNames.Name(value)),
                plannedDuration: plannedDuration,
                actualDuration: DurationOrNull(json, "actualDurationMs")),
            WorkDayEventType.SettingsChanged => WorkDayEvent.SettingsChanged(at),
            WorkDayEventType.DataExported => WorkDayEvent.DataExported(at),
            WorkDayEventType.DataImported => WorkDayEvent.DataImported(at),
            _ => throw Malformed($"неизвестное значение «{WireNames.Name(type)}» в поле «type»"),
        };
    }

    public static JsonObject ExerciseToJson(Exercise exercise) => new()
    {
        ["id"] = exercise.Id,
        ["name"] = exercise.Name,
        ["description"] = exercise.Description,
        ["durationMs"] = Milliseconds(exercise.Duration),
        ["category"] = WireNames.Name(exercise.Category),
    };

    public static Exercise ExerciseFromJson(JsonElement json) => new(
        id: RequireString(json, "id"),
        name: RequireString(json, "name"),
        description: RequireString(json, "description"),
        duration: Duration(json, "durationMs"),
        category: ParseEnum<ExerciseCategory>(json, "category", value => WireNames.Name(value)));

    public static IReadOnlyList<Exercise> ExercisesFromJson(JsonElement json, string field)
    {
        var value = Property(json, field);
        if (value.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined)
        {
            return Array.Empty<Exercise>();
        }

        var array = RequireArray(value, field);
        var result = new List<Exercise>();
        foreach (var item in array.EnumerateArray())
        {
            result.Add(ExerciseFromJson(RequireObject(item, $"{field}[]")));
        }

        return Array.AsReadOnly(result.ToArray());
    }

    /// <summary>
    /// Причина начала отдыха из документа. Отсутствие поля означает ручной
    /// старт: так читаются документы, записанные до появления строгого режима.
    /// </summary>
    private static RestStartCause RestStartCauseOrDefault(JsonElement json)
    {
        var value = Property(json, "restStartCause");
        return value.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined
            ? RestStartCause.Manual
            : ParseEnumValue<RestStartCause>(value, "restStartCause", item => WireNames.Name(item));
    }

    private static ClockTime ClockTimeFromJson(JsonElement json, string field)
    {
        var text = RequireString(json, field).Trim();
        var match = ClockTimePattern.Match(text);
        if (!match.Success)
        {
            throw Malformed($"поле «{field}» должно быть временем вида ЧЧ:ММ");
        }

        var hour = int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);
        var minute = int.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture);
        if (hour > 23 || minute > 59)
        {
            throw Malformed($"поле «{field}» выходит за пределы суток");
        }

        return new ClockTime(hour, minute);
    }

    private static TimeSpan DurationFromMilliseconds(long milliseconds, string field)
    {
        try
        {
            var ticks = checked(milliseconds * TimeSpan.TicksPerMillisecond);
            return new TimeSpan(ticks);
        }
        catch (OverflowException)
        {
            throw Malformed($"поле «{field}» вне допустимого диапазона");
        }
    }

    private static DateTime? ParseIsoMoment(string text)
    {
        if (!MomentPattern.IsMatch(text))
        {
            return null;
        }

        var normalized = LongFractionPattern.Replace(text, "$1");
        if (!DateTimeOffset.TryParse(
            normalized,
            CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeLocal | DateTimeStyles.AllowWhiteSpaces,
            out var parsed))
        {
            return null;
        }

        // Все моменты ядра — локальное настенное время без часового пояса,
        // как DateTime локального времени в Dart-версии.
        return DateTime.SpecifyKind(parsed.LocalDateTime, DateTimeKind.Unspecified);
    }
}
