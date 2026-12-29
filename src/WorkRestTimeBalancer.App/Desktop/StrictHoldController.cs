using WorkRestTimeBalancer.App.Ports;
using WorkRestTimeBalancer.Core;

namespace WorkRestTimeBalancer.App.Desktop;

/// <summary>Удержание окна во время строгого отдыха.</summary>
public interface IStrictHoldPort
{
    Task SetHoldAsync(bool hold);
}

/// <summary>
/// Правило удержания: пока действует строгий режим и идёт отдых, окно
/// удерживается на переднем плане. В предложении человек ещё отвечает сам.
/// </summary>
public sealed class StrictHoldController
{
    private readonly LatchedPort _latch;

    public StrictHoldController(IStrictHoldPort port, Action<string>? log = null)
    {
        Port = port;
        _latch = new LatchedPort(
            port.SetHoldAsync,
            (enabled, error) => log?.Invoke(
                $"strict hold: cannot {(enabled ? "enter" : "leave")}: {error}"),
            initial: false);
    }

    public IStrictHoldPort Port { get; }

    public Task SyncAsync(WorkDaySnapshot snapshot)
    {
        var desired = snapshot.Settings.StrictModeActive && snapshot.Phase == WorkDayPhase.Resting;
        return _latch.SetAsync(desired);
    }

    public Task ReleaseAsync() => _latch.ReleaseAsync();
}
