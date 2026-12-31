using System.Globalization;
using WorkRestTimeBalancer.App.Desktop;
using WorkRestTimeBalancer.App.Formatting;
using WorkRestTimeBalancer.App.Ports;
using WorkRestTimeBalancer.App.Time;
using WorkRestTimeBalancer.App.Timing;
using WorkRestTimeBalancer.Core;

namespace WorkRestTimeBalancer.App.Strict;

/// <summary>
/// Модуль строгого отдыха: владеет секундным таймером и всей политикой
/// строгого отдыха — тик, удержание окна, удержание экрана, foreground-сервис,
/// выход на передний план и открытие предложения. Управляется снапшотом
/// движка; фазовые предикаты записаны здесь один раз.
/// </summary>
public sealed class StrictRestController : IDisposable
{
    private readonly WorkDayEngine _engine;
    private readonly IClock _clock;
    private readonly IStrictRestHost _host;
    private readonly IAppTimerFactory _timers;
    private readonly Action<string>? _onDiagnostic;
    private readonly LatchedPort? _hold;
    private readonly LatchedPort? _keepScreenOn;
    private readonly LatchedPort? _background;
    private IAppTimer? _timer;
    private DateTime? _lastTickAt;
    private int _seenEvents;
    private (int Index, WorkDayEvent Event)? _handledOffer;

    public StrictRestController(
        WorkDayEngine engine,
        IClock clock,
        IStrictRestHost host,
        IAppTimerFactory? timers = null,
        IStrictHoldPort? hold = null,
        IKeepScreenOnPort? keepScreenOn = null,
        IStrictBackgroundPort? background = null,
        Action<string>? onDiagnostic = null,
        Action<string>? log = null)
    {
        _engine = engine;
        _clock = clock;
        _host = host;
        _timers = timers ?? new AvaloniaTimerFactory();
        _onDiagnostic = onDiagnostic;
        _hold = hold is null ? null : new LatchedPort(
            hold.SetHoldAsync,
            (enabled, error) => log?.Invoke(
                $"strict hold: cannot {(enabled ? "enter" : "leave")}: {error}"),
            initial: false);
        _keepScreenOn = keepScreenOn is null ? null : new LatchedPort(
            keepScreenOn.SetEnabledAsync,
            (enabled, error) => log?.Invoke(
                enabled
                    ? $"strict mode: keep-screen-on failed: {error}"
                    : $"strict mode: cannot release keep-screen-on: {error}"));
        _background = background is null ? null : new LatchedPort(
            async enabled =>
            {
                var started = await background.SetEnabledAsync(enabled).ConfigureAwait(false);
                onDiagnostic?.Invoke(
                    $"foreground-сервис {(enabled ? "включён" : "выключен")}: " +
                    $"{(started ? "да" : "система отказала")}");
            },
            (enabled, error) =>
            {
                log?.Invoke($"strict mode: background service failed: {error}");
                onDiagnostic?.Invoke($"foreground-сервис: ошибка {error}");
            });
        _seenEvents = engine.Document().Journal.Count;
    }

    /// <summary>Голова умеет удерживать окно: во время строгого отдыха модуль это делает.</summary>
    public bool WindowHoldSupported => _hold is not null;

    public bool IsRunning => _timer is not null;

    public DateTime? LastTickAt => _lastTickAt;

    /// <summary>Тик часов: пересчитать необходимость тика по текущему снимку ядра.</summary>
    public void Recompute()
    {
        if (_timer is not null)
        {
            NoteTickGap(_clock.Now());
        }

        var snapshot = _engine.Snapshot(_clock.Now());
        Observe(snapshot);
        SyncKeepScreenOn(snapshot);
        SyncBackground(snapshot);
        SyncHold(snapshot);
        SyncTimer(snapshot);
    }

    /// <summary>
    /// Привести порты к текущему снимку без тика часов; forceBackground —
    /// повторить запуск foreground-сервиса, даже когда состояние не менялось.
    /// </summary>
    public Task SyncPortsAsync(bool forceBackground = false)
    {
        // Вызывающие пути уже тикнули часы на now — здесь чистое чтение.
        var snapshot = _engine.PeekSnapshot(_clock.Now());
        var syncs = new List<Task>(capacity: 3);
        if (_hold is not null)
        {
            syncs.Add(_hold.SetAsync(InRest(snapshot)));
        }

        if (_keepScreenOn is not null)
        {
            syncs.Add(_keepScreenOn.SetAsync(InOfferOrRest(snapshot)));
        }

        if (_background is not null)
        {
            syncs.Add(_background.SetAsync(InActiveDay(snapshot), force: forceBackground));
        }

        return Task.WhenAll(syncs);
    }

    /// <summary>Снять удержания портов: отдых закончился или оболочка закрывается.</summary>
    public Task ReleaseAsync()
    {
        var releases = new List<Task>(capacity: 3);
        if (_hold is not null)
        {
            releases.Add(_hold.ReleaseAsync());
        }

        if (_keepScreenOn is not null)
        {
            releases.Add(_keepScreenOn.ReleaseAsync());
        }

        if (_background is not null)
        {
            releases.Add(_background.ReleaseAsync());
        }

        return Task.WhenAll(releases);
    }

    public void Dispose()
    {
        _timer?.Cancel();
        _timer = null;
        _ = ReleaseAsync();
    }

    /// <summary>Отметить предложение в снимке уже открытым: тикер его не повторяет.</summary>
    public void MarkCurrentOfferHandled() => MarkOfferHandled(_engine.Snapshot(_clock.Now()));

    public void MarkOfferHandled(WorkDaySnapshot snapshot)
    {
        var offer = snapshot.LatestRestOffered;
        if (offer is not null)
        {
            _handledOffer = offer;
        }
    }

    private void Tick()
    {
        NoteTickGap(_clock.Now());
        var snapshot = _engine.Snapshot(_clock.Now());
        Observe(snapshot);
        SyncKeepScreenOn(snapshot);
        SyncBackground(snapshot);
        OpenOfferScreenIfNeeded(snapshot);
        SyncHold(snapshot);
        SyncTimer(snapshot);
    }

    private void SyncKeepScreenOn(WorkDaySnapshot snapshot)
    {
        if (_keepScreenOn is not null)
        {
            _ = _keepScreenOn.SetAsync(InOfferOrRest(snapshot));
        }
    }

    private void SyncBackground(WorkDaySnapshot snapshot)
    {
        if (_background is not null)
        {
            _ = _background.SetAsync(InActiveDay(snapshot));
        }
    }

    private void SyncHold(WorkDaySnapshot snapshot)
    {
        if (_hold is not null)
        {
            _ = _hold.SetAsync(InRest(snapshot));
        }
    }

    private void Observe(WorkDaySnapshot snapshot)
    {
        if (snapshot.Events.Count == _seenEvents)
        {
            return;
        }

        _seenEvents = snapshot.Events.Count;
        var last = snapshot.Events[^1];
        _onDiagnostic?.Invoke(
            $"событие: {KeyNames.Name(last.Type)} в " +
            last.At.ToString("yyyy-MM-ddTHH:mm:ss.fff", CultureInfo.InvariantCulture));
        _host.OnStateChanged();
    }

    private void OpenOfferScreenIfNeeded(WorkDaySnapshot snapshot)
    {
        var offer = snapshot.LatestRestOffered;
        if (offer is null)
        {
            return;
        }

        if (snapshot.Phase == WorkDayPhase.RestOffered)
        {
            if (offer == _handledOffer)
            {
                return;
            }

            _handledOffer = offer;
            _host.ShowOffer(snapshot, offer.Value.Event);
            if (_host.IsRestScreenOpen)
            {
                return;
            }

            _onDiagnostic?.Invoke("открыт экран предложения");
            _host.OpenRestScreen();
            return;
        }

        if (snapshot.Phase == WorkDayPhase.Resting &&
            WindowHoldSupported &&
            !_host.IsRestScreenOpen)
        {
            _handledOffer = offer;
            _host.OpenRestScreen();
        }
    }

    private void SyncTimer(WorkDaySnapshot snapshot)
    {
        if (InActiveDay(snapshot))
        {
            _timer ??= _timers.CreatePeriodic(TimeSpan.FromSeconds(1), Tick);
            return;
        }

        _timer?.Cancel();
        _timer = null;
    }

    /// <summary>Строгий режим действует и день активен: работа, предложение или отдых.</summary>
    private static bool InActiveDay(WorkDaySnapshot snapshot) =>
        snapshot.Settings.StrictModeActive &&
        snapshot.Phase is WorkDayPhase.Running
            or WorkDayPhase.RestOffered
            or WorkDayPhase.Resting;

    /// <summary>Строгий режим действует: предложение или отдых на экране — экран держат включённым.</summary>
    private static bool InOfferOrRest(WorkDaySnapshot snapshot) =>
        snapshot.Settings.StrictModeActive &&
        snapshot.Phase is WorkDayPhase.RestOffered or WorkDayPhase.Resting;

    /// <summary>Строгий режим действует и строгий отдых уже идёт: окно удерживается.</summary>
    private static bool InRest(WorkDaySnapshot snapshot) =>
        snapshot.Settings.StrictModeActive && snapshot.Phase is WorkDayPhase.Resting;

    private void NoteTickGap(DateTime now)
    {
        var last = _lastTickAt;
        if (last is not null)
        {
            var gap = now - last.Value;
            if (gap > TimeSpan.FromSeconds(2))
            {
                var minutes = (long)(gap.Ticks / TimeSpan.TicksPerMinute);
                var value = minutes >= 1
                    ? $"{minutes} мин"
                    : $"{(long)(gap.Ticks / TimeSpan.TicksPerSecond)} с";
                _onDiagnostic?.Invoke($"тикер не тикал {value}");
            }
        }

        _lastTickAt = now;
    }
}
