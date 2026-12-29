using System.Globalization;
using WorkRestTimeBalancer.App.Desktop;
using WorkRestTimeBalancer.App.Formatting;
using WorkRestTimeBalancer.App.Time;
using WorkRestTimeBalancer.Core;

namespace WorkRestTimeBalancer.App.Timing;

/// <summary>
/// Секундный тик строгого режима. Работает и в фоне, пока действует строгий
/// режим и рабочий день активен. Каждый тик берёт снимок ядра часами оболочки.
/// </summary>
public sealed class StrictModeTicker : IDisposable
{
    private readonly WorkDayEngine _engine;
    private readonly IClock _clock;
    private readonly IAppTimerFactory _timers;
    private readonly Action _onStateChanged;
    private readonly Action _onOpenRestScreen;
    private readonly Func<bool> _isRestScreenOpen;
    private readonly StrictHoldController? _hold;
    private readonly Action<WorkDaySnapshot>? _onSnapshot;
    private readonly Action<string>? _onDiagnostic;
    private readonly Action<WorkDaySnapshot, WorkDayEvent>? _onOffer;
    private IAppTimer? _timer;
    private DateTime? _lastTickAt;
    private int _seenEvents;
    private (int Index, WorkDayEvent Event)? _handledOffer;

    public StrictModeTicker(
        WorkDayEngine engine,
        IClock clock,
        IAppTimerFactory? timers = null,
        Action? onStateChanged = null,
        Action? onOpenRestScreen = null,
        Func<bool>? isRestScreenOpen = null,
        IStrictHoldPort? holdPort = null,
        bool holdsWindow = false,
        Action<WorkDaySnapshot>? onSnapshot = null,
        Action<string>? onDiagnostic = null,
        Action<WorkDaySnapshot, WorkDayEvent>? onOffer = null,
        Action<string>? log = null)
    {
        _engine = engine;
        _clock = clock;
        _timers = timers ?? new AvaloniaTimerFactory();
        _onStateChanged = onStateChanged ?? (() => { });
        _onOpenRestScreen = onOpenRestScreen ?? (() => { });
        _isRestScreenOpen = isRestScreenOpen ?? (() => false);
        _hold = holdPort is null ? null : new StrictHoldController(holdPort, log);
        HoldsWindow = holdsWindow;
        _onSnapshot = onSnapshot;
        _onDiagnostic = onDiagnostic;
        _onOffer = onOffer;
        _seenEvents = engine.Document().Journal.Count;
    }

    public bool HoldsWindow { get; }

    public DateTime? LastTickAt => _lastTickAt;

    public bool IsRunning => _timer is not null;

    public bool IsTicking => IsRunning;

    /// <summary>Пересчитать необходимость тика по текущему снимку ядра.</summary>
    public void Recompute()
    {
        if (_timer is not null)
        {
            NoteTickGap(_clock.Now());
        }

        var snapshot = _engine.Snapshot(_clock.Now());
        Observe(snapshot);
        _onSnapshot?.Invoke(snapshot);
        SyncHold(snapshot);
        SyncTimer(snapshot);
    }

    public void Dispose()
    {
        _timer?.Cancel();
        _timer = null;
        if (_hold is not null)
        {
            _ = _hold.ReleaseAsync();
        }
    }

    private void SyncTimer(WorkDaySnapshot snapshot)
    {
        if (ShouldTick(snapshot))
        {
            _timer ??= _timers.CreatePeriodic(TimeSpan.FromSeconds(1), Tick);
            return;
        }

        _timer?.Cancel();
        _timer = null;
    }

    private static bool ShouldTick(WorkDaySnapshot snapshot) =>
        snapshot.Settings.StrictModeActive &&
        snapshot.Phase is WorkDayPhase.Running
            or WorkDayPhase.RestOffered
            or WorkDayPhase.Resting;

    private void Tick()
    {
        NoteTickGap(_clock.Now());
        var snapshot = _engine.Snapshot(_clock.Now());
        Observe(snapshot);
        _onSnapshot?.Invoke(snapshot);
        OpenOfferScreenIfNeeded(snapshot);
        SyncHold(snapshot);
        SyncTimer(snapshot);
    }

    private void SyncHold(WorkDaySnapshot snapshot)
    {
        if (_hold is not null)
        {
            _ = _hold.SyncAsync(snapshot);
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
        _onStateChanged();
    }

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
            _onOffer?.Invoke(snapshot, offer.Value.Event);
            if (_isRestScreenOpen())
            {
                return;
            }

            _onDiagnostic?.Invoke("открыт экран предложения");
            _onOpenRestScreen();
            return;
        }

        if (snapshot.Phase == WorkDayPhase.Resting &&
            HoldsWindow &&
            !_isRestScreenOpen())
        {
            _handledOffer = offer;
            _onOpenRestScreen();
        }
    }

    public void MarkCurrentOfferHandled()
    {
        MarkOfferHandled(_engine.Snapshot(_clock.Now()));
    }

    public void MarkOfferHandled(WorkDaySnapshot snapshot)
    {
        var offer = snapshot.LatestRestOffered;
        if (offer is not null)
        {
            _handledOffer = offer;
        }
    }
}
