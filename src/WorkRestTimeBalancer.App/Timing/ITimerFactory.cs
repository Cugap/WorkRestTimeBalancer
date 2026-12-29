namespace WorkRestTimeBalancer.App.Timing;

/// <summary>
/// Таймер, который можно отменить. Шов для тестов: тикеры и Linux-напоминания
/// получают управляемые таймеры вместо настоящих.
/// </summary>
public interface IAppTimer : IDisposable
{
    void Cancel();
}

/// <summary>Фабрика периодических и одноразовых таймеров.</summary>
public interface IAppTimerFactory
{
    IAppTimer CreateOneShot(TimeSpan delay, Action callback);

    IAppTimer CreatePeriodic(TimeSpan period, Action callback);
}
