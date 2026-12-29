namespace WorkRestTimeBalancer.Core;

/// <summary>Интервал суток, внутри которого приложение отслеживает ритм.</summary>
public sealed record WorkWindow
{
    public WorkWindow(ClockTime start, ClockTime end)
    {
        ArgumentNullException.ThrowIfNull(start);
        ArgumentNullException.ThrowIfNull(end);
        if (start.CompareTo(end) >= 0)
        {
            throw new ArgumentException("work window must end after it starts", nameof(end));
        }

        Start = start;
        End = end;
    }

    /// <summary>Значение по умолчанию из спецификации: 09:00–18:00.</summary>
    public static WorkWindow Standard { get; } = new(new ClockTime(9, 0), new ClockTime(18, 0));

    public ClockTime Start { get; }

    public ClockTime End { get; }

    public DateTime StartOn(DateTime day) =>
        new(day.Year, day.Month, day.Day, Start.Hour, Start.Minute, 0, DateTimeKind.Unspecified);

    public DateTime EndOn(DateTime day) =>
        new(day.Year, day.Month, day.Day, End.Hour, End.Minute, 0, DateTimeKind.Unspecified);

    public bool Contains(DateTime moment) =>
        !(moment < StartOn(moment)) && moment < EndOn(moment);

    public override string ToString() => $"WorkWindow({Start}–{End})";
}
