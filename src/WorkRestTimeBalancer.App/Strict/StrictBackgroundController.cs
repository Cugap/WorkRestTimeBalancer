using WorkRestTimeBalancer.App.Ports;
using WorkRestTimeBalancer.Core;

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

/// <summary>
/// Приводит foreground-сервис к состоянию снимка: он нужен, пока действует
/// строгий режим и день активен — идёт, предложен отдых или идёт отдых.
/// </summary>
public sealed class StrictBackgroundController
{
    private readonly LatchedPort _latch;

    public StrictBackgroundController(
        IStrictBackgroundPort port,
        Action<string>? onDiagnostic = null,
        Action<string>? log = null)
    {
        Port = port;
        _latch = new LatchedPort(
            async enabled =>
            {
                var started = await port.SetEnabledAsync(enabled).ConfigureAwait(false);
                onDiagnostic?.Invoke(
                    $"foreground-сервис {(enabled ? "включён" : "выключен")}: " +
                    $"{(started ? "да" : "система отказала")}");
            },
            (enabled, error) =>
            {
                log?.Invoke($"strict mode: background service failed: {error}");
                onDiagnostic?.Invoke($"foreground-сервис: ошибка {error}");
            });
    }

    public IStrictBackgroundPort Port { get; }

    public static bool ShouldRun(WorkDaySnapshot snapshot) =>
        snapshot.Settings.StrictModeActive &&
        (snapshot.Phase == WorkDayPhase.Running ||
            snapshot.Phase == WorkDayPhase.RestOffered ||
            snapshot.Phase == WorkDayPhase.Resting);

    public Task SyncAsync(WorkDaySnapshot snapshot, bool force = false) =>
        _latch.SetAsync(ShouldRun(snapshot), force);

    public Task ReleaseAsync() => _latch.ReleaseAsync();
}
