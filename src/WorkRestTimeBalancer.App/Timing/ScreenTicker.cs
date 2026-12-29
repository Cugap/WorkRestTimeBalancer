namespace WorkRestTimeBalancer.App.Timing;

/// <summary>
/// Секундный тикер экрана: идёт, только пока экран виден. На показе и
/// возврате в приложение сначала обновляет экран, потом запускает тик; на
/// скрытии и паузе останавливается.
/// </summary>
public sealed class ScreenTicker : IDisposable
{
    private readonly IAppTimerFactory _timers;
    private readonly Action _refresh;
    private IAppTimer? _ticker;

    public ScreenTicker(IAppTimerFactory timers, Action refresh)
    {
        _timers = timers;
        _refresh = refresh;
        Start();
    }

    public void Start()
    {
        _ticker?.Cancel();
        _ticker = _timers.CreatePeriodic(TimeSpan.FromSeconds(1), _refresh);
    }

    public void OnShown()
    {
        _refresh();
        Start();
    }

    public void Stop()
    {
        _ticker?.Cancel();
        _ticker = null;
    }

    public void Dispose() => Stop();
}
