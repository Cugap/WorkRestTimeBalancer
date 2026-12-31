using System.Diagnostics;
using WorkRestTimeBalancer.App.Notifications;

namespace WorkRestTimeBalancer.Desktop.Platform;

/// <summary>
/// Показ уведомлений macOS через <c>osascript -e 'display notification …'</c>:
/// без нативных биндингов и без подписи. Ошибки только логируются и не роняют
/// ритм. <c>display notification</c> звука не поддерживает, поэтому напоминание
/// со звуком дополнительно проигрывает системный звук через <c>afplay</c>.
/// Снятие показанного уведомления не поддерживается — osascript не
/// возвращает идентификатор и не умеет закрывать чужие уведомления, поэтому
/// <see cref="CancelAsync"/> и <see cref="CancelAllAsync"/> ничего не делают.
/// </summary>
public sealed class MacOsascriptNotificationPlugin : INotificationPlugin
{
    /// <summary>Системный звук предупреждения macOS, который играет <c>afplay</c>.</summary>
    public const string AlertSoundPath = "/System/Library/Sounds/Glass.aiff";

    private readonly Action<string>? _log;
    private readonly Func<string, IReadOnlyList<string>, Task> _run;

    /// <param name="log">Куда писать ошибки показа.</param>
    /// <param name="run">
    /// Шов запуска процесса: (программа, аргументы). По умолчанию запускает
    /// процессы без оболочки; в тестах подменяется, чтобы процессы не поднимались.
    /// </param>
    public MacOsascriptNotificationPlugin(
        Action<string>? log = null,
        Func<string, IReadOnlyList<string>, Task>? run = null)
    {
        _log = log;
        _run = run ?? RunProcessAsync;
    }

    public Task<bool?> InitializeAsync(
        NotificationInitializationSettings settings,
        Action onDidReceiveNotificationResponse) => Task.FromResult<bool?>(true);

    public async Task ShowAsync(int id, RestNotificationIntent intent, string? payload)
    {
        // Аргументы передаются без оболочки: одинарные кавычки из примера не
        // нужны, а экранирование AppleScript уже встроено в script.
        var script = MacAppleScript.NotificationScript(intent.Title, intent.Body);
        try
        {
            await _run("osascript", ["-e", script]).ConfigureAwait(false);
        }
        catch (Exception error)
        {
            _log?.Invoke($"rest reminders: show failed: {error}");
        }

        if (intent.PlaySound)
        {
            try
            {
                await _run("afplay", [AlertSoundPath]).ConfigureAwait(false);
            }
            catch (Exception error)
            {
                _log?.Invoke($"rest reminders: sound failed: {error}");
            }
        }
    }

    public Task CancelAsync(int id) => Task.CompletedTask;

    public Task CancelAllAsync() => Task.CompletedTask;

    private static async Task RunProcessAsync(string program, IReadOnlyList<string> arguments)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = program,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        foreach (var argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        using var process = Process.Start(startInfo)
            ?? throw new InvalidOperationException($"{program} не запустился");
        await process.WaitForExitAsync().ConfigureAwait(false);
        if (process.ExitCode != 0)
        {
            var error = await process.StandardError.ReadToEndAsync().ConfigureAwait(false);
            throw new InvalidOperationException(
                $"{program} завершился с кодом {process.ExitCode}: {error}");
        }
    }
}
