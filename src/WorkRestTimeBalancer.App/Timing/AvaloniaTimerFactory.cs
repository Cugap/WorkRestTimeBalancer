using Avalonia.Threading;

namespace WorkRestTimeBalancer.App.Timing;

/// <summary>Таймеры на диспетчере Avalonia: колбэки приходят в UI-поток.</summary>
public sealed class AvaloniaTimerFactory : IAppTimerFactory
{
    public IAppTimer CreateOneShot(TimeSpan delay, Action callback) =>
        Create(delay, null, callback);

    public IAppTimer CreatePeriodic(TimeSpan period, Action callback) =>
        Create(period, period, callback);

    private static IAppTimer Create(TimeSpan delay, TimeSpan? period, Action callback)
    {
        var timer = new DispatcherTimer { Interval = delay };
        var handle = new DispatcherTimerHandle(timer);
        timer.Tick += (_, _) =>
        {
            if (period is null)
            {
                timer.Stop();
            }

            callback();
        };
        timer.Start();
        return handle;
    }

    private sealed class DispatcherTimerHandle : IAppTimer
    {
        private readonly DispatcherTimer _timer;

        public DispatcherTimerHandle(DispatcherTimer timer) => _timer = timer;

        public void Cancel() => _timer.Stop();

        public void Dispose() => _timer.Stop();
    }
}
