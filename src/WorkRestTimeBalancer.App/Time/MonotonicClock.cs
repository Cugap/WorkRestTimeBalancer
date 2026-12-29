using System.Diagnostics;

namespace WorkRestTimeBalancer.App.Time;

/// <summary>
/// Часы оболочки: позднее из «якорем плюс монотонно прошедшее» и «настенные
/// часы сейчас», и никогда не назад. Догоняют глубокий сон и не откатываются
/// при переводе системных часов назад (ADR-0007).
/// </summary>
public sealed class MonotonicClock : IClock
{
    private readonly Func<DateTime> _wallNow;
    private readonly Func<TimeSpan> _elapsedSinceStart;
    private readonly DateTime _anchor;
    private DateTime? _last;

    public MonotonicClock(
        Func<DateTime>? wallNow = null,
        Func<TimeSpan>? monotonicElapsed = null)
    {
        _wallNow = wallNow ?? (() => DateTime.Now);
        _anchor = _wallNow();
        _elapsedSinceStart = monotonicElapsed ?? RunningStopwatchElapsed();
    }

    public DateTime Now()
    {
        var monotonic = _anchor + _elapsedSinceStart();
        var wall = _wallNow();
        var candidate = wall > monotonic ? wall : monotonic;
        if (_last is { } last && candidate <= last)
        {
            return last;
        }

        _last = candidate;
        return candidate;
    }

    private static Func<TimeSpan> RunningStopwatchElapsed()
    {
        var stopwatch = Stopwatch.StartNew();
        return () => stopwatch.Elapsed;
    }
}
