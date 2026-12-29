using WorkRestTimeBalancer.App.Timing;

namespace WorkRestTimeBalancer.App.Tests.Support;

/// <summary>Управляемая замена таймеров: сроки двигаются только тестом.</summary>
public sealed class ManualTimerFactory : IAppTimerFactory
{
    private TimeSpan _elapsed;

    public List<ManualTimer> Timers { get; } = new();

    public TimeSpan Elapsed => _elapsed;

    public IAppTimer CreateOneShot(TimeSpan delay, Action callback)
    {
        var timer = new ManualTimer(this, delay, periodic: false, callback);
        timer.NextDue = _elapsed + delay;
        Timers.Add(timer);
        return timer;
    }

    public IAppTimer CreatePeriodic(TimeSpan period, Action callback)
    {
        var timer = new ManualTimer(this, period, periodic: true, callback);
        timer.NextDue = _elapsed + period;
        Timers.Add(timer);
        return timer;
    }

    /// <summary>Продвинуть время таймеров и выполнить все наступившие колбэки.</summary>
    public void Advance(TimeSpan duration)
    {
        var target = _elapsed + duration;
        while (true)
        {
            var next = Timers
                .Where(timer => timer.IsActive && timer.NextDue <= target)
                .OrderBy(timer => timer.NextDue)
                .ThenBy(timer => timer.Id)
                .FirstOrDefault();
            if (next is null)
            {
                break;
            }

            _elapsed = next.NextDue > _elapsed ? next.NextDue : _elapsed;
            if (next.Periodic)
            {
                var period = next.Duration <= TimeSpan.Zero ? TimeSpan.FromMilliseconds(1) : next.Duration;
                next.NextDue += period;
                next.Invoke();
            }
            else
            {
                next.NextDue = TimeSpan.MaxValue;
                next.Deactivate();
                next.Invoke();
            }
        }

        _elapsed = target;
    }
}

public sealed class ManualTimer : IAppTimer
{
    private static int _nextId;

    public ManualTimer(ManualTimerFactory factory, TimeSpan duration, bool periodic, Action callback)
    {
        Duration = duration;
        Periodic = periodic;
        Callback = callback;
        IsActive = true;
        Id = Interlocked.Increment(ref _nextId);
    }

    public int Id { get; }

    public TimeSpan Duration { get; }

    public bool Periodic { get; }

    public Action Callback { get; }

    public bool IsActive { get; private set; }

    public TimeSpan NextDue { get; set; }

    public void Cancel() => IsActive = false;

    public void Dispose() => Cancel();

    public void Deactivate() => IsActive = false;

    public void Invoke() => Callback();

    /// <summary>Сымитировать наступление срока: неактивный таймер ничего не делает.</summary>
    public void Fire()
    {
        if (!IsActive)
        {
            return;
        }

        if (!Periodic)
        {
            IsActive = false;
        }

        Callback();
    }
}
