namespace WorkRestTimeBalancer.Core;

/// <summary>
/// Одна будущая точка отдыха, о которой приложение напомнит заранее.
/// </summary>
/// <remarks>
/// Момент <see cref="At"/> — это момент, когда отдых будет предложен, а
/// <see cref="Duration"/> — плановая длительность самого отдыха (её оболочка
/// показывает в тексте напоминания). <see cref="PlaySound"/> несёт настройку
/// звука: при выключенном звуке оболочка ставит напоминание молча.
/// </remarks>
public sealed record RestReminder
{
    public RestReminder(DateTime at, RestKind kind, TimeSpan duration, bool playSound = true)
    {
        At = at;
        Kind = kind;
        Duration = duration;
        PlaySound = playSound;
    }

    /// <summary>
    /// Напоминание о плановой точке отдыха: длительность и звук берутся из
    /// настроек так же, как их строит раскладка ядра.
    /// </summary>
    public static RestReminder Planned(DateTime at, RestKind kind, RhythmSettings settings) =>
        new(
            at,
            kind,
            RestKindProfile.RestDuration(kind, settings),
            settings.SoundEnabled);

    /// <summary>Момент, когда отдых будет предложен.</summary>
    public DateTime At { get; init; }

    /// <summary>Вид отдыха: короткий, длинный или обед.</summary>
    public RestKind Kind { get; init; }

    /// <summary>Плановая длительность отдыха.</summary>
    public TimeSpan Duration { get; init; }

    /// <summary>Напоминать со звуком.</summary>
    public bool PlaySound { get; init; }

    public override string ToString() =>
        $"RestReminder(RestKind.{WireNames.Name(Kind)} at {WireNames.FormatMoment(At)}, {Duration}" +
        $"{(PlaySound ? string.Empty : ", silent")})";
}
