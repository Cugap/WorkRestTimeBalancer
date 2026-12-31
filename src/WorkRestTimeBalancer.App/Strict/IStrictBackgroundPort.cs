namespace WorkRestTimeBalancer.App.Strict;

/// <summary>Держит процесс приложения живым, пока действует строгий режим.</summary>
public interface IStrictBackgroundPort
{
    /// <summary>Включить или выключить сервис. False — система не разрешила запуск.</summary>
    Task<bool> SetEnabledAsync(bool enabled);
}

/// <summary>Порт без сервиса: платформы без него и тесты без подмены.</summary>
public sealed class NoopStrictBackgroundPort : IStrictBackgroundPort
{
    public Task<bool> SetEnabledAsync(bool enabled) => Task.FromResult(true);
}
