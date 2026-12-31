namespace WorkRestTimeBalancer.App.Strict;

/// <summary>Удержание экрана включённым: платформенный порт.</summary>
public interface IKeepScreenOnPort
{
    Task SetEnabledAsync(bool enabled);
}

/// <summary>Порт без удержания: платформы без флага и тесты без подмены.</summary>
public sealed class NoopKeepScreenOnPort : IKeepScreenOnPort
{
    public Task SetEnabledAsync(bool enabled) => Task.CompletedTask;
}
