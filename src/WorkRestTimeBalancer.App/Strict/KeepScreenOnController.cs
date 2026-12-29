using WorkRestTimeBalancer.App.Ports;
using WorkRestTimeBalancer.Core;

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

/// <summary>
/// Держит экран включённым, пока на экране строгое предложение или строгий
/// отдых, и снимает флаг вне их.
/// </summary>
public sealed class KeepScreenOnController
{
    private readonly LatchedPort _latch;

    public KeepScreenOnController(IKeepScreenOnPort port, Action<string>? log = null)
    {
        Port = port;
        _latch = new LatchedPort(
            port.SetEnabledAsync,
            (enabled, error) => log?.Invoke(
                enabled
                    ? $"strict mode: keep-screen-on failed: {error}"
                    : $"strict mode: cannot release keep-screen-on: {error}"));
    }

    public IKeepScreenOnPort Port { get; }

    public static bool ShouldHold(WorkDaySnapshot snapshot) =>
        snapshot.Settings.StrictModeActive &&
        (snapshot.Phase == WorkDayPhase.RestOffered || snapshot.Phase == WorkDayPhase.Resting);

    public Task SyncAsync(WorkDaySnapshot snapshot) => _latch.SetAsync(ShouldHold(snapshot));

    public Task ReleaseAsync() => _latch.ReleaseAsync();
}
