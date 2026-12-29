using WorkRestTimeBalancer.App.Time;

namespace WorkRestTimeBalancer.App.Tests.Support;

/// <summary>Часы, которые двигаются только по команде теста.</summary>
public sealed class FakeClock : IClock
{
    private DateTime _now;

    public FakeClock(DateTime now) => _now = now;

    public DateTime Now() => _now;

    public void Advance(TimeSpan delta) => _now = _now.Add(delta);
}

/// <summary>
/// Часы с подставными настенными часами и стоящим Stopwatch: так выглядит
/// глубокий сон устройства, в котором монотонное время не идёт.
/// </summary>
public sealed class SuspendingClock : IClock
{
    private readonly MonotonicClock _clock;

    public SuspendingClock(DateTime wall)
    {
        Wall = wall;
        _clock = new MonotonicClock(
            wallNow: () => Wall,
            monotonicElapsed: () => Monotonic);
    }

    public DateTime Wall { get; private set; }

    public TimeSpan Monotonic { get; private set; } = TimeSpan.Zero;

    public DateTime Now() => _clock.Now();

    public void Advance(TimeSpan delta)
    {
        Wall = Wall.Add(delta);
        Monotonic += delta;
    }

    public void Sleep(TimeSpan delta) => Wall = Wall.Add(delta);

    public void SetWallBack(TimeSpan delta) => Wall = Wall.Subtract(delta);
}
