using System.Diagnostics;
using WorkRestTimeBalancer.App.Notifications;

namespace WorkRestTimeBalancer.Desktop.Platform;

/// <summary>
/// Показ уведомлений macOS через <c>osascript -e 'display notification …'</c>:
/// без нативных биндингов и без подписи. Ошибки только логируются и не роняют
/// ритм. Снятие показанного уведомления не поддерживается — osascript не
/// возвращает идентификатор и не умеет закрывать чужие уведомления, поэтому
/// <see cref="CancelAsync"/> и <see cref="CancelAllAsync"/> ничего не делают.
/// </summary>
public sealed class MacOsascriptNotificationPlugin : INotificationPlugin
{
    private readonly Action<string>? _log;
    private readonly Func<string, Task> _run;

    /// <param name="log">Куда писать ошибки показа.</param>
    /// <param name="run">
    /// Шов запуска скрипта: по умолчанию запускает <c>osascript</c> процессом;
    /// в тестах подменяется, чтобы процесс не поднимался.
    /// </param>
    public MacOsascriptNotificationPlugin(
        Action<string>? log = null,
        Func<string, Task>? run = null)
    {
        _log = log;
        _run = run ?? RunOsascriptAsync;
    }

    public Task<bool?> InitializeAsync(
        NotificationInitializationSettings settings,
        Action onDidReceiveNotificationResponse) => Task.FromResult<bool?>(true);

    public async Task ShowAsync(
        int id,
        string? title,
        string? body,
        RestNotificationDetails? notificationDetails,
        string? payload)
    {
        var script = MacAppleScript.NotificationScript(title, body);
        try
        {
            await _run(script).ConfigureAwait(false);
        }
        catch (Exception error)
        {
            _log?.Invoke($"rest reminders: show failed: {error}");
        }
    }

    public Task CancelAsync(int id) => Task.CompletedTask;

    public Task CancelAllAsync() => Task.CompletedTask;

    private static async Task RunOsascriptAsync(string script)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = "osascript",
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        // Аргументы передаются без оболочки: одинарные кавычки из примера не
        // нужны, а экранирование AppleScript уже встроено в script.
        startInfo.ArgumentList.Add("-e");
        startInfo.ArgumentList.Add(script);

        using var process = Process.Start(startInfo)
            ?? throw new InvalidOperationException("osascript не запустился");
        await process.WaitForExitAsync().ConfigureAwait(false);
        if (process.ExitCode != 0)
        {
            var error = await process.StandardError.ReadToEndAsync().ConfigureAwait(false);
            throw new InvalidOperationException(
                $"osascript завершился с кодом {process.ExitCode}: {error}");
        }
    }
}
