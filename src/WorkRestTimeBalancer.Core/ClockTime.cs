using System.Globalization;

namespace WorkRestTimeBalancer.Core;

/// <summary>Время суток без даты. Рабочее окно задаётся в локальном настенном времени.</summary>
public sealed record ClockTime : IComparable<ClockTime>
{
    public ClockTime(int hour, int minute)
    {
        if (hour is < 0 or >= 24)
        {
            throw new ArgumentOutOfRangeException(nameof(hour), hour, "hour must be within 0..23");
        }

        if (minute is < 0 or >= 60)
        {
            throw new ArgumentOutOfRangeException(nameof(minute), minute, "minute must be within 0..59");
        }

        Hour = hour;
        Minute = minute;
    }

    public int Hour { get; }

    public int Minute { get; }

    public int CompareTo(ClockTime? other) =>
        other is null ? 1 : (Hour * 60 + Minute) - (other.Hour * 60 + other.Minute);

    public override string ToString() =>
        $"{Hour.ToString("D2", CultureInfo.InvariantCulture)}:{Minute.ToString("D2", CultureInfo.InvariantCulture)}";
}
