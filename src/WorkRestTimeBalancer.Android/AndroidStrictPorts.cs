using Android.App;
using Android.Content;
using Android.Views;
using AndroidX.Core.Content;
using WorkRestTimeBalancer.App.Strict;

namespace WorkRestTimeBalancer.Android;

/// <summary>
/// Удержание экрана включённым через FLAG_KEEP_SCREEN_ON окна Activity
/// (без WAKE_LOCK). Состояние переживает пересоздание Activity.
/// </summary>
public sealed class AndroidKeepScreenOnPort : IKeepScreenOnPort
{
    private static bool _requested;

    public static bool Requested => _requested;

    public Task SetEnabledAsync(bool enabled)
    {
        _requested = enabled;
        var activity = MainActivity.Instance;
        if (activity is not null)
        {
            activity.RunOnUiThread(() => ApplyToWindow(activity));
        }

        return Task.CompletedTask;
    }

    public static void ApplyToWindow(Activity activity)
    {
        var window = activity.Window;
        if (window is null)
        {
            return;
        }

        if (_requested)
        {
            window.AddFlags(WindowManagerFlags.KeepScreenOn);
        }
        else
        {
            window.ClearFlags(WindowManagerFlags.KeepScreenOn);
        }
    }
}

/// <summary>Запуск и остановка foreground-сервиса строгого режима.</summary>
public sealed class AndroidStrictBackgroundPort : IStrictBackgroundPort
{
    private readonly Context _context;
    private readonly Action<string>? _log;

    public AndroidStrictBackgroundPort(Context context, Action<string>? log = null)
    {
        _context = context;
        _log = log;
    }

    public Task<bool> SetEnabledAsync(bool enabled)
    {
        try
        {
            var intent = new Intent(_context, typeof(StrictModeService));
            if (enabled)
            {
                intent.SetAction(StrictModeService.ActionStart);
                ContextCompat.StartForegroundService(_context, intent);
            }
            else
            {
                _context.StopService(new Intent(_context, typeof(StrictModeService)));
            }

            return Task.FromResult(true);
        }
        catch (Java.Lang.IllegalStateException error)
        {
            _log?.Invoke($"strict mode: cannot start foreground service: {error}");
            return Task.FromResult(false);
        }
        catch (Java.Lang.SecurityException error)
        {
            _log?.Invoke($"strict mode: foreground service is not permitted: {error}");
            return Task.FromResult(false);
        }
        catch (Exception error)
        {
            _log?.Invoke($"strict mode: foreground service failed: {error}");
            return Task.FromResult(false);
        }
    }
}
